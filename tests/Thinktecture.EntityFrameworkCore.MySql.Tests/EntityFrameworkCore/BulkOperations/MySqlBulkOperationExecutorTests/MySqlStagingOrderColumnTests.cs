using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.MySqlBulkOperationExecutorTests;

// The staging table of bulk update and upsert declares an order column and copies the staged columns with "SELECT ... FROM target LIMIT 0".
// MySQL merges a selected column into the declared column with the same name without an error, so the order column must not have the name of a staged column.
[Collection(MySqlTestCollection.NAME)]
public sealed class MySqlStagingOrderColumnTests : MySqlIntegrationTestsBase
{
   private const string _TABLE = "StagingOrderColumnEntities";

   private MySqlBulkOperationExecutor SUT => field ??= ActDbContext.GetService<MySqlBulkOperationExecutor>();

   private string CreateStatement => ExecutedCommands.Should().ContainSingle(command => command.StartsWith("CREATE TEMPORARY TABLE", StringComparison.Ordinal)).Subject;

   private string InsertFromStagingStatement => ExecutedCommands.Should().ContainSingle(command => command.Contains(" ORDER BY s.`", StringComparison.Ordinal)).Subject;

   public MySqlStagingOrderColumnTests(ITestOutputHelper testOutputHelper, MySqlContainerFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_insert_the_rows_in_input_order_When_a_staged_column_has_the_name_of_the_order_column(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;

      await WithTableAsync("__ord", "Other", async () =>
                                             {
                                                // The parent has the higher value. An INSERT in the order of the entity values inserts the child first (error 1452).
                                                var affectedRows = await SUT.BulkInsertOrUpdateAsync([
                                                                                                        new StagingOrderColumnEntity { Id = 1, Ord = 500 },
                                                                                                        new StagingOrderColumnEntity { Id = 2, Ord = 400, ParentId = 1 }
                                                                                                     ],
                                                                                                     new MySqlBulkInsertOrUpdateOptions());

                                                affectedRows.Should().Be(2);
                                                CreateStatement.Should().Contain("(`__ord1` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, UNIQUE (`Id`))");
                                                InsertFromStagingStatement.Should().EndWith("ORDER BY s.`__ord1`;");
                                                (await LoadAsync()).Should().Equal((1, (long?)500, (long?)null, (int?)null), (2, (long?)400, (long?)null, (int?)1));
                                             });
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_update_rows_with_equal_values_When_a_staged_column_has_the_name_of_the_order_column(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;

      await WithTableAsync("__ord", "Other", async () =>
                                             {
                                                ArrangeDbContext.AddRange(new StagingOrderColumnEntity { Id = 1, Ord = 1 }, new StagingOrderColumnEntity { Id = 2, Ord = 2 });
                                                await ArrangeDbContext.SaveChangesAsync();

                                                // Equal values in the order column collide with its primary key (error 1062).
                                                var affectedRows = await SUT.BulkUpdateAsync([
                                                                                                new StagingOrderColumnEntity { Id = 1, Ord = 7 },
                                                                                                new StagingOrderColumnEntity { Id = 2, Ord = 7 }
                                                                                             ],
                                                                                             new MySqlBulkUpdateOptions());

                                                affectedRows.Should().Be(2);
                                                CreateStatement.Should().Contain("(`__ord1` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, UNIQUE (`Id`))");
                                                (await LoadAsync()).Should().Equal((1, (long?)7, (long?)null, (int?)null), (2, (long?)7, (long?)null, (int?)null));
                                             });
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_write_zero_and_null_When_a_staged_column_has_the_name_of_the_order_column(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;

      await WithTableAsync("__ord", "Other", async () =>
                                             {
                                                ArrangeDbContext.AddRange(new StagingOrderColumnEntity { Id = 1, Ord = 5 }, new StagingOrderColumnEntity { Id = 2, Ord = 5 });
                                                await ArrangeDbContext.SaveChangesAsync();

                                                // An AUTO_INCREMENT column generates a number for 0 and for NULL, and the UPDATE would write this number to the target.
                                                var affectedRows = await SUT.BulkUpdateAsync([
                                                                                                new StagingOrderColumnEntity { Id = 1, Ord = 0 },
                                                                                                new StagingOrderColumnEntity { Id = 2, Ord = null }
                                                                                             ],
                                                                                             new MySqlBulkUpdateOptions());

                                                affectedRows.Should().Be(2);
                                                (await LoadAsync()).Should().Equal((1, (long?)0, (long?)null, (int?)null), (2, (long?)null, (long?)null, (int?)null));
                                             });
   }

   [Fact]
   public async Task Should_use_the_next_name_When_a_key_column_has_the_name_of_the_order_column_in_another_case()
   {
      await WithTableAsync("__ORD", "Other", async () =>
                                             {
                                                // MySQL column names are case-insensitive, so "__ORD" is merged into "__ord" as well.
                                                var affectedRows = await SUT.BulkInsertOrUpdateAsync([
                                                                                                        new StagingOrderColumnEntity { Id = 1, Ord = 500 },
                                                                                                        new StagingOrderColumnEntity { Id = 2, Ord = 400, ParentId = 1 }
                                                                                                     ],
                                                                                                     new MySqlBulkInsertOrUpdateOptions
                                                                                                     {
                                                                                                        KeyProperties = IEntityPropertiesProvider.Include<StagingOrderColumnEntity>(e => e.Ord)
                                                                                                     });

                                                affectedRows.Should().Be(2);
                                                CreateStatement.Should().Contain("(`__ord1` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, UNIQUE (`__ORD`))");
                                                InsertFromStagingStatement.Should().EndWith("ORDER BY s.`__ord1`;");
                                                (await LoadAsync()).Should().Equal((1, (long?)500, (long?)null, (int?)null), (2, (long?)400, (long?)null, (int?)1));
                                             });
   }

   [Fact]
   public async Task Should_use_the_third_name_When_the_second_name_is_the_name_of_a_staged_column_as_well()
   {
      await WithTableAsync("__ord", "__ORD1", async () =>
                                              {
                                                 var affectedRows = await SUT.BulkInsertOrUpdateAsync([
                                                                                                         new StagingOrderColumnEntity { Id = 1, Ord = 7, Other = 3 },
                                                                                                         new StagingOrderColumnEntity { Id = 2, Ord = 7, Other = 3 }
                                                                                                      ],
                                                                                                      new MySqlBulkInsertOrUpdateOptions());

                                                 affectedRows.Should().Be(2);
                                                 CreateStatement.Should().Contain("(`__ord2` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, UNIQUE (`Id`))");
                                                 InsertFromStagingStatement.Should().EndWith("ORDER BY s.`__ord2`;");
                                                 (await LoadAsync()).Should().Equal((1, (long?)7, (long?)3, (int?)null), (2, (long?)7, (long?)3, (int?)null));
                                              });
   }

   [Fact]
   public async Task Should_keep_the_default_name_When_the_column_with_that_name_is_not_staged()
   {
      await WithTableAsync("__ord", "Other", async () =>
                                             {
                                                ArrangeDbContext.Add(new StagingOrderColumnEntity { Id = 1, Ord = 5, Other = 1 });
                                                await ArrangeDbContext.SaveChangesAsync();

                                                var affectedRows = await SUT.BulkUpdateAsync([new StagingOrderColumnEntity { Id = 1, Ord = 9, Other = 2 }],
                                                                                             new MySqlBulkUpdateOptions { PropertiesToUpdate = IEntityPropertiesProvider.Include<StagingOrderColumnEntity>(e => e.Other) });

                                                affectedRows.Should().Be(1);

                                                // The SELECT lists the staged columns only, so the column "__ord" of the target is no collision.
                                                CreateStatement.Should().Contain("(`__ord` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, UNIQUE (`Id`)) SELECT `Id`, `Other` FROM");
                                                (await LoadAsync()).Should().Equal((1, (long?)5, (long?)2, (int?)null));
                                             });
   }

   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task Should_return_the_position_When_the_entity_has_a_column_with_the_default_name_of_the_order_column(bool useBulkCopy)
   {
      UseBulkCopy = useBulkCopy;

      await WithTableAsync("__ord", "Other", async () =>
                                             {
                                                ArrangeDbContext.AddRange(new StagingOrderColumnEntity { Id = 2, Ord = 1 }, new StagingOrderColumnEntity { Id = 4, Ord = 2 });
                                                await ArrangeDbContext.SaveChangesAsync();

                                                // The values of the entity column fall, so a rank of these values would return the positions in reverse order.
                                                var entities = new[]
                                                               {
                                                                  new StagingOrderColumnEntity { Id = 1, Ord = 400 },
                                                                  new StagingOrderColumnEntity { Id = 2, Ord = 300 },
                                                                  new StagingOrderColumnEntity { Id = 3, Ord = 200 },
                                                                  new StagingOrderColumnEntity { Id = 4, Ord = 100 }
                                                               };

                                                var upserted = await ActDbContext.BulkInsertOrUpdateAsync(entities, new MySqlBulkInsertOrUpdateOptions(), row => new { row.RowNumber, row.New.Id, row.New.Ord });

                                                upserted.OrderBy(row => row.RowNumber).Should().Equal(entities.Select((entity, index) => new { RowNumber = index, entity.Id, entity.Ord }));
                                                CreateStatement.Should().Contain("(`__ord1` BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, UNIQUE (`Id`))");
                                                ExecutedCommands.Should().ContainSingle(command => command.StartsWith("SELECT `__ord1` FROM ", StringComparison.Ordinal) && command.EndsWith(" ORDER BY `__ord1`;", StringComparison.Ordinal));
                                                ExecutedCommands.Where(command => command.StartsWith("SELECT d.`Id`, d.`__ord`, s.`__ord1` FROM ", StringComparison.Ordinal)).Should().HaveCount(2);

                                                var updated = await ActDbContext.BulkUpdateAsync(entities, new MySqlBulkUpdateOptions(), row => new { row.RowNumber, row.New.Id, row.New.Ord });

                                                updated.OrderBy(row => row.RowNumber).Should().Equal(entities.Select((entity, index) => new { RowNumber = index, entity.Id, entity.Ord }));
                                             });
   }

   // The model is configured per test, because the column names differ. The base class creates the tables of the standard model only, so the test creates its table.
   private async Task WithTableAsync(string ordColumn, string otherColumn, Func<Task> test)
   {
      ConfigureModel = builder => builder.Entity<StagingOrderColumnEntity>(b =>
                                                                           {
                                                                              b.ToTable(_TABLE);
                                                                              b.Property(e => e.Id).ValueGeneratedNever();
                                                                              b.Property(e => e.Ord).HasColumnName(ordColumn);
                                                                              b.Property(e => e.Other).HasColumnName(otherColumn);
                                                                              b.HasOne<StagingOrderColumnEntity>().WithMany().HasForeignKey(e => e.ParentId);
                                                                           });

      // A run that was stopped before its cleanup did not drop the table. CREATE TABLE would then fail with error 1050.
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS `{_TABLE}`");
      await ArrangeDbContext.Database.ExecuteSqlRawAsync($"CREATE TABLE `{_TABLE}` (`Id` int NOT NULL PRIMARY KEY, `{ordColumn}` bigint NULL, `{otherColumn}` bigint NULL, `ParentId` int NULL, CONSTRAINT `FK_{_TABLE}_Parent` FOREIGN KEY (`ParentId`) REFERENCES `{_TABLE}` (`Id`))");

      try
      {
         await test();
      }
      finally
      {
         await ArrangeDbContext.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS `{_TABLE}`");
      }
   }

   private async Task<List<(int Id, long? Ord, long? Other, int? ParentId)>> LoadAsync()
   {
      var entities = await AssertDbContext.Set<StagingOrderColumnEntity>().OrderBy(e => e.Id).ToListAsync();

      return entities.Select(e => (e.Id, e.Ord, e.Other, e.ParentId)).ToList();
   }

   private sealed class StagingOrderColumnEntity
   {
      public int Id { get; set; }
      public long? Ord { get; set; }
      public long? Other { get; set; }
      public int? ParentId { get; set; }
   }
}
