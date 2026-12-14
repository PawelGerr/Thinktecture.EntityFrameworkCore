using System.Linq.Expressions;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// Executes bulk insert or update.
/// </summary>
public interface IBulkInsertOrUpdateExecutor
{
   /// <summary>
   /// Creates options with default values.
   /// </summary>
   /// <param name="propertiesToInsert">Provides properties to insert.</param>
   /// <param name="propertiesToUpdate">Provides properties to update.</param>
   /// <param name="keyProperties">Provides key properties.</param>
   /// <returns>Options to use with <see cref="IBulkInsertExecutor"/>.</returns>
   IBulkInsertOrUpdateOptions CreateOptions(
      IEntityPropertiesProvider? propertiesToInsert = null,
      IEntityPropertiesProvider? propertiesToUpdate = null,
      IEntityPropertiesProvider? keyProperties = null);

   /// <summary>
   /// Performs bulk insert or update.
   /// </summary>
   /// <param name="entities">Entities to insert or update.</param>
   /// <param name="options">Options.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entities to insert or update.</typeparam>
   /// <returns>Number of affected rows.</returns>
   Task<int> BulkInsertOrUpdateAsync<T>(
      IEnumerable<T> entities,
      IBulkInsertOrUpdateOptions options,
      CancellationToken cancellationToken = default)
      where T : class;

   /// <summary>
   /// Updates <paramref name="entities"/> that are in the table, the rest will be inserted, and returns the affected rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="entities">Entities to insert or update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.New.Id }</c>.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Entity type.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per affected row. The order is not defined. Read <see cref="BulkOperationOutput{T}.RowNumber"/> to assign a result to its input entity.</returns>
   /// <exception cref="NotSupportedException">The database provider does not return the affected rows, <paramref name="output"/> reads a member that is not a mapped scalar property or uses a whole entity that has a complex property or an owned type in the same table, or <paramref name="output"/> uses <see cref="BulkOperationOutput{T}.RowNumber"/>, also through the row as a whole, and the position of the input entity cannot be returned. Depending on the database provider, this is the case if a property is mapped to a column with the reserved name <c>__ThinktectureRowNumber</c>, or if a key property of the upsert is nullable or is not inserted.</exception>
   /// <exception cref="ArgumentNullException"><paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">A returned row of the whole entity has a discriminator value of no concrete type of the hierarchy and the entity type of <typeparamref name="T"/> is abstract; or, depending on the database provider, a returned row cannot be assigned to its input entity although <paramref name="output"/> uses <see cref="BulkOperationOutput{T}.RowNumber"/>. In both cases the exception is thrown after the write. Whether the rows stay written depends on the database provider and on the transaction.</exception>
   Task<List<TResult>> BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkInsertOrUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      throw new NotSupportedException($"The registered '{nameof(IBulkInsertOrUpdateExecutor)}' of type '{GetType().Name}' cannot return the rows of a bulk insert-or-update. It must implement the overload 'BulkInsertOrUpdateAsync<T, TResult>(IEnumerable<T>, IBulkInsertOrUpdateOptions, Expression<Func<BulkOperationOutput<T>, TResult>>, CancellationToken)'.");
   }
}
