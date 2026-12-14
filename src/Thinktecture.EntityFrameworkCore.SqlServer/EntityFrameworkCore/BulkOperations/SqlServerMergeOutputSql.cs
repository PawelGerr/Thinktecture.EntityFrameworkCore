using System.Diagnostics.CodeAnalysis;
using System.Text;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.ObjectPool;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.TempTables;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// The parts of the SQL batch that return the <c>OUTPUT</c> rows of a <c>MERGE</c> statement.
/// </summary>
/// <remarks>
/// The <c>MERGE</c> statement returns the rows directly (<c>OUTPUT</c>) or writes them into a table variable first (<c>OUTPUT ... INTO</c>).
/// The table variable is necessary if the target table has enabled triggers, because SQL Server rejects <c>OUTPUT</c> without <c>INTO</c> in this case (error 334).
/// The returned columns are the action, the columns of <c>inserted</c>, the columns of <c>deleted</c> and the position of the input entity, in this order.
/// </remarks>
/// <param name="Declaration">Declares the table variable that receives the rows; precedes the <c>MERGE</c> statement. The value is empty if the <c>MERGE</c> statement returns the rows directly.</param>
/// <param name="OutputClause">The <c>OUTPUT</c> or the <c>OUTPUT ... INTO</c> clause; ends the <c>MERGE</c> statement.</param>
/// <param name="Select">Selects the rows of the table variable; follows the <c>MERGE</c> statement. The value is empty if the <c>MERGE</c> statement returns the rows directly.</param>
internal sealed record SqlServerMergeOutputSql(string Declaration, string OutputClause, string Select)
{
   private const string _TABLE_VARIABLE = "@MergeOutput";
   private const string _ACTION_COLUMN = "Action";
   private const string _ROW_NUMBER_COLUMN = "rn";

   /// <summary>
   /// Creates the SQL parts.
   /// </summary>
   /// <param name="sqlGenerationHelper">SQL generation helper.</param>
   /// <param name="stringBuilderPool">String builder pool.</param>
   /// <param name="getDesignTimeModel">Returns the design-time model, which has the collations. It is called only if the rows are written into a table variable and a returned column has a string store type.</param>
   /// <param name="storeObject">The table.</param>
   /// <param name="newColumns">The columns of <c>inserted</c> to return.</param>
   /// <param name="oldColumns">The columns of <c>deleted</c> to return.</param>
   /// <param name="includeAction">Indication whether to return <c>$action</c> as the first column.</param>
   /// <param name="useOutputInto">Indication whether to write the rows into a table variable (<c>OUTPUT ... INTO</c>) instead of returning them directly (<c>OUTPUT</c>).</param>
   /// <param name="includeRowNumber">Indication whether to return the position of the input entity, which the staging table holds, as the last column.</param>
   /// <returns>The SQL parts.</returns>
   [SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
   public static SqlServerMergeOutputSql Create(
      ISqlGenerationHelper sqlGenerationHelper,
      ObjectPool<StringBuilder> stringBuilderPool,
      Func<IModel> getDesignTimeModel,
      StoreObjectIdentifier storeObject,
      IReadOnlyList<BulkOperationOutputColumn>? newColumns,
      IReadOnlyList<BulkOperationOutputColumn>? oldColumns,
      bool includeAction,
      bool useOutputInto,
      bool includeRowNumber)
   {
      var declarations = new List<string>();
      var sources = new List<string>();
      var names = new List<string>();

      if (includeAction)
      {
         var action = sqlGenerationHelper.DelimitIdentifier(_ACTION_COLUMN);
         declarations.Add($"{action} nvarchar(10) NOT NULL");
         sources.Add("$action");
         names.Add(action);
      }

      IModel? designTimeModel = null;
      var ordinal = 1;

      foreach (var (columns, prefix, alias) in new[] { (newColumns, "inserted.", 'i'), (oldColumns, "deleted.", 'd') })
      {
         if (columns is null)
            continue;

         foreach (var column in columns)
         {
            sources.Add(prefix + sqlGenerationHelper.DelimitIdentifier(column.ColumnName));

            if (!useOutputInto)
               continue;

            var name = sqlGenerationHelper.DelimitIdentifier($"{alias}{ordinal++}");
            var declaration = $"{name} {GetStoreType(column.StoreType)}";

            // A table variable uses the collation of the current database, so the collation of the column is declared explicitly.
            if (SqlServerTempTableCreator.IsStringColumnType(column.StoreType))
            {
               designTimeModel ??= getDesignTimeModel();
               var collation = SqlServerTempTableCreator.GetDesignTimeProperty(designTimeModel, column.Property).GetCollation(storeObject);

               if (!String.IsNullOrWhiteSpace(collation))
                  declaration += $" COLLATE {collation}";
            }

            declarations.Add($"{declaration} NULL");
            names.Add(name);
         }
      }

      if (includeRowNumber)
      {
         var rowNumber = sqlGenerationHelper.DelimitIdentifier(_ROW_NUMBER_COLUMN);
         declarations.Add($"{rowNumber} int NOT NULL");
         sources.Add("s." + sqlGenerationHelper.DelimitIdentifier(BulkOperationOutputRowNumber.ColumnName));
         names.Add(rowNumber);
      }

      var sb = stringBuilderPool.Get();

      try
      {
         sb.Append("OUTPUT ").AppendJoin(", ", sources);

         if (!useOutputInto)
            return new SqlServerMergeOutputSql(String.Empty, sb.ToString(), String.Empty);

         var outputSql = sb.Append(" INTO ").Append(_TABLE_VARIABLE).Append(" (").AppendJoin(", ", names).Append(')').ToString();
         sb.Clear();

         var declarationSql = sb.Append("DECLARE ").Append(_TABLE_VARIABLE).Append(" TABLE (").AppendJoin(", ", declarations).Append(");").ToString();
         sb.Clear();

         var selectSql = sb.Append("SELECT ").AppendJoin(", ", names).Append(" FROM ").Append(_TABLE_VARIABLE).Append(';').ToString();

         return new SqlServerMergeOutputSql(declarationSql, outputSql, selectSql);
      }
      finally
      {
         stringBuilderPool.Return(sb);
      }
   }

   // A rowversion/timestamp column cannot receive an explicit value.
   private static string GetStoreType(string storeType)
   {
      return storeType.Equals("rowversion", StringComparison.OrdinalIgnoreCase) || storeType.Equals("timestamp", StringComparison.OrdinalIgnoreCase)
                ? "binary(8)"
                : storeType;
   }
}
