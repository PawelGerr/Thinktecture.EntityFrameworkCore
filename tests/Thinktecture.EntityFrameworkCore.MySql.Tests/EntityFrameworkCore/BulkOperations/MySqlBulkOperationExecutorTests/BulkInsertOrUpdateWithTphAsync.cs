using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.MySqlBulkOperationExecutorTests;

// The staging table is filled with raw ADO commands, so ExecutedCommands shows the CREATE, UPDATE, DELETE, INSERT ... SELECT and DROP statements only.
// ExecutedCommands also contains the setup statements and the INSERT statements of SaveChanges, so the tests look at the commands of the operation only.
// ReSharper disable once InconsistentNaming
[Collection(MySqlTestCollection.NAME)]
public sealed class BulkInsertOrUpdateWithTphAsync : MySqlIntegrationTestsBase
{
   private MySqlBulkOperationExecutor SUT => field ??= ActDbContext.GetService<MySqlBulkOperationExecutor>();

   public BulkInsertOrUpdateWithTphAsync(ITestOutputHelper testOutputHelper, MySqlContainerFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_upsert_mixed_list_with_new_and_existing_rows(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;
      await ArrangeShapesAsync();
      var commandsBefore = ExecutedCommands.Count;

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(CreateUpsertShapes(), new MySqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(4);
      var commands = ExecutedCommands.Skip(commandsBefore).ToList();
      commands.Should().ContainSingle(command => command.StartsWith("UPDATE ", StringComparison.Ordinal))
              .Which.Should().NotContain("`Discriminator`");
      commands.Should().ContainSingle(command => command.StartsWith("INSERT INTO ", StringComparison.Ordinal))
              .Which.Should().Contain("`Discriminator`");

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
      var options = new MySqlBulkInsertOrUpdateOptions
                    {
                       PropertiesToInsert = IEntityPropertiesProvider.Include<Shape>(s => new { s.Id, s.Name, ((Circle)s).Radius, ((Circle)s).Color }),
                       PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(s => ((Rectangle)s).Color)
                    };

      await SUT.BulkInsertOrUpdateAsync(shapes, options);

      // A duplicate column in the staging table fails with error 1060.
      var createStatement = ExecutedCommands.Last(command => command.StartsWith("CREATE TEMPORARY TABLE ", StringComparison.Ordinal));
      Regex.Matches(createStatement, "`Color`").Count.Should().Be(1);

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
      var options = new MySqlBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Document>(d => d.Kind) };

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
      var commandsBefore = ExecutedCommands.Count;

      var documents = new List<Document>
                      {
                         new Invoice { Id = invoiceId, Kind = 1, Title = "invoice changed", Total = 10 },
                         new Report { Id = reportId, Kind = 2, Title = "report", Pages = 20 }
                      };
      var options = new MySqlBulkInsertOrUpdateOptions
                    {
                       PropertiesToInsert = IEntityPropertiesProvider.Include<Document>(d => new { d.Id, d.Title, ((Invoice)d).Total, ((Report)d).Pages }),
                       PropertiesToUpdate = IEntityPropertiesProvider.Exclude<Document>(d => d.Kind)
                    };

      await SUT.BulkInsertOrUpdateAsync(documents, options);

      ExecutedCommands.Skip(commandsBefore).Should().ContainSingle(command => command.StartsWith("UPDATE ", StringComparison.Ordinal))
                      .Which.Should().NotContain("`Kind`");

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
      var commandsBefore = ExecutedCommands.Count;

      await SUT.BulkInsertOrUpdateAsync(new List<Shape> { new Rectangle { Id = TphTestData.S1Id, Name = "changed", Width = 9, Height = 9, Color = "black", Style = ShapeStyle.Dashed } },
                                        new MySqlBulkInsertOrUpdateOptions());

      ExecutedCommands.Skip(commandsBefore).Should().ContainSingle(command => command.StartsWith("UPDATE ", StringComparison.Ordinal))
                      .Which.Should().NotContain("`Discriminator`");

      var loaded = await AssertDbContext.Set<Shape>().SingleAsync(s => s.Id == TphTestData.S1Id);
      loaded.Should().BeOfType<Square>()
            .Which.Should().BeEquivalentTo(new Square { Id = TphTestData.S1Id, Name = "changed", Width = 9, Height = 9, Color = "black", Style = ShapeStyle.Dashed, Label = null });
   }

   [Fact]
   public async Task Should_throw_When_upserting_derived_type_with_owned_type_on_base_type()
   {
      var cars = new List<Car> { new() { Id = new Guid("5A0B1C2D-0022-4000-8000-000000000001"), Name = "car", Seats = 7, Inline = new OwnedEntity { StringColumn = "b", IntColumn = 2 } } };
      var commandsBefore = ExecutedCommands.Count;

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(cars, new MySqlBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");

      ExecutedCommands.Skip(commandsBefore).Should().NotContain(command => command.Contains("Vehicles"));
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
