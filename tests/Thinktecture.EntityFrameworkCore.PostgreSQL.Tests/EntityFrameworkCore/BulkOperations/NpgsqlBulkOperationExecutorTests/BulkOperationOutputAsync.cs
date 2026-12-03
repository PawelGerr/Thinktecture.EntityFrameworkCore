using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.NpgsqlBulkOperationExecutorTests;

public class BulkOperationOutputAsync : IntegrationTestsBase
{
   private static readonly Guid _EXISTING_ID = new("79DA4171-C90B-4A5D-B0B5-D0A1E1BDF966");
   private static readonly Guid _NEW_ID = new("3DAEA618-B732-4BCA-A5A1-D1E075022DEC");

   public BulkOperationOutputAsync(ITestOutputHelper testOutputHelper, NpgsqlFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Fact]
   public async Task BulkInsertOrUpdate_should_return_the_inserted_and_the_updated_rows()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.RequiredName = "New";
      existingEntity.Count = 2;
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity },
                                                              new NpgsqlBulkInsertOrUpdateOptions(),
                                                              row => new { row.Inserted.Id, row.Inserted.RequiredName, row.Inserted.Count });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { Id = _EXISTING_ID, RequiredName = "New", Count = 2 },
                                        new { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 }
                                     });
   }

   [Fact]
   public async Task BulkInsertOrUpdate_should_return_the_whole_entity_including_converted_properties_and_fields()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3, ConvertibleClass = new ConvertibleClass(42), PropertyWithBackingField = 7 };
      entity.SetPrivateField(5);

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.Inserted);

      var inserted = result.Should().ContainSingle().Subject;
      inserted.Should().BeEquivalentTo(entity, options => options.Excluding(e => e.Parent).Excluding(e => e.Children));
      inserted.GetPrivateField().Should().Be(5);
   }

   [Fact]
   public async Task BulkInsertOrUpdate_should_request_only_the_columns_that_the_projection_reads()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.Inserted.Count);

      result.Should().Equal(3);

      ExecutedCommands.Should().Contain(command => command.Contains("RETURNING \"Count\"", StringComparison.Ordinal))
                      .And.NotContain(command => command.Contains("RETURNING \"Id\"", StringComparison.Ordinal));
   }

   [Fact]
   public async Task BulkInsertOrUpdate_should_return_an_empty_list_if_entities_is_empty()
   {
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new List<TestEntity>(), new NpgsqlBulkInsertOrUpdateOptions(), row => row.Inserted.Id);

      result.Should().BeEmpty();
   }

   [Fact]
   public async Task BulkUpdate_should_return_the_updated_rows_only()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 2;
      var missingEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Missing", Count = 9 };

      var result = await ActDbContext.BulkUpdateAsync(new[] { existingEntity, missingEntity },
                                                      new NpgsqlBulkUpdateOptions(),
                                                      row => new { row.Inserted.Id, row.Inserted.Count });

      result.Should().BeEquivalentTo(new[] { new { Id = _EXISTING_ID, Count = 2 } });
   }

   [Fact]
   public async Task Should_throw_if_the_projection_reads_a_navigation()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.Inserted.Parent))
                        .Should().ThrowAsync<NotSupportedException>()
                        .WithMessage("'Parent' is not a scalar property*");
   }
}