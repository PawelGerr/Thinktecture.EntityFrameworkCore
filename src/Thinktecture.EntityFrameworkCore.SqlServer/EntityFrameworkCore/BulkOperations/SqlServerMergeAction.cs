namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// The action a SQL Server <c>MERGE</c> statement executed for a row (<c>$action</c>).
/// </summary>
public enum SqlServerMergeAction
{
   /// <summary>
   /// The row was inserted.
   /// </summary>
   Insert,

   /// <summary>
   /// The row was updated.
   /// </summary>
   Update
}
