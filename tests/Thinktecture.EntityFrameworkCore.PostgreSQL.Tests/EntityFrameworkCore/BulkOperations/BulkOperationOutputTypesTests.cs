using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

[Collection("NpgsqlTests")]
public class BulkOperationOutputTypesTests(NpgsqlFixture npgsqlFixture)
{
   // EF Core caches the model per context type, so the table name is the same for all instances of the context.
   private static readonly string _tableName = $"BulkOperationOutputTypes_{Guid.NewGuid():N}";

   [Fact]
   public async Task Should_return_all_scalar_types_When_the_whole_entity_is_read()
   {
      var options = new DbContextOptionsBuilder<ScalarDbContext>()
                    .UseNpgsql(npgsqlFixture.ConnectionString, builder => builder.AddBulkOperationSupport())
                    .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning))
                    .Options;
      await using var context = new ScalarDbContext(options);

      try
      {
         await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

         var entity = new ScalarEntity
                      {
                         Id = new Guid("8E5E0F7A-4C55-4B43-9E52-2B1D0C9F7A12"),
                         At = new DateTimeOffset(2026, 7, 8, 9, 10, 11, TimeSpan.Zero),
                         Span = new TimeSpan(1, 2, 3),
                         Moment = new DateTime(2026, 7, 8, 9, 10, 11, DateTimeKind.Utc),
                         Day = new DateOnly(2026, 7, 8),
                         Time = new TimeOnly(9, 10, 11),
                         Amount = 12.34m,
                         Ratio = 0.5,
                         Small = 1.5f,
                         Flag = true,
                         Short = 1_000,
                         Big = 10_000_000_000,
                         Letter = 'x',
                         Bytes = [1, 2, 3],
                         Text = "text",
                         Numbers = [1, 2, 3],
                         Names = ["a", "b"],
                         Kind = OutputKind.Second,
                         Flags = OutputFlags.A | OutputFlags.C,
                         Converted = new ConvertibleClass(42)
                      };

         var result = await context.BulkInsertOrUpdateAsync(new[] { entity }, new NpgsqlBulkInsertOrUpdateOptions(), row => row.New);

         await using var assertContext = new ScalarDbContext(options);
         var loaded = await assertContext.Set<ScalarEntity>().SingleAsync();

         result.Should().ContainSingle().Which.Should().BeEquivalentTo(loaded);
      }
      finally
      {
         await context.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS \"{_tableName}\"");
      }
   }

   private sealed class ScalarEntity
   {
      public Guid Id { get; set; }
      public DateTimeOffset At { get; set; }
      public TimeSpan Span { get; set; }
      public DateTime Moment { get; set; }
      public DateOnly Day { get; set; }
      public TimeOnly Time { get; set; }
      public decimal Amount { get; set; }
      public double Ratio { get; set; }
      public float Small { get; set; }
      public bool Flag { get; set; }
      public short Short { get; set; }
      public long Big { get; set; }
      public char Letter { get; set; }
      public byte[] Bytes { get; set; } = [];
      public string Text { get; set; } = string.Empty;
      public int[] Numbers { get; set; } = [];
      public List<string> Names { get; set; } = [];
      public OutputKind Kind { get; set; }
      public OutputFlags Flags { get; set; }
      public ConvertibleClass? Converted { get; set; }
   }

   private enum OutputKind
   {
      First,
      Second
   }

   [Flags]
   private enum OutputFlags
   {
      None = 0,
      A = 1,
      B = 2,
      C = 4
   }

   private sealed class ScalarDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<ScalarEntity>(builder =>
                                           {
                                              builder.ToTable(_tableName);
                                              builder.Property(e => e.Converted).HasConversion(c => c!.Key, key => new ConvertibleClass(key));
                                           });
      }
   }
}
