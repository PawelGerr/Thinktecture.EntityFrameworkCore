using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.TestDatabaseContext;

// ReSharper disable InconsistentNaming

#pragma warning disable CS0618 // TableName and Schema are obsolete; these tests cover the obsolete path on purpose.

namespace Thinktecture.EntityFrameworkCore.BulkOperations.NpgsqlBulkOperationExecutorTests;

// ReSharper disable once InconsistentNaming
public class BulkInsertOrUpdateAsync : IntegrationTestsBase
{
   private NpgsqlBulkOperationExecutor SUT => field ??= ActDbContext.GetService<NpgsqlBulkOperationExecutor>();

   public BulkInsertOrUpdateAsync(ITestOutputHelper testOutputHelper, NpgsqlFixture npgsqlFixture)
      : base(testOutputHelper, npgsqlFixture)
   {
   }

   [Fact]
   public async Task Should_not_throw_if_entities_is_empty()
   {
      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new List<TestEntity>(), new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(0);
   }

   [Fact]
   public async Task Should_keep_braces_in_table_name_of_table_name_provider()
   {
      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      var options = new NpgsqlBulkInsertOrUpdateOptions { TableNameProvider = IBulkOperationTableNameProvider.ForRootEntity("missing{table}") };

      // The table does not exist. The error of the database proves that the name arrives with its braces.
      var exception = (await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync([entity], options))
                                .Should().ThrowAsync<PostgresException>()).Which;
      exception.SqlState.Should().Be("42P01");
      exception.MessageText.Should().Contain("missing{table}");
   }

   [Fact]
   public async Task Should_insert_new_entities()
   {
      await ArrangeDbContext.Database.EnsureCreatedAsync();
      await SUT.TruncateTableAsync<TestEntity>();

      var entity = new TestEntity
                   {
                      Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                      Name = "Name",
                      RequiredName = "RequiredName",
                      Count = 42
                   };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([entity], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().HaveCount(1)
                    .And.Subject.First()
                    .Should().BeEquivalentTo(new TestEntity
                                             {
                                                Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                                                Name = "Name",
                                                RequiredName = "RequiredName",
                                                Count = 42
                                             });
   }

   [Fact]
   public async Task Should_update_existing_entities()
   {
      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "Name";
      entity.Count = 42;

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([entity], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().HaveCount(1)
                    .And.Subject.First()
                    .Should().BeEquivalentTo(entity);
   }

   [Fact]
   public async Task Should_insert_and_update_in_same_batch()
   {
      var existingEntity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Name = "UpdatedName";
      existingEntity.Count = 1;

      var newEntity = new TestEntity
                      {
                         Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"),
                         Name = "NewName",
                         RequiredName = "RequiredName",
                         Count = 2
                      };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([existingEntity, newEntity], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([existingEntity, newEntity]);
   }

   [Fact]
   public async Task Should_throw_when_entity_has_no_key()
   {
      await SUT.Invoking(sut => sut.BulkInsertOrUpdateAsync(new List<KeylessTestEntity> { new() }, new NpgsqlBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<InvalidOperationException>()
               .WithMessage("The entity 'Thinktecture.TestDatabaseContext.KeylessTestEntity' has no primary key. Please provide key properties to perform JOIN/match on.");
   }

   [Fact]
   public async Task Should_insert_column_with_converter()
   {
      var existingEntity = new TestEntity { Id = new Guid("79DA4171-C90B-4A5D-B0B5-D0A1E1BDF966"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.ConvertibleClass = new ConvertibleClass(43);
      var newEntity = new TestEntity
                      {
                         Id = new Guid("3DAEA618-B732-4BCA-A5A1-D1E075022DEC"),
                         RequiredName = "RequiredName",
                         ConvertibleClass = new ConvertibleClass(42)
                      };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([existingEntity, newEntity], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var entities = AssertDbContext.TestEntities.ToList();
      entities.Should().BeEquivalentTo([
         new TestEntity { Id = new Guid("79DA4171-C90B-4A5D-B0B5-D0A1E1BDF966"), RequiredName = "RequiredName", ConvertibleClass = new ConvertibleClass(43) },
                                          new TestEntity { Id = new Guid("3DAEA618-B732-4BCA-A5A1-D1E075022DEC"), RequiredName = "RequiredName", ConvertibleClass = new ConvertibleClass(42) },
      ]);
   }

   [Fact]
   public async Task Should_insert_private_property()
   {
      var existingEntity = new TestEntity { Id = new Guid("7C200656-E633-4F93-9F73-C5C7628196DC"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.SetPrivateField(1);

      var newEntity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      newEntity.SetPrivateField(3);

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([newEntity, existingEntity], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var expectedExistingEntity = new TestEntity { Id = new Guid("7C200656-E633-4F93-9F73-C5C7628196DC"), RequiredName = "RequiredName" };
      expectedExistingEntity.SetPrivateField(1);

      var expectedNewEntity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      expectedNewEntity.SetPrivateField(3);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([expectedNewEntity, expectedExistingEntity]);
   }

   [Fact]
   public async Task Should_insert_shadow_properties()
   {
      var existingEntity = new TestEntityWithShadowProperties { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866") };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      ActDbContext.Entry(existingEntity).Property("ShadowStringProperty").CurrentValue = "value1";
      ActDbContext.Entry(existingEntity).Property("ShadowIntProperty").CurrentValue = 42;

      var newEntity = new TestEntityWithShadowProperties { Id = new Guid("884BB11B-088D-4BA5-B75D-C7F36B88378B") };
      ActDbContext.Entry(newEntity).Property("ShadowStringProperty").CurrentValue = "value2";
      ActDbContext.Entry(newEntity).Property("ShadowIntProperty").CurrentValue = 43;

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([newEntity, existingEntity], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntitiesWithShadowProperties.ToListAsync();
      loadedEntities.Should().HaveCount(2);

      var existingEntry = AssertDbContext.Entry(loadedEntities.Single(e => e.Id == new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866")));
      existingEntry.Property("ShadowStringProperty").CurrentValue.Should().Be("value1");
      existingEntry.Property("ShadowIntProperty").CurrentValue.Should().Be(42);

      var newEntry = AssertDbContext.Entry(loadedEntities.Single(e => e.Id == new Guid("884BB11B-088D-4BA5-B75D-C7F36B88378B")));
      newEntry.Property("ShadowStringProperty").CurrentValue.Should().Be("value2");
      newEntry.Property("ShadowIntProperty").CurrentValue.Should().Be(43);
   }

   [Fact]
   public async Task Should_insert_specified_properties_only()
   {
      await ArrangeDbContext.Database.EnsureCreatedAsync();

      var testEntity = new TestEntity
                       {
                          Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                          Name = "Name",
                          RequiredName = "RequiredName",
                          Count = 42,
                          PropertyWithBackingField = 7
                       };
      testEntity.SetPrivateField(3);
      var testEntities = new[] { testEntity };

      await SUT.BulkInsertOrUpdateAsync(testEntities,
                                        new NpgsqlBulkInsertOrUpdateOptions
                                        {
                                           PropertiesToInsert = IEntityPropertiesProvider.Include(TestEntity.GetRequiredProperties())
                                        });

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().HaveCount(1);
      var loadedEntity = loadedEntities[0];
      loadedEntity.Should().BeEquivalentTo(new TestEntity
                                           {
                                              Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                                              RequiredName = "RequiredName",
                                              Count = 42,
                                              PropertyWithBackingField = 7
                                           });
      loadedEntity.GetPrivateField().Should().Be(3);
   }

   [Fact]
   public async Task Should_not_throw_if_key_property_is_not_present_in_PropertiesToUpdate()
   {
      var propertiesProvider = IEntityPropertiesProvider.Include<TestEntity>(entity => new { entity.Name });

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new List<TestEntity>(), new NpgsqlBulkInsertOrUpdateOptions
                                                                                   {
                                                                                      PropertiesToUpdate = propertiesProvider
                                                                                   });

      affectedRows.Should().Be(0);
   }

   [Fact]
   public async Task Should_update_entities()
   {
      var entity_1 = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      var entity_2 = new TestEntity { Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"), RequiredName = "RequiredName" };
      ArrangeDbContext.AddRange(entity_1, entity_2);
      await ArrangeDbContext.SaveChangesAsync();

      entity_1.Name = "Name";
      entity_1.Count = 1;
      entity_2.Name = "OtherName";
      entity_2.Count = 2;

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([entity_1, entity_2], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([entity_1, entity_2]);
   }

   [Fact]
   public async Task Should_update_provided_entity_only()
   {
      var entity_1 = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      var entity_2 = new TestEntity { Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"), RequiredName = "RequiredName" };
      ArrangeDbContext.AddRange(entity_1, entity_2);
      await ArrangeDbContext.SaveChangesAsync();

      entity_1.Name = "Name";
      entity_1.Count = 1;
      entity_2.Name = "OtherName";
      entity_2.Count = 2;

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([entity_1], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(1);

      entity_2.Name = default;
      entity_2.Count = default;

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([entity_1, entity_2]);
   }

   [Fact]
   public async Task Should_update_specified_properties_only()
   {
      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), Name = "original value", RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "Name"; // this would not be updated
      entity.Count = 42;
      entity.PropertyWithBackingField = 7;
      entity.SetPrivateField(3);

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([entity],
                                                           new NpgsqlBulkInsertOrUpdateOptions
                                                           {
                                                              PropertiesToUpdate = IEntityPropertiesProvider.Include(TestEntity.GetRequiredProperties())
                                                           });

      affectedRows.Should().Be(1);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().HaveCount(1);
      var loadedEntity = loadedEntities[0];
      loadedEntity.Should().BeEquivalentTo(new TestEntity
                                           {
                                              Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                                              Count = 42,
                                              PropertyWithBackingField = 7,
                                              Name = "original value",
                                              RequiredName = "RequiredName"
                                           });
      loadedEntity.GetPrivateField().Should().Be(3);
   }

   [Fact]
   public async Task Should_insert_and_update_TestEntity_with_ComplexType()
   {
      var testEntity_1 = new TestEntityWithComplexType(new Guid("54FF93FC-6BE9-4F19-A52E-E517CA9FEAA7"),
                                                       new BoundaryValueObject(2, 5));

      ArrangeDbContext.Add(testEntity_1);
      await ArrangeDbContext.SaveChangesAsync();

      testEntity_1.Boundary = new BoundaryValueObject(10, 20);
      var testEntity_2 = new TestEntityWithComplexType(new Guid("67A9500B-CF51-4A39-8C89-F2EBF7EDE84D"),
                                                       new BoundaryValueObject(3, 4));

      await SUT.BulkInsertOrUpdateAsync([testEntity_1, testEntity_2], new NpgsqlBulkInsertOrUpdateOptions());

      var loadedEntities = await AssertDbContext.TestEntities_with_ComplexType.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([testEntity_1, testEntity_2]);
   }

   [Fact]
   public async Task Should_insert_new_entities_with_ConflictDoNothing()
   {
      var entity = new TestEntity
                   {
                      Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                      Name = "Name",
                      RequiredName = "RequiredName",
                      Count = 42
                   };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([entity], new NpgsqlBulkInsertOrUpdateOptions { ConflictDoNothing = true });

      affectedRows.Should().Be(1);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().HaveCount(1)
                    .And.Subject.First()
                    .Should().BeEquivalentTo(entity);
   }

   [Fact]
   public async Task Should_skip_conflicting_rows_with_ConflictDoNothing()
   {
      var existingEntity = new TestEntity
                           {
                              Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                              Name = "Original",
                              RequiredName = "RequiredName",
                              Count = 1
                           };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var conflictingEntity = new TestEntity
                              {
                                 Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                                 Name = "Updated",
                                 RequiredName = "UpdatedRequiredName",
                                 Count = 99
                              };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(
                                                           [conflictingEntity],
         new NpgsqlBulkInsertOrUpdateOptions { ConflictDoNothing = true });

      affectedRows.Should().Be(0);

      var loadedEntity = await AssertDbContext.TestEntities.SingleAsync();
      loadedEntity.Should().BeEquivalentTo(existingEntity);
   }

   [Fact]
   public async Task Should_insert_new_and_skip_conflicting_with_ConflictDoNothing()
   {
      var existingEntity = new TestEntity
                           {
                              Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                              Name = "Original",
                              RequiredName = "RequiredName",
                              Count = 1
                           };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var conflictingEntity = new TestEntity
                              {
                                 Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                                 Name = "Updated",
                                 RequiredName = "UpdatedRequiredName",
                                 Count = 99
                              };
      var newEntity = new TestEntity
                      {
                         Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"),
                         Name = "NewName",
                         RequiredName = "RequiredName",
                         Count = 2
                      };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(
                                                           [conflictingEntity, newEntity],
         new NpgsqlBulkInsertOrUpdateOptions { ConflictDoNothing = true });

      affectedRows.Should().Be(1);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([existingEntity, newEntity]);
   }

   [Fact]
   public async Task Should_insert_new_and_skip_conflicting_When_no_properties_to_update()
   {
      await Should_insert_new_and_skip_conflicting(IEntityPropertiesProvider.Empty);
   }

   [Fact]
   public async Task Should_insert_new_and_skip_conflicting_When_properties_to_update_contain_only_key_properties()
   {
      await Should_insert_new_and_skip_conflicting(IEntityPropertiesProvider.Include<TestEntity>(e => e.Id));
   }

   private async Task Should_insert_new_and_skip_conflicting(IEntityPropertiesProvider propertiesToUpdate)
   {
      var existingEntity = new TestEntity
                           {
                              Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                              Name = "Original",
                              RequiredName = "RequiredName",
                              Count = 1
                           };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var conflictingEntity = new TestEntity
                              {
                                 Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                                 Name = "Updated",
                                 RequiredName = "UpdatedRequiredName",
                                 Count = 99
                              };
      var newEntity = new TestEntity
                      {
                         Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"),
                         Name = "NewName",
                         RequiredName = "RequiredName",
                         Count = 2
                      };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([conflictingEntity, newEntity],
                                                           new NpgsqlBulkInsertOrUpdateOptions { PropertiesToUpdate = propertiesToUpdate });

      affectedRows.Should().Be(1);
      ExecutedCommands.Last().Should().Contain("DO NOTHING").And.NotContain("DO UPDATE");

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([existingEntity, newEntity]);
   }

   [Fact]
   public async Task Should_insert_or_update_entities_in_table_name_override()
   {
      await ActDbContext.Database.ExecuteSqlRawAsync($"""
         CREATE TABLE "{Schema}"."TestEntities_BulkUpsertRedirect" (LIKE "{Schema}"."TestEntities" INCLUDING ALL);
         INSERT INTO "{Schema}"."TestEntities_BulkUpsertRedirect" ("Id", "RequiredName", "Name", "Count", "NullableCount", "ConvertibleClass", "ParentId", "PropertyWithBackingField", "_privateField")
         VALUES ('40B5CA93-5C02-48AD-B8A1-12BC13313866', 'RequiredName', 'OldName', 0, NULL, NULL, NULL, 0, 0);
         """);

      try
      {
         var existingEntity = new TestEntity
                              {
                                 Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                                 RequiredName = "RequiredName",
                                 Name = "UpdatedName",
                                 Count = 99
                              };
         var newEntity = new TestEntity
                         {
                            Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"),
                            RequiredName = "RequiredName",
                            Name = "NewName",
                            Count = 1
                         };

         var affectedRows = await SUT.BulkInsertOrUpdateAsync([existingEntity, newEntity],
                                                              new NpgsqlBulkInsertOrUpdateOptions { TableName = "TestEntities_BulkUpsertRedirect", Schema = Schema });

         affectedRows.Should().Be(2);

         var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
         loadedEntities.Should().HaveCount(0, "original table should be empty");

         var redirectedIds = await AssertDbContext.Database
                                                 .SqlQueryRaw<Guid>($"""SELECT "Id" FROM "{Schema}"."TestEntities_BulkUpsertRedirect" ORDER BY "Name" """)
                                                 .ToListAsync();
         redirectedIds.Should().HaveCount(2);
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"""DROP TABLE IF EXISTS "{Schema}"."TestEntities_BulkUpsertRedirect" """);
      }
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_insert_or_update_entities_in_table_from_table_name_provider(bool useGenericOptions)
   {
      await ActDbContext.Database.ExecuteSqlRawAsync($"""
         CREATE TABLE "{Schema}"."TestEntities_BulkUpsertRedirect" (LIKE "{Schema}"."TestEntities" INCLUDING ALL);
         INSERT INTO "{Schema}"."TestEntities_BulkUpsertRedirect" ("Id", "RequiredName", "Name", "Count", "NullableCount", "ConvertibleClass", "ParentId", "PropertyWithBackingField", "_privateField")
         VALUES ('40B5CA93-5C02-48AD-B8A1-12BC13313866', 'RequiredName', 'OldName', 0, NULL, NULL, NULL, 0, 0);
         """);

      try
      {
         var existingEntity = new TestEntity
                              {
                                 Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                                 RequiredName = "RequiredName",
                                 Name = "UpdatedName",
                                 Count = 99
                              };
         var newEntity = new TestEntity
                         {
                            Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"),
                            RequiredName = "RequiredName",
                            Name = "NewName",
                            Count = 1
                         };
         var provider = new SuffixTableNameProvider("_BulkUpsertRedirect");
         IBulkInsertOrUpdateOptions options = useGenericOptions
                                                 ? new GenericBulkOperationOptions { TableNameProvider = provider }
                                                 : new NpgsqlBulkInsertOrUpdateOptions { TableNameProvider = provider };

         var affectedRows = await SUT.BulkInsertOrUpdateAsync([existingEntity, newEntity], options);

         affectedRows.Should().Be(2);

         var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
         loadedEntities.Should().HaveCount(0, "original table should be empty");

         var redirectedNames = await AssertDbContext.Database
                                                   .SqlQueryRaw<string>($"""SELECT "Name" FROM "{Schema}"."TestEntities_BulkUpsertRedirect" """)
                                                   .ToListAsync();
         redirectedNames.Should().BeEquivalentTo(["NewName", "UpdatedName"]);
         provider.RequestedEntityTypes.Should().ContainSingle();
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"""DROP TABLE IF EXISTS "{Schema}"."TestEntities_BulkUpsertRedirect" """);
      }
   }

   [Fact]
   public async Task Should_insert_or_update_entity_with_jsonb_and_json_columns()
   {
      var existingEntity = new TestEntityWithJsonColumns
                           {
                              Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                              JsonbColumn = """{"key": "original"}""",
                              JsonColumn = """{"key": "original"}"""
                           };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.JsonbColumn = """{"key": "updated"}""";
      existingEntity.JsonColumn = """{"key": "updated"}""";

      var newEntity = new TestEntityWithJsonColumns
                      {
                         Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"),
                         JsonbColumn = """{"key": "new"}""",
                         JsonColumn = """{"key": "new"}"""
                      };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync([existingEntity, newEntity], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntitiesWithJsonColumns.OrderBy(e => e.Id).ToListAsync();
      loadedEntities.Should().HaveCount(2);

      loadedEntities[0].Id.Should().Be(new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"));
      loadedEntities[0].JsonbColumn.Should().Be("""{"key": "updated"}""");
      loadedEntities[0].JsonColumn.Should().Be("""{"key": "updated"}""");

      loadedEntities[1].Id.Should().Be(new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"));
      loadedEntities[1].JsonbColumn.Should().Be("""{"key": "new"}""");
      loadedEntities[1].JsonColumn.Should().Be("""{"key": "new"}""");
   }

   [Fact]
   public async Task Should_throw_when_trying_to_insert_or_update_temp_table_entity_without_table_name()
   {
      ConfigureModel = builder => builder.ConfigureTempTable<int>();

      await SUT.Invoking(sut => sut.BulkInsertOrUpdateAsync(new List<TempTable<int>> { new(0) }, new NpgsqlBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<InvalidOperationException>()
               .WithMessage("*configured as a temp table entity*Provide the target table name*");
   }

   [Fact]
   public async Task Should_insert_or_update_temp_table_entity_when_table_name_is_provided()
   {
      ConfigureModel = builder => builder.ConfigureTempTableEntity<TestEntityTempTable>(false, TestEntityTempTable.Configure);

      var existingEntity = new TestEntity
                           {
                              Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                              Name = "Name",
                              RequiredName = "RequiredName",
                              Count = 42
                           };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var updatedEntity = new TestEntityTempTable
                          {
                             Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                             Name = "UpdatedName",
                             RequiredName = "RequiredName",
                             Count = 99
                          };
      var newEntity = new TestEntityTempTable
                      {
                         Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"),
                         Name = "NewName",
                         RequiredName = "RequiredName",
                         Count = 1
                      };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { updatedEntity, newEntity }, new NpgsqlBulkInsertOrUpdateOptions { TableName = "TestEntities", Schema = Schema });

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntities.OrderBy(e => e.Count).ToListAsync();
      loadedEntities.Should().HaveCount(2);
      loadedEntities[0].Id.Should().Be(new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"));
      loadedEntities[0].Name.Should().Be("NewName");
      loadedEntities[0].Count.Should().Be(1);
      loadedEntities[1].Id.Should().Be(new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"));
      loadedEntities[1].Name.Should().Be("UpdatedName");
      loadedEntities[1].Count.Should().Be(99);
   }

   [Fact]
   public async Task Should_throw_on_upsert_of_inlined_owned_type()
   {
      ArrangeDbContext.TestEntities_Own_Inline.Add(new TestEntity_Owns_Inline { Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"), InlineEntity = new OwnedEntity { IntColumn = 1, StringColumn = "old" } });
      await ArrangeDbContext.SaveChangesAsync();

      var entity = await ActDbContext.TestEntities_Own_Inline.SingleAsync();
      entity.InlineEntity.IntColumn = 2;

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync([entity], new NpgsqlBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("Temp tables don't support owned entities.");

      (await AssertDbContext.TestEntities_Own_Inline.SingleAsync()).InlineEntity.IntColumn.Should().Be(1);
   }

   [Fact]
   public async Task Should_throw_on_upsert_of_owned_type_in_separate_table()
   {
      ArrangeDbContext.TestEntities_Own_SeparateOne.Add(new TestEntity_Owns_SeparateOne { Id = new Guid("7C00ABFE-875B-4396-BE51-3E898647A264"), SeparateEntity = new OwnedEntity { IntColumn = 1, StringColumn = "old" } });
      await ArrangeDbContext.SaveChangesAsync();

      var entity = await ActDbContext.TestEntities_Own_SeparateOne.SingleAsync();
      entity.SeparateEntity!.IntColumn = 2;

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync([entity], new NpgsqlBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("Temp tables don't support owned entities.");

      (await AssertDbContext.TestEntities_Own_SeparateOne.SingleAsync()).SeparateEntity!.IntColumn.Should().Be(1);
   }

   [Fact]
   public async Task Should_throw_on_upsert_of_owned_collection_in_separate_table()
   {
      ArrangeDbContext.TestEntities_Own_SeparateMany.Add(new TestEntity_Owns_SeparateMany { Id = new Guid("54FF93FC-6BE9-4F19-A52E-E517CA9FEAA7"), SeparateEntities = [new() { IntColumn = 1, StringColumn = "old" }] });
      await ArrangeDbContext.SaveChangesAsync();

      var entity = await ActDbContext.TestEntities_Own_SeparateMany.SingleAsync();
      entity.SeparateEntities[0].IntColumn = 2;

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync([entity], new NpgsqlBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("Temp tables don't support owned entities.");

      (await AssertDbContext.TestEntities_Own_SeparateMany.SingleAsync()).SeparateEntities.Single().IntColumn.Should().Be(1);
   }

   [Fact]
   public async Task Should_insert_and_update_nullable_ComplexTypes_with_null_and_non_null_values()
   {
      var toNulls = TestEntityWithNullableComplexTypes.CreateWithValues(new Guid("6E3A0C4B-1F6F-4A7D-8E46-8C3B7D2F0001"));
      var toValues = TestEntityWithNullableComplexTypes.CreateWithNulls(new Guid("6E3A0C4B-1F6F-4A7D-8E46-8C3B7D2F0002"));
      ArrangeDbContext.AddRange(toNulls, toValues);
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        TestEntityWithNullableComplexTypes.CreateWithNulls(toNulls.Id),
                        TestEntityWithNullableComplexTypes.CreateWithValues(toValues.Id),
                        TestEntityWithNullableComplexTypes.CreateWithValues(new Guid("6E3A0C4B-1F6F-4A7D-8E46-8C3B7D2F0003")),
                        TestEntityWithNullableComplexTypes.CreateWithNulls(new Guid("6E3A0C4B-1F6F-4A7D-8E46-8C3B7D2F0004"))
                     };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(4);
      var loaded = await AssertDbContext.TestEntitiesWithNullableComplexTypes.ToListAsync();
      loaded.Should().BeEquivalentTo(entities);
   }

   [Fact]
   public async Task Should_insert_and_update_struct_members_of_null_ComplexType_as_null()
   {
      var toNulls = TestEntityWithStructsInOptionalComplexType.CreateWithValues(new Guid("9C1E2D3F-4A5B-4C6D-8E9F-0A1B2C3D0031"));
      var toValues = TestEntityWithStructsInOptionalComplexType.CreateWithNulls(new Guid("9C1E2D3F-4A5B-4C6D-8E9F-0A1B2C3D0032"));
      ArrangeDbContext.AddRange(toNulls, toValues);
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[]
                     {
                        TestEntityWithStructsInOptionalComplexType.CreateWithNulls(toNulls.Id),
                        TestEntityWithStructsInOptionalComplexType.CreateWithValues(toValues.Id),
                        TestEntityWithStructsInOptionalComplexType.CreateWithValues(new Guid("9C1E2D3F-4A5B-4C6D-8E9F-0A1B2C3D0033")),
                        TestEntityWithStructsInOptionalComplexType.CreateWithNulls(new Guid("9C1E2D3F-4A5B-4C6D-8E9F-0A1B2C3D0034"))
                     };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(entities, new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(4);
      var loaded = await AssertDbContext.TestEntitiesWithStructsInOptionalComplexType.ToListAsync();
      loaded.Should().BeEquivalentTo(entities);

      var structColumns = await TestEntityWithStructsInOptionalComplexType.QueryStructColumns(AssertDbContext, $"\"{Schema}\".\"TestEntitiesWithStructsInOptionalComplexType\"").ToListAsync();
      structColumns.Should().BeEquivalentTo(entities.Select(TestEntityWithStructsInOptionalComplexType.StructColumns.From));
   }

   [Fact]
   public async Task Should_insert_and_update_entities_When_system_columns_are_mapped()
   {
      ConfigureModel = builder => builder.Entity<TestEntity>(entityBuilder =>
                                                              {
                                                                 entityBuilder.Property<uint>("Version").IsRowVersion(); // mapped to "xmin"
                                                                 entityBuilder.Property<uint>("tableoid").HasColumnType("oid").ValueGeneratedOnAddOrUpdate();
                                                              });

      var existing = new TestEntity { Id = new Guid("A3E0B1C2-0002-4B6E-9C1D-7F2A5B8C9D01"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(existing);
      await ArrangeDbContext.SaveChangesAsync();

      existing.Name = "changed";
      var newEntity = new TestEntity { Id = new Guid("A3E0B1C2-0002-4B6E-9C1D-7F2A5B8C9D02"), RequiredName = "RequiredName", Name = "new" };
      var affectedRows = await SUT.BulkInsertOrUpdateAsync([existing, newEntity], new NpgsqlBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);
      (await AssertDbContext.TestEntities.Select(e => e.Name).ToListAsync()).Should().BeEquivalentTo("changed", "new");
   }
}
