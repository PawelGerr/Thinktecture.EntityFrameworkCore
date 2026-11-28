using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

internal class DefaultPropertiesEntityPropertiesProvider : IEntityPropertiesProvider
{
   public IReadOnlyList<IProperty> GetPropertiesForTempTable(IEntityType entityType)
   {
      if (BulkOperationHierarchy.GetOwnedNavigations(entityType, null).Any())
         throw new NotSupportedException("Temp tables don't support owned entities.");

      return GetFlattenedProperties(entityType).ToList();
   }

   public IReadOnlyList<IProperty> GetKeyProperties(IEntityType entityType)
   {
      var pk = entityType.FindPrimaryKey()?.Properties;

      if (pk is null or { Count: 0 })
         throw new InvalidOperationException($"The entity '{entityType.Name}' has no primary key. Please provide key properties to perform JOIN/match on.");

      return pk;
   }

   public IReadOnlyList<PropertyWithNavigations> GetPropertiesForInsert(IEntityType entityType, bool? inlinedOwnTypes)
   {
      return DeterminePropertiesWithNavigations(entityType, inlinedOwnTypes, IEntityPropertiesProvider.InsertAndUpdateFilter);
   }

   public IReadOnlyList<PropertyWithNavigations> GetPropertiesForUpdate(IEntityType entityType, bool? inlinedOwnTypes)
   {
      var properties = DeterminePropertiesWithNavigations(entityType, inlinedOwnTypes, IEntityPropertiesProvider.InsertAndUpdateFilter);

      // The discriminator is read-only after it has been saved.
      if (entityType.FindDiscriminatorProperty() is { } discriminator)
         properties.RemoveAll(p => p.Navigations.Count == 0 && p.Property == discriminator);

      return properties;
   }

   private static IEnumerable<IProperty> GetFlattenedProperties(IEntityType entityType)
   {
      return BulkOperationHierarchy.IsHierarchy(entityType) ? entityType.GetFlattenedPropertiesInHierarchy() : entityType.GetFlattenedProperties();
   }

   private static List<PropertyWithNavigations> DeterminePropertiesWithNavigations(
      IEntityType entityType,
      bool? inlinedOwnTypes,
      Func<IProperty, IReadOnlyList<INavigation>, bool> filter)
   {
      var properties = GetFlattenedProperties(entityType)
                                 .Where(p => filter(p, Array.Empty<INavigation>()))
                                 .Select(p => new PropertyWithNavigations(p, Array.Empty<INavigation>()))
                                 .ToList();

      foreach (var navigation in BulkOperationHierarchy.GetOwnedNavigations(entityType, inlinedOwnTypes))
      {
         var navigations = new[] { navigation };
         properties.AddPropertiesAndOwnedTypesRecursively(navigation.TargetEntityType, navigations, inlinedOwnTypes, filter);
      }

      return properties;
   }
}
