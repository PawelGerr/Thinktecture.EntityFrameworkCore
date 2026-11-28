using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.Data.EntityDataReaderFactoryTests;

public class CreateForEntityType : IntegrationTestsBase
{
   // ReSharper disable once InconsistentNaming
   private EntityDataReaderFactory SUT => field ??= new EntityDataReaderFactory(new PropertyGetterCache(LoggerFactory));

   public CreateForEntityType(ITestOutputHelper testOutputHelper)
      : base(testOutputHelper)
   {
      ConfigureModel = modelBuilder =>
                       {
                          Shape.Configure(modelBuilder);
                          Document.Configure(modelBuilder);
                       };
   }

   [Fact]
   public void Should_return_EntityDataReader_for_entity_type_without_discriminator()
   {
      var entityType = ActDbContext.GetEntityType<TestEntity>();

      using var reader = SUT.Create<TestEntity>(ActDbContext, entityType, [], Columns(entityType, nameof(TestEntity.Column2)), false);

      reader.Should().BeOfType<EntityDataReader<TestEntity>>();
   }

   [Fact]
   public void Should_return_hierarchy_reader_for_entity_type_with_discriminator()
   {
      var entityType = ActDbContext.GetEntityType<Shape>();

      using var reader = SUT.Create<Shape>(ActDbContext, entityType, [], Columns(entityType, nameof(Shape.Name)), false);

      reader.GetType().Name.Should().Be("HierarchyEntityDataReader`1");
   }

   [Fact]
   public void Should_throw_from_default_interface_method_for_tph_entity_type()
   {
      var entityType = ActDbContext.GetEntityType<Shape>();
      IEntityDataReaderFactory factory = new LegacyFactory();

      factory.Invoking(f => f.Create<Shape>(ActDbContext, entityType, [], Columns(entityType, nameof(Shape.Name)), false))
             .Should().Throw<NotSupportedException>()
             .WithMessage("*LegacyFactory*must implement the overload*");
   }

   [Fact]
   public void Should_use_existing_overload_from_default_interface_method_for_entity_type_without_discriminator()
   {
      var entityType = ActDbContext.GetEntityType<TestEntity>();
      var legacyFactory = new LegacyFactory();

      var reader = ((IEntityDataReaderFactory)legacyFactory).Create<TestEntity>(ActDbContext, entityType, [], Columns(entityType, nameof(TestEntity.Column2)), false);

      reader.Should().BeSameAs(legacyFactory.LastReader);
   }

   [Fact]
   public void Should_throw_if_entity_type_is_null()
   {
      var entityType = ActDbContext.GetEntityType<TestEntity>();

      SUT.Invoking(sut => sut.Create<TestEntity>(ActDbContext, null!, [], Columns(entityType, nameof(TestEntity.Column2)), false))
         .Should().Throw<ArgumentNullException>();
   }

   [Fact]
   public void Should_throw_if_property_without_navigations_is_not_mapped_to_the_table_of_tph_entity_type()
   {
      var shapeType = ActDbContext.GetEntityType<Shape>();
      var foreignProperty = Columns(ActDbContext.GetEntityType<TestEntity>(), nameof(TestEntity.Column2));

      SUT.Invoking(sut => sut.Create<Shape>(ActDbContext, shapeType, [], foreignProperty, false))
         .Should().Throw<ArgumentException>()
         .WithMessage("*Column2*not mapped to the table*Shape*");
   }

   private static IReadOnlyList<PropertyWithNavigations> Columns(IEntityType type, params string[] propertyNames)
   {
      var properties = type.GetFlattenedPropertiesInHierarchy().ToList();

      return propertyNames.Select(name => new PropertyWithNavigations(properties.First(p => p.Name == name), [])).ToList();
   }

   private sealed class LegacyFactory : IEntityDataReaderFactory
   {
      public object? LastReader { get; private set; }

      public IEntityDataReader<T> Create<T>(DbContext ctx, IEnumerable<T> entities, IReadOnlyList<PropertyWithNavigations> properties, bool ensureReadEntitiesCollection)
      {
         var reader = Substitute.For<IEntityDataReader<T>>();
         LastReader = reader;
         return reader;
      }
   }
}
