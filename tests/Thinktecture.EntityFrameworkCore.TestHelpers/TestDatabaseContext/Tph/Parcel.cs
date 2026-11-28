#pragma warning disable 8618
namespace Thinktecture.TestDatabaseContext;

public class Parcel
{
   public Guid Id { get; set; }

   // Registered only through ConfigureModel of a test, because an owned type on a derived type is the rejected case.
   public static void Configure(ModelBuilder modelBuilder)
   {
      modelBuilder.Entity<Parcel>().ToTable("Parcels");
      modelBuilder.Entity<HeavyParcel>().OwnsOne(p => p.Inline);
   }
}

public class HeavyParcel : Parcel
{
   public OwnedEntity Inline { get; set; }
}
