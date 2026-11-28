using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.PropertiesProviderTests;

public class DeterminePropertiesWithTph
{
   private static readonly StoreObjectIdentifier _shapes = StoreObjectIdentifier.Table("Shapes");

   private static readonly string[] _shapeColumns = ["Id", "Name", "Discriminator", "Radius", "Color", "Width", "Height", "Style", "Label"];
   private static readonly string[] _rectangleColumns = ["Id", "Name", "Discriminator", "Color", "Width", "Height", "Style", "Label"];

   [Fact]
   public void Should_return_same_list_instance_for_entity_type_without_discriminator()
   {
      var entityType = GetEntityType<TestEntity>();
      var property = entityType.GetProperty(nameof(TestEntity.Id));
      IReadOnlyList<IProperty> properties = [property];
      IReadOnlyList<PropertyWithNavigations> propertiesWithNavigations = [new PropertyWithNavigations(property, [])];

      var provider = Substitute.For<IEntityPropertiesProvider>();
      provider.GetPropertiesForTempTable(entityType).Returns(properties);
      provider.GetKeyProperties(entityType).Returns(properties);
      provider.GetPropertiesForInsert(entityType, null).Returns(propertiesWithNavigations);
      provider.GetPropertiesForUpdate(entityType, null).Returns(propertiesWithNavigations);

      provider.DeterminePropertiesForTempTable(entityType).Should().BeSameAs(properties);
      provider.DetermineKeyProperties(entityType).Should().BeSameAs(properties);
      provider.DeterminePropertiesForInsert(entityType, null).Should().BeSameAs(propertiesWithNavigations);
      provider.DeterminePropertiesForUpdate(entityType, null).Should().BeSameAs(propertiesWithNavigations);
   }

   [Fact]
   public void Should_return_union_of_hierarchy_columns_for_root_type()
   {
      var columns = GetColumns(IEntityPropertiesProvider.Default.DeterminePropertiesForInsert(GetEntityType<Shape>(), null));

      columns.Should().BeEquivalentTo(_shapeColumns);
      columns.Should().ContainSingle(c => c == "Color");
   }

   [Fact]
   public void Should_return_columns_of_branch_for_mid_level_type()
   {
      var entityType = GetEntityType<Rectangle>();

      GetColumns(IEntityPropertiesProvider.Default.DeterminePropertiesForInsert(entityType, null)).Should().BeEquivalentTo(_rectangleColumns);
      GetColumns(IEntityPropertiesProvider.Default.DeterminePropertiesForTempTable(entityType)).Should().BeEquivalentTo(_rectangleColumns);
   }

   [Fact]
   public void Should_use_first_property_in_root_order_as_representative_of_shared_column()
   {
      var rectangleType = GetEntityType<Rectangle>();
      var rectangleColor = rectangleType.GetDeclaredProperties().Single(p => p.Name == nameof(Rectangle.Color));
      var circleColor = GetEntityType<Circle>().GetDeclaredProperties().Single(p => p.Name == nameof(Circle.Color));
      var expected = GetEntityType<Shape>().GetFlattenedPropertiesInHierarchy().First(p => p.GetColumnName(_shapes) == "Color");

      var fromRectangle = StubInsert(rectangleType, rectangleColor).DeterminePropertiesForInsert(rectangleType, null)[0].Property;
      var fromCircle = StubInsert(rectangleType, circleColor).DeterminePropertiesForInsert(rectangleType, null)[0].Property;
      var fromDefault = IEntityPropertiesProvider.Default.DeterminePropertiesForInsert(rectangleType, null)
                                                 .Single(p => p.Property.GetColumnName(_shapes) == "Color").Property;

      fromRectangle.Should().BeSameAs(expected);
      fromCircle.Should().BeSameAs(expected);
      fromDefault.Should().BeSameAs(expected);
   }

   [Fact]
   public void Should_remove_second_property_of_shared_column()
   {
      var shapeType = GetEntityType<Shape>();
      var rectangleColor = GetEntityType<Rectangle>().GetDeclaredProperties().Single(p => p.Name == nameof(Rectangle.Color));
      var circleColor = GetEntityType<Circle>().GetDeclaredProperties().Single(p => p.Name == nameof(Circle.Color));

      var rectangleFirst = Substitute.For<IEntityPropertiesProvider>();
      rectangleFirst.GetPropertiesForUpdate(shapeType, null).Returns([new PropertyWithNavigations(rectangleColor, []), new PropertyWithNavigations(circleColor, [])]);
      var circleFirst = Substitute.For<IEntityPropertiesProvider>();
      circleFirst.GetPropertiesForUpdate(shapeType, null).Returns([new PropertyWithNavigations(circleColor, []), new PropertyWithNavigations(rectangleColor, [])]);

      // The representative of a column is its first property in GetFlattenedPropertiesInHierarchy() of the root type.
      var expected = shapeType.GetFlattenedPropertiesInHierarchy().First(p => p.GetColumnName(_shapes) == "Color");
      expected.Should().BeOneOf(rectangleColor, circleColor);

      rectangleFirst.DeterminePropertiesForUpdate(shapeType, null).Should().ContainSingle()
                    .Which.Property.Should().BeSameAs(expected);
      circleFirst.DeterminePropertiesForUpdate(shapeType, null).Should().ContainSingle()
                 .Which.Property.Should().BeSameAs(expected);
   }

   [Fact]
   public void Should_add_discriminator_to_insert_and_temp_table_lists()
   {
      var shapeType = GetEntityType<Shape>();
      var name = shapeType.GetProperty(nameof(Shape.Name));
      var discriminator = shapeType.FindDiscriminatorProperty()!;

      var provider = StubInsert(shapeType, name);
      provider.GetPropertiesForTempTable(shapeType).Returns([name]);

      provider.DeterminePropertiesForInsert(shapeType, null).Select(p => p.Property).Should().Equal(name, discriminator);
      provider.DeterminePropertiesForTempTable(shapeType).Should().Equal(name, discriminator);
   }

   [Fact]
   public void Should_keep_empty_list_empty()
   {
      var shapeType = GetEntityType<Shape>();

      var provider = Substitute.For<IEntityPropertiesProvider>();
      provider.GetPropertiesForInsert(shapeType, null).Returns([]);
      provider.GetPropertiesForTempTable(shapeType).Returns([]);

      provider.DeterminePropertiesForInsert(shapeType, null).Should().BeEmpty();
      provider.DeterminePropertiesForTempTable(shapeType).Should().BeEmpty();
   }

   [Fact]
   public void Should_not_return_discriminator_in_default_update_list()
   {
      var columns = GetColumns(IEntityPropertiesProvider.Default.DeterminePropertiesForUpdate(GetEntityType<Shape>(), null));

      columns.Should().BeEquivalentTo(_shapeColumns.Where(c => c != "Discriminator"));
   }

   [Fact]
   public void Should_throw_if_update_list_contains_discriminator()
   {
      var shapeType = GetEntityType<Shape>();

      var provider = Substitute.For<IEntityPropertiesProvider>();
      provider.GetPropertiesForUpdate(shapeType, null).Returns([new PropertyWithNavigations(shapeType.FindDiscriminatorProperty()!, [])]);

      provider.Invoking(p => p.DeterminePropertiesForUpdate(shapeType, null))
              .Should().Throw<InvalidOperationException>().WithMessage("*read-only*");
   }

   [Fact]
   public void Should_throw_if_owned_type_is_declared_on_derived_type()
   {
      var parcelType = GetEntityType<Parcel>();
      var provider = IEntityPropertiesProvider.Default;

      provider.Invoking(p => p.DeterminePropertiesForInsert(parcelType, null))
              .Should().Throw<NotSupportedException>().WithMessage("*HeavyParcel.Inline*derived type*");
      provider.Invoking(p => p.DeterminePropertiesForUpdate(parcelType, null))
              .Should().Throw<NotSupportedException>().WithMessage("*HeavyParcel.Inline*derived type*");
      provider.Invoking(p => p.DeterminePropertiesForTempTable(parcelType))
              .Should().Throw<NotSupportedException>().WithMessage("*HeavyParcel.Inline*derived type*");
   }

   [Fact]
   public void Should_return_owned_type_of_base_type_for_derived_type()
   {
      var carType = GetEntityType<Car>();

      var properties = IEntityPropertiesProvider.Default.DeterminePropertiesForInsert(carType, null);

      properties.Where(p => p.Navigations.Count == 1 && p.Navigations[0].Name == nameof(Vehicle.Inline))
                .Select(p => p.Property.Name)
                .Should().BeEquivalentTo(nameof(OwnedEntity.StringColumn), nameof(OwnedEntity.IntColumn));
      properties.Should().Contain(p => p.Navigations.Count == 0 && p.Property.Name == "Kind");
   }

   [Fact]
   public void Should_reject_temp_table_for_derived_type_with_owned_type_on_base_type()
   {
      var carType = GetEntityType<Car>();

      IEntityPropertiesProvider.Default.Invoking(p => p.DeterminePropertiesForTempTable(carType))
                               .Should().Throw<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");
   }

   [Fact]
   public void Should_canonicalize_key_properties()
   {
      var rectangleType = GetEntityType<Rectangle>();
      var rectangleColor = rectangleType.GetDeclaredProperties().Single(p => p.Name == nameof(Rectangle.Color));
      var expected = GetEntityType<Shape>().GetFlattenedPropertiesInHierarchy().First(p => p.GetColumnName(_shapes) == "Color");

      var provider = Substitute.For<IEntityPropertiesProvider>();
      provider.GetKeyProperties(rectangleType).Returns([rectangleColor]);

      provider.DetermineKeyProperties(rectangleType).Should().ContainSingle().Which.Should().BeSameAs(expected);
   }

   private static IEntityPropertiesProvider StubInsert(IEntityType entityType, IProperty property)
   {
      var provider = Substitute.For<IEntityPropertiesProvider>();
      provider.GetPropertiesForInsert(entityType, null).Returns([new PropertyWithNavigations(property, [])]);
      return provider;
   }

   private static List<string?> GetColumns(IEnumerable<PropertyWithNavigations> properties)
   {
      return properties.Select(p => p.Property.GetColumnName(_shapes)).ToList();
   }

   private static List<string?> GetColumns(IEnumerable<IProperty> properties)
   {
      return properties.Select(p => p.GetColumnName(_shapes)).ToList();
   }

   private static IEntityType GetEntityType<T>()
   {
      var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("DataSource=:memory:").Options;
      return new TestDbContext(options).Model.GetEntityType(typeof(T));
   }
}
