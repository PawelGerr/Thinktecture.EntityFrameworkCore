using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;

// ReSharper disable once CheckNamespace
namespace Thinktecture;

/// <summary>
/// Extensions for <see cref="IEntityPropertiesProvider"/>.
/// </summary>
public static class BulkOperationsEntityPropertiesProviderExtensions
{
   /// <summary>
   /// Determines properties to include into a temp table into.
   /// </summary>
   /// <param name="entityPropertiesProvider">Entity properties provider.</param>
   /// <param name="entityType">Entity type.</param>
   /// <returns>Properties to include into a temp table.</returns>
   /// <remarks>
   /// For an entity type with a table-per-hierarchy (TPH) mapping, each column of the hierarchy table appears at most once in the result, and the discriminator is added to a non-empty result.
   /// </remarks>
   /// <exception cref="ArgumentNullException"><paramref name="entityType"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The root type of the table-per-hierarchy (TPH) mapping is not mapped to a table.</exception>
   /// <exception cref="NotSupportedException">An owned type is declared on a derived type of <paramref name="entityType"/>.</exception>
   public static IReadOnlyList<IProperty> DeterminePropertiesForTempTable(
      this IEntityPropertiesProvider? entityPropertiesProvider,
      IEntityType entityType)
   {
      ArgumentNullException.ThrowIfNull(entityType);

      var provider = entityPropertiesProvider ?? IEntityPropertiesProvider.Default;

      if (!BulkOperationHierarchy.IsHierarchy(entityType))
         return provider.GetPropertiesForTempTable(entityType);

      BulkOperationHierarchy.EnsureNoOwnedTypesOnDerivedTypes(entityType);
      var properties = BulkOperationHierarchy.Canonicalize(entityType, provider.GetPropertiesForTempTable(entityType));
      return BulkOperationHierarchy.AddDiscriminator(entityType, properties);
   }

   /// <summary>
   /// Determines key properties.
   /// </summary>
   /// <param name="entityPropertiesProvider">Entity properties provider.</param>
   /// <param name="entityType">Entity type.</param>
   /// <returns>Key properties.</returns>
   /// <remarks>
   /// For an entity type with a table-per-hierarchy (TPH) mapping, each column of the hierarchy table appears at most once in the result.
   /// </remarks>
   /// <exception cref="ArgumentNullException"><paramref name="entityType"/> is <c>null</c>.</exception>
   /// <exception cref="ArgumentException">The number of key properties is 0.</exception>
   /// <exception cref="InvalidOperationException">The root type of the table-per-hierarchy (TPH) mapping is not mapped to a table.</exception>
   /// <exception cref="NotSupportedException">The key properties contain a member that is declared on a derived type of <paramref name="entityType"/>.</exception>
   public static IReadOnlyList<IProperty> DetermineKeyProperties(
      this IEntityPropertiesProvider? entityPropertiesProvider,
      IEntityType entityType)
   {
      ArgumentNullException.ThrowIfNull(entityType);

      var properties = (entityPropertiesProvider ?? IEntityPropertiesProvider.Default).GetKeyProperties(entityType);

      if (properties is null or { Count: 0 })
         throw new ArgumentException("The number of key properties to perform JOIN/match on cannot be 0.");

      return BulkOperationHierarchy.Canonicalize(entityType, properties);
   }

   /// <summary>
   /// Determines properties to insert into a (temp) table.
   /// </summary>
   /// <param name="entityPropertiesProvider">Entity properties provider.</param>
   /// <param name="entityType">Entity type.</param>
   /// <param name="inlinedOwnTypes">Indication whether inlined (<c>true</c>), separated (<c>false</c>) or all owned types to return.</param>
   /// <returns>Properties to insert into a (temp) table.</returns>
   /// <remarks>
   /// For an entity type with a table-per-hierarchy (TPH) mapping, each column of the hierarchy table appears at most once in the result, and the discriminator is added to a non-empty result.
   /// </remarks>
   /// <exception cref="ArgumentNullException"><paramref name="entityType"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The root type of the table-per-hierarchy (TPH) mapping is not mapped to a table.</exception>
   /// <exception cref="NotSupportedException">An owned type is declared on a derived type of <paramref name="entityType"/>.</exception>
   public static IReadOnlyList<PropertyWithNavigations> DeterminePropertiesForInsert(
      this IEntityPropertiesProvider? entityPropertiesProvider,
      IEntityType entityType,
      bool? inlinedOwnTypes)
   {
      ArgumentNullException.ThrowIfNull(entityType);

      var provider = entityPropertiesProvider ?? IEntityPropertiesProvider.Default;

      if (!BulkOperationHierarchy.IsHierarchy(entityType))
         return provider.GetPropertiesForInsert(entityType, inlinedOwnTypes);

      BulkOperationHierarchy.EnsureNoOwnedTypesOnDerivedTypes(entityType);
      var properties = BulkOperationHierarchy.Canonicalize(entityType, provider.GetPropertiesForInsert(entityType, inlinedOwnTypes));
      return BulkOperationHierarchy.AddDiscriminator(entityType, properties);
   }

   /// <summary>
   /// Determines properties to use in update of a table.
   /// </summary>
   /// <param name="entityPropertiesProvider">Entity properties provider.</param>
   /// <param name="entityType">Entity type.</param>
   /// <param name="inlinedOwnTypes">Indication whether inlined (<c>true</c>), separated (<c>false</c>) or all owned types to return.</param>
   /// <returns>Properties to use in update of a table.</returns>
   /// <remarks>
   /// For an entity type with a table-per-hierarchy (TPH) mapping, each column of the hierarchy table appears at most once in the result.
   /// </remarks>
   /// <exception cref="ArgumentNullException"><paramref name="entityType"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The root type of the table-per-hierarchy (TPH) mapping is not mapped to a table.</exception>
   /// <exception cref="InvalidOperationException">The properties to update contain the discriminator, which is read-only after it has been saved.</exception>
   /// <exception cref="NotSupportedException">An owned type is declared on a derived type of <paramref name="entityType"/>.</exception>
   public static IReadOnlyList<PropertyWithNavigations> DeterminePropertiesForUpdate(
      this IEntityPropertiesProvider? entityPropertiesProvider,
      IEntityType entityType,
      bool? inlinedOwnTypes)
   {
      ArgumentNullException.ThrowIfNull(entityType);

      var provider = entityPropertiesProvider ?? IEntityPropertiesProvider.Default;

      if (!BulkOperationHierarchy.IsHierarchy(entityType))
         return provider.GetPropertiesForUpdate(entityType, inlinedOwnTypes);

      BulkOperationHierarchy.EnsureNoOwnedTypesOnDerivedTypes(entityType);
      var properties = BulkOperationHierarchy.Canonicalize(entityType, provider.GetPropertiesForUpdate(entityType, inlinedOwnTypes));
      BulkOperationHierarchy.EnsureDiscriminatorIsNotUpdated(entityType, properties);
      return properties;
   }

   internal static void AddPropertiesAndOwnedTypesRecursively(
      this List<PropertyWithNavigations> properties,
      IEntityType entityType,
      IReadOnlyList<INavigation> navigations,
      bool? inlinedOwnTypes,
      Func<IProperty, IReadOnlyList<INavigation>, bool> filter)
   {
      foreach (var property in entityType.GetProperties().Where(p => filter(p, navigations)))
      {
         properties.Add(new PropertyWithNavigations(property, navigations));
      }

      foreach (var ownedTypeNavigation in entityType.GetOwnedTypesProperties(inlinedOwnTypes))
      {
         var innerNavigations = navigations.ToList();
         innerNavigations.Add(ownedTypeNavigation);

         properties.AddPropertiesAndOwnedTypesRecursively(ownedTypeNavigation.TargetEntityType, innerNavigations, inlinedOwnTypes, filter);
      }
   }
}
