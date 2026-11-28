using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.PropertiesProviderTests;

public class ExcludeWithTph
{
   private static readonly string[] _shapeColumns = ["Id", "Name", "Discriminator", "Radius", "Color", "Width", "Height", "Style", "Label"];

   [Fact]
   public void Should_exclude_shared_column_selected_through_other_sibling()
   {
      var provider = IEntityPropertiesProvider.Exclude<Shape>(s => ((Rectangle)s).Color);

      var columns = GetColumns(provider.DeterminePropertiesForInsert(GetEntityType<Shape>(), null));

      columns.Should().NotContain("Color").And.Contain("Discriminator");
   }

   [Fact]
   public void Should_exclude_column_of_derived_type()
   {
      var provider = IEntityPropertiesProvider.Exclude<Shape>(s => ((Circle)s).Radius);

      GetColumns(provider.DeterminePropertiesForInsert(GetEntityType<Shape>(), null))
         .Should().BeEquivalentTo(_shapeColumns.Where(c => c != "Radius"));
   }

   [Fact]
   public void Should_throw_if_clr_discriminator_is_excluded()
   {
      var provider = IEntityPropertiesProvider.Exclude<Document>(d => d.Kind);

      provider.Invoking(p => p.DeterminePropertiesForInsert(GetEntityType<Document>(), null))
              .Should().Throw<InvalidOperationException>().WithMessage("*discriminator*cannot be excluded*");
   }

   [Fact]
   public void Should_throw_if_clr_discriminator_is_excluded_from_temp_table()
   {
      var provider = IEntityPropertiesProvider.Exclude<Document>(d => d.Kind);

      provider.Invoking(p => p.DeterminePropertiesForTempTable(GetEntityType<Document>()))
              .Should().Throw<InvalidOperationException>().WithMessage("*discriminator*cannot be excluded*");
   }

   [Fact]
   public void Should_ignore_excluded_clr_discriminator_for_update()
   {
      var documentType = GetEntityType<Document>();
      var provider = IEntityPropertiesProvider.Exclude<Document>(d => d.Kind);

      GetColumns(provider.DeterminePropertiesForUpdate(documentType, null))
         .Should().BeEquivalentTo(GetColumns(IEntityPropertiesProvider.Default.DeterminePropertiesForUpdate(documentType, null)))
         .And.NotContain("Kind");
   }

   [Fact]
   public void Should_not_throw_for_update_with_excluded_property()
   {
      var provider = IEntityPropertiesProvider.Exclude<Shape>(s => s.Name);

      GetColumns(provider.DeterminePropertiesForUpdate(GetEntityType<Shape>(), true))
         .Should().NotContain("Name").And.NotContain("Discriminator");
   }

   [Fact]
   public void Should_reject_cast_member_in_key_properties_When_insert_properties_were_determined_first()
   {
      var shapeType = GetEntityType<Shape>();
      var provider = IEntityPropertiesProvider.Exclude<Shape>(s => ((Circle)s).Radius);

      GetColumns(provider.DeterminePropertiesForInsert(shapeType, null)).Should().NotContain("Radius");
      provider.Invoking(p => p.DetermineKeyProperties(shapeType))
              .Should().Throw<NotSupportedException>().WithMessage("*key property*");
   }

   [Fact]
   public void Should_determine_insert_properties_When_key_properties_were_rejected_first()
   {
      var shapeType = GetEntityType<Shape>();
      var provider = IEntityPropertiesProvider.Exclude<Shape>(s => ((Circle)s).Radius);

      provider.Invoking(p => p.DetermineKeyProperties(shapeType))
              .Should().Throw<NotSupportedException>().WithMessage("*key property*");
      GetColumns(provider.DeterminePropertiesForInsert(shapeType, null)).Should().NotContain("Radius");
   }

   private static List<string> GetColumns(IEnumerable<PropertyWithNavigations> properties)
   {
      return properties.Select(p => p.Property.GetColumnName()).ToList();
   }

   private static IEntityType GetEntityType<T>()
   {
      var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("DataSource=:memory:").Options;
      return new TestDbContext(options).Model.GetEntityType(typeof(T));
   }
}
