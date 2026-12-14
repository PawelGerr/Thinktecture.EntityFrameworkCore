using Microsoft.Data.SqlClient;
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
   public async Task Should_return_the_new_and_the_old_values_with_the_action_of_each_row()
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
                      row => new { row.New.Id, row.New.Count, OldCount = row.Old == null ? (int?)null : row.Old.Count, row.Action });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { Id = _EXISTING_ID, Count = 2, OldCount = (int?)1, Action = SqlServerMergeAction.Update },
                                        new { Id = _NEW_ID, Count = 3, OldCount = (int?)null, Action = SqlServerMergeAction.Insert }
                                     });
   }

   [Fact]
   public async Task Should_request_only_the_columns_that_the_projection_reads()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      var mergeStatement = ExecutedCommands.Should().ContainSingle(command => command.Contains("MERGE INTO", StringComparison.Ordinal)).Subject;
      mergeStatement.Should().Contain("OUTPUT $action, inserted.[Id];")
                    .And.NotContain("deleted.")
                    .And.NotContain("inserted.[Count]");
   }

   [Fact]
   public async Task Should_return_the_whole_entity_including_converted_properties_and_fields()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3, ConvertibleClass = new ConvertibleClass(42), PropertyWithBackingField = 7 };
      entity.SetPrivateField(5);

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New);

      var inserted = result.Should().ContainSingle().Subject;
      inserted.Should().BeEquivalentTo(entity, options => options.Excluding(e => e.Parent).Excluding(e => e.Children));
      inserted.GetPrivateField().Should().Be(5);
   }

   [Fact]
   public async Task Should_return_rows_of_a_table_with_an_enabled_trigger()
   {
      ConfigureTrigger<TestEntity>();

      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"CREATE TRIGGER [{Schema}].[TR_TestEntities_MergeOutput] ON [{Schema}].[TestEntities] AFTER INSERT, UPDATE AS BEGIN SET NOCOUNT ON; END");

      try
      {
         var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

         var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

         result.Should().Equal(_NEW_ID);
         GetMergeStatement().Should().Contain("OUTPUT $action, inserted.[Id] INTO @MergeOutput ([Action], [i1]);");
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TRIGGER [{Schema}].[TR_TestEntities_MergeOutput]");
      }
   }

   [Fact]
   public async Task Should_throw_error_334_When_the_table_has_a_trigger_that_the_model_does_not_declare()
   {
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"CREATE TRIGGER [{Schema}].[TR_TestEntities_MergeOutput] ON [{Schema}].[TestEntities] AFTER INSERT, UPDATE AS BEGIN SET NOCOUNT ON; END");

      try
      {
         var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

         (await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id))
                            .Should().ThrowAsync<SqlException>())
            .Which.Number.Should().Be(334);

         (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TRIGGER [{Schema}].[TR_TestEntities_MergeOutput]");
      }
   }

   [Fact]
   public async Task Should_write_OUTPUT_without_a_table_variable_When_the_model_declares_no_trigger()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      result.Should().Equal(_NEW_ID);
      GetMergeStatement().Should().Contain("OUTPUT $action, inserted.[Id];")
                         .And.NotContain("@MergeOutput");
   }

   [Fact]
   public async Task Should_write_OUTPUT_INTO_a_table_variable_When_the_model_declares_a_trigger()
   {
      ConfigureTrigger<TestEntity>();

      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      result.Should().Equal(_NEW_ID);
      GetMergeStatement().Should().Contain("DECLARE @MergeOutput TABLE (")
                         .And.Contain("OUTPUT $action, inserted.[Id] INTO @MergeOutput ([Action], [i1]);")
                         .And.Contain("SELECT [Action], [i1] FROM @MergeOutput;");
   }

   [Fact]
   public async Task Should_write_OUTPUT_INTO_a_table_variable_When_the_model_disables_the_OUTPUT_clause()
   {
      ConfigureModel = builder => builder.Entity<TestEntity>().ToTable(table => table.UseSqlOutputClause(false));

      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      result.Should().Equal(_NEW_ID);
      GetMergeStatement().Should().Contain("DECLARE @MergeOutput TABLE (")
                         .And.Contain("OUTPUT $action, inserted.[Id] INTO @MergeOutput ([Action], [i1]);")
                         .And.Contain("SELECT [Action], [i1] FROM @MergeOutput;");
   }

   [Fact]
   public async Task Should_write_OUTPUT_INTO_When_the_trigger_is_declared_on_the_root_of_a_TPH_hierarchy()
   {
      ConfigureTrigger<Shape>();

      var circle = new Circle { Id = TphTestData.C1Id, Name = "c1", Radius = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { circle }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      result.Should().Equal(TphTestData.C1Id);
      GetMergeStatement().Should().Contain("INTO @MergeOutput");
   }

   [Fact]
   public async Task Should_write_OUTPUT_INTO_When_the_trigger_is_declared_on_a_derived_type_of_a_TPH_hierarchy()
   {
      ConfigureTrigger<Circle>();

      var shape = new Shape { Id = TphTestData.C1Id, Name = "s1" };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { shape }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      result.Should().Equal(TphTestData.C1Id);
      GetMergeStatement().Should().Contain("INTO @MergeOutput");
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
                      row => new { row.New.Id, row.New.Count, OldCount = row.Old!.Count, HasOld = row.Old != null, row.Action });

      result.Should().BeEquivalentTo(new[] { new { Id = _EXISTING_ID, Count = 2, OldCount = 1, HasOld = true, Action = SqlServerMergeAction.Update } });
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
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, options, row => new { row.New.Id, row.New.Count });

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
      var result = await ActDbContext.BulkUpdateAsync(new[] { existingEntity, missingEntity }, options, row => row.New);

      result.Should().ContainSingle().Which.Should().BeEquivalentTo(existingEntity, o => o.Excluding(e => e.Parent).Excluding(e => e.Children));
   }

   [Fact]
   public async Task Should_pass_a_plain_BulkOperationOutput_When_the_provider_independent_projection_uses_the_row()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };
      IBulkInsertOrUpdateOptions options = new SqlServerBulkInsertOrUpdateOptions();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row);

      var row = result.Should().ContainSingle().Subject;
      row.GetType().Should().Be(typeof(BulkOperationOutput<TestEntity>));
      row.New.Should().BeEquivalentTo(entity, o => o.Excluding(e => e.Parent).Excluding(e => e.Children));
      GetMergeStatement().Should().NotContain("$action");
   }

   [Fact]
   public async Task Should_throw_ArgumentNullException_at_await_When_the_context_is_null()
   {
      var entities = new[] { new TestEntity { Id = _NEW_ID, RequiredName = "Name" } };

      // The exception is part of the returned task, like in the provider-independent extensions.
      var update = ((DbContext)null!).BulkUpdateAsync(entities, new SqlServerBulkUpdateOptions(), row => row.New.Id);
      var upsert = ((DbContext)null!).BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      (await update.Awaiting(task => task).Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("ctx");
      (await upsert.Awaiting(task => task).Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("ctx");
   }

   [Fact]
   public async Task Should_return_an_empty_list_When_entities_is_empty()
   {
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new List<TestEntity>(), new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      result.Should().BeEmpty();
   }

   [Fact]
   public async Task Should_use_the_table_name_of_the_table_name_provider()
   {
      var tableName = $"TestEntities_MergeOutput_{Guid.NewGuid():N}";
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"SELECT TOP 0 * INTO [{Schema}].[{tableName}] FROM [{Schema}].[TestEntities]");

      try
      {
         var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };
         var options = new SqlServerBulkInsertOrUpdateOptions { TableNameProvider = IBulkOperationTableNameProvider.ForRootEntity(tableName, Schema) };

         var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row.New.Id);

         result.Should().Equal(_NEW_ID);
         (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE [{Schema}].[{tableName}]");
      }
   }

   [Fact]
   public async Task Should_read_the_setting_of_the_model_table_When_the_TableNameProvider_redirects_the_target()
   {
      ConfigureTrigger<TestEntity>();

      var tableName = $"TestEntities_MergeOutput_{Guid.NewGuid():N}";
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"SELECT TOP 0 * INTO [{Schema}].[{tableName}] FROM [{Schema}].[TestEntities]");

      try
      {
         var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };
         var options = new SqlServerBulkInsertOrUpdateOptions { TableNameProvider = IBulkOperationTableNameProvider.ForRootEntity(tableName, Schema) };

         var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row.New.Id);

         result.Should().Equal(_NEW_ID);
         GetMergeStatement().Should().Contain("INTO @MergeOutput");
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE [{Schema}].[{tableName}]");
      }
   }

   [Fact]
   public async Task Should_throw_When_the_projection_reads_a_navigation()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };
      // Creating the context can execute statements, so the statements are counted afterwards.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Parent))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("'Parent' is not a scalar property*");

      // The projection is validated before the first statement.
      ExecutedCommands.Should().HaveCount(commandCount);
   }

   [Fact]
   public async Task Should_throw_in_BulkUpdate_When_the_projection_reads_a_navigation()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };
      // Creating the context can execute statements, so the statements are counted afterwards.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ctx.Awaiting(c => c.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions(), row => row.New.Parent))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("'Parent' is not a scalar property*");

      // The projection is validated before the first statement.
      ExecutedCommands.Should().HaveCount(commandCount);
   }

   [Fact]
   public async Task Should_return_only_the_inserted_rows_When_no_column_is_left_to_update()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };
      var options = new SqlServerBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Id) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, options, row => row.New.Id);

      result.Should().Equal(_NEW_ID);
      GetMergeStatement().Should().NotContain("WHEN MATCHED").And.Contain("WHEN NOT MATCHED");
   }

   [Fact]
   public async Task Should_return_the_concrete_types_of_a_TPH_hierarchy_with_a_concrete_base_type()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new SqlServerBulkInsertOrUpdateOptions(), row => row.New);

      result.Should().BeEquivalentTo(shapes.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      result.Select(shape => shape.GetType()).Should().BeEquivalentTo(shapes.Select(shape => shape.GetType()));
   }

   [Fact]
   public async Task Should_return_the_stored_type_When_it_differs_from_the_type_of_the_input()
   {
      ArrangeDbContext.AddRange(TphTestData.CreateShapes());
      await ArrangeDbContext.SaveChangesAsync();

      // The row is a circle. The input is a plain shape that only renames it, so the stored discriminator is kept.
      var input = new Shape { Id = TphTestData.C1Id, Name = "renamed" };
      var options = new SqlServerBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(shape => shape.Name) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { input }, options, row => row.New);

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

      var ids = await ActDbContext.BulkInsertOrUpdateAsync(documents, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      ids.Should().BeEquivalentTo(documents.Select(document => document.Id));

      var whole = await ActDbContext.BulkInsertOrUpdateAsync(documents, new SqlServerBulkInsertOrUpdateOptions(), row => row.New);

      whole.Should().BeEquivalentTo(documents.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      whole.Select(document => document.GetType()).Should().BeEquivalentTo(new[] { typeof(Invoice), typeof(Report) });
   }

   [Fact]
   public async Task Should_throw_When_the_projection_reads_a_navigation_besides_the_whole_entity()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };
      // Creating the context can execute statements, so the statements are counted afterwards.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => new { Entity = row.New, row.New.Parent }))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("'Parent' is not a scalar property*");

      // The projection is validated before the first statement.
      ExecutedCommands.Should().HaveCount(commandCount);
   }

   [Fact]
   public async Task Should_return_null_for_Old_When_the_row_was_inserted()
   {
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { newEntity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.Old == null);

      result.Should().Equal(true);
      GetMergeStatement().Should().Contain("OUTPUT $action;")
                         .And.NotContain("deleted.");
   }

   [Fact]
   public async Task Should_return_an_Old_entity_When_the_projection_only_checks_Old_for_null_and_the_row_was_updated()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 2;

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.Old == null);

      result.Should().Equal(false);
      GetMergeStatement().Should().Contain("OUTPUT $action;")
                         .And.NotContain("deleted.");
   }

   [Fact]
   public async Task Should_throw_When_the_projection_reads_a_navigation_of_the_deleted_row_besides_the_whole_entity()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };
      // Creating the context can execute statements, so the statements are counted afterwards.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => new { Entity = row.Old, row.Old!.Parent }))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("'Parent' is not a scalar property*");

      // The projection is validated before the first statement.
      ExecutedCommands.Should().HaveCount(commandCount);
   }

   [Fact]
   public async Task Should_return_null_for_Old_When_T_is_abstract_and_the_row_was_inserted()
   {
      var documents = new List<Document> { new Invoice { Id = new Guid("5A0B1C2D-0032-4000-8000-000000000001"), Kind = 1, Title = "invoice", Total = 5 } };

      // The deleted columns of an inserted row are NULL, also the discriminator, so reading them would fail for an abstract type.
      var result = await ActDbContext.BulkInsertOrUpdateAsync(documents, new SqlServerBulkInsertOrUpdateOptions(), row => row.Old);

      result.Should().ContainSingle().Which.Should().BeNull();
   }

   [Fact]
   public async Task Should_return_the_whole_Old_entity_When_the_row_was_updated()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, Name = "Name", RequiredName = "Old", Count = 1, NullableCount = 4 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var changedEntity = new TestEntity { Id = _EXISTING_ID, Name = "Changed", RequiredName = "New", Count = 2 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { changedEntity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.Old);

      result.Should().ContainSingle().Which.Should().BeEquivalentTo(existingEntity, o => o.Excluding(e => e.Parent).Excluding(e => e.Children));
   }

   [Fact]
   public async Task Should_load_New_and_Old_When_the_projection_passes_the_row_to_a_method()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 2;
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, new SqlServerBulkInsertOrUpdateOptions(), row => Describe(row));

      result.Should().BeEquivalentTo(new[]
                                     {
                                        (_EXISTING_ID, (int?)1, SqlServerMergeAction.Update),
                                        (_NEW_ID, (int?)null, SqlServerMergeAction.Insert)
                                     });
      GetMergeStatement().Should().Contain("inserted.[Count]")
                         .And.Contain("deleted.[Count]");
   }

   [Fact]
   public async Task Should_return_a_result_per_row_When_the_projection_reads_no_member()
   {
      var entities = new[]
                     {
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "First" },
                        new TestEntity { Id = _NEW_ID, RequiredName = "Second" }
                     };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions(), _ => 1);

      result.Should().Equal(1, 1);

      var newEntities = new[]
                        {
                           new TestEntity { Id = new Guid("0C6F1E52-7D3A-4B8E-9F21-6A4D2C8B1E01"), RequiredName = "Third" },
                           new TestEntity { Id = new Guid("0C6F1E52-7D3A-4B8E-9F21-6A4D2C8B1E02"), RequiredName = "Fourth" }
                        };
      IBulkInsertOrUpdateOptions options = new SqlServerBulkInsertOrUpdateOptions();
      var providerIndependentResult = await ActDbContext.BulkInsertOrUpdateAsync(newEntities, options, _ => 1);

      providerIndependentResult.Should().Equal(1, 1);
   }

   [Fact]
   public async Task Should_load_all_columns_When_the_provider_independent_projection_passes_the_row_to_a_method()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3 };
      IBulkInsertOrUpdateOptions options = new SqlServerBulkInsertOrUpdateOptions();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options, row => Describe(row));

      result.Should().ContainSingle().Which.Should().BeEquivalentTo(entity, o => o.Excluding(e => e.Parent).Excluding(e => e.Children));
      GetMergeStatement().Should().Contain("inserted.[RequiredName]")
                         .And.NotContain("deleted.");
   }

   [Fact]
   public async Task Should_declare_the_collation_of_the_column_in_the_table_variable()
   {
      ConfigureModel = builder => builder.Entity<TestEntityWithCollation>()
                                         .ToTable(table => table.HasTrigger("TR_MergeOutput"))
                                         .Property(e => e.ColumnWithCollation).HasColumnType("varchar(20)");

      var tableName = $"TestEntityWithCollation_{Guid.NewGuid():N}";
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"CREATE TABLE [{Schema}].[{tableName}] ([Id] uniqueidentifier NOT NULL PRIMARY KEY, [ColumnWithoutCollation] nvarchar(max) NOT NULL, [ColumnWithCollation] varchar(20) COLLATE Japanese_CI_AS NOT NULL)");

      try
      {
         var options = new SqlServerBulkInsertOrUpdateOptions { TableNameProvider = IBulkOperationTableNameProvider.ForRootEntity(tableName, Schema) };

         var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { new TestEntityWithCollation(_NEW_ID, "x", "日本語") }, options, row => row.New.ColumnWithCollation);

         result.Should().Equal("日本語");
         GetMergeStatement().Should().Contain("varchar(20) COLLATE Japanese_CI_AS NULL");
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE [{Schema}].[{tableName}]");
      }
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_return_the_rowversion_When_the_entity_has_a_rowversion_column(bool declareTrigger)
   {
      if (declareTrigger)
         ConfigureTrigger<TestEntityWithRowVersion>();

      var entity = new TestEntityWithRowVersion { Id = _NEW_ID, Name = "Name" };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.RowVersion);

      var rowVersion = result.Should().ContainSingle().Subject;
      rowVersion.Should().NotBe(0);
      (await AssertDbContext.TestEntitiesWithRowVersion.SingleAsync()).RowVersion.Should().Be(rowVersion);

      // Only a column of the table variable needs the conversion.
      if (declareTrigger)
      {
         GetMergeStatement().Should().Contain("binary(8)");
      }
      else
      {
         GetMergeStatement().Should().NotContain("binary(8)");
      }
   }

   [Fact]
   public async Task Should_return_the_generated_identity_When_rows_are_inserted()
   {
      // The staging table keeps the value 0 of both entities, and no row of the target table has the id 0.
      var entities = new[]
                     {
                        new TestEntityWithAutoIncrement { Name = "a" },
                        new TestEntityWithAutoIncrement { Name = "b" }
                     };
      var options = new SqlServerBulkInsertOrUpdateOptions
                    {
                       PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Name),
                       PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Name)
                    };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.New.Id, row.New.Name });

      result.Should().HaveCount(2);
      result.Select(row => row.Id).Should().OnlyHaveUniqueItems().And.OnlyContain(id => id > 0);
      var rows = await AssertDbContext.TestEntitiesWithAutoIncrement.ToListAsync();
      result.Should().BeEquivalentTo(rows.Select(row => new { row.Id, row.Name }));
   }

   [Fact]
   public async Task Should_return_the_rows_When_BulkUpdate_matches_an_identity_key()
   {
      var first = new TestEntityWithAutoIncrement { Name = "a" };
      var second = new TestEntityWithAutoIncrement { Name = "b" };
      ArrangeDbContext.AddRange(first, second);
      await ArrangeDbContext.SaveChangesAsync();

      first.Name = "a2";
      second.Name = "b2";
      var options = new SqlServerBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Name) };

      // The staging temp table keeps the identity values (SqlServerBulkUpdateOptions.GetTempTableBulkInsertOptions).
      var result = await ActDbContext.BulkUpdateAsync(new[] { first, second }, options, row => new { row.New.Id, row.New.Name });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { first.Id, Name = (string?)"a2" },
                                        new { second.Id, Name = (string?)"b2" }
                                     });
   }

   [Fact]
   public async Task Should_return_the_concrete_types_When_BulkUpdate_updates_a_TPH_hierarchy()
   {
      ArrangeDbContext.AddRange(TphTestData.CreateShapes());
      await ArrangeDbContext.SaveChangesAsync();

      var shapes = TphTestData.CreateShapes();
      shapes.ForEach(shape => shape.Name += "_renamed");

      var result = await ActDbContext.BulkUpdateAsync(shapes, new SqlServerBulkUpdateOptions(), row => row.New);

      result.Should().BeEquivalentTo(shapes.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      result.Select(shape => shape.GetType()).Should().BeEquivalentTo(shapes.Select(shape => shape.GetType()));
   }

   [Fact]
   public async Task Should_return_the_derived_value_When_the_projection_casts_New_to_a_derived_type()
   {
      var shapes = new List<Shape>
                   {
                      new Circle { Id = TphTestData.C1Id, Name = "c1", Radius = 3, Color = "red" },
                      new Circle { Id = TphTestData.C2Id, Name = "c2", Radius = 7 }
                   };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new SqlServerBulkInsertOrUpdateOptions(), row => ((Circle)row.New).Radius);

      result.Should().BeEquivalentTo([3, 7]);
      // The cast uses the whole entity, so the discriminator decides the type.
      GetOutputClause().Should().Contain("[Discriminator]")
                       .And.Contain("inserted.[Radius]");
   }

   [Fact]
   public async Task Should_not_request_the_discriminator_When_the_projection_reads_members_of_a_TPH_type()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Name);

      result.Should().BeEquivalentTo(shapes.Select(shape => shape.Name));
      GetOutputClause().Should().NotContain("[Discriminator]");
   }

   [Fact]
   public async Task Should_return_T_When_the_stored_row_has_a_sibling_type()
   {
      ArrangeDbContext.Add(new Circle { Id = TphTestData.C1Id, Name = "c1", Radius = 3, Color = "red" });
      await ArrangeDbContext.SaveChangesAsync();

      var input = new Rectangle { Id = TphTestData.C1Id, Name = "renamed" };
      var options = new SqlServerBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Rectangle>(rectangle => rectangle.Name) };

      var result = await ActDbContext.BulkUpdateAsync(new[] { input }, options, row => row.New);

      var rectangle = result.Should().ContainSingle().Subject;
      rectangle.GetType().Should().Be(typeof(Rectangle));
      rectangle.Name.Should().Be("renamed");
   }

   [Fact]
   public async Task Should_throw_after_the_write_When_the_discriminator_is_unknown_and_T_is_abstract()
   {
      var id = new Guid("5A0B1C2D-0033-4000-8000-000000000001");
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"INSERT INTO [{Schema}].[Documents] ([Id], [Kind], [Title], [Total], [Pages]) VALUES ('{id}', 99, 'old', NULL, NULL)");

      var documents = new List<Document> { new Invoice { Id = id, Kind = 1, Title = "new", Total = 5 } };

      await ActDbContext.Awaiting(ctx => ctx.BulkUpdateAsync(documents, new SqlServerBulkUpdateOptions(), row => row.New))
                        .Should().ThrowAsync<InvalidOperationException>()
                        .WithMessage("*is abstract*");

      // The row has an unknown discriminator, so it is read with a scalar query.
      var title = await AssertDbContext.Database.SqlQueryRaw<string>($"SELECT [Title] AS [Value] FROM [{Schema}].[Documents]").SingleAsync();
      title.Should().Be("new");
   }

   [Fact]
   public async Task Should_use_the_transaction_of_the_caller_When_output_is_requested()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await using var transaction = await ActDbContext.Database.BeginTransactionAsync();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      await transaction.RollbackAsync();

      result.Should().Equal(_NEW_ID);
      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_keep_the_written_rows_When_the_projection_throws(bool declareTrigger)
   {
      if (declareTrigger)
         ConfigureTrigger<TestEntity>();

      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => Throw(row.New.Id)))
                        .Should().ThrowAsync<InvalidOperationException>()
                        .WithMessage("projection");

      (await AssertDbContext.TestEntities.SingleAsync()).Id.Should().Be(_NEW_ID);
   }

   [Fact]
   public async Task Should_keep_the_written_rows_When_the_projection_throws_on_the_first_row_of_a_large_batch()
   {
      // The result has about 20 MB and does not fit into the network buffers, so the MERGE is still running when the projection throws.
      var name = new string('x', 1_000);
      var entities = Enumerable.Range(0, 10_000).Select(_ => new TestEntity { Id = Guid.NewGuid(), Name = name, RequiredName = "Name" }).ToList();

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions(), row => Throw(row.New.Name)))
                        .Should().ThrowAsync<InvalidOperationException>()
                        .WithMessage("projection");

      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(10_000);
   }

   [Fact]
   public async Task Should_throw_and_write_no_row_When_the_last_row_of_a_large_batch_violates_a_constraint()
   {
      // The result has about 20 MB and does not fit into the network buffers, so the MERGE is still running while the client reads the first rows.
      // The ids rise in the sort order of SQL Server, so the two entities with the same id are the last rows.
      // The table has no second index and no foreign key. With the table of TestEntity, SQL Server raises the error before it returns the first row.
      var name = new string('x', 1_000);
      var entities = Enumerable.Range(0, 10_000).Select(index => new TestEntityWithDifferentColumnNames { Id = CreateAscendingId(Math.Min(index, 9_998)), Name = name }).ToList();
      HashSet<Guid> readIds = [];

      (await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions(), row => new { IsFirstRead = readIds.Add(row.New.Id), row.New.Name }))
                         .Should().ThrowAsync<SqlException>())
         .Which.Number.Should().Be(2627);

      // With a table variable, or with a result that SQL Server returns only after the write, no row is read before the error.
      readIds.Should().NotBeEmpty();
      (await AssertDbContext.Set<TestEntityWithDifferentColumnNames>().CountAsync()).Should().Be(0);
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_throw_error_8672_When_two_input_entities_match_the_same_row(bool declareTrigger)
   {
      if (declareTrigger)
         ConfigureTrigger<TestEntity>();

      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "First", Count = 2 },
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "Second", Count = 3 }
                     };

      (await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id))
                         .Should().ThrowAsync<SqlException>())
         .Which.Number.Should().Be(8672);

      var row = await AssertDbContext.TestEntities.SingleAsync();
      row.RequiredName.Should().Be("Old");
      row.Count.Should().Be(1);
   }

   [Fact]
   public async Task Should_return_the_values_When_column_names_differ_from_property_names()
   {
      var entity = new TestEntityWithDifferentColumnNames { Id = _NEW_ID, Name = "Name", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New);

      result.Should().ContainSingle().Which.Should().BeEquivalentTo(entity);
   }

   [Fact]
   public async Task Should_return_the_position_of_the_input_entity_When_BulkInsertOrUpdate_is_used()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(
                      new[] { entities[1], entities[0] },
                      new SqlServerBulkInsertOrUpdateOptions(),
                      row => new { row.RowNumber, row.New.Id, row.Action });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, Id = _NEW_ID, Action = SqlServerMergeAction.Insert },
                                        new { RowNumber = 1, Id = _EXISTING_ID, Action = SqlServerMergeAction.Update }
                                     });
   }

   [Fact]
   public async Task Should_return_the_position_of_the_input_entity_When_BulkUpdate_is_used()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();

      var result = await ActDbContext.BulkUpdateAsync(
                      new[] { entities[1], entities[0] },
                      new SqlServerBulkUpdateOptions(),
                      row => new { row.RowNumber, row.New.Id, row.Action });

      result.Should().BeEquivalentTo(new[] { new { RowNumber = 1, Id = _EXISTING_ID, Action = SqlServerMergeAction.Update } });
   }

   [Fact]
   public async Task Should_return_the_position_When_the_provider_independent_projection_reads_RowNumber()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var reversedEntities = new[] { entities[1], entities[0] };

      // The options are typed as the interface, so the overload of BulkOperationOutput<T> is selected.
      IBulkUpdateOptions updateOptions = new SqlServerBulkUpdateOptions();
      var updateResult = await ActDbContext.BulkUpdateAsync(reversedEntities, updateOptions, row => new { row.RowNumber, row.New.Id });

      updateResult.Should().BeEquivalentTo(new[] { new { RowNumber = 1, Id = _EXISTING_ID } });

      IBulkInsertOrUpdateOptions upsertOptions = new SqlServerBulkInsertOrUpdateOptions();
      var upsertResult = await ActDbContext.BulkInsertOrUpdateAsync(reversedEntities, upsertOptions, row => new { row.RowNumber, row.New.Id });

      upsertResult.Should().BeEquivalentTo(new[]
                                           {
                                              new { RowNumber = 0, Id = _NEW_ID },
                                              new { RowNumber = 1, Id = _EXISTING_ID }
                                           });
   }

   [Fact]
   public async Task Should_return_the_position_When_the_projection_passes_the_row_to_a_method()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var reversedEntities = new[] { entities[1], entities[0] };

      var result = await ActDbContext.BulkUpdateAsync(reversedEntities, new SqlServerBulkUpdateOptions(), row => Position(row));

      result.Should().Equal(1);

      IBulkUpdateOptions options = new SqlServerBulkUpdateOptions();
      var providerIndependentResult = await ActDbContext.BulkUpdateAsync(reversedEntities, options, row => Position(row));

      providerIndependentResult.Should().Equal(1);
   }

   [Fact]
   public async Task Should_return_the_position_When_the_model_declares_a_trigger()
   {
      ConfigureTrigger<TestEntity>();

      var entities = await ArrangeExistingAndNewEntityAsync();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(
                      new[] { entities[1], entities[0] },
                      new SqlServerBulkInsertOrUpdateOptions(),
                      row => new { row.RowNumber, row.New.Id, OldCount = row.Old == null ? (int?)null : row.Old.Count });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, Id = _NEW_ID, OldCount = (int?)null },
                                        new { RowNumber = 1, Id = _EXISTING_ID, OldCount = (int?)1 }
                                     });
      GetMergeStatement().Should().Contain("s.[__ThinktectureRowNumber] INTO @MergeOutput")
                         .And.Contain("[rn] int NOT NULL");
   }

   [Fact]
   public async Task Should_stage_and_return_the_position_only_When_the_projection_reads_it()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id);

      ExecutedCommands.Should().NotContain(command => command.Contains("__ThinktectureRowNumber", StringComparison.Ordinal));

      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.RowNumber);

      ExecutedCommands.Should().ContainSingle(command => command.Contains("CREATE TABLE", StringComparison.Ordinal) && command.Contains("[__ThinktectureRowNumber] int NULL", StringComparison.Ordinal))
                      .And.ContainSingle(command => command.Contains("OUTPUT $action, s.[__ThinktectureRowNumber];", StringComparison.Ordinal))
                      .And.NotContain(command => command.Contains("ALTER TABLE", StringComparison.Ordinal) && command.Contains("__ThinktectureRowNumber", StringComparison.Ordinal));
   }

   [Theory]
   [InlineData(MomentOfSqlServerPrimaryKeyCreation.BeforeBulkInsert)]
   [InlineData(MomentOfSqlServerPrimaryKeyCreation.AfterBulkInsert)]
   public async Task Should_return_the_position_When_the_staging_table_has_a_primary_key(MomentOfSqlServerPrimaryKeyCreation momentOfPrimaryKeyCreation)
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var options = new SqlServerBulkInsertOrUpdateOptions
                    {
                       TempTableOptions =
                       {
                          PrimaryKeyCreation = IPrimaryKeyPropertiesProvider.EntityTypeConfiguration,
                          MomentOfPrimaryKeyCreation = momentOfPrimaryKeyCreation
                       }
                    };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entities[1], entities[0] }, options, row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, Id = _NEW_ID },
                                        new { RowNumber = 1, Id = _EXISTING_ID }
                                     });
      ExecutedCommands.Should().ContainSingle(command => command.Contains("PRIMARY KEY", StringComparison.Ordinal) && command.Contains("#TestEntities", StringComparison.Ordinal));
   }

   [Fact]
   public async Task Should_return_the_position_of_every_entity_When_the_staging_fill_spans_several_batches()
   {
      var entities = Enumerable.Range(0, 100).Select(i => new TestEntity { Id = Guid.NewGuid(), RequiredName = "Name", Count = i }).ToList();
      var options = new SqlServerBulkInsertOrUpdateOptions { TempTableOptions = { BatchSize = 10 } };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(entities.Select((entity, index) => new { RowNumber = index, entity.Id }));
   }

   [Fact]
   public async Task Should_return_the_position_When_the_key_is_an_identity_column()
   {
      var first = new TestEntityWithAutoIncrement { Name = "a" };
      var second = new TestEntityWithAutoIncrement { Name = "b" };
      ArrangeDbContext.AddRange(first, second);
      await ArrangeDbContext.SaveChangesAsync();

      var options = new SqlServerBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Name) };

      var result = await ActDbContext.BulkUpdateAsync(new[] { second, first }, options, row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, second.Id },
                                        new { RowNumber = 1, first.Id }
                                     });
   }

   [Fact]
   public async Task Should_return_the_position_When_the_key_is_an_identity_column_and_the_temp_table_options_lack_KeepIdentity()
   {
      var first = new TestEntityWithAutoIncrement { Name = "a" };
      var second = new TestEntityWithAutoIncrement { Name = "b" };
      ArrangeDbContext.AddRange(first, second);
      await ArrangeDbContext.SaveChangesAsync();

      // Reversed input order: identity values that the staging table generates would match the other row or no row.
      var options = new SqlServerBulkUpdateOptions { TempTableOptions = { SqlBulkCopyOptions = SqlBulkCopyOptions.Default } };

      var result = await ActDbContext.BulkUpdateAsync(new[] { second, first }, options, row => new { row.RowNumber, row.New.Id, row.New.Name });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, second.Id, second.Name },
                                        new { RowNumber = 1, first.Id, first.Name }
                                     });
   }

   [Fact]
   public async Task Should_return_the_position_of_the_rows_of_a_TPH_hierarchy()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new SqlServerBulkInsertOrUpdateOptions(), row => new { row.RowNumber, row.New });

      result.Select(row => row.RowNumber).Should().BeEquivalentTo(Enumerable.Range(0, shapes.Count));

      foreach (var row in result)
      {
         row.New.GetType().Should().Be(shapes[row.RowNumber].GetType());
         row.New.Should().BeEquivalentTo((object)shapes[row.RowNumber], options => options.PreferringRuntimeMemberTypes());
      }
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_a_column_has_the_reserved_name()
   {
      ConfigureModel = builder => builder.Entity<TestEntity>().Property(e => e.Count).HasColumnName("__thinktecturerownumber");

      var entities = new[] { new TestEntity { Id = _NEW_ID, RequiredName = "Name" } };
      IBulkInsertOrUpdateOptions upsertOptions = new SqlServerBulkInsertOrUpdateOptions();
      IBulkUpdateOptions updateOptions = new SqlServerBulkUpdateOptions();
      // Creating the context can execute statements, so the statements are counted afterwards.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ShouldThrowAsync(c => c.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions(), row => row.RowNumber));
      await ShouldThrowAsync(c => c.BulkUpdateAsync(entities, new SqlServerBulkUpdateOptions(), row => row.RowNumber));
      await ShouldThrowAsync(c => c.BulkInsertOrUpdateAsync(entities, upsertOptions, row => row.RowNumber));
      await ShouldThrowAsync(c => c.BulkUpdateAsync(entities, updateOptions, row => row.RowNumber));

      ExecutedCommands.Should().HaveCount(commandCount);

      // Without RowNumber the name is not reserved. The statement runs and fails only because the table of the test database has no such column.
      await ShouldReachTheDatabaseAsync(c => c.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions(), row => row.New.Id));
      await ShouldReachTheDatabaseAsync(c => c.BulkUpdateAsync(entities, new SqlServerBulkUpdateOptions(), row => row.New.Id));
      await ShouldReachTheDatabaseAsync(c => c.BulkInsertOrUpdateAsync(entities, upsertOptions, row => row.New.Id));
      await ShouldReachTheDatabaseAsync(c => c.BulkUpdateAsync(entities, updateOptions, row => row.New.Id));

      async Task ShouldThrowAsync(Func<TestDbContext, Task> act)
      {
         await ctx.Awaiting(act).Should().ThrowAsync<NotSupportedException>().WithMessage("*'__thinktecturerownumber'*");
      }

      async Task ShouldReachTheDatabaseAsync(Func<TestDbContext, Task> act)
      {
         // Error 207: invalid column name.
         (await ctx.Awaiting(act).Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(207);
      }
   }

   [Fact]
   public async Task Should_fail_before_the_target_is_written_When_a_reused_staging_table_has_no_position_column()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "First", Count = 1 };
      var options = CreateOptionsForReusedStagingTable();

      // The temp table survives between the calls, because the connection stays open.
      await ActDbContext.Database.OpenConnectionAsync();
      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row.New.Id);

      entity.RequiredName = "Second";
      entity.Count = 2;

      // The exception proves the reuse as well, because a staging table of the second call has the column.
      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row.RowNumber))
                        .Should().ThrowAsync<InvalidOperationException>()
                        .WithMessage("*__ThinktectureRowNumber*");

      var row = await AssertDbContext.TestEntities.SingleAsync();
      row.RequiredName.Should().Be("First");
      row.Count.Should().Be(1);
   }

   [Fact]
   public async Task Should_run_a_call_without_RowNumber_on_a_reused_staging_table_that_has_the_position_column()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 1 };
      var options = CreateOptionsForReusedStagingTable();

      // The temp table survives between the calls, because the connection stays open.
      await ActDbContext.Database.OpenConnectionAsync();
      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row.RowNumber);

      entity.Count = 2;
      (await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options)).Should().Be(1);
      (await AssertDbContext.TestEntities.AsNoTracking().SingleAsync()).Count.Should().Be(2);

      entity.Count = 3;
      (await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row.New.Id)).Should().Equal(_NEW_ID);
      (await AssertDbContext.TestEntities.AsNoTracking().SingleAsync()).Count.Should().Be(3);

      // The staging table still has the column, so the calls without RowNumber used the table of the first call.
      var columnLength = await ActDbContext.Database.SqlQueryRaw<int?>("SELECT CAST(COL_LENGTH('tempdb..#TestEntities_1', '__ThinktectureRowNumber') AS int) AS [Value]").SingleAsync();
      columnLength.Should().Be(4);
   }

   [Fact]
   public async Task Should_return_an_empty_list_When_entities_is_empty_and_RowNumber_is_read()
   {
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new List<TestEntity>(), new SqlServerBulkInsertOrUpdateOptions(), row => row.RowNumber);

      result.Should().BeEmpty();
   }

   // SQL Server sorts a uniqueidentifier by its last six bytes first.
   private static Guid CreateAscendingId(int index)
   {
      return new Guid(0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)(index >> 8), (byte)index);
   }

   private static SqlServerBulkInsertOrUpdateOptions CreateOptionsForReusedStagingTable()
   {
      return new SqlServerBulkInsertOrUpdateOptions { TempTableOptions = { DropTableOnDispose = false, TruncateTableIfExists = true } };
   }

   // The result holds the changed existing entity first and a new entity second.
   private async Task<TestEntity[]> ArrangeExistingAndNewEntityAsync()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      return
      [
         new TestEntity { Id = _EXISTING_ID, RequiredName = "Changed", Count = 2 },
         new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 }
      ];
   }

   // Declares the trigger in the model only, the database does not get a trigger.
   private void ConfigureTrigger<TEntity>()
      where TEntity : class
   {
      ConfigureModel = builder => builder.Entity<TEntity>().ToTable(table => table.HasTrigger("TR_MergeOutput"));
   }

   private string GetMergeStatement()
   {
      return ExecutedCommands.Should().ContainSingle(command => command.Contains("MERGE INTO", StringComparison.Ordinal)).Subject;
   }

   // The OUTPUT clause is the last clause of the MERGE statement and has a line of its own.
   private string GetOutputClause()
   {
      return GetMergeStatement().Split('\n').Select(line => line.Trim()).Should().ContainSingle(line => line.StartsWith("OUTPUT ", StringComparison.Ordinal)).Subject;
   }

   private static (Guid Id, int? OldCount, SqlServerMergeAction Action) Describe(SqlServerMergeOutput<TestEntity> row)
   {
      return (row.New.Id, row.Old?.Count, row.Action);
   }

   private static TestEntity Describe(BulkOperationOutput<TestEntity> row)
   {
      return row.New;
   }

   private static int Position(BulkOperationOutput<TestEntity> row)
   {
      return row.RowNumber;
   }

   private static TValue Throw<TValue>(TValue value)
   {
      throw new InvalidOperationException("projection");
   }
}
