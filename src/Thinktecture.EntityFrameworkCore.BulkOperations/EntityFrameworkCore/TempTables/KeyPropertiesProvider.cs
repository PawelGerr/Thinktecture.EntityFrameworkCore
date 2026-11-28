using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

namespace Thinktecture.EntityFrameworkCore.TempTables;

internal class KeyPropertiesProvider : IPrimaryKeyPropertiesProvider
{
   private readonly IReadOnlyList<MemberInfo> _members;

   public KeyPropertiesProvider(IReadOnlyList<MemberInfo> members)
   {
      _members = members;
   }

   public IReadOnlyCollection<IProperty> GetPrimaryKeyProperties(IEntityType entityType, IReadOnlyCollection<IProperty> tempTableProperties)
   {
      var keyProperties = BulkOperationHierarchy.Canonicalize(entityType, _members.ConvertToEntityProperties(entityType, allowDerivedTypeMembers: false));
      var missingColumns = keyProperties.Except(tempTableProperties);

      if (missingColumns.Any())
      {
         throw new ArgumentException($"""
                                      Not all key columns are part of the table.
                                      Missing columns: {String.Join(", ", missingColumns.Select(p => p.GetColumnName()))}.
                                      """);
      }

      return keyProperties;
   }
}
