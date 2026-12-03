using Thinktecture.EntityFrameworkCore.TempTables;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// Options for the staging temp table of the MySQL bulk update and upsert operations.
/// </summary>
public sealed class MySqlBulkOperationTempTableOptions
{
   internal MySqlBulkOperationTempTableOptions(MySqlBulkOperationTempTableOptions? options = null)
   {
      TableNameProvider = options?.TableNameProvider;
   }

   /// <summary>
   /// Provides the name to create the staging temp table with.
   /// The default is the <see cref="ReusingTempTableNameProvider"/>, which derives the name from the table name of the entity.
   /// </summary>
   /// <remarks>
   /// The <see cref="IBulkUpdateOptions.TableNameProvider"/> and <see cref="IBulkInsertOrUpdateOptions.TableNameProvider"/> redirect the target table only.
   /// Use this provider if the name derived from the entity must not be used for the temp table, for example if the table name of the entity
   /// contains a placeholder that is replaced for the target table only.
   /// </remarks>
   public ITempTableNameProvider? TableNameProvider { get; set; }
}
