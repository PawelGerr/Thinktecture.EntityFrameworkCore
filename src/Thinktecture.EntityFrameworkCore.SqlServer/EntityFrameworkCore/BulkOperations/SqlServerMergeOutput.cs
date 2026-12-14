namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// One row of the <c>OUTPUT</c> clause of a SQL Server <c>MERGE</c> statement.
/// Use it in the projection of <c>BulkInsertOrUpdateAsync</c> and <c>BulkUpdateAsync</c> to select the columns to return:
/// <c>row => new { row.New.Id, OldName = row.Old == null ? null : row.Old.Name, row.Action }</c>.
/// </summary>
/// <remarks>
/// <see cref="BulkOperationOutput{T}.New"/> is the row after the operation (<c>inserted.*</c>).
/// </remarks>
/// <typeparam name="T">Type of the entity.</typeparam>
public sealed class SqlServerMergeOutput<T> : BulkOperationOutput<T>
   where T : class
{
   /// <summary>
   /// The row before the operation (<c>deleted.*</c>).
   /// The value is <c>null</c> if <see cref="Action"/> is <see cref="SqlServerMergeAction.Insert"/>.
   /// The value is never <c>null</c> for the rows of <c>BulkUpdateAsync</c>.
   /// </summary>
   /// <remarks>
   /// Only the properties that the projection reads are loaded. Every other property has the default value of its type; an optional complex property is <c>null</c>, and a required complex property has default member values.
   /// The constructors of the entity and of its required complex properties run, and their parameters are loaded.
   /// </remarks>
   public T? Old { get; init; }

   /// <summary>
   /// The action that the <c>MERGE</c> statement executed for the row (<c>$action</c>).
   /// </summary>
   public SqlServerMergeAction Action { get; init; }
}
