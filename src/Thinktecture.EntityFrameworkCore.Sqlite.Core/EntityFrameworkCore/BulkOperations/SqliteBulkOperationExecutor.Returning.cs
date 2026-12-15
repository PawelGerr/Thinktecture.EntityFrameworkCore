using System.Linq.Expressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

public sealed partial class SqliteBulkOperationExecutor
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

      if (options is not ISqliteBulkInsertOrUpdateOptions sqliteOptions)
         sqliteOptions = new SqliteBulkInsertOrUpdateOptions(options);

      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var returning = new SqliteReturning<T, TResult>(BulkOperationReturningProjection<T, TResult>.Create(_ctx, entityType, output, _ctx.GetService<BulkOperationOutputDelegateCache>()));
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

      await ExecuteBulkOperationAsync(entities, tableName.Schema, tableName.Name, ctx, tableNameProvider, returning, cancellationToken);

      return returning.Results;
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

      if (options is not SqliteBulkUpdateOptions sqliteOptions)
         sqliteOptions = new SqliteBulkUpdateOptions(options);

      var entityType = _ctx.Model.GetEntityTypeOrTempTableEntityType<T>();
      var returning = new SqliteReturning<T, TResult>(BulkOperationReturningProjection<T, TResult>.Create(_ctx, entityType, output, _ctx.GetService<BulkOperationOutputDelegateCache>()));
      var propertiesToUpdate = options.PropertiesToUpdate.DeterminePropertiesForUpdate(entityType, null);
      var tableNameProvider = sqliteOptions.TableNameProvider;
      var tableName = tableNameProvider.GetValidTableName(entityType);
      var ctx = new BulkUpdateContext(_ctx,
                                      entityType,
                                      _ctx.GetService<IEntityDataReaderFactory>(),
                                      (SqliteConnection)_ctx.Database.GetDbConnection(),
                                      options.KeyProperties.DetermineKeyProperties(entityType),
                                      propertiesToUpdate,
                                      sqliteOptions.AutoIncrementBehavior);

      await ExecuteBulkOperationAsync(entities, tableName.Schema, tableName.Name, ctx, tableNameProvider, returning, cancellationToken);

      return returning.Results;
   }
}
