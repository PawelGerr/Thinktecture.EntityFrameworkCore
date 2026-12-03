using System.Linq.Expressions;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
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

      var projection = BulkOperationReturningProjection<T, TResult>.Create(_ctx.Model.GetEntityTypeOrTempTableEntityType<T>(), output);

      return await BulkInsertOrUpdateAsync(entities, npgsqlOptions, projection.ColumnNames, (statement, token) => ExecuteReaderAsync(projection, statement, token), cancellationToken);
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

      var projection = BulkOperationReturningProjection<T, TResult>.Create(_ctx.Model.GetEntityTypeOrTempTableEntityType<T>(), output);

      return await BulkUpdateAsync(entities, npgsqlOptions, projection.ColumnNames, (statement, token) => ExecuteReaderAsync(projection, statement, token), cancellationToken);
   }

   private Task<List<TResult>> ExecuteReaderAsync<T, TResult>(
      BulkOperationReturningProjection<T, TResult> projection,
      string statement,
      CancellationToken cancellationToken)
      where T : class
   {
      return BulkOperationsSqlExecutor.ExecuteReaderAsync(_ctx.Database, statement, projection.ReadAllAsync, cancellationToken);
   }
}
