using System.Data.Common;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

/// <summary>
/// Describes a column that a bulk operation returns from the database.
/// This is an internal API. It may be changed or removed without notice.
/// </summary>
/// <param name="Property">The property that is mapped to the column.</param>
/// <param name="ColumnName">The name of the column.</param>
/// <param name="StoreType">The store type of the column.</param>
public readonly record struct BulkOperationOutputColumn(IProperty Property, string ColumnName, string StoreType);

/// <summary>
/// Materializes the entities of the rows that a bulk operation returns from the database.
/// This is an internal API. It may be changed or removed without notice.
/// </summary>
/// <remarks>
/// The entities are created by the materializer of EF Core, like the entities of a no-tracking query: the constructor of the entity runs,
/// the access mode of a property decides whether the backing field or the setter is written, and materialization interceptors apply. The entities are not tracked.
/// The columns are the properties that the projection reads, followed by the properties that the constructors of the created entity and of its required complex types need. If the whole entity is read and the entity type has derived types,
/// the discriminator column follows, and the discriminator decides which type is created, because the type that is stored in the database can differ from the type of the input.
/// If the discriminator value is NULL or belongs to no concrete type of the hierarchy of <typeparamref name="T"/>, the row is created as the entity type of <typeparamref name="T"/>.
/// If this entity type is abstract, such a row throws an <see cref="InvalidOperationException"/>.
/// Otherwise, every row is created as the entity type of <typeparamref name="T"/>, or as its first concrete derived type if it is abstract.
/// A property that is not read, and a property whose column is NULL, gets the default value of its type, so the value of a field initializer is replaced.
/// An optional complex property that is not read is <c>null</c>, and a required complex property that is not read has default member values.
/// </remarks>
/// <typeparam name="T">Type of the entity.</typeparam>
public sealed class BulkOperationOutputMapper<T>
   where T : class
{
   private readonly DbContext _context;
   private readonly Column[] _columns;
   private readonly int _discriminatorIndex;
   private readonly Dictionary<object, ConcreteType> _concreteTypes;
   private readonly ConcreteType? _fallback;
   private readonly IEntityType _entityType;

   /// <summary>
   /// The columns to return, in the order in which <see cref="Read"/> reads them.
   /// </summary>
   public IReadOnlyList<BulkOperationOutputColumn> Columns { get; }

   private BulkOperationOutputMapper(
      DbContext context,
      IEntityType entityType,
      Column[] columns,
      int discriminatorIndex,
      Dictionary<object, ConcreteType> concreteTypes,
      ConcreteType? fallback)
   {
      _context = context;
      _entityType = entityType;
      _columns = columns;
      _discriminatorIndex = discriminatorIndex;
      _concreteTypes = concreteTypes;
      _fallback = fallback;
      Columns = columns.Select(static column => new BulkOperationOutputColumn(column.Property, column.ColumnName, column.StoreType)).ToList();
   }

   /// <summary>
   /// Creates the mapper.
   /// </summary>
   /// <param name="context">The context that the materializer uses, for example for services that are injected into the entity.</param>
   /// <param name="entityType">The entity type of the table.</param>
   /// <param name="storeObject">The table.</param>
   /// <param name="all">Indication whether all properties are read, i.e. the projection uses the whole entity.</param>
   /// <param name="memberNames">The names of the properties that the projection reads.</param>
   /// <param name="cache">The cache of the delegates that read the columns and create the entities.</param>
   /// <returns>The mapper.</returns>
   /// <exception cref="NotSupportedException">A member is not a scalar property that is mapped to a column of the table, or the whole entity is read and the entity has a complex property or an owned type that is stored in the same table.</exception>
   /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="entityType"/>, <paramref name="memberNames"/> or <paramref name="cache"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The entity type and all its derived types are abstract.</exception>
   public static BulkOperationOutputMapper<T> Create(
      DbContext context,
      IEntityType entityType,
      StoreObjectIdentifier storeObject,
      bool all,
      IReadOnlyCollection<string> memberNames,
      BulkOperationOutputDelegateCache cache)
   {
      ArgumentNullException.ThrowIfNull(context);
      ArgumentNullException.ThrowIfNull(entityType);
      ArgumentNullException.ThrowIfNull(memberNames);
      ArgumentNullException.ThrowIfNull(cache);

      // The members are validated even if the whole entity is read, so that a projection like "new { Entity = row.New, row.New.Parent }" is rejected.
      var members = memberNames.Select(name => entityType.FindProperty(name) is { } property && property.GetColumnName(storeObject) is not null
                                                  ? property
                                                  : throw new NotSupportedException($"'{name}' is not a scalar property of the entity '{entityType.DisplayName()}' that is mapped to a column of table '{storeObject.Name}'. Only such properties can be selected from the returned row."))
                               .ToList();

      if (all)
         EnsureNoUnsupportedMembers(entityType, storeObject);

      var hierarchy = entityType.GetDerivedTypesInclusive().Where(static type => !type.IsAbstract()).ToList();

      if (hierarchy.Count == 0)
         throw new InvalidOperationException($"The entity type '{entityType.DisplayName()}' and its derived types are abstract, so no entity can be created.");

      // A member projection reads no discriminator, so its rows are created as the fallback type.
      var fallbackType = entityType.IsAbstract() ? hierarchy[0] : entityType;
      var createdTypes = all ? hierarchy : [fallbackType];

      // A constructor that validates its arguments would throw after the write if its properties were not loaded.
      // The whole entity has no shadow properties, so a shadow property that is bound to a constructor parameter is added here.
      var properties = (all ? GetAllProperties(entityType, storeObject) : members)
                       .Union(createdTypes.SelectMany(GetConstructorBoundProperties).Where(property => property.GetColumnName(storeObject) is not null))
                       .ToList();

      var discriminator = all && entityType.GetDerivedTypes().Any() ? entityType.FindDiscriminatorProperty() : null;
      var columns = properties.Select(property => new Column(property, storeObject, cache)).ToList();
      var discriminatorIndex = -1;

      if (discriminator is not null)
      {
         discriminatorIndex = properties.IndexOf(discriminator);

         if (discriminatorIndex < 0)
         {
            discriminatorIndex = columns.Count;
            columns.Add(new Column(discriminator, storeObject, cache));
         }
      }

      var source = context.GetService<IStructuralTypeMaterializerSource>();
      var concreteTypes = new Dictionary<object, ConcreteType>();
      ConcreteType? fallback = null;

      foreach (var type in createdTypes)
      {
         var concreteType = new ConcreteType(cache.GetMaterializer(type, source), CreateTemplate(type), columns.Select(column => column.GetSlot(type)).ToArray());

         if (type == fallbackType)
            fallback = concreteType;

         if (discriminator is not null && type.GetDiscriminatorValue() is { } value)
            concreteTypes[value] = concreteType;
      }

      // If the discriminator decides the type, an abstract entity type has no fallback, so a row with an unknown discriminator value throws.
      if (discriminator is not null && entityType.IsAbstract())
         fallback = null;

      return new BulkOperationOutputMapper<T>(context, entityType, columns.ToArray(), discriminatorIndex, concreteTypes, fallback);
   }

   /// <summary>
   /// Reads an entity from the current row of <paramref name="reader"/>.
   /// </summary>
   /// <param name="reader">The reader, positioned on a row.</param>
   /// <param name="firstOrdinal">The ordinal of the first column of the entity.</param>
   /// <returns>The entity.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The whole entity is read, the discriminator value of the row is NULL or belongs to no concrete type of the hierarchy, and the entity type of <typeparamref name="T"/> is abstract.</exception>
   public T Read(DbDataReader reader, int firstOrdinal)
   {
      ArgumentNullException.ThrowIfNull(reader);

      var concreteType = GetConcreteType(reader, firstOrdinal);
      var values = (object?[])concreteType.Template.Clone();

      for (var i = 0; i < _columns.Length; i++)
      {
         var slot = concreteType.Slots[i];
         var ordinal = firstOrdinal + i;

         // A database NULL leaves the value of the template.
         if (slot >= 0 && !reader.IsDBNull(ordinal))
            values[slot] = _columns[i].ReadValue(reader, ordinal);
      }

      return (T)concreteType.Materialize(new MaterializationContext(new ValueBuffer(values), _context));
   }

   private ConcreteType GetConcreteType(DbDataReader reader, int firstOrdinal)
   {
      if (_discriminatorIndex < 0)
         return _fallback ?? throw new InvalidOperationException("The type has no discriminator column and no concrete fallback type.");

      var ordinal = firstOrdinal + _discriminatorIndex;
      var value = reader.IsDBNull(ordinal) ? null : _columns[_discriminatorIndex].ReadValue(reader, ordinal);

      // A NULL value, or a value of a type outside the hierarchy of T (for example of a sibling type), creates the fallback type.
      if (value is not null && _concreteTypes.TryGetValue(value, out var concreteType))
         return concreteType;

      return _fallback ?? throw new InvalidOperationException($"The row returned by the database has the discriminator value '{value ?? "NULL"}', which belongs to no concrete entity type of the hierarchy of '{_entityType.DisplayName()}'. '{_entityType.DisplayName()}' is abstract, so no entity can be created for the row.");
   }

   // The whole entity has the scalar properties only. Complex properties and owned types that are stored in the table would be missing
   // in the returned entity, so the projection must select their scalar properties explicitly.
   private static void EnsureNoUnsupportedMembers(IEntityType entityType, StoreObjectIdentifier storeObject)
   {
      // The members of the base types are inherited, the members of the derived types are declared on them.
      var complexProperty = entityType.GetComplexProperties()
                                      .Concat(entityType.GetDerivedTypes().SelectMany(static type => type.GetDeclaredComplexProperties()))
                                      .FirstOrDefault();

      if (complexProperty is not null)
         throw new NotSupportedException($"The entity '{entityType.DisplayName()}' has the complex property '{complexProperty.Name}', so it cannot be returned as a whole entity. Select scalar properties of the entity instead. Members of a complex property cannot be selected.");

      var ownedType = entityType.GetNavigations()
                                .Concat(entityType.GetDerivedTypes().SelectMany(static type => type.GetDeclaredNavigations()))
                                .FirstOrDefault(navigation => navigation.ForeignKey.IsOwnership && StoreObjectIdentifier.Create(navigation.TargetEntityType, StoreObjectType.Table) == storeObject);

      if (ownedType is not null)
         throw new NotSupportedException($"The entity '{entityType.DisplayName()}' has the owned type '{ownedType.Name}' that is stored in the same table, so it cannot be returned as a whole entity. Select scalar properties of the entity instead. Members of an owned type cannot be selected.");
   }

   private static List<IProperty> GetAllProperties(IEntityType entityType, StoreObjectIdentifier storeObject)
   {
      return entityType.GetProperties()
                       .Concat(entityType.GetDerivedTypes().SelectMany(static type => type.GetDeclaredProperties()))
                       .Where(property => !property.IsShadowProperty() && property.GetColumnName(storeObject) is not null)
                       .ToList();
   }

   // The properties that are bound to the constructor parameters of the type and of every complex type that the materializer always creates.
   // A complex property that is mapped to JSON (also a complex collection) is not written by the materializer.
   private static IEnumerable<IProperty> GetConstructorBoundProperties(ITypeBase type)
   {
      var properties = type.ConstructorBinding?.ParameterBindings.SelectMany(static binding => binding.ConsumedProperties).OfType<IProperty>() ?? [];

      return properties.Concat(type.GetComplexProperties()
                                   .Where(static property => !property.IsNullable && !property.IsCollection && !property.ComplexType.IsMappedToJson())
                                   .SelectMany(static property => GetConstructorBoundProperties(property.ComplexType)));
   }

   // The values of a row without any read column. The materializer reads the value of a property at the index of the property.
   private static object?[] CreateTemplate(IEntityType entityType)
   {
      var properties = entityType.GetFlattenedProperties().ToList();
      var template = new object?[properties.Max(static property => property.GetIndex()) + 1];

      foreach (var property in properties)
      {
         // The materializer cannot convert null to a non-nullable value type, but it creates an optional complex type unless its values are null.
         if (property.ClrType.IsValueType && Nullable.GetUnderlyingType(property.ClrType) is null && !IsInOptionalComplexType(property.DeclaringType))
            template[property.GetIndex()] = Activator.CreateInstance(property.ClrType);
      }

      return template;
   }

   private static bool IsInOptionalComplexType(ITypeBase type)
   {
      return type is IComplexType { ComplexProperty: var property } && (property.IsNullable || IsInOptionalComplexType(property.DeclaringType));
   }

   // Template: the values of the properties that are not read, at the index of the property.
   // Slots: the index of the property per column, or -1 if the property does not belong to this type, i.e. it is declared on another type of the hierarchy.
   private sealed record ConcreteType(Func<MaterializationContext, object> Materialize, object?[] Template, int[] Slots);

   private sealed class Column
   {
      private readonly Func<DbDataReader, int, object?> _read;

      public IProperty Property { get; }
      public string ColumnName { get; }
      public string StoreType { get; }

      public Column(IProperty property, StoreObjectIdentifier storeObject, BulkOperationOutputDelegateCache cache)
      {
         Property = property;
         _read = cache.GetReader(property);
         ColumnName = property.GetColumnName(storeObject) ?? throw new InvalidOperationException($"The property '{property.Name}' is not mapped to a column of the table '{storeObject.DisplayName()}'.");
         StoreType = property.GetColumnType(storeObject) ?? property.GetRelationalTypeMapping().StoreType;
      }

      public int GetSlot(IEntityType entityType)
      {
         return Property.DeclaringType.ContainingEntityType.IsAssignableFrom(entityType) ? Property.GetIndex() : -1;
      }

      public object? ReadValue(DbDataReader reader, int ordinal) => _read(reader, ordinal);
   }
}
