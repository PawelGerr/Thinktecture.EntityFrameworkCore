using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqlServerBulkOperationExecutorTests;

public class MergeOutput : IntegrationTestsBase
{
   private static readonly Guid _EXISTING_ID = new("79DA4171-C90B-4A5D-B0B5-D0A1E1BDF966");
   private static readonly Guid _NEW_ID = new("3DAEA618-B732-4BCA-A5A1-D1E075022DEC");

   public MergeOutput(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_return_inserted_and_deleted_values_with_the_action_of_each_row()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.RequiredName = "New";
      existingEntity.Count = 2;
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(
                      new[] { existingEntity, newEntity },
                      new SqlServerBulkInsertOrUpdateOptions(),
                      row => new { row.Inserted.Id, row.Inserted.Count, OldCount = row.Deleted.Count, OldNullableCount = row.Deleted.NullableCount, row.Action });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { Id = _EXISTING_ID, Count = 2, OldCount = 1, OldNullableCount = (int?)null, Action = SqlServerMergeAction.Update },
                                        // the deleted columns of an inserted row are NULL: a non-nullable property keeps its default value
                                        new { Id = _NEW_ID, Count = 3, OldCount = 0, OldNullableCount = (int?)null, Action = SqlServerMergeAction.Insert }
                                     });
   }

   [Fact]
   public async Task Should_request_only_the_columns_that_the_projection_reads()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted.Id);

      var mergeStatement = ExecutedCommands.Should().ContainSingle(command => command.Contains("MERGE INTO", StringComparison.Ordinal)).Subject;
      mergeStatement.Should().Contain("OUTPUT $action, inserted.[Id] INTO @MergeOutput ([Action], [i1]);")
                    .And.NotContain("deleted.")
                    .And.NotContain("inserted.[Count]");
   }

   [Fact]
   public async Task Should_return_the_whole_entity_including_converted_properties_and_fields()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3, ConvertibleClass = new ConvertibleClass(42), PropertyWithBackingField = 7 };
      entity.SetPrivateField(5);

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted);

      var inserted = result.Should().ContainSingle().Subject;
      inserted.Should().BeEquivalentTo(entity, options => options.Excluding(e => e.Parent).Excluding(e => e.Children));
      inserted.GetPrivateField().Should().Be(5);
   }

   [Fact]
   public async Task Should_return_rows_of_a_table_with_an_enabled_trigger()
   {
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"CREATE TRIGGER [{Schema}].[TR_TestEntities_MergeOutput] ON [{Schema}].[TestEntities] AFTER INSERT, UPDATE AS BEGIN SET NOCOUNT ON; END");

      try
      {
         var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

         var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted.Id);

         result.Should().Equal(_NEW_ID);
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TRIGGER [{Schema}].[TR_TestEntities_MergeOutput]");
      }
   }

   [Fact]
   public async Task Should_return_updated_rows_of_BulkUpdate()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 2;
      var missingEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Missing", Count = 9 };

      var result = await ActDbContext.BulkUpdateAsync(
                      new[] { existingEntity, missingEntity },
                      new SqlServerBulkUpdateOptions(),
                      row => new { row.Inserted.Id, row.Inserted.Count, OldCount = row.Deleted.Count, row.Action });

      result.Should().BeEquivalentTo(new[] { new { Id = _EXISTING_ID, Count = 2, OldCount = 1, Action = SqlServerMergeAction.Update } });
   }

   [Fact]
   public async Task Should_support_the_provider_independent_BulkOperationOutput_for_BulkInsertOrUpdate()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 2;
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      // The options are typed as the interface, so the overload of BulkOperationOutput<T> is selected.
      IBulkInsertOrUpdateOptions options = new SqlServerBulkInsertOrUpdateOptions();
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, options, row => new { row.Inserted.Id, row.Inserted.Count });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { Id = _EXISTING_ID, Count = 2 },
                                        new { Id = _NEW_ID, Count = 3 }
                                     });
   }

   [Fact]
   public async Task Should_support_the_provider_independent_BulkOperationOutput_for_BulkUpdate()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 2;
      var missingEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Missing", Count = 9 };

      IBulkUpdateOptions options = new SqlServerBulkUpdateOptions();
      var result = await ActDbContext.BulkUpdateAsync(new[] { existingEntity, missingEntity }, options, row => row.Inserted);

      result.Should().ContainSingle().Which.Should().BeEquivalentTo(existingEntity, o => o.Excluding(e => e.Parent).Excluding(e => e.Children));
   }

   [Fact]
   public async Task Should_throw_if_the_provider_independent_projection_uses_the_output_row_as_a_whole()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };
      IBulkInsertOrUpdateOptions options = new SqlServerBulkInsertOrUpdateOptions();

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row))
                        .Should().ThrowAsync<NotSupportedException>()
                        .WithMessage("The projection must read the properties of the 'Inserted' member*");
   }

   [Fact]
   public async Task Should_return_an_empty_list_if_entities_is_empty()
   {
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new List<TestEntity>(), new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted.Id);

      result.Should().BeEmpty();
   }

   [Fact]
   public async Task Should_use_the_table_name_of_the_table_name_provider()
   {
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"SELECT TOP 0 * INTO [{Schema}].[TestEntities_MergeOutput] FROM [{Schema}].[TestEntities]");

      try
      {
         var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };
         var options = new SqlServerBulkInsertOrUpdateOptions { TableNameProvider = IBulkOperationTableNameProvider.ForRootEntity("TestEntities_MergeOutput", Schema) };

         var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row.Inserted.Id);

         result.Should().Equal(_NEW_ID);
         (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE [{Schema}].[TestEntities_MergeOutput]");
      }
   }

   [Fact]
   public async Task Should_throw_if_the_projection_reads_a_navigation()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted.Parent))
                        .Should().ThrowAsync<NotSupportedException>()
                        .WithMessage("'Parent' is not a scalar property*");
   }
}
