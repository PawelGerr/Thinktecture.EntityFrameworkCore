using Microsoft.Data.SqlClient;
using Thinktecture.EntityFrameworkCore.BulkOperations;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.Extensions.DbContextExtensionsTests;

// ReSharper disable InconsistentNaming
public class BulkInsertIntoTempTableAsync : IntegrationTestsBase
{
   public BulkInsertIntoTempTableAsync(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_insert_keyless_type()
   {
      ConfigureModel = builder => builder.ConfigureTempTableEntity<CustomTempTable>(typeBuilder => typeBuilder.Property(t => t.Column2).HasMaxLength(100).IsRequired());

      var entities = new List<CustomTempTable> { new(1, "value") };
      await using var query = await ActDbContext.BulkInsertIntoTempTableAsync(entities);

      var tempTable = await query.Query.ToListAsync();
      tempTable.Should().BeEquivalentTo(new[] { new CustomTempTable(1, "value") });
   }

   [Fact]
   public async Task Should_insert_keyless_type_into_non_empty_temp_table()
   {
      // Arrange
      ConfigureModel = builder => builder.ConfigureTempTableEntity<CustomTempTable>(typeBuilder => typeBuilder.Property(t => t.Column2).HasMaxLength(100).IsRequired());

      var entities = new List<CustomTempTable> { new(1, "value") };
      await using var query = await ActDbContext.BulkInsertIntoTempTableAsync(entities);

      // Act
      await ActDbContext.BulkInsertIntoTempTableAsync(new List<CustomTempTable> { new(2, "value2") }, query);

      // Assert
      var tempTable = await query.Query.ToListAsync();
      tempTable.Should().BeEquivalentTo([new CustomTempTable(1, "value"), new CustomTempTable(2, "value2")]);
   }

   [Fact]
   public async Task Should_insert_entityType_without_touching_real_table()
   {
      var entity = new TestEntity
                   {
                      Id = new Guid("577BFD36-21BC-4F9E-97B4-367B8F29B730"),
                      Name = "Name",
                      RequiredName = "RequiredName",
                      Count = 42,
                      ConvertibleClass = new ConvertibleClass(43)
                   };
      ArrangeDbContext.TestEntities.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new List<TestEntity> { entity };
      await using var query = await ActDbContext.BulkInsertIntoTempTableAsync(entities);

      var tempTable = await query.Query.ToListAsync();
      tempTable.Should().BeEquivalentTo(new[]
                                        {
                                           new TestEntity
                                           {
                                              Id = new Guid("577BFD36-21BC-4F9E-97B4-367B8F29B730"),
                                              Name = "Name",
                                              RequiredName = "RequiredName",
                                              Count = 42,
                                              ConvertibleClass = new ConvertibleClass(43)
                                           }
                                        });
   }

   [Fact]
   public async Task Should_insert_entityType_without_required_fields_if_excluded_and_with_UsePropertiesToInsertForTempTableCreation()
   {
      var entity = new TestEntity
                   {
                      Id = new Guid("577BFD36-21BC-4F9E-97B4-367B8F29B730")
                   };
      var entities = new List<TestEntity> { entity };
      await using var query = await ActDbContext.BulkInsertIntoTempTableAsync(entities, new SqlServerTempTableBulkInsertOptions
                                                                                        {
                                                                                           PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntity>(e => e.Id),
                                                                                           Advanced = { UsePropertiesToInsertForTempTableCreation = true }
                                                                                        });

      var tempTable = await query.Query.Select(t => new { t.Id }).ToListAsync();
      tempTable.Should().BeEquivalentTo(new[]
                                        {
                                           new { Id = new Guid("577BFD36-21BC-4F9E-97B4-367B8F29B730") }
                                        });
   }

   [Fact]
   public async Task Should_insert_entityType_without_required_fields_if_excluded_and_without_UsePropertiesToInsertForTempTableCreation()
   {
      var entity = new TestEntity
                   {
                      Id = new Guid("577BFD36-21BC-4F9E-97B4-367B8F29B730")
                   };
      var entities = new List<TestEntity> { entity };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertIntoTempTableAsync(entities, new SqlServerTempTableBulkInsertOptions
                                                                                     {
                                                                                        PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntity>(e => e.Id),
                                                                                        Advanced = { UsePropertiesToInsertForTempTableCreation = false }
                                                                                     }))
                        .Should().ThrowAsync<SqlException>().WithMessage("*column does not allow nulls*");
   }

   [Fact]
   public async Task Should_return_disposable_query()
   {
      await using var tempTableQuery = await ActDbContext.BulkInsertIntoTempTableAsync(Array.Empty<TestEntity>());
      var query = tempTableQuery.Query;
      tempTableQuery.Dispose();

      await query.Awaiting(q => q.ToListAsync())
                 .Should().ThrowAsync<SqlException>().WithMessage("Invalid object name '#TestEntities_1'.");
   }

   [Fact]
   public async Task Should_return_detached_entities_for_entities_with_a_primary_key()
   {
      var testEntity = new TestEntity
                       {
                          Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"),
                          RequiredName = "Name1"
                       };

      await using var tempTable = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity });

      var entities = await tempTable.Query.ToListAsync();

      ActDbContext.Entry(entities[0]).State.Should().Be(EntityState.Detached);
   }

   [Fact]
   public async Task Should_not_mess_up_temp_tables_with_alternating_requests_without_disposing_previous_one()
   {
      var testEntity1 = new TestEntity
                        {
                           Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"),
                           RequiredName = "Name1"
                        };
      var testEntity2 = new TestEntity
                        {
                           Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"),
                           RequiredName = "Name2"
                        };

      await using var tempTable1_1 = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity1 });
      await using var tempTable2_1 = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity2 });
      await using var tempTable1_2 = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity1 });
      await using var tempTable2_2 = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity2 });

      tempTable1_1.Query.ToList().Should().BeEquivalentTo(new[] { testEntity1 });
      tempTable1_2.Query.ToList().Should().BeEquivalentTo(new[] { testEntity1 });
      tempTable2_1.Query.ToList().Should().BeEquivalentTo(new[] { testEntity2 });
      tempTable2_2.Query.ToList().Should().BeEquivalentTo(new[] { testEntity2 });
   }

   [Fact]
   public async Task Should_not_mess_up_temp_tables_with_alternating_requests_with_disposing_previous_one()
   {
      var testEntity1 = new TestEntity
                        {
                           Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"),
                           RequiredName = "Name1"
                        };
      var testEntity2 = new TestEntity
                        {
                           Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"),
                           RequiredName = "Name2"
                        };

      await using (var tempTable1 = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity1 }))
      await using (var tempTable2 = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity2 }))
      {
         tempTable1.Query.ToList().Should().BeEquivalentTo(new[] { testEntity1 });
         tempTable2.Query.ToList().Should().BeEquivalentTo(new[] { testEntity2 });
      }

      await using (var tempTable1 = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity1 }))
      await using (var tempTable2 = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity2 }))
      {
         tempTable1.Query.ToList().Should().BeEquivalentTo(new[] { testEntity1 });
         tempTable2.Query.ToList().Should().BeEquivalentTo(new[] { testEntity2 });
      }
   }

   [Fact]
   public async Task Should_properly_join_real_table_with_temp_table()
   {
      var realEntity = new TestEntity
                       {
                          Id = new Guid("C0A98E8F-2715-4764-A02E-033FF5278B9B"),
                          RequiredName = "Name1"
                       };
      ArrangeDbContext.Add(realEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var tempEntity = new TestEntity
                       {
                          Id = new Guid("C0A98E8F-2715-4764-A02E-033FF5278B9B"),
                          RequiredName = "Name"
                       };

      await using var tempTable = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { tempEntity });

      var entities = await tempTable.Query
                                    .Join(ActDbContext.TestEntities, e => e.Id, e => e.Id, (temp, real) => new { temp, real })
                                    .ToListAsync();

      entities.Should().BeEquivalentTo(new[] { new { temp = tempEntity, real = realEntity } });

      entities = await tempTable.Query
                                .Join(ActDbContext.TestEntities, e => e.Id, e => e.Id, (temp, real) => new { temp, real })
                                .ToListAsync();

      entities.Should().BeEquivalentTo(new[] { new { temp = tempEntity, real = realEntity } });
   }

   [Fact]
   public async Task Should_throw_if_entity_contains_inlined_owned_type()
   {
      var testEntity = new TestEntity_Owns_Inline
                       {
                          Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"),
                          InlineEntity = null!
                       };
      var testEntities = new[] { testEntity };

      await ActDbContext.Awaiting(ctx => ctx.BulkInsertIntoTempTableAsync(testEntities))
                        .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");
   }

   [Fact]
   public async Task Should_throw_for_entities_with_separated_owned_type()
   {
      var testEntity = new TestEntity_Owns_SeparateOne
                       {
                          Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"),
                          SeparateEntity = new OwnedEntity
                                           {
                                              IntColumn = 42,
                                              StringColumn = "value"
                                           }
                       };

      await ActDbContext.Awaiting(sut => sut.BulkInsertIntoTempTableAsync(new[] { testEntity }))
                        .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");
   }

   [Fact]
   public async Task Should_throw_if_entities_contain_separated_owned_type()
   {
      var testEntity = new TestEntity_Owns_SeparateOne
                       {
                          Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"),
                          SeparateEntity = new OwnedEntity
                                           {
                                              IntColumn = 42,
                                              StringColumn = "value"
                                           }
                       };

      await ActDbContext.Awaiting(sut => sut.BulkInsertIntoTempTableAsync(new[] { testEntity }, e => e.Id))
                        .Should().ThrowAsync<NotSupportedException>().WithMessage("Temp tables don't support owned entities.");
   }

   [Fact]
   public async Task Should_insert_TestEntity_with_ComplexType()
   {
      var testEntity = new TestEntityWithComplexType(new Guid("54FF93FC-6BE9-4F19-A52E-E517CA9FEAA7"),
                                                     new BoundaryValueObject(2, 5));

      await using var tempTable = await ActDbContext.BulkInsertIntoTempTableAsync(new[] { testEntity });

      var loadedEntities = await tempTable.Query.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { testEntity });
   }

   [Fact]
   public async Task Should_return_number_of_inserted_rows()
   {
      ConfigureModel = builder => builder.ConfigureTempTableEntity<CustomTempTable>(typeBuilder => typeBuilder.Property(t => t.Column2).HasMaxLength(100).IsRequired());

      var entities = new List<CustomTempTable> { new(1, "value") };
      await using var query = await ActDbContext.BulkInsertIntoTempTableAsync(entities);

      query.NumberOfInsertedRows.Should().Be(1);
   }

   [Fact]
   public async Task Should_insert_and_read_back_nullable_ComplexTypes_from_temp_table()
   {
      var withValues = TestEntityWithNullableComplexTypes.CreateWithValues(new Guid("7F4B1D5C-2A7A-4B8E-9F57-9D4C8E3A0001"));
      var withNulls = TestEntityWithNullableComplexTypes.CreateWithNulls(new Guid("7F4B1D5C-2A7A-4B8E-9F57-9D4C8E3A0002"));

      await using var tempTable = await ActDbContext.BulkInsertIntoTempTableAsync([withValues, withNulls]);

      var loaded = await tempTable.Query.ToListAsync();
      loaded.Should().BeEquivalentTo([withValues, withNulls]);
   }

   [Fact]
   public async Task Should_insert_null_for_struct_members_of_null_ComplexType_into_temp_table()
   {
      var withValues = TestEntityWithStructsInOptionalComplexType.CreateWithValues(new Guid("9C1E2D3F-4A5B-4C6D-8E9F-0A1B2C3D0041"));
      var withNulls = TestEntityWithStructsInOptionalComplexType.CreateWithNulls(new Guid("9C1E2D3F-4A5B-4C6D-8E9F-0A1B2C3D0042"));

      await using var tempTable = await ActDbContext.BulkInsertIntoTempTableAsync([withValues, withNulls]);

      var loaded = await tempTable.Query.ToListAsync();
      loaded.Should().BeEquivalentTo([withValues, withNulls]);

      var structColumns = await TestEntityWithStructsInOptionalComplexType.QueryStructColumns(ActDbContext, $"\"{tempTable.Name}\"").ToListAsync();
      structColumns.Should().BeEquivalentTo(new[] { withValues, withNulls }.Select(TestEntityWithStructsInOptionalComplexType.StructColumns.From));
   }

   [Fact]
   public async Task Should_generate_new_identity_values_When_SqlBulkCopyOptions_lack_KeepIdentity()
   {
      var entities = new[] { new TestEntityWithAutoIncrement { Id = 10, Name = "ten" }, new TestEntityWithAutoIncrement { Id = 20, Name = "twenty" } };

      await using var query = await ActDbContext.BulkInsertIntoTempTableAsync(entities);

      (await query.Query.Select(e => e.Id).ToListAsync()).Should().BeEquivalentTo(new[] { 1, 2 });
   }

   [Fact]
   public async Task Should_keep_identity_values_When_SqlBulkCopyOptions_contain_KeepIdentity()
   {
      var entities = new[] { new TestEntityWithAutoIncrement { Id = 10, Name = "ten" }, new TestEntityWithAutoIncrement { Id = 20, Name = "twenty" } };

      await using var query = await ActDbContext.BulkInsertIntoTempTableAsync(entities, new SqlServerTempTableBulkInsertOptions { SqlBulkCopyOptions = SqlBulkCopyOptions.KeepIdentity });

      (await query.Query.Select(e => e.Id).ToListAsync()).Should().BeEquivalentTo(new[] { 10, 20 });
   }
}
