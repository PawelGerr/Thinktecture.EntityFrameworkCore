using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

/// <summary>
/// Column and discriminator rules of the bulk operations for a table-per-hierarchy (TPH) mapping.
/// </summary>
internal static class BulkOperationHierarchy
{
   public static bool IsHierarchy(IEntityType entityType)
   {
      return entityType.FindDiscriminatorProperty() is not null;
   }

   public static IReadOnlyList<PropertyWithNavigations> Canonicalize(IEntityType entityType, IReadOnlyList<PropertyWithNavigations> properties)
   {
      if (!IsHierarchy(entityType))
         return properties;

      var representatives = GetRepresentatives(entityType, out var storeObject);
      var columns = new HashSet<string>();
      var result = new List<PropertyWithNavigations>(properties.Count);

      foreach (var property in properties)
      {
         if (property.Navigations.Count != 0)
         {
            result.Add(property);
            continue;
         }

         var representative = GetRepresentative(property.Property, representatives, storeObject, columns);

         if (representative is not null)
            result.Add(ReferenceEquals(representative, property.Property) ? property : new PropertyWithNavigations(representative, property.Navigations));
      }

      return result;
   }

   public static IReadOnlyList<IProperty> Canonicalize(IEntityType entityType, IReadOnlyList<IProperty> properties)
   {
      if (!IsHierarchy(entityType))
         return properties;

      var representatives = GetRepresentatives(entityType, out var storeObject);
      var columns = new HashSet<string>();
      var result = new List<IProperty>(properties.Count);

      foreach (var property in properties)
      {
         var representative = GetRepresentative(property, representatives, storeObject, columns);

         if (representative is not null)
            result.Add(representative);
      }

      return result;
   }

   public static IReadOnlyList<PropertyWithNavigations> AddDiscriminator(IEntityType entityType, IReadOnlyList<PropertyWithNavigations> properties)
   {
      var discriminator = entityType.FindDiscriminatorProperty();

      if (discriminator is null || properties.Count == 0 || properties.Any(p => p.Navigations.Count == 0 && p.Property == discriminator))
         return properties;

      return [.. properties, new PropertyWithNavigations(discriminator, [])];
   }

   public static IReadOnlyList<IProperty> AddDiscriminator(IEntityType entityType, IReadOnlyList<IProperty> properties)
   {
      var discriminator = entityType.FindDiscriminatorProperty();

      if (discriminator is null || properties.Count == 0 || properties.Contains(discriminator))
         return properties;

      return [.. properties, discriminator];
   }

   public static void EnsureDiscriminatorIsNotUpdated(IEntityType entityType, IReadOnlyList<PropertyWithNavigations> propertiesToUpdate)
   {
      var discriminator = entityType.FindDiscriminatorProperty();

      if (discriminator is not null && propertiesToUpdate.Any(p => p.Navigations.Count == 0 && p.Property == discriminator))
         throw new InvalidOperationException($"The property '{entityType.DisplayName()}.{discriminator.Name}' is the discriminator. It is read-only after it has been saved, so it cannot be part of the properties to update.");
   }

   public static IEnumerable<INavigation> GetOwnedNavigations(IEntityType entityType, bool? inlinedOwnTypes)
   {
      if (!IsHierarchy(entityType))
         return entityType.GetOwnedTypesProperties(inlinedOwnTypes);

      return entityType.GetNavigations()
                       .Where(n => n.ForeignKey.IsOwnership &&
                                   n.ForeignKey.PrincipalEntityType.IsAssignableFrom(entityType) &&
                                   (inlinedOwnTypes == null || inlinedOwnTypes == n.IsInlined()));
   }

   public static void EnsureNoOwnedTypesOnDerivedTypes(IEntityType entityType)
   {
      var navigation = entityType.GetDerivedTypes()
                                 .SelectMany(t => t.GetDeclaredNavigations())
                                 .FirstOrDefault(n => n.ForeignKey.IsOwnership && !n.IsOnDependent);

      if (navigation is not null)
         throw new NotSupportedException($"The owned type '{navigation.DeclaringEntityType.DisplayName()}.{navigation.Name}' is declared on a derived type of '{entityType.DisplayName()}'. Bulk operations support owned types of a table-per-hierarchy (TPH) mapping only on the type of the collection and on its base types.");
   }

   private static Dictionary<string, IProperty> GetRepresentatives(IEntityType entityType, out StoreObjectIdentifier storeObject)
   {
      var root = entityType.GetRootType();
      storeObject = StoreObjectIdentifier.Create(root, StoreObjectType.Table)
                    ?? throw new InvalidOperationException($"The entity type '{root.DisplayName()}' is not mapped to a table.");

      var representatives = new Dictionary<string, IProperty>();

      foreach (var property in root.GetFlattenedPropertiesInHierarchy())
      {
         if (property.GetColumnName(storeObject) is { } columnName)
            representatives.TryAdd(columnName, property);
      }

      return representatives;
   }

   // Returns null for a later property of a column that is already in the list.
   private static IProperty? GetRepresentative(
      IProperty property,
      Dictionary<string, IProperty> representatives,
      StoreObjectIdentifier storeObject,
      HashSet<string> columns)
   {
      var columnName = property.GetColumnName(storeObject);

      if (columnName is null)
         return property;

      return columns.Add(columnName) ? representatives.GetValueOrDefault(columnName, property) : null;
   }
}
