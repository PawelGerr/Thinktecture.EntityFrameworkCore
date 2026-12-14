using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
public class BulkOperationOutputRowNumberTests
{
   [Fact]
   public void Should_throw_NotSupportedException_When_a_column_has_the_reserved_name()
   {
      var (entityType, storeObject) = GetEntityType<Item>(modelBuilder => modelBuilder.Entity<Item>().Property(item => item.Name).HasColumnName("__ThinktectureRowNumber"));

      var act = () => BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, storeObject, StringComparison.Ordinal);

      act.Should().Throw<NotSupportedException>().WithMessage("*'Item.Name'*'__ThinktectureRowNumber'*");
   }

   [Fact]
   public void Should_compare_the_column_name_with_the_given_comparison()
   {
      var (entityType, storeObject) = GetEntityType<Item>(modelBuilder => modelBuilder.Entity<Item>().Property(item => item.Name).HasColumnName("__thinktecturerownumber"));

      var ignoreCase = () => BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, storeObject, StringComparison.OrdinalIgnoreCase);
      var ordinal = () => BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, storeObject, StringComparison.Ordinal);

      ignoreCase.Should().Throw<NotSupportedException>().WithMessage("*'Item.Name'*'__thinktecturerownumber'*");
      ordinal.Should().NotThrow();
   }

   [Fact]
   public void Should_check_the_columns_of_derived_types()
   {
      var (entityType, storeObject) = GetEntityType<Item>(modelBuilder =>
                                                          {
                                                             modelBuilder.Entity<Item>();
                                                             modelBuilder.Entity<DerivedItem>().Property(item => item.Extra).HasColumnName("__ThinktectureRowNumber");
                                                          });

      var act = () => BulkOperationOutputRowNumber.EnsureNoColumnCollision(entityType, storeObject, StringComparison.Ordinal);

      act.Should().Throw<NotSupportedException>().WithMessage("*'DerivedItem.Extra'*'__ThinktectureRowNumber'*");
   }

   [Fact]
   public void Should_throw_NotSupportedException_When_a_key_property_of_the_upsert_is_nullable()
   {
      var (entityType, _) = GetEntityType<Item>(modelBuilder => modelBuilder.Entity<Item>());

      var act = () => BulkOperationOutputRowNumber.EnsureNoNullableUpsertKey(entityType, [entityType.GetProperty(nameof(Item.Id)), entityType.GetProperty(nameof(Item.Name))]);

      act.Should().Throw<NotSupportedException>()
         .WithMessage("The position of the input entity ('RowNumber') cannot be returned for an upsert whose key property 'Item.Name' is nullable, because rows with a NULL key cannot be assigned to their input entities. Read members of the entity only, for example 'row => row.New.Id' or 'row => Map(row.New)', or match on key properties that are not nullable ('KeyProperties').");
   }

   [Fact]
   public void Should_accept_key_properties_that_are_not_nullable()
   {
      var (entityType, _) = GetEntityType<Item>(modelBuilder => modelBuilder.Entity<Item>());

      var act = () => BulkOperationOutputRowNumber.EnsureNoNullableUpsertKey(entityType, [entityType.GetProperty(nameof(Item.Id)), entityType.GetProperty(nameof(Item.Code))]);

      act.Should().NotThrow();
   }

   private static (IEntityType EntityType, StoreObjectIdentifier StoreObject) GetEntityType<T>(Action<ModelBuilder> configure)
   {
      var modelBuilder = SqliteConventionSetBuilder.CreateModelBuilder();
      configure(modelBuilder);

      var entityType = modelBuilder.FinalizeModel().FindEntityType(typeof(T))!;

      return (entityType, StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value);
   }

   private class Item
   {
      public Guid Id { get; set; }
      public required string Code { get; set; }
      public string? Name { get; set; }
   }

   private sealed class DerivedItem : Item
   {
      public int Extra { get; set; }
   }
}
