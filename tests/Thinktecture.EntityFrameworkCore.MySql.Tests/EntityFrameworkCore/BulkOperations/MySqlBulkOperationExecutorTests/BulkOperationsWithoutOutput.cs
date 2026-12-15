using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.MySqlBulkOperationExecutorTests;

// These tests guard the overloads that return the number of affected rows. These overloads must execute the same statements as before the output overloads existed.
// The INSERT statements that fill the staging table use raw ADO commands, so they are not part of ExecutedCommands.
[Collection(MySqlTestCollection.NAME)]
public sealed class BulkOperationsWithoutOutput : MySqlIntegrationTestsBase
{
   private static readonly Guid _EXISTING_ID = new("6C1F2A55-3E0B-4D8F-9A61-0F4B7C2D9E13");
   private static readonly Guid _NEW_ID = new("A7D3E8B1-5C42-4F96-8E0A-2B6D1F9C4A70");

   public BulkOperationsWithoutOutput(ITestOutputHelper testOutputHelper, MySqlContainerFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Fact]
   public async Task Should_execute_only_the_staging_statements_When_BulkUpdateAsync_returns_the_row_count()
   {
      var entity = await ArrangeExistingEntityAsync();

      var affectedRows = 0;
      var statements = await ExecuteAndCaptureAsync(async () => affectedRows = await ActDbContext.BulkUpdateAsync(new[] { entity }, new MySqlBulkUpdateOptions()));

      affectedRows.Should().Be(1);
      statements.Should().NotContain(statement => statement.StartsWith("SELECT", StringComparison.Ordinal));
      statements.Should().SatisfyRespectively(statement => statement.Should().StartWith("CREATE TEMPORARY TABLE"),
                                              statement => statement.Should().StartWith("UPDATE"),
                                              statement => statement.Should().StartWith("DROP TEMPORARY TABLE"));
   }

   [Fact]
   public async Task Should_execute_only_the_staging_statements_When_BulkInsertOrUpdateAsync_returns_the_row_count()
   {
      var entity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var affectedRows = 0;
      var statements = await ExecuteAndCaptureAsync(async () => affectedRows = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity, newEntity }, new MySqlBulkInsertOrUpdateOptions()));

      affectedRows.Should().Be(2);
      statements.Should().NotContain(statement => statement.StartsWith("SELECT", StringComparison.Ordinal));
      statements.Should().SatisfyRespectively(statement => statement.Should().StartWith("CREATE TEMPORARY TABLE"),
                                              statement => statement.Should().StartWith("UPDATE"),
                                              statement => statement.Should().StartWith("DELETE"),
                                              statement => statement.Should().StartWith("INSERT INTO"),
                                              statement => statement.Should().StartWith("DROP TEMPORARY TABLE"));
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
