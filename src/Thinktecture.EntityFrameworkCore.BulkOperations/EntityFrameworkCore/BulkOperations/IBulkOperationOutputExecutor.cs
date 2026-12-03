using System.Linq.Expressions;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// Executes bulk operations that return the affected rows (<c>RETURNING</c>).
/// </summary>
public interface IBulkOperationOutputExecutor
{
   /// <summary>
   /// Updates <paramref name="entities"/> that are in the table, the rest will be inserted, and returns the rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="entities">Entities to insert or update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.Inserted.Id }</c>.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Entity type.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per inserted or updated row. The order is not defined.</returns>
   Task<List<TResult>> BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkInsertOrUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class;

   /// <summary>
   /// Updates <paramref name="entities"/> that are in the table and returns the rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="entities">Entities to update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.Inserted.Id }</c>.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Entity type.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per updated row. The order is not defined.</returns>
   Task<List<TResult>> BulkUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class;
}
