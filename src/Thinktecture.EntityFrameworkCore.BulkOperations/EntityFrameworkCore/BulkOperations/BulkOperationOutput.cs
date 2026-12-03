namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// One row that a bulk operation returned from the database (<c>RETURNING</c>).
/// Use it in the projection of <c>BulkInsertOrUpdateAsync</c> and <c>BulkUpdateAsync</c> to select the columns to return:
/// <c>output => new { output.Inserted.Id, output.Inserted.Name }</c>.
/// </summary>
/// <typeparam name="T">Type of the entity.</typeparam>
public sealed class BulkOperationOutput<T>
   where T : class
{
   /// <summary>
   /// The row after the operation.
   /// </summary>
   /// <remarks>
   /// Only the properties that the projection reads are loaded; the other properties keep their default values.
   /// </remarks>
   public T Inserted { get; internal set; } = null!;
}
