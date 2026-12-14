using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqlServerBulkOperationExecutorTests;

// These tests guard the overloads that return the number of affected rows. These overloads must execute the same statements as before the output overloads existed.
public class BulkOperationsWithoutOutput : IntegrationTestsBase
{
   private static readonly Guid _EXISTING_ID = new("6C1F2A55-3E0B-4D8F-9A61-0F4B7C2D9E13");
   private static readonly Guid _NEW_ID = new("A7D3E8B1-5C42-4F96-8E0A-2B6D1F9C4A70");

   public BulkOperationsWithoutOutput(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_execute_one_MERGE_without_OUTPUT_When_BulkUpdateAsync_returns_the_row_count()
   {
      var entity = await ArrangeExistingEntityAsync();

      var affectedRows = 0;
      var statements = await ExecuteAndCaptureAsync(async () => affectedRows = await ActDbContext.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions()));

      affectedRows.Should().Be(1);
      ShouldContainOneMergeWithoutOutput(statements);
      statements.Select(GetStatementStart).Should().Equal("CREATE TABLE", "MERGE INTO");
   }

   [Fact]
   public async Task Should_execute_one_MERGE_without_OUTPUT_When_BulkInsertOrUpdateAsync_returns_the_row_count()
   {
      var entity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var affectedRows = 0;
      var statements = await ExecuteAndCaptureAsync(async () => affectedRows = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity, newEntity }, new SqlServerBulkInsertOrUpdateOptions()));

      affectedRows.Should().Be(2);
      ShouldContainOneMergeWithoutOutput(statements);
      statements.Select(GetStatementStart).Should().Equal("CREATE TABLE", "MERGE INTO");
   }

   private static void ShouldContainOneMergeWithoutOutput(IReadOnlyList<string> statements)
   {
      statements.Should().ContainSingle(statement => statement.Contains("MERGE INTO", StringComparison.Ordinal))
                .Which.Should().StartWith("MERGE INTO")
                .And.NotContain("OUTPUT")
                .And.NotContain("@MergeOutput")
                .And.NotContain("DECLARE");
      statements.Should().NotContain(statement => statement.StartsWith("SELECT", StringComparison.Ordinal));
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
