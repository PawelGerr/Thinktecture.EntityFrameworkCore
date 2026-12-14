namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// One row that a bulk operation returned from the database.
/// Use it in the projection of <c>BulkInsertOrUpdateAsync</c> and <c>BulkUpdateAsync</c> to select the columns to return:
/// <c>output => new { output.New.Id, output.New.Name }</c>.
/// </summary>
/// <typeparam name="T">Type of the entity.</typeparam>
public class BulkOperationOutput<T>
   where T : class
{
   /// <summary>
   /// The row after the operation.
   /// </summary>
   /// <remarks>
   /// Only the properties that the projection reads are loaded. Every other property has the default value of its type; an optional complex property is <c>null</c>, and a required complex property has default member values.
   /// The constructors of the entity and of its required complex properties run, and their parameters are loaded.
   /// </remarks>
   public required T New { get; init; }

   /// <summary>
   /// The zero-based position of the input entity that wrote the row, in the order in which the entities were enumerated.
   /// </summary>
   /// <remarks>
   /// The value is loaded only if the projection reads it or uses the row as a whole.
   /// </remarks>
   public int RowNumber { get; init; }
}
