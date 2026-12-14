using Microsoft.Data.Sqlite;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

public class BulkOperationOutputTypesTests
{
   [Fact]
   public async Task Should_return_all_scalar_types_When_the_whole_entity_is_read()
   {
      await using var connection = new SqliteConnection("Data Source=:memory:");
      await connection.OpenAsync();

      var options = new DbContextOptionsBuilder<ScalarDbContext>()
                    .UseSqlite(connection, builder => builder.AddBulkOperationSupport())
                    .Options;
      await using var context = new ScalarDbContext(options);
      await context.Database.EnsureCreatedAsync();

      var entity = new SqliteScalarEntity
                   {
                      Id = new Guid("8E5E0F7A-4C55-4B43-9E52-2B1D0C9F7A12"),
                      At = new DateTimeOffset(2026, 7, 8, 9, 10, 11, TimeSpan.FromHours(2)),
                      Span = new TimeSpan(1, 2, 3),
                      Moment = new DateTime(2026, 7, 8, 9, 10, 11),
                      Day = new DateOnly(2026, 7, 8),
                      Time = new TimeOnly(9, 10, 11),
                      Amount = 12.34m,
                      Ratio = 0.5,
                      Small = 1.5f,
                      Flag = true,
                      Byte = 255,
                      Short = 1_000,
                      Big = 10_000_000_000,
                      Letter = 'x',
                      Bytes = [1, 2, 3],
                      Text = "text",
                      Kind = OutputKind.Second,
                      Flags = OutputFlags.A | OutputFlags.C,
                      Converted = new ConvertibleClass(42)
                   };

      var result = await context.BulkInsertOrUpdateAsync(new[] { entity }, new SqliteBulkInsertOrUpdateOptions(), row => row.New);

      await using var assertContext = new ScalarDbContext(options);
      var loaded = await assertContext.Set<SqliteScalarEntity>().SingleAsync();

      loaded.Should().BeEquivalentTo(entity);
      result.Should().ContainSingle().Which.Should().BeEquivalentTo(loaded);
   }

   private sealed class SqliteScalarEntity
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
      public byte Byte { get; set; }
      public short Short { get; set; }
      public long Big { get; set; }
      public char Letter { get; set; }
      public byte[] Bytes { get; set; } = [];
      public string Text { get; set; } = string.Empty;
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
         modelBuilder.Entity<SqliteScalarEntity>(builder => builder.Property(e => e.Converted).HasConversion(c => c!.Key, key => new ConvertibleClass(key)));
      }
   }
}
