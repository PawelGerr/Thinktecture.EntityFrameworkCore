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
   /// <para>
   /// The name must be neither the name of the target table nor the name of a table of the model, because a MySQL temporary table hides
   /// the table with the same name for the connection. The bulk update and upsert throw a <see cref="NotSupportedException"/> before the first statement of the operation otherwise.
   /// The comparison ignores case. The rule applies to the default name as well, for example if the target table or a table of the model is named like <c>&lt;table of the entity&gt;_1</c>.
   /// </para>
   /// <para>
   /// Prefer stable names. Without bulk copy, a full batch of the staging fill uses a prepared INSERT statement that contains the name
   /// and stays allocated on the session until the connection is reset or closed, so each new name allocates a new statement. Many different names on one session can reach the server limit <c>max_prepared_stmt_count</c> (error 1461).
   /// </para>
   /// </remarks>
   public ITempTableNameProvider? TableNameProvider { get; set; }
}
