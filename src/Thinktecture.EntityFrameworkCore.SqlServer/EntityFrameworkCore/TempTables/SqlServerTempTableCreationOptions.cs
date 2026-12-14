namespace Thinktecture.EntityFrameworkCore.TempTables;

/// <summary>
/// Options required for creation of a temp table.
/// </summary>
public class SqlServerTempTableCreationOptions : TempTableCreationOptions
{
   /// <summary>
   /// Adds "COLLATE database_default" to columns so the collation matches with the one of the user database instead of the master db.
   /// </summary>
   public bool UseDefaultDatabaseCollation { get; set; }

   /// <summary>
   /// The definition of a column that the temp table gets in addition to the columns of the entity.
   /// The copy constructor does not copy the value, because only the bulk operation that fills the column sets it.
   /// </summary>
   internal string? AdditionalColumnDefinition { get; set; }

   /// <summary>
   /// Initializes new instance of <see cref="SqlServerTempTableCreationOptions"/>.
   /// </summary>
   public SqlServerTempTableCreationOptions(ITempTableCreationOptions? optionsToInitializeFrom = null)
      : base(optionsToInitializeFrom)
   {
      if (optionsToInitializeFrom is SqlServerTempTableCreationOptions sqlServerOptions)
         UseDefaultDatabaseCollation = sqlServerOptions.UseDefaultDatabaseCollation;
   }
}
