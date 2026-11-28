using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.MySqlBulkOperationExecutorTests;

// The staging table is filled with raw ADO commands, so ExecutedCommands shows the CREATE, the UPDATE and the DROP of the staging table only.
// ExecutedCommands also contains the setup statements, which name every table of the database.
// ReSharper disable once InconsistentNaming
[Collection(MySqlTestCollection.NAME)]
public sealed class BulkUpdateWithTphAsync : MySqlIntegrationTestsBase
{
   private MySqlBulkOperationExecutor SUT => field ??= ActDbContext.GetService<MySqlBulkOperationExecutor>();

   public BulkUpdateWithTphAsync(ITestOutputHelper testOutputHelper, MySqlContainerFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_update_mixed_list_and_keep_discriminator(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;
      await ArrangeShapesAsync();

      var affectedRows = await SUT.BulkUpdateAsync(CreateChangedShapes(), new MySqlBulkUpdateOptions());

      affectedRows.Should().Be(5);
      ExecutedCommands.Should().ContainSingle(command => command.StartsWith("UPDATE ", StringComparison.Ordinal))
                      .Which.Should().NotContain("`Discriminator`");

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
                                new MySqlBulkUpdateOptions());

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

      await SUT.BulkUpdateAsync(shapes, new MySqlBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Color) });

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
      var options = new MySqlBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Document>(d => d.Kind) };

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
      var options = new MySqlBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Exclude<Document>(d => d.Kind) };

      var affectedRows = await SUT.BulkUpdateAsync(documents, options);

      affectedRows.Should().Be(2);
      ExecutedCommands.Should().ContainSingle(command => command.StartsWith("UPDATE ", StringComparison.Ordinal))
                      .Which.Should().NotContain("`Kind`");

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
      var options = new MySqlBulkUpdateOptions { KeyProperties = IEntityPropertiesProvider.Include<Shape>(s => ((Circle)s).Radius) };

      await SUT.Awaiting(sut => sut.BulkUpdateAsync(TphTestData.CreateShapes(), options))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("*key property*");
   }

   [Fact]
   public async Task Should_throw_When_updating_derived_type_with_owned_type_on_base_type()
   {
      var cars = new List<Car> { new() { Id = new Guid("5A0B1C2D-0012-4000-8000-000000000001"), Name = "car", Seats = 7, Inline = new OwnedEntity { StringColumn = "b", IntColumn = 2 } } };
      var commandsBefore = ExecutedCommands.Count;

      await SUT.Awaiting(sut => sut.BulkUpdateAsync(cars, new MySqlBulkUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");

      ExecutedCommands.Skip(commandsBefore).Should().NotContain(command => command.Contains("Vehicles"));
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
