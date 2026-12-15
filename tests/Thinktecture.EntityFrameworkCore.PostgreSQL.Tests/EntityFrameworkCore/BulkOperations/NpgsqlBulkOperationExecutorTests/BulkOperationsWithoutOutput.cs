using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.NpgsqlBulkOperationExecutorTests;

// These tests guard the overloads that return the number of affected rows. These overloads must execute the same statements as before the output overloads existed.
public class BulkOperationsWithoutOutput : IntegrationTestsBase
{
   private static readonly Guid _EXISTING_ID = new("6C1F2A55-3E0B-4D8F-9A61-0F4B7C2D9E13");
   private static readonly Guid _NEW_ID = new("A7D3E8B1-5C42-4F96-8E0A-2B6D1F9C4A70");

   public BulkOperationsWithoutOutput(ITestOutputHelper testOutputHelper, NpgsqlFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Fact]
   public async Task Should_execute_one_UPDATE_without_RETURNING_When_BulkUpdateAsync_returns_the_row_count()
   {
      var entity = await ArrangeExistingEntityAsync();

      var affectedRows = 0;
      var statements = await ExecuteAndCaptureAsync(async () => affectedRows = await ActDbContext.BulkUpdateAsync(new[] { entity }, new NpgsqlBulkUpdateOptions()));

      affectedRows.Should().Be(1);
      statements.Should().NotContain(statement => statement.Contains("RETURNING", StringComparison.Ordinal));
      statements.Should().NotBeEmpty().And.Subject.Last().Should().StartWith("UPDATE");
      statements.Select(GetStatementStart).Should().Equal("CREATE TEMP", $"UPDATE {Schema}.\"TestEntities\"");
   }

   [Fact]
   public async Task Should_execute_one_INSERT_without_RETURNING_When_BulkInsertOrUpdateAsync_returns_the_row_count()
   {
      var entity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var affectedRows = 0;
      var statements = await ExecuteAndCaptureAsync(async () => affectedRows = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity, newEntity }, new NpgsqlBulkInsertOrUpdateOptions()));

      affectedRows.Should().Be(2);
      statements.Should().NotContain(statement => statement.Contains("RETURNING", StringComparison.Ordinal));
      statements.Should().NotBeEmpty().And.Subject.Last().Should().StartWith("INSERT INTO");
      statements.Select(GetStatementStart).Should().Equal("CREATE TEMP", "INSERT INTO");
   }

   private static string GetStatementStart(string statement)
   {
      var firstSpace = statement.IndexOf(' ', StringComparison.Ordinal);
      var secondSpace = firstSpace < 0 ? -1 : statement.IndexOf(' ', firstSpace + 1);

      return secondSpace < 0 ? statement : statement[..secondSpace];
   }

   private async Task<TestEntity> ArrangeExistingEntityAsync()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      return new TestEntity { Id = _EXISTING_ID, RequiredName = "New", Count = 2 };
   }

   private async Task<IReadOnlyList<string>> ExecuteAndCaptureAsync(Func<Task> act)
   {
      var countBeforeAct = ExecutedCommands.Count;

      await act();

      return ExecutedCommands.Skip(countBeforeAct).ToList();
   }
}
