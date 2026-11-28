using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqlServerBulkOperationExecutorTests;

// ReSharper disable once InconsistentNaming
public class BulkUpdateWithTphAsync : IntegrationTestsBase
{
   private SqlServerBulkOperationExecutor? _sut;

   private SqlServerBulkOperationExecutor SUT => _sut ??= ActDbContext.GetService<SqlServerBulkOperationExecutor>();

   public BulkUpdateWithTphAsync(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_update_mixed_list_and_keep_discriminator()
   {
      await ArrangeShapesAsync();

      var affectedRows = await SUT.BulkUpdateAsync(CreateChangedShapes(), new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(5);
      ExecutedCommands.Last().Should().StartWith("MERGE INTO").And.NotContain("[Discriminator]");

      var expected = CreateChangedShapes();
      var loaded = await AssertDbContext.Set<Shape>().ToListAsync();
      loaded.Should().BeEquivalentTo(expected.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo(expected.Select(s => s.GetType()));
   }

   [Fact]
   public async Task Should_keep_discriminator_and_set_missing_columns_to_null_When_runtime_type_differs_from_row()
   {
      await ArrangeShapesAsync();

      await SUT.BulkUpdateAsync(new List<Shape> { new Rectangle { Id = TphTestData.S1Id, Name = "changed", Width = 9, Height = 9, Color = "black", Style = ShapeStyle.Dashed } },
                                new SqlServerBulkUpdateOptions());

      var loaded = await AssertDbContext.Set<Shape>().SingleAsync(s => s.Id == TphTestData.S1Id);
      loaded.Should().BeOfType<Square>()
            .Which.Should().BeEquivalentTo(new Square { Id = TphTestData.S1Id, Name = "changed", Width = 9, Height = 9, Color = "black", Style = ShapeStyle.Dashed, Label = null });
   }

   [Fact]
   public async Task Should_update_shared_column_of_both_sibling_types_When_PropertiesToUpdate_has_cast_member()
   {
      await ArrangeShapesAsync();

      var shapes = new List<Shape>
                   {
                      new Circle { Id = TphTestData.C1Id, Name = "c1 changed", Radius = 3, Color = "orange" },
                      new Rectangle { Id = TphTestData.R1Id, Name = "r1 changed", Width = 4, Height = 5, Color = "violet", Style = ShapeStyle.Dashed }
                   };

      await SUT.BulkUpdateAsync(shapes, new SqlServerBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Color) });

      var circle = await AssertDbContext.Set<Circle>().SingleAsync(s => s.Id == TphTestData.C1Id);
      circle.Color.Should().Be("orange");
      circle.Name.Should().Be("c1");

      var rectangle = await AssertDbContext.Set<Rectangle>().SingleAsync(s => s.Id == TphTestData.R1Id);
      rectangle.Color.Should().Be("violet");
      rectangle.Name.Should().Be("r1");
   }

   [Fact]
   public async Task Should_throw_When_PropertiesToUpdate_names_the_discriminator()
   {
      var documents = new List<Document> { new Invoice { Id = new Guid("5A0B1C2D-0011-4000-8000-000000000001"), Kind = 1, Title = "invoice" } };
      var options = new SqlServerBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Document>(d => d.Kind) };

      await SUT.Awaiting(sut => sut.BulkUpdateAsync(documents, options))
               .Should().ThrowAsync<InvalidOperationException>().WithMessage("*read-only*");
   }

   [Fact]
   public async Task Should_update_rows_When_PropertiesToUpdate_excludes_clr_discriminator()
   {
      var invoiceId = new Guid("5A0B1C2D-0013-4000-8000-000000000001");
      var reportId = new Guid("5A0B1C2D-0013-4000-8000-000000000002");
      ArrangeDbContext.AddRange(new Invoice { Id = invoiceId, Title = "invoice", Total = 1 }, new Report { Id = reportId, Title = "report", Pages = 2 });
      await ArrangeDbContext.SaveChangesAsync();

      var documents = new List<Document>
                      {
                         new Invoice { Id = invoiceId, Kind = 1, Title = "invoice changed", Total = 10 },
                         new Report { Id = reportId, Kind = 2, Title = "report changed", Pages = 20 }
                      };
      var options = new SqlServerBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Exclude<Document>(d => d.Kind) };

      var affectedRows = await SUT.BulkUpdateAsync(documents, options);

      affectedRows.Should().Be(2);

      var loaded = await AssertDbContext.Set<Document>().ToListAsync();
      loaded.Should().BeEquivalentTo(new List<object>
                                     {
                                        new Invoice { Id = invoiceId, Kind = 1, Title = "invoice changed", Total = 10 },
                                        new Report { Id = reportId, Kind = 2, Title = "report changed", Pages = 20 }
                                     }, o => o.PreferringRuntimeMemberTypes());
      loaded.Select(d => d.GetType()).Should().BeEquivalentTo([typeof(Invoice), typeof(Report)]);
   }

   [Fact]
   public async Task Should_throw_When_KeyProperties_has_cast_member()
   {
      var options = new SqlServerBulkUpdateOptions { KeyProperties = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Radius) };

      await SUT.Awaiting(sut => sut.BulkUpdateAsync(TphTestData.CreateShapes(), options))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("*key property*");
   }

   [Fact]
   public async Task Should_throw_When_updating_derived_type_with_owned_type_on_base_type()
   {
      var cars = new List<Car> { new() { Id = new Guid("5A0B1C2D-0012-4000-8000-000000000001"), Name = "car", Seats = 7, Inline = new OwnedEntity { StringColumn = "b", IntColumn = 2 } } };

      await SUT.Awaiting(sut => sut.BulkUpdateAsync(cars, new SqlServerBulkUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");

      ExecutedCommands.Should().NotContain(command => command.Contains("Vehicles"));
   }

   [Fact]
   public async Task Should_throw_When_updating_derived_type_with_owned_type_on_base_type_and_explicit_properties()
   {
      var cars = new List<Car> { new() { Id = new Guid("5A0B1C2D-0012-4000-8000-000000000002"), Name = "car", Seats = 7, Inline = new OwnedEntity { StringColumn = "b", IntColumn = 2 } } };
      var options = new SqlServerBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Default };

      await SUT.Awaiting(sut => sut.BulkUpdateAsync(cars, options))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");

      ExecutedCommands.Should().NotContain(command => command.Contains("Vehicles"));
   }

   private async Task ArrangeShapesAsync()
   {
      ArrangeDbContext.AddRange(TphTestData.CreateShapes());
      await ArrangeDbContext.SaveChangesAsync();
   }

   private static List<Shape> CreateChangedShapes()
   {
      return
      [
         new Circle { Id = TphTestData.C1Id, Name = "c1 changed", Radius = 30, Color = "orange" },
         new Rectangle { Id = TphTestData.R1Id, Name = "r1 changed", Width = 40, Height = 50, Color = "violet", Style = ShapeStyle.Plain },
         new Circle { Id = TphTestData.C2Id, Name = "c2 changed", Radius = 70, Color = "white" },
         new Square { Id = TphTestData.S1Id, Name = "s1 changed", Width = 20, Height = 20, Color = "yellow", Style = ShapeStyle.Dashed, Label = "sq changed" },
         new Shape { Id = TphTestData.B1Id, Name = "b1 changed" }
      ];
   }
}
