using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.MySqlBulkOperationExecutorTests;

// The rows are written with raw ADO commands (multi-row INSERT or MySqlBulkCopy), so the INSERT statements are not visible in ExecutedCommands.
// ReSharper disable once InconsistentNaming
[Collection(MySqlTestCollection.NAME)]
public sealed class BulkInsertWithTphAsync : MySqlIntegrationTestsBase
{
   private MySqlBulkOperationExecutor SUT => field ??= ActDbContext.GetService<MySqlBulkOperationExecutor>();

   public BulkInsertWithTphAsync(ITestOutputHelper testOutputHelper, MySqlContainerFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_insert_mixed_list_typed_as_base_type(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;

      var affectedRows = await SUT.BulkInsertAsync(TphTestData.CreateShapes(), new MySqlBulkInsertOptions());

      affectedRows.Should().Be(5);

      var expected = TphTestData.CreateShapes();
      var loaded = await AssertDbContext.Set<Shape>().ToListAsync();
      loaded.Should().BeEquivalentTo(expected.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo(expected.Select(s => s.GetType()));
   }

   [Fact]
   public async Task Should_insert_through_mid_level_type()
   {
      var expected = TphTestData.CreateShapes().OfType<Rectangle>().ToList();

      await SUT.BulkInsertAsync(TphTestData.CreateShapes().OfType<Rectangle>(), new MySqlBulkInsertOptions());

      var loaded = await AssertDbContext.Set<Shape>().ToListAsync();
      loaded.Should().BeEquivalentTo(expected.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo([typeof(Rectangle), typeof(Square)]);
   }

   [Fact]
   public async Task Should_insert_through_leaf_type()
   {
      var expected = TphTestData.CreateShapes().OfType<Circle>().ToList();

      await SUT.BulkInsertAsync(TphTestData.CreateShapes().OfType<Circle>(), new MySqlBulkInsertOptions());

      var loaded = await AssertDbContext.Set<Shape>().ToListAsync();
      loaded.Should().BeEquivalentTo(expected.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo([typeof(Circle), typeof(Circle)]);
   }

   [Fact]
   public async Task Should_insert_mixed_list_with_abstract_base_and_int_discriminator()
   {
      var expected = CreateVehicles();

      await SUT.BulkInsertAsync(CreateVehicles(), new MySqlBulkInsertOptions());

      var loaded = await AssertDbContext.Set<Vehicle>().ToListAsync();
      loaded.Should().BeEquivalentTo(expected.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(v => v.GetType()).Should().BeEquivalentTo([typeof(Car), typeof(Truck)]);
   }

   [Fact]
   public async Task Should_insert_owned_type_of_base_type_through_derived_type()
   {
      var car = new Car { Id = new Guid("5A0B1C2D-0001-4000-8000-000000000001"), Name = "car", Seats = 4, Inline = new OwnedEntity { StringColumn = "x", IntColumn = 5 } };

      await SUT.BulkInsertAsync(new List<Car> { car }, new MySqlBulkInsertOptions());

      var loaded = await AssertDbContext.Set<Car>().SingleAsync();
      loaded.Seats.Should().Be(4);
      loaded.Inline.StringColumn.Should().Be("x");
      loaded.Inline.IntColumn.Should().Be(5);
   }

   [Fact]
   public async Task Should_write_model_discriminator_value_When_clr_discriminator_is_wrong()
   {
      var invoice = new Invoice { Id = new Guid("5A0B1C2D-0002-4000-8000-000000000001"), Kind = 99, Title = "invoice", Total = 10 };

      await SUT.BulkInsertAsync(new List<Document> { invoice }, new MySqlBulkInsertOptions());

      var loaded = await AssertDbContext.Set<Document>().SingleAsync();
      loaded.Should().BeOfType<Invoice>();
      loaded.Kind.Should().Be(1);
      ((Invoice)loaded).Total.Should().Be(10);
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_throw_When_runtime_type_is_not_a_concrete_type_of_T(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;

      var documents = new List<Document>
                      {
                         new UnmappedDocument { Id = new Guid("5A0B1C2D-0003-4000-8000-000000000001"), Kind = 1, Title = "unmapped" },
                         new Invoice { Id = new Guid("5A0B1C2D-0003-4000-8000-000000000002"), Kind = 1, Title = "invoice" }
                      };

      // With bulk copy, MySqlBulkCopyDataReader stores the exception of the reader and rethrows it after the copy, so the caller gets it unchanged.
      await SUT.Awaiting(sut => sut.BulkInsertAsync(documents, new MySqlBulkInsertOptions()))
               .Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("*UnmappedDocument*Document*");

      (await AssertDbContext.Set<Document>().CountAsync()).Should().Be(0);
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_not_leave_rows_When_runtime_type_after_a_valid_row_is_not_a_concrete_type_of_T(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;

      // MaxParametersPerStatement 1 writes the valid row in its own statement before the invalid row is read.
      var documents = new List<Document>
                      {
                         new Invoice { Id = new Guid("5A0B1C2D-0003-4000-8000-000000000003"), Kind = 1, Title = "invoice" },
                         new UnmappedDocument { Id = new Guid("5A0B1C2D-0003-4000-8000-000000000004"), Kind = 1, Title = "unmapped" }
                      };

      await SUT.Awaiting(sut => sut.BulkInsertAsync(documents, new MySqlBulkInsertOptions { MaxParametersPerStatement = 1 }))
               .Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("*UnmappedDocument*Document*");

      // The own transaction of the executor rolls back the rows that were written before the failure.
      (await AssertDbContext.Set<Document>().CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_insert_unmapped_subclass_as_nearest_mapped_type()
   {
      var circle = new UnmappedCircle { Id = new Guid("5A0B1C2D-0004-4000-8000-000000000001"), Name = "unmapped", Radius = 9, Color = "pink" };

      await SUT.BulkInsertAsync(new List<Shape> { circle }, new MySqlBulkInsertOptions());

      var loaded = await AssertDbContext.Set<Shape>().SingleAsync();
      loaded.Should().BeOfType<Circle>();
      ((Circle)loaded).Radius.Should().Be(9);
      ((Circle)loaded).Color.Should().Be("pink");
   }

   [Fact]
   public async Task Should_insert_selected_columns_and_discriminator_When_PropertiesToInsert_has_cast_member()
   {
      var shapes = TphTestData.CreateShapes().Where(s => s.Id == TphTestData.C1Id || s.Id == TphTestData.B1Id);
      var options = new MySqlBulkInsertOptions { PropertiesToInsert = IEntityPropertiesProvider.Include<Shape>(s => new { s.Id, s.Name, ((Circle)s).Radius }) };

      await SUT.BulkInsertAsync(shapes, options);

      var loaded = await AssertDbContext.Set<Shape>().ToListAsync();
      loaded.Should().BeEquivalentTo(new List<object>
                                     {
                                        new Circle { Id = TphTestData.C1Id, Name = "c1", Radius = 3, Color = null },
                                        new Shape { Id = TphTestData.B1Id, Name = "b1" }
                                     }, o => o.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo([typeof(Circle), typeof(Shape)]);
   }

   [Fact]
   public async Task Should_not_write_shared_column_When_PropertiesToInsert_excludes_cast_member()
   {
      var shapes = TphTestData.CreateShapes().Where(s => s.Id == TphTestData.C1Id || s.Id == TphTestData.R1Id);
      var options = new MySqlBulkInsertOptions { PropertiesToInsert = IEntityPropertiesProvider.Exclude<Shape>(s => ((Rectangle)s).Color) };

      await SUT.BulkInsertAsync(shapes, options);

      var loaded = await AssertDbContext.Set<Shape>().ToListAsync();
      loaded.Should().BeEquivalentTo(new List<object>
                                     {
                                        new Circle { Id = TphTestData.C1Id, Name = "c1", Radius = 3, Color = null },
                                        new Rectangle { Id = TphTestData.R1Id, Name = "r1", Width = 4, Height = 5, Color = null, Style = ShapeStyle.Dashed }
                                     }, o => o.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo([typeof(Circle), typeof(Rectangle)]);
   }

   [Fact]
   public async Task Should_throw_When_PropertiesToInsert_excludes_clr_discriminator()
   {
      var documents = new List<Document> { new Invoice { Id = new Guid("5A0B1C2D-0005-4000-8000-000000000001"), Title = "invoice" } };
      var options = new MySqlBulkInsertOptions { PropertiesToInsert = IEntityPropertiesProvider.Exclude<Document>(d => d.Kind) };

      await SUT.Awaiting(sut => sut.BulkInsertAsync(documents, options))
               .Should().ThrowAsync<InvalidOperationException>().WithMessage("*cannot be excluded*");
   }

   [Fact]
   public async Task Should_throw_When_owned_type_is_declared_on_derived_type()
   {
      ConfigureModel = Parcel.Configure;

      var parcels = new List<Parcel> { new HeavyParcel { Id = new Guid("5A0B1C2D-0006-4000-8000-000000000001"), Inline = new OwnedEntity { StringColumn = "x", IntColumn = 1 } } };
      var commandsBefore = ExecutedCommands.Count;

      await SUT.Awaiting(sut => sut.BulkInsertAsync(parcels, new MySqlBulkInsertOptions()))
               .Should().ThrowAsync<NotSupportedException>().WithMessage("*derived type*");

      // The rows are written with raw ADO commands, which are not captured. The table Parcels does not exist in the test database,
      // so an INSERT before the check would fail with MySqlException 1146 instead of NotSupportedException.
      ExecutedCommands.Skip(commandsBefore).Should().NotContain(command => command.Contains("Parcels"));
   }

   private static List<Vehicle> CreateVehicles()
   {
      return
      [
         new Car { Id = new Guid("5A0B1C2D-0007-4000-8000-000000000001"), Name = "car", Seats = 4, Inline = new OwnedEntity { StringColumn = "a", IntColumn = 1 } },
         new Truck { Id = new Guid("5A0B1C2D-0007-4000-8000-000000000002"), Name = "truck", Payload = 1000, Inline = new OwnedEntity { StringColumn = "b", IntColumn = 2 } }
      ];
   }
}
