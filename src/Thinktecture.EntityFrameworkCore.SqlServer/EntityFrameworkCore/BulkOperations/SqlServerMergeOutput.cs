namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// One row of the <c>OUTPUT</c> clause of a SQL Server <c>MERGE</c> statement.
/// Use it in the projection of <c>BulkInsertOrUpdateAsync</c> and <c>BulkUpdateAsync</c> to select the columns to return:
/// <c>output => new { output.Inserted.Id, OldName = output.Deleted.Name, output.Action }</c>.
/// </summary>
/// <typeparam name="T">Type of the entity.</typeparam>
public sealed class SqlServerMergeOutput<T>
   where T : class
{
   /// <summary>
   /// The action the <c>MERGE</c> statement executed for the row.
   /// </summary>
   public SqlServerMergeAction Action { get; internal set; }

   /// <summary>
   /// The row after the operation (<c>inserted.*</c>).
   /// </summary>
   /// <remarks>
   /// Only the properties that the projection reads are loaded; the other properties keep their default values.
   /// </remarks>
   public T Inserted { get; internal set; } = null!;

   /// <summary>
   /// The row before the operation (<c>deleted.*</c>).
   /// For a row that was inserted the database returns <c>NULL</c> for all columns, so nullable properties are <c>null</c>
   /// and the other properties keep their default values. Use <see cref="Action"/> to tell the cases apart.
   /// </summary>
   /// <remarks>
   /// Only the properties that the projection reads are loaded; the other properties keep their default values.
   /// </remarks>
   public T Deleted { get; internal set; } = null!;
}
