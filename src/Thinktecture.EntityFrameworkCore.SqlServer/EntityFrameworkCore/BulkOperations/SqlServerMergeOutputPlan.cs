using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// Translates the projection of a <c>MERGE</c> result to the columns of the <c>OUTPUT</c> clause and materializes the returned rows.
/// </summary>
/// <remarks>
/// The first column is the action, followed by the columns of <c>inserted</c>, the columns of <c>deleted</c> and the position of the input entity.
/// </remarks>
[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
internal sealed class SqlServerMergeOutputPlan<T, TResult>
   where T : class
{
   private readonly BulkOperationOutputMapper<T>? _new;
   private readonly BulkOperationOutputMapper<T>? _old;
   private readonly int _oldOrdinal;
   private readonly int _rowNumberOrdinal;
   private readonly Func<SqlServerMergeOutput<T>, TResult> _projection;

   /// <summary>
   /// The columns of <c>inserted</c> to return, or <c>null</c> if the projection does not use <see cref="BulkOperationOutput{T}.New"/>.
   /// </summary>
   public IReadOnlyList<BulkOperationOutputColumn>? NewColumns => _new?.Columns;

   /// <summary>
   /// The columns of <c>deleted</c> to return, or <c>null</c> if the projection does not use <see cref="SqlServerMergeOutput{T}.Old"/>.
   /// </summary>
   public IReadOnlyList<BulkOperationOutputColumn>? OldColumns => _old?.Columns;

   /// <summary>
   /// Indication whether the projection uses <see cref="BulkOperationOutput{T}.RowNumber"/>, also through the row as a whole.
   /// </summary>
   public bool UsesRowNumber { get; }

   private SqlServerMergeOutputPlan(
      BulkOperationOutputMapper<T>? newMapper,
      BulkOperationOutputMapper<T>? oldMapper,
      bool usesRowNumber,
      Func<SqlServerMergeOutput<T>, TResult> projection)
   {
      _new = newMapper;
      _old = oldMapper;
      // The first column is the action.
      _oldOrdinal = 1 + (newMapper?.Columns.Count ?? 0);
      _rowNumberOrdinal = _oldOrdinal + (oldMapper?.Columns.Count ?? 0);
      UsesRowNumber = usesRowNumber;
      _projection = projection;
   }

   public static SqlServerMergeOutputPlan<T, TResult> Create(
      DbContext context,
      IEntityType entityType,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      BulkOperationOutputDelegateCache cache)
   {
      ArgumentNullException.ThrowIfNull(context);

      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                        ?? throw new InvalidOperationException($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");

      var members = BulkOperationOutputMembers.Collect(output, nameof(SqlServerMergeOutput<T>.New), nameof(SqlServerMergeOutput<T>.Old), nameof(SqlServerMergeOutput<T>.RowNumber));

      return new SqlServerMergeOutputPlan<T, TResult>(CreateMapper(members[0]), CreateMapper(members[1]), members[2].IsUsed, output.Compile());

      BulkOperationOutputMapper<T>? CreateMapper(BulkOperationOutputMembers usage)
      {
         return usage.IsUsed ? BulkOperationOutputMapper<T>.Create(context, entityType, storeObject, usage.IsWholeEntity, usage.Names, cache) : null;
      }
   }

   public async Task<List<TResult>> ReadAsync(DbDataReader reader, CancellationToken cancellationToken)
   {
      var results = new List<TResult>();

      while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
      {
         var action = ParseAction(reader.GetString(0));

         results.Add(_projection(new SqlServerMergeOutput<T>
                                 {
                                    Action = action,
                                    // The plan reads the inserted columns whenever the projection uses New, also through the row as a whole.
                                    // Without that use, New is never observed by the projection, so null is the only value that needs no read.
                                    New = _new?.Read(reader, 1)!,
                                    // The deleted columns of an inserted row are NULL, so they are not read.
                                    Old = action == SqlServerMergeAction.Insert ? null : _old?.Read(reader, _oldOrdinal),
                                    RowNumber = UsesRowNumber ? reader.GetInt32(_rowNumberOrdinal) : 0
                                 }));
      }

      return results;
   }

   private static SqlServerMergeAction ParseAction(string action)
   {
      return action switch
      {
         "INSERT" => SqlServerMergeAction.Insert,
         "UPDATE" => SqlServerMergeAction.Update,
         _ => throw new InvalidOperationException($"The MERGE statement returned the unexpected action '{action}'.")
      };
   }
}
