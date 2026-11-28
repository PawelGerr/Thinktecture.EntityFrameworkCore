#pragma warning disable 8618
namespace Thinktecture.TestDatabaseContext;

public class Shape
{
   public Guid Id { get; set; }
   public string Name { get; set; }

   public static void Configure(ModelBuilder modelBuilder)
   {
      modelBuilder.Entity<Shape>(builder =>
                                 {
                                    builder.ToTable("Shapes");
                                    builder.Property(s => s.Name).HasMaxLength(100);
                                 });

      // Circle.Color and Rectangle.Color share one column.
      modelBuilder.Entity<Circle>().Property(c => c.Color).HasColumnName("Color").HasMaxLength(50);

      modelBuilder.Entity<Rectangle>(builder =>
                                     {
                                        builder.Property(r => r.Color).HasColumnName("Color").HasMaxLength(50);
                                        builder.Property(r => r.Style).HasConversion<string>().HasMaxLength(20);
                                     });

      modelBuilder.Entity<Square>();
   }
}

public class Circle : Shape
{
   public int Radius { get; set; }
   public string? Color { get; set; }
}

public class Rectangle : Shape
{
   public int Width { get; set; }
   public int Height { get; set; }
   public string? Color { get; set; }
   public ShapeStyle Style { get; set; }
}

public class Square : Rectangle
{
   public string? Label { get; set; }
}

public enum ShapeStyle
{
   Plain,
   Dashed
}

// Never registered in a model.
public class UnmappedCircle : Circle;
