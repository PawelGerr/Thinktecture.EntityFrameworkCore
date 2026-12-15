using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using Thinktecture.EntityFrameworkCore.TempTables;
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
   public async Task Should_return_the_inserted_and_the_updated_rows_When_BulkInsertOrUpdate_is_used()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.RequiredName = "New";
      existingEntity.Count = 2;
      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity },
                                                              new NpgsqlBulkInsertOrUpdateOptions(),
                                                              row => new { row.New.Id, row.New.RequiredName, row.New.Count });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { Id = _EXISTING_ID, RequiredName = "New", Count = 2 },
                                        new { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 }
                                     });
   }

   [Fact]
   public async Task Should_return_the_whole_entity_including_converted_properties_and_fields()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3, ConvertibleClass = new ConvertibleClass(42), PropertyWithBackingField = 7 };
      entity.SetPrivateField(5);

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New);

      var inserted = result.Should().ContainSingle().Subject;
      inserted.Should().BeEquivalentTo(entity, options => options.Excluding(e => e.Parent).Excluding(e => e.Children));
      inserted.GetPrivateField().Should().Be(5);
   }

   [Fact]
   public async Task Should_request_only_the_columns_When_the_projection_reads_members()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New.Count);

      result.Should().Equal(3);

      ExecutedCommands.Should().Contain(command => command.Contains("RETURNING \"Count\"", StringComparison.Ordinal))
                      .And.NotContain(command => command.Contains("RETURNING \"Id\"", StringComparison.Ordinal));
   }

   [Fact]
   public async Task Should_return_an_empty_list_When_entities_is_empty()
   {
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new List<TestEntity>(), new NpgsqlBulkInsertOrUpdateOptions(), row => row.New.Id);

      result.Should().BeEmpty();
   }

   [Fact]
   public async Task Should_return_only_the_updated_rows_When_BulkUpdate_is_used()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 2;
      var missingEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Missing", Count = 9 };

      var result = await ActDbContext.BulkUpdateAsync(new[] { existingEntity, missingEntity },
                                                      new NpgsqlBulkUpdateOptions(),
                                                      row => new { row.New.Id, row.New.Count });

      result.Should().BeEquivalentTo(new[] { new { Id = _EXISTING_ID, Count = 2 } });
   }

   [Fact]
   public async Task Should_throw_When_the_projection_reads_a_navigation()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };
      // InitializeAsync shares the interceptor and executes statements, so the statements are counted before the act.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New.Parent))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("'Parent' is not a scalar property*");

      // The projection is validated before the first statement.
      ExecutedCommands.Should().HaveCount(commandCount);
   }

   [Fact]
   public async Task Should_throw_in_BulkUpdate_When_the_projection_reads_a_navigation()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };
      // InitializeAsync shares the interceptor and executes statements, so the statements are counted before the act.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ctx.Awaiting(c => c.BulkUpdateAsync(new[] { entity }, new NpgsqlBulkUpdateOptions(), row => row.New.Parent))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("'Parent' is not a scalar property*");

      // The projection is validated before the first statement.
      ExecutedCommands.Should().HaveCount(commandCount);
   }

   [Fact]
   public async Task Should_return_the_concrete_types_of_a_TPH_hierarchy_with_a_concrete_base_type()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New);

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
      var options = new NpgsqlBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(shape => shape.Name) };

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

      var ids = await ActDbContext.BulkInsertOrUpdateAsync(documents, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New.Id);

      ids.Should().BeEquivalentTo(documents.Select(document => document.Id));

      var whole = await ActDbContext.BulkInsertOrUpdateAsync(documents, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New);

      whole.Should().BeEquivalentTo(documents.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      whole.Select(document => document.GetType()).Should().BeEquivalentTo(new[] { typeof(Invoice), typeof(Report) });
   }

   [Fact]
   public async Task Should_throw_When_the_projection_reads_a_navigation_besides_the_whole_entity()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => new { Entity = row.New, row.New.Parent }))
                        .Should().ThrowAsync<NotSupportedException>()
                        .WithMessage("'Parent' is not a scalar property*");
   }

   [Fact]
   public async Task Should_return_only_the_inserted_rows_When_ConflictDoNothing_is_set()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity },
                                                              new NpgsqlBulkInsertOrUpdateOptions { ConflictDoNothing = true },
                                                              row => row.New.Id);

      result.Should().Equal(_NEW_ID);
   }

   [Fact]
   public async Task Should_return_only_the_inserted_rows_When_no_column_is_left_to_update()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };
      var options = new NpgsqlBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Id) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, options, row => row.New.Id);

      result.Should().Equal(_NEW_ID);

      var statement = GetReturningStatement();
      var doNothingIndex = statement.IndexOf("DO NOTHING", StringComparison.Ordinal);
      doNothingIndex.Should().BeGreaterThan(-1);
      statement.IndexOf("RETURNING", StringComparison.Ordinal).Should().BeGreaterThan(doNothingIndex);
   }

   [Fact]
   public async Task Should_load_all_columns_When_the_projection_passes_the_row_to_a_method()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => Describe(row));

      result.Should().ContainSingle().Which.Should().BeEquivalentTo(entity, o => o.Excluding(e => e.Parent).Excluding(e => e.Children));
      GetReturningClause().Should().Contain("\"RequiredName\"");
   }

   [Fact]
   public async Task Should_return_a_result_per_row_When_the_projection_reads_no_member()
   {
      var entities = new[]
                     {
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "First" },
                        new TestEntity { Id = _NEW_ID, RequiredName = "Second" }
                     };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions(), _ => 1);

      result.Should().Equal(1, 1);
   }

   [Fact]
   public async Task Should_qualify_the_returned_columns_When_BulkUpdate_is_used()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 2;

      var result = await ActDbContext.BulkUpdateAsync(new[] { existingEntity }, new NpgsqlBulkUpdateOptions(), row => row.New.Count);

      result.Should().Equal(2);
      GetReturningStatement().Should().Contain("RETURNING d.\"Count\"");
   }

   [Fact]
   public async Task Should_return_the_concrete_types_When_BulkUpdate_updates_a_TPH_hierarchy()
   {
      ArrangeDbContext.AddRange(TphTestData.CreateShapes());
      await ArrangeDbContext.SaveChangesAsync();

      var shapes = TphTestData.CreateShapes();
      shapes.ForEach(shape => shape.Name += "_renamed");

      var result = await ActDbContext.BulkUpdateAsync(shapes, new NpgsqlBulkUpdateOptions(), row => row.New);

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

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new NpgsqlBulkInsertOrUpdateOptions(), row => ((Circle)row.New).Radius);

      result.Should().BeEquivalentTo([3, 7]);
      // The cast uses the whole entity, so the discriminator decides the type.
      GetReturningClause().Should().Contain("\"Discriminator\"")
                          .And.Contain("\"Radius\"");
   }

   [Fact]
   public async Task Should_return_T_When_the_stored_row_has_a_sibling_type()
   {
      ArrangeDbContext.Add(new Circle { Id = TphTestData.C1Id, Name = "c1", Radius = 3, Color = "red" });
      await ArrangeDbContext.SaveChangesAsync();

      var input = new Rectangle { Id = TphTestData.C1Id, Name = "renamed" };
      var options = new NpgsqlBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Rectangle>(rectangle => rectangle.Name) };

      var result = await ActDbContext.BulkUpdateAsync(new[] { input }, options, row => row.New);

      var rectangle = result.Should().ContainSingle().Subject;
      rectangle.GetType().Should().Be(typeof(Rectangle));
      rectangle.Name.Should().Be("renamed");
   }

   [Fact]
   public async Task Should_return_the_generated_identity_When_rows_are_inserted()
   {
      var entities = new[]
                     {
                        new TestEntityWithAutoIncrement { Name = "a" },
                        new TestEntityWithAutoIncrement { Name = "b" }
                     };
      var options = new NpgsqlBulkInsertOrUpdateOptions { PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Name) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.New.Id, row.New.Name });

      result.Should().HaveCount(2);
      result.Select(row => row.Id).Should().OnlyHaveUniqueItems().And.OnlyContain(id => id > 0);
      result.Select(row => row.Name).Should().BeEquivalentTo("a", "b");
   }

   [Fact]
   public async Task Should_return_the_rows_When_KeyProperties_is_not_the_primary_key()
   {
      var first = new TestEntity { Id = _EXISTING_ID, RequiredName = "first", Count = 1 };
      var second = new TestEntity { Id = _NEW_ID, RequiredName = "second", Count = 2 };
      ArrangeDbContext.AddRange(first, second);
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        new TestEntity { Id = new Guid("6B1C3E8A-2F4D-4A7B-9C5E-1D2F3A4B5C01"), RequiredName = "first", Count = 10 },
                        new TestEntity { Id = new Guid("6B1C3E8A-2F4D-4A7B-9C5E-1D2F3A4B5C02"), RequiredName = "second", Count = 20 }
                     };
      var options = new NpgsqlBulkUpdateOptions
                    {
                       KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => e.RequiredName),
                       PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Count)
                    };

      var result = await ActDbContext.BulkUpdateAsync(entities, options, row => row.New.Id);

      result.Should().BeEquivalentTo([_EXISTING_ID, _NEW_ID]);
   }

   [Fact]
   public async Task Should_keep_the_written_rows_When_the_projection_throws()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => Throw(row.New.Id)))
                        .Should().ThrowAsync<InvalidOperationException>()
                        .WithMessage("projection");

      // The PostgreSQL executor opens no transaction, so the statement is committed on its own.
      (await AssertDbContext.TestEntities.SingleAsync()).Id.Should().Be(_NEW_ID);
   }

   [Fact]
   public async Task Should_throw_error_21000_When_two_input_entities_have_the_same_key_in_an_upsert()
   {
      var entities = new[]
                     {
                        new TestEntity { Id = _NEW_ID, RequiredName = "First", Count = 2 },
                        new TestEntity { Id = _NEW_ID, RequiredName = "Second", Count = 3 }
                     };

      // The staging temp table has no primary key, so both rows reach the statement.
      (await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New.Id))
                         .Should().ThrowAsync<PostgresException>())
         .Which.SqlState.Should().Be("21000");

      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_return_the_row_once_When_two_input_entities_have_the_same_key_in_a_bulk_update()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "First", Count = 2 },
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "Second", Count = 3 }
                     };

      // UPDATE ... FROM updates the row once with one of the joined rows.
      var result = await ActDbContext.BulkUpdateAsync(entities, new NpgsqlBulkUpdateOptions(), row => row.New.Id);

      result.Should().Equal(_EXISTING_ID);
   }

   [Fact]
   public async Task Should_use_the_transaction_of_the_caller_When_output_is_requested()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await using var transaction = await ActDbContext.Database.BeginTransactionAsync();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New.Id);

      await transaction.RollbackAsync();

      result.Should().Equal(_NEW_ID);
      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_return_the_position_of_the_input_entity_When_BulkInsertOrUpdate_is_used()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entities[1], entities[0] },
                                                              new NpgsqlBulkInsertOrUpdateOptions(),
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
      var entities = await ArrangeExistingAndNewEntityAsync();

      var result = await ActDbContext.BulkUpdateAsync(new[] { entities[1], entities[0] },
                                                      new NpgsqlBulkUpdateOptions(),
                                                      row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(new[] { new { RowNumber = 1, Id = _EXISTING_ID } });
   }

   [Fact]
   public async Task Should_return_the_position_When_the_projection_passes_the_row_to_a_method()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var reversedEntities = new[] { entities[1], entities[0] };

      var updateResult = await ActDbContext.BulkUpdateAsync(reversedEntities, new NpgsqlBulkUpdateOptions(), row => Position(row));

      updateResult.Should().Equal(1);

      var upsertResult = await ActDbContext.BulkInsertOrUpdateAsync(reversedEntities, new NpgsqlBulkInsertOrUpdateOptions(), row => Position(row));

      upsertResult.Should().BeEquivalentTo([0, 1]);
   }

   [Fact]
   public async Task Should_stage_the_position_as_an_identity_column_only_When_the_projection_reads_it()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();

      await ActDbContext.BulkUpdateAsync(entities, new NpgsqlBulkUpdateOptions(), row => row.New.Id);
      await ActDbContext.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New.Id);

      ExecutedCommands.Should().NotContain(command => command.Contains("__ThinktectureRowNumber", StringComparison.Ordinal));

      await ActDbContext.BulkUpdateAsync(entities, new NpgsqlBulkUpdateOptions(), row => new { row.RowNumber, row.New.Id });

      ExecutedCommands.Should().ContainSingle(command => command.Contains("CREATE TEMP TABLE", StringComparison.Ordinal)
                                                         && command.Contains("\"__ThinktectureRowNumber\" integer GENERATED ALWAYS AS IDENTITY (START WITH 0 MINVALUE 0 CYCLE)", StringComparison.Ordinal))
                      .And.ContainSingle(command => command.EndsWith("RETURNING d.\"Id\", s.\"__ThinktectureRowNumber\";", StringComparison.Ordinal))
                      .And.NotContain(command => command.Contains("ALTER TABLE", StringComparison.Ordinal));
   }

   [Theory]
   [InlineData(MomentOfNpgsqlPrimaryKeyCreation.BeforeBulkInsert)]
   [InlineData(MomentOfNpgsqlPrimaryKeyCreation.AfterBulkInsert)]
   public async Task Should_return_the_position_When_the_staging_table_has_a_primary_key(MomentOfNpgsqlPrimaryKeyCreation momentOfPrimaryKeyCreation)
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var options = new NpgsqlBulkInsertOrUpdateOptions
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
      ExecutedCommands.Should().ContainSingle(command => command.Contains("PRIMARY KEY (", StringComparison.Ordinal) && command.Contains("\"TestEntities_1\"", StringComparison.Ordinal));
   }

   [Fact]
   public async Task Should_join_the_returned_rows_to_the_staging_table_When_an_upsert_reads_RowNumber()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.RowNumber);

      GetReturningStatement().Should().StartWith("WITH \"__ThinktectureBulkOperationOutput\"")
                             .And.Contain("ON CONFLICT")
                             .And.Contain("LEFT JOIN")
                             .And.Contain("= s.\"Id\"")
                             .And.NotContain("IS NOT DISTINCT FROM");
   }

   [Fact]
   public async Task Should_return_the_position_of_the_inserted_rows_When_no_column_is_left_to_update()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var options = new NpgsqlBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Id) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.RowNumber, row.New.Id });

      result.Should().Equal(new { RowNumber = 1, Id = _NEW_ID });
      GetReturningStatement().Should().StartWith("WITH \"__ThinktectureBulkOperationOutput\"")
                             .And.MatchRegex("DO NOTHING\\s+RETURNING")
                             .And.Contain("LEFT JOIN");
   }

   [Fact]
   public async Task Should_return_the_position_When_the_upsert_matches_on_several_key_columns()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "same", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      // Each key part alone matches two input entities.
      var entities = new[]
                     {
                        new TestEntity { Id = _NEW_ID, RequiredName = "same", Count = 2 },
                        new TestEntity { Id = new Guid("6B1C3E8A-2F4D-4A7B-9C5E-1D2F3A4B5C03"), RequiredName = "other", Count = 1 },
                        new TestEntity { Id = new Guid("6B1C3E8A-2F4D-4A7B-9C5E-1D2F3A4B5C04"), RequiredName = "same", Count = 1, Name = "Changed" }
                     };
      var options = new NpgsqlBulkInsertOrUpdateOptions
                    {
                       KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => new { e.RequiredName, e.Count }),
                       PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Name)
                    };

      // The rollback at the end of the test removes the index.
      await using var transaction = await ActDbContext.Database.BeginTransactionAsync();
      await ActDbContext.Database.ExecuteSqlRawAsync($"""CREATE UNIQUE INDEX "UX_TestEntities_Position" ON "{Schema}"."TestEntities" ("RequiredName", "Count")""");

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, entities[0].Id },
                                        new { RowNumber = 1, entities[1].Id },
                                        new { RowNumber = 2, Id = _EXISTING_ID }
                                     });
   }

   [Fact]
   public async Task Should_return_the_position_of_every_entity_When_many_entities_are_written()
   {
      var entities = Enumerable.Range(0, 1_000).Select(i => new TestEntity { Id = Guid.NewGuid(), RequiredName = "Name", Count = i }).ToList();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions(), row => new { row.RowNumber, row.New.Id });

      result.Should().HaveCount(entities.Count);
      result.Select(row => row.RowNumber).Should().OnlyHaveUniqueItems();
      result.Should().OnlyContain(row => entities[row.RowNumber].Id == row.Id);
   }

   [Fact]
   public async Task Should_return_the_position_of_the_rows_of_a_TPH_hierarchy()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new NpgsqlBulkInsertOrUpdateOptions(), row => new { row.RowNumber, row.New });

      result.Select(row => row.RowNumber).Should().BeEquivalentTo(Enumerable.Range(0, shapes.Count));

      foreach (var row in result)
      {
         row.New.GetType().Should().Be(shapes[row.RowNumber].GetType());
         row.New.Should().BeEquivalentTo((object)shapes[row.RowNumber], options => options.PreferringRuntimeMemberTypes());
      }
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_RowNumber_is_read_and_a_key_column_is_not_inserted()
   {
      var entities = new[] { new TestEntityWithAutoIncrement { Name = "a" } };
      var options = new NpgsqlBulkInsertOrUpdateOptions { PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Name) };
      // InitializeAsync shares the interceptor and executes statements, so the statements are counted before the act.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(entities, options, row => new { row.RowNumber, row.New.Id }))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("*'RowNumber'*'TestEntityWithAutoIncrement.Id' is not inserted*row.New*");
      await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(entities, options, row => Position(row)))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("*'TestEntityWithAutoIncrement.Id' is not inserted*");

      ExecutedCommands.Should().HaveCount(commandCount);
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_RowNumber_is_read_and_a_key_property_of_the_upsert_is_nullable()
   {
      var entities = new[] { new TestEntityWithSqlDefaultValues { Id = _NEW_ID, NullableInt = 1, String = "value" } };
      var options = new NpgsqlBulkInsertOrUpdateOptions { KeyProperties = IEntityPropertiesProvider.Include<TestEntityWithSqlDefaultValues>(e => e.NullableInt) };
      // InitializeAsync shares the interceptor and executes statements, so the statements are counted before the act.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(entities, options, row => row.RowNumber))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("*'TestEntityWithSqlDefaultValues.NullableInt' is nullable*");
      await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(entities, options, row => Position(row)))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("*'TestEntityWithSqlDefaultValues.NullableInt' is nullable*");

      ExecutedCommands.Should().HaveCount(commandCount);

      // Without RowNumber a nullable key is accepted. The statement runs and fails only because the table has no unique index on the column (error 42P10).
      (await ctx.Awaiting(c => c.BulkInsertOrUpdateAsync(entities, options, row => row.New.Id))
                .Should().ThrowAsync<PostgresException>())
         .Which.SqlState.Should().Be("42P10");
   }

   [Fact]
   public async Task Should_return_the_position_When_BulkUpdate_matches_on_a_nullable_key()
   {
      var first = new TestEntityWithSqlDefaultValues { Id = _EXISTING_ID, NullableInt = null, NullableString = "key", String = "Old" };
      var second = new TestEntityWithSqlDefaultValues { Id = _NEW_ID, NullableInt = 1, NullableString = null, String = "Old" };
      // SaveChanges replaces null with the default value of the column, the bulk insert writes NULL.
      await ArrangeDbContext.BulkInsertAsync(new[] { first, second });

      var entities = new[]
                     {
                        new TestEntityWithSqlDefaultValues { NullableInt = 2, NullableString = null, String = "Missing" },
                        new TestEntityWithSqlDefaultValues { NullableInt = 1, NullableString = null, String = "Second" },
                        new TestEntityWithSqlDefaultValues { NullableInt = null, NullableString = "key", String = "First" }
                     };
      var options = new NpgsqlBulkUpdateOptions
                    {
                       KeyProperties = IEntityPropertiesProvider.Include<TestEntityWithSqlDefaultValues>(e => new { e.NullableInt, e.NullableString }),
                       PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntityWithSqlDefaultValues>(e => e.String)
                    };

      var result = await ActDbContext.BulkUpdateAsync(entities, options, row => new { row.RowNumber, row.New.Id, row.New.String });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 1, Id = _NEW_ID, String = "Second" },
                                        new { RowNumber = 2, Id = _EXISTING_ID, String = "First" }
                                     });
   }

   [Fact]
   public async Task Should_return_the_written_row_for_every_input_entity_with_its_key_When_ConflictDoNothing_skips_a_duplicate_key()
   {
      var entities = new[]
                     {
                        new TestEntity { Id = _NEW_ID, RequiredName = "First" },
                        new TestEntity { Id = _NEW_ID, RequiredName = "Second" }
                     };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities,
                                                              new NpgsqlBulkInsertOrUpdateOptions { ConflictDoNothing = true },
                                                              row => new { row.RowNumber, row.New.RequiredName });

      var writtenRow = await AssertDbContext.TestEntities.SingleAsync();
      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, writtenRow.RequiredName },
                                        new { RowNumber = 1, writtenRow.RequiredName }
                                     });
   }

   [Fact]
   public async Task Should_return_one_position_When_two_input_entities_have_the_same_key_in_a_bulk_update()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "First", Count = 2 },
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "Second", Count = 3 }
                     };

      var result = await ActDbContext.BulkUpdateAsync(entities, new NpgsqlBulkUpdateOptions(), row => new { row.RowNumber, row.New.RequiredName });

      // PostgreSQL does not define which of the two entities updates the row.
      var row = result.Should().ContainSingle().Subject;
      row.RowNumber.Should().BeOneOf(0, 1);
      row.RequiredName.Should().Be(entities[row.RowNumber].RequiredName);
   }

   [Fact]
   public async Task Should_throw_InvalidOperationException_after_the_write_When_a_trigger_changes_the_key_of_an_inserted_row()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      try
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"""
            CREATE FUNCTION "{Schema}"."ChangeTestEntityId"() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
               NEW."Id" := gen_random_uuid();
               RETURN NEW;
            END $$;
            CREATE TRIGGER "ChangeTestEntityId" BEFORE INSERT ON "{Schema}"."TestEntities"
            FOR EACH ROW EXECUTE FUNCTION "{Schema}"."ChangeTestEntityId"();
            """);

         await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.RowNumber))
                           .Should().ThrowAsync<InvalidOperationException>()
                           .WithMessage("*RowNumber*");
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"""
            DROP TRIGGER IF EXISTS "ChangeTestEntityId" ON "{Schema}"."TestEntities";
            DROP FUNCTION IF EXISTS "{Schema}"."ChangeTestEntityId"();
            """);
      }

      // The PostgreSQL executor opens no transaction, so the row stays written.
      (await AssertDbContext.TestEntities.SingleAsync()).Id.Should().NotBe(_NEW_ID);
   }

   [Fact]
   public async Task Should_restart_the_position_When_the_staging_table_is_reused()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var options = CreateOptionsForReusedStagingTable();

      // The temp table survives between the calls, because the connection stays open.
      await ActDbContext.Database.OpenConnectionAsync();
      await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => row.RowNumber);

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.RowNumber, row.New.Id });

      result.Should().BeEquivalentTo(new[]
                                     {
                                        new { RowNumber = 0, Id = _EXISTING_ID },
                                        new { RowNumber = 1, Id = _NEW_ID }
                                     });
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
      (await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, options, row => row.RowNumber))
                         .Should().ThrowAsync<PostgresException>()
                         .WithMessage("*__ThinktectureRowNumber*"))
         .Which.SqlState.Should().Be("42703");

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
      var columns = await ActDbContext.GetTempTableColumns("TestEntities_1").ToListAsync();
      columns.Should().Contain(column => column.ColumnName == "__ThinktectureRowNumber");
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_a_column_has_the_reserved_name()
   {
      ConfigureModel = builder => builder.Entity<TestEntity>().Property(e => e.Count).HasColumnName("__ThinktectureRowNumber");

      var entities = new[] { new TestEntity { Id = _NEW_ID, RequiredName = "Name" } };
      // InitializeAsync shares the interceptor and executes statements, so the statements are counted before the act.
      var ctx = ActDbContext;
      var commandCount = ExecutedCommands.Count;

      await ShouldThrowAsync(c => c.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions(), row => row.RowNumber));
      await ShouldThrowAsync(c => c.BulkUpdateAsync(entities, new NpgsqlBulkUpdateOptions(), row => row.RowNumber));

      ExecutedCommands.Should().HaveCount(commandCount);

      // Without RowNumber the name is not reserved. The statement runs and fails only because the table of the test database has no such column.
      await ShouldReachTheDatabaseAsync(ctx, c => c.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New.Id));
      await ShouldReachTheDatabaseAsync(ctx, c => c.BulkUpdateAsync(entities, new NpgsqlBulkUpdateOptions(), row => row.New.Id));

      async Task ShouldThrowAsync(Func<TestDbContext, Task> act)
      {
         await ctx.Awaiting(act).Should().ThrowAsync<NotSupportedException>().WithMessage("*'__ThinktectureRowNumber'*");
      }
   }

   [Fact]
   public async Task Should_accept_a_column_whose_name_differs_from_the_reserved_name_only_by_case()
   {
      ConfigureModel = builder => builder.Entity<TestEntity>().Property(e => e.Count).HasColumnName("__thinktecturerownumber");

      var entities = new[] { new TestEntity { Id = _NEW_ID, RequiredName = "Name" } };

      // The staging table gets both columns. The statement fails only because the table of the test database has no such column.
      await ShouldReachTheDatabaseAsync(ActDbContext, c => c.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions(), row => row.RowNumber));
      await ShouldReachTheDatabaseAsync(ActDbContext, c => c.BulkUpdateAsync(entities, new NpgsqlBulkUpdateOptions(), row => row.RowNumber));
   }

   private static async Task ShouldReachTheDatabaseAsync(TestDbContext ctx, Func<TestDbContext, Task> act)
   {
      // Error 42703: undefined column.
      (await ctx.Awaiting(act).Should().ThrowAsync<PostgresException>().WithMessage("*__thinktecturerownumber*"))
         .Which.SqlState.Should().Be("42703");
   }

   private static NpgsqlBulkInsertOrUpdateOptions CreateOptionsForReusedStagingTable()
   {
      return new NpgsqlBulkInsertOrUpdateOptions { TempTableOptions = { DropTableOnDispose = false, TruncateTableIfExists = true } };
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

   private string GetReturningStatement()
   {
      return ExecutedCommands.Should().ContainSingle(command => command.Contains("RETURNING", StringComparison.Ordinal)).Subject;
   }

   // Returns the statement from its RETURNING clause on. In an upsert with RowNumber, the join to the staging table follows the clause.
   private string GetReturningClause()
   {
      var statement = GetReturningStatement();

      return statement[statement.IndexOf("RETURNING", StringComparison.Ordinal)..];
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
}
