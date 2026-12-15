using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.EntityFrameworkCore.BulkOperations;

// ReSharper disable once CheckNamespace
namespace Thinktecture;

/// <summary>
/// Extension methods for <see cref="DbContext"/> that execute SQL Server bulk operations and return the affected rows, i.e. the <c>OUTPUT</c> rows (<c>inserted.*</c>, <c>deleted.*</c>) of a <c>MERGE</c> statement.
/// </summary>
public static class SqlServerBulkOperationsDbContextExtensions
{
   /// <summary>
   /// Updates existing rows and inserts the missing ones (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <remarks>
   /// If the target table has an enabled trigger, then the model must declare a trigger for the table of the entity with <c>ToTable(table => table.HasTrigger("..."))</c> or set <c>ToTable(table => table.UseSqlOutputClause(false))</c>, as for <c>SaveChanges</c>.
   /// The rows are then returned through a table variable.
   /// Otherwise SQL Server rejects the statement with error 334 before a row is written.
   /// </remarks>
   /// <param name="ctx">Database context to use.</param>
   /// <param name="entities">Entities to insert or update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">
   /// Selects the result, for example <c>row => new { row.New.Id, OldName = row.Old == null ? null : row.Old.Name, row.Action }</c>.
   /// <c>row.New</c> maps to <c>inserted.*</c>, <c>row.Old</c> to <c>deleted.*</c> and <c>row.Action</c> to <c>$action</c>.
   /// Only the properties that the expression reads and the properties that are bound to constructor parameters are requested from the database.
   /// <c>row.Old</c> is <c>null</c> for an inserted row.
   /// </param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per inserted or updated row. The order is not defined, it is not the order of <paramref name="entities"/>. Read <see cref="BulkOperationOutput{T}.RowNumber"/> to assign a result to its input entity.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="ctx"/>, <paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column, uses a whole entity that has a complex property or an owned type in the same table, or uses <see cref="BulkOperationOutput{T}.RowNumber"/> although a property is mapped to the column <c>__ThinktectureRowNumber</c>.</exception>
   /// <exception cref="InvalidOperationException">Bulk operation support is not registered, or a whole entity is read, the entity type is abstract, and the database returns a discriminator value that belongs to no concrete type of its hierarchy. In the last case the rows are already written when this exception is thrown.</exception>
   public static async Task<List<TResult>> BulkInsertOrUpdateAsync<T, TResult>(
      this DbContext ctx,
      IEnumerable<T> entities,
      SqlServerBulkInsertOrUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(ctx);

      return await ctx.GetService<SqlServerBulkOperationExecutor>().BulkInsertOrUpdateAsync(entities, options, output, cancellationToken).ConfigureAwait(false);
   }

   /// <summary>
   /// Updates existing rows (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <remarks>
   /// If the target table has an enabled trigger, then the model must declare a trigger for the table of the entity with <c>ToTable(table => table.HasTrigger("..."))</c> or set <c>ToTable(table => table.UseSqlOutputClause(false))</c>, as for <c>SaveChanges</c>.
   /// The rows are then returned through a table variable.
   /// Otherwise SQL Server rejects the statement with error 334 before a row is written.
   /// </remarks>
   /// <param name="ctx">Database context to use.</param>
   /// <param name="entities">Entities to update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">
   /// Selects the result, for example <c>row => new { row.New.Id, OldName = row.Old!.Name }</c>.
   /// <c>row.New</c> maps to <c>inserted.*</c>, <c>row.Old</c> to <c>deleted.*</c> and <c>row.Action</c> to <c>$action</c>.
   /// Only the properties that the expression reads and the properties that are bound to constructor parameters are requested from the database.
   /// <c>row.Old</c> is never <c>null</c>, because every returned row was updated.
   /// </param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per updated row. The order is not defined, it is not the order of <paramref name="entities"/>. Read <see cref="BulkOperationOutput{T}.RowNumber"/> to assign a result to its input entity.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="ctx"/>, <paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column, uses a whole entity that has a complex property or an owned type in the same table, or uses <see cref="BulkOperationOutput{T}.RowNumber"/> although a property is mapped to the column <c>__ThinktectureRowNumber</c>.</exception>
   /// <exception cref="InvalidOperationException">Bulk operation support is not registered, or a whole entity is read, the entity type is abstract, and the database returns a discriminator value that belongs to no concrete type of its hierarchy. In the last case the rows are already written when this exception is thrown.</exception>
   public static async Task<List<TResult>> BulkUpdateAsync<T, TResult>(
      this DbContext ctx,
      IEnumerable<T> entities,
      SqlServerBulkUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(ctx);

      return await ctx.GetService<SqlServerBulkOperationExecutor>().BulkUpdateAsync(entities, options, output, cancellationToken).ConfigureAwait(false);
   }
}
