using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

internal sealed class ExcludingEntityPropertiesProvider(
      IReadOnlyList<MemberInfo> members)
   : IEntityPropertiesProvider
{
   private (IEntityType Type, IReadOnlyList<IProperty> Properties)? _cache;

   public IReadOnlyList<IProperty> GetPropertiesForTempTable(IEntityType entityType)
   {
      return Filter(entityType, IEntityPropertiesProvider.Default.GetPropertiesForTempTable(entityType), GetPropertiesToExcludeFromInsert(entityType));
   }

   // An update never writes the discriminator, so excluding it has an effect only for insert and temp table lists.
   private IReadOnlyList<IProperty> GetPropertiesToExcludeFromInsert(IEntityType entityType)
   {
      var properties = GetPropertiesToExclude(entityType);
      var discriminator = entityType.FindDiscriminatorProperty();

      if (discriminator is not null && properties.Contains(discriminator))
         throw new InvalidOperationException($"The discriminator '{entityType.DisplayName()}.{discriminator.Name}' cannot be excluded, because it is written for every row of a table-per-hierarchy (TPH) mapping.");

      return properties;
   }

   private static IReadOnlyList<PropertyWithNavigations> Filter(
      IEntityType entityType,
      IReadOnlyList<PropertyWithNavigations> properties,
      IReadOnlyList<IProperty> propertiesToExclude)
   {
      return BulkOperationHierarchy.Canonicalize(entityType, properties)
                                   .Where(p => !propertiesToExclude.Contains(p.Property))
                                   .ToList();
   }

   private static IReadOnlyList<IProperty> Filter(
      IEntityType entityType,
      IReadOnlyList<IProperty> properties,
      IReadOnlyList<IProperty> propertiesToExclude)
   {
      return BulkOperationHierarchy.Canonicalize(entityType, properties)
                                   .Where(p => !propertiesToExclude.Contains(p))
                                   .ToList();
   }

   private IReadOnlyList<IProperty> GetPropertiesToExclude(IEntityType entityType)
   {
      var cache = _cache;

      if (cache?.Type != entityType)
         _cache = cache = (entityType, ResolvePropertiesToExclude(entityType, allowDerivedTypeMembers: true));

      return cache.Value.Properties;
   }

   private IReadOnlyList<IProperty> ResolvePropertiesToExclude(IEntityType entityType, bool allowDerivedTypeMembers)
   {
      return BulkOperationHierarchy.Canonicalize(entityType, members.ConvertToEntityProperties(entityType, allowDerivedTypeMembers));
   }

   public IReadOnlyList<IProperty> GetKeyProperties(IEntityType entityType)
   {
      // Resolved without the cache, because key lists reject members of derived types.
      return Filter(entityType, IEntityPropertiesProvider.Default.GetKeyProperties(entityType), ResolvePropertiesToExclude(entityType, allowDerivedTypeMembers: false));
   }

   public IReadOnlyList<PropertyWithNavigations> GetPropertiesForInsert(IEntityType entityType, bool? inlinedOwnTypes)
   {
      return Filter(entityType, IEntityPropertiesProvider.Default.GetPropertiesForInsert(entityType, inlinedOwnTypes), GetPropertiesToExcludeFromInsert(entityType));
   }

   public IReadOnlyList<PropertyWithNavigations> GetPropertiesForUpdate(IEntityType entityType, bool? inlinedOwnTypes)
   {
      return Filter(entityType, IEntityPropertiesProvider.Default.GetPropertiesForUpdate(entityType, inlinedOwnTypes), GetPropertiesToExclude(entityType));
   }
}
