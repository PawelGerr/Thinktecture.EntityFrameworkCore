using System.Data.Common;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Thinktecture.EntityFrameworkCore.TempTables.NameSuffixing;

internal class TempTableSuffixLeasing : IDisposable
{
   private readonly Lock _lock;
   private readonly TempTableSuffixCache _cache;
   private readonly ICurrentDbContext _currentDbContext;
   private DbConnection? _connection;

   private Dictionary<IEntityType, TempTableSuffixes>? _lookup;
   private bool _idDisposed;

   public TempTableSuffixLeasing(
      ICurrentDbContext currentDbContext,
      TempTableSuffixCache cache)
   {
      _cache = cache ?? throw new ArgumentNullException(nameof(cache));
      _currentDbContext = currentDbContext ?? throw new ArgumentNullException(nameof(currentDbContext));
      _lock = new Lock();

      // don't fetch the connection and suffix lookup immediately but on first use only
   }

   public TempTableSuffixLease Lease(IEntityType entityType)
   {
      ArgumentNullException.ThrowIfNull(entityType);

      EnsureDisposed();

      if (_lookup == null)
      {
         lock (_lock)
         {
            EnsureDisposed();

            if (_lookup == null)
            {
               _connection = _currentDbContext.Context.Database.GetDbConnection();
               _lookup = _cache.LeaseSuffixLookup(_connection);
            }
         }
      }

      // All types of one table-per-hierarchy (TPH) share the table name, so they share one suffix sequence. TPT and TPC types keep their own sequence.
      var lookupKey = entityType.FindDiscriminatorProperty() is null ? entityType : entityType.GetRootType();

      if (!_lookup.TryGetValue(lookupKey, out var suffixes))
      {
         suffixes = new TempTableSuffixes();
         _lookup.Add(lookupKey, suffixes);
      }

      return suffixes.Lease();
   }

   private void EnsureDisposed()
   {
      if (_idDisposed)
         throw new ObjectDisposedException(nameof(TempTableSuffixLease));
   }

   public void Dispose()
   {
      if (_idDisposed)
         return;

      _idDisposed = true;

      lock (_lock)
      {
         if (_connection == null)
            return;

         _cache.ReturnSuffixLookup(_connection);
         _lookup = null;
         _connection = null;
      }
   }
}
