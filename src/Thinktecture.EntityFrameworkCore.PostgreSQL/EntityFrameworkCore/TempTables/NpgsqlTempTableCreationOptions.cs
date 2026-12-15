using Microsoft.EntityFrameworkCore.Metadata;

namespace Thinktecture.EntityFrameworkCore.TempTables;

/// <summary>
/// Options required for creation of a PostgreSQL temp table.
/// </summary>
public class NpgsqlTempTableCreationOptions : TempTableCreationOptions
{
   // The same names as in NpgsqlMigrationsSqlGenerator, which does not expose them.
   private static readonly string[] _systemColumnNames = ["tableoid", "xmin", "cmin", "xmax", "cmax", "ctid"];

   /// <summary>
   /// Indicates whether the collation string should be split on the first dot character
   /// to separate schema and collation name components before escaping them individually.
   /// When set to <c>false</c>, the entire collation string is escaped as a single identifier.
   /// Default is <c>true</c>.
   /// </summary>
   public bool SplitCollationComponents { get; set; } = true;

   /// <summary>
   /// The definition of a column that the temp table gets in addition to the columns of the entity.
   /// The copy constructor does not copy the value, because only the bulk operation that reads the column sets it.
   /// </summary>
   internal string? AdditionalColumnDefinition { get; set; }

   /// <summary>
   /// Initializes new instance of <see cref="NpgsqlTempTableCreationOptions"/>.
   /// </summary>
   public NpgsqlTempTableCreationOptions(ITempTableCreationOptions? optionsToInitializeFrom = null)
      : base(optionsToInitializeFrom)
   {
   }

   /// <summary>
   /// Determines the properties the temp table is created with.
   /// System columns (e.g. <c>xmin</c>) are omitted, because PostgreSQL adds them to every table and rejects them in <c>CREATE TABLE</c>.
   /// A query over the temp table reads the system columns of the temp table, not the values of the entities.
   /// </summary>
   internal IReadOnlyList<IProperty> DetermineProperties(IEntityType entityType)
   {
      var properties = PropertiesToInclude.DeterminePropertiesForTempTable(entityType);

      return properties.Any(IsSystemColumn) ? properties.Where(p => !IsSystemColumn(p)).ToList() : properties;
   }

   internal static bool IsSystemColumn(IProperty property)
   {
      return _systemColumnNames.Contains(property.GetColumnName(property.GetStoreObject()));
   }
}
