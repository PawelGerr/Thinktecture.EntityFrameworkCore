using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.Data.HierarchyEntityDataReaderTests;

public class GetPropertyIndex : IntegrationTestsBase
{
   private IEntityDataReader<Shape>? _sut;

   public GetPropertyIndex(ITestOutputHelper testOutputHelper)
      : base(testOutputHelper)
   {
      ConfigureModel = modelBuilder =>
                       {
                          Shape.Configure(modelBuilder);
                          Document.Configure(modelBuilder);
                       };
   }

   [Fact]
   public void Should_return_index_of_the_property()
   {
      var shapeType = ActDbContext.GetEntityType<Shape>();
      var sut = Create(Property(shapeType, nameof(Shape.Name)), Property(ActDbContext.GetEntityType<Circle>(), nameof(Circle.Radius)));

      sut.GetPropertyIndex(Property(shapeType, nameof(Shape.Name))).Should().Be(0);
      sut.GetPropertyIndex(Property(ActDbContext.GetEntityType<Circle>(), nameof(Circle.Radius))).Should().Be(1);
   }

   [Fact]
   public void Should_find_index_by_column_if_property_is_another_property_of_a_shared_column()
   {
      var shapeType = ActDbContext.GetEntityType<Shape>();
      var sut = Create(Property(shapeType, nameof(Shape.Name)), Property(ActDbContext.GetEntityType<Circle>(), nameof(Circle.Color)));
      var rectangleColor = ActDbContext.GetEntityType<Rectangle>().GetProperty(nameof(Rectangle.Color));

      sut.GetPropertyIndex(new PropertyWithNavigations(rectangleColor, [])).Should().Be(1);
   }

   [Fact]
   public void Should_throw_if_column_is_not_read()
   {
      var shapeType = ActDbContext.GetEntityType<Shape>();
      var sut = Create(Property(shapeType, nameof(Shape.Name)));

      sut.Invoking(s => s.GetPropertyIndex(Property(ActDbContext.GetEntityType<Rectangle>(), nameof(Rectangle.Color))))
         .Should().Throw<ArgumentException>();
   }

   private IEntityDataReader<Shape> Create(params PropertyWithNavigations[] properties)
   {
      return _sut = new EntityDataReaderFactory(new PropertyGetterCache(LoggerFactory))
                .Create<Shape>(ActDbContext, ActDbContext.GetEntityType<Shape>(), [], properties, false);
   }

   private static PropertyWithNavigations Property(IEntityType type, string name)
   {
      return new PropertyWithNavigations(type.GetProperty(name), []);
   }

   protected override void Dispose(bool disposing)
   {
      _sut?.Dispose();

      base.Dispose(disposing);
   }
}
