using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.Data.HierarchyEntityDataReaderTests;

public class Read : IntegrationTestsBase
{
   private static readonly string[] _allShapeColumns = ["Name", "Discriminator", "Radius", "Color", "Width", "Style", "Label"];

   private IEntityType ShapeType => ActDbContext.GetEntityType<Shape>();

   public Read(ITestOutputHelper testOutputHelper)
      : base(testOutputHelper)
   {
      ConfigureModel = modelBuilder =>
                       {
                          Shape.Configure(modelBuilder);
                          Document.Configure(modelBuilder);
                       };
   }

   [Fact]
   public void Should_read_values_of_each_runtime_type_When_types_alternate()
   {
      var shapes = TphTestData.CreateShapes(); // c1, r1, c2, s1, b1
      using var reader = Create<Shape>(shapes, Columns(ShapeType, _allShapeColumns));

      ReadRow(reader).Should().Equal("c1", "Circle", 3, "red", null, null, null);
      ReadRow(reader).Should().Equal("r1", "Rectangle", null, "blue", 4, "Dashed", null);
      ReadRow(reader).Should().Equal("c2", "Circle", 7, null, null, null, null);
      ReadRow(reader).Should().Equal("s1", "Square", null, "green", 2, "Plain", "sq");
      ReadRow(reader).Should().Equal("b1", "Shape", null, null, null, null, null);
      reader.Read().Should().BeFalse();
      reader.RowsRead.Should().Be(5);
   }

   [Fact]
   public void Should_read_rows_of_leaf_type()
   {
      var circleType = ActDbContext.GetEntityType<Circle>();
      using var reader = Create<Circle>([new Circle { Name = "c", Radius = 5 }], Columns(circleType, "Discriminator", "Radius"));

      ReadRow(reader).Should().Equal("Circle", 5);
      reader.Read().Should().BeFalse();
   }

   [Fact]
   public void Should_read_rows_through_mid_level_type()
   {
      var rectangleType = ActDbContext.GetEntityType<Rectangle>();
      using var reader = Create<Rectangle>([new Rectangle { Name = "r" }, new Square { Name = "s", Label = "sq" }],
                                           Columns(rectangleType, "Discriminator", "Label"));

      ReadRow(reader).Should().Equal(new object?[] { "Rectangle", null });
      ReadRow(reader).Should().Equal("Square", "sq");
      reader.Read().Should().BeFalse();
   }

   [Fact]
   public void Should_resolve_unmapped_subclass_to_nearest_mapped_type()
   {
      using var reader = Create<Shape>([new UnmappedCircle { Name = "u", Radius = 9 }], Columns(ShapeType, "Discriminator", "Radius"));

      ReadRow(reader).Should().Equal("Circle", 9);
   }

   [Fact]
   public void Should_throw_if_runtime_type_is_not_a_concrete_type_of_T()
   {
      var documentType = ActDbContext.GetEntityType<Document>();
      using var reader = Create<Document>([new UnmappedDocument()], Columns(documentType, "Kind", "Title"));

      reader.Invoking(r => r.Read())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*UnmappedDocument*Document*");
      reader.RowsRead.Should().Be(0);
   }

   [Fact]
   public void Should_throw_if_runtime_type_is_abstract_When_T_is_abstract_with_single_concrete_type()
   {
      ConfigureModel = modelBuilder =>
                       {
                          modelBuilder.Entity<Tool>();
                          modelBuilder.Entity<Hammer>();
                       };
      var toolType = ActDbContext.GetEntityType<Tool>();
      toolType.GetConcreteDerivedTypesInclusive().Should().ContainSingle();

      using var reader = Create<Tool>([new Hammer { Weight = 2 }, new Wrench()], Columns(toolType, "Discriminator", "Weight"));

      ReadRow(reader).Should().Equal("Hammer", 2);
      reader.Invoking(r => r.Read())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*Wrench*Tool*");
      reader.RowsRead.Should().Be(1);
   }

   [Fact]
   public void Should_write_model_discriminator_value_if_clr_discriminator_is_wrong()
   {
      var documentType = ActDbContext.GetEntityType<Document>();
      using var reader = Create<Document>([new Invoice { Kind = 99 }], Columns(documentType, "Kind"));

      ReadRow(reader).Should().Equal(1);
   }

   [Fact]
   public void Should_return_read_entities_if_requested()
   {
      var shapes = TphTestData.CreateShapes();
      using var reader = Create<Shape>(Iterate(shapes), Columns(ShapeType, "Name"), ensureReadEntitiesCollection: true);

      while (reader.Read())
      {
      }

      reader.GetReadEntities().Should().Equal(shapes);
   }

   [Fact]
   public void Should_read_complex_property_of_derived_type_and_converted_discriminator()
   {
      ConfigureModel = modelBuilder =>
                       {
                          modelBuilder.Entity<Gadget>(builder =>
                                                      {
                                                         builder.HasDiscriminator<GadgetKind>("Kind")
                                                                .HasValue<Sensor>(GadgetKind.Sensor)
                                                                .HasValue<Switch>(GadgetKind.Switch)
                                                                .HasValue<Gadget>(GadgetKind.Gadget);
                                                         builder.Property<GadgetKind>("Kind").HasConversion<string>();
                                                      });
                          modelBuilder.Entity<Sensor>().ComplexProperty(s => s.Range);
                          modelBuilder.Entity<Switch>();
                       };
      var gadgetType = ActDbContext.GetEntityType<Gadget>();

      using var reader = Create<Gadget>([new Sensor { Range = new SensorRange { Min = 1, Max = 8 } }, new Switch()],
                                        Columns(gadgetType, "Kind", "Min", "Max"));

      ReadRow(reader).Should().Equal("Sensor", 1, 8);
      ReadRow(reader).Should().Equal(new object?[] { "Switch", null, null });
   }

   private IEntityDataReader<T> Create<T>(
      IEnumerable<T> entities,
      IReadOnlyList<PropertyWithNavigations> properties,
      bool ensureReadEntitiesCollection = false)
   {
      return new EntityDataReaderFactory(new PropertyGetterCache(LoggerFactory))
         .Create(ActDbContext, ActDbContext.GetEntityType<T>(), entities, properties, ensureReadEntitiesCollection);
   }

   private static object?[] ReadRow<T>(IEntityDataReader<T> reader)
   {
      reader.Read().Should().BeTrue();

      return Enumerable.Range(0, reader.FieldCount).Select(reader.GetValue).ToArray();
   }

   private static IReadOnlyList<PropertyWithNavigations> Columns(IEntityType type, params string[] propertyNames)
   {
      var properties = type.GetFlattenedPropertiesInHierarchy().ToList();

      return propertyNames.Select(name => new PropertyWithNavigations(properties.First(p => p.Name == name), [])).ToList();
   }

   private static IEnumerable<T> Iterate<T>(IEnumerable<T> items)
   {
      foreach (var item in items)
      {
         yield return item;
      }
   }

   private abstract class Tool
   {
      public Guid Id { get; set; }
   }

   private sealed class Hammer : Tool
   {
      public int Weight { get; set; }
   }

   // Not registered, so it resolves to the abstract entity type Tool.
   private sealed class Wrench : Tool;

   private enum GadgetKind
   {
      Gadget,
      Sensor,
      Switch
   }

   private class Gadget
   {
      public Guid Id { get; set; }
   }

   private sealed class Sensor : Gadget
   {
      public SensorRange Range { get; set; } = new();
   }

   private sealed class Switch : Gadget;

   private sealed class SensorRange
   {
      public int Min { get; set; }
      public int Max { get; set; }
   }
}
