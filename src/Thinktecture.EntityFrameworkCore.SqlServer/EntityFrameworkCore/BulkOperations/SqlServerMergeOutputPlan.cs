using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Text;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// The parts of the SQL batch that return the <c>OUTPUT</c> rows of a <c>MERGE</c> statement.
/// </summary>
/// <param name="Declaration">Declares the table variable that receives the rows; precedes the <c>MERGE</c> statement.</param>
/// <param name="OutputClause">The <c>OUTPUT ... INTO</c> clause; ends the <c>MERGE</c> statement.</param>
/// <param name="Select">Selects the rows of the table variable; follows the <c>MERGE</c> statement.</param>
internal sealed record SqlServerMergeOutputSql(string Declaration, string OutputClause, string Select);

/// <summary>
/// Translates the projection of a <c>MERGE</c> result to an <c>OUTPUT</c> clause and materializes the returned rows.
/// </summary>
/// <remarks>
/// The rows are written into a table variable first (<c>OUTPUT ... INTO</c>), because SQL Server rejects <c>OUTPUT</c> without <c>INTO</c> if the target table has enabled triggers.
/// </remarks>
[SuppressMessage("Usage", "EF1001:Internal EF Core API usage.")]
internal sealed class SqlServerMergeOutputPlan<T, TResult>
   where T : class
{
   private const string _TABLE_VARIABLE = "@MergeOutput";
   private const string _ACTION_COLUMN = "Action";

   private readonly OutputColumn[] _columns;
   private readonly Func<SqlServerMergeOutput<T>, TResult> _projection;
   private readonly Func<T> _createEntity;
   private readonly bool _usesInserted;
   private readonly bool _usesDeleted;

   public SqlServerMergeOutputSql Sql { get; }

   private SqlServerMergeOutputPlan(
      OutputColumn[] columns,
      Func<SqlServerMergeOutput<T>, TResult> projection,
      Func<T> createEntity,
      SqlServerMergeOutputSql sql)
   {
      _columns = columns;
      _projection = projection;
      _createEntity = createEntity;
      _usesInserted = columns.Any(static column => column.IsInserted);
      _usesDeleted = columns.Any(static column => !column.IsInserted);
      Sql = sql;
   }

   public static SqlServerMergeOutputPlan<T, TResult> Create(
      IEntityType entityType,
      ISqlGenerationHelper sqlGenerationHelper,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output)
   {
      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                        ?? throw new InvalidOperationException($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");

      var collector = new MemberCollector(output.Parameters[0]);
      collector.Visit(output.Body);

      var columns = new List<OutputColumn>();
      AddColumns(columns, entityType, storeObject, isInserted: true, collector.AllInserted, collector.InsertedMembers);
      AddColumns(columns, entityType, storeObject, isInserted: false, collector.AllDeleted, collector.DeletedMembers);

      return new SqlServerMergeOutputPlan<T, TResult>(
         columns.ToArray(),
         output.Compile(),
         CreateEntityFactory(),
         CreateSql(sqlGenerationHelper, columns));
   }

   public async Task<List<TResult>> ReadAsync(DbDataReader reader, CancellationToken cancellationToken)
   {
      var results = new List<TResult>();

      while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
      {
         var row = new SqlServerMergeOutput<T> { Action = ParseAction(reader.GetString(0)) };

         if (_usesInserted)
            row.Inserted = _createEntity();

         if (_usesDeleted)
            row.Deleted = _createEntity();

         foreach (var column in _columns)
         {
            // A NULL keeps the default of the property: the deleted columns of an inserted row are NULL.
            if (reader.IsDBNull(column.Ordinal))
               continue;

            var value = column.Read(reader, column.Ordinal);

            if (column.Converter is not null)
               value = column.Converter.ConvertFromProvider(value);

            column.Setter(column.IsInserted ? row.Inserted : row.Deleted, value);
         }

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

   private static void AddColumns(
      List<OutputColumn> columns,
      IEntityType entityType,
      StoreObjectIdentifier storeObject,
      bool isInserted,
      bool all,
      HashSet<string> memberNames)
   {
      IEnumerable<IProperty> properties;

      if (all)
      {
         properties = entityType.GetProperties().Where(property => !property.IsShadowProperty() && property.GetColumnName(storeObject) is not null);
      }
      else
      {
         properties = memberNames.Select(name => entityType.FindProperty(name) is { } property && property.GetColumnName(storeObject) is not null
                                                    ? property
                                                    : throw new NotSupportedException($"'{name}' is not a scalar property of the entity '{entityType.DisplayName()}' that is mapped to a column of table '{storeObject.Name}'. Only such properties can be selected from the OUTPUT clause."));
      }

      foreach (var property in properties)
      {
         // The first column of the result is the action.
         columns.Add(new OutputColumn(isInserted, property, storeObject, columns.Count + 1));
      }
   }

   private static Func<T> CreateEntityFactory()
   {
      var constructor = typeof(T).GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, Type.EmptyTypes);

      // The properties that are not selected keep their default values, so the constructor is not required.
      return constructor is null || typeof(T).IsAbstract
                ? static () => (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T))
                : Expression.Lambda<Func<T>>(Expression.New(constructor)).Compile();
   }

   private static SqlServerMergeOutputSql CreateSql(ISqlGenerationHelper sqlGenerationHelper, List<OutputColumn> columns)
   {
      var action = sqlGenerationHelper.DelimitIdentifier(_ACTION_COLUMN);

      var declaration = new StringBuilder("DECLARE ").Append(_TABLE_VARIABLE).Append(" TABLE (").Append(action).Append(" nvarchar(10) NOT NULL");
      var output = new StringBuilder("OUTPUT $action");
      var into = new StringBuilder(action);
      var select = new StringBuilder("SELECT ").Append(action);

      foreach (var column in columns)
      {
         var name = sqlGenerationHelper.DelimitIdentifier(column.Name);

         declaration.Append(", ").Append(name).Append(' ').Append(column.StoreType).Append(" NULL");
         output.Append(", ").Append(column.IsInserted ? "inserted." : "deleted.").Append(sqlGenerationHelper.DelimitIdentifier(column.ColumnName));
         into.Append(", ").Append(name);
         select.Append(", ").Append(name);
      }

      return new SqlServerMergeOutputSql(
         declaration.Append(");").ToString(),
         output.Append(" INTO ").Append(_TABLE_VARIABLE).Append(" (").Append(into).Append(')').ToString(),
         select.Append(" FROM ").Append(_TABLE_VARIABLE).Append(';').ToString());
   }

   private sealed class OutputColumn
   {
      public bool IsInserted { get; }
      public int Ordinal { get; }
      public string Name { get; }
      public string ColumnName { get; }
      public string StoreType { get; }
      public ValueConverter? Converter { get; }
      public Func<DbDataReader, int, object?> Read { get; }
      public Action<object, object?> Setter { get; }

      public OutputColumn(bool isInserted, IProperty property, StoreObjectIdentifier storeObject, int ordinal)
      {
         var typeMapping = property.GetRelationalTypeMapping();

         IsInserted = isInserted;
         Ordinal = ordinal;
         Name = $"{(isInserted ? 'i' : 'd')}{ordinal}";
         ColumnName = property.GetColumnName(storeObject)!;
         StoreType = GetStoreType(property.GetColumnType(storeObject) ?? typeMapping.StoreType);
         Converter = typeMapping.Converter;
         Read = CreateReader(typeMapping);
         Setter = CreateSetter(property);
      }

      // A rowversion/timestamp column cannot receive an explicit value.
      private static string GetStoreType(string storeType)
      {
         return storeType.Equals("rowversion", StringComparison.OrdinalIgnoreCase) || storeType.Equals("timestamp", StringComparison.OrdinalIgnoreCase)
                   ? "binary(8)"
                   : storeType;
      }

      // The setter or the backing field may be private, the setter may be init-only.
      private static Action<object, object?> CreateSetter(IProperty property)
      {
         if (property.PropertyInfo?.SetMethod is { } setMethod)
         {
            var instance = Expression.Parameter(typeof(object));
            var value = Expression.Parameter(typeof(object));
            var call = Expression.Call(Expression.Convert(instance, setMethod.DeclaringType!), setMethod, Expression.Convert(value, setMethod.GetParameters()[0].ParameterType));

            return Expression.Lambda<Action<object, object?>>(call, instance, value).Compile();
         }

         var field = property.FieldInfo ?? throw new InvalidOperationException($"The property '{property.DeclaringType.DisplayName()}.{property.Name}' has neither a setter nor a backing field, so it cannot be selected from the OUTPUT clause.");

         return field.SetValue;
      }

      private static Func<DbDataReader, int, object?> CreateReader(RelationalTypeMapping typeMapping)
      {
         var reader = Expression.Parameter(typeof(DbDataReader));
         var ordinal = Expression.Parameter(typeof(int));
         var call = Expression.Call(reader, typeMapping.GetDataReaderMethod(), ordinal);

         return Expression.Lambda<Func<DbDataReader, int, object?>>(Expression.Convert(call, typeof(object)), reader, ordinal).Compile();
      }
   }

   // Collects the members of "output.Inserted" and "output.Deleted" that the projection reads.
   private sealed class MemberCollector(ParameterExpression parameter) : ExpressionVisitor
   {
      public HashSet<string> InsertedMembers { get; } = [];
      public HashSet<string> DeletedMembers { get; } = [];
      public bool AllInserted { get; private set; }
      public bool AllDeleted { get; private set; }

      protected override Expression VisitMember(MemberExpression node)
      {
         // output.Inserted.Name
         if (IsSide(node.Expression, out var isInserted))
         {
            (isInserted ? InsertedMembers : DeletedMembers).Add(node.Member.Name);
            return node;
         }

         // output.Inserted: the whole entity
         if (IsSide(node, out isInserted))
         {
            if (isInserted)
               AllInserted = true;
            else
               AllDeleted = true;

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
         }

         return node;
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
