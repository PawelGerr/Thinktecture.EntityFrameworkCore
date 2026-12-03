using System.Data.Common;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

/// <summary>
/// Translates the projection of a bulk operation result to the columns of a <c>RETURNING</c> clause and materializes the returned rows.
/// This is an internal API. It may be changed or removed without notice.
/// </summary>
/// <typeparam name="T">Type of the entity.</typeparam>
/// <typeparam name="TResult">Type of the result.</typeparam>
public sealed class BulkOperationReturningProjection<T, TResult>
   where T : class
{
   private readonly Column[] _columns;
   private readonly Func<BulkOperationOutput<T>, TResult> _projection;
   private readonly Func<T> _createEntity;

   /// <summary>
   /// The names of the columns to return, in the order in which <see cref="ReadAllAsync"/> reads them.
   /// </summary>
   public IReadOnlyList<string> ColumnNames { get; }

   private BulkOperationReturningProjection(Column[] columns, Func<BulkOperationOutput<T>, TResult> projection, Func<T> createEntity)
   {
      _columns = columns;
      _projection = projection;
      _createEntity = createEntity;
      ColumnNames = columns.Select(static column => column.ColumnName).ToList();
   }

   /// <summary>
   /// Creates the projection.
   /// </summary>
   /// <param name="entityType">The entity type of the table.</param>
   /// <param name="output">The projection of the result.</param>
   /// <returns>The projection.</returns>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column.</exception>
   public static BulkOperationReturningProjection<T, TResult> Create(IEntityType entityType, Expression<Func<BulkOperationOutput<T>, TResult>> output)
   {
      ArgumentNullException.ThrowIfNull(entityType);
      ArgumentNullException.ThrowIfNull(output);

      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                        ?? throw new InvalidOperationException($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");

      var collector = new MemberCollector(output.Parameters[0]);
      collector.Visit(output.Body);

      var properties = collector.All
                          ? entityType.GetProperties().Where(property => !property.IsShadowProperty() && property.GetColumnName(storeObject) is not null).ToList()
                          : collector.Members.Select(name => entityType.FindProperty(name) is { } property && property.GetColumnName(storeObject) is not null
                                                                ? property
                                                                : throw new NotSupportedException($"'{name}' is not a scalar property of the entity '{entityType.DisplayName()}' that is mapped to a column of table '{storeObject.Name}'. Only such properties can be selected from the RETURNING clause."))
                                             .ToList();

      // A statement without a column to return is invalid. The projection reads nothing from the row, so any column is good enough.
      if (properties.Count == 0)
         properties.Add(entityType.FindPrimaryKey()?.Properties[0] ?? entityType.GetProperties().First(property => property.GetColumnName(storeObject) is not null));

      return new BulkOperationReturningProjection<T, TResult>(properties.Select(property => new Column(property, storeObject)).ToArray(), output.Compile(), CreateEntityFactory());
   }

   /// <summary>
   /// Reads the current row of <paramref name="reader"/>. The columns are read by position, in the order of <see cref="ColumnNames"/>.
   /// </summary>
   /// <param name="reader">The reader, positioned on a row.</param>
   /// <returns>The result of the projection.</returns>
   public TResult Read(DbDataReader reader)
   {
      ArgumentNullException.ThrowIfNull(reader);

      var row = new BulkOperationOutput<T> { Inserted = _createEntity() };

      for (var i = 0; i < _columns.Length; i++)
      {
         // A NULL keeps the default of the property.
         if (reader.IsDBNull(i))
            continue;

         var column = _columns[i];
         var value = column.Read(reader, i);

         if (column.Converter is not null)
            value = column.Converter.ConvertFromProvider(value);

         column.Setter(row.Inserted, value);
      }

      return _projection(row);
   }

   /// <summary>
   /// Reads all rows of <paramref name="reader"/>.
   /// </summary>
   /// <param name="reader">The reader.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <returns>The results of the projection.</returns>
   public async Task<List<TResult>> ReadAllAsync(DbDataReader reader, CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(reader);

      var results = new List<TResult>();

      while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
      {
         results.Add(Read(reader));
      }

      return results;
   }

   private static Func<T> CreateEntityFactory()
   {
      var constructor = typeof(T).GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, Type.EmptyTypes);

      // The properties that are not selected keep their default values, so the constructor is not required.
      return constructor is null || typeof(T).IsAbstract
                ? static () => (T)RuntimeHelpers.GetUninitializedObject(typeof(T))
                : Expression.Lambda<Func<T>>(Expression.New(constructor)).Compile();
   }

   private sealed class Column
   {
      public string ColumnName { get; }
      public ValueConverter? Converter { get; }
      public Func<DbDataReader, int, object?> Read { get; }
      public Action<object, object?> Setter { get; }

      public Column(IProperty property, StoreObjectIdentifier storeObject)
      {
         var typeMapping = property.GetRelationalTypeMapping();

         ColumnName = property.GetColumnName(storeObject)!;
         Converter = typeMapping.Converter;
         Read = CreateReader(typeMapping);
         Setter = CreateSetter(property);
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

         var field = property.FieldInfo ?? throw new InvalidOperationException($"The property '{property.DeclaringType.DisplayName()}.{property.Name}' has neither a setter nor a backing field, so it cannot be selected from the RETURNING clause.");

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

   // Collects the members of "output.Inserted" that the projection reads.
   private sealed class MemberCollector(ParameterExpression parameter) : ExpressionVisitor
   {
      public HashSet<string> Members { get; } = [];
      public bool All { get; private set; }

      protected override Expression VisitMember(MemberExpression node)
      {
         // output.Inserted.Name
         if (IsInserted(node.Expression))
         {
            Members.Add(node.Member.Name);
            return node;
         }

         // output.Inserted: the whole entity
         if (IsInserted(node))
         {
            All = true;
            return node;
         }

         return base.VisitMember(node);
      }

      protected override Expression VisitParameter(ParameterExpression node)
      {
         // The output row is used as a whole, for example passed to a method: load everything.
         if (node == parameter)
            All = true;

         return node;
      }

      private bool IsInserted(Expression? expression)
      {
         return expression is MemberExpression { Expression: ParameterExpression owner } member
                && owner == parameter
                && member.Member.Name == nameof(BulkOperationOutput<T>.Inserted);
      }
   }
}
