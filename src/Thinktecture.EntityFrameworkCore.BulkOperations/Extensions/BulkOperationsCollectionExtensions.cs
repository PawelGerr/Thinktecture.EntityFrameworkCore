using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;

// ReSharper disable once CheckNamespace
namespace Thinktecture;

/// <summary>
/// Extensions for collections.
/// </summary>
public static class BulkOperationsCollectionExtensions
{
   internal static IReadOnlyList<IProperty> ConvertToEntityProperties(
      this IReadOnlyList<MemberInfo> members,
      IEntityType entityType,
      bool allowDerivedTypeMembers)
   {
      if (BulkOperationHierarchy.GetOwnedNavigations(entityType, null).Any())
         throw new NotSupportedException($"The entity '{entityType.Name}' must not contain owned entities.");

      var properties = new List<IProperty>();

      foreach (var memberInfo in members)
      {
         var memberEntityType = ResolveEntityType(entityType, memberInfo, allowDerivedTypeMembers);
         var property = memberEntityType.FindProperty(memberInfo);

         if (property != null)
         {
            properties.Add(property);
            continue;
         }

         var complexProperty = memberEntityType.FindComplexProperty(memberInfo);

         if (complexProperty != null)
         {
            properties.AddRange(complexProperty.ComplexType.GetFlattenedProperties());
            continue;
         }

         throw new InvalidOperationException($"The member '{memberInfo.Name}' of the entity '{memberEntityType.Name}' cannot be written to database.");
      }

      return properties;
   }

   internal static IReadOnlyList<PropertyWithNavigations> ConvertToEntityPropertiesWithNavigations(
      this IReadOnlyList<MemberInfo> members,
      IEntityType entityType,
      bool? inlinedOwnTypes,
      Func<IProperty, IReadOnlyList<INavigation>, bool> filter)
   {
      var properties = new List<PropertyWithNavigations>();
      var navigations = Array.Empty<INavigation>();

      foreach (var memberInfo in members)
      {
         var memberEntityType = ResolveEntityType(entityType, memberInfo, allowDerivedTypeMembers: true);
         var property = memberEntityType.FindProperty(memberInfo);

         if (property != null)
         {
            if (!filter(property, navigations))
               throw new InvalidOperationException($"The member '{memberInfo.Name}' of the entity '{memberEntityType.Name}' cannot be written to database.");

            properties.Add(new PropertyWithNavigations(property, navigations));
            continue;
         }

         var complexProperty = memberEntityType.FindComplexProperty(memberInfo);

         if (complexProperty != null)
         {
            foreach (var propertyOfComplexType in complexProperty.ComplexType.GetFlattenedProperties())
            {
               if (!filter(propertyOfComplexType, navigations))
                  throw new InvalidOperationException($"The member '{memberInfo.Name}' of the entity '{memberEntityType.Name}' cannot be written to database.");

               properties.Add(new PropertyWithNavigations(propertyOfComplexType, navigations));
            }

            continue;
         }

         var ownedNavi = FindOwnedProperty(memberEntityType, memberInfo);

         if (ownedNavi == null)
            throw new Exception($"The member '{memberInfo.Name}' has not been found on entity '{memberEntityType.Name}'.");

         properties.AddPropertiesAndOwnedTypesRecursively(ownedNavi.TargetEntityType, new[] { ownedNavi }, inlinedOwnTypes, filter);
      }

      return properties;
   }

   // The entity type to search for the member: the first mapped type of the hierarchy among the ReflectedType of the member and its base types,
   // i.e. the cast type of "x => ((Derived)x).Member", or the mapped base type of an unmapped subclass or proxy (the rule of IModel.FindRuntimeEntityType).
   private static IEntityType ResolveEntityType(
      IEntityType entityType,
      MemberInfo memberInfo,
      bool allowDerivedTypeMembers)
   {
      var reflectedType = memberInfo.ReflectedType;

      if (reflectedType is null || reflectedType.IsAssignableFrom(entityType.ClrType) || !entityType.ClrType.IsAssignableFrom(reflectedType))
         return entityType;

      // Without TPH, EF Core finds the member by name, so a member of an unmapped subclass or proxy works as long as the entity type has it.
      if (!BulkOperationHierarchy.IsHierarchy(entityType))
      {
         return entityType.FindMember(memberInfo.Name) is not null
                   ? entityType
                   : throw new NotSupportedException($"Members of derived types are supported for entity types with a table-per-hierarchy (TPH) mapping only. Member: '{reflectedType.Name}.{memberInfo.Name}'.");
      }

      var memberEntityType = FindMappedTypeOfHierarchy(entityType, reflectedType, memberInfo.Name);

      if (memberEntityType == entityType || allowDerivedTypeMembers)
         return memberEntityType;

      // A key member that is declared on the entity type or on one of its base types is accepted, also through a derived type.
      return entityType.FindMember(memberInfo.Name) is not null
                ? entityType
                : throw new NotSupportedException($"The member '{memberInfo.Name}' is declared on the derived type '{memberInfo.DeclaringType?.Name}' and cannot be used as a key property. A key member must be declared on '{entityType.ClrType.Name}' or on one of its base types.");
   }

   private static IEntityType FindMappedTypeOfHierarchy(IEntityType entityType, Type reflectedType, string memberName)
   {
      // The loop ends at entityType.ClrType at the latest, because reflectedType derives from it.
      for (var type = reflectedType; type != entityType.ClrType; type = type.BaseType!)
      {
         var mappedType = entityType.Model.FindEntityType(type);

         if (mappedType is null)
            continue;

         return entityType.IsAssignableFrom(mappedType)
                   ? mappedType
                   : throw new InvalidOperationException($"The member '{memberName}' cannot be resolved, because '{type.Name}' is not an entity type of the hierarchy of '{entityType.Name}'.");
      }

      return entityType;
   }

   private static INavigation? FindOwnedProperty(
      IEntityType entityType,
      MemberInfo memberInfo)
   {
      foreach (var ownedTypeNavi in BulkOperationHierarchy.GetOwnedNavigations(entityType, null)) // search for all owned properties, i.e., don't use "inlinedOwnTypes" from the caller
      {
         if (memberInfo.IsEqualTo(ownedTypeNavi.PropertyInfo) || memberInfo.IsEqualTo(ownedTypeNavi.FieldInfo))
         {
            if (ownedTypeNavi.IsInlined())
               return ownedTypeNavi;

            throw new NotSupportedException($"Properties of owned types that are saved in a separate table are not supported. Property: {ownedTypeNavi.Name}");
         }
      }

      return null;
   }

   /// <summary>
   /// Checks that there are no separate owned types inside a collection property.
   /// </summary>
   /// <param name="properties">Properties to check.</param>
   /// <exception cref="NotSupportedException">If a separate owned type is found inside a collection property.</exception>
   public static void EnsureNoSeparateOwnedTypesInsideCollectionOwnedType(this IReadOnlyList<PropertyWithNavigations> properties)
   {
      ArgumentNullException.ThrowIfNull(properties);

      foreach (var property in properties)
      {
         INavigation? collection = null;

         foreach (var navigation in property.Navigations)
         {
            if (!navigation.IsInlined() && collection is not null)
               throw new NotSupportedException($"Non-inlined (i.e. with its own table) nested owned type '{navigation.DeclaringEntityType.Name}.{navigation.Name}' inside another owned type collection '{collection.DeclaringEntityType.Name}.{collection.Name}' is not supported.");

            if (navigation.IsCollection)
               collection = navigation;
         }
      }
   }

   /// <summary>
   /// Separates <paramref name="properties"/> in own properties and properties belonging to different tables.
   /// </summary>
   /// <param name="properties">Properties to separate.</param>
   /// <returns>A collection of own and "external" properties.</returns>
   public static (IReadOnlyList<PropertyWithNavigations> sameTable, IReadOnlyList<PropertyWithNavigations> otherTable) SeparateProperties(
      this IReadOnlyList<PropertyWithNavigations> properties)
   {
      var sameTableProperties = new List<PropertyWithNavigations>();
      List<PropertyWithNavigations>? externalProperties = null;

      foreach (var property in properties)
      {
         if (property.IsInlined)
         {
            sameTableProperties.Add(property);
         }
         else
         {
            externalProperties ??= new List<PropertyWithNavigations>();
            externalProperties.Add(property);
         }
      }

      return (sameTableProperties, (IReadOnlyList<PropertyWithNavigations>?)externalProperties ?? Array.Empty<PropertyWithNavigations>());
   }

   /// <summary>
   /// Groups <paramref name="externalProperties"/> by the owned type property they belong to.
   /// </summary>
   /// <param name="externalProperties">Properties to group.</param>
   /// <param name="parentEntities">A collection of the parent properties.</param>
   /// <returns>A collection of tuples of the owned type navigation, owned type entities and their properties.</returns>
   public static IEnumerable<(INavigation, IEnumerable<object>, IReadOnlyList<PropertyWithNavigations>)> GroupExternalProperties(
      this IReadOnlyList<PropertyWithNavigations> externalProperties,
      IReadOnlyList<object> parentEntities)
   {
      foreach (var group in externalProperties.Select(p => p.DropUntilSeparateNavigation())
                                              .GroupBy(t => t, DroppedInlineNavigationsComparer.Instance))
      {
         var navigation = group.Key.DroppedNavigations.Last();
         var ownedEntities = group.Key.DroppedNavigations.Aggregate((IEnumerable<object>)parentEntities, ProjectEntities);
         var properties = group.Select(g => g.Property).ToList();

         yield return (navigation, ownedEntities, properties);
      }
   }

   private static IEnumerable<object> ProjectEntities(IEnumerable<object> ownedEntities, INavigation navigation)
   {
      var getter = navigation.GetGetter() ?? throw new Exception($"No property-getter for the navigational property '{navigation.ClrType.Name}.{navigation.PropertyInfo?.Name ?? navigation.Name}' found.");

      ownedEntities = ownedEntities.Select(getter.GetClrValue).Where(e => e != null)!;

      if (navigation.IsCollection)
         ownedEntities = ownedEntities.SelectMany(c => (IEnumerable<object>)c);

      return ownedEntities;
   }
}
