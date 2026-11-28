#pragma warning disable 8618
namespace Thinktecture.TestDatabaseContext;

public abstract class Vehicle
{
   public Guid Id { get; set; }
   public string Name { get; set; }
   public OwnedEntity Inline { get; set; }

   public static void Configure(ModelBuilder modelBuilder)
   {
      modelBuilder.Entity<Vehicle>(builder =>
                                   {
                                      builder.ToTable("Vehicles");
                                      builder.Property(v => v.Name).HasMaxLength(100);
                                      builder.HasDiscriminator<int>("Kind")
                                             .HasValue<Car>(1)
                                             .HasValue<Truck>(2);
                                      builder.OwnsOne(v => v.Inline);
                                   });
   }
}

public class Car : Vehicle
{
   public int Seats { get; set; }
}

public class Truck : Vehicle
{
   public int Payload { get; set; }
}
