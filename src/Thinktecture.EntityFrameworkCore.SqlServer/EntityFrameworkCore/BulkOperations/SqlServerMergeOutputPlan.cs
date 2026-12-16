using System.Data.Common;
using System.Linq.Expressions;
using System.Text;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// The parts of the SQL batch that return the <c>OUTPUT</c> rows of a <c>MERGE</c> statement.
/// </summary>
/// <param name="Declaration">Declares the table variable that receives the rows, or is empty for direct output.</param>
/// <param name="OutputClause">The <c>OUTPUT</c> clause; ends the <c>MERGE</c> statement.</param>
/// <param name="Select">Selects the rows of the table variable, or is empty for direct output.</param>
/// <param name="RowNumberColumnName">The row-number staging column, or <c>null</c> when the projection does not select it.</param>
internal sealed record SqlServerMergeOutputSql(string Declaration, string OutputClause, string Select, string? RowNumberColumnName);

/// <summary>
/// Translates the projection of a <c>MERGE</c> result to an <c>OUTPUT</c> clause and materializes the returned rows.
/// </summary>
/// <remarks>
/// The rows are returned directly when the table model permits SQL OUTPUT. Otherwise they are written into a table variable first.
/// The columns of the table variable are the action, the columns of <c>inserted</c> and the columns of <c>deleted</c>, in this order.
/// </remarks>
internal sealed class SqlServerMergeOutputPlan<T, TResult>
   where T : class
{
   private const string _TABLE_VARIABLE = "@MergeOutput";
   private const string _ACTION_COLUMN = "Action";

   private readonly BulkOperationOutputMapper<T>? _inserted;
   private readonly BulkOperationOutputMapper<T>? _deleted;
   private readonly int _insertedOrdinal;
   private readonly int _deletedOrdinal;
   private readonly Func<SqlServerMergeOutput<T>, TResult> _projection;

   public SqlServerMergeOutputSql Sql { get; }

   private SqlServerMergeOutputPlan(
      BulkOperationOutputMapper<T>? inserted,
      BulkOperationOutputMapper<T>? deleted,
      string? rowNumberColumnName,
      Func<SqlServerMergeOutput<T>, TResult> projection,
      SqlServerMergeOutputSql sql)
   {
      _inserted = inserted;
      _deleted = deleted;
      // The first column is the action.
      _insertedOrdinal = 1 + (rowNumberColumnName is { Length: > 0 } ? 1 : 0);
      _deletedOrdinal = _insertedOrdinal + (inserted?.Columns.Count ?? 0);
      _projection = projection;
      Sql = sql;
   }

   public static SqlServerMergeOutputPlan<T, TResult> Create(
      IEntityType entityType,
      ISqlGenerationHelper sqlGenerationHelper,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      string rowNumberColumnName)
   {
      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                        ?? throw new InvalidOperationException($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");

      var collector = new MemberCollector(output.Parameters[0]);
      collector.Visit(output.Body);

      var inserted = collector.UsesInserted ? BulkOperationOutputMapper<T>.Create(entityType, storeObject, collector.AllInserted, collector.InsertedMembers) : null;
      var deleted = collector.UsesDeleted ? BulkOperationOutputMapper<T>.Create(entityType, storeObject, collector.AllDeleted, collector.DeletedMembers) : null;
      var usedRowNumberColumnName = collector.UsesRowNumber ? rowNumberColumnName : null;
      var table = entityType.Model.GetRelationalModel().FindTable(storeObject.Name, storeObject.Schema)
                  ?? throw new InvalidOperationException($"Could not find table '{storeObject.Name}' in the relational model.");
      var useOutputInto = !table.IsSqlOutputClauseUsed();

      return new SqlServerMergeOutputPlan<T, TResult>(inserted, deleted, usedRowNumberColumnName, output.Compile(), CreateSql(sqlGenerationHelper, inserted, deleted, usedRowNumberColumnName, useOutputInto));
   }

   public async Task<List<TResult>> ReadAsync(DbDataReader reader, CancellationToken cancellationToken)
   {
      var results = new List<TResult>();

      while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
      {
         var row = new SqlServerMergeOutput<T> { Action = ParseAction(reader.GetString(0)) };

         if (Sql.RowNumberColumnName is { Length: > 0 })
            row.RowNumber = reader.GetInt32(1);

         if (_inserted is not null)
            row.Inserted = _inserted.Read(reader, _insertedOrdinal);

         if (_deleted is not null)
            row.Deleted = _deleted.Read(reader, _deletedOrdinal);

         results.Add(_projection(row));
      }

      return results;
   }

   private static SqlServerMergeAction ParseAction(string action)
   {
      return action switch
      {
         "INSERT" => SqlServerMergeAction.Insert,
         "UPDATE" => SqlServerMergeAction.Update,
         _ => throw new InvalidOperationException($"The MERGE statement returned the unexpected action '{action}'.")
      };
   }

   private static SqlServerMergeOutputSql CreateSql(
      ISqlGenerationHelper sqlGenerationHelper,
      BulkOperationOutputMapper<T>? inserted,
      BulkOperationOutputMapper<T>? deleted,
      string? rowNumberColumnName,
      bool useOutputInto)
   {
      var action = sqlGenerationHelper.DelimitIdentifier(_ACTION_COLUMN);

      var declaration = new StringBuilder("DECLARE ").Append(_TABLE_VARIABLE).Append(" TABLE (").Append(action).Append(" nvarchar(10) NOT NULL");
      var output = new StringBuilder("OUTPUT $action");
      var into = new StringBuilder(action);
      var select = new StringBuilder("SELECT ").Append(action);
      var ordinal = 1;

      if (rowNumberColumnName is { Length: > 0 })
      {
         var name = sqlGenerationHelper.DelimitIdentifier("r1");
         var sourceColumn = sqlGenerationHelper.DelimitIdentifier(rowNumberColumnName);

         declaration.Append(", ").Append(name).Append(" int NOT NULL");
         output.Append(", s.").Append(sourceColumn);
         into.Append(", ").Append(name);
         select.Append(", ").Append(name);
      }

      foreach (var (mapper, prefix, alias) in new[] { (inserted, "inserted.", 'i'), (deleted, "deleted.", 'd') })
      {
         if (mapper is null)
            continue;

         foreach (var column in mapper.Columns)
         {
            var name = sqlGenerationHelper.DelimitIdentifier($"{alias}{ordinal++}");

            declaration.Append(", ").Append(name).Append(' ').Append(GetStoreType(column.StoreType)).Append(" NULL");
            output.Append(", ").Append(prefix).Append(sqlGenerationHelper.DelimitIdentifier(column.ColumnName));
            into.Append(", ").Append(name);
            select.Append(", ").Append(name);
         }
      }

      return useOutputInto
                ? new SqlServerMergeOutputSql(
                   declaration.Append(");").ToString(),
                   output.Append(" INTO ").Append(_TABLE_VARIABLE).Append(" (").Append(into).Append(')').ToString(),
                   select.Append(" FROM ").Append(_TABLE_VARIABLE).Append(';').ToString(),
                   rowNumberColumnName)
                : new SqlServerMergeOutputSql(String.Empty, output.ToString(), String.Empty, rowNumberColumnName);
   }

   // A rowversion/timestamp column cannot receive an explicit value.
   private static string GetStoreType(string storeType)
   {
      return storeType.Equals("rowversion", StringComparison.OrdinalIgnoreCase) || storeType.Equals("timestamp", StringComparison.OrdinalIgnoreCase)
                ? "binary(8)"
                : storeType;
   }

   // Collects the members of "output.Inserted" and "output.Deleted" that the projection reads.
   private sealed class MemberCollector(ParameterExpression parameter) : ExpressionVisitor
   {
      public HashSet<string> InsertedMembers { get; } = [];
      public HashSet<string> DeletedMembers { get; } = [];
      public bool AllInserted { get; private set; }
      public bool AllDeleted { get; private set; }
      public bool UsesInserted { get; private set; }
      public bool UsesDeleted { get; private set; }
      public bool UsesRowNumber { get; private set; }

      protected override Expression VisitMember(MemberExpression node)
      {
         if (node.Expression == parameter && node.Member.Name == nameof(SqlServerMergeOutput<T>.RowNumber))
         {
            UsesRowNumber = true;
            return node;
         }

         // output.Inserted.Name
         if (IsSide(node.Expression, out var isInserted))
         {
            (isInserted ? InsertedMembers : DeletedMembers).Add(node.Member.Name);
            Use(isInserted);
            return node;
         }

         // output.Inserted: the whole entity
         if (IsSide(node, out isInserted))
         {
            if (isInserted)
               AllInserted = true;
            else
               AllDeleted = true;

            Use(isInserted);
            return node;
         }

         // output.Action
         if (node.Expression == parameter)
            return node;

         return base.VisitMember(node);
      }

      protected override Expression VisitParameter(ParameterExpression node)
      {
         // The output row is used as a whole, for example passed to a method: load everything.
         if (node == parameter)
         {
            AllInserted = true;
            AllDeleted = true;
            UsesInserted = true;
            UsesDeleted = true;
            UsesRowNumber = true;
         }

         return node;
      }

      private void Use(bool isInserted)
      {
         if (isInserted)
            UsesInserted = true;
         else
            UsesDeleted = true;
      }

      private bool IsSide(Expression? expression, out bool isInserted)
      {
         isInserted = false;

         if (expression is not MemberExpression { Expression: ParameterExpression owner } member || owner != parameter)
            return false;

         if (member.Member.Name == nameof(SqlServerMergeOutput<T>.Inserted))
         {
            isInserted = true;
            return true;
         }

         return member.Member.Name == nameof(SqlServerMergeOutput<T>.Deleted);
      }
   }
}
