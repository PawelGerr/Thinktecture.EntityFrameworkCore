using Microsoft.EntityFrameworkCore.Infrastructure;
using Thinktecture.EntityFrameworkCore.Testing;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.SqliteBulkOperationExecutorTests;

// ReSharper disable once InconsistentNaming
public class BulkInsertWithTphComplexTypeAsync : SchemaChangingIntegrationTestsBase
{
   private SqliteBulkOperationExecutor SUT => field ??= ActDbContext.GetService<SqliteBulkOperationExecutor>();

   public BulkInsertWithTphComplexTypeAsync(ITestOutputHelper testOutputHelper)
      : base(testOutputHelper, IMigrationExecutionStrategy.EnsureCreated)
   {
      ConfigureModel = modelBuilder =>
                       {
                          modelBuilder.Entity<Gadget>(builder =>
                                                      {
                                                         builder.ToTable("Gadgets");
                                                         builder.HasDiscriminator<string>("Kind")
                                                                .HasValue<Gadget>("Gadget")
                                                                .HasValue<Sensor>("Sensor")
                                                                .HasValue<Switch>("Switch");
                                                      });
                          modelBuilder.Entity<Sensor>().ComplexProperty(s => s.Range);
                          modelBuilder.Entity<Switch>();
                       };
   }

   [Fact]
   public async Task Should_insert_complex_property_of_derived_type()
   {
      var gadgets = CreateGadgets();

      var affectedRows = await SUT.BulkInsertAsync(gadgets, new SqliteBulkInsertOptions());

      affectedRows.Should().Be(3);

      var loaded = await AssertDbContext.Set<Gadget>().ToListAsync();
      loaded.Should().BeEquivalentTo(CreateGadgets().Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(g => g.GetType()).Should().BeEquivalentTo([typeof(Gadget), typeof(Sensor), typeof(Switch)]);
   }

   [Fact]
   public async Task Should_read_complex_property_of_derived_type_from_temp_table()
   {
      await using var tempTable = await ActDbContext.BulkInsertIntoTempTableAsync(CreateGadgets());

      var loaded = await tempTable.Query.ToListAsync();
      loaded.Should().BeEquivalentTo(CreateGadgets().Cast<object>(), options => options.PreferringRuntimeMemberTypes());
      loaded.Select(g => g.GetType()).Should().BeEquivalentTo([typeof(Gadget), typeof(Sensor), typeof(Switch)]);
   }

   private static List<Gadget> CreateGadgets()
   {
      return
      [
         new Gadget { Id = new Guid("5A0B1C2D-0031-4000-8000-000000000001"), Name = "gadget" },
         new Sensor { Id = new Guid("5A0B1C2D-0031-4000-8000-000000000002"), Name = "sensor", Range = new SensorRange { Min = 1, Max = 8 } },
         new Switch { Id = new Guid("5A0B1C2D-0031-4000-8000-000000000003"), Name = "switch", IsOn = true }
      ];
   }

   public class Gadget
   {
      public Guid Id { get; set; }
      public string? Name { get; set; }
   }

   public class Sensor : Gadget
   {
      public SensorRange Range { get; set; } = new();
   }

   public class Switch : Gadget
   {
      public bool IsOn { get; set; }
   }

   public class SensorRange
   {
      public int Min { get; set; }
      public int Max { get; set; }
   }
}
