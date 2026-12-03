using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.EntityFrameworkCore.BulkOperations;

// ReSharper disable once CheckNamespace
namespace Thinktecture;

/// <summary>
/// Extension methods for <see cref="DbContext"/> that return the <c>OUTPUT</c> rows (<c>inserted.*</c>, <c>deleted.*</c>) of a SQL Server <c>MERGE</c> statement.
/// </summary>
public static class SqlServerMergeOutputDbContextExtensions
{
   /// <summary>
   /// Updates existing rows and inserts the missing ones (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="ctx">Database context to use.</param>
   /// <param name="entities">Entities to insert or update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">
   /// Selects the result, for example <c>row => new { row.Inserted.Id, OldName = row.Deleted.Name, row.Action }</c>.
   /// <c>row.Inserted</c> maps to <c>inserted.*</c>, <c>row.Deleted</c> to <c>deleted.*</c> and <c>row.Action</c> to <c>$action</c>.
   /// Only the properties that the expression reads are requested from the database.
   /// The <c>deleted</c> columns of an inserted row are <c>NULL</c>, so nullable properties are <c>null</c> and the others keep their default value.
   /// </param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per inserted or updated row. The order is not defined, it is not the order of <paramref name="entities"/>.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="ctx"/>, <paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column.</exception>
   public static Task<List<TResult>> BulkInsertOrUpdateAsync<T, TResult>(
      this DbContext ctx,
      IEnumerable<T> entities,
      SqlServerBulkInsertOrUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(ctx);

      return ctx.GetService<SqlServerBulkOperationExecutor>().BulkInsertOrUpdateAsync(entities, options, output, cancellationToken);
   }

   /// <summary>
   /// Updates existing rows (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="ctx">Database context to use.</param>
   /// <param name="entities">Entities to update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">
   /// Selects the result, for example <c>row => new { row.Inserted.Id, OldName = row.Deleted.Name }</c>.
   /// <c>row.Inserted</c> maps to <c>inserted.*</c>, <c>row.Deleted</c> to <c>deleted.*</c> and <c>row.Action</c> to <c>$action</c>.
   /// Only the properties that the expression reads are requested from the database.
   /// </param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per updated row. The order is not defined, it is not the order of <paramref name="entities"/>.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="ctx"/>, <paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column.</exception>
   public static Task<List<TResult>> BulkUpdateAsync<T, TResult>(
      this DbContext ctx,
      IEnumerable<T> entities,
      SqlServerBulkUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(ctx);

      return ctx.GetService<SqlServerBulkOperationExecutor>().BulkUpdateAsync(entities, options, output, cancellationToken);
   }
}
