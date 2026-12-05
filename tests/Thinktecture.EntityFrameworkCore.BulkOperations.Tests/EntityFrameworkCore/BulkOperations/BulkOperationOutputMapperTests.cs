using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

public class BulkOperationOutputMapperTests
{
   [Fact]
   public void Should_reject_the_whole_entity_if_it_has_a_complex_property()
   {
      var (entityType, storeObject) = GetEntityType<TestEntityWithComplexType>(TestEntityWithComplexType.Configure);

      var act = () => BulkOperationOutputMapper<TestEntityWithComplexType>.Create(entityType, storeObject, true, []);

      act.Should().Throw<NotSupportedException>().WithMessage("*complex property 'Boundary'*");
   }

   [Fact]
   public void Should_allow_scalar_properties_of_an_entity_with_a_complex_property()
   {
      var (entityType, storeObject) = GetEntityType<TestEntityWithComplexType>(TestEntityWithComplexType.Configure);

      var mapper = BulkOperationOutputMapper<TestEntityWithComplexType>.Create(entityType, storeObject, false, [nameof(TestEntityWithComplexType.Id)]);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal("Id");
   }

   [Fact]
   public void Should_reject_the_whole_entity_if_it_has_an_owned_type_in_the_same_table()
   {
      var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("Data Source=:memory:").Options;
      using var context = new TestDbContext(options);
      var entityType = context.Model.GetEntityType(typeof(Vehicle));
      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value;

      var act = () => BulkOperationOutputMapper<Vehicle>.Create(entityType, storeObject, true, []);

      act.Should().Throw<NotSupportedException>().WithMessage("*owned type 'Inline'*");
   }

   [Fact]
   public void Should_reject_the_whole_entity_if_an_owned_type_in_the_same_table_is_inherited()
   {
      var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("Data Source=:memory:").Options;
      using var context = new TestDbContext(options);
      var entityType = context.Model.GetEntityType(typeof(Car));
      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value;

      // Vehicle owns Inline, Car inherits it.
      var act = () => BulkOperationOutputMapper<Car>.Create(entityType, storeObject, true, []);

      act.Should().Throw<NotSupportedException>().WithMessage("*owned type 'Inline'*");
   }

   private static (IEntityType EntityType, StoreObjectIdentifier StoreObject) GetEntityType<T>(Action<ModelBuilder> configure)
   {
      var options = new DbContextOptionsBuilder<MapperDbContext>().UseSqlite("Data Source=:memory:").Options;
      using var context = new MapperDbContext(options, configure);

      var entityType = context.Model.FindEntityType(typeof(T))!;

      return (entityType, StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value);
   }

   private sealed class MapperDbContext(DbContextOptions options, Action<ModelBuilder> configure) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => configure(modelBuilder);
   }
}