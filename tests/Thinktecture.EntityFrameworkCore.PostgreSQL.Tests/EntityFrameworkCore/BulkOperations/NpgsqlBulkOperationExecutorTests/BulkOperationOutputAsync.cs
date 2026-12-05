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

   [Fact]
   public async Task Should_return_the_concrete_types_of_a_TPH_hierarchy_with_a_concrete_base_type()
   {
      var shapes = TphTestData.CreateShapes();

      var result = await ActDbContext.BulkInsertOrUpdateAsync(shapes, new NpgsqlBulkInsertOrUpdateOptions(), row => row.Inserted);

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
      var options = new NpgsqlBulkInsertOrUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<Shape>(shape => shape.Name) };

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

      var ids = await ActDbContext.BulkInsertOrUpdateAsync(documents, new NpgsqlBulkInsertOrUpdateOptions(), row => row.Inserted.Id);

      ids.Should().BeEquivalentTo(documents.Select(document => document.Id));

      var whole = await ActDbContext.BulkInsertOrUpdateAsync(documents, new NpgsqlBulkInsertOrUpdateOptions(), row => row.Inserted);

      whole.Should().BeEquivalentTo(documents.Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      whole.Select(document => document.GetType()).Should().BeEquivalentTo(new[] { typeof(Invoice), typeof(Report) });
   }

   [Fact]
   public async Task Should_throw_if_the_projection_reads_a_navigation_besides_the_whole_entity()
   {
      var entity = new TestEntity { Id = _NEW_ID, RequiredName = "Name" };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => new { Entity = row.Inserted, row.Inserted.Parent }))
                        .Should().ThrowAsync<NotSupportedException>()
                        .WithMessage("'Parent' is not a scalar property*");
   }
}
