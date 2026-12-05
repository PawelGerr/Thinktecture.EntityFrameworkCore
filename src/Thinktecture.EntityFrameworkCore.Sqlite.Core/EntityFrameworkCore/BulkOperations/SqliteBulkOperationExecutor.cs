using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Text;
using Microsoft.Data.Sqlite;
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
// ReSharper disable once ClassNeverInstantiated.Global
[SuppressMessage("Usage", "EF1001:Internal EF Core API usage.")]
public sealed partial class SqliteBulkOperationExecutor
   : IBulkInsertExecutor, ITempTableBulkInsertExecutor, IBulkUpdateExecutor,
     IBulkInsertOrUpdateExecutor, ITruncateTableExecutor, IBulkOperationOutputExecutor
{
   private readonly DbContext _ctx;
   private readonly IDiagnosticsLogger<SqliteDbLoggerCategory.BulkOperation> _logger;
   private readonly ISqlGenerationHelper _sqlGenerationHelper;
   private readonly ObjectPool<StringBuilder> _stringBuilderPool;

   /// <summary>
   /// Initializes new instance of <see cref="SqliteBulkOperationExecutor"/>.
   /// </summary>
   /// <param name="ctx">Current database context.</param>
   /// <param name="logger">Logger.</param>
   /// <param name="sqlGenerationHelper">SQL generation helper.</param>
   /// <param name="stringBuilderPool">String builder pool.</param>
   public SqliteBulkOperationExecutor(
      ICurrentDbContext ctx,
      IDiagnosticsLogger<SqliteDbLoggerCategory.BulkOperation> logger,
      ISqlGenerationHelper sqlGenerationHelper,
      ObjectPool<StringBuilder> stringBuilderPool)
   {
      ArgumentNullException.ThrowIfNull(ctx);

      _ctx = ctx.Context ?? throw new ArgumentNullException(nameof(ctx));
      _logger = logger ?? throw new ArgumentNullException(nameof(logger));
      _sqlGenerationHelper = sqlGenerationHelper ?? throw new ArgumentNullException(nameof(sqlGenerationHelper));
      _stringBuilderPool = stringBuilderPool ?? throw new ArgumentNullException(nameof(stringBuilderPool));
   }

   /// <inheritdoc />
   IBulkInsertOptions IBulkInsertExecutor.CreateOptions(IEntityPropertiesProvider? propertiesToInsert)
   {
      return new SqliteBulkInsertOptions { PropertiesToInsert = propertiesToInsert };
   }

   /// <inheritdoc />
   IBulkInsertOptions ITempTableBulkInsertExecutor.CreateBulkInsertOptions(IEntityPropertiesProvider? propertiesToInsert)
   {
      return new SqliteBulkInsertOptions { PropertiesToInsert = propertiesToInsert };
   }

   /// <inheritdoc />
   ITempTableBulkInsertOptions ITempTableBulkInsertExecutor.CreateOptions(IEntityPropertiesProvider? propertiesToInsert)
   {
      return new SqliteTempTableBulkInsertOptions { PropertiesToInsert = propertiesToInsert };
   }

   /// <inheritdoc />
   IBulkUpdateOptions IBulkUpdateExecutor.CreateOptions(IEntityPropertiesProvider? propertiesToUpdate, IEntityPropertiesProvider? keyProperties)
   {
      return new SqliteBulkUpdateOptions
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
      return new SqliteBulkInsertOrUpdateOptions
             {
                PropertiesToInsert = propertiesToInsert,
                PropertiesToUpdate = propertiesToUpdate,
                KeyProperties = keyProperties
             };
   }

   /// <inheritdoc />
   public async Task<int> BulkInsertAsync<T>(
      IEnumerable<T> entities,
      IBulkInsertOptions options,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqliteBulkInsertOptions sqliteOptions)
         sqliteOptions = new SqliteBulkInsertOptions(options);

      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();

      return await BulkInsertAsync(entityType,
                                   entities,
                                   sqliteOptions.TableNameProvider,
                                   sqliteOptions,
                                   SqliteBulkOperationContextFactoryForEntities.Instance,
                                   cancellationToken);
   }

   private async Task<int> BulkInsertAsync<T>(
      IEntityType entityType,
      IEnumerable<T> entitiesOrValues,
      IBulkOperationTableNameProvider tableNameProvider,
      SqliteBulkInsertOptions options,
      ISqliteBulkOperationContextFactory bulkOperationContextFactory,
      CancellationToken cancellationToken)
   {
      var properties = options.PropertiesToInsert.DeterminePropertiesForInsert(entityType, null);
      properties.EnsureNoSeparateOwnedTypesInsideCollectionOwnedType();

      var tableName = tableNameProvider.GetValidTableName(entityType);
      var ctx = bulkOperationContextFactory.CreateForBulkInsert(_ctx, entityType, options, properties);

      return await ExecuteBulkOperationAsync(entitiesOrValues, tableName.Schema, tableName.Name, ctx, tableNameProvider, null, cancellationToken);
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

      if (options is not SqliteBulkUpdateOptions sqliteOptions)
         sqliteOptions = new SqliteBulkUpdateOptions(options);

      return await BulkUpdateAsync(entities, sqliteOptions, null, cancellationToken);
   }

   private async Task<int> BulkUpdateAsync<T>(
      IEnumerable<T> entities,
      SqliteBulkUpdateOptions sqliteOptions,
      SqliteReturning? returning,
      CancellationToken cancellationToken)
      where T : class
   {
      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var propertiesToUpdate = sqliteOptions.PropertiesToUpdate.DeterminePropertiesForUpdate(entityType, null);
      var tableNameProvider = sqliteOptions.TableNameProvider;
      var tableName = tableNameProvider.GetValidTableName(entityType);
      var ctx = new BulkUpdateContext(_ctx,
                                      entityType,
                                      _ctx.GetService<IEntityDataReaderFactory>(),
                                      (SqliteConnection)_ctx.Database.GetDbConnection(),
                                      sqliteOptions.KeyProperties.DetermineKeyProperties(entityType),
                                      propertiesToUpdate,
                                      sqliteOptions.AutoIncrementBehavior);

      return await ExecuteBulkOperationAsync(entities, tableName.Schema, tableName.Name, ctx, tableNameProvider, returning, cancellationToken);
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

      if (!(options is ISqliteBulkInsertOrUpdateOptions sqliteOptions))
         sqliteOptions = new SqliteBulkInsertOrUpdateOptions(options);

      return await BulkInsertOrUpdateAsync(entities, sqliteOptions, null, cancellationToken);
   }

   private async Task<int> BulkInsertOrUpdateAsync<T>(
      IEnumerable<T> entities,
      ISqliteBulkInsertOrUpdateOptions sqliteOptions,
      SqliteReturning? returning,
      CancellationToken cancellationToken)
      where T : class
   {
      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var propertiesToInsert = sqliteOptions.PropertiesToInsert.DeterminePropertiesForInsert(entityType, null);
      var propertiesToUpdate = sqliteOptions.PropertiesToUpdate.DeterminePropertiesForUpdate(entityType, true);
      var tableNameProvider = sqliteOptions.TableNameProvider;
      var tableName = tableNameProvider.GetValidTableName(entityType);
      var ctx = new BulkInsertOrUpdateContext(_ctx,
                                              entityType,
                                              _ctx.GetService<IEntityDataReaderFactory>(),
                                              (SqliteConnection)_ctx.Database.GetDbConnection(),
                                              sqliteOptions.KeyProperties.DetermineKeyProperties(entityType),
                                              propertiesToInsert,
                                              propertiesToUpdate,
                                              sqliteOptions.AutoIncrementBehavior);

      return await ExecuteBulkOperationAsync(entities, tableName.Schema, tableName.Name, ctx, tableNameProvider, returning, cancellationToken);
   }

   private async Task<int> ExecuteBulkOperationAsync<T>(
      IEnumerable<T> entitiesOrValues,
      string? schema,
      string tableName,
      ISqliteBulkOperationContext bulkOperationContext,
      IBulkOperationTableNameProvider tableNameProvider,
      SqliteReturning? returning,
      CancellationToken cancellationToken)
   {
      await _ctx.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

      try
      {
         // Execute bulk operations within a transaction, otherwise SQLite will start a new transaction for every statement
         await using var tx = _ctx.Database.CurrentTransaction == null
                                 ? await _ctx.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
                                 : null;

         var tableIdentifier = _sqlGenerationHelper.DelimitIdentifier(tableName, schema);

         using var reader = bulkOperationContext.CreateReader(entitiesOrValues);
         var numberOfAffectedRows = await ExecuteBulkOperationAsync(reader, bulkOperationContext, tableIdentifier, returning, cancellationToken).ConfigureAwait(false);

         if (bulkOperationContext.HasExternalProperties)
         {
            var readEntities = reader.GetReadEntities();
            numberOfAffectedRows += await ExecuteBulkOperationForSeparatedOwnedEntitiesAsync((IReadOnlyList<object>)readEntities, bulkOperationContext, tableNameProvider, cancellationToken);
         }

         if (tx is not null)
            await tx.CommitAsync(cancellationToken);

         return numberOfAffectedRows;
      }
      finally
      {
         await _ctx.Database.CloseConnectionAsync().ConfigureAwait(false);
      }
   }

   private async Task<int> ExecuteBulkOperationForSeparatedOwnedEntitiesAsync(
      IReadOnlyList<object> parentEntities,
      ISqliteBulkOperationContext parentBulkOperationContext,
      IBulkOperationTableNameProvider tableNameProvider,
      CancellationToken cancellationToken)
   {
      if (parentEntities.Count == 0)
         return 0;

      var numberOfAffectedRows = 0;

      foreach (var childContext in parentBulkOperationContext.GetChildren(parentEntities))
      {
         var tableName = tableNameProvider.GetValidTableName(childContext.EntityType);

         numberOfAffectedRows += await ExecuteBulkOperationAsync(childContext.Entities, tableName.Schema, tableName.Name, childContext, tableNameProvider, null, cancellationToken).ConfigureAwait(false);
      }

      return numberOfAffectedRows;
   }

   private async Task<int> ExecuteBulkOperationAsync(
      IEntityDataReader reader,
      ISqliteBulkOperationContext bulkOperationContext,
      string tableIdentifier,
      SqliteReturning? returning,
      CancellationToken cancellationToken)
   {
      await using var command = bulkOperationContext.Connection.CreateCommand();

      command.CommandText = bulkOperationContext.CreateCommandBuilder().GetStatement(_sqlGenerationHelper, _stringBuilderPool, reader, tableIdentifier, returning?.ColumnNames);
      var parameterInfos = CreateParameters(reader, command);

      try
      {
         command.Prepare();
      }
      catch (SqliteException ex)
      {
         throw new InvalidOperationException($"Error during bulk operation on table '{tableIdentifier}'. See inner exception for more details.", ex);
      }

      LogBulkOperationStart(_logger.Logger, command.CommandText);
      var stopwatch = Stopwatch.StartNew();
      var numberOfAffectedRows = 0;

      while (reader.Read())
      {
         for (var i = 0; i < reader.FieldCount; i++)
         {
            var paramInfo = parameterInfos[i];
            var value = reader.GetValue(i);

            if (bulkOperationContext.AutoIncrementBehavior == SqliteAutoIncrementBehavior.SetZeroToNull && paramInfo.IsAutoIncrementColumn && 0.Equals(value))
               value = null;

            paramInfo.Parameter.Value = value ?? DBNull.Value;
         }

         if (returning is null)
         {
            numberOfAffectedRows += await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
         }
         else
         {
            await using var dataReader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            // The statement returns no row if a conflicting row is not updated or if the key is not found.
            while (await dataReader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
               returning.Read(dataReader);
               numberOfAffectedRows++;
            }
         }
      }

      stopwatch.Stop();
      LogBulkOperationEnd(_logger.Logger, (long)stopwatch.Elapsed.TotalMilliseconds, command.CommandText);

      return numberOfAffectedRows;
   }

   private static ParameterInfo[] CreateParameters(IEntityDataReader reader, SqliteCommand command)
   {
      var parameters = new ParameterInfo[reader.Properties.Count];

      for (var i = 0; i < reader.Properties.Count; i++)
      {
         var property = reader.Properties[i];

         var parameter = command.CreateParameter();
         parameter.ParameterName = $"$p{i}";
         parameters[i] = new ParameterInfo(parameter, property.Property.IsAutoIncrement());
         command.Parameters.Add(parameter);
      }

      return parameters;
   }

   [LoggerMessage(EventId = 0, Level = LogLevel.Debug,
                  Message = "Executing DbCommand\n{Statement}")]
   private static partial void LogBulkOperationStart(ILogger logger, string statement);

   [LoggerMessage(EventId = 1, Level = LogLevel.Information,
                  Message = "Executed DbCommand ({Duration}ms)\n{Statement}")]
   private static partial void LogBulkOperationEnd(ILogger logger, long duration, string statement);

   /// <inheritdoc />
   public Task<ITempTableQuery<TColumn1>> BulkInsertValuesIntoTempTableAsync<TColumn1>(
      IEnumerable<TColumn1> values,
      ITempTableBulkInsertOptions options,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(values);
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqliteTempTableBulkInsertOptions sqliteOptions)
         sqliteOptions = new SqliteTempTableBulkInsertOptions(options);

      return BulkInsertIntoTempTableAsync<TColumn1, TempTable<TColumn1>>(values,
                                                                         sqliteOptions,
                                                                         SqliteBulkOperationContextFactoryForValues.Instance,
                                                                         static query => query.Select(t => t.Column1),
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

      if (options is not SqliteTempTableBulkInsertOptions sqliteOptions)
         sqliteOptions = new SqliteTempTableBulkInsertOptions(options);

      return BulkInsertIntoTempTableAsync<T, T>(entities,
                                                sqliteOptions,
                                                SqliteBulkOperationContextFactoryForEntities.Instance,
                                                static query => query,
                                                cancellationToken);
   }

   private async Task<ITempTableQuery<T>> BulkInsertIntoTempTableAsync<T, TEntity>(
      IEnumerable<T> entitiesOrValues,
      SqliteTempTableBulkInsertOptions options,
      ISqliteBulkOperationContextFactory bulkOperationContextFactory,
      Func<IQueryable<TEntity>, IQueryable<T>> projection,
      CancellationToken cancellationToken)
      where TEntity : class
   {
      var type = typeof(TEntity);
      var entityTypeName = EntityNameProvider.GetTempTableName(type);
      var entityType = _ctx.Model.GetEntityType(entityTypeName, type);

      var tempTableCreator = _ctx.GetService<ITempTableCreator>();
      var tempTableCreationOptions = options.GetTempTableCreationOptions();
      var tempTableReference = await tempTableCreator.CreateTempTableAsync(entityType, tempTableCreationOptions, cancellationToken).ConfigureAwait(false);

      try
      {
         var bulkInsertOptions = options.GetBulkInsertOptions();
         // The user options may carry a TableNameProvider. It is never applied to the temp table.
         var numberOfInsertedRows = await BulkInsertAsync(entityType, entitiesOrValues, IBulkOperationTableNameProvider.ForRootEntity(tempTableReference.Name), bulkInsertOptions, bulkOperationContextFactory, cancellationToken).ConfigureAwait(false);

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

      if (options is not SqliteTempTableBulkInsertOptions sqliteOptions)
         sqliteOptions = new SqliteTempTableBulkInsertOptions(options);

      return BulkInsertValuesIntoTempTableAsync(values,
                                                tempTable,
                                                sqliteOptions.GetBulkInsertOptions(),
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
                                                                         options,
                                                                         tempTable,
                                                                         SqliteBulkOperationContextFactoryForValues.Instance,
                                                                         cancellationToken);
   }

   /// <inheritdoc />
   public Task BulkInsertIntoTempTableAsync<T>(
      IEnumerable<T> entities,
      ITempTableReference tempTable,
      ITempTableBulkInsertOptions? options,
      CancellationToken cancellationToken)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(tempTable);

      if (options is not SqliteTempTableBulkInsertOptions sqliteOptions)
         sqliteOptions = new SqliteTempTableBulkInsertOptions(options);

      return BulkInsertIntoTempTableAsync(entities,
                                          tempTable,
                                          sqliteOptions.GetBulkInsertOptions(),
                                          cancellationToken);
   }

   /// <inheritdoc />
   public Task BulkInsertIntoTempTableAsync<T>(
      IEnumerable<T> entities,
      ITempTableReference tempTable,
      IBulkInsertOptions? options,
      CancellationToken cancellationToken)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(tempTable);

      return BulkInsertIntoTempTableAsync<T, T>(entities,
                                                options,
                                                tempTable,
                                                SqliteBulkOperationContextFactoryForEntities.Instance,
                                                cancellationToken);
   }

   private async Task BulkInsertIntoTempTableAsync<T, TEntity>(
      IEnumerable<T> entitiesOrValues,
      IBulkInsertOptions? options,
      ITempTableReference tempTable,
      ISqliteBulkOperationContextFactory bulkOperationContextFactory,
      CancellationToken cancellationToken)
      where TEntity : class
   {
      var type = typeof(TEntity);
      var entityTypeName = EntityNameProvider.GetTempTableName(type);
      var entityType = _ctx.Model.GetEntityType(entityTypeName, type);

      if (options is not SqliteBulkInsertOptions sqliteOptions)
         sqliteOptions = new SqliteBulkInsertOptions(options);

      // The user options may carry a TableNameProvider. It is never applied to the temp table.
      await BulkInsertAsync(entityType,
                            entitiesOrValues,
                            IBulkOperationTableNameProvider.ForRootEntity(tempTable.Name),
                            sqliteOptions,
                            bulkOperationContextFactory,
                            cancellationToken)
         .ConfigureAwait(false);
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
      var tableName = entityType.GetTableName()
                      ?? throw new InvalidOperationException($"The entity '{entityType.Name}' has no table name.");

      var tableIdentifier = _sqlGenerationHelper.DelimitIdentifier(tableName, entityType.GetSchema());
      var truncateStatement = $"DELETE FROM {tableIdentifier};";

      await BulkOperationsSqlExecutor.ExecuteNonQueryAsync(_ctx.Database, truncateStatement, cancellationToken);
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
      SqliteBulkUpdateFromQueryOptions? options = null,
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
      SqliteBulkInsertFromQueryOptions? options = null,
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

   private readonly record struct ParameterInfo(SqliteParameter Parameter, bool IsAutoIncrementColumn);
}
