using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.TestDatabaseContext;

// ReSharper disable InconsistentNaming

#pragma warning disable CS0618 // TableName and Schema are obsolete; these tests cover the obsolete path on purpose.

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqlServerBulkOperationExecutorTests;

// ReSharper disable once InconsistentNaming
public class BulkUpdateAsync : IntegrationTestsBase
{
   private SqlServerBulkOperationExecutor? _sut;

   private SqlServerBulkOperationExecutor SUT => _sut ??= ActDbContext.GetService<SqlServerBulkOperationExecutor>();

   public BulkUpdateAsync(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : base(testOutputHelper, sqlServerFixture)
   {
   }

   [Fact]
   public async Task Should_not_throw_if_entities_is_empty()
   {
      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity>(), new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(0);
   }

   [Fact]
   public async Task Should_not_throw_if_key_property_is_not_present_in_PropertiesToUpdate()
   {
      var propertiesProvider = IEntityPropertiesProvider.Include<TestEntity>(entity => new { entity.Name });

      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity>(), new SqlServerBulkUpdateOptions
                                                                           {
                                                                              PropertiesToUpdate = propertiesProvider
                                                                           });

      affectedRows.Should().Be(0);
   }

   [Fact]
   public async Task Should_update_column_with_converter()
   {
      var entity = new TestEntity { RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.ConvertibleClass = new ConvertibleClass(43);

      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity> { entity }, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = AssertDbContext.TestEntities.Single();
      loadedEntity.ConvertibleClass.Should().NotBeNull();
      loadedEntity.ConvertibleClass!.Key.Should().Be(43);
   }

   [Fact]
   public async Task Should_return_0_if_no_rows_match()
   {
      var entity = new TestEntity { Id = new Guid("5B9587A3-2312-43DF-9681-38EC22AD8606"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity> { new() { Id = new Guid("506E664A-9ADC-4221-9577-71DCFD73DE64"), RequiredName = "RequiredName" } }, new SqlServerBulkUpdateOptions());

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

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity_1, entity_2 }, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { entity_1, entity_2 });
   }

   [Fact]
   public async Task Should_update_entities_if_default_value_contains_braces()
   {
      // The temp table of the bulk update copies the default value of the model.
      ConfigureModel = builder => builder.Entity<TestEntity>().Property(e => e.Name).HasDefaultValue("{}");

      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), Name = "Name", RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "UpdatedName";

      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity> { entity }, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(1);
      (await AssertDbContext.TestEntities.SingleAsync()).Name.Should().Be("UpdatedName");
   }

   [Fact]
   public async Task Should_keep_braces_in_table_name_of_table_name_provider()
   {
      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      var options = new SqlServerBulkUpdateOptions { TableNameProvider = IBulkOperationTableNameProvider.ForRootEntity("missing{table}") };

      // The table does not exist. The error of the database proves that the name arrives with its braces.
      (await SUT.Awaiting(sut => sut.BulkUpdateAsync(new List<TestEntity> { entity }, options))
                .Should().ThrowAsync<SqlException>())
         .Which.Message.Should().Contain("missing{table}");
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
      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity_1, entity_2 }, new SqlServerBulkUpdateOptions { PropertiesToUpdate = properties, KeyProperties = keyProperties });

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

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity_1 }, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(1);

      entity_2.Name = default;
      entity_2.Count = default;

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { entity_1, entity_2 });
   }

   [Fact]
   public async Task Should_update_private_property()
   {
      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.SetPrivateField(1);

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntities.FirstOrDefaultAsync();
      loadedEntity.Should().NotBeNull();
      loadedEntity.GetPrivateField().Should().Be(1);
   }

   [Fact]
   public async Task Should_update_shadow_properties()
   {
      var entity = new TestEntityWithShadowProperties { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866") };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      ActDbContext.Entry(entity).Property("ShadowStringProperty").CurrentValue = "value";
      ActDbContext.Entry(entity).Property("ShadowIntProperty").CurrentValue = 42;

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntitiesWithShadowProperties.FirstOrDefaultAsync();
      loadedEntity.Should().NotBeNull();
      AssertDbContext.Entry(loadedEntity).Property("ShadowStringProperty").CurrentValue.Should().Be("value");
      AssertDbContext.Entry(loadedEntity).Property("ShadowIntProperty").CurrentValue.Should().Be(42);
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

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions());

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
      var entity = new TestEntityWithRowVersion { Id = new Guid("EBC95620-4D80-4318-9B92-AD7528B2965C") };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.RowVersion = Int32.MaxValue;

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntitiesWithRowVersion.FirstOrDefaultAsync();
      loadedEntity.Should().NotBeNull();
      loadedEntity.Id.Should().Be(new Guid("EBC95620-4D80-4318-9B92-AD7528B2965C"));
      loadedEntity.RowVersion.Should().NotBe(Int32.MaxValue);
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

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity },
                                                   new SqlServerBulkUpdateOptions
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
   public async Task Should_update_entity_with_auto_increment()
   {
      var entity = new TestEntityWithAutoIncrement { Name = "original value" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "Name";

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity },
                                                   new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntities = await AssertDbContext.TestEntitiesWithAutoIncrement.ToListAsync();
      loadedEntities.Should().HaveCount(1);
      var loadedEntity = loadedEntities[0];
      loadedEntity.Id.Should().NotBe(0);
      loadedEntity.Should().BeEquivalentTo(new TestEntityWithAutoIncrement
                                           {
                                              Id = loadedEntity.Id,
                                              Name = "Name"
                                           });
   }

   [Fact]
   public async Task Should_update_entity_with_auto_increment_having_custom_property_selector()
   {
      var entity = new TestEntityWithAutoIncrement { Name = "original value" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "Name";

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity },
                                                   new SqlServerBulkUpdateOptions
                                                   {
                                                      KeyProperties = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => e.Id),
                                                      PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntityWithAutoIncrement>(e => new
                                                                                                                                               {
                                                                                                                                                  e.Id,
                                                                                                                                                  e.Name
                                                                                                                                               })
                                                   });

      affectedRows.Should().Be(1);

      var loadedEntities = await AssertDbContext.TestEntitiesWithAutoIncrement.ToListAsync();
      loadedEntities.Should().HaveCount(1);
      var loadedEntity = loadedEntities[0];
      loadedEntity.Id.Should().NotBe(0);
      loadedEntity.Should().BeEquivalentTo(new TestEntityWithAutoIncrement
                                           {
                                              Id = entity.Id,
                                              Name = "Name"
                                           });
   }

   [Fact]
   public async Task Should_update_property_of_base_class()
   {
      var entity = new TestEntityWithBaseClass { Id = new Guid("3D3AECE7-3B5A-48C6-9C8C-CAB7FFE2120D"), Name = "Initial" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "changed";

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions
                                                                     {
                                                                        PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntityWithBaseClass>(e => e.Name)
                                                                     });

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntitiesWithBaseClass.FirstOrDefaultAsync();
      loadedEntity.Should().NotBeNull();
      loadedEntity.Name.Should().Be("changed");
   }

   [Fact]
   public async Task Should_insert_and_update_TestEntity_with_ComplexType()
   {
      // Arrange
      var testEntity = new TestEntityWithComplexType(new Guid("54FF93FC-6BE9-4F19-A52E-E517CA9FEAA7"),
                                                     new BoundaryValueObject(2, 5));

      ArrangeDbContext.Add(testEntity);
      await ArrangeDbContext.SaveChangesAsync();

      // Act
      testEntity.Boundary = new BoundaryValueObject(10, 20);

      await SUT.BulkUpdateAsync(new[] { testEntity }, new SqlServerBulkUpdateOptions());

      var loadedEntities = await AssertDbContext.TestEntities_with_ComplexType.ToListAsync();
      loadedEntities.Should().BeEquivalentTo(new[] { testEntity });
   }

   [Fact]
   public async Task Should_update_entities_in_table_name_override()
   {
      await ActDbContext.Database.ExecuteSqlRawAsync($"""
         SELECT TOP 0 * INTO [{Schema}].[TestEntities_BulkUpdateRedirect] FROM [{Schema}].[TestEntities];
         ALTER TABLE [{Schema}].[TestEntities_BulkUpdateRedirect] ADD PRIMARY KEY ([Id]);
         INSERT INTO [{Schema}].[TestEntities_BulkUpdateRedirect] ([Id], [RequiredName], [Name], [Count], [NullableCount], [ConvertibleClass], [ParentId], [PropertyWithBackingField], [_privateField])
         VALUES ('40B5CA93-5C02-48AD-B8A1-12BC13313866', 'RequiredName', NULL, 0, NULL, NULL, NULL, 0, 0);
         """);

      try
      {
         var entity = new TestEntity
                      {
                         Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                         RequiredName = "RequiredName",
                         Name = "UpdatedName",
                         Count = 99
                      };

         var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions { TableName = "TestEntities_BulkUpdateRedirect" });

         affectedRows.Should().Be(1);

         var redirectedNames = await AssertDbContext.Database
                                                   .SqlQueryRaw<string>($"SELECT [Name] FROM [{Schema}].[TestEntities_BulkUpdateRedirect]")
                                                   .ToListAsync();
         redirectedNames.Should().HaveCount(1);
         redirectedNames[0].Should().Be("UpdatedName");
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS [{Schema}].[TestEntities_BulkUpdateRedirect]");
      }
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_update_entities_in_table_from_table_name_provider(bool useGenericOptions)
   {
      await ActDbContext.Database.ExecuteSqlRawAsync($"""
         SELECT TOP 0 * INTO [{Schema}].[TestEntities_BulkUpdateRedirect] FROM [{Schema}].[TestEntities];
         ALTER TABLE [{Schema}].[TestEntities_BulkUpdateRedirect] ADD PRIMARY KEY ([Id]);
         INSERT INTO [{Schema}].[TestEntities_BulkUpdateRedirect] ([Id], [RequiredName], [Name], [Count], [NullableCount], [ConvertibleClass], [ParentId], [PropertyWithBackingField], [_privateField])
         VALUES ('40B5CA93-5C02-48AD-B8A1-12BC13313866', 'RequiredName', NULL, 0, NULL, NULL, NULL, 0, 0);
         """);

      try
      {
         var entity = new TestEntity
                      {
                         Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                         RequiredName = "RequiredName",
                         Name = "UpdatedName",
                         Count = 99
                      };
         var provider = new SuffixTableNameProvider("_BulkUpdateRedirect");

         IBulkUpdateOptions options = useGenericOptions
                                         ? new GenericBulkOperationOptions { TableNameProvider = provider }
                                         : new SqlServerBulkUpdateOptions { TableNameProvider = provider };

         var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, options);

         affectedRows.Should().Be(1);

         var redirectedNames = await AssertDbContext.Database
                                                   .SqlQueryRaw<string>($"SELECT [Name] FROM [{Schema}].[TestEntities_BulkUpdateRedirect]")
                                                   .ToListAsync();
         redirectedNames.Should().HaveCount(1);
         redirectedNames[0].Should().Be("UpdatedName");
         provider.RequestedEntityTypes.Should().ContainSingle();
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS [{Schema}].[TestEntities_BulkUpdateRedirect]");
      }
   }

   [Fact]
   public async Task Should_throw_when_trying_to_update_temp_table_entity_without_table_name()
   {
      ConfigureModel = builder => builder.ConfigureTempTable<int>();

      await SUT.Invoking(sut => sut.BulkUpdateAsync(new List<TempTable<int>> { new(0) }, new SqlServerBulkUpdateOptions()))
               .Should().ThrowAsync<InvalidOperationException>()
               .WithMessage("*configured as a temp table entity*Provide the target table name*");
   }

   [Fact]
   public async Task Should_update_temp_table_entity_when_table_name_is_provided()
   {
      ConfigureModel = builder => builder.ConfigureTempTableEntity<TestEntityTempTable>(false, TestEntityTempTable.Configure);

      var entity = new TestEntity
                   {
                      Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                      Name = "Name",
                      RequiredName = "RequiredName",
                      Count = 42
                   };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      var tempEntity = new TestEntityTempTable
                       {
                          Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                          Name = "UpdatedName",
                          RequiredName = "RequiredName",
                          Count = 99
                       };

      var affectedRows = await SUT.BulkUpdateAsync(new[] { tempEntity }, new SqlServerBulkUpdateOptions { TableName = "TestEntities" });

      affectedRows.Should().Be(1);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().HaveCount(1);
      loadedEntities[0].Id.Should().Be(new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"));
      loadedEntities[0].Name.Should().Be("UpdatedName");
      loadedEntities[0].Count.Should().Be(99);
   }

   [Fact]
   public async Task Should_throw_on_update_of_inlined_owned_type()
   {
      ArrangeDbContext.TestEntities_Own_Inline.Add(new TestEntity_Owns_Inline { Id = new Guid("3A1B2FFF-8E11-44E5-80E5-8C7FEEDACEB3"), InlineEntity = new OwnedEntity { IntColumn = 1, StringColumn = "old" } });
      await ArrangeDbContext.SaveChangesAsync();

      var entity = await ActDbContext.TestEntities_Own_Inline.SingleAsync();
      entity.InlineEntity.IntColumn = 2;

      await SUT.Awaiting(sut => sut.BulkUpdateAsync([entity], new SqlServerBulkUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("Temp tables don't support owned entities.");

      (await AssertDbContext.TestEntities_Own_Inline.SingleAsync()).InlineEntity.IntColumn.Should().Be(1);
   }

   [Fact]
   public async Task Should_throw_on_update_of_owned_type_in_separate_table()
   {
      ArrangeDbContext.TestEntities_Own_SeparateOne.Add(new TestEntity_Owns_SeparateOne { Id = new Guid("7C00ABFE-875B-4396-BE51-3E898647A264"), SeparateEntity = new OwnedEntity { IntColumn = 1, StringColumn = "old" } });
      await ArrangeDbContext.SaveChangesAsync();

      var entity = await ActDbContext.TestEntities_Own_SeparateOne.SingleAsync();
      entity.SeparateEntity!.IntColumn = 2;

      await SUT.Awaiting(sut => sut.BulkUpdateAsync([entity], new SqlServerBulkUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("Temp tables don't support owned entities.");

      (await AssertDbContext.TestEntities_Own_SeparateOne.SingleAsync()).SeparateEntity!.IntColumn.Should().Be(1);
   }

   [Fact]
   public async Task Should_throw_on_update_of_owned_collection_in_separate_table()
   {
      ArrangeDbContext.TestEntities_Own_SeparateMany.Add(new TestEntity_Owns_SeparateMany { Id = new Guid("54FF93FC-6BE9-4F19-A52E-E517CA9FEAA7"), SeparateEntities = [new() { IntColumn = 1, StringColumn = "old" }] });
      await ArrangeDbContext.SaveChangesAsync();

      var entity = await ActDbContext.TestEntities_Own_SeparateMany.SingleAsync();
      entity.SeparateEntities[0].IntColumn = 2;

      await SUT.Awaiting(sut => sut.BulkUpdateAsync([entity], new SqlServerBulkUpdateOptions()))
               .Should().ThrowAsync<NotSupportedException>()
               .WithMessage("Temp tables don't support owned entities.");

      (await AssertDbContext.TestEntities_Own_SeparateMany.SingleAsync()).SeparateEntities.Single().IntColumn.Should().Be(1);
   }

   [Fact]
   public async Task Should_update_nullable_ComplexTypes_to_null_and_to_values()
   {
      var toNulls = TestEntityWithNullableComplexTypes.CreateWithValues(new Guid("6E3A0C4B-1F6F-4A7D-8E46-8C3B7D2F0001"));
      var toValues = TestEntityWithNullableComplexTypes.CreateWithNulls(new Guid("6E3A0C4B-1F6F-4A7D-8E46-8C3B7D2F0002"));
      ArrangeDbContext.AddRange(toNulls, toValues);
      await ArrangeDbContext.SaveChangesAsync();

      var updated = new[] { TestEntityWithNullableComplexTypes.CreateWithNulls(toNulls.Id), TestEntityWithNullableComplexTypes.CreateWithValues(toValues.Id) };

      var affectedRows = await SUT.BulkUpdateAsync(updated, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(2);
      var loaded = await AssertDbContext.TestEntitiesWithNullableComplexTypes.ToListAsync();
      loaded.Should().BeEquivalentTo(updated);
   }

   [Fact]
   public async Task Should_update_struct_members_of_null_ComplexType_to_null()
   {
      var toNulls = TestEntityWithStructsInOptionalComplexType.CreateWithValues(new Guid("9C1E2D3F-4A5B-4C6D-8E9F-0A1B2C3D0021"));
      var toValues = TestEntityWithStructsInOptionalComplexType.CreateWithNulls(new Guid("9C1E2D3F-4A5B-4C6D-8E9F-0A1B2C3D0022"));
      ArrangeDbContext.AddRange(toNulls, toValues);
      await ArrangeDbContext.SaveChangesAsync();

      var updated = new[] { TestEntityWithStructsInOptionalComplexType.CreateWithNulls(toNulls.Id), TestEntityWithStructsInOptionalComplexType.CreateWithValues(toValues.Id) };

      var affectedRows = await SUT.BulkUpdateAsync(updated, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(2);
      var loaded = await AssertDbContext.TestEntitiesWithStructsInOptionalComplexType.ToListAsync();
      loaded.Should().BeEquivalentTo(updated);

      var structColumns = await TestEntityWithStructsInOptionalComplexType.QueryStructColumns(AssertDbContext, $"\"{Schema}\".\"TestEntitiesWithStructsInOptionalComplexType\"").ToListAsync();
      structColumns.Should().BeEquivalentTo(updated.Select(TestEntityWithStructsInOptionalComplexType.StructColumns.From));
   }

   [Fact]
   public async Task Should_use_HOLDLOCK_by_default()
   {
      var entity = new TestEntity { Id = new Guid("2F4D6A1E-7C3B-4E5A-9D8F-1A2B3C4D5E01"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Count = 42;

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, new SqlServerBulkUpdateOptions());

      affectedRows.Should().Be(1);
      ExecutedCommands.Should().Contain(c => c.Contains("MERGE INTO") && c.Contains("WITH (HOLDLOCK)"));
      (await AssertDbContext.TestEntities.SingleAsync()).Count.Should().Be(42);
   }

   [Fact]
   public async Task Should_emit_HOLDLOCK_twice_When_HoldLock_is_added_to_the_default_MergeTableHints()
   {
      var entity = new TestEntity { Id = new Guid("2F4D6A1E-7C3B-4E5A-9D8F-1A2B3C4D5E02"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Count = 42;

      var options = new SqlServerBulkUpdateOptions { MergeTableHints = { SqlServerTableHintLimited.HoldLock, SqlServerTableHintLimited.RowLock } };
      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, options);

      affectedRows.Should().Be(1);
      ExecutedCommands.Should().Contain(c => c.Contains("MERGE INTO") && c.Contains("WITH (HOLDLOCK, HOLDLOCK, ROWLOCK)"));
      (await AssertDbContext.TestEntities.SingleAsync()).Count.Should().Be(42);
   }

   // Characterization of the current behavior. The docs tell users to keep SqlBulkCopyOptions.KeepIdentity.
   [Fact]
   public async Task Should_match_rows_by_generated_identity_values_When_temp_table_SqlBulkCopyOptions_lack_KeepIdentity()
   {
      await ArrangeIdentityRowsAsync((1, "one"), (2, "two"));

      var entities = new[] { new TestEntityWithAutoIncrement { Id = 2, Name = "two-new" }, new TestEntityWithAutoIncrement { Id = 1, Name = "one-new" } };
      var options = new SqlServerBulkUpdateOptions { TempTableOptions = { SqlBulkCopyOptions = SqlBulkCopyOptions.Default } };

      var affectedRows = await SUT.BulkUpdateAsync(entities, options);

      // The temp table generated the ids 1 and 2 in input order, so each value lands in the other row.
      affectedRows.Should().Be(2);
      var loaded = await AssertDbContext.TestEntitiesWithAutoIncrement.ToDictionaryAsync(e => e.Id, e => e.Name);
      loaded.Should().BeEquivalentTo(new Dictionary<int, string?> { [1] = "two-new", [2] = "one-new" });
   }

   // Characterization of the current behavior. The docs tell users to keep SqlBulkCopyOptions.KeepIdentity.
   [Fact]
   public async Task Should_update_no_row_When_key_values_are_10_and_20_and_temp_table_SqlBulkCopyOptions_lack_KeepIdentity()
   {
      await ArrangeIdentityRowsAsync((10, "ten"), (20, "twenty"));

      var entities = new[] { new TestEntityWithAutoIncrement { Id = 10, Name = "ten-new" }, new TestEntityWithAutoIncrement { Id = 20, Name = "twenty-new" } };
      var options = new SqlServerBulkUpdateOptions { TempTableOptions = { SqlBulkCopyOptions = SqlBulkCopyOptions.Default } };

      var affectedRows = await SUT.BulkUpdateAsync(entities, options);

      // The temp table generated other ids than 10 and 20, so no row matches.
      affectedRows.Should().Be(0);
      var loaded = await AssertDbContext.TestEntitiesWithAutoIncrement.ToDictionaryAsync(e => e.Id, e => e.Name);
      loaded.Should().BeEquivalentTo(new Dictionary<int, string?> { [10] = "ten", [20] = "twenty" });
   }

   [Fact]
   public async Task Should_update_rows_by_identity_key_When_temp_table_options_keep_KeepIdentity()
   {
      await ArrangeIdentityRowsAsync((1, "one"), (2, "two"));

      var entities = new[] { new TestEntityWithAutoIncrement { Id = 2, Name = "two-new" }, new TestEntityWithAutoIncrement { Id = 1, Name = "one-new" } };
      var options = new SqlServerBulkUpdateOptions { TempTableOptions = { BatchSize = 5_000 } };

      var affectedRows = await SUT.BulkUpdateAsync(entities, options);

      affectedRows.Should().Be(2);
      var loaded = await AssertDbContext.TestEntitiesWithAutoIncrement.ToDictionaryAsync(e => e.Id, e => e.Name);
      loaded.Should().BeEquivalentTo(new Dictionary<int, string?> { [1] = "one-new", [2] = "two-new" });
   }

   // Characterization of the current behavior. The docs tell users to keep SqlBulkCopyOptions.KeepIdentity.
   [Fact]
   public async Task Should_match_rows_by_generated_identity_values_When_identity_key_is_configured_by_convention_only()
   {
      // Removes the explicit UseIdentityColumn(), so the key has only what the conventions add. The table keeps its identity column.
      ConfigureModel = mb => mb.Entity<TestEntityWithAutoIncrement>().Property(e => e.Id).Metadata.SetValueGenerationStrategy(null);

      var annotation = ActDbContext.Model.FindEntityType(typeof(TestEntityWithAutoIncrement))!.FindProperty(nameof(TestEntityWithAutoIncrement.Id))!.FindAnnotation("SqlServer:ValueGenerationStrategy");
      annotation.Should().NotBeNull();
      annotation!.Value.Should().Be(SqlServerValueGenerationStrategy.IdentityColumn);

      // The runtime model has no configuration source, so the design-time model proves that ConfigureModel removed the explicit configuration.
      var designTimeAnnotation = (IConventionAnnotation)ActDbContext.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(TestEntityWithAutoIncrement))!.FindProperty(nameof(TestEntityWithAutoIncrement.Id))!.FindAnnotation("SqlServer:ValueGenerationStrategy")!;
      designTimeAnnotation.Value.Should().Be(SqlServerValueGenerationStrategy.IdentityColumn);
      designTimeAnnotation.GetConfigurationSource().Should().Be(ConfigurationSource.Convention);

      await ArrangeIdentityRowsAsync((1, "one"), (2, "two"));

      var entities = new[] { new TestEntityWithAutoIncrement { Id = 2, Name = "two-new" }, new TestEntityWithAutoIncrement { Id = 1, Name = "one-new" } };
      var options = new SqlServerBulkUpdateOptions { TempTableOptions = { SqlBulkCopyOptions = SqlBulkCopyOptions.Default } };

      var affectedRows = await SUT.BulkUpdateAsync(entities, options);

      affectedRows.Should().Be(2);
      var loaded = await AssertDbContext.TestEntitiesWithAutoIncrement.ToDictionaryAsync(e => e.Id, e => e.Name);
      loaded.Should().BeEquivalentTo(new Dictionary<int, string?> { [1] = "two-new", [2] = "one-new" });
   }

   [Fact]
   public async Task Should_throw_error_8672_When_two_entities_match_the_same_row()
   {
      var id = new Guid("2F4D6A1E-7C3B-4E5A-9D8F-1A2B3C4D5E03");
      ArrangeDbContext.Add(new TestEntity { Id = id, RequiredName = "RequiredName", Count = 0 });
      await ArrangeDbContext.SaveChangesAsync();

      var entities = new[] { new TestEntity { Id = id, RequiredName = "RequiredName", Count = 1 }, new TestEntity { Id = id, RequiredName = "RequiredName", Count = 2 } };

      (await SUT.Awaiting(sut => sut.BulkUpdateAsync(entities, new SqlServerBulkUpdateOptions()))
                .Should().ThrowAsync<SqlException>())
         .Which.Number.Should().Be(8672);

      (await AssertDbContext.TestEntities.SingleAsync()).Count.Should().Be(0);
   }

   [Fact]
   public async Task Should_update_all_matching_rows_When_key_properties_are_not_unique()
   {
      ArrangeDbContext.AddRange(new TestEntity { Id = new Guid("2F4D6A1E-7C3B-4E5A-9D8F-1A2B3C4D5E04"), Name = "x", RequiredName = "RequiredName", Count = 0 },
                                new TestEntity { Id = new Guid("2F4D6A1E-7C3B-4E5A-9D8F-1A2B3C4D5E05"), Name = "x", RequiredName = "RequiredName", Count = 0 });
      await ArrangeDbContext.SaveChangesAsync();

      var entity = new TestEntity { Id = new Guid("2F4D6A1E-7C3B-4E5A-9D8F-1A2B3C4D5E06"), Name = "x", RequiredName = "RequiredName", Count = 5 };
      var options = new SqlServerBulkUpdateOptions
                    {
                       KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => e.Name),
                       PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntity>(e => new { e.Count })
                    };

      var affectedRows = await SUT.BulkUpdateAsync(new[] { entity }, options);

      affectedRows.Should().Be(2);
      var loaded = await AssertDbContext.TestEntities.ToListAsync();
      loaded.Should().HaveCount(2).And.AllSatisfy(e => e.Count.Should().Be(5));
   }

   private async Task ArrangeIdentityRowsAsync(params (int Id, string Name)[] rows)
   {
      var entities = rows.Select(r => new TestEntityWithAutoIncrement { Id = r.Id, Name = r.Name }).ToList();
      await ArrangeDbContext.BulkInsertAsync(entities, new SqlServerBulkInsertOptions { SqlBulkCopyOptions = SqlBulkCopyOptions.KeepIdentity });
   }
}
