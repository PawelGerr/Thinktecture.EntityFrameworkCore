using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using Thinktecture.EntityFrameworkCore.TempTables;
using Thinktecture.TestDatabaseContext;

// ReSharper disable InconsistentNaming

#pragma warning disable CS0618 // TableName and Schema are obsolete; these tests cover the obsolete path on purpose.

namespace Thinktecture.EntityFrameworkCore.BulkOperations.NpgsqlBulkOperationExecutorTests;

// ReSharper disable once InconsistentNaming
public class BulkUpdateAsync : IntegrationTestsBase
{
   private NpgsqlBulkOperationExecutor SUT => field ??= ActDbContext.GetService<NpgsqlBulkOperationExecutor>();

   public BulkUpdateAsync(ITestOutputHelper testOutputHelper, NpgsqlFixture npgsqlFixture)
      : base(testOutputHelper, npgsqlFixture)
   {
   }

   [Fact]
   public async Task Should_not_throw_if_entities_is_empty()
   {
      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity>(), new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(0);
   }

   [Fact]
   public async Task Should_not_throw_if_key_property_is_not_present_in_PropertiesToUpdate()
   {
      var propertiesProvider = IEntityPropertiesProvider.Include<TestEntity>(entity => new { entity.Name });

      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity>(), new NpgsqlBulkUpdateOptions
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

      var affectedRows = await SUT.BulkUpdateAsync([entity_1, entity_2], new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(2);

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([entity_1, entity_2]);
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

      var affectedRows = await SUT.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(1);
      (await AssertDbContext.TestEntities.SingleAsync()).Name.Should().Be("UpdatedName");
   }

   [Fact]
   public async Task Should_keep_braces_in_table_name_of_table_name_provider()
   {
      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      var options = new NpgsqlBulkUpdateOptions { TableNameProvider = IBulkOperationTableNameProvider.ForRootEntity("missing{table}") };

      // The table does not exist. The error of the database proves that the name arrives with its braces.
      var exception = (await SUT.Awaiting(sut => sut.BulkUpdateAsync([entity], options))
                                .Should().ThrowAsync<PostgresException>()).Which;
      exception.SqlState.Should().Be("42P01");
      exception.MessageText.Should().Contain("missing{table}");
   }

   [Fact]
   public async Task Should_return_0_if_no_rows_match()
   {
      var entity = new TestEntity { Id = new Guid("5B9587A3-2312-43DF-9681-38EC22AD8606"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity> { new() { Id = new Guid("506E664A-9ADC-4221-9577-71DCFD73DE64"), RequiredName = "RequiredName" } }, new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(0);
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

      var affectedRows = await SUT.BulkUpdateAsync([entity_1], new NpgsqlBulkUpdateOptions());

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

      var affectedRows = await SUT.BulkUpdateAsync([entity],
                                                   new NpgsqlBulkUpdateOptions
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
      var affectedRows = await SUT.BulkUpdateAsync([entity_1, entity_2], new NpgsqlBulkUpdateOptions { PropertiesToUpdate = properties, KeyProperties = keyProperties });

      affectedRows.Should().Be(2);

      entity_1.Name = "value";
      entity_2.Name = null;

      entity_1.Count = 2;
      entity_2.Count = 1;

      var loadedEntities = await AssertDbContext.TestEntities.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([entity_1, entity_2]);
   }

   [Fact]
   public async Task Should_update_entity_with_auto_increment()
   {
      var entity = new TestEntityWithAutoIncrement { Name = "original value" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "Name";

      var affectedRows = await SUT.BulkUpdateAsync([entity],
                                                   new NpgsqlBulkUpdateOptions());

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
   public async Task Should_update_private_property()
   {
      var entity = new TestEntity { Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.SetPrivateField(1);

      var affectedRows = await SUT.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions());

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

      var affectedRows = await SUT.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntitiesWithShadowProperties.FirstOrDefaultAsync();
      loadedEntity.Should().NotBeNull();
      AssertDbContext.Entry(loadedEntity).Property("ShadowStringProperty").CurrentValue.Should().Be("value");
      AssertDbContext.Entry(loadedEntity).Property("ShadowIntProperty").CurrentValue.Should().Be(42);
   }

   [Fact]
   public async Task Should_update_column_with_converter()
   {
      var entity = new TestEntity { RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.ConvertibleClass = new ConvertibleClass(43);

      var affectedRows = await SUT.BulkUpdateAsync(new List<TestEntity> { entity }, new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = AssertDbContext.TestEntities.Single();
      loadedEntity.ConvertibleClass.Should().NotBeNull();
      loadedEntity.ConvertibleClass!.Key.Should().Be(43);
   }

   [Fact]
   public async Task Should_update_entity_with_ComplexType()
   {
      var testEntity = new TestEntityWithComplexType(new Guid("54FF93FC-6BE9-4F19-A52E-E517CA9FEAA7"),
                                                     new BoundaryValueObject(2, 5));

      ArrangeDbContext.Add(testEntity);
      await ArrangeDbContext.SaveChangesAsync();

      testEntity.Boundary = new BoundaryValueObject(10, 20);

      await SUT.BulkUpdateAsync([testEntity], new NpgsqlBulkUpdateOptions());

      var loadedEntities = await AssertDbContext.TestEntities_with_ComplexType.ToListAsync();
      loadedEntities.Should().BeEquivalentTo([testEntity]);
   }

   [Fact]
   public async Task Should_update_entity_with_auto_increment_having_custom_property_selector()
   {
      var entity = new TestEntityWithAutoIncrement { Name = "original value" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "Name";

      var affectedRows = await SUT.BulkUpdateAsync([entity],
                                                   new NpgsqlBulkUpdateOptions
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

      var affectedRows = await SUT.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions
                                                             {
                                                                PropertiesToUpdate = IEntityPropertiesProvider.Include<TestEntityWithBaseClass>(e => e.Name)
                                                             });

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntitiesWithBaseClass.FirstOrDefaultAsync();
      loadedEntity.Should().NotBeNull();
      loadedEntity.Name.Should().Be("changed");
   }

   [Fact]
   public async Task Should_update_entities_in_table_name_override()
   {
      await ActDbContext.Database.ExecuteSqlRawAsync($"""
         CREATE TABLE "{Schema}"."TestEntities_BulkUpdateRedirect" (LIKE "{Schema}"."TestEntities" INCLUDING ALL);
         INSERT INTO "{Schema}"."TestEntities_BulkUpdateRedirect" ("Id", "RequiredName", "Name", "Count", "NullableCount", "ConvertibleClass", "ParentId", "PropertyWithBackingField", "_privateField")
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

         var affectedRows = await SUT.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions { TableName = "TestEntities_BulkUpdateRedirect", Schema = Schema });

         affectedRows.Should().Be(1);

         var redirectedNames = await AssertDbContext.Database
                                                   .SqlQueryRaw<string>($"""SELECT "Name" FROM "{Schema}"."TestEntities_BulkUpdateRedirect" """)
                                                   .ToListAsync();
         redirectedNames.Should().HaveCount(1);
         redirectedNames[0].Should().Be("UpdatedName");
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"""DROP TABLE IF EXISTS "{Schema}"."TestEntities_BulkUpdateRedirect" """);
      }
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_update_entities_in_table_from_table_name_provider(bool useGenericOptions)
   {
      await ActDbContext.Database.ExecuteSqlRawAsync($"""
         CREATE TABLE "{Schema}"."TestEntities_BulkUpdateRedirect" (LIKE "{Schema}"."TestEntities" INCLUDING ALL);
         INSERT INTO "{Schema}"."TestEntities_BulkUpdateRedirect" ("Id", "RequiredName", "Name", "Count", "NullableCount", "ConvertibleClass", "ParentId", "PropertyWithBackingField", "_privateField")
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
                                         : new NpgsqlBulkUpdateOptions { TableNameProvider = provider };

         var affectedRows = await SUT.BulkUpdateAsync([entity], options);

         affectedRows.Should().Be(1);

         var redirectedNames = await AssertDbContext.Database
                                                   .SqlQueryRaw<string>($"""SELECT "Name" FROM "{Schema}"."TestEntities_BulkUpdateRedirect" """)
                                                   .ToListAsync();
         redirectedNames.Should().HaveCount(1);
         redirectedNames[0].Should().Be("UpdatedName");
         provider.RequestedEntityTypes.Should().ContainSingle();
      }
      finally
      {
         await ActDbContext.Database.ExecuteSqlRawAsync($"""DROP TABLE IF EXISTS "{Schema}"."TestEntities_BulkUpdateRedirect" """);
      }
   }

   [Fact]
   public async Task Should_update_entity_with_jsonb_and_json_columns()
   {
      var entity = new TestEntityWithJsonColumns
                   {
                      Id = new Guid("40B5CA93-5C02-48AD-B8A1-12BC13313866"),
                      JsonbColumn = """{"key": "original"}""",
                      JsonColumn = """{"key": "original"}"""
                   };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.JsonbColumn = """{"key": "updated"}""";
      entity.JsonColumn = """{"key": "updated"}""";

      var affectedRows = await SUT.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(1);

      var loadedEntity = await AssertDbContext.TestEntitiesWithJsonColumns.SingleAsync();
      loadedEntity.JsonbColumn.Should().Be("""{"key": "updated"}""");
      loadedEntity.JsonColumn.Should().Be("""{"key": "updated"}""");
   }

   [Fact]
   public async Task Should_throw_when_trying_to_update_temp_table_entity_without_table_name()
   {
      ConfigureModel = builder => builder.ConfigureTempTable<int>();

      await SUT.Invoking(sut => sut.BulkUpdateAsync(new List<TempTable<int>> { new(0) }, new NpgsqlBulkUpdateOptions()))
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

      var affectedRows = await SUT.BulkUpdateAsync(new[] { tempEntity }, new NpgsqlBulkUpdateOptions { TableName = "TestEntities", Schema = Schema });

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

      await SUT.Awaiting(sut => sut.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions()))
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

      await SUT.Awaiting(sut => sut.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions()))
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

      await SUT.Awaiting(sut => sut.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions()))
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

      var affectedRows = await SUT.BulkUpdateAsync(updated, new NpgsqlBulkUpdateOptions());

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

      var affectedRows = await SUT.BulkUpdateAsync(updated, new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(2);
      var loaded = await AssertDbContext.TestEntitiesWithStructsInOptionalComplexType.ToListAsync();
      loaded.Should().BeEquivalentTo(updated);

      var structColumns = await TestEntityWithStructsInOptionalComplexType.QueryStructColumns(AssertDbContext, $"\"{Schema}\".\"TestEntitiesWithStructsInOptionalComplexType\"").ToListAsync();
      structColumns.Should().BeEquivalentTo(updated.Select(TestEntityWithStructsInOptionalComplexType.StructColumns.From));
   }

   [Fact]
   public async Task Should_update_entity_When_system_columns_are_mapped()
   {
      ConfigureModel = builder => builder.Entity<TestEntity>(entityBuilder =>
                                                              {
                                                                 entityBuilder.Property<uint>("Version").IsRowVersion(); // mapped to "xmin"
                                                                 entityBuilder.Property<uint>("tableoid").HasColumnType("oid").ValueGeneratedOnAddOrUpdate();
                                                              });

      var entity = new TestEntity { Id = new Guid("A3E0B1C2-0001-4B6E-9C1D-7F2A5B8C9D01"), RequiredName = "RequiredName" };
      ArrangeDbContext.Add(entity);
      await ArrangeDbContext.SaveChangesAsync();

      entity.Name = "changed";
      var affectedRows = await SUT.BulkUpdateAsync([entity], new NpgsqlBulkUpdateOptions());

      affectedRows.Should().Be(1);
      (await AssertDbContext.TestEntities.SingleAsync()).Name.Should().Be("changed");
   }

   [Theory]
   [InlineData(false, false)]
   [InlineData(false, true)]
   [InlineData(true, false)]
   [InlineData(true, true)]
   public async Task Should_throw_NotSupportedException_before_the_first_statement_When_a_system_column_is_a_key_property(bool withPropertiesToUpdate, bool withOutput)
   {
      ConfigureModel = builder => builder.Entity<TestEntity>().Property(e => e.ConvertibleClass).HasConversion<uint>(c => (uint)c!.Key, v => new ConvertibleClass((int)v)).IsRowVersion(); // mapped to "xmin"

      var entity = new TestEntity { Id = new Guid("A3E0B1C2-0004-4B6E-9C1D-7F2A5B8C9D01"), RequiredName = "RequiredName", ConvertibleClass = new ConvertibleClass(1) };
      var options = new NpgsqlBulkUpdateOptions
                    {
                       KeyProperties = IEntityPropertiesProvider.Include<TestEntity>(e => new { e.Id, e.ConvertibleClass }),
                       PropertiesToUpdate = withPropertiesToUpdate ? IEntityPropertiesProvider.Include<TestEntity>(e => e.Name) : null
                    };

      Func<Task> act = withOutput
                          ? () => SUT.BulkUpdateAsync([entity], options, row => row.New.Id)
                          : () => SUT.BulkUpdateAsync([entity], options);

      await act.Should().ThrowAsync<NotSupportedException>().WithMessage("The PostgreSQL system column 'xmin' cannot be used as a key property*");
      ExecutedCommands.Should().NotContain(c => c.Contains("CREATE TEMP TABLE"));
   }
}
