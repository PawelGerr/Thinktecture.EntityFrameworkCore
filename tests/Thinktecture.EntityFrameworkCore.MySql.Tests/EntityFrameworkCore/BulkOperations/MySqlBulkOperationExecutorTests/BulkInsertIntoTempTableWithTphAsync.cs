using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.MySqlBulkOperationExecutorTests;

// A temp table exists in the session of the connection that created it, so it is queried through ActDbContext.
// ReSharper disable once InconsistentNaming
[Collection(MySqlTestCollection.NAME)]
public sealed class BulkInsertIntoTempTableWithTphAsync : MySqlIntegrationTestsBase
{
   public BulkInsertIntoTempTableWithTphAsync(ITestOutputHelper testOutputHelper, MySqlContainerFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Fact]
   public async Task Should_insert_mixed_list_and_query_all_types()
   {
      var expected = TphTestData.CreateShapes();

      await using var tempTable = await ActDbContext.BulkInsertIntoTempTableAsync<Shape>(TphTestData.CreateShapes());

      var loaded = await tempTable.Query.ToListAsync();
      loaded.Should().BeEquivalentTo(expected.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo(expected.Select(s => s.GetType()));
   }

   [Fact]
   public async Task Should_query_temp_table_of_mid_level_type()
   {
      var expected = TphTestData.CreateShapes().OfType<Rectangle>().ToList();

      await using var tempTable = await ActDbContext.BulkInsertIntoTempTableAsync(TphTestData.CreateShapes().OfType<Rectangle>());

      var loaded = await tempTable.Query.ToListAsync();
      loaded.Should().BeEquivalentTo(expected.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(s => s.GetType()).Should().BeEquivalentTo([typeof(Rectangle), typeof(Square)]);
   }

   [Fact]
   public async Task Should_lease_different_names_for_two_types_of_one_hierarchy()
   {
      await using var first = await ActDbContext.CreateTempTableAsync<Circle>(new TempTableCreationOptions());
      await using var second = await ActDbContext.CreateTempTableAsync<Rectangle>(new TempTableCreationOptions());

      first.Name.Should().NotBe(second.Name);
   }
}
