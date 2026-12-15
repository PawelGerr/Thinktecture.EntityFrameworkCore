using System.Data.Common;
using System.Diagnostics;
using System.Linq.Expressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

public sealed partial class SqlServerBulkOperationExecutor
{
   /// <summary>
   /// Updates existing rows and inserts the missing ones (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <remarks>
   /// If the target table has an enabled trigger, then the model must declare a trigger for the table of the entity with <c>ToTable(table => table.HasTrigger("..."))</c> or set <c>ToTable(table => table.UseSqlOutputClause(false))</c>, as for <c>SaveChanges</c>.
   /// The rows are then returned through a table variable.
   /// Otherwise SQL Server rejects the statement with error 334 before a row is written.
   /// </remarks>
   /// <param name="entities">Entities to insert or update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.New.Id, OldName = row.Old == null ? null : row.Old.Name, row.Action }</c>. Only the properties that the expression reads and the properties that are bound to constructor parameters are returned by the database.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per inserted or updated row. The order is not defined, it is not the order of <paramref name="entities"/>. Read <see cref="BulkOperationOutput{T}.RowNumber"/> to assign a result to its input entity.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column, uses a whole entity that has a complex property or an owned type in the same table, or uses <see cref="BulkOperationOutput{T}.RowNumber"/> although a property is mapped to the column <c>__ThinktectureRowNumber</c>.</exception>
   /// <exception cref="InvalidOperationException">A whole entity is read, the entity type is abstract, and the database returns a discriminator value that belongs to no concrete type of its hierarchy. The rows are already written when this exception is thrown.</exception>
   public Task<List<TResult>> BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkInsertOrUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var plan = SqlServerMergeOutputPlan<T, TResult>.Create(_ctx, entityType, output, _ctx.GetService<BulkOperationOutputDelegateCache>());

      if (plan.UsesRowNumber)
         BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, GetStoreObject(entityType), StringComparison.OrdinalIgnoreCase);

      return BulkInsertOrUpdateWithOutputAsync(entities, options, plan.UsesRowNumber, () => CreateMergeOutputSql(entityType, plan.NewColumns, plan.OldColumns, true, plan.UsesRowNumber), plan.ReadAsync, cancellationToken);
   }

   /// <summary>
   /// Updates existing rows (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <remarks>
   /// If the target table has an enabled trigger, then the model must declare a trigger for the table of the entity with <c>ToTable(table => table.HasTrigger("..."))</c> or set <c>ToTable(table => table.UseSqlOutputClause(false))</c>, as for <c>SaveChanges</c>.
   /// The rows are then returned through a table variable.
   /// Otherwise SQL Server rejects the statement with error 334 before a row is written.
   /// </remarks>
   /// <param name="entities">Entities to update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.New.Id, OldName = row.Old!.Name }</c>. Only the properties that the expression reads and the properties that are bound to constructor parameters are returned by the database.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per updated row. The order is not defined, it is not the order of <paramref name="entities"/>. Read <see cref="BulkOperationOutput{T}.RowNumber"/> to assign a result to its input entity.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column, uses a whole entity that has a complex property or an owned type in the same table, or uses <see cref="BulkOperationOutput{T}.RowNumber"/> although a property is mapped to the column <c>__ThinktectureRowNumber</c>.</exception>
   /// <exception cref="InvalidOperationException">A whole entity is read, the entity type is abstract, and the database returns a discriminator value that belongs to no concrete type of its hierarchy. The rows are already written when this exception is thrown.</exception>
   public Task<List<TResult>> BulkUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var plan = SqlServerMergeOutputPlan<T, TResult>.Create(_ctx, entityType, output, _ctx.GetService<BulkOperationOutputDelegateCache>());

      if (plan.UsesRowNumber)
         BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, GetStoreObject(entityType), StringComparison.OrdinalIgnoreCase);

      return BulkUpdateWithOutputAsync(entities, options, plan.UsesRowNumber, () => CreateMergeOutputSql(entityType, plan.NewColumns, plan.OldColumns, true, plan.UsesRowNumber), plan.ReadAsync, cancellationToken);
   }

   /// <inheritdoc />
   Task<List<TResult>> IBulkInsertOrUpdateExecutor.BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkInsertOrUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      if (options is not SqlServerBulkInsertOrUpdateOptions sqlServerOptions)
         sqlServerOptions = new SqlServerBulkInsertOrUpdateOptions(options);

      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var projection = BulkOperationReturningProjection<T, TResult>.Create(_ctx, entityType, output, _ctx.GetService<BulkOperationOutputDelegateCache>());

      if (projection.UsesRowNumber)
         BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, GetStoreObject(entityType), StringComparison.OrdinalIgnoreCase);

      return BulkInsertOrUpdateWithOutputAsync(entities, sqlServerOptions, projection.UsesRowNumber, () => CreateMergeOutputSql(entityType, projection.Columns, null, false, projection.UsesRowNumber), projection.ReadAllAsync, cancellationToken);
   }

   /// <inheritdoc />
   Task<List<TResult>> IBulkUpdateExecutor.BulkUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      if (options is not SqlServerBulkUpdateOptions sqlServerOptions)
         sqlServerOptions = new SqlServerBulkUpdateOptions(options);

      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var projection = BulkOperationReturningProjection<T, TResult>.Create(_ctx, entityType, output, _ctx.GetService<BulkOperationOutputDelegateCache>());

      if (projection.UsesRowNumber)
         BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, GetStoreObject(entityType), StringComparison.OrdinalIgnoreCase);

      return BulkUpdateWithOutputAsync(entities, sqlServerOptions, projection.UsesRowNumber, () => CreateMergeOutputSql(entityType, projection.Columns, null, false, projection.UsesRowNumber), projection.ReadAllAsync, cancellationToken);
   }

   private SqlServerMergeOutputSql CreateMergeOutputSql(
      IEntityType entityType,
      IReadOnlyList<BulkOperationOutputColumn>? newColumns,
      IReadOnlyList<BulkOperationOutputColumn>? oldColumns,
      bool includeAction,
      bool includeRowNumber)
   {
      var storeObject = GetStoreObject(entityType);

      // The setting is read from the table and not from the entity type, because another entity type of the table can declare the trigger.
      // The table of the model decides, also if the TableNameProvider redirects the target.
      var table = entityType.GetTableMappings().First(mapping => mapping.Table.Name == storeObject.Name && mapping.Table.Schema == storeObject.Schema).Table;

      return SqlServerMergeOutputSql.Create(_sqlGenerationHelper, _stringBuilderPool, () => _ctx.GetService<IDesignTimeModel>().Model, storeObject, newColumns, oldColumns, includeAction, !table.IsSqlOutputClauseUsed(), includeRowNumber);
   }

   private static StoreObjectIdentifier GetStoreObject(IEntityType entityType)
   {
      return StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
             ?? throw new InvalidOperationException($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");
   }

   private async Task<List<TResult>> BulkUpdateWithOutputAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkUpdateOptions options,
      bool withRowNumber,
      Func<SqlServerMergeOutputSql> createSql,
      Func<DbDataReader, CancellationToken, Task<List<TResult>>> readAsync,
      CancellationToken cancellationToken)
      where T : class
   {
      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var propertiesForUpdate = options.PropertiesToUpdate.DeterminePropertiesForUpdate(entityType, true);

      if (propertiesForUpdate.Count == 0)
         throw new ArgumentException("The number of properties to update cannot be 0.");

      var tableName = options.TableNameProvider.GetValidTableName(entityType);

      var tempTableOptions = options.GetTempTableBulkInsertOptions();
      await using var tempTable = withRowNumber
                                     ? await BulkInsertIntoTempTableWithRowNumberAsync(entities, tempTableOptions, cancellationToken)
                                     : await BulkInsertIntoTempTableAsync(entities, tempTableOptions, cancellationToken);

      var mergeStatement = CreateMergeCommand(entityType, tableName.Schema, tableName.Name, tempTable.Name, options, null, propertiesForUpdate, options.KeyProperties.DetermineKeyProperties(entityType), createSql());

      return await BulkOperationsSqlExecutor.ExecuteReaderAsync(_ctx.Database, mergeStatement, readAsync, cancellationToken);
   }

   private async Task<List<TResult>> BulkInsertOrUpdateWithOutputAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkInsertOrUpdateOptions options,
      bool withRowNumber,
      Func<SqlServerMergeOutputSql> createSql,
      Func<DbDataReader, CancellationToken, Task<List<TResult>>> readAsync,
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
      await using var tempTable = withRowNumber
                                     ? await BulkInsertIntoTempTableWithRowNumberAsync(entities, tempTableOptions, cancellationToken)
                                     : await BulkInsertIntoTempTableAsync(entities, tempTableOptions, cancellationToken);

      var mergeStatement = CreateMergeCommand(entityType, tableName.Schema, tableName.Name, tempTable.Name, options, propertiesForInsert, propertiesForUpdate, options.KeyProperties.DetermineKeyProperties(entityType), createSql());

      return await BulkOperationsSqlExecutor.ExecuteReaderAsync(_ctx.Database, mergeStatement, readAsync, cancellationToken);
   }

   // Creates and fills the staging table like BulkInsertIntoTempTableAsync and adds the position of each entity.
   // The code is repeated, because the bulk operations without RowNumber must keep their code path.
   private async Task<ITempTableReference> BulkInsertIntoTempTableWithRowNumberAsync<T>(
      IEnumerable<T> entities,
      SqlServerTempTableBulkOperationOptions options,
      CancellationToken cancellationToken)
      where T : class
   {
      var type = typeof(T);
      var entityType = _ctx.Model.GetEntityType(EntityNameProvider.GetTempTableName(type), type);

      var tempTableCreationOptions = options.GetTempTableCreationOptions();
      var primaryKeyCreation = tempTableCreationOptions.PrimaryKeyCreation; // keep this one in a local variable because we may change it in the next line

      if (options.MomentOfPrimaryKeyCreation == MomentOfSqlServerPrimaryKeyCreation.AfterBulkInsert)
         tempTableCreationOptions.PrimaryKeyCreation = IPrimaryKeyPropertiesProvider.None;

      // The column is nullable, because a later call without RowNumber can reuse the table and does not fill the column.
      tempTableCreationOptions.AdditionalColumnDefinition = $"{_sqlGenerationHelper.DelimitIdentifier(BulkOperationOutputRowNumber.ColumnName)} int NULL";

      var tempTableCreator = _ctx.GetService<ISqlServerTempTableCreator>();
      var tempTableReference = await tempTableCreator.CreateTempTableAsync(entityType, tempTableCreationOptions, cancellationToken).ConfigureAwait(false);

      try
      {
         await BulkInsertWithRowNumberAsync(entityType, entities, tempTableReference.Name, options.GetBulkInsertOptions(), cancellationToken).ConfigureAwait(false);

         if (options.MomentOfPrimaryKeyCreation == MomentOfSqlServerPrimaryKeyCreation.AfterBulkInsert)
         {
            tempTableCreationOptions.PrimaryKeyCreation = primaryKeyCreation;

            var tempTableProperties = tempTableCreationOptions.PropertiesToInclude.DeterminePropertiesForTempTable(entityType);
            var keyProperties = tempTableCreationOptions.PrimaryKeyCreation.GetPrimaryKeyProperties(entityType, tempTableProperties);
            await tempTableCreator.CreatePrimaryKeyAsync(_ctx, keyProperties, tempTableReference.Name, tempTableCreationOptions.TruncateTableIfExists, cancellationToken).ConfigureAwait(false);
         }

         return tempTableReference;
      }
      catch (Exception)
      {
         await tempTableReference.DisposeAsync().ConfigureAwait(false);
         throw;
      }
   }

   // Repeats the private BulkInsertAsync of the bulk insert, with the position as the last field of the reader. A change of that method must be repeated here.
   private async Task BulkInsertWithRowNumberAsync<T>(
      IEntityType entityType,
      IEnumerable<T> entities,
      string tempTableName,
      SqlServerBulkInsertOptions options,
      CancellationToken cancellationToken)
      where T : class
   {
      var properties = options.PropertiesToInsert.DeterminePropertiesForInsert(entityType, null);
      properties.EnsureNoSeparateOwnedTypesInsideCollectionOwnedType();

      var ctx = SqlServerBulkOperationContextFactoryForEntities.Instance.CreateForBulkInsert(_ctx, entityType, options, properties);

      using var reader = ctx.CreateReader(entities);
      using var bulkCopy = CreateSqlBulkCopy(ctx.Connection, ctx.Transaction, null, tempTableName, options);

      var columns = $"{SetColumnMappings(bulkCopy, reader)}, {BulkOperationOutputRowNumber.ColumnName} int";
      bulkCopy.ColumnMappings.Add(new SqlBulkCopyColumnMapping(reader.Properties.Count, BulkOperationOutputRowNumber.ColumnName));

      await _ctx.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

      try
      {
         LogInserting(_logger.Logger, options.SqlBulkCopyOptions, bulkCopy.BulkCopyTimeout, bulkCopy.BatchSize, bulkCopy.EnableStreaming, bulkCopy.DestinationTableName, columns);
         var stopwatch = Stopwatch.StartNew();

         await bulkCopy.WriteToServerAsync(new SqlServerRowNumberDataReader(reader), cancellationToken).ConfigureAwait(false);

         LogInserted(_logger.Logger, (long)stopwatch.Elapsed.TotalMilliseconds, options.SqlBulkCopyOptions, bulkCopy.BulkCopyTimeout, bulkCopy.BatchSize, bulkCopy.EnableStreaming, bulkCopy.DestinationTableName, columns);

         if (ctx.HasExternalProperties)
         {
            var readEntities = reader.GetReadEntities();

            // The table name provider rejects separately mapped owned types, because a temp table holds the rows of the entity only.
            if (readEntities.Count != 0)
               await BulkInsertSeparatedOwnedEntitiesAsync(readEntities, ctx, IBulkOperationTableNameProvider.ForRootEntity(tempTableName), cancellationToken).ConfigureAwait(false);
         }
      }
      finally
      {
         await _ctx.Database.CloseConnectionAsync().ConfigureAwait(false);
      }
   }
}
