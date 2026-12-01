using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqlServerBulkOperationExecutorTests;

// ReSharper disable once InconsistentNaming
public class ChangeTracking : IntegrationTestsBase
{
   private SqlServerBulkOperationExecutor? _sut;

   private SqlServerBulkOperationExecutor SUT => _sut ??= ActDbContext.GetService<SqlServerBulkOperationExecutor>();

   public ChangeTracking(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_keep_entity_detached_When_shadow_values_are_set_through_Entry()
   {
      var testEntity = new TestEntityWithShadowProperties { Id = new Guid("6A000000-0000-0000-0000-000000000001"), Name = "Name" };
      ActDbContext.Entry(testEntity).Property("ShadowStringProperty").CurrentValue = "value";
      ActDbContext.Entry(testEntity).Property("ShadowIntProperty").CurrentValue = 42;
      ActDbContext.Entry(testEntity).State.Should().Be(EntityState.Detached);

      var affectedRows = await SUT.BulkInsertAsync([testEntity], new SqlServerBulkInsertOptions());

      affectedRows.Should().Be(1);
      ActDbContext.Entry(testEntity).State.Should().Be(EntityState.Detached);

      var loadedEntity = await AssertDbContext.TestEntitiesWithShadowProperties.SingleAsync();
      loadedEntity.Id.Should().Be(testEntity.Id);
      AssertDbContext.Entry(loadedEntity).Property("ShadowStringProperty").CurrentValue.Should().Be("value");
      AssertDbContext.Entry(loadedEntity).Property("ShadowIntProperty").CurrentValue.Should().Be(42);
   }

   [Fact]
   public async Task Should_write_NULL_shadow_values_When_entity_is_detached_and_values_are_not_set()
   {
      var testEntity = new TestEntityWithShadowProperties { Id = new Guid("6A000000-0000-0000-0000-000000000002"), Name = "Name" };

      var affectedRows = await SUT.BulkInsertAsync([testEntity], new SqlServerBulkInsertOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntitiesWithShadowProperties.SingleAsync();
      loadedEntity.Id.Should().Be(testEntity.Id);
      loadedEntity.Name.Should().Be("Name");
      AssertDbContext.Entry(loadedEntity).Property("ShadowStringProperty").CurrentValue.Should().BeNull();
      AssertDbContext.Entry(loadedEntity).Property("ShadowIntProperty").CurrentValue.Should().BeNull();
   }

   [Fact]
   public async Task Should_keep_owner_in_state_Added_When_owner_of_separate_owned_type_is_added_before_bulk_insert()
   {
      var testEntity = new TestEntity_Owns_SeparateOne
                       {
                          Id = new Guid("6A000000-0000-0000-0000-000000000003"),
                          SeparateEntity = new OwnedEntity
                                           {
                                              IntColumn = 42,
                                              StringColumn = "value"
                                           }
                       };
      ActDbContext.Add(testEntity);

      var affectedRows = await SUT.BulkInsertAsync([testEntity], new SqlServerBulkInsertOptions());

      affectedRows.Should().Be(2);
      ActDbContext.Entry(testEntity).State.Should().Be(EntityState.Added);

      (await ActDbContext.Awaiting(ctx => ctx.SaveChangesAsync())
                         .Should().ThrowAsync<DbUpdateException>())
         .WithInnerException<SqlException>().Which.Number.Should().Be(2627);

      var loadedEntities = await AssertDbContext.TestEntities_Own_SeparateOne.ToListAsync();
      loadedEntities.Should().HaveCount(1);
      loadedEntities[0].Id.Should().Be(testEntity.Id);
      loadedEntities[0].SeparateEntity.Should().BeEquivalentTo(new OwnedEntity { IntColumn = 42, StringColumn = "value" });
   }

   [Fact]
   public async Task Should_not_track_entities_When_entity_type_has_no_shadow_properties()
   {
      var entities = new List<TestEntity>
                     {
                        new() { Id = new Guid("6A000000-0000-0000-0000-000000000004"), Count = 1, RequiredName = "RequiredName" },
                        new() { Id = new Guid("6A000000-0000-0000-0000-000000000005"), Count = 1, RequiredName = "RequiredName" }
                     };

      (await SUT.BulkInsertAsync(entities, new SqlServerBulkInsertOptions())).Should().Be(2);
      ShouldNotTrack(entities);

      entities.ForEach(e => e.Count = 2);
      (await SUT.BulkUpdateAsync(entities, new SqlServerBulkUpdateOptions())).Should().Be(2);
      ShouldNotTrack(entities);

      entities.ForEach(e => e.Count = 3);
      (await SUT.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions())).Should().Be(2);
      ShouldNotTrack(entities);

      var loadedEntities = await AssertDbContext.TestEntities.AsNoTracking().ToListAsync();
      loadedEntities.Should().HaveCount(2);
      loadedEntities.Should().AllSatisfy(e => e.Count.Should().Be(3));
   }

   private void ShouldNotTrack(List<TestEntity> entities)
   {
      ActDbContext.ChangeTracker.Entries().Should().BeEmpty();
      entities.Should().AllSatisfy(e => ActDbContext.Entry(e).State.Should().Be(EntityState.Detached));
   }
}
