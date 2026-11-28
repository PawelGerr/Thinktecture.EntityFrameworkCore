#pragma warning disable 8618
namespace Thinktecture.TestDatabaseContext;

public static class TphTestData
{
   public static readonly Guid C1Id = new("4f1e0c3a-0001-4000-8000-000000000001");
   public static readonly Guid R1Id = new("4f1e0c3a-0002-4000-8000-000000000002");
   public static readonly Guid C2Id = new("4f1e0c3a-0003-4000-8000-000000000003");
   public static readonly Guid S1Id = new("4f1e0c3a-0004-4000-8000-000000000004");
   public static readonly Guid B1Id = new("4f1e0c3a-0005-4000-8000-000000000005");

   // The runtime types alternate on purpose.
   public static List<Shape> CreateShapes()
   {
      return
      [
         new Circle { Id = C1Id, Name = "c1", Radius = 3, Color = "red" },
         new Rectangle { Id = R1Id, Name = "r1", Width = 4, Height = 5, Color = "blue", Style = ShapeStyle.Dashed },
         new Circle { Id = C2Id, Name = "c2", Radius = 7, Color = null },
         new Square { Id = S1Id, Name = "s1", Width = 2, Height = 2, Color = "green", Style = ShapeStyle.Plain, Label = "sq" },
         new Shape { Id = B1Id, Name = "b1" }
      ];
   }
}
