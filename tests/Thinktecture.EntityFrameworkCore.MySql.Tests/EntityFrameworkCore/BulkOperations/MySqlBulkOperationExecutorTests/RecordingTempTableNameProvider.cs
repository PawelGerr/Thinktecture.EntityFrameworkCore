using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.TempTables;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.MySqlBulkOperationExecutorTests;

/// <summary>
/// Leases a fixed name and records how many leases were taken and disposed.
/// </summary>
internal sealed class RecordingTempTableNameProvider(string name) : ITempTableNameProvider
{
   public int LeasedCount { get; private set; }

   public int DisposedCount { get; private set; }

   public ITempTableNameLease LeaseName(DbContext ctx, IEntityType entityType)
   {
      LeasedCount++;

      return new Lease(name, () => DisposedCount++);
   }

   private sealed class Lease(string name, Action onDispose) : ITempTableNameLease
   {
      public string Name { get; } = name;

      public void Dispose()
      {
         onDispose();
      }
   }
}
