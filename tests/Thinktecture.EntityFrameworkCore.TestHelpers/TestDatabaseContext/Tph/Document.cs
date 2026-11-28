#pragma warning disable 8618
namespace Thinktecture.TestDatabaseContext;

public abstract class Document
{
   public Guid Id { get; set; }
   public int Kind { get; set; }
   public string Title { get; set; }

   public static void Configure(ModelBuilder modelBuilder)
   {
      modelBuilder.Entity<Document>(builder =>
                                    {
                                       builder.ToTable("Documents");
                                       builder.Property(d => d.Title).HasMaxLength(100);
                                       builder.HasDiscriminator(d => d.Kind)
                                              .HasValue<Invoice>(1)
                                              .HasValue<Report>(2);
                                    });
   }
}

public class Invoice : Document
{
   public int Total { get; set; }
}

public class Report : Document
{
   public int Pages { get; set; }
}

// Never registered in a model.
public class UnmappedDocument : Document;
