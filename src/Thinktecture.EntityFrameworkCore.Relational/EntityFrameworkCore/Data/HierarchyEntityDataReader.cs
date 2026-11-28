using System.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Thinktecture.EntityFrameworkCore.Data;

/// <summary>
/// Data reader for entities of a table-per-hierarchy (TPH) mapping.
/// Every row is read with the getters of its runtime entity type, and the discriminator is the configured value of that type.
/// </summary>
/// <typeparam name="TEntity">Type of the entity.</typeparam>
internal sealed class HierarchyEntityDataReader<TEntity> : IEntityDataReader<TEntity>
{
   private static readonly Func<DbContext, TEntity, object?> _nullGetter = static (_, _) => null;

   private readonly DbContext _ctx;
   private readonly IPropertyGetterCache _propertyGetterCache;
   private readonly IEntityType _entityType;
   private readonly IEnumerator<TEntity> _enumerator;
   private readonly IReadOnlyList<TEntity>? _entities;
   private readonly List<TEntity>? _readEntities;
   private readonly StoreObjectIdentifier _storeObject;
   private readonly string?[] _columnNames;
   private readonly string? _discriminatorColumn;
   private readonly IReadOnlyList<IEntityType> _concreteTypes;

   // null if T has exactly one concrete type, i.e. its own entity type; then _currentGetters never changes.
   private readonly Dictionary<Type, Func<DbContext, TEntity, object?>[]>? _gettersByClrType;
   private Func<DbContext, TEntity, object?>[] _currentGetters;
   private Type? _lastClrType;

   /// <inheritdoc />
   public IReadOnlyList<PropertyWithNavigations> Properties { get; }

   /// <inheritdoc />
   public int RowsRead { get; private set; }

   /// <inheritdoc />
   public int FieldCount => Properties.Count;

   public HierarchyEntityDataReader(
      DbContext ctx,
      IPropertyGetterCache propertyGetterCache,
      IEntityType entityType,
      IEnumerable<TEntity> entities,
      IReadOnlyList<PropertyWithNavigations> properties,
      bool ensureReadEntitiesCollection)
   {
      ArgumentNullException.ThrowIfNull(entities);

      _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
      _propertyGetterCache = propertyGetterCache ?? throw new ArgumentNullException(nameof(propertyGetterCache));
      _entityType = entityType ?? throw new ArgumentNullException(nameof(entityType));
      Properties = properties ?? throw new ArgumentNullException(nameof(properties));

      if (properties.Count == 0)
         throw new ArgumentException("The properties collection cannot be empty.", nameof(properties));

      _storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                     ?? throw new InvalidOperationException($"The entity type '{entityType.DisplayName()}' is not mapped to a table.");
      _columnNames = new string?[properties.Count];

      for (var i = 0; i < properties.Count; i++)
      {
         var property = properties[i];

         if (property.Navigations.Count == 0)
         {
            _columnNames[i] = property.Property.GetColumnName(_storeObject)
                              ?? throw new ArgumentException($"The property '{property.Property.Name}' of '{property.Property.DeclaringType.DisplayName()}' is not mapped to the table of the entity type '{entityType.DisplayName()}'.", nameof(properties));
         }
      }

      _discriminatorColumn = (entityType.FindDiscriminatorProperty() ?? throw new ArgumentException($"The entity type '{entityType.DisplayName()}' has no discriminator.", nameof(entityType)))
         .GetColumnName(_storeObject);
      _concreteTypes = entityType.GetConcreteDerivedTypesInclusive().ToList();

      if (_concreteTypes.Count == 1 && _concreteTypes[0] == entityType)
      {
         _currentGetters = BuildGetters(entityType);
      }
      else
      {
         _gettersByClrType = [];
         _currentGetters = [];
      }

      _enumerator = entities.GetEnumerator();

      if (ensureReadEntitiesCollection)
      {
         if (entities is IReadOnlyList<TEntity> entityList)
         {
            _entities = entityList;
         }
         else
         {
            _readEntities = [];
         }
      }
   }

   private Func<DbContext, TEntity, object?>[] BuildGetters(IEntityType concreteType)
   {
      var getters = new Func<DbContext, TEntity, object?>[Properties.Count];
      var propertiesByColumn = new Dictionary<string, IProperty>();

      foreach (var property in concreteType.GetFlattenedProperties())
      {
         if (property.GetColumnName(_storeObject) is { } name)
            propertiesByColumn.TryAdd(name, property);
      }

      for (var i = 0; i < Properties.Count; i++)
      {
         var columnName = _columnNames[i];

         if (Properties[i].Navigations.Count != 0)
         {
            // Owned types are declared on T or its base types only, so the getter is the same for every concrete type.
            getters[i] = _propertyGetterCache.GetPropertyGetter<TEntity>(Properties[i]);
         }
         else if (columnName == _discriminatorColumn)
         {
            var discriminator = concreteType.FindDiscriminatorProperty()!;
            var value = concreteType.GetDiscriminatorValue();
            var converter = discriminator.GetValueConverter() ?? discriminator.GetTypeMapping().Converter;

            if (value is not null && converter is not null)
               value = converter.ConvertToProvider(value);

            getters[i] = (_, _) => value;
         }
         else
         {
            getters[i] = propertiesByColumn.TryGetValue(columnName!, out var ownProperty)
                            ? _propertyGetterCache.GetPropertyGetter<TEntity>(new PropertyWithNavigations(ownProperty, []))
                            : _nullGetter;
         }
      }

      return getters;
   }

   /// <inheritdoc />
   public int GetPropertyIndex(PropertyWithNavigations property)
   {
      for (var i = 0; i < Properties.Count; i++)
      {
         if (property.Equals(Properties[i]))
            return i;
      }

      if (property.Navigations.Count == 0 && property.Property.GetColumnName(_storeObject) is { } columnName)
      {
         for (var i = 0; i < _columnNames.Length; i++)
         {
            if (columnName == _columnNames[i])
               return i;
         }
      }

      throw new ArgumentException($"The property '{property.Property.Name}' of type '{property.Property.ClrType.ShortDisplayName()}' cannot be read by current reader.");
   }

   /// <inheritdoc />
   public IReadOnlyList<TEntity> GetReadEntities()
   {
      return _entities ?? _readEntities ?? throw new InvalidOperationException("'Read entities' were not requested previously.");
   }

   /// <inheritdoc />
#pragma warning disable 8766
   public object? GetValue(int i)
#pragma warning restore 8766
   {
      return _currentGetters[i](_ctx, _enumerator.Current);
   }

   /// <inheritdoc />
   public bool Read()
   {
      if (!_enumerator.MoveNext())
         return false;

      if (_gettersByClrType is not null)
      {
         var clrType = _enumerator.Current!.GetType();

         if (!ReferenceEquals(clrType, _lastClrType))
         {
            if (!_gettersByClrType.TryGetValue(clrType, out var getters))
            {
               var runtimeType = _ctx.Model.FindRuntimeEntityType(clrType);

               if (runtimeType is null || !_concreteTypes.Contains(runtimeType))
                  throw new InvalidOperationException($"The entity of type '{clrType.ShortDisplayName()}' cannot be read as '{typeof(TEntity).ShortDisplayName()}', because its entity type '{runtimeType?.DisplayName() ?? "<not mapped>"}' is not a concrete entity type of '{_entityType.DisplayName()}'.");

               getters = BuildGetters(runtimeType);
               _gettersByClrType.Add(clrType, getters);
            }

            _lastClrType = clrType;
            _currentGetters = getters;
         }
      }

      RowsRead++;
      _readEntities?.Add(_enumerator.Current);
      return true;
   }

   /// <inheritdoc />
   public bool IsDBNull(int i)
   {
      // we are reading entities (.NET objects), there must be no properties of type "DBNull".
      return false;
   }

   /// <inheritdoc />
   public void Dispose()
   {
      _enumerator.Dispose();
   }

   // The following methods are not needed for bulk insert.
   // ReSharper disable ArrangeMethodOrOperatorBody
   object IDataRecord.this[int i] => throw new NotSupportedException();
   object IDataRecord.this[string name] => throw new NotSupportedException();
   int IDataReader.Depth => throw new NotSupportedException();
   int IDataReader.RecordsAffected => throw new NotSupportedException();
   bool IDataReader.IsClosed => throw new NotSupportedException();
   void IDataReader.Close() => throw new NotSupportedException();
   string IDataRecord.GetName(int i) => throw new NotSupportedException();
   string IDataRecord.GetDataTypeName(int i) => throw new NotSupportedException();
   Type IDataRecord.GetFieldType(int i) => throw new NotSupportedException();
   int IDataRecord.GetValues(object[] values) => throw new NotSupportedException();
   int IDataRecord.GetOrdinal(string name) => throw new NotSupportedException();
   bool IDataRecord.GetBoolean(int i) => throw new NotSupportedException();
   byte IDataRecord.GetByte(int i) => throw new NotSupportedException();
   long IDataRecord.GetBytes(int i, long fieldOffset, byte[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
   char IDataRecord.GetChar(int i) => throw new NotSupportedException();
   long IDataRecord.GetChars(int i, long fieldOffset, char[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
   Guid IDataRecord.GetGuid(int i) => throw new NotSupportedException();
   short IDataRecord.GetInt16(int i) => throw new NotSupportedException();
   int IDataRecord.GetInt32(int i) => throw new NotSupportedException();
   long IDataRecord.GetInt64(int i) => throw new NotSupportedException();
   float IDataRecord.GetFloat(int i) => throw new NotSupportedException();
   double IDataRecord.GetDouble(int i) => throw new NotSupportedException();
   string IDataRecord.GetString(int i) => throw new NotSupportedException();
   decimal IDataRecord.GetDecimal(int i) => throw new NotSupportedException();
   DateTime IDataRecord.GetDateTime(int i) => throw new NotSupportedException();
   IDataReader IDataRecord.GetData(int i) => throw new NotSupportedException();
   DataTable IDataReader.GetSchemaTable() => throw new NotSupportedException();

   bool IDataReader.NextResult() => throw new NotSupportedException();
   // ReSharper restore ArrangeMethodOrOperatorBody
}
