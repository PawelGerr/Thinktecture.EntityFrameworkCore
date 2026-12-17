using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.SqlClient;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// Bulk insert or update options for SQL Server.
/// </summary>
[SuppressMessage("Usage", "EF1001:Internal EF Core API usage.")]
public sealed class SqlServerBulkInsertOrUpdateOptions : ISqlServerMergeOperationOptions, IBulkInsertOrUpdateOptions
{
   private readonly BulkOperationTableNameOptions _tableNames;

   /// <inheritdoc />
   public IEntityPropertiesProvider? PropertiesToInsert { get; set; }

   /// <inheritdoc />
   public IEntityPropertiesProvider? PropertiesToUpdate { get; set; }

   /// <inheritdoc />
   public IEntityPropertiesProvider? KeyProperties { get; set; }

   /// <inheritdoc />
   public List<SqlServerTableHintLimited> MergeTableHints { get; }

   /// <inheritdoc />
   public SqlServerBulkOperationTempTableOptions TempTableOptions { get; }

   /// <inheritdoc />
   [Obsolete("Use 'TableNameProvider' instead: 'IBulkOperationTableNameProvider.ForRootEntityWithDefaultSchema(tableName)' when only 'TableName' is set, or 'IBulkOperationTableNameProvider.ForRootEntity(tableName, schema)' when 'Schema' is set as well. For a temp table entity use 'IBulkOperationTableNameProvider.ForRootEntity(tableName, schema)', because 'ForRootEntityWithDefaultSchema' throws for temp table entities.")]
   public string? TableName
   {
      get => _tableNames.TableName;
      set => _tableNames.TableName = value;
   }

   /// <inheritdoc />
   [Obsolete("Use 'TableNameProvider' instead: 'IBulkOperationTableNameProvider.ForRootEntityWithDefaultName(schema)' when only 'Schema' is set, or 'IBulkOperationTableNameProvider.ForRootEntity(tableName, schema)' when 'TableName' is set as well.")]
   public string? Schema
   {
      get => _tableNames.Schema;
      set => _tableNames.Schema = value;
   }

   /// <inheritdoc />
   public IBulkOperationTableNameProvider TableNameProvider
   {
      get => _tableNames.TableNameProvider;
      set => _tableNames.TableNameProvider = value;
   }

   /// <summary>
   /// Initializes new instance of <see cref="SqlServerBulkInsertOrUpdateOptions"/>.
   /// </summary>
   /// <param name="holdLockDuringMerge">Indication, whether the table hint <see cref="SqlServerTableHintLimited.HoldLock"/> should be used with 'MERGE' or not.</param>
   public SqlServerBulkInsertOrUpdateOptions(bool holdLockDuringMerge)
      : this(null, holdLockDuringMerge)
   {
   }

   /// <summary>
   /// Initializes new instance of <see cref="SqlServerBulkInsertOrUpdateOptions"/>.
   /// </summary>
   /// <param name="optionsToInitializeFrom">
   /// Options to initialize from. Options that implement <see cref="ISqlServerMergeOperationOptions"/> keep their <see cref="MergeTableHints"/>.
   /// Without options, and with options of another type, <see cref="MergeTableHints"/> contains <see cref="SqlServerTableHintLimited.HoldLock"/>.
   /// </param>
   public SqlServerBulkInsertOrUpdateOptions(IBulkInsertOrUpdateOptions? optionsToInitializeFrom = null)
      : this(optionsToInitializeFrom, optionsToInitializeFrom is not ISqlServerMergeOperationOptions)
   {
   }

   private SqlServerBulkInsertOrUpdateOptions(
      IBulkInsertOrUpdateOptions? optionsToInitializeFrom,
      bool holdLockDuringMerge)
   {
#pragma warning disable CS0618 // TableName and Schema are obsolete but must be copied for backward compatibility.
      _tableNames = new BulkOperationTableNameOptions(optionsToInitializeFrom?.TableName, optionsToInitializeFrom?.Schema, optionsToInitializeFrom?.TableNameProvider);
#pragma warning restore CS0618

      if (optionsToInitializeFrom is not null)
      {
         PropertiesToInsert = optionsToInitializeFrom.PropertiesToInsert;
         PropertiesToUpdate = optionsToInitializeFrom.PropertiesToUpdate;
         KeyProperties = optionsToInitializeFrom.KeyProperties;
      }

      if (optionsToInitializeFrom is ISqlServerMergeOperationOptions mergeOptions)
      {
         TempTableOptions = new SqlServerBulkOperationTempTableOptions(mergeOptions.TempTableOptions);
         MergeTableHints = mergeOptions.MergeTableHints.ToList();
      }
      else
      {
         TempTableOptions = new SqlServerBulkOperationTempTableOptions
                            {
                               SqlBulkCopyOptions = SqlBulkCopyOptions.KeepIdentity
                            };
         MergeTableHints = new List<SqlServerTableHintLimited>();

         if (holdLockDuringMerge)
            MergeTableHints.Add(SqlServerTableHintLimited.HoldLock);
      }
   }

   /// <summary>
   /// Gets the options for bulk insert into a temp table.
   /// The returned SqlBulkCopyOptions always contain <see cref="SqlBulkCopyOptions.KeepIdentity"/>.
   /// </summary>
   public SqlServerTempTableBulkOperationOptions GetTempTableBulkInsertOptions()
   {
      var options = new SqlServerTempTableBulkInsertOptions
                    {
                       PropertiesToInsert = PropertiesToInsert is null || PropertiesToUpdate is null
                                               ? null
                                               : CompositeTempTableEntityPropertiesProvider.CreateForInsertOrUpdate(PropertiesToInsert, PropertiesToUpdate, KeyProperties),
                       Advanced = { UsePropertiesToInsertForTempTableCreation = true }
                    };

      TempTableOptions.Populate(options);

      // The MERGE matches the rows by key, so the temp table must keep the key values of the entities, also for an identity column.
      options.SqlBulkCopyOptions |= SqlBulkCopyOptions.KeepIdentity;

      return options;
   }
}
