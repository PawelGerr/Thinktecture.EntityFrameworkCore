using System.Transactions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Thinktecture.EntityFrameworkCore.Storage;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqlServerBulkOperationExecutorTests;

public class SqlServerTransactionScopeTests : IntegrationTestsBase
{
   private static readonly Guid _idA = new("5A000000-0000-0000-0000-00000000000A");
   private static readonly Guid _idB = new("5A000000-0000-0000-0000-00000000000B");

   private SqlServerBulkOperationExecutor? _sut;

   private SqlServerBulkOperationExecutor SUT => _sut ??= ActDbContext.GetService<SqlServerBulkOperationExecutor>();

   public SqlServerTransactionScopeTests(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_commit_bulk_insert_and_upsert_When_transaction_scope_is_completed()
   {
      _ = SUT;
      _ = AssertDbContext;

      using (var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
      {
         var insertedRows = await SUT.BulkInsertAsync([CreateEntity(_idA, 1)], new SqlServerBulkInsertOptions());
         insertedRows.Should().Be(1);

         var upsertedRows = await SUT.BulkInsertOrUpdateAsync([CreateEntity(_idA, 2), CreateEntity(_idB, 3)], new SqlServerBulkInsertOrUpdateOptions());
         upsertedRows.Should().Be(2);

         (await ActDbContext.TestEntities.AsNoTracking().CountAsync()).Should().Be(2);

         scope.Complete();
      }

      var loadedEntities = await AssertDbContext.TestEntities.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
      loadedEntities.Select(e => (e.Id, e.Count)).Should().BeEquivalentTo([(_idA, 2), (_idB, 3)]);
   }

   [Fact]
   public async Task Should_roll_back_bulk_insert_When_transaction_scope_is_not_completed()
   {
      _ = SUT;
      _ = AssertDbContext;

      using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
      {
         var affectedRows = await SUT.BulkInsertAsync([CreateEntity(_idA, 1)], new SqlServerBulkInsertOptions());
         affectedRows.Should().Be(1);

         (await ActDbContext.TestEntities.AsNoTracking().CountAsync()).Should().Be(1);
      }

      (await AssertDbContext.TestEntities.AsNoTracking().CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_roll_back_upsert_When_transaction_scope_is_not_completed()
   {
      await RollBackUpsertAsync();
   }

   [Fact]
   public async Task Should_roll_back_upsert_When_transaction_scope_is_not_completed_and_nested_transaction_support_is_disabled()
   {
      var configure = Configure;
      Configure = optionsBuilder =>
                  {
                     configure?.Invoke(optionsBuilder);
                     optionsBuilder.AddNestedTransactionSupport(false);
                  };

      ActDbContext.GetService<IDbContextTransactionManager>().Should().NotBeOfType<NestedRelationalTransactionManager>();

      await RollBackUpsertAsync();
   }

   private async Task RollBackUpsertAsync()
   {
      ArrangeDbContext.Add(CreateEntity(_idA, 1));
      await ArrangeDbContext.SaveChangesAsync();

      _ = SUT;
      _ = AssertDbContext;

      using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
      {
         var affectedRows = await SUT.BulkInsertOrUpdateAsync([CreateEntity(_idA, 2), CreateEntity(_idB, 3)], new SqlServerBulkInsertOrUpdateOptions());
         affectedRows.Should().Be(2);

         var rowsInScope = await ActDbContext.TestEntities.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
         rowsInScope.Select(e => (e.Id, e.Count)).Should().BeEquivalentTo([(_idA, 2), (_idB, 3)]);
      }

      var loadedEntities = await AssertDbContext.TestEntities.AsNoTracking().ToListAsync();
      loadedEntities.Select(e => (e.Id, e.Count)).Should().BeEquivalentTo([(_idA, 1)]);
   }

   private static TestEntity CreateEntity(Guid id, int count)
   {
      return new TestEntity { Id = id, Count = count, RequiredName = "RequiredName" };
   }
}
