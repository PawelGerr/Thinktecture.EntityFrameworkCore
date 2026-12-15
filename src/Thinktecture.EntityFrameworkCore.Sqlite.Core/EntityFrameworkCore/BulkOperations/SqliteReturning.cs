using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// Collects the rows that the <c>RETURNING</c> clause of the statements of a bulk operation returns.
/// </summary>
internal abstract class SqliteReturning
{
   public abstract IReadOnlyList<string> ColumnNames { get; }

   public abstract void Read(DbDataReader reader, int rowNumber);
}

[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
internal sealed class SqliteReturning<T, TResult> : SqliteReturning
   where T : class
{
   private readonly BulkOperationReturningProjection<T, TResult> _projection;

   public List<TResult> Results { get; } = [];

   public override IReadOnlyList<string> ColumnNames => _projection.ColumnNames;

   public SqliteReturning(BulkOperationReturningProjection<T, TResult> projection)
   {
      _projection = projection;
   }

   public override void Read(DbDataReader reader, int rowNumber)
   {
      Results.Add(_projection.Read(reader, rowNumber));
   }
}
