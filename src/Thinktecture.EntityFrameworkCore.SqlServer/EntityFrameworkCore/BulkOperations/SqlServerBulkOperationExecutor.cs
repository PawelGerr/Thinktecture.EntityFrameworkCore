using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ObjectPool;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;
using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// Executes bulk operations.
/// </summary>
[SuppressMessage("Usage", "EF1001:Internal EF Core API usage.")]
public sealed partial class SqlServerBulkOperationExecutor
   : IBulkInsertExecutor, ITempTableBulkInsertExecutor, IBulkUpdateExecutor,
     IBulkInsertOrUpdateExecutor, ITruncateTableExecutor
{
   private readonly DbContext _ctx;
   private readonly IDiagnosticsLogger<SqlServerDbLoggerCategory.BulkOperation> _logger;
   private readonly ISqlGenerationHelper _sqlGenerationHelper;
   private readonly ObjectPool<StringBuilder> _stringBuilderPool;

   /// <summary>
   /// Initializes new instance of <see cref="SqlServerBulkOperationExecutor"/>.
   /// </summary>
   /// <param name="ctx">Current database context.</param>
   /// <param name="logger">Logger.</param>
   /// <param name="sqlGenerationHelper">SQL generation helper.</param>
   /// <param name="stringBuilderPool">String builder pool.</param>
   public SqlServerBulkOperationExecutor(
      ICurrentDbContext ctx,
      IDiagnosticsLogger<SqlServerDbLoggerCategory.BulkOperation> logger,
      ISqlGenerationHelper sqlGenerationHelper,
      ObjectPool<StringBuilder> stringBuilderPool)
   {
      ArgumentNullException.ThrowIfNull(ctx);

      _ctx = ctx.Context;
      _logger = logger ?? throw new ArgumentNullException(nameof(logger));
      _sqlGenerationHelper = sqlGenerationHelper ?? throw new ArgumentNullException(nameof(sqlGenerationHelper));
      _stringBuilderPool = stringBuilderPool ?? throw new ArgumentNullException(nameof(stringBuilderPool));
   }

   /// <inheritdoc />
   IBulkInsertOptions IBulkInsertExecutor.CreateOptions(IEntityPropertiesProvider? propertiesToInsert)
   {
      return new SqlServerBulkInsertOptions { PropertiesToInsert = propertiesToInsert };
   }

   /// <inheritdoc />
   public IBulkInsertOptions CreateBulkInsertOptions(IEntityPropertiesProvider? propertiesToInsert = null)
   {
      return new SqlServerBulkInsertOptions { PropertiesToInsert = propertiesToInsert };
   }

   /// <inheritdoc />
   ITempTableBulkInsertOptions ITempTableBulkInsertExecutor.CreateOptions(IEntityPropertiesProvider? propertiesToInsert)
   {
      return new SqlServerTempTableBulkInsertOptions { PropertiesToInsert = propertiesToInsert };
   }

   /// <inheritdoc />
   IBulkUpdateOptions IBulkUpdateExecutor.CreateOptions(IEntityPropertiesProvider? propertiesToUpdate, IEntityPropertiesProvider? keyProperties)
   {
      return new SqlServerBulkUpdateOptions
             {
                PropertiesToUpdate = propertiesToUpdate,
                KeyProperties = keyProperties
             };
   }

   /// <inheritdoc />
   IBulkInsertOrUpdateOptions IBulkInsertOrUpdateExecutor.CreateOptions(
      IEntityPropertiesProvider? propertiesToInsert,
      IEntityPropertiesProvider? propertiesToUpdate,
      IEntityPropertiesProvider? keyProperties)
   {
      return new SqlServerBulkInsertOrUpdateOptions
             {
                PropertiesToInsert = propertiesToInsert,
                PropertiesToUpdate = propertiesToUpdate,
                KeyProperties = keyProperties
             };
   }

   /// <inheritdoc />
   public Task<int> BulkInsertAsync<T>(
      IEnumerable<T> entities,
      IBulkInsertOptions options,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqlServerBulkInsertOptions sqlServerOptions)
         sqlServerOptions = new SqlServerBulkInsertOptions(options);

      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();

      return BulkInsertAsync(entityType, entities, sqlServerOptions.TableNameProvider, sqlServerOptions, SqlServerBulkOperationContextFactoryForEntities.Instance, cancellationToken);
   }

   private async Task<int> BulkInsertAsync<T>(
      IEntityType entityType,
      IEnumerable<T> entitiesOrValues,
      IBulkOperationTableNameProvider tableNameProvider,
      SqlServerBulkInsertOptions options,
      ISqlServerBulkOperationContextFactory bulkOperationContextFactory,
      CancellationToken cancellationToken = default)
   {
      ArgumentNullException.ThrowIfNull(entitiesOrValues);

      var properties = options.PropertiesToInsert.DeterminePropertiesForInsert(entityType, null);
      properties.EnsureNoSeparateOwnedTypesInsideCollectionOwnedType();

      var tableName = tableNameProvider.GetValidTableName(entityType);
      var ctx = bulkOperationContextFactory.CreateForBulkInsert(_ctx, entityType, options, properties);

      return await BulkInsertAsync(entitiesOrValues, tableName.Schema, tableName.Name, ctx, tableNameProvider, cancellationToken);
   }

   private async Task<int> BulkInsertAsync<T>(
      IEnumerable<T> entitiesOrValues,
      string? schema,
      string tableName,
      ISqlServerBulkOperationContext ctx,
      IBulkOperationTableNameProvider tableNameProvider,
      CancellationToken cancellationToken)
   {
      using var reader = ctx.CreateReader(entitiesOrValues);
      using var bulkCopy = CreateSqlBulkCopy(ctx.Connection, ctx.Transaction, schema, tableName, ctx.Options);

      var columns = SetColumnMappings(bulkCopy, reader);
      int numberOfInsertedRows;

      await _ctx.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

      try
      {
         LogInserting(_logger.Logger, ctx.Options.SqlBulkCopyOptions, bulkCopy.BulkCopyTimeout, bulkCopy.BatchSize, bulkCopy.EnableStreaming, bulkCopy.DestinationTableName, columns);
         var stopwatch = Stopwatch.StartNew();

         await bulkCopy.WriteToServerAsync(reader, cancellationToken).ConfigureAwait(false);

         numberOfInsertedRows = reader.RowsRead;

         LogInserted(_logger.Logger, (long)stopwatch.Elapsed.TotalMilliseconds, ctx.Options.SqlBulkCopyOptions, bulkCopy.BulkCopyTimeout, bulkCopy.BatchSize, bulkCopy.EnableStreaming, bulkCopy.DestinationTableName, columns);

         if (ctx.HasExternalProperties)
         {
            var readEntities = reader.GetReadEntities();

            if (readEntities.Count != 0)
               numberOfInsertedRows += await BulkInsertSeparatedOwnedEntitiesAsync((IReadOnlyList<object>)readEntities, ctx, tableNameProvider, cancellationToken);
         }
      }
      finally
      {
         await _ctx.Database.CloseConnectionAsync().ConfigureAwait(false);
      }

      return numberOfInsertedRows;
   }

   private async Task<int> BulkInsertSeparatedOwnedEntitiesAsync(
      IReadOnlyList<object> parentEntities,
      ISqlServerBulkOperationContext parentBulkOperationContext,
      IBulkOperationTableNameProvider tableNameProvider,
      CancellationToken cancellationToken)
   {
      if (parentEntities.Count == 0)
         return 0;

      var numberOfInsertedRows = 0;

      foreach (var childContext in parentBulkOperationContext.GetChildren(parentEntities))
      {
         var tableName = tableNameProvider.GetValidTableName(childContext.EntityType);

         numberOfInsertedRows += await BulkInsertAsync(childContext.Entities, tableName.Schema, tableName.Name, childContext, tableNameProvider, cancellationToken).ConfigureAwait(false);
      }

      return numberOfInsertedRows;
   }

   private string SetColumnMappings(SqlBulkCopy bulkCopy, IEntityDataReader reader)
   {
      var columnsSb = _stringBuilderPool.Get();

      try
      {
         StoreObjectIdentifier? storeObject = null;

         for (var i = 0; i < reader.Properties.Count; i++)
         {
            var property = reader.Properties[i];

            storeObject ??= property.GetStoreObject();
            var columnName = property.GetColumnName(storeObject.Value);

            bulkCopy.ColumnMappings.Add(new SqlBulkCopyColumnMapping(i, columnName));

            if (columnsSb.Length > 0)
               columnsSb.Append(", ");

            columnsSb.Append(columnName).Append(' ').Append(property.Property.GetColumnType(storeObject.Value));
         }

         return columnsSb.ToString();
      }
      finally
      {
         _stringBuilderPool.Return(columnsSb);
      }
   }

   private SqlBulkCopy CreateSqlBulkCopy(SqlConnection sqlCon, SqlTransaction? sqlTx, string? schema, string tableName, SqlServerBulkInsertOptions sqlServerOptions)
   {
      var bulkCopy = new SqlBulkCopy(sqlCon, sqlServerOptions.SqlBulkCopyOptions, sqlTx)
                     {
                        DestinationTableName = _sqlGenerationHelper.DelimitIdentifier(tableName, schema),
                        EnableStreaming = sqlServerOptions.EnableStreaming
                     };

      if (sqlServerOptions.BulkCopyTimeout.HasValue)
         bulkCopy.BulkCopyTimeout = (int)sqlServerOptions.BulkCopyTimeout.Value.TotalSeconds;

      if (sqlServerOptions.BatchSize.HasValue)
         bulkCopy.BatchSize = sqlServerOptions.BatchSize.Value;

      return bulkCopy;
   }

   [LoggerMessage(EventId = 0,
                  Level = LogLevel.Debug,
                  Message = "Executing DbCommand [SqlBulkCopyOptions={SqlBulkCopyOptions}, BulkCopyTimeout={BulkCopyTimeout}, BatchSize={BatchSize}, EnableStreaming={EnableStreaming}]\nINSERT BULK {Table} ({Columns})")]
   private static partial void LogInserting(ILogger logger, SqlBulkCopyOptions sqlBulkCopyOptions, int bulkCopyTimeout, int batchSize, bool enableStreaming, string table, string columns);

   [LoggerMessage(EventId = 1,
                  Level = LogLevel.Information,
                  Message = "Executed DbCommand ({Duration}ms) [SqlBulkCopyOptions={SqlBulkCopyOptions}, BulkCopyTimeout={BulkCopyTimeout}, BatchSize={BatchSize}, EnableStreaming={EnableStreaming}]\nINSERT BULK {Table} ({Columns})")]
   private static partial void LogInserted(ILogger logger, long duration, SqlBulkCopyOptions sqlBulkCopyOptions, int bulkCopyTimeout, int batchSize, bool enableStreaming, string table, string columns);

   /// <inheritdoc />
   public Task<ITempTableQuery<TColumn1>> BulkInsertValuesIntoTempTableAsync<TColumn1>(
      IEnumerable<TColumn1> values,
      ITempTableBulkInsertOptions options,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(values);
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqlServerTempTableBulkInsertOptions sqlServerOptions)
         sqlServerOptions = new SqlServerTempTableBulkInsertOptions(options);

      return BulkInsertIntoTempTableAsync<TColumn1, TempTable<TColumn1>>(values,
                                                                         sqlServerOptions,
                                                                         SqlServerBulkOperationContextFactoryForValues.Instance,
                                                                         query => query.Select(t => t.Column1),
                                                                         cancellationToken);
   }

   /// <inheritdoc />
   public Task<ITempTableQuery<T>> BulkInsertIntoTempTableAsync<T>(
      IEnumerable<T> entities,
      ITempTableBulkInsertOptions options,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqlServerTempTableBulkInsertOptions sqlServerOptions)
         sqlServerOptions = new SqlServerTempTableBulkInsertOptions(options);

      return BulkInsertIntoTempTableAsync<T, T>(entities,
                                                sqlServerOptions,
                                                SqlServerBulkOperationContextFactoryForEntities.Instance,
                                                static query => query,
                                                cancellationToken);
   }

   private async Task<ITempTableQuery<T>> BulkInsertIntoTempTableAsync<T, TEntity>(
      IEnumerable<T> entitiesOrValues,
      SqlServerTempTableBulkInsertOptions options,
      ISqlServerBulkOperationContextFactory bulkOperationContextFactory,
      Func<IQueryable<TEntity>, IQueryable<T>> projection,
      CancellationToken cancellationToken)
      where TEntity : class
   {
      var type = typeof(TEntity);
      var entityTypeName = EntityNameProvider.GetTempTableName(type);
      var entityType = _ctx.Model.GetEntityType(entityTypeName, type);

      var tempTableCreationOptions = options.GetTempTableCreationOptions();
      var primaryKeyCreation = tempTableCreationOptions.PrimaryKeyCreation; // keep this one in a local variable because we may change it in the next line

      if (options.MomentOfPrimaryKeyCreation == MomentOfSqlServerPrimaryKeyCreation.AfterBulkInsert)
         tempTableCreationOptions.PrimaryKeyCreation = IPrimaryKeyPropertiesProvider.None;

      var tempTableCreator = _ctx.GetService<ISqlServerTempTableCreator>();
      var tempTableReference = await tempTableCreator.CreateTempTableAsync(entityType, tempTableCreationOptions, cancellationToken).ConfigureAwait(false);

      try
      {
         var bulkInsertOptions = options.GetBulkInsertOptions();
         // The user options may carry a TableNameProvider. It is never applied to the temp table.
         var numberOfInsertedRows = await BulkInsertAsync(entityType, entitiesOrValues, IBulkOperationTableNameProvider.ForRootEntity(tempTableReference.Name), bulkInsertOptions, bulkOperationContextFactory, cancellationToken).ConfigureAwait(false);

         if (options.MomentOfPrimaryKeyCreation == MomentOfSqlServerPrimaryKeyCreation.AfterBulkInsert)
         {
            tempTableCreationOptions.PrimaryKeyCreation = primaryKeyCreation;

            var tempTableProperties = tempTableCreationOptions.PropertiesToInclude.DeterminePropertiesForTempTable(entityType);
            var keyProperties = tempTableCreationOptions.PrimaryKeyCreation.GetPrimaryKeyProperties(entityType, tempTableProperties);
            await tempTableCreator.CreatePrimaryKeyAsync(_ctx, keyProperties, tempTableReference.Name, tempTableCreationOptions.TruncateTableIfExists, cancellationToken).ConfigureAwait(false);
         }

         var dbSet = entityType.Name == entityTypeName
                        ? _ctx.Set<TEntity>(entityTypeName)
                        : _ctx.Set<TEntity>();

         var query = dbSet.FromTempTable(new TempTableInfo(tempTableReference.Name));

         var pk = entityType.FindPrimaryKey();

         if (pk is not null && pk.Properties.Count != 0)
            query = query.AsNoTracking();

         return new TempTableQuery<T>(projection(query), tempTableReference, numberOfInsertedRows);
      }
      catch (Exception)
      {
         await tempTableReference.DisposeAsync().ConfigureAwait(false);
         throw;
      }
   }

   /// <inheritdoc />
   public Task BulkInsertValuesIntoTempTableAsync<TColumn1>(
      IEnumerable<TColumn1> values,
      ITempTableReference tempTable,
      ITempTableBulkInsertOptions? options,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(values);
      ArgumentNullException.ThrowIfNull(tempTable);

      if (options is not SqlServerTempTableBulkInsertOptions sqlServerOptions)
         sqlServerOptions = new SqlServerTempTableBulkInsertOptions(options);

      return BulkInsertIntoTempTableAsync<TColumn1, TempTable<TColumn1>>(values,
                                                                         tempTable,
                                                                         sqlServerOptions.GetBulkInsertOptions(),
                                                                         SqlServerBulkOperationContextFactoryForValues.Instance,
                                                                         cancellationToken);
   }

   /// <inheritdoc />
   public Task BulkInsertValuesIntoTempTableAsync<TColumn1>(
      IEnumerable<TColumn1> values,
      ITempTableReference tempTable,
      IBulkInsertOptions? options,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(values);
      ArgumentNullException.ThrowIfNull(tempTable);

      return BulkInsertIntoTempTableAsync<TColumn1, TempTable<TColumn1>>(values,
                                                                         tempTable,
                                                                         options,
                                                                         SqlServerBulkOperationContextFactoryForValues.Instance,
                                                                         cancellationToken);
   }

   /// <inheritdoc />
   public Task BulkInsertIntoTempTableAsync<T>(
      IEnumerable<T> entities,
      ITempTableReference tempTable,
      ITempTableBulkInsertOptions? options,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(tempTable);

      if (options is not SqlServerTempTableBulkInsertOptions sqlServerOptions)
         sqlServerOptions = new SqlServerTempTableBulkInsertOptions(options);

      return BulkInsertIntoTempTableAsync<T, T>(entities,
                                                tempTable,
                                                sqlServerOptions.GetBulkInsertOptions(),
                                                SqlServerBulkOperationContextFactoryForEntities.Instance,
                                                cancellationToken);
   }

   /// <inheritdoc />
   public Task BulkInsertIntoTempTableAsync<T>(
      IEnumerable<T> entities,
      ITempTableReference tempTable,
      IBulkInsertOptions? options,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(tempTable);

      return BulkInsertIntoTempTableAsync<T, T>(entities,
                                                tempTable,
                                                options,
                                                SqlServerBulkOperationContextFactoryForEntities.Instance,
                                                cancellationToken);
   }

   private async Task BulkInsertIntoTempTableAsync<T, TEntity>(
      IEnumerable<T> entitiesOrValues,
      ITempTableReference tempTable,
      IBulkInsertOptions? options,
      ISqlServerBulkOperationContextFactory bulkOperationContextFactory,
      CancellationToken cancellationToken)
      where TEntity : class
   {
      var type = typeof(TEntity);
      var entityTypeName = EntityNameProvider.GetTempTableName(type);
      var entityType = _ctx.Model.GetEntityType(entityTypeName, type);

      if (options is not SqlServerBulkInsertOptions sqlServerOptions)
         sqlServerOptions = new SqlServerBulkInsertOptions(options);

      // The user options may carry a TableNameProvider. It is never applied to the temp table.
      await BulkInsertAsync(entityType, entitiesOrValues, IBulkOperationTableNameProvider.ForRootEntity(tempTable.Name), sqlServerOptions, bulkOperationContextFactory, cancellationToken).ConfigureAwait(false);
   }

   /// <inheritdoc />
   public async Task TruncateTableAsync<T>(CancellationToken cancellationToken = default)
      where T : class
   {
      await TruncateTableAsync(typeof(T), cancellationToken);
   }

   /// <inheritdoc />
   public async Task TruncateTableAsync(Type type, CancellationToken cancellationToken = default)
   {
      var entityType = _ctx.Model.GetEntityType(type);
      var tableName = entityType.GetTableName() ?? throw new InvalidOperationException($"The entity '{entityType.Name}' has no table name.");

      var tableIdentifier = _sqlGenerationHelper.DelimitIdentifier(tableName, entityType.GetSchema());
      var truncateStatement = $"TRUNCATE TABLE {tableIdentifier};";

      await BulkOperationsSqlExecutor.ExecuteNonQueryAsync(_ctx.Database, truncateStatement, cancellationToken);
   }

   /// <inheritdoc />
   public async Task<int> BulkUpdateAsync<T>(
      IEnumerable<T> entities,
      IBulkUpdateOptions options,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqlServerBulkUpdateOptions sqlServerOptions)
         sqlServerOptions = new SqlServerBulkUpdateOptions(options);

      return await BulkUpdateAsync(entities, sqlServerOptions, null, ExecuteMergeAsync, cancellationToken);
   }

   private Task<int> ExecuteMergeAsync(string mergeStatement, CancellationToken cancellationToken)
   {
      return BulkOperationsSqlExecutor.ExecuteNonQueryAsync(_ctx.Database, mergeStatement, cancellationToken);
   }

   private async Task<TResult> BulkUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkUpdateOptions options,
      SqlServerMergeOutputSql? output,
      Func<string, CancellationToken, Task<TResult>> executeMergeAsync,
      CancellationToken cancellationToken)
      where T : class
   {
      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var propertiesForUpdate = options.PropertiesToUpdate.DeterminePropertiesForUpdate(entityType, true);

      if (propertiesForUpdate.Count == 0)
         throw new ArgumentException("The number of properties to update cannot be 0.");

      var tableName = options.TableNameProvider.GetValidTableName(entityType);

      var tempTableOptions = options.GetTempTableBulkInsertOptions();
      await using var tempTable = await BulkInsertIntoTempTableAsync(entities, tempTableOptions, cancellationToken);

      var mergeStatement = CreateMergeCommand(entityType, tableName.Schema, tableName.Name, tempTable.Name, options, null, propertiesForUpdate, options.KeyProperties.DetermineKeyProperties(entityType), output);

      return await executeMergeAsync(mergeStatement, cancellationToken);
   }

   /// <inheritdoc />
   public async Task<int> BulkInsertOrUpdateAsync<T>(
      IEnumerable<T> entities,
      IBulkInsertOrUpdateOptions options,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqlServerBulkInsertOrUpdateOptions sqlServerOptions)
         sqlServerOptions = new SqlServerBulkInsertOrUpdateOptions(options);

      return await BulkInsertOrUpdateAsync(entities, sqlServerOptions, null, ExecuteMergeAsync, cancellationToken);
   }

   private async Task<TResult> BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkInsertOrUpdateOptions options,
      SqlServerMergeOutputSql? output,
      Func<string, CancellationToken, Task<TResult>> executeMergeAsync,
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
      await using var tempTable = await BulkInsertIntoTempTableAsync(entities, tempTableOptions, cancellationToken);

      var mergeStatement = CreateMergeCommand(entityType, tableName.Schema, tableName.Name, tempTable.Name, options, propertiesForInsert, propertiesForUpdate, options.KeyProperties.DetermineKeyProperties(entityType), output);

      return await executeMergeAsync(mergeStatement, cancellationToken);
   }

   private string CreateMergeCommand<T>(
      IEntityType entityType,
      string? schema,
      string tableName,
      string sourceTempTableName,
      T options,
      IReadOnlyList<PropertyWithNavigations>? propertiesToInsert,
      IReadOnlyList<PropertyWithNavigations> propertiesToUpdate,
      IReadOnlyList<IProperty> keyProperties,
      SqlServerMergeOutputSql? output)
      where T : ISqlServerMergeOperationOptions
   {
      var sb = _stringBuilderPool.Get();

      try
      {
         var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                           ?? throw new Exception($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");

         if (output is not null)
            sb.AppendLine(output.Declaration);

         sb.Append("MERGE INTO ")
           .Append(_sqlGenerationHelper.DelimitIdentifier(tableName, schema));

         if (options.MergeTableHints.Count != 0)
         {
            sb.Append(" WITH (");

            for (var i = 0; i < options.MergeTableHints.Count; i++)
            {
               if (i != 0)
                  sb.Append(", ");

               sb.Append(options.MergeTableHints[i]);
            }

            sb.Append(")");
         }

         sb.AppendLine(" AS d")
           .Append("USING ")
           .Append(_sqlGenerationHelper.DelimitIdentifier(sourceTempTableName))
           .Append(" AS s ON ");

         var isFirstIteration = true;

         foreach (var property in keyProperties)
         {
            if (!isFirstIteration)
               sb.AppendLine(" AND ");

            var columnName = property.GetColumnName(storeObject)
                             ?? throw new Exception($"The property '{property.Name}' has no column name.");
            var escapedColumnName = _sqlGenerationHelper.DelimitIdentifier(columnName);

            sb.Append("(d.").Append(escapedColumnName).Append(" = s.").Append(escapedColumnName);

            if (property.IsNullable)
               sb.Append(" OR d.").Append(escapedColumnName).Append(" IS NULL AND s.").Append(escapedColumnName).Append(" IS NULL");

            sb.Append(")");
            isFirstIteration = false;
         }

         isFirstIteration = true;

         foreach (var property in propertiesToUpdate.Select(p => p.Property).Except(keyProperties))
         {
            if (!isFirstIteration)
            {
               sb.Append(", ");
            }
            else
            {
               sb.AppendLine()
                 .AppendLine("WHEN MATCHED THEN")
                 .Append("\tUPDATE SET ");
            }

            var columnName = property.GetColumnName(storeObject)
                             ?? throw new Exception($"The property '{property.Name}' has no column name.");
            var escapedColumnName = _sqlGenerationHelper.DelimitIdentifier(columnName);

            sb.Append("d.").Append(escapedColumnName).Append(" = s.").Append(escapedColumnName);
            isFirstIteration = false;
         }

         if (propertiesToInsert is not null)
         {
            sb.AppendLine()
              .AppendLine("WHEN NOT MATCHED THEN")
              .Append("\tINSERT (");

            isFirstIteration = true;

            foreach (var property in propertiesToInsert)
            {
               if (!isFirstIteration)
                  sb.Append(", ");

               var columnName = property.GetColumnName(storeObject);
               var escapedColumnName = _sqlGenerationHelper.DelimitIdentifier(columnName);

               sb.Append(escapedColumnName);
               isFirstIteration = false;
            }

            sb.AppendLine(")")
              .Append("\tVALUES (");

            isFirstIteration = true;

            foreach (var property in propertiesToInsert)
            {
               if (!isFirstIteration)
                  sb.Append(", ");

               var columnName = property.GetColumnName(storeObject);
               var escapedColumnName = _sqlGenerationHelper.DelimitIdentifier(columnName);

               sb.Append("s.").Append(escapedColumnName);
               isFirstIteration = false;
            }

            sb.Append(")");
         }

         if (output is not null)
            sb.AppendLine().Append(output.OutputClause);

         sb.Append(_sqlGenerationHelper.StatementTerminator);

         if (output is not null)
            sb.AppendLine().Append(output.Select);

         return sb.ToString();
      }
      finally
      {
         _stringBuilderPool.Return(sb);
      }
   }

   /// <summary>
   /// Performs a query-based bulk update, joining the target table to a source query using the specified keys
   /// and updating columns via <paramref name="setPropertyCalls"/>.
   /// </summary>
   public async Task<int> BulkUpdateAsync<TTarget, TSource, TResult>(
      IQueryable<TSource> sourceQuery,
      Expression<Func<TTarget, TResult?>> targetKeySelector,
      Expression<Func<TSource, TResult?>> sourceKeySelector,
      Func<SetPropertyBuilder<TTarget, TSource>, SetPropertyBuilder<TTarget, TSource>> setPropertyCalls,
      Expression<Func<TTarget, TSource, bool>>? filter = null,
      SqlServerBulkUpdateFromQueryOptions? options = null,
      CancellationToken cancellationToken = default)
      where TTarget : class
      where TSource : class
   {
      ArgumentNullException.ThrowIfNull(sourceQuery);
      ArgumentNullException.ThrowIfNull(targetKeySelector);
      ArgumentNullException.ThrowIfNull(sourceKeySelector);
      ArgumentNullException.ThrowIfNull(setPropertyCalls);

      var setClauseBuilder = setPropertyCalls(new SetPropertyBuilder<TTarget, TSource>());

      if (setClauseBuilder.Entries.Count == 0)
         throw new ArgumentException("At least one property assignment is required.", nameof(setPropertyCalls));

      var targetKeyMembers = targetKeySelector.ExtractMembers();
      var sourceKeyMembers = sourceKeySelector.ExtractMembers();

      if (targetKeyMembers.Count != sourceKeyMembers.Count)
         throw new ArgumentException($"The number of target key properties ({targetKeyMembers.Count}) must match the number of source key properties ({sourceKeyMembers.Count}).");

      var translator = new EfCoreValueExpressionTranslator(_ctx);
      var (command, parameterValues) = translator.TranslateUpdateFromQuery(sourceQuery,
                                                                           targetKeySelector,
                                                                           sourceKeySelector,
                                                                           setClauseBuilder.Entries,
                                                                           filter,
                                                                           options?.TableNameProvider ?? IBulkOperationTableNameProvider.Default);

      return await translator.ExecuteNonQueryAsync(command, parameterValues, cancellationToken);
   }

   /// <summary>
   /// Performs a bulk insert using a server-side query as the source.
   /// </summary>
   /// <param name="sourceQuery">The source query providing insert values.</param>
   /// <param name="mapPropertyCalls">A function configuring the column mappings.</param>
   /// <param name="options">Optional settings to override the target table name or schema.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="TTarget">The target entity type.</typeparam>
   /// <typeparam name="TSource">The source entity type.</typeparam>
   /// <returns>The number of rows affected.</returns>
   public async Task<int> BulkInsertAsync<TTarget, TSource>(
      IQueryable<TSource> sourceQuery,
      Func<InsertPropertyBuilder<TTarget, TSource>, InsertPropertyBuilder<TTarget, TSource>> mapPropertyCalls,
      SqlServerBulkInsertFromQueryOptions? options = null,
      CancellationToken cancellationToken = default)
      where TTarget : class
      where TSource : class
   {
      ArgumentNullException.ThrowIfNull(sourceQuery);
      ArgumentNullException.ThrowIfNull(mapPropertyCalls);

      var builder = mapPropertyCalls(new InsertPropertyBuilder<TTarget, TSource>());

      if (builder.Entries.Count == 0)
         throw new ArgumentException("At least one column mapping is required.", nameof(mapPropertyCalls));

      var translator = new EfCoreValueExpressionTranslator(_ctx);
      var (command, parameterValues) = translator.TranslateInsertFromQuery<TTarget, TSource>(
                                                                                                      sourceQuery,
                                                                                                      builder.Entries,
                                                                                                      options?.TableNameProvider ?? IBulkOperationTableNameProvider.Default);

      return await translator.ExecuteNonQueryAsync(command, parameterValues, cancellationToken);
   }
}
