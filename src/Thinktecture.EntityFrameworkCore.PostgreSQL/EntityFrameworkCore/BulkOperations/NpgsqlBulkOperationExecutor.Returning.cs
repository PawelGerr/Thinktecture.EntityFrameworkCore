using System.Data.Common;
using System.Diagnostics;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;
using Thinktecture.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

public sealed partial class NpgsqlBulkOperationExecutor
{
   /// <inheritdoc />
   public async Task<List<TResult>> BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkInsertOrUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      if (options is not NpgsqlBulkInsertOrUpdateOptions npgsqlOptions)
         npgsqlOptions = new NpgsqlBulkInsertOrUpdateOptions(options);

      var projection = BulkOperationReturningProjection<T, TResult>.Create(_ctx, _ctx.Model.GetEntityTypeOrTempTableEntityType<T>(), output, _ctx.GetService<BulkOperationOutputDelegateCache>());

      return await BulkInsertOrUpdateWithReturningAsync(entities, npgsqlOptions, projection, cancellationToken);
   }

   /// <inheritdoc />
   public async Task<List<TResult>> BulkUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      if (options is not NpgsqlBulkUpdateOptions npgsqlOptions)
         npgsqlOptions = new NpgsqlBulkUpdateOptions(options);

      var projection = BulkOperationReturningProjection<T, TResult>.Create(_ctx, _ctx.Model.GetEntityTypeOrTempTableEntityType<T>(), output, _ctx.GetService<BulkOperationOutputDelegateCache>());

      return await BulkUpdateWithReturningAsync(entities, npgsqlOptions, projection, cancellationToken);
   }

   private async Task<List<TResult>> BulkUpdateWithReturningAsync<T, TResult>(
      IEnumerable<T> entities,
      NpgsqlBulkUpdateOptions options,
      BulkOperationReturningProjection<T, TResult> projection,
      CancellationToken cancellationToken)
      where T : class
   {
      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var propertiesForUpdate = options.PropertiesToUpdate.DeterminePropertiesForUpdate(entityType, true);

      if (propertiesForUpdate.Count == 0)
         throw new ArgumentException("The number of properties to update cannot be 0.");

      var tableName = options.TableNameProvider.GetValidTableName(entityType);

      var keyProperties = options.KeyProperties.DetermineKeyProperties(entityType);
      EnsureNoSystemColumnIsKey(keyProperties);

      var tempTableOptions = options.GetTempTableBulkInsertOptions();

      if (projection.UsesRowNumber)
         StageRowNumber(entityType, tempTableOptions);

      await using var tempTable = await BulkInsertIntoTempTableAsync(entities, tempTableOptions, cancellationToken);

      var updateStatement = CreateUpdateCommand(entityType, tableName.Schema, tableName.Name, tempTable.Name, propertiesForUpdate, keyProperties, projection.ColumnNames);

      if (projection.UsesRowNumber)
         updateStatement = $"{RemoveStatementTerminator(updateStatement)}, s.{_sqlGenerationHelper.DelimitIdentifier(BulkOperationOutputRowNumber.ColumnName)}{_sqlGenerationHelper.StatementTerminator}";

      return await BulkOperationsSqlExecutor.ExecuteReaderAsync(_ctx.Database, updateStatement, projection.ReadAllAsync, cancellationToken);
   }

   private async Task<List<TResult>> BulkInsertOrUpdateWithReturningAsync<T, TResult>(
      IEnumerable<T> entities,
      NpgsqlBulkInsertOrUpdateOptions options,
      BulkOperationReturningProjection<T, TResult> projection,
      CancellationToken cancellationToken)
      where T : class
   {
      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var propertiesForInsert = options.PropertiesToInsert.DeterminePropertiesForInsert(entityType, true);
      var propertiesForUpdate = options.PropertiesToUpdate.DeterminePropertiesForUpdate(entityType, true);

      if (propertiesForInsert.Count == 0)
         throw new ArgumentException("The number of properties to insert cannot be 0.");

      var tableName = options.TableNameProvider.GetValidTableName(entityType);

      var tempTableOptions = options.GetTempTableBulkInsertOptions();
      var keyProperties = options.KeyProperties.DetermineKeyProperties(entityType);

      if (projection.UsesRowNumber)
      {
         BulkOperationOutputRowNumber.EnsureNoNullableUpsertKey(entityType, keyProperties);
         EnsureKeyIsInserted(entityType, keyProperties, propertiesForInsert);
         StageRowNumber(entityType, tempTableOptions);
      }

      await using var tempTable = await BulkInsertIntoTempTableAsync(entities, tempTableOptions, cancellationToken);

      if (projection.UsesRowNumber)
      {
         var storeObject = GetStoreObject(entityType);
         // Repeats the lookup of the ON CONFLICT columns in CreateInsertOrUpdateCommand, because the bulk operations without output must keep their code path.
         var keyColumnNames = keyProperties.Select(property => property.GetColumnName(storeObject)
                                                               ?? throw new InvalidOperationException($"Could not get column name for property '{property.Name}' on table '{property.DeclaringType.Name}'."))
                                           .ToList();
         var upsertWithKeys = CreateInsertOrUpdateCommand(entityType, tableName.Schema, tableName.Name, tempTable.Name, propertiesForInsert, propertiesForUpdate, keyProperties, options.ConflictDoNothing, [.. projection.ColumnNames, .. keyColumnNames]);
         var statement = JoinReturnedRowsToStagingTable(upsertWithKeys, projection.ColumnNames.Count, keyColumnNames, tempTable.Name);

         return await BulkOperationsSqlExecutor.ExecuteReaderAsync(_ctx.Database, statement, (reader, token) => ReadUpsertRowsWithRowNumberAsync(reader, projection, token), cancellationToken);
      }

      var upsertStatement = CreateInsertOrUpdateCommand(entityType, tableName.Schema, tableName.Name, tempTable.Name, propertiesForInsert, propertiesForUpdate, keyProperties, options.ConflictDoNothing, projection.ColumnNames);

      return await BulkOperationsSqlExecutor.ExecuteReaderAsync(_ctx.Database, upsertStatement, projection.ReadAllAsync, cancellationToken);
   }

   // PostgreSQL numbers the rows of the staging table in the order of the COPY command, which is the order of the input entities.
   // COPY names its columns, so the fill of the staging table does not know the additional column.
   // CYCLE: calls without RowNumber do not restart the sequence of a reused staging table, so it can reach its maximum, and the next COPY would fail.
   private void StageRowNumber(IEntityType entityType, NpgsqlTempTableBulkInsertOptions tempTableOptions)
   {
      BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, GetStoreObject(entityType), StringComparison.Ordinal);

      tempTableOptions.AdditionalColumnDefinition = $"{_sqlGenerationHelper.DelimitIdentifier(BulkOperationOutputRowNumber.ColumnName)} integer GENERATED ALWAYS AS IDENTITY (START WITH 0 MINVALUE 0 CYCLE)";
   }

   private static void EnsureKeyIsInserted(IEntityType entityType, IReadOnlyList<IProperty> keyProperties, IReadOnlyList<PropertyWithNavigations> propertiesForInsert)
   {
      if (keyProperties.FirstOrDefault(key => propertiesForInsert.All(property => property.Property != key)) is { } missingKey)
         throw new NotSupportedException($"PostgreSQL cannot return '{nameof(BulkOperationOutput<>.RowNumber)}' for an upsert whose key column '{entityType.DisplayName()}.{missingKey.Name}' is not inserted, because the returned rows are assigned to the input entities by the staged key. Read members of the entity only, for example 'row => row.New.Id' or 'row => Map(row.New)', or match on a key that the upsert inserts ('{nameof(IBulkInsertOrUpdateOptions.KeyProperties)}').");
   }

   // The RETURNING clause of an INSERT cannot read the staging table, so the returned rows are joined to it by the key.
   // The LEFT JOIN keeps a row whose stored key differs from the staged key. An INNER JOIN would drop this row without an error.
   private string JoinReturnedRowsToStagingTable(string upsertStatement, int numberOfColumns, IReadOnlyList<string> keyColumnNames, string stagingTableName)
   {
      var outputName = _sqlGenerationHelper.DelimitIdentifier("__ThinktectureBulkOperationOutput");
      var columns = Enumerable.Range(0, numberOfColumns).Select(i => $"\"r{i}\"").ToList();
      var keyColumns = keyColumnNames.Select((_, i) => $"\"k{i}\"");
      var selectedColumns = columns.Select(column => $"o.{column}");
      var joinConditions = keyColumnNames.Select((name, i) => $"(o.\"k{i}\" = s.{_sqlGenerationHelper.DelimitIdentifier(name)})");

      return $"""
         WITH {outputName} ({String.Join(", ", columns.Concat(keyColumns))}) AS (
         {RemoveStatementTerminator(upsertStatement)}
         )
         SELECT {String.Join(", ", selectedColumns)}, s.{_sqlGenerationHelper.DelimitIdentifier(BulkOperationOutputRowNumber.ColumnName)} FROM {outputName} AS o LEFT JOIN {_sqlGenerationHelper.DelimitIdentifier(stagingTableName)} AS s ON {String.Join(" AND ", joinConditions)}{_sqlGenerationHelper.StatementTerminator}
         """;
   }

   // Repeats ReadAllAsync of the projection and adds the check of the position, which is NULL if the LEFT JOIN finds no staged row.
   private static async Task<List<TResult>> ReadUpsertRowsWithRowNumberAsync<T, TResult>(DbDataReader reader, BulkOperationReturningProjection<T, TResult> projection, CancellationToken cancellationToken)
      where T : class
   {
      var results = new List<TResult>();

      while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
      {
         if (reader.IsDBNull(projection.ColumnNames.Count))
            throw new InvalidOperationException($"PostgreSQL returned a row of the upsert that matches no input entity by its key, so '{nameof(BulkOperationOutput<>.RowNumber)}' cannot be determined. The stored key differs from the staged key, for example because a BEFORE INSERT trigger or the column type of the target table changes the value. The rows are already written.");

         results.Add(projection.Read(reader));
      }

      return results;
   }

   private string RemoveStatementTerminator(string statement)
   {
      Debug.Assert(statement.EndsWith(_sqlGenerationHelper.StatementTerminator, StringComparison.Ordinal));

      return statement[..^_sqlGenerationHelper.StatementTerminator.Length];
   }

   // Repeats the lookup of CreateUpdateCommand and CreateInsertOrUpdateCommand, because the bulk operations without output must keep their code path.
   private static StoreObjectIdentifier GetStoreObject(IEntityType entityType)
   {
      return StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
             ?? throw new InvalidOperationException($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");
   }
}
