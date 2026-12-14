using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

[Collection("SqlServerTests")]
[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
public class BulkOperationOutputTypesTests(SqlServerFixture sqlServerFixture)
{
   // EF Core caches the model per context type, so the table name is the same for all instances of the context.
   private static readonly string _tableName = $"BulkOperationOutputTypes_{Guid.NewGuid():N}";

   [Fact]
   public async Task Should_return_all_scalar_types_When_the_whole_entity_is_read()
   {
      var options = new DbContextOptionsBuilder<OutputTypesDbContext>()
                    .UseSqlServer(sqlServerFixture.ConnectionString, builder => builder.AddBulkOperationSupport())
                    .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning))
                    .Options;
      await using var context = new OutputTypesDbContext(options);

      try
      {
         await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

         var entity = new OutputTypesEntity
                      {
                         Id = new Guid("8E5E0F7A-4C55-4B43-9E52-2B1D0C9F7A11"),
                         At = new DateTimeOffset(2026, 7, 8, 9, 10, 11, TimeSpan.FromHours(2)),
                         Span = new TimeSpan(1, 2, 3),
                         Moment = new DateTime(2026, 7, 8, 9, 10, 11),
                         Day = new DateOnly(2026, 7, 8),
                         Time = new TimeOnly(9, 10, 11),
                         Amount = 12.34m,
                         Ratio = 0.5,
                         Small = 1.5f,
                         Flag = true,
                         Tiny = 7,
                         Short = 1_000,
                         Big = 10_000_000_000,
                         Letter = 'x',
                         Bytes = [1, 2, 3],
                         Text = "text",
                         Kind = OutputKind.Second,
                         Flags = OutputFlags.A | OutputFlags.C,
                         Converted = new ConvertibleClass(42),
                         RealValue = 2.25
                      };

         var result = await context.BulkInsertOrUpdateAsync(new[] { entity }, new SqlServerBulkInsertOrUpdateOptions(), row => row.New);

         await using var assertContext = new OutputTypesDbContext(options);
         var loaded = await assertContext.Set<OutputTypesEntity>().SingleAsync();

         result.Should().ContainSingle().Which.Should().BeEquivalentTo(loaded);
      }
      finally
      {
         await context.Database.ExecuteSqlRawAsync($"DROP TABLE IF EXISTS [{_tableName}]");
      }
   }

   private sealed class OutputTypesEntity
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
      public byte Tiny { get; set; }
      public short Short { get; set; }
      public long Big { get; set; }
      public char Letter { get; set; }
      public byte[] Bytes { get; set; } = [];
      public string Text { get; set; } = string.Empty;
      public OutputKind Kind { get; set; }
      public OutputFlags Flags { get; set; }
      public ConvertibleClass? Converted { get; set; }
      public double RealValue { get; set; }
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

   private sealed class OutputTypesDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<OutputTypesEntity>(builder =>
                                                {
                                                   builder.ToTable(_tableName);
                                                   builder.Property(e => e.Converted).HasConversion(c => c!.Key, key => new ConvertibleClass(key));
                                                   builder.Property(e => e.RealValue).HasColumnType("real");
                                                });
      }
   }
}
