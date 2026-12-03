using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

// No database is needed: the failure happened while the mapper was created.
public class BulkOperationOutputMapperScalarTypeTests
{
   [Fact]
   public void Should_create_the_mapper_for_all_scalar_types_of_the_provider()
   {
      var options = new DbContextOptionsBuilder<ScalarDbContext>().UseNpgsql("Host=localhost;Database=NotUsed").Options;
      using var context = new ScalarDbContext(options);

      var entityType = context.Model.FindEntityType(typeof(ScalarEntity))!;
      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value;

      var mapper = BulkOperationOutputMapper<ScalarEntity>.Create(entityType, storeObject, true, []);

      mapper.Columns.Should().HaveCount(entityType.GetProperties().Count());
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
   }

   private sealed class ScalarDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ScalarEntity>().ToTable("Scalar");
   }
}