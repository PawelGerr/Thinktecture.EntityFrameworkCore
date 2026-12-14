namespace Thinktecture.EntityFrameworkCore.TempTables;

/// <summary>
/// Options required for creation of a PostgreSQL temp table.
/// </summary>
public class NpgsqlTempTableCreationOptions : TempTableCreationOptions
{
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
}
