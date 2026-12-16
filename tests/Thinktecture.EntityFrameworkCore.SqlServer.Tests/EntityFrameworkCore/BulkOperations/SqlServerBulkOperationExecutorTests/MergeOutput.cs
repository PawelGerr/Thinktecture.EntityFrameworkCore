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
      mergeStatement.Should().Contain("OUTPUT $action, inserted.[Id];")
                    .And.NotContain("DECLARE @MergeOutput")
                    .And.NotContain(" INTO @MergeOutput")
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
      ConfigureModel = modelBuilder => modelBuilder.Entity<TestEntity>().ToTable(table => table.HasTrigger("TR_TestEntities_MergeOutput"));
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"CREATE TRIGGER [{Schema}].[TR_TestEntities_MergeOutput] ON [{Schema}].[TestEntities] AFTER INSERT, UPDATE AS BEGIN SET NOCOUNT ON; END");

      try
      {
         var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

         var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted.Id);

         result.Should().Equal(_NEW_ID);
         ExecutedCommands.Should().Contain(command => command.Contains("OUTPUT $action, inserted.[Id] INTO @MergeOutput ([Action], [i1]);", StringComparison.Ordinal));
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
   public async Task Should_return_the_input_row_number_of_BulkInsertOrUpdate()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };
      existingEntity.Count = 2;

      var result = await ActDbContext.BulkInsertOrUpdateAsync(
                      new[] { newEntity, existingEntity },
                      new SqlServerBulkInsertOrUpdateOptions(),
                      row => new { row.RowNumber, row.Inserted.Id });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, Id = _NEW_ID },
                                        new { RowNumber = 1, Id = _EXISTING_ID }
                                     });
   }

   [Fact]
   public async Task Should_return_the_input_row_number_of_BulkUpdate()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var missingEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Missing", Count = 9 };
      existingEntity.Count = 2;
      var options = new SqlServerBulkUpdateOptions();
      options.TempTableOptions.RowNumberColumnName = "__InputOrdinal";

      var result = await ActDbContext.BulkUpdateAsync(
                      new[] { missingEntity, existingEntity },
                      options,
                      row => row.RowNumber);

      result.Should().Equal(1);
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

   [Fact]
   public async Task Should_return_the_concrete_types_of_a_TPH_hierarchy_with_a_concrete_base_type()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted);

      result.Should().BeEquivalentTo(shapes.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      result.Select(shape => shape.GetType()).Should().BeEquivalentTo(shapes.Select(shape => shape.GetType()));
   }

   [Fact]
   public async Task Should_return_the_stored_type_if_it_differs_from_the_type_of_the_input()
   {
      ArrangeDbContext.AddRange(TphTestData.CreateShapes());
      await ArrangeDbContext.SaveChangesAsync();

      // The row is a circle. The input is a plain shape that only renames it, so the stored discriminator is kept.
      var input = new Shape { Id = TphTestData.C1Id, Name = "renamed" };
      var options = new SqlServerBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(shape => shape.Name) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { input }, options, row => row.Inserted);

      var circle = result.Should().ContainSingle().Which.Should().BeOfType<Circle>().Subject;
      circle.Name.Should().Be("renamed");
      circle.Radius.Should().Be(3);
      circle.Color.Should().Be("red");
   }

   [Fact]
   public async Task Should_return_the_properties_of_an_abstract_TPH_base_type()
   {
      var documents = new List<Document>
                      {
                         new Invoice { Id = new Guid("5A0B1C2D-0031-4000-8000-000000000001"), Kind = 1, Title = "invoice", Total = 5 },
                         new Report { Id = new Guid("5A0B1C2D-0031-4000-8000-000000000002"), Kind = 2, Title = "report", Pages = 3 }
                      };

      var ids = await ActDbContext.BulkInsertOrUpdateAsync(documents, new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted.Id);

      ids.Should().BeEquivalentTo(documents.Select(document => document.Id));

      var whole = await ActDbContext.BulkInsertOrUpdateAsync(documents, new SqlServerBulkInsertOrUpdateOptions(), row => row.Inserted);

      whole.Should().BeEquivalentTo(documents.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      whole.Select(document => document.GetType()).Should().BeEquivalentTo(new[] { typeof(Invoice), typeof(Report) });
   }

   [Fact]
   public async Task Should_throw_if_the_projection_reads_a_navigation_besides_the_whole_entity()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => new { Entity = row.Inserted, row.Inserted.Parent }))
                        .Should().ThrowAsync<NotSupportedException>()
                        .WithMessage("'Parent' is not a scalar property*");
   }
   [Fact]
   public async Task Should_reset_properties_to_null_if_the_database_returns_NULL()
   {
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      // TestEntity initializes RequiredName with an empty string. The deleted columns of an inserted row are NULL.
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { newEntity },
                                                              new SqlServerBulkInsertOrUpdateOptions(),
                                                              row => new { OldRequiredName = row.Deleted.RequiredName, OldCount = row.Deleted.Count });

      result.Should().ContainSingle().Which.Should().Be(new { OldRequiredName = (string?)null, OldCount = 0 });
   }

   [Fact]
   public async Task Should_throw_if_the_projection_reads_a_navigation_of_the_deleted_row_besides_the_whole_entity()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => new { Entity = row.Deleted, row.Deleted.Parent }))
                        .Should().ThrowAsync<NotSupportedException>()
                        .WithMessage("'Parent' is not a scalar property*");
   }
}
