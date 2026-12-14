using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.MySqlBulkOperationExecutorTests;

// The INSERT statements that fill the staging table use raw ADO commands, so they are not part of ExecutedCommands.
[Collection(MySqlTestCollection.NAME)]
public sealed class BulkOperationOutputAsync : MySqlIntegrationTestsBase
{
   private static readonly Guid _EXISTING_ID = new("2B7E4C19-8A3D-4F52-9E61-7C0D5A1B3F24");
   private static readonly Guid _NEW_ID = new("D4A85F36-1C2B-4E97-8B30-6F9E2A7C5D18");
   private static readonly Guid _OTHER_ID = new("5E9C2A71-4B8D-4C36-A0F5-3D1B7E6A9C42");

   public BulkOperationOutputAsync(ITestOutputHelper testOutputHelper, MySqlContainerFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Fact]
   public async Task Should_return_the_updated_rows_When_BulkUpdate_is_used()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var missingEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Missing", Count = 9 };

      var result = await ActDbContext.BulkUpdateAsync(new[] { existingEntity, missingEntity },
                                                      new MySqlBulkUpdateOptions(),
                                                      row => new { row.New.Id, row.New.Count });

      result.Should().BeEquivalentTo(new[] { new { Id = _EXISTING_ID, Count = 2 } });
   }

   [Fact]
   public async Task Should_return_the_inserted_and_the_updated_rows_When_BulkInsertOrUpdate_is_used()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity },
                                                              new MySqlBulkInsertOrUpdateOptions(),
                                                              row => new { row.New.Id, row.New.RequiredName, row.New.Count });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { Id = _EXISTING_ID, RequiredName = "New", Count = 2 },
                                        new { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 }
                                     });
   }

   [Fact]
   public async Task Should_select_the_rows_after_the_UPDATE_and_after_the_INSERT_When_BulkInsertOrUpdate_is_used()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var statements = await ExecuteAndCaptureAsync(() => ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity },
                                                                                               new MySqlBulkInsertOrUpdateOptions(),
                                                                                               row => new { row.New.Id, row.New.RequiredName, row.New.Count }));

      statements.Should().SatisfyRespectively(statement => statement.Should().StartWith("CREATE TEMPORARY TABLE"),
                                              statement => statement.Should().StartWith("UPDATE"),
                                              statement => statement.Should().StartWith("SELECT"),
                                              statement => statement.Should().StartWith("DELETE"),
                                              statement => statement.Should().StartWith("INSERT INTO"),
                                              statement => statement.Should().StartWith("SELECT"),
                                              statement => statement.Should().StartWith("DROP TEMPORARY TABLE"));

      var expectedSelect = $"SELECT d.`Id`, d.`RequiredName`, d.`Count` FROM `TestEntities` AS d WHERE EXISTS (SELECT 1 FROM `{GetStagingTableName(statements)}` AS s WHERE d.`Id` = s.`Id`) FOR SHARE OF d;";
      statements.Where(IsSelect).Should().Equal(expectedSelect, expectedSelect);
   }

   [Fact]
   public async Task Should_select_the_rows_once_When_BulkUpdate_is_used()
   {
      var existingEntity = await ArrangeExistingEntityAsync();

      var statements = await ExecuteAndCaptureAsync(() => ActDbContext.BulkUpdateAsync(new[] { existingEntity }, new MySqlBulkUpdateOptions(), row => row.New.Count));

      statements.Should().SatisfyRespectively(statement => statement.Should().StartWith("CREATE TEMPORARY TABLE"),
                                              statement => statement.Should().StartWith("UPDATE"),
                                              statement => statement.Should().StartWith("SELECT d.`Count` FROM"),
                                              statement => statement.Should().StartWith("DROP TEMPORARY TABLE"));
   }

   [Fact]
   public async Task Should_return_only_the_inserted_rows_When_no_column_is_left_to_update()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };
      var options = new MySqlBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Id) };

      List<Guid> result = [];
      var statements = await ExecuteAndCaptureAsync(async () => result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, options, row => row.New.Id));

      result.Should().Equal(_NEW_ID);
      statements.Should().SatisfyRespectively(statement => statement.Should().StartWith("CREATE TEMPORARY TABLE"),
                                              statement => statement.Should().StartWith("DELETE"),
                                              statement => statement.Should().StartWith("INSERT INTO"),
                                              statement => statement.Should().StartWith("SELECT"),
                                              statement => statement.Should().StartWith("DROP TEMPORARY TABLE"));
   }

   [Fact]
   public async Task Should_compare_nullable_keys_with_the_null_safe_operator()
   {
      await ArrangeEntityWithNullKeyPartAsync();

      List<int> result = [];
      var statements = await ExecuteAndCaptureAsync(async () => result = await ActDbContext.BulkUpdateAsync(new[] { new TestEntityWithSqlDefaultValues { Id = _NEW_ID, Int = 10, String = "a", NullableInt = null, NullableString = "x" } },
                                                                                                             CreateNullableKeyOptions(),
                                                                                                             row => row.New.Int));

      result.Should().Equal(10);
      statements.Single(IsSelect).Should().Contain("d.`NullableInt` <=> s.`NullableInt` AND d.`NullableString` <=> s.`NullableString`");
   }

   [Fact]
   public async Task Should_return_the_rows_When_a_composite_key_is_used()
   {
      ArrangeDbContext.CompositeEntities.Add(new MySqlCompositeEntity { RegionId = 1, ItemId = 1, Name = "Old" });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        new MySqlCompositeEntity { RegionId = 1, ItemId = 1, Name = "Updated" },
                        new MySqlCompositeEntity { RegionId = 1, ItemId = 2, Name = "Inserted" }
                     };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions(), row => row.New);

      result.Should().BeEquivalentTo(entities);
   }

   [Fact]
   public async Task Should_return_the_whole_entity_When_the_projection_returns_New()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3, ConvertibleClass = new ConvertibleClass(42), PropertyWithBackingField = 7 };
      entity.SetPrivateField(5);

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new MySqlBulkInsertOrUpdateOptions(), row => row.New);

      var inserted = result.Should().ContainSingle().Subject;
      inserted.Should().BeEquivalentTo(entity, options => options.Excluding(e => e.Parent).Excluding(e => e.Children));
      inserted.GetPrivateField().Should().Be(5);
   }

   [Fact]
   public async Task Should_load_all_columns_When_the_projection_passes_the_row_to_a_method()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new MySqlBulkInsertOrUpdateOptions(), row => Describe(row));

      result.Should().ContainSingle().Which.Should().BeEquivalentTo(entity, options => options.Excluding(e => e.Parent).Excluding(e => e.Children));
   }

   [Fact]
   public async Task Should_return_a_result_per_row_When_the_projection_reads_no_member()
   {
      var entities = new[]
                     {
                        new TestEntity { Id = _NEW_ID, RequiredName = "First" },
                        new TestEntity { Id = _OTHER_ID, RequiredName = "Second" }
                     };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions(), _ => 1);

      result.Should().Equal(1, 1);
   }

   [Fact]
   public async Task Should_return_all_scalar_types_When_the_whole_entity_is_read()
   {
      // The model of the test contexts has no DateOnly property, so a private entity with its own table covers it.
      var dateOnlyTable = $"output_date_only_{Guid.NewGuid():N}";
      ConfigureModel = builder => builder.Entity<DateOnlyEntity>().ToTable(dateOnlyTable);

      // The values have more digits than the columns, so MySQL rounds them (decimal(18, 4), datetime(6), time(6)).
      var typedEntity = new MySqlTypedEntity
                        {
                           Id = _NEW_ID,
                           Amount = 1.234567m,
                           Payload = "{\"a\":1}",
                           CreatedAt = new DateTime(2024, 5, 6, 7, 8, 9).AddTicks(1234567),
                           Status = MySqlTestStatus.Published,
                           Data = [1, 2, 3],
                           Flag = true
                        };
      var temporalEntity = new MySqlTemporalEntity
                           {
                              Id = _NEW_ID,
                              DateTime = new DateTime(2024, 5, 6, 7, 8, 9).AddTicks(1234567),
                              DateTimeOffset = new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero).AddTicks(1234567),
                              TimeOnly = new TimeOnly(7, 8, 9).Add(TimeSpan.FromTicks(1234567)),
                              TimeSpan = new TimeSpan(7, 8, 9).Add(TimeSpan.FromTicks(1234567)),
                              NullableDateTime = null,
                              Converted = new MySqlDateTimeWrapper(new DateTime(2024, 5, 6, 7, 8, 9).AddTicks(1234567))
                           };

      var dateOnlyEntity = new DateOnlyEntity { Id = _NEW_ID, Day = new DateOnly(2024, 5, 6) };

      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"CREATE TABLE `{dateOnlyTable}` (`Id` char(36) NOT NULL PRIMARY KEY, `Day` date NOT NULL)");

      try
      {
         var typedResult = await ActDbContext.BulkInsertOrUpdateAsync(new[] { typedEntity }, new MySqlBulkInsertOrUpdateOptions(), row => row.New);
         var temporalResult = await ActDbContext.BulkInsertOrUpdateAsync(new[] { temporalEntity }, new MySqlBulkInsertOrUpdateOptions(), row => row.New);
         var dateOnlyResult = await ActDbContext.BulkInsertOrUpdateAsync(new[] { dateOnlyEntity }, new MySqlBulkInsertOrUpdateOptions(), row => row.New);

         typedResult.Should().ContainSingle().Which.Should().BeEquivalentTo(await AssertDbContext.TypedEntities.SingleAsync());
         temporalResult.Should().ContainSingle().Which.Should().BeEquivalentTo(await AssertDbContext.TemporalEntities.SingleAsync());
         dateOnlyResult.Should().ContainSingle().Which.Should().BeEquivalentTo(await AssertDbContext.Set<DateOnlyEntity>().SingleAsync());
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS `{dateOnlyTable}`");
      }
   }

   [Fact]
   public async Task Should_return_the_concrete_types_When_a_TPH_hierarchy_is_written()
   {
      var shapes = TphTestData.CreateShapes();

      var inserted = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new MySqlBulkInsertOrUpdateOptions(), row => row.New);

      inserted.Should().BeEquivalentTo(shapes.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      inserted.Select(shape => shape.GetType()).Should().BeEquivalentTo(shapes.Select(shape => shape.GetType()));

      shapes.ForEach(shape => shape.Name += "_renamed");

      var updated = await ActDbContext.BulkUpdateAsync(shapes, new MySqlBulkUpdateOptions(), row => row.New);

      updated.Should().BeEquivalentTo(shapes.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      updated.Select(shape => shape.GetType()).Should().BeEquivalentTo(shapes.Select(shape => shape.GetType()));
   }

   [Fact]
   public async Task Should_return_the_derived_value_When_the_projection_casts_New_to_a_derived_type()
   {
      var shapes = new List<Shape>
                   {
                      new Circle { Id = TphTestData.C1Id, Name = "c1", Radius = 3, Color = "red" },
                      new Circle { Id = TphTestData.C2Id, Name = "c2", Radius = 7 }
                   };

      List<int> result = [];
      var statements = await ExecuteAndCaptureAsync(async () => result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new MySqlBulkInsertOrUpdateOptions(), row => ((Circle)row.New).Radius));

      result.Should().BeEquivalentTo([3, 7]);

      // The cast uses the whole entity, so the discriminator decides the type.
      statements.Where(IsSelect).Should().NotBeEmpty()
                .And.AllSatisfy(statement => statement.Should().Contain("d.`Discriminator`").And.Contain("d.`Radius`"));
   }

   [Fact]
   public async Task Should_return_T_When_the_stored_row_has_a_sibling_type()
   {
      ArrangeDbContext.Add(new Circle { Id = TphTestData.C1Id, Name = "c1", Radius = 3, Color = "red" });
      await ArrangeDbContext.SaveChangesAsync();

      var input = new Rectangle { Id = TphTestData.C1Id, Name = "renamed" };
      var options = new MySqlBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Rectangle>(rectangle => rectangle.Name) };

      var result = await ActDbContext.BulkUpdateAsync(new[] { input }, options, row => row.New);

      var rectangle = result.Should().ContainSingle().Subject;
      rectangle.GetType().Should().Be(typeof(Rectangle));
      rectangle.Name.Should().Be("renamed");
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_the_key_of_the_upsert_is_store_generated()
   {
      var entities = new[] { new MySqlAutoIncrementEntity { Name = "a" } };

      var statements = await ExecuteAndCaptureAsync(() => ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions(), row => row.New.Id))
                                                                      .Should().ThrowAsync<NotSupportedException>()
                                                                      .WithMessage("*generated by the database (AUTO_INCREMENT) or is not inserted*"));

      statements.Should().BeEmpty();
      (await AssertDbContext.AutoIncrementEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_a_key_column_is_not_inserted()
   {
      var entities = new[] { new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 1 } };
      var options = new MySqlBulkInsertOrUpdateOptions
                    {
                       KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => e.RequiredName),
                       PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntity>(e => new { e.Id, e.Count })
                    };

      var statements = await ExecuteAndCaptureAsync(() => ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, options, row => row.New.Id))
                                                                      .Should().ThrowAsync<NotSupportedException>()
                                                                      .WithMessage("*'TestEntity.RequiredName' is generated by the database (AUTO_INCREMENT) or is not inserted*"));

      statements.Should().BeEmpty();
   }

   [Fact]
   public async Task Should_return_the_generated_id_When_the_upsert_matches_on_another_key()
   {
      var entities = new[]
                     {
                        new MySqlAutoIncrementEntity { Id = 0, Name = "a" },
                        new MySqlAutoIncrementEntity { Id = 0, Name = "b" }
                     };
      var options = new MySqlBulkInsertOrUpdateOptions { KeyProperties = IEntityPropertiesProvider.Include<MySqlAutoIncrementEntity>(e => e.Name) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.New.Id, row.New.Name });

      result.Select(row => row.Id).Should().OnlyHaveUniqueItems().And.OnlyContain(id => id > 0);
      result.Select(row => row.Name).Should().BeEquivalentTo("a", "b");
      result.Should().BeEquivalentTo(await AssertDbContext.AutoIncrementEntities.Select(e => new { e.Id, e.Name }).ToListAsync());
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_the_projection_reads_a_navigation()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      var statements = await ExecuteAndCaptureAsync(() => ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new MySqlBulkInsertOrUpdateOptions(), row => row.New.Parent))
                                                                      .Should().ThrowAsync<NotSupportedException>()
                                                                      .WithMessage("'Parent' is not a scalar property*"));

      // The projection is validated before the first statement.
      statements.Should().BeEmpty();
      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_in_BulkUpdate_When_the_projection_reads_a_navigation()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      var statements = await ExecuteAndCaptureAsync(() => ActDbContext.Awaiting(ctx => ctx.BulkUpdateAsync(new[] { entity }, new MySqlBulkUpdateOptions(), row => row.New.Parent))
                                                                      .Should().ThrowAsync<NotSupportedException>()
                                                                      .WithMessage("'Parent' is not a scalar property*"));

      // The projection is validated before the first statement.
      statements.Should().BeEmpty();
      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_return_the_latest_committed_version_When_the_caller_transaction_has_an_older_snapshot()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, Name = "a", RequiredName = "Name", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      await using var transaction = await ActDbContext.Database.BeginTransactionAsync();

      // The first consistent read creates the snapshot of the REPEATABLE READ transaction.
      (await ActDbContext.TestEntities.AsNoTracking().SingleAsync()).Name.Should().Be("a");

      await ArrangeDbContext.TestEntities.ExecuteUpdateAsync(setters => setters.SetProperty(e => e.Name, "b"));

      var options = new MySqlBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Count) };
      var result = await ActDbContext.BulkUpdateAsync(new[] { new TestEntity { Id = _EXISTING_ID, Name = "a", RequiredName = "Name", Count = 1 } }, options, row => row.New.Name);

      await transaction.RollbackAsync();

      // The locking read returns the latest committed version, although the UPDATE did not change the row.
      result.Should().Equal("b");
   }

   [Fact]
   public async Task Should_return_the_rows_When_BulkUpdate_matches_a_store_generated_key()
   {
      var entities = new[] { new MySqlAutoIncrementEntity { Name = "a" }, new MySqlAutoIncrementEntity { Name = "b" } };
      ArrangeDbContext.AutoIncrementEntities.AddRange(entities);
      await ArrangeDbContext.SaveChangesAsync();

      entities[0].Name = "a_renamed";
      entities[1].Name = "b_renamed";

      var result = await ActDbContext.BulkUpdateAsync(entities, new MySqlBulkUpdateOptions(), row => new { row.New.Id, row.New.Name });

      result.Should().BeEquivalentTo(entities.Select(e => new { e.Id, e.Name }));
   }

   [Fact]
   public async Task Should_use_the_transaction_of_the_caller_When_output_is_requested()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await using var transaction = await ActDbContext.Database.BeginTransactionAsync();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new MySqlBulkInsertOrUpdateOptions(), row => row.New.Id);

      await transaction.RollbackAsync();

      result.Should().Equal(_NEW_ID);
      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_roll_back_When_the_projection_throws_and_the_executor_owns_the_transaction()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      var statements = await ExecuteAndCaptureAsync(() => ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new MySqlBulkInsertOrUpdateOptions(), row => Throw(row.New.Id)))
                                                                      .Should().ThrowAsync<InvalidOperationException>()
                                                                      .WithMessage("projection"));

      // The executor starts its own transaction and commits it only after all rows were read.
      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
      statements.Should().Contain(statement => statement.StartsWith("DROP TEMPORARY TABLE", StringComparison.Ordinal));
   }

   [Fact]
   public async Task Should_return_each_row_once_When_input_keys_are_duplicated()
   {
      await ArrangeEntityWithNullKeyPartAsync();

      // The key has a NULL part, so the unique index of the staging table accepts both rows.
      var entities = new[]
                     {
                        new TestEntityWithSqlDefaultValues { Id = _NEW_ID, Int = 10, String = "a", NullableInt = null, NullableString = "x" },
                        new TestEntityWithSqlDefaultValues { Id = _NEW_ID, Int = 20, String = "a", NullableInt = null, NullableString = "x" }
                     };

      var result = await ActDbContext.BulkUpdateAsync(entities, CreateNullableKeyOptions(), row => row.New.Id);

      result.Should().Equal(_EXISTING_ID);
   }

   [Fact]
   public async Task Should_select_from_the_staging_table_of_the_name_provider_When_TempTableOptions_has_a_TableNameProvider()
   {
      var stagingTable = $"output_staging_{Guid.NewGuid():N}";
      var nameProvider = new RecordingTempTableNameProvider(stagingTable);
      var options = new MySqlBulkInsertOrUpdateOptions { TempTableOptions = { TableNameProvider = nameProvider } };
      var entities = new[]
                     {
                        new TestEntity { Id = _NEW_ID, RequiredName = "First" },
                        new TestEntity { Id = _OTHER_ID, RequiredName = "Second" }
                     };

      List<Guid> result = [];
      var statements = await ExecuteAndCaptureAsync(async () => result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => row.New.Id));

      result.Should().BeEquivalentTo([_NEW_ID, _OTHER_ID]);
      statements.Where(IsSelect).Should().NotBeEmpty().And.OnlyContain(statement => statement.Contains($"`{stagingTable}`", StringComparison.Ordinal));
      nameProvider.LeasedCount.Should().Be(1);
      nameProvider.DisposedCount.Should().Be(1);
   }

   [Fact]
   public async Task Should_return_an_empty_list_When_entities_is_empty()
   {
      var updated = await ActDbContext.BulkUpdateAsync(new List<TestEntity>(), new MySqlBulkUpdateOptions(), row => row.New.Id);
      var upserted = await ActDbContext.BulkInsertOrUpdateAsync(new List<TestEntity>(), new MySqlBulkInsertOrUpdateOptions(), row => row.New.Id);

      updated.Should().BeEmpty();
      upserted.Should().BeEmpty();
   }

   [Fact]
   public async Task Should_return_the_values_When_column_names_differ_from_property_names()
   {
      ArrangeDbContext.TestEntitiesWithDifferentColumnNames.Add(new TestEntityWithDifferentColumnNames { Id = _EXISTING_ID, Name = "Old", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        new TestEntityWithDifferentColumnNames { Id = _EXISTING_ID, Name = "Updated", Count = 2 },
                        new TestEntityWithDifferentColumnNames { Id = _NEW_ID, Name = "Inserted", Count = 3 }
                     };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions(), row => row.New);

      result.Should().BeEquivalentTo(entities);
   }

   [Fact]
   public async Task Should_return_the_rows_When_bulk_copy_fills_the_staging_table()
   {
      UseBulkCopy = true;
      var existingEntity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, new MySqlBulkInsertOrUpdateOptions(), row => row.New.Id);

      result.Should().BeEquivalentTo([_EXISTING_ID, _NEW_ID]);
   }

   [Fact]
   public async Task Should_return_the_position_of_the_input_entity_When_BulkInsertOrUpdate_is_used()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { newEntity, existingEntity },
                                                              new MySqlBulkInsertOrUpdateOptions(),
                                                              row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, Id = _NEW_ID },
                                        new { RowNumber = 1, Id = _EXISTING_ID }
                                     });
   }

   [Fact]
   public async Task Should_return_the_position_of_the_input_entity_When_BulkUpdate_is_used()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var missingEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Missing", Count = 3 };

      var result = await ActDbContext.BulkUpdateAsync(new[] { missingEntity, existingEntity },
                                                      new MySqlBulkUpdateOptions(),
                                                      row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(new[] { new { RowNumber = 1, Id = _EXISTING_ID } });
   }

   [Fact]
   public async Task Should_return_the_position_When_the_projection_passes_the_row_to_a_method()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };
      var entities = new[] { newEntity, existingEntity };

      var updateResult = await ActDbContext.BulkUpdateAsync(entities, new MySqlBulkUpdateOptions(), row => Position(row));

      updateResult.Should().Equal(1);

      var upsertResult = await ActDbContext.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions(), row => Position(row));

      upsertResult.Should().BeEquivalentTo([0, 1]);
   }

   [Fact]
   public async Task Should_join_the_staging_table_only_When_the_projection_reads_RowNumber()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var entities = new[] { new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 }, existingEntity };

      var updateStatements = await ExecuteAndCaptureAsync(() => ActDbContext.BulkUpdateAsync(entities, new MySqlBulkUpdateOptions(), row => new { row.RowNumber, row.New.Id }));
      var upsertStatements = await ExecuteAndCaptureAsync(() => ActDbContext.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions(), row => new { row.RowNumber, row.New.Id }));

      // The fill of the staging table is not captured. The positions in the other tests prove that the order values are read after it.
      updateStatements.Should().SatisfyRespectively(statement => statement.Should().StartWith("CREATE TEMPORARY TABLE"),
                                                    statement => statement.Should().Be(GetOrdinalsSelect(updateStatements)),
                                                    statement => statement.Should().StartWith("UPDATE"),
                                                    statement => statement.Should().Be(GetJoinSelect(updateStatements)),
                                                    statement => statement.Should().StartWith("DROP TEMPORARY TABLE"));
      upsertStatements.Should().SatisfyRespectively(statement => statement.Should().StartWith("CREATE TEMPORARY TABLE"),
                                                    statement => statement.Should().Be(GetOrdinalsSelect(upsertStatements)),
                                                    statement => statement.Should().StartWith("UPDATE"),
                                                    statement => statement.Should().Be(GetJoinSelect(upsertStatements)),
                                                    statement => statement.Should().StartWith("DELETE"),
                                                    statement => statement.Should().StartWith("INSERT INTO"),
                                                    statement => statement.Should().Be(GetJoinSelect(upsertStatements)),
                                                    statement => statement.Should().StartWith("DROP TEMPORARY TABLE"));

      var statementsWithoutRowNumber = await ExecuteAndCaptureAsync(async () =>
                                                                    {
                                                                       await ActDbContext.BulkUpdateAsync(entities, new MySqlBulkUpdateOptions(), row => row.New.Id);
                                                                       await ActDbContext.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions(), row => row.New.Id);
                                                                    });

      statementsWithoutRowNumber.Where(IsSelect).Should().HaveCount(3)
                                .And.AllSatisfy(statement => statement.Should().Contain("WHERE EXISTS").And.NotContain("INNER JOIN").And.NotContain("__ord"));

      static string GetOrdinalsSelect(IReadOnlyList<string> statements)
      {
         return $"SELECT `__ord` FROM `{GetStagingTableName(statements)}` ORDER BY `__ord`;";
      }

      static string GetJoinSelect(IReadOnlyList<string> statements)
      {
         return $"SELECT d.`Id`, s.`__ord` FROM `TestEntities` AS d INNER JOIN `{GetStagingTableName(statements)}` AS s ON d.`Id` = s.`Id` FOR SHARE OF d;";
      }
   }

   [Fact]
   public async Task Should_join_the_staging_table_of_the_name_provider_When_RowNumber_is_read()
   {
      var existingEntity = await ArrangeExistingEntityAsync();
      var entities = new[] { new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 }, existingEntity };
      var stagingTable = $"output_staging_{Guid.NewGuid():N}";
      var nameProvider = new RecordingTempTableNameProvider(stagingTable);

      List<int> updated = [];
      List<int> upserted = [];
      var statements = await ExecuteAndCaptureAsync(async () =>
                                                    {
                                                       updated = await ActDbContext.BulkUpdateAsync(entities, new MySqlBulkUpdateOptions { TempTableOptions = { TableNameProvider = nameProvider } }, row => row.RowNumber);
                                                       upserted = await ActDbContext.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions { TempTableOptions = { TableNameProvider = nameProvider } }, row => row.RowNumber);
                                                    });

      updated.Should().Equal(1);
      upserted.Should().BeEquivalentTo([0, 1]);

      // One select of the order values per operation, one join in the bulk update and two joins in the upsert.
      var selects = statements.Where(IsSelect).ToList();
      selects.Where(statement => statement == $"SELECT `__ord` FROM `{stagingTable}` ORDER BY `__ord`;").Should().HaveCount(2);
      selects.Where(statement => statement.Contains($"INNER JOIN `{stagingTable}` AS s ON", StringComparison.Ordinal)).Should().HaveCount(3);
      selects.Should().HaveCount(5);
      nameProvider.LeasedCount.Should().Be(2);
      nameProvider.DisposedCount.Should().Be(2);
   }

   [Fact]
   public async Task Should_return_the_position_of_every_entity_When_the_staging_fill_spans_several_statements()
   {
      var entities = await ArrangeEntitiesAsync(50);

      await ShouldReturnThePositionsOfTheUpsertAsync(entities, new MySqlBulkInsertOrUpdateOptions { MaxParametersPerStatement = 10 });

      var updated = await ActDbContext.BulkUpdateAsync(entities, new MySqlBulkUpdateOptions { MaxParametersPerStatement = 10 }, row => new { row.RowNumber, row.New.Id });

      updated.OrderBy(row => row.RowNumber).Should().Equal(entities.Select((entity, index) => new { RowNumber = index, entity.Id }));
   }

   [Fact]
   public async Task Should_return_the_position_of_every_entity_When_bulk_copy_fills_the_staging_table()
   {
      UseBulkCopy = true;
      var entities = await ArrangeEntitiesAsync(500);

      await ShouldReturnThePositionsOfTheUpsertAsync(entities, new MySqlBulkInsertOrUpdateOptions());
   }

   [Fact]
   public async Task Should_return_the_position_When_auto_increment_increment_is_not_1()
   {
      var fewEntities = await ArrangeEntitiesAsync(5);
      var manyEntities = await ArrangeEntitiesAsync(50);

      await WithAutoIncrementSettingsAsync(7, 3, async () =>
                                                 {
                                                    await ShouldReturnThePositionsOfTheUpsertAsync(fewEntities, new MySqlBulkInsertOrUpdateOptions());
                                                    await ShouldReturnThePositionsOfTheUpsertAsync(manyEntities, new MySqlBulkInsertOrUpdateOptions { MaxParametersPerStatement = 10 });
                                                 });
   }

   [Fact]
   public async Task Should_return_the_position_When_auto_increment_increment_is_not_1_and_bulk_copy_fills_the_staging_table()
   {
      UseBulkCopy = true;
      var entities = await ArrangeEntitiesAsync(500);

      await WithAutoIncrementSettingsAsync(7, 3, () => ShouldReturnThePositionsOfTheUpsertAsync(entities, new MySqlBulkInsertOrUpdateOptions()));
   }

   // MySQL numbers the rows irregularly with these settings, so the position cannot be calculated from the order value.
   // The limit of 40 parameters gives several rows per statement. With one row per statement, the settings (1, 2) give a regular numbering.
   [Theory]
   [InlineData(3, 5)]
   [InlineData(1, 2)]
   public async Task Should_return_the_position_When_auto_increment_offset_is_greater_than_auto_increment_increment(int increment, int offset)
   {
      const int maxParametersPerStatement = 40;
      var entities = await ArrangeEntitiesAsync(50);

      // Guards the test against a later change of the entity, because the position would be predictable with one row per statement.
      var numberOfColumns = ActDbContext.TestEntities.EntityType.GetFlattenedProperties().Count();
      (maxParametersPerStatement / numberOfColumns).Should().BeGreaterThan(1);

      await WithAutoIncrementSettingsAsync(increment, offset, () => ShouldReturnThePositionsOfTheUpsertAsync(entities, new MySqlBulkInsertOrUpdateOptions { MaxParametersPerStatement = maxParametersPerStatement }));
   }

   [Fact]
   public async Task Should_return_the_position_of_the_rows_of_a_TPH_hierarchy()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new MySqlBulkInsertOrUpdateOptions(), row => new { row.RowNumber, row.New });

      result.Select(row => row.RowNumber).Should().BeEquivalentTo(Enumerable.Range(0, shapes.Count));

      foreach (var row in result)
      {
         row.New.GetType().Should().Be(shapes[row.RowNumber].GetType());
         row.New.Should().BeEquivalentTo((object)shapes[row.RowNumber], options => options.PreferringRuntimeMemberTypes());
      }
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_RowNumber_is_read_and_a_key_property_of_the_upsert_is_nullable()
   {
      var entities = new[] { new TestEntityWithSqlDefaultValues { Id = _NEW_ID, Int = 1, String = "a", NullableInt = 1, NullableString = "x" } };
      var options = new MySqlBulkInsertOrUpdateOptions { KeyProperties = IEntityPropertiesProvider.Include<TestEntityWithSqlDefaultValues>(e => new { e.NullableInt, e.NullableString }) };

      var statements = await ExecuteAndCaptureAsync(async () =>
                                                    {
                                                       await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, options, row => row.RowNumber))
                                                                         .Should().ThrowAsync<NotSupportedException>()
                                                                         .WithMessage("*'TestEntityWithSqlDefaultValues.NullableInt' is nullable*");
                                                       await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, options, row => Position(row)))
                                                                         .Should().ThrowAsync<NotSupportedException>()
                                                                         .WithMessage("*'TestEntityWithSqlDefaultValues.NullableInt' is nullable*");
                                                    });

      statements.Should().BeEmpty();

      // Without RowNumber a nullable key is accepted.
      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => row.New.Id);

      result.Should().Equal(_NEW_ID);
   }

   [Fact]
   public async Task Should_return_a_result_per_input_entity_When_duplicate_keys_have_a_NULL_part_and_RowNumber_is_read()
   {
      await ArrangeEntityWithNullKeyPartAsync();

      // The key has a NULL part, so the unique index of the staging table accepts both rows.
      var entities = new[]
                     {
                        new TestEntityWithSqlDefaultValues { Id = _NEW_ID, Int = 10, String = "a", NullableInt = null, NullableString = "x" },
                        new TestEntityWithSqlDefaultValues { Id = _NEW_ID, Int = 20, String = "a", NullableInt = null, NullableString = "x" }
                     };

      var result = await ActDbContext.BulkUpdateAsync(entities, CreateNullableKeyOptions(), row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, Id = _EXISTING_ID },
                                        new { RowNumber = 1, Id = _EXISTING_ID }
                                     });
   }

   [Fact]
   public async Task Should_return_a_result_per_pair_When_two_new_entities_have_the_same_TEXT_key_and_RowNumber_is_read()
   {
      var entities = new[]
                     {
                        new TestEntity { Id = _NEW_ID, RequiredName = "same" },
                        new TestEntity { Id = _OTHER_ID, RequiredName = "same" }
                     };
      var options = new MySqlBulkInsertOrUpdateOptions { KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => e.RequiredName) };

      List<int> result = [];
      var statements = await ExecuteAndCaptureAsync(async () => result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => row.RowNumber));

      // A TEXT key has no unique index in the staging table, so both rows are inserted, and each of them matches both input entities.
      statements.Single(statement => statement.StartsWith("CREATE TEMPORARY TABLE", StringComparison.Ordinal)).Should().NotContain("UNIQUE");
      (await AssertDbContext.TestEntities.Select(e => e.Id).ToListAsync()).Should().BeEquivalentTo([_NEW_ID, _OTHER_ID]);
      result.Should().BeEquivalentTo([0, 0, 1, 1]);
   }

   [Fact]
   public async Task Should_return_a_result_per_input_entity_When_two_entities_with_the_same_TEXT_key_match_one_row_and_RowNumber_is_read()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "same", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        new TestEntity { Id = _NEW_ID, RequiredName = "same", Count = 2 },
                        new TestEntity { Id = _OTHER_ID, RequiredName = "same", Count = 2 }
                     };
      var options = new MySqlBulkInsertOrUpdateOptions { KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => e.RequiredName) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.RowNumber, row.New.Id, row.New.Count });

      result.Should().BeEquivalentTo([new { RowNumber = 0, Id = _EXISTING_ID, Count = 2 }, new { RowNumber = 1, Id = _EXISTING_ID, Count = 2 }]);
      (await AssertDbContext.TestEntities.SingleAsync()).Id.Should().Be(_EXISTING_ID);
   }

   [Fact]
   public async Task Should_keep_the_latest_committed_version_When_RowNumber_is_read()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, Name = "a", RequiredName = "Name", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      await using var transaction = await ActDbContext.Database.BeginTransactionAsync();

      // The first consistent read creates the snapshot of the REPEATABLE READ transaction.
      (await ActDbContext.TestEntities.AsNoTracking().SingleAsync()).Name.Should().Be("a");

      await ArrangeDbContext.TestEntities.ExecuteUpdateAsync(setters => setters.SetProperty(e => e.Name, "b"));

      var options = new MySqlBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Count) };
      var result = await ActDbContext.BulkUpdateAsync(new[] { new TestEntity { Id = _EXISTING_ID, Name = "a", RequiredName = "Name", Count = 1 } }, options, row => new { row.RowNumber, row.New.Name });

      await transaction.RollbackAsync();

      // The locking read returns the latest committed version, although the UPDATE did not change the row.
      result.Should().Equal(new { RowNumber = 0, Name = (string?)"b" });
   }

   [Fact]
   public async Task Should_return_an_empty_list_When_entities_is_empty_and_RowNumber_is_read()
   {
      var updated = await ActDbContext.BulkUpdateAsync(new List<TestEntity>(), new MySqlBulkUpdateOptions(), row => row.RowNumber);
      var upserted = await ActDbContext.BulkInsertOrUpdateAsync(new List<TestEntity>(), new MySqlBulkInsertOrUpdateOptions(), row => row.RowNumber);

      updated.Should().BeEmpty();
      upserted.Should().BeEmpty();
   }

   private async Task<TestEntity> ArrangeExistingEntityAsync()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      return new TestEntity { Id = _EXISTING_ID, RequiredName = "New", Count = 2 };
   }

   // Every second entity exists in the target, so the upsert updates and inserts rows.
   private async Task<TestEntity[]> ArrangeEntitiesAsync(int count)
   {
      var entities = Enumerable.Range(0, count).Select(index => new TestEntity { Id = Guid.NewGuid(), RequiredName = "New", Count = index }).ToArray();

      ArrangeDbContext.AddRange(entities.Where((_, index) => index % 2 == 1).Select(entity => new TestEntity { Id = entity.Id, RequiredName = "Old" }));
      await ArrangeDbContext.SaveChangesAsync();

      return entities;
   }

   private async Task ShouldReturnThePositionsOfTheUpsertAsync(TestEntity[] entities, MySqlBulkInsertOrUpdateOptions options)
   {
      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.RowNumber, row.New.Id });

      result.OrderBy(row => row.RowNumber).Should().Equal(entities.Select((entity, index) => new { RowNumber = index, entity.Id }));
   }

   // The variables belong to the session, so the connection stays open during the act.
   private async Task WithAutoIncrementSettingsAsync(int increment, int offset, Func<Task> act)
   {
      await ActDbContext.Database.OpenConnectionAsync();

      try
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"SET SESSION auto_increment_increment = {increment}, auto_increment_offset = {offset}");
         await act();
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync("SET SESSION auto_increment_increment = 1, auto_increment_offset = 1");
         await ActDbContext.Database.CloseConnectionAsync();
      }
   }

   // SaveChanges would replace NULL with the SQL default values of the columns; the bulk insert writes the values as they are.
   private async Task ArrangeEntityWithNullKeyPartAsync()
   {
      await ArrangeDbContext.BulkInsertAsync(new[] { new TestEntityWithSqlDefaultValues { Id = _EXISTING_ID, Int = 1, String = "a", NullableInt = null, NullableString = "x" } },
                                             new MySqlBulkInsertOptions());
   }

   private static MySqlBulkUpdateOptions CreateNullableKeyOptions()
   {
      return new MySqlBulkUpdateOptions
             {
                KeyProperties = IEntityPropertiesProvider.Include<TestEntityWithSqlDefaultValues>(e => new { e.NullableInt, e.NullableString }),
                PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntityWithSqlDefaultValues>(e => e.Int)
             };
   }

   private async Task<IReadOnlyList<string>> ExecuteAndCaptureAsync(Func<Task> act)
   {
      var countBeforeAct = ExecutedCommands.Count;

      await act();

      return ExecutedCommands.Skip(countBeforeAct).ToList();
   }

   private static bool IsSelect(string statement)
   {
      return statement.StartsWith("SELECT", StringComparison.Ordinal);
   }

   private static string GetStagingTableName(IReadOnlyList<string> statements)
   {
      const string prefix = "CREATE TEMPORARY TABLE `";
      var create = statements.Single(statement => statement.StartsWith(prefix, StringComparison.Ordinal));

      return create[prefix.Length..create.IndexOf('`', prefix.Length)];
   }

   private static TestEntity Describe(BulkOperationOutput<TestEntity> row)
   {
      return row.New;
   }

   private static int Position<T>(BulkOperationOutput<T> row)
      where T : class
   {
      return row.RowNumber;
   }

   private static Guid Throw(Guid id)
   {
      throw new InvalidOperationException("projection");
   }

   private sealed class DateOnlyEntity
   {
      public Guid Id { get; set; }
      public DateOnly Day { get; set; }
   }
}
