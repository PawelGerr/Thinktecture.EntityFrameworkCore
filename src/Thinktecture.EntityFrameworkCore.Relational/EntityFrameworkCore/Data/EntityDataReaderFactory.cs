using Microsoft.EntityFrameworkCore.Metadata;

namespace Thinktecture.EntityFrameworkCore.Data;

/// <summary>
/// Factory for <see cref="IEntityDataReader{T}"/>.
/// </summary>
// ReSharper disable once ClassNeverInstantiated.Global
public sealed class EntityDataReaderFactory : IEntityDataReaderFactory
{
   private readonly IPropertyGetterCache _propertyGetterCache;

   /// <summary>
   /// Initializes new instance of <see cref="EntityDataReaderFactory"/>
   /// </summary>
   /// <param name="propertyGetterCache">Property getter cache.</param>
   public EntityDataReaderFactory(IPropertyGetterCache propertyGetterCache)
   {
      _propertyGetterCache = propertyGetterCache ?? throw new ArgumentNullException(nameof(propertyGetterCache));
   }

   /// <inheritdoc />
   public IEntityDataReader<T> Create<T>(
      DbContext ctx,
      IEnumerable<T> entities,
      IReadOnlyList<PropertyWithNavigations> properties,
      bool ensureReadEntitiesCollection)
   {
      ArgumentNullException.ThrowIfNull(ctx);
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(properties);

      return new EntityDataReader<T>(ctx, _propertyGetterCache, entities, properties, ensureReadEntitiesCollection);
   }

   /// <summary>
   /// Creates an <see cref="IEntityDataReader{T}"/> for entities of type <typeparamref name="T"/> that belong to the provided <paramref name="entityType"/>.
   /// An entity type without a discriminator gets an <see cref="EntityDataReader{TEntity}"/>.
   /// An entity type with a discriminator (table-per-hierarchy) gets a reader that reads each entity with the properties and the discriminator value of its runtime entity type.
   /// </summary>
   /// <param name="ctx">Database context.</param>
   /// <param name="entityType">The entity type of <typeparamref name="T"/>.</param>
   /// <param name="entities">Entities to use by the data reader.</param>
   /// <param name="properties">Properties of the entity of type <typeparamref name="T"/> to generate the data reader for.</param>
   /// <param name="ensureReadEntitiesCollection">Makes sure the method <see cref="IEntityDataReader{T}.GetReadEntities"/> has a collection to return.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <returns>An instance of <see cref="IEntityDataReader{T}"/>.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="ctx"/>, <paramref name="entityType"/>, <paramref name="entities"/> or <paramref name="properties"/> is <c>null</c>.</exception>
   /// <exception cref="ArgumentException"><paramref name="properties"/> is empty, or the <paramref name="entityType"/> has a discriminator and a property without navigations is not mapped to the table of the <paramref name="entityType"/>.</exception>
   /// <exception cref="InvalidOperationException">The <paramref name="entityType"/> has a discriminator and is not mapped to a table.</exception>
   public IEntityDataReader<T> Create<T>(
      DbContext ctx,
      IEntityType entityType,
      IEnumerable<T> entities,
      IReadOnlyList<PropertyWithNavigations> properties,
      bool ensureReadEntitiesCollection)
   {
      ArgumentNullException.ThrowIfNull(ctx);
      ArgumentNullException.ThrowIfNull(entityType);
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(properties);

      if (entityType.FindDiscriminatorProperty() is null)
         return new EntityDataReader<T>(ctx, _propertyGetterCache, entities, properties, ensureReadEntitiesCollection);

      return new HierarchyEntityDataReader<T>(ctx, _propertyGetterCache, entityType, entities, properties, ensureReadEntitiesCollection);
   }
}
