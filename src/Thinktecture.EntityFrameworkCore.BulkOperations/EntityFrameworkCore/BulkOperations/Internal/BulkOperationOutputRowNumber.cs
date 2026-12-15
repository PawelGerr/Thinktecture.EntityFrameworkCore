using Microsoft.EntityFrameworkCore.Metadata;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

/// <summary>
/// Rules for the column that holds the position of the input entity (<see cref="BulkOperationOutput{T}.RowNumber"/>) in the staging table.
/// This is an internal API. It may be changed or removed without notice.
/// </summary>
public static class BulkOperationOutputRowNumber
{
   /// <summary>
   /// The reserved name of the column that holds the position of the input entity.
   /// </summary>
   public const string ColumnName = "__ThinktectureRowNumber";

   /// <summary>
   /// Ensures that no property of the hierarchy of <paramref name="entityType"/> is mapped to a column with the name <see cref="ColumnName"/>.
   /// </summary>
   /// <param name="entityType">The entity type.</param>
   /// <param name="storeObject">The table of the entity type.</param>
   /// <param name="comparison">The comparison of the column names that corresponds to the rules of the database.</param>
   /// <exception cref="ArgumentNullException"><paramref name="entityType"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException">A property of the hierarchy of the entity type is mapped to a column with the reserved name.</exception>
   public static void EnsureNoColumnCollision(IEntityType entityType, StoreObjectIdentifier storeObject, StringComparison comparison)
   {
      ArgumentNullException.ThrowIfNull(entityType);

      foreach (var property in entityType.GetFlattenedPropertiesInHierarchy())
      {
         var columnName = property.GetColumnName(storeObject);

         if (String.Equals(columnName, ColumnName, comparison))
            throw new NotSupportedException($"The position of the input entity ('{nameof(BulkOperationOutput<>.RowNumber)}') cannot be returned, because the property '{property.DeclaringType.DisplayName()}.{property.Name}' is mapped to the column '{columnName}', and the bulk operation uses the column name '{ColumnName}' in its staging table. Map the property to another column, or read members of the entity only, for example 'row => row.New.Id' or 'row => Map(row.New)'.");
      }
   }

   /// <summary>
   /// Ensures that no key property of an upsert is nullable.
   /// </summary>
   /// <param name="entityType">The entity type.</param>
   /// <param name="keyProperties">The properties that the upsert uses to find the existing rows.</param>
   /// <exception cref="ArgumentNullException"><paramref name="entityType"/> or <paramref name="keyProperties"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException">A key property is nullable.</exception>
   public static void EnsureNoNullableUpsertKey(IEntityType entityType, IEnumerable<IProperty> keyProperties)
   {
      ArgumentNullException.ThrowIfNull(entityType);
      ArgumentNullException.ThrowIfNull(keyProperties);

      if (keyProperties.FirstOrDefault(static property => property.IsNullable) is { } nullableKey)
         throw new NotSupportedException($"The position of the input entity ('{nameof(BulkOperationOutput<>.RowNumber)}') cannot be returned for an upsert whose key property '{entityType.DisplayName()}.{nullableKey.Name}' is nullable, because rows with a NULL key cannot be assigned to their input entities. Read members of the entity only, for example 'row => row.New.Id' or 'row => Map(row.New)', or match on key properties that are not nullable ('{nameof(IBulkInsertOrUpdateOptions.KeyProperties)}').");
   }
}
