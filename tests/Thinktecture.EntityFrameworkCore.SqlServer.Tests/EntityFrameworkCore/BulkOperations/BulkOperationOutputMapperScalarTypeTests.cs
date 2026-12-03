using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

// No database is needed: the failure happened while the mapper was created.
public class BulkOperationOutputMapperScalarTypeTests
{
   [Fact]
   public void Should_create_the_mapper_for_all_scalar_types_of_the_provider()
   {
      var options = new DbContextOptionsBuilder<TemporalDbContext>().UseSqlServer("Server=.;Database=NotUsed").Options;
      using var context = new TemporalDbContext(options);

      var entityType = context.Model.FindEntityType(typeof(TemporalEntity))!;
      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value;

      // SqlServerDateTimeOffsetTypeMapping and SqlServerTimeOnlyTypeMapping use methods of SqlDataReader.
      var mapper = BulkOperationOutputMapper<TemporalEntity>.Create(entityType, storeObject, true, []);

      mapper.Columns.Select(column => column.ColumnName).Should().HaveCount(16);
   }

   private sealed class TemporalEntity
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
   }

   private sealed class TemporalDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<TemporalEntity>().ToTable("Temporal");
   }
}