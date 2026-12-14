using System.Data.Common;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

/// <summary>
/// Translates the projection of a bulk operation result to the columns that the statement returns and materializes the returned rows.
/// This is an internal API. It may be changed or removed without notice.
/// </summary>
/// <typeparam name="T">Type of the entity.</typeparam>
/// <typeparam name="TResult">Type of the result.</typeparam>
public sealed class BulkOperationReturningProjection<T, TResult>
   where T : class
{
   private readonly BulkOperationOutputMapper<T> _mapper;
   private readonly Func<BulkOperationOutput<T>, TResult> _projection;

   /// <summary>
   /// The names of the columns to return, in the order in which <see cref="ReadAllAsync"/> reads them.
   /// </summary>
   public IReadOnlyList<string> ColumnNames { get; }

   /// <summary>
   /// The columns to return, in the order in which <see cref="ReadAllAsync"/> reads them.
   /// </summary>
   public IReadOnlyList<BulkOperationOutputColumn> Columns => _mapper.Columns;

   /// <summary>
   /// Indication whether the projection uses <see cref="BulkOperationOutput{T}.RowNumber"/>, also through the row as a whole.
   /// If it is <c>true</c>, <see cref="Read(DbDataReader)"/> and <see cref="ReadAllAsync"/> read the position of the input entity from the column that follows <see cref="ColumnNames"/>.
   /// </summary>
   public bool UsesRowNumber { get; }

   private BulkOperationReturningProjection(BulkOperationOutputMapper<T> mapper, bool usesRowNumber, Func<BulkOperationOutput<T>, TResult> projection)
   {
      _mapper = mapper;
      _projection = projection;
      UsesRowNumber = usesRowNumber;
      ColumnNames = mapper.Columns.Select(static column => column.ColumnName).ToList();
   }

   /// <summary>
   /// Creates the projection.
   /// </summary>
   /// <param name="context">The context that the materializer uses, for example for services that are injected into the entity.</param>
   /// <param name="entityType">The entity type of the table.</param>
   /// <param name="output">The projection of the result.</param>
   /// <param name="cache">The cache of the delegates that read the columns and create the entities.</param>
   /// <returns>The projection.</returns>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column, or uses a whole entity that has a complex property or an owned type in the same table.</exception>
   /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="entityType"/>, <paramref name="output"/> or <paramref name="cache"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The entity type is not mapped to a table, or the entity type and all its derived types are abstract.</exception>
   public static BulkOperationReturningProjection<T, TResult> Create(DbContext context, IEntityType entityType, Expression<Func<BulkOperationOutput<T>, TResult>> output, BulkOperationOutputDelegateCache cache)
   {
      ArgumentNullException.ThrowIfNull(context);
      ArgumentNullException.ThrowIfNull(entityType);
      ArgumentNullException.ThrowIfNull(output);
      ArgumentNullException.ThrowIfNull(cache);

      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                        ?? throw new InvalidOperationException($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");

      var rowMembers = BulkOperationOutputMembers.Collect(output, nameof(BulkOperationOutput<T>.New), nameof(BulkOperationOutput<T>.RowNumber));
      var members = rowMembers[0];
      var names = members.Names;

      // A statement without a column to return is invalid. The projection reads nothing from the entity, so any column is good enough.
      if (names.Count == 0 && !members.IsWholeEntity)
         names = [(entityType.FindPrimaryKey()?.Properties[0] ?? entityType.GetProperties().First(property => property.GetColumnName(storeObject) is not null)).Name];

      return new BulkOperationReturningProjection<T, TResult>(BulkOperationOutputMapper<T>.Create(context, entityType, storeObject, members.IsWholeEntity, names, cache), rowMembers[1].IsUsed, output.Compile());
   }

   /// <summary>
   /// Reads the current row of <paramref name="reader"/>. The columns are read by position, in the order of <see cref="ColumnNames"/>.
   /// If <see cref="UsesRowNumber"/> is <c>true</c>, the next column is the position of the input entity.
   /// </summary>
   /// <param name="reader">The reader, positioned on a row.</param>
   /// <returns>The result of the projection.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The whole entity is read, the discriminator value of a row is NULL or belongs to no concrete type of the hierarchy, and the entity type of <typeparamref name="T"/> is abstract.</exception>
   public TResult Read(DbDataReader reader)
   {
      ArgumentNullException.ThrowIfNull(reader);

      return Read(reader, UsesRowNumber ? reader.GetInt32(ColumnNames.Count) : 0);
   }

   /// <summary>
   /// Reads the current row of <paramref name="reader"/> for a provider that knows the position of the input entity itself.
   /// The columns are read by position, in the order of <see cref="ColumnNames"/>.
   /// </summary>
   /// <param name="reader">The reader, positioned on a row.</param>
   /// <param name="rowNumber">The zero-based position of the input entity that wrote the row.</param>
   /// <returns>The result of the projection.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The whole entity is read, the discriminator value of a row is NULL or belongs to no concrete type of the hierarchy, and the entity type of <typeparamref name="T"/> is abstract.</exception>
   public TResult Read(DbDataReader reader, int rowNumber)
   {
      ArgumentNullException.ThrowIfNull(reader);

      return _projection(new BulkOperationOutput<T> { New = _mapper.Read(reader, 0), RowNumber = rowNumber });
   }

   /// <summary>
   /// Reads all rows of <paramref name="reader"/>, like <see cref="Read(DbDataReader)"/>.
   /// </summary>
   /// <param name="reader">The reader.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <returns>The results of the projection.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <c>null</c>.</exception>
   /// <exception cref="InvalidOperationException">The whole entity is read, the discriminator value of a row is NULL or belongs to no concrete type of the hierarchy, and the entity type of <typeparamref name="T"/> is abstract.</exception>
   public async Task<List<TResult>> ReadAllAsync(DbDataReader reader, CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(reader);

      var results = new List<TResult>();

      while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
      {
         results.Add(Read(reader));
      }

      return results;
   }
}
