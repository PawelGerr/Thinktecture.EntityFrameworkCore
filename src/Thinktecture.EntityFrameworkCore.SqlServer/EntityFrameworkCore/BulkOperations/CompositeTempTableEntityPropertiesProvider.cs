using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

[SuppressMessage("Usage", "EF1001:Internal EF Core API usage.")]
internal abstract class CompositeTempTableEntityPropertiesProvider : IEntityPropertiesProvider
{
   private readonly IEntityPropertiesProvider? _keyPropertiesProvider;

   protected CompositeTempTableEntityPropertiesProvider(IEntityPropertiesProvider? keyPropertiesProvider)
   {
      _keyPropertiesProvider = keyPropertiesProvider;
   }

   public static IEntityPropertiesProvider CreateForInsertOrUpdate(
      IEntityPropertiesProvider propertiesToInsert,
      IEntityPropertiesProvider propertiesToUpdate,
      IEntityPropertiesProvider? keyPropertiesProvider)
   {
      return new PropertiesProviderForInsertOrUpdate(propertiesToInsert, propertiesToUpdate, keyPropertiesProvider);
   }

   public static IEntityPropertiesProvider CreateForUpdate(
      IEntityPropertiesProvider propertiesToUpdate,
      IEntityPropertiesProvider? keyPropertiesProvider)
   {
      return new PropertiesProviderForUpdate(propertiesToUpdate, keyPropertiesProvider);
   }

   public abstract IReadOnlyList<IProperty> GetPropertiesForTempTable(IEntityType entityType);
   public abstract IReadOnlyList<PropertyWithNavigations> GetPropertiesForInsert(IEntityType entityType, bool? inlinedOwnTypes);
   public abstract IReadOnlyList<PropertyWithNavigations> GetPropertiesForUpdate(IEntityType entityType, bool? inlinedOwnTypes);

   public IReadOnlyList<IProperty> GetKeyProperties(IEntityType entityType)
   {
      return _keyPropertiesProvider.DetermineKeyProperties(entityType);
   }

   private IReadOnlyList<IProperty> GetProperties(
      IEntityType entityType,
      IReadOnlyList<IProperty> propertiesToInsert,
      IReadOnlyList<IProperty> propertiesToUpdate)
   {
      return _keyPropertiesProvider.DetermineKeyProperties(entityType)
                                   .Union(propertiesToInsert)
                                   .Union(propertiesToUpdate)
                                   .ToList();
   }

   private IReadOnlyList<PropertyWithNavigations> GetPropertiesWithNavigations(
      IEntityType entityType,
      IReadOnlyList<PropertyWithNavigations> propertiesToInsert,
      IReadOnlyList<PropertyWithNavigations> propertiesToUpdate)
   {
      return _keyPropertiesProvider.DetermineKeyProperties(entityType).Select(p => new PropertyWithNavigations(p, Array.Empty<Navigation>()))
                                   .Union(propertiesToInsert)
                                   .Union(propertiesToUpdate)
                                   .ToList();
   }

   // In a TPH hierarchy, the update provider describes an update list, so its columns follow the update rules (an excluded CLR discriminator has no effect).
   // An entity type without a discriminator keeps the insert and temp table rules of the update provider.
   private static IReadOnlyList<IProperty> GetUpdatePropertiesForTempTable(IEntityPropertiesProvider propertiesToUpdate, IEntityType entityType)
   {
      if (entityType.FindDiscriminatorProperty() is null)
         return propertiesToUpdate.DeterminePropertiesForTempTable(entityType);

      // All owned types (null), because a temp table rejects every owned type, the rule of the built-in providers for temp table lists.
      var properties = propertiesToUpdate.DeterminePropertiesForUpdate(entityType, null);

      if (properties.Any(p => p.Navigations.Count != 0))
         throw new NotSupportedException("Temp tables don't support owned entities.");

      return properties.Select(p => p.Property).ToList();
   }

   private static IReadOnlyList<PropertyWithNavigations> GetUpdatePropertiesForInsert(IEntityPropertiesProvider propertiesToUpdate, IEntityType entityType, bool? inlinedOwnTypes)
   {
      return entityType.FindDiscriminatorProperty() is null
                ? propertiesToUpdate.DeterminePropertiesForInsert(entityType, inlinedOwnTypes)
                : propertiesToUpdate.DeterminePropertiesForUpdate(entityType, inlinedOwnTypes);
   }

   private class PropertiesProviderForInsertOrUpdate : CompositeTempTableEntityPropertiesProvider
   {
      private readonly IEntityPropertiesProvider _propertiesToInsert;
      private readonly IEntityPropertiesProvider _propertiesToUpdate;

      public PropertiesProviderForInsertOrUpdate(
         IEntityPropertiesProvider propertiesToInsert,
         IEntityPropertiesProvider propertiesToUpdate,
         IEntityPropertiesProvider? keyPropertiesProvider)
         : base(keyPropertiesProvider)
      {
         _propertiesToInsert = propertiesToInsert;
         _propertiesToUpdate = propertiesToUpdate;
      }

      public override IReadOnlyList<IProperty> GetPropertiesForTempTable(IEntityType entityType)
      {
         return GetProperties(entityType,
                              _propertiesToInsert.DeterminePropertiesForTempTable(entityType),
                              GetUpdatePropertiesForTempTable(_propertiesToUpdate, entityType));
      }

      public override IReadOnlyList<PropertyWithNavigations> GetPropertiesForInsert(IEntityType entityType, bool? inlinedOwnTypes)
      {
         return GetPropertiesWithNavigations(entityType,
                                             _propertiesToInsert.DeterminePropertiesForInsert(entityType, inlinedOwnTypes),
                                             GetUpdatePropertiesForInsert(_propertiesToUpdate, entityType, inlinedOwnTypes));
      }

      public override IReadOnlyList<PropertyWithNavigations> GetPropertiesForUpdate(IEntityType entityType, bool? inlinedOwnTypes)
      {
         return GetPropertiesWithNavigations(entityType,
                                             _propertiesToInsert.GetPropertiesForUpdate(entityType, inlinedOwnTypes),
                                             _propertiesToUpdate.GetPropertiesForUpdate(entityType, inlinedOwnTypes));
      }
   }

   private class PropertiesProviderForUpdate : CompositeTempTableEntityPropertiesProvider
   {
      private readonly IEntityPropertiesProvider _propertiesToUpdate;

      public PropertiesProviderForUpdate(
         IEntityPropertiesProvider propertiesToUpdate,
         IEntityPropertiesProvider? keyPropertiesProvider)
         : base(keyPropertiesProvider)
      {
         _propertiesToUpdate = propertiesToUpdate;
      }

      public override IReadOnlyList<IProperty> GetPropertiesForTempTable(IEntityType entityType)
      {
         return GetProperties(entityType,
                              Array.Empty<IProperty>(),
                              GetUpdatePropertiesForTempTable(_propertiesToUpdate, entityType));
      }

      public override IReadOnlyList<PropertyWithNavigations> GetPropertiesForInsert(IEntityType entityType, bool? inlinedOwnTypes)
      {
         return GetPropertiesWithNavigations(entityType,
                                             Array.Empty<PropertyWithNavigations>(),
                                             GetUpdatePropertiesForInsert(_propertiesToUpdate, entityType, inlinedOwnTypes));
      }

      public override IReadOnlyList<PropertyWithNavigations> GetPropertiesForUpdate(IEntityType entityType, bool? inlinedOwnTypes)
      {
         return GetPropertiesWithNavigations(entityType,
                                             Array.Empty<PropertyWithNavigations>(),
                                             _propertiesToUpdate.GetPropertiesForUpdate(entityType, inlinedOwnTypes));
      }
   }
}
