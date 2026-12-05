using System.Linq.Expressions;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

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

      var returning = new SqliteReturning<T, TResult>(BulkOperationReturningProjection<T, TResult>.Create(_ctx.Model.GetEntityTypeOrTempTableEntityType<T>(), output));
      await BulkInsertOrUpdateAsync(entities, sqliteOptions, returning, cancellationToken);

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

      var returning = new SqliteReturning<T, TResult>(BulkOperationReturningProjection<T, TResult>.Create(_ctx.Model.GetEntityTypeOrTempTableEntityType<T>(), output));
      await BulkUpdateAsync(entities, sqliteOptions, returning, cancellationToken);

      return returning.Results;
   }
}
