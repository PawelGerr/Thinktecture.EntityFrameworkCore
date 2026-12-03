using System.Linq.Expressions;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

public sealed partial class SqlServerBulkOperationExecutor
{
   /// <summary>
   /// Updates existing rows and inserts the missing ones (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="entities">Entities to insert or update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.Inserted.Id, row.Action }</c>. Only the properties that the expression reads are returned by the database.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per inserted or updated row. The order is not defined, it is not the order of <paramref name="entities"/>.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column.</exception>
   public async Task<List<TResult>> BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkInsertOrUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      var plan = SqlServerMergeOutputPlan<T, TResult>.Create(_ctx.Model.GetEntityTypeOrTempTableEntityType<T>(), _sqlGenerationHelper, output);

      return await BulkInsertOrUpdateAsync(entities, options, plan.Sql, (statement, token) => ExecuteMergeAsync(plan, statement, token), cancellationToken);
   }

   /// <summary>
   /// Updates existing rows (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="entities">Entities to update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.Inserted.Id, OldName = row.Deleted.Name }</c>. Only the properties that the expression reads are returned by the database.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per updated row. The order is not defined, it is not the order of <paramref name="entities"/>.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column.</exception>
   public async Task<List<TResult>> BulkUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      var plan = SqlServerMergeOutputPlan<T, TResult>.Create(_ctx.Model.GetEntityTypeOrTempTableEntityType<T>(), _sqlGenerationHelper, output);

      return await BulkUpdateAsync(entities, options, plan.Sql, (statement, token) => ExecuteMergeAsync(plan, statement, token), cancellationToken);
   }

   private Task<List<TResult>> ExecuteMergeAsync<T, TResult>(
      SqlServerMergeOutputPlan<T, TResult> plan,
      string mergeStatement,
      CancellationToken cancellationToken)
      where T : class
   {
      return BulkOperationsSqlExecutor.ExecuteReaderAsync(_ctx.Database, mergeStatement, plan.ReadAsync, cancellationToken);
   }
}
