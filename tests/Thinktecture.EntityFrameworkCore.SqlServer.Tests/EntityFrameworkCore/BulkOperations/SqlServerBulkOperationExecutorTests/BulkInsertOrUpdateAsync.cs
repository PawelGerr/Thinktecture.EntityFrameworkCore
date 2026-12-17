using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.TestDatabaseContext;

#pragma warning disable CS0618 // TableName and Schema are obsolete; these tests cover the obsolete path on purpose.

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqlServerBulkOperationExecutorTests;

// ReSharper disable once InconsistentNaming
public class BulkInsertOrUpdateAsync : IntegrationTestsBase
{
   private SqlServerBulkOperationExecutor? _sut;

   private SqlServerBulkOperationExecutor SUT => _sut ??= ActDbContext.GetService<SqlServerBulkOperationExecutor>();

   public BulkInsertOrUpdateAsync(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_throw_when_entity_has_no_key()
   {
      await SUT.Invoking(sut => sut.BulkInsertOrUpdateAsync(new List<KeylessTestEntity> { new() }, new SqlServerBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<InvalidOperationException>()
               .WithMessage("The entity 'Thinktecture.TestDatabaseContext.KeylessTestEntity' has no primary key. Please provide key properties to perform JOIN/match on.");
   }

   [Fact]
   public async Task Should_not_throw_if_entities_is_empty()
   {
      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new List<TestEntity>(), new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(0);
   }

   [Fact]
   public async Task Should_keep_braces_in_table_name_of_table_name_provider()
   {
      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      var options = new SqlServerBulkInsertOrUpdateOptions { TableNameProvider = IBulkOperationTableNameProvider.ForRootEntity("missing{table}") };

      // The table does not exist. The error of the database proves that the name arrives with its braces.
      (await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(new List<TestEntity> { entity }, options))
                .Should().ThrowAsync<SqlException>())
         .Which.Message.Should().Contain("missing{table}");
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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var entities = AssertDbContext.TestEntities.ToList();
      entities.Should().BeEquivalentTo(new[]
                                       {
                                          new TestEntity { Id = new Guid("79DA4171-C90B-4A5D-B0B5-D0A1E1BDF966"), RequiredName = "RequiredName", ConvertibleClass = new ConvertibleClass(43) },
                                          new TestEntity { Id = new Guid("3DAEA618-B732-4BCA-A5A1-D1E075022DEC"), RequiredName = "RequiredName", ConvertibleClass = new ConvertibleClass(42) }
                                       });
   }

   [Fact]
   public async Task Should_insert_entities()
   {
      var testEntity = new TestEntity
                       {
                          Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                          Name = "Name",
                          RequiredName = "RequiredName",
                          Count = 42
                       };

      await SUT.BulkInsertOrUpdateAsync(new[] { testEntity }, new SqlServerBulkInsertOrUpdateOptions());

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
   public async Task Should_insert_private_property()
   {
      var existingEntity = new TestEntity { Id = new Guid("7C200656-E633-4F93-9F73-C5C7628196DC"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.SetPrivateField(1);

      var newEntity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      newEntity.SetPrivateField(3);

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { newEntity, existingEntity }, new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var expectedExistingEntity = new TestEntity { Id = new Guid("7C200656-E633-4F93-9F73-C5C7628196DC"), RequiredName = "RequiredName" };
      expectedExistingEntity.SetPrivateField(1);

      var expectedNewEntity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      expectedNewEntity.SetPrivateField(3);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { expectedNewEntity, expectedExistingEntity });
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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { newEntity, existingEntity }, new SqlServerBulkInsertOrUpdateOptions());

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
   public async Task Should_throw_because_sqlbulkcopy_dont_support_null_for_NOT_NULL_despite_sql_default_value()
   {
      var testEntity = new TestEntityWithSqlDefaultValues { String = null! };
      var testEntities = new[] { testEntity };

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(testEntities, new SqlServerBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<InvalidOperationException>()
               .WithMessage("Column 'String' does not allow DBNull.Value.");
   }

   [Fact]
   public async Task Should_throw_because_sqlbulkcopy_dont_support_null_for_NOT_NULL_despite_dotnet_default_value()
   {
      var testEntity = new TestEntityWithDotnetDefaultValues { String = null! };
      var testEntities = new[] { testEntity };

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(testEntities, new SqlServerBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<InvalidOperationException>()
               .WithMessage("Column 'String' does not allow DBNull.Value.");
   }

   [Fact]
   public async Task Should_throw_when_trying_to_insert_entities_with_auto_increment_column_without_excluding_auto_increment_column()
   {
      var existingEntity = new TestEntityWithAutoIncrement { Name = "original value" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Name = "Name";

      var newEntity = new TestEntityWithAutoIncrement { Name = "New Entity" };
      var testEntities = new[] { existingEntity, newEntity };

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(testEntities, new SqlServerBulkInsertOrUpdateOptions()))
               .Should().ThrowAsync<SqlException>().WithMessage("Cannot insert explicit value for identity column in table 'TestEntitiesWithAutoIncrement' when IDENTITY_INSERT is set to OFF.");
   }

   [Fact]
   public async Task Should_insert_and_update_entities_with_auto_increment_column_having_property_selector()
   {
      var existingEntity = new TestEntityWithAutoIncrement { Name = "original value" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Name = "Name";

      var newEntity = new TestEntityWithAutoIncrement { Name = "New Entity" };
      var testEntities = new[] { existingEntity, newEntity };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(testEntities, new SqlServerBulkInsertOrUpdateOptions
                                                                         {
                                                                            PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(entity => entity.Name)
                                                                         });

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntitiesWithAutoIncrement.ToListAsync();
      loadedEntities.Should().HaveCount(2);
      loadedEntities.Should().AllSatisfy(e => e.Id.Should().NotBe(0));
      loadedEntities.Should().BeEquivalentTo(new[]
                                             {
                                                existingEntity,
                                                new TestEntityWithAutoIncrement
                                                {
                                                   Id = loadedEntities.Single(e => e.Id != existingEntity.Id).Id,
                                                   Name = "New Entity"
                                                }
                                             });
   }

   [Fact]
   public async Task Should_update_rows_by_identity_key_and_insert_unmatched_entity_When_temp_table_SqlBulkCopyOptions_lack_KeepIdentity()
   {
      await ArrangeDbContext.BulkInsertAsync(new[] { new TestEntityWithAutoIncrement { Id = 1, Name = "one" }, new TestEntityWithAutoIncrement { Id = 2, Name = "two" } },
                                             new SqlServerBulkInsertOptions { SqlBulkCopyOptions = SqlBulkCopyOptions.KeepIdentity });

      // Id 0 matches no row. Identity values that the temp table generates (1, 2, 3 in input order) would write "new" into row 1 and insert "one-new".
      var entities = new[]
                     {
                        new TestEntityWithAutoIncrement { Id = 0, Name = "new" },
                        new TestEntityWithAutoIncrement { Id = 2, Name = "two-new" },
                        new TestEntityWithAutoIncrement { Id = 1, Name = "one-new" }
                     };
      var options = new SqlServerBulkInsertOrUpdateOptions
                    {
                       PropertiesToInsert = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Name),
                       TempTableOptions = { SqlBulkCopyOptions = SqlBulkCopyOptions.Default }
                    };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(entities, options);

      affectedRows.Should().Be(3);
      var loaded = await AssertDbContext.TestEntitiesWithAutoIncrement.ToListAsync();
      loaded.Should().HaveCount(3);
      loaded.Single(e => e.Id == 1).Name.Should().Be("one-new");
      loaded.Single(e => e.Id == 2).Name.Should().Be("two-new");
      // The target table generates the id of the new row, because PropertiesToInsert does not contain the identity column.
      loaded.Single(e => e.Id is not (1 or 2)).Name.Should().Be("new");
   }

   [Fact]
   public void Should_add_KeepIdentity_to_the_temp_table_options_and_keep_the_options_of_the_caller()
   {
      var options = new SqlServerBulkInsertOrUpdateOptions { TempTableOptions = { SqlBulkCopyOptions = SqlBulkCopyOptions.TableLock } };

      options.GetTempTableBulkInsertOptions().SqlBulkCopyOptions.Should().Be(SqlBulkCopyOptions.TableLock | SqlBulkCopyOptions.KeepIdentity);
      new SqlServerBulkInsertOrUpdateOptions(options).GetTempTableBulkInsertOptions().SqlBulkCopyOptions.Should().Be(SqlBulkCopyOptions.TableLock | SqlBulkCopyOptions.KeepIdentity);
      options.TempTableOptions.SqlBulkCopyOptions.Should().Be(SqlBulkCopyOptions.TableLock);
   }

   [Fact]
   public async Task Should_insert_specified_properties_only()
   {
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
                                        new SqlServerBulkInsertOrUpdateOptions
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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new List<TestEntity>(), new SqlServerBulkInsertOrUpdateOptions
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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { entity_1, entity_2 }, new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { entity_1, entity_2 });
   }

   [Fact]
   public async Task Should_update_entities_based_on_non_pk_property()
   {
      var entity_1 = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), Name = "value", RequiredName = "RequiredName" };
      var entity_2 = new TestEntity { Id = new Guid("8AF163D7-D316-4B2D-A62F-6326A80C8BEE"), Name = null, RequiredName = "RequiredName" };
      ArrangeDbContext.AddRange(entity_1, entity_2);
      await ArrangeDbContext.SaveChangesAsync();

      entity_1.Name = null;
      entity_1.Count = 1;
      entity_2.Name = "value";
      entity_2.Count = 2;

      var properties = IEntityPropertiesProvider.Include<TestEntity>(e => new { e.Count });
      var keyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => e.Name);
      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { entity_1, entity_2 }, new SqlServerBulkInsertOrUpdateOptions { PropertiesToUpdate = properties, KeyProperties = keyProperties });

      affectedRows.Should().Be(2);

      entity_1.Name = "value";
      entity_2.Name = null;

      entity_1.Count = 2;
      entity_2.Count = 1;

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { entity_1, entity_2 });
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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { entity_1 }, new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(1);

      entity_2.Name = default;
      entity_2.Count = default;

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { entity_1, entity_2 });
   }

   [Fact]
   public async Task Should_write_not_nullable_structs_as_is_despite_sql_default_value()
   {
      var entity = new TestEntityWithSqlDefaultValues
                   {
                      Id = new Guid("53A5EC9B-BB8D-4B9D-9136-68C011934B63"),
                      Int = 1,
                      String = "value",
                      NullableInt = 2,
                      NullableString = "otherValue"
                   };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Int = 0;
      entity.String = "other value";
      entity.NullableInt = null;
      entity.NullableString = null;

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntitiesWithDefaultValues.FirstOrDefaultAsync();
      loadedEntity.Should().BeEquivalentTo(new TestEntityWithSqlDefaultValues
                                           {
                                              Id = new Guid("53A5EC9B-BB8D-4B9D-9136-68C011934B63"),
                                              Int = 0,         // persisted as-is
                                              NullableInt = 2, // DEFAULT value constraint
                                              String = "other value",
                                              NullableString = "4" // DEFAULT value constraint
                                           });
   }

   [Fact]
   public async Task Should_ignore_RowVersion()
   {
      var existingEntity = new TestEntityWithRowVersion { Id = new Guid("EBC95620-4D80-4318-9B92-AD7528B2965C") };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      var newEntity = new TestEntityWithRowVersion { Id = new Guid("7C1234E1-69EE-435D-99C0-119338280017"), RowVersion = Int32.MaxValue };
      existingEntity.RowVersion = Int32.MaxValue;

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntitiesWithRowVersion.ToListAsync();
      loadedEntities.Should().HaveCount(2);
      loadedEntities.ForEach(e => e.RowVersion.Should().NotBe(Int32.MaxValue));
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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { entity },
                                                           new SqlServerBulkInsertOrUpdateOptions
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
      // Arrange
      var testEntity_1 = new TestEntityWithComplexType(new Guid("54FF93FC-6BE9-4F19-A52E-E517CA9FEAA7"),
                                                       new BoundaryValueObject(2, 5));

      ArrangeDbContext.Add(testEntity_1);
      await ArrangeDbContext.SaveChangesAsync();

      // Act
      testEntity_1.Boundary = new BoundaryValueObject(10, 20);
      var testEntity_2 = new TestEntityWithComplexType(new Guid("67A9500B-CF51-4A39-8C89-F2EBF7EDE84D"),
                                                       new BoundaryValueObject(3, 4));

      await SUT.BulkInsertOrUpdateAsync(new[] { testEntity_1, testEntity_2 }, new SqlServerBulkInsertOrUpdateOptions());

      var loadedEntities = await AssertDbContext.TestEntities_with_ComplexType.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { testEntity_1, testEntity_2 });
   }

   [Fact]
   public async Task Should_insert_or_update_entities_in_table_name_override()
   {
      await ActDbContext.Database.ExecuteSqlRawAsync($"""
         SELECT TOP 0 * INTO [{Schema}].[TestEntities_BulkUpsertRedirect] FROM [{Schema}].[TestEntities];
         ALTER TABLE [{Schema}].[TestEntities_BulkUpsertRedirect] ADD PRIMARY KEY ([Id]);
         INSERT INTO [{Schema}].[TestEntities_BulkUpsertRedirect] ([Id], [RequiredName], [Name], [Count], [NullableCount], [ConvertibleClass], [ParentId], [PropertyWithBackingField], [_privateField])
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

         var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity },
                                                               new SqlServerBulkInsertOrUpdateOptions { TableName = "TestEntities_BulkUpsertRedirect" });

         affectedRows.Should().Be(2);

         var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
         loadedEntities.Should().HaveCount(0, "original table should be empty");

         var redirectedIds = await AssertDbContext.Database
                                                 .SqlQueryRaw<Guid>($"SELECT [Id] FROM [{Schema}].[TestEntities_BulkUpsertRedirect] ORDER BY [Name]")
                                                 .ToListAsync();
         redirectedIds.Should().HaveCount(2);
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS [{Schema}].[TestEntities_BulkUpsertRedirect]");
      }
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_insert_or_update_entities_in_table_from_table_name_provider(bool useGenericOptions)
   {
      await ActDbContext.Database.ExecuteSqlRawAsync($"""
         SELECT TOP 0 * INTO [{Schema}].[TestEntities_BulkUpsertRedirect] FROM [{Schema}].[TestEntities];
         ALTER TABLE [{Schema}].[TestEntities_BulkUpsertRedirect] ADD PRIMARY KEY ([Id]);
         INSERT INTO [{Schema}].[TestEntities_BulkUpsertRedirect] ([Id], [RequiredName], [Name], [Count], [NullableCount], [ConvertibleClass], [ParentId], [PropertyWithBackingField], [_privateField])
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
                                                 : new SqlServerBulkInsertOrUpdateOptions { TableNameProvider = provider };

         var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, options);

         affectedRows.Should().Be(2);

         var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
         loadedEntities.Should().HaveCount(0, "original table should be empty");

         var redirectedNames = await AssertDbContext.Database
                                                   .SqlQueryRaw<string>($"SELECT [Name] FROM [{Schema}].[TestEntities_BulkUpsertRedirect]")
                                                   .ToListAsync();
         redirectedNames.Should().BeEquivalentTo(["NewName", "UpdatedName"]);
         provider.RequestedEntityTypes.Should().ContainSingle();
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS [{Schema}].[TestEntities_BulkUpsertRedirect]");
      }
   }

   [Fact]
   public async Task Should_throw_when_trying_to_insert_or_update_temp_table_entity_without_table_name()
   {
      ConfigureModel = builder => builder.ConfigureTempTable<int>();

      await SUT.Invoking(sut => sut.BulkInsertOrUpdateAsync(new List<TempTable<int>> { new(0) }, new SqlServerBulkInsertOrUpdateOptions()))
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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { updatedEntity, newEntity }, new SqlServerBulkInsertOrUpdateOptions { TableName = "TestEntities" });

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

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync([entity], new SqlServerBulkInsertOrUpdateOptions()))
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

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync([entity], new SqlServerBulkInsertOrUpdateOptions()))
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

      await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync([entity], new SqlServerBulkInsertOrUpdateOptions()))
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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions());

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

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(4);
      var loaded = await AssertDbContext.TestEntitiesWithStructsInOptionalComplexType.ToListAsync();
      loaded.Should().BeEquivalentTo(entities);

      var structColumns = await TestEntityWithStructsInOptionalComplexType.QueryStructColumns(AssertDbContext, $"\"{Schema}\".\"TestEntitiesWithStructsInOptionalComplexType\"").ToListAsync();
      structColumns.Should().BeEquivalentTo(entities.Select(TestEntityWithStructsInOptionalComplexType.StructColumns.From));
   }

   [Fact]
   public async Task Should_use_HOLDLOCK_by_default()
   {
      var existingEntity = new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C01"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 42;
      var newEntity = new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C02"), RequiredName = "RequiredName", Count = 7 };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, new SqlServerBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);
      ExecutedCommands.Should().Contain(c => c.Contains("MERGE INTO") && c.Contains("WITH (HOLDLOCK)"));
      var loaded = await AssertDbContext.TestEntities.ToDictionaryAsync(e => e.Id, e => e.Count);
      loaded.Should().BeEquivalentTo(new Dictionary<Guid, int> { [existingEntity.Id] = 42, [newEntity.Id] = 7 });
   }

   [Fact]
   public async Task Should_use_HOLDLOCK_When_options_of_another_type_are_converted()
   {
      var existingEntity = new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C0C"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 42;
      var newEntity = new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C0D"), RequiredName = "RequiredName", Count = 7 };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, new OtherBulkInsertOrUpdateOptions());

      affectedRows.Should().Be(2);
      ExecutedCommands.Should().Contain(c => c.Contains("MERGE INTO") && c.Contains("WITH (HOLDLOCK)"));
      var loaded = await AssertDbContext.TestEntities.ToDictionaryAsync(e => e.Id, e => e.Count);
      loaded.Should().BeEquivalentTo(new Dictionary<Guid, int> { [existingEntity.Id] = 42, [newEntity.Id] = 7 });
   }

   [Fact]
   public void Should_copy_the_MergeTableHints_of_SQL_Server_merge_options_without_adding_HoldLock()
   {
      new SqlServerBulkInsertOrUpdateOptions(new SqlServerBulkInsertOrUpdateOptions(holdLockDuringMerge: false)).MergeTableHints.Should().BeEmpty();
   }

   private sealed class OtherBulkInsertOrUpdateOptions : IBulkInsertOrUpdateOptions
   {
      public IEntityPropertiesProvider? PropertiesToInsert => null;
      public IEntityPropertiesProvider? PropertiesToUpdate => null;
      public IEntityPropertiesProvider? KeyProperties => null;
      public string? TableName => null;
      public string? Schema => null;
   }

   [Fact]
   public async Task Should_emit_HOLDLOCK_twice_When_HoldLock_is_added_to_the_default_MergeTableHints()
   {
      var existingEntity = new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C03"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(existingEntity);
      await ArrangeDbContext.SaveChangesAsync();

      existingEntity.Count = 42;
      var newEntity = new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C04"), RequiredName = "RequiredName", Count = 7 };
      var options = new SqlServerBulkInsertOrUpdateOptions { MergeTableHints = { SqlServerTableHintLimited.HoldLock, SqlServerTableHintLimited.RowLock } };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { existingEntity, newEntity }, options);

      affectedRows.Should().Be(2);
      ExecutedCommands.Should().Contain(c => c.Contains("MERGE INTO") && c.Contains("WITH (HOLDLOCK, HOLDLOCK, ROWLOCK)"));
      var loaded = await AssertDbContext.TestEntities.ToDictionaryAsync(e => e.Id, e => e.Count);
      loaded.Should().BeEquivalentTo(new Dictionary<Guid, int> { [existingEntity.Id] = 42, [newEntity.Id] = 7 });
   }

   [Fact]
   public async Task Should_throw_error_8672_When_two_entities_match_the_same_row()
   {
      var id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C05");
      ArrangeDbContext.Add(new TestEntity { Id = id, RequiredName = "RequiredName", Count = 0 });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[] { new TestEntity { Id = id, RequiredName = "RequiredName", Count = 1 }, new TestEntity { Id = id, RequiredName = "RequiredName", Count = 2 } };

      (await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions()))
                .Should().ThrowAsync<SqlException>())
         .Which.Number.Should().Be(8672);

      (await AssertDbContext.TestEntities.SingleAsync()).Count.Should().Be(0);
   }

   [Fact]
   public async Task Should_throw_error_2627_When_two_new_entities_have_the_same_primary_key()
   {
      var id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C06");
      var entities = new[] { new TestEntity { Id = id, RequiredName = "RequiredName", Count = 1 }, new TestEntity { Id = id, RequiredName = "RequiredName", Count = 2 } };

      (await SUT.Awaiting(sut => sut.BulkInsertOrUpdateAsync(entities, new SqlServerBulkInsertOrUpdateOptions()))
                .Should().ThrowAsync<SqlException>())
         .Which.Number.Should().Be(2627);

      (await AssertDbContext.TestEntities.CountAsync()).Should().Be(0);
   }

   [Fact]
   public async Task Should_insert_both_entities_When_two_new_entities_have_the_same_non_unique_key()
   {
      var entities = new[]
                     {
                        new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C07"), Name = "x", RequiredName = "RequiredName" },
                        new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C08"), Name = "x", RequiredName = "RequiredName" }
                     };
      var options = new SqlServerBulkInsertOrUpdateOptions { KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => e.Name) };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(entities, options);

      affectedRows.Should().Be(2);
      (await AssertDbContext.TestEntities.Select(e => e.Id).ToListAsync()).Should().BeEquivalentTo(entities.Select(e => e.Id));
   }

   [Fact]
   public async Task Should_update_all_matching_rows_and_insert_nothing_When_key_properties_are_not_unique()
   {
      ArrangeDbContext.AddRange(new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C09"), Name = "x", RequiredName = "RequiredName", Count = 0 },
                                new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C0A"), Name = "x", RequiredName = "RequiredName", Count = 0 });
      await ArrangeDbContext.SaveChangesAsync();

      var entity = new TestEntity { Id = new Guid("7A1C3E5B-2D4F-4A6B-8C9D-0E1F2A3B4C0B"), Name = "x", RequiredName = "RequiredName", Count = 5 };
      var options = new SqlServerBulkInsertOrUpdateOptions
                    {
                       KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => e.Name),
                       PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => new { e.Count })
                    };

      var affectedRows = await SUT.BulkInsertOrUpdateAsync(new[] { entity }, options);

      affectedRows.Should().Be(2);
      var loaded = await AssertDbContext.TestEntities.ToListAsync();
      loaded.Should().HaveCount(2).And.AllSatisfy(e => e.Count.Should().Be(5));
   }
}
