using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqliteBulkOperationExecutorTests;

public class BulkOperationOutputAsync : IntegrationTestsBase
{
   private static readonly Guid _EXISTING_ID = new("79DA4171-C90B-4A5D-B0B5-D0A1E1BDF966");
   private static readonly Guid _NEW_ID = new("3DAEA618-B732-4BCA-A5A1-D1E075022DEC");

   private readonly BulkStatementCapture _capture = new();

   public BulkOperationOutputAsync(ITestOutputHelper testOutputHelper, DbContextProviderFactoryFixture fixture)
      : base(testOutputHelper, fixture)
   {
      LoggerFactory.AddProvider(_capture);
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
                                                              new SqliteBulkInsertOrUpdateOptions(),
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

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => row.New);

      var inserted = result.Should().ContainSingle().Subject;
      inserted.Should().BeEquivalentTo(entity, options => options.Excluding(e => e.Parent).Excluding(e => e.Children));
      inserted.GetPrivateField().Should().Be(5);
   }

   [Fact]
   public async Task Should_request_only_the_columns_When_the_projection_reads_members()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => row.New.Count);

      result.Should().Equal(3);
      _capture.Statements.Should().ContainSingle().Which.Should().EndWith("RETURNING \"Count\";");
      GetReturningClause().Should().NotContain("\"RequiredName\"");
   }

   [Fact]
   public async Task Should_return_an_empty_list_When_entities_is_empty()
   {
      var result = await ActDbContext.BulkInsertOrUpdateAsync(new List<TestEntity>(), new SqliteBulkInsertOrUpdateOptions(), row => row.New.Id);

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
                                                      new SqliteBulkUpdateOptions(),
                                                      row => new { row.New.Id, row.New.Count });

      result.Should().BeEquivalentTo(new[] { new { Id = _EXISTING_ID, Count = 2 } });
   }

   [Fact]
   public async Task Should_throw_When_the_projection_reads_a_navigation()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();

      // The transaction of the caller is committed after the exception, so a statement that ran would be visible.
      await using (var transaction = await ActDbContext.Database.BeginTransactionAsync())
      {
         await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, new SqliteBulkInsertOrUpdateOptions(), row => row.New.Parent))
                           .Should().ThrowAsync<NotSupportedException>()
                           .WithMessage("'Parent' is not a scalar property*");

         await transaction.CommitAsync();
      }

      // The projection is validated before the first statement, so nothing was written.
      var loaded = await AssertDbContext.TestEntities.SingleAsync();
      loaded.Id.Should().Be(_EXISTING_ID);
      loaded.Count.Should().Be(1);
   }

   [Fact]
   public async Task Should_throw_in_BulkUpdate_When_the_projection_reads_a_navigation()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();

      // The transaction of the caller is committed after the exception, so a statement that ran would be visible.
      await using (var transaction = await ActDbContext.Database.BeginTransactionAsync())
      {
         await ActDbContext.Awaiting(ctx => ctx.BulkUpdateAsync(entities, new SqliteBulkUpdateOptions(), row => row.New.Parent))
                           .Should().ThrowAsync<NotSupportedException>()
                           .WithMessage("'Parent' is not a scalar property*");

         await transaction.CommitAsync();
      }

      // The projection is validated before the first statement, so nothing was written.
      var loaded = await AssertDbContext.TestEntities.SingleAsync();
      loaded.Id.Should().Be(_EXISTING_ID);
      loaded.Count.Should().Be(1);
   }

   [Fact]
   public async Task Should_return_only_the_inserted_rows_When_no_column_is_left_to_update()
   {
      var existingEntity = new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var newEntity = new TestEntity { Id = _NEW_ID, RequiredName = "Inserted", Count = 3 };
      var options = new SqliteBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => e.Id) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, options, row => row.New.Id);

      result.Should().Equal(_NEW_ID);

      // The statement does nothing for the existing row, so its execution for that row returns no row.
      var statement = _capture.Statements.Should().ContainSingle().Subject;
      var doNothingIndex = statement.IndexOf("DO" + Environment.NewLine + "\tNOTHING", StringComparison.Ordinal);
      doNothingIndex.Should().BeGreaterThan(-1);
      statement.IndexOf("RETURNING", StringComparison.Ordinal).Should().BeGreaterThan(doNothingIndex);
   }

   [Fact]
   public async Task Should_keep_the_written_rows_When_the_projection_throws_in_the_transaction_of_the_caller()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();

      // This test is the positive control of Should_throw_When_the_projection_reads_a_navigation: the same arrangement shows a statement that ran.
      await using (var transaction = await ActDbContext.Database.BeginTransactionAsync())
      {
         await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(entities, new SqliteBulkInsertOrUpdateOptions(), row => Throw(row.New.Id)))
                           .Should().ThrowAsync<InvalidOperationException>()
                           .WithMessage("projection");

         await transaction.CommitAsync();
      }

      // The projection throws for the row of the first statement, so the second statement does not run.
      var loaded = await AssertDbContext.TestEntities.SingleAsync();
      loaded.Id.Should().Be(_EXISTING_ID);
      loaded.Count.Should().Be(2);
   }

   [Fact]
   public async Task Should_return_the_concrete_types_of_a_TPH_hierarchy_with_a_concrete_base_type()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new SqliteBulkInsertOrUpdateOptions(), row => row.New);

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
      var options = new SqliteBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(shape => shape.Name) };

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

      var ids = await ActDbContext.BulkInsertOrUpdateAsync(documents, new SqliteBulkInsertOrUpdateOptions(), row => row.New.Id);

      ids.Should().BeEquivalentTo(documents.Select(document => document.Id));

      var whole = await ActDbContext.BulkInsertOrUpdateAsync(documents, new SqliteBulkInsertOrUpdateOptions(), row => row.New);

      whole.Should().BeEquivalentTo(documents.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      whole.Select(document => document.GetType()).Should().BeEquivalentTo(new[] { typeof(Invoice), typeof(Report) });
   }

   [Fact]
   public async Task Should_throw_When_the_projection_reads_a_navigation_besides_the_whole_entity()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => new { Entity = row.New, row.New.Parent }))
                        .Should().ThrowAsync<NotSupportedException>()
                        .WithMessage("'Parent' is not a scalar property*");
   }

   [Fact]
   public async Task Should_load_all_columns_When_the_projection_passes_the_row_to_a_method()
   {
      var entity = new TestEntity { Id = _NEW_ID, Name = "Name", RequiredName = "RequiredName", Count = 3 };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => Describe(row));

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

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, new SqliteBulkInsertOrUpdateOptions(), _ => 1);

      result.Should().Equal(1, 1);
   }

   [Fact]
   public async Task Should_return_the_concrete_types_When_BulkUpdate_updates_a_TPH_hierarchy()
   {
      ArrangeDbContext.AddRange(TphTestData.CreateShapes());
      await ArrangeDbContext.SaveChangesAsync();

      var shapes = TphTestData.CreateShapes();
      shapes.ForEach(shape => shape.Name += "_renamed");

      var result = await ActDbContext.BulkUpdateAsync(shapes, new SqliteBulkUpdateOptions(), row => row.New);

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

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new SqliteBulkInsertOrUpdateOptions(), row => ((Circle)row.New).Radius);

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
      var options = new SqliteBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Rectangle>(rectangle => rectangle.Name) };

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
      var options = new SqliteBulkInsertOrUpdateOptions { PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Name) };

      var result = await ActDbContext.BulkInsertOrUpdateAsync(entities, options, row => new { row.New.Id, row.New.Name });

      result.Should().HaveCount(2);
      result.Select(row => row.Id).Should().OnlyHaveUniqueItems().And.OnlyContain(id => id > 0);
      result.Select(row => row.Name).Should().BeEquivalentTo("a", "b");
   }

   [Fact]
   public async Task Should_use_the_transaction_of_the_caller_When_output_is_requested()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await using var transaction = await ActDbContext.Database.BeginTransactionAsync();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => row.New.Id);

      await transaction.RollbackAsync();

      result.Should().Equal(_NEW_ID);
      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_roll_back_When_the_projection_throws_and_the_executor_owns_the_transaction()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => Throw(row.New.Id)))
                        .Should().ThrowAsync<InvalidOperationException>()
                        .WithMessage("projection");

      // The executor starts its own transaction and commits it only after all rows were read.
      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_return_a_result_per_input_entity_When_two_input_entities_have_the_same_key()
   {
      ArrangeDbContext.Add(new TestEntity { Id = _EXISTING_ID, RequiredName = "Old", Count = 1 });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "First", Count = 2 },
                        new TestEntity { Id = _EXISTING_ID, RequiredName = "Second", Count = 3 }
                     };

      // SQLite executes one statement per input entity in input order, so the row is returned once per statement.
      var result = await ActDbContext.BulkUpdateAsync(entities, new SqliteBulkUpdateOptions(), row => row.New.Count);

      result.Should().Equal(2, 3);
   }

   [Fact]
   public async Task Should_return_the_position_of_the_input_entity_When_BulkInsertOrUpdate_is_used()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var existingEntity = entities[0];
      var newEntity = entities[1];

      var result = await ActDbContext.BulkInsertOrUpdateAsync(new[] { newEntity, existingEntity },
                                                              new SqliteBulkInsertOrUpdateOptions(),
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
      var existingEntity = entities[0];
      var missingEntity = entities[1];

      var result = await ActDbContext.BulkUpdateAsync(new[] { missingEntity, existingEntity }, new SqliteBulkUpdateOptions(), row => row.RowNumber);

      result.Should().Equal(1);
   }

   [Fact]
   public async Task Should_return_the_position_When_the_projection_passes_the_row_to_a_method()
   {
      var entities = await ArrangeExistingAndNewEntityAsync();
      var existingEntity = entities[0];
      var missingEntity = entities[1];
      var otherMissingEntity = new TestEntity { Id = new Guid("B6F0A7C1-2D3E-4F50-8A61-7C8D9E0F1A2B"), RequiredName = "Missing", Count = 4 };

      var result = await ActDbContext.BulkUpdateAsync(new[] { missingEntity, otherMissingEntity, existingEntity }, new SqliteBulkUpdateOptions(), row => Position(row));

      result.Should().Equal(2);
   }

   [Fact]
   public async Task Should_not_change_the_statement_When_RowNumber_is_read()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name", Count = 3 };

      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => row.New.Id);
      await ActDbContext.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => new { row.RowNumber, row.New.Id });

      _capture.Statements.Should().HaveCount(2);
      _capture.Statements[1].Should().Be(_capture.Statements[0]);
   }

   // The input holds the changed existing entity first and a new entity second.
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

   // The RETURNING clause is the last clause of the statement.
   private string GetReturningClause()
   {
      var statement = _capture.Statements.Should().ContainSingle(s => s.Contains("RETURNING", StringComparison.Ordinal)).Subject;

      return statement[statement.IndexOf("RETURNING", StringComparison.Ordinal)..];
   }

   private static TestEntity Describe(BulkOperationOutput<TestEntity> row)
   {
      return row.New;
   }

   private static int Position(BulkOperationOutput<TestEntity> row)
   {
      return row.RowNumber;
   }

   private static Guid Throw(Guid id)
   {
      throw new InvalidOperationException("projection");
   }
}
