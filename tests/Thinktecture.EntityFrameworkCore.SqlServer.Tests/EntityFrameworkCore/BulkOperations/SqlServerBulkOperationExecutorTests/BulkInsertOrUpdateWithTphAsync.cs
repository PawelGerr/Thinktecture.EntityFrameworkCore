using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqlServerBulkOperationExecutorTests;

// ReSharper disable once InconsistentNaming
public class BulkInsertOrUpdateWithTphAsync : IntegrationTestsBase
{
   private SqlServerBulkOperationExecutor? _sut;

   private SqlServerBulkOperationExecutor SUT => _sut ??= ActDbContext.GetService<SqlServerBulkOperationExecutor>();

   public BulkInsertOrUpdateWithTphAsync(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_upsert_mixed_list_with_new_and_existing_rows()
   {
      await ArrangeShapesAsync();

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(CreateUpsertShapes(), new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(4);
      ExecutedCommands.Last().Should().StartWith("MERGE INTO").And.Contain("[Discriminator]").And.NotContain("d.[Discriminator] = s.[Discriminator]");

      var expected = CreateUpsertShapes();
      var loaded = await AssertDbContext.Set<Shape>().ToListAsync();
      loaded.Should().BeEquivalentTo(expected.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo(expected.Select(s => s.GetType()));
   }

   [Fact]
   public async Task Should_not_duplicate_shared_column_When_selected_through_different_siblings()
   {
      await ArrangeShapesAsync();

      var shapes = new List<Shape>
                   {
                      new Circle { Id = TphTestData.C1Id, Name = "c1 changed", Radius = 3, Color = "orange" },
                      new Circle { Id = TphTestData.C2Id, Name = "c2", Radius = 7, Color = "white" }
                   };
      var options = new SqlServerBulkInsertOrUpdateOptions
                    {
                       PropertiesToInsert = IEntityPropertiesProvider.Include<Shape>(s => new { s.Id, s.Name, ((Circle)s).Radius, ((Circle)s).Color }),
                       PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(s => ((Rectangle)s).Color)
                    };

      await SUT.BulkInsertOrUpdateAsync(shapes, options);

      var c1 = await AssertDbContext.Set<Circle>().SingleAsync(s => s.Id == TphTestData.C1Id);
      c1.Color.Should().Be("orange");
      c1.Name.Should().Be("c1");

      var c2 = await AssertDbContext.Set<Circle>().SingleAsync(s => s.Id == TphTestData.C2Id);
      c2.Should().BeEquivalentTo(new Circle { Id = TphTestData.C2Id, Name = "c2", Radius = 7, Color = "white" });
   }

   [Fact]
   public async Task Should_throw_When_PropertiesToUpdate_names_the_discriminator()
   {
      var documents = new List<Document> { new Invoice { Id = new Guid("5A0B1C2D-0021-4000-8000-000000000001"), Kind = 1, Title = "invoice" } };
      var options = new SqlServerBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Document>(d => d.Kind) };

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(documents, options))
               .Should().ThrowAsync<InvalidOperationException>().WithMessage("*read-only*");
   }

   [Fact]
   public async Task Should_upsert_rows_When_PropertiesToUpdate_excludes_clr_discriminator()
   {
      var invoiceId = new Guid("5A0B1C2D-0023-4000-8000-000000000001");
      var reportId = new Guid("5A0B1C2D-0023-4000-8000-000000000002");
      ArrangeDbContext.Add(new Invoice { Id = invoiceId, Title = "invoice", Total = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      var documents = new List<Document>
                      {
                         new Invoice { Id = invoiceId, Kind = 1, Title = "invoice changed", Total = 10 },
                         new Report { Id = reportId, Kind = 2, Title = "report", Pages = 20 }
                      };
      var options = new SqlServerBulkInsertOrUpdateOptions
                    {
                       PropertiesToInsert = IEntityPropertiesProvider.Include<Document>(d => new { d.Id, d.Title, ((Invoice)d).Total, ((Report)d).Pages }),
                       PropertiesToUpdate = IEntityPropertiesProvider.Exclude<Document>(d => d.Kind)
                    };

      await SUT.BulkInsertOrUpdateAsync(documents, options);

      var loaded = await AssertDbContext.Set<Document>().ToListAsync();
      loaded.Should().BeEquivalentTo(new List<object>
                                     {
                                        new Invoice { Id = invoiceId, Kind = 1, Title = "invoice changed", Total = 10 },
                                        new Report { Id = reportId, Kind = 2, Title = "report", Pages = 20 }
                                     }, o => o.PreferringRuntimeMemberTypes());
      loaded.Select(d => d.GetType()).Should().BeEquivalentTo([typeof(Invoice), typeof(Report)]);
   }

   [Fact]
   public async Task Should_keep_discriminator_When_existing_row_is_upserted_with_other_runtime_type()
   {
      await ArrangeShapesAsync();

      await SUT.BulkInsertOrUpdateAsync(new List<Shape> { new Rectangle { Id = TphTestData.S1Id, Name = "changed", Width = 9, Height = 9, Color = "black", Style = ShapeStyle.Dashed } },
                                        new SqlServerBulkInsertOrUpdateOptions());

      ExecutedCommands.Last().Should().StartWith("MERGE INTO").And.NotContain("d.[Discriminator] = s.[Discriminator]");

      var loaded = await AssertDbContext.Set<Shape>().SingleAsync(s => s.Id == TphTestData.S1Id);
      loaded.Should().BeOfType<Square>()
            .Which.Should().BeEquivalentTo(new Square { Id = TphTestData.S1Id, Name = "changed", Width = 9, Height = 9, Color = "black", Style = ShapeStyle.Dashed, Label = null });
   }

   [Fact]
   public async Task Should_throw_When_upserting_derived_type_with_owned_type_on_base_type()
   {
      var cars = new List<Car> { new() { Id = new Guid("5A0B1C2D-0022-4000-8000-000000000001"), Name = "car", Seats = 7, Inline = new OwnedEntity { StringColumn = "b", IntColumn = 2 } } };

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(cars, new SqlServerBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");

      ExecutedCommands.Should().NotContain(command => command.Contains("Vehicles"));
   }

   [Fact]
   public async Task Should_throw_When_upserting_derived_type_with_owned_type_on_base_type_and_explicit_properties()
   {
      var cars = new List<Car> { new() { Id = new Guid("5A0B1C2D-0022-4000-8000-000000000002"), Name = "car", Seats = 7, Inline = new OwnedEntity { StringColumn = "b", IntColumn = 2 } } };
      var options = new SqlServerBulkInsertOrUpdateOptions
                    {
                       PropertiesToInsert = IEntityPropertiesProvider.Default,
                       PropertiesToUpdate = IEntityPropertiesProvider.Default
                    };

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(cars, options))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");

      ExecutedCommands.Should().NotContain(command => command.Contains("Vehicles"));
   }

   // Saves "c1" and "s1".
   private async Task ArrangeShapesAsync()
   {
      ArrangeDbContext.AddRange(TphTestData.CreateShapes().Where(s => s.Id == TphTestData.C1Id || s.Id == TphTestData.S1Id));
      await ArrangeDbContext.SaveChangesAsync();
   }

   private static List<Shape> CreateUpsertShapes()
   {
      return
      [
         new Circle { Id = TphTestData.C1Id, Name = "c1 changed", Radius = 30, Color = "orange" },
         new Rectangle { Id = TphTestData.R1Id, Name = "r1", Width = 4, Height = 5, Color = "blue", Style = ShapeStyle.Dashed },
         new Circle { Id = TphTestData.C2Id, Name = "c2", Radius = 7, Color = null },
         new Square { Id = TphTestData.S1Id, Name = "s1 changed", Width = 20, Height = 20, Color = "yellow", Style = ShapeStyle.Dashed, Label = "sq changed" }
      ];
   }
}
