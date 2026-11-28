using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;
using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.PropertiesProviderTests;

public class IncludeWithTph
{
   [Fact]
   public void Should_resolve_cast_member()
   {
      var provider = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Radius);

      GetColumns(provider.DeterminePropertiesForInsert(GetEntityType<Shape>(), null)).Should().Equal("Radius", "Discriminator");
   }

   [Fact]
   public void Should_resolve_cast_members_inside_anonymous_object()
   {
      var provider = IEntityPropertiesProvider.Include<Shape>(s => new { s.Name, ((Circle)s).Radius, ((Rectangle)s).Width });

      GetColumns(provider.DeterminePropertiesForInsert(GetEntityType<Shape>(), null)).Should().Equal("Name", "Radius", "Width", "Discriminator");
   }

   [Fact]
   public void Should_resolve_member_behind_as_operator()
   {
      var provider = IEntityPropertiesProvider.Include<Shape>(s => (s as Square)!.Label);

      GetColumns(provider.DeterminePropertiesForInsert(GetEntityType<Shape>(), null)).Should().Equal("Label", "Discriminator");
   }

   [Fact]
   public void Should_resolve_base_class_member_on_entity_type_of_cast()
   {
      var provider = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Name);

      GetColumns(provider.DeterminePropertiesForInsert(GetEntityType<Shape>(), null)).Should().Equal("Name", "Discriminator");
   }

   [Fact]
   public void Should_select_shared_column_through_either_sibling()
   {
      var shapeType = GetEntityType<Shape>();

      var fromCircle = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Color).DeterminePropertiesForInsert(shapeType, null);
      var fromRectangle = IEntityPropertiesProvider.Include<Shape>(s => ((Rectangle)s).Color).DeterminePropertiesForInsert(shapeType, null);

      GetColumns(fromCircle).Should().Equal("Color", "Discriminator");
      GetColumns(fromRectangle).Should().Equal("Color", "Discriminator");
      fromCircle[0].Property.Should().BeSameAs(fromRectangle[0].Property);
   }

   [Fact]
   public void Should_include_clr_discriminator_once()
   {
      var provider = IEntityPropertiesProvider.Include<Document>(d => new { d.Id, d.Kind });

      GetColumns(provider.DeterminePropertiesForInsert(GetEntityType<Document>(), null)).Should().Equal("Id", "Kind");
   }

   [Fact]
   public void Should_resolve_cast_member_of_unmapped_subclass_to_first_mapped_base_type()
   {
      var provider = IEntityPropertiesProvider.Include<Shape>(s => ((UnmappedCircle)s).Radius);

      provider.DeterminePropertiesForInsert(GetEntityType<Shape>(), null)
              .Select(p => p.Property)
              .Should().Equal(GetEntityType<Circle>().GetProperty(nameof(Circle.Radius)), GetEntityType<Shape>().FindDiscriminatorProperty()!);
   }

   [Fact]
   public void Should_throw_if_nearest_mapped_type_of_cast_type_is_not_an_entity_type_of_the_hierarchy()
   {
      var modelBuilder = SqliteConventionSetBuilder.CreateModelBuilder();
      modelBuilder.Entity<Shape>().HasDiscriminator<string>("Discriminator").HasValue<Shape>("Shape").HasValue<Circle>("Circle");
      modelBuilder.Entity<SeparateCircle>().HasBaseType((Type?)null).ToTable("SeparateCircles");
      var shapeType = (IEntityType)modelBuilder.FinalizeModel().FindEntityType(typeof(Shape))!;

      var provider = IEntityPropertiesProvider.Include<Shape>(s => ((SeparateCircle)s).Radius);

      provider.Invoking(p => p.GetPropertiesForInsert(shapeType, null))
              .Should().Throw<InvalidOperationException>().WithMessage("*SeparateCircle*not an entity type of the hierarchy of*Shape*");
   }

   [Fact]
   public void Should_resolve_member_reflected_from_unmapped_subclass_of_hierarchy_type()
   {
      var provider = IEntityPropertiesProvider.Include([typeof(UnmappedCircle).GetProperty(nameof(Circle.Radius))!]);

      provider.GetPropertiesForInsert(GetEntityType<Shape>(), null)
              .Should().ContainSingle()
              .Which.Property.Should().BeSameAs(GetEntityType<Circle>().GetProperty(nameof(Circle.Radius)));
   }

   [Fact]
   public void Should_resolve_key_member_reflected_from_unmapped_subclass_of_root_type()
   {
      var shapeType = GetEntityType<Shape>();
      var provider = IEntityPropertiesProvider.Include([typeof(UnmappedShape).GetProperty(nameof(Shape.Id))!]);

      provider.DetermineKeyProperties(shapeType).Should().Equal(shapeType.GetProperty(nameof(Shape.Id)));
   }

   [Fact]
   public void Should_resolve_member_reflected_from_unmapped_subclass_When_entity_type_has_no_discriminator()
   {
      var entityType = GetEntityType<TestEntity>();
      var provider = IEntityPropertiesProvider.Include([typeof(DerivedTestEntity).GetProperty(nameof(TestEntity.Name))!]);

      provider.GetPropertiesForInsert(entityType, null)
              .Should().ContainSingle()
              .Which.Property.Should().BeSameAs(entityType.GetProperty(nameof(TestEntity.Name)));
   }

   [Fact]
   public void Should_resolve_key_member_reflected_from_unmapped_subclass_When_entity_type_has_no_discriminator()
   {
      var entityType = GetEntityType<TestEntity>();
      var provider = IEntityPropertiesProvider.Include([typeof(DerivedTestEntity).GetProperty(nameof(TestEntity.Id))!]);

      provider.DetermineKeyProperties(entityType).Should().Equal(entityType.GetProperty(nameof(TestEntity.Id)));
   }

   [Fact]
   public void Should_resolve_cast_member_in_primary_key_properties_provider_When_entity_type_has_no_discriminator()
   {
      var entityType = GetEntityType<TestEntity>();
      var tempTableProperties = IEntityPropertiesProvider.Default.DeterminePropertiesForTempTable(entityType);

      IPrimaryKeyPropertiesProvider.From<TestEntity>(e => ((DerivedTestEntity)e).Id)
                                   .GetPrimaryKeyProperties(entityType, tempTableProperties)
                                   .Should().Equal(entityType.GetProperty(nameof(TestEntity.Id)));
   }

   [Fact]
   public void Should_throw_for_cast_member_in_primary_key_properties_provider_if_entity_type_has_no_discriminator_and_lacks_the_member()
   {
      var entityType = GetEntityType<TestEntity>();
      var tempTableProperties = IEntityPropertiesProvider.Default.DeterminePropertiesForTempTable(entityType);
      var provider = IPrimaryKeyPropertiesProvider.From<TestEntity>(e => ((DerivedTestEntity)e).Extra);

      provider.Invoking(p => p.GetPrimaryKeyProperties(entityType, tempTableProperties))
              .Should().Throw<NotSupportedException>().WithMessage("*table-per-hierarchy (TPH) mapping only*");
   }

   [Fact]
   public void Should_throw_for_cast_member_if_entity_type_has_no_discriminator()
   {
      var provider = IEntityPropertiesProvider.Include<TestEntity>(e => ((DerivedTestEntity)e).Extra);

      provider.Invoking(p => p.GetPropertiesForInsert(GetEntityType<TestEntity>(), null))
              .Should().Throw<NotSupportedException>().WithMessage("*table-per-hierarchy*");
   }

   [Fact]
   public void Should_throw_for_cast_member_in_key_properties()
   {
      var provider = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Radius);

      provider.Invoking(p => p.DetermineKeyProperties(GetEntityType<Shape>()))
              .Should().Throw<NotSupportedException>()
              .WithMessage("The member 'Radius' is declared on the derived type 'Circle' and cannot be used as a key property. A key member must be declared on 'Shape' or on one of its base types.");
   }

   [Fact]
   public void Should_resolve_cast_member_of_root_type_in_key_properties()
   {
      var shapeType = GetEntityType<Shape>();
      var provider = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Id);

      provider.DetermineKeyProperties(shapeType).Should().Equal(shapeType.GetProperty(nameof(Shape.Id)));
   }

   [Fact]
   public void Should_resolve_cast_member_of_entity_type_in_key_properties_When_entity_type_is_a_derived_type()
   {
      var rectangleType = GetEntityType<Rectangle>();
      var provider = IEntityPropertiesProvider.Include<Rectangle>(r => new { ((Square)r).Id, ((Square)r).Width });

      provider.DetermineKeyProperties(rectangleType)
              .Should().Equal(rectangleType.GetProperty(nameof(Shape.Id)), rectangleType.GetProperty(nameof(Rectangle.Width)));
   }

   [Fact]
   public void Should_resolve_key_member_of_root_type_reflected_from_unmapped_subclass_of_derived_type()
   {
      var shapeType = GetEntityType<Shape>();
      var provider = IEntityPropertiesProvider.Include([typeof(UnmappedCircle).GetProperty(nameof(Shape.Id))!]);

      provider.DetermineKeyProperties(shapeType).Should().Equal(shapeType.GetProperty(nameof(Shape.Id)));
   }

   [Fact]
   public void Should_throw_for_member_of_derived_type_reflected_from_unmapped_subclass_in_key_properties()
   {
      var provider = IEntityPropertiesProvider.Include([typeof(UnmappedCircle).GetProperty(nameof(Circle.Radius))!]);

      provider.Invoking(p => p.DetermineKeyProperties(GetEntityType<Shape>()))
              .Should().Throw<NotSupportedException>().WithMessage("*key property*");
   }

   [Fact]
   public void Should_resolve_cast_member_of_root_type_in_primary_key_properties_provider()
   {
      var shapeType = GetEntityType<Shape>();
      var tempTableProperties = IEntityPropertiesProvider.Default.DeterminePropertiesForTempTable(shapeType);

      IPrimaryKeyPropertiesProvider.From<Shape>(s => ((Circle)s).Id)
                                   .GetPrimaryKeyProperties(shapeType, tempTableProperties)
                                   .Should().Equal(shapeType.GetProperty(nameof(Shape.Id)));
   }

   [Fact]
   public void Should_throw_for_cast_member_of_derived_type_in_primary_key_properties_provider()
   {
      var shapeType = GetEntityType<Shape>();
      var tempTableProperties = IEntityPropertiesProvider.Default.DeterminePropertiesForTempTable(shapeType);
      var provider = IPrimaryKeyPropertiesProvider.From<Shape>(s => ((Circle)s).Radius);

      provider.Invoking(p => p.GetPrimaryKeyProperties(shapeType, tempTableProperties))
              .Should().Throw<NotSupportedException>().WithMessage("*key property*");
   }

   [Fact]
   public void Should_resolve_owned_type_of_base_type_for_derived_type()
   {
      var provider = IEntityPropertiesProvider.Include<Car>(c => c.Inline);

      provider.GetPropertiesForInsert(GetEntityType<Car>(), null)
              .Select(p => p.Property.Name)
              .Should().BeEquivalentTo(nameof(OwnedEntity.StringColumn), nameof(OwnedEntity.IntColumn));
   }

   [Fact]
   public void Should_throw_for_user_defined_conversion_to_unrelated_type()
   {
      Action action = () => IEntityPropertiesProvider.Include<Shape>(s => ((ShapeView)s).Radius);

      action.Should().Throw<NotSupportedException>().WithMessage("Complex projections are not supported*");
   }

   [Fact]
   public void Should_resolve_cast_member_for_temp_table()
   {
      var provider = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Radius);

      provider.DeterminePropertiesForTempTable(GetEntityType<Shape>())
              .Select(p => p.GetColumnName())
              .Should().Equal("Radius", "Discriminator");
   }

   [Fact]
   public void Should_use_canonical_property_of_shared_column_in_primary_key_properties_provider()
   {
      var rectangleType = GetEntityType<Rectangle>();
      var tempTableProperties = IEntityPropertiesProvider.Default.DeterminePropertiesForTempTable(rectangleType);

      var keyProperties = IPrimaryKeyPropertiesProvider.From<Rectangle>(r => r.Color).GetPrimaryKeyProperties(rectangleType, tempTableProperties);

      keyProperties.Should().ContainSingle()
                   .Which.Should().BeSameAs(tempTableProperties.Single(p => p.GetColumnName() == "Color"));
   }

   private static List<string> GetColumns(IEnumerable<PropertyWithNavigations> properties)
   {
      return properties.Select(p => p.Property.GetColumnName()).ToList();
   }

   private static IEntityType GetEntityType<T>()
   {
      var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("DataSource=:memory:").Options;
      return new TestDbContext(options).Model.GetEntityType(typeof(T));
   }

   private class DerivedTestEntity : TestEntity
   {
      public int Extra { get; set; }
   }

   private class UnmappedShape : Shape;

   private class SeparateCircle : Circle;

   private class ShapeView
   {
      public int Radius { get; set; }

      public static explicit operator ShapeView(Shape shape) => new();
   }
}
