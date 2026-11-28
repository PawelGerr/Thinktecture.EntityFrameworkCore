using Microsoft.EntityFrameworkCore.Metadata;

namespace Thinktecture.EntityFrameworkCore.Data;

/// <summary>
/// Factory for creation of <see cref="IEntityDataReader{T}"/>.
/// </summary>
public interface IEntityDataReaderFactory
{
   /// <summary>
   /// Creates an <see cref="IEntityDataReader{T}"/> for entities of type <typeparamref name="T"/>.
   /// The data reader reads the provided <paramref name="properties"/> only.
   /// </summary>
   /// <param name="ctx">Database context.</param>
   /// <param name="entities">Entities to use by the data reader.</param>
   /// <param name="properties">Properties of the entity of type <typeparamref name="T"/> to generate the data reader for.</param>
   /// <param name="ensureReadEntitiesCollection">Makes sure the method <see cref="IEntityDataReader{T}.GetReadEntities"/> has a collection to return.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <returns>An instance of <see cref="IEntityDataReader{T}"/>.</returns>
   IEntityDataReader<T> Create<T>(
      DbContext ctx,
      IEnumerable<T> entities,
      IReadOnlyList<PropertyWithNavigations> properties,
      bool ensureReadEntitiesCollection);

   /// <summary>
   /// Creates an <see cref="IEntityDataReader{T}"/> for entities of type <typeparamref name="T"/> that belong to the provided <paramref name="entityType"/>.
   /// The data reader reads the provided <paramref name="properties"/> only.
   /// An entity type with a discriminator (table-per-hierarchy) is read with the properties and the discriminator value of the runtime entity type of each entity.
   /// </summary>
   /// <remarks>
   /// The default implementation calls <see cref="Create{T}(DbContext,IEnumerable{T},IReadOnlyList{PropertyWithNavigations},bool)"/> for an entity type without a discriminator
   /// and throws <see cref="NotSupportedException"/> for an entity type with a discriminator.
   /// </remarks>
   /// <param name="ctx">Database context.</param>
   /// <param name="entityType">The entity type of <typeparamref name="T"/>.</param>
   /// <param name="entities">Entities to use by the data reader.</param>
   /// <param name="properties">Properties of the entity of type <typeparamref name="T"/> to generate the data reader for.</param>
   /// <param name="ensureReadEntitiesCollection">Makes sure the method <see cref="IEntityDataReader{T}.GetReadEntities"/> has a collection to return.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <returns>An instance of <see cref="IEntityDataReader{T}"/>.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="entityType"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException">The implementation does not override this method, and the <paramref name="entityType"/> has a discriminator.</exception>
   IEntityDataReader<T> Create<T>(
      DbContext ctx,
      IEntityType entityType,
      IEnumerable<T> entities,
      IReadOnlyList<PropertyWithNavigations> properties,
      bool ensureReadEntitiesCollection)
   {
      ArgumentNullException.ThrowIfNull(entityType);

      if (entityType.FindDiscriminatorProperty() is not null)
         throw new NotSupportedException($"The entity type '{entityType.Name}' is mapped to a table-per-hierarchy (TPH). The registered '{nameof(IEntityDataReaderFactory)}' of type '{GetType().Name}' must implement the overload 'Create<T>(DbContext, IEntityType, IEnumerable<T>, IReadOnlyList<PropertyWithNavigations>, bool)' to read such entities.");

      return Create(ctx, entities, properties, ensureReadEntitiesCollection);
   }
}
