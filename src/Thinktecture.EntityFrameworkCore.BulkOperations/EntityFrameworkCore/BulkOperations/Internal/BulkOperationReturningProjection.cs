using System.Data.Common;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

/// <summary>
/// Translates the projection of a bulk operation result to the columns of a <c>RETURNING</c> clause and materializes the returned rows.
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

   private BulkOperationReturningProjection(BulkOperationOutputMapper<T> mapper, Func<BulkOperationOutput<T>, TResult> projection)
   {
      _mapper = mapper;
      _projection = projection;
      ColumnNames = mapper.Columns.Select(static column => column.ColumnName).ToList();
   }

   /// <summary>
   /// Creates the projection.
   /// </summary>
   /// <param name="entityType">The entity type of the table.</param>
   /// <param name="output">The projection of the result.</param>
   /// <returns>The projection.</returns>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column.</exception>
   public static BulkOperationReturningProjection<T, TResult> Create(IEntityType entityType, Expression<Func<BulkOperationOutput<T>, TResult>> output)
   {
      ArgumentNullException.ThrowIfNull(entityType);
      ArgumentNullException.ThrowIfNull(output);

      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                        ?? throw new InvalidOperationException($"Could not create StoreObjectIdentifier for table '{entityType.Name}'.");

      var collector = new MemberCollector(output.Parameters[0]);
      collector.Visit(output.Body);

      var members = collector.Members;

      // A statement without a column to return is invalid. The projection reads nothing from the row, so any column is good enough.
      if (members.Count == 0 && !collector.All)
         members = [(entityType.FindPrimaryKey()?.Properties[0] ?? entityType.GetProperties().First(property => property.GetColumnName(storeObject) is not null)).Name];

      return new BulkOperationReturningProjection<T, TResult>(BulkOperationOutputMapper<T>.Create(entityType, storeObject, collector.All, members), output.Compile());
   }

   /// <summary>
   /// Reads the current row of <paramref name="reader"/>. The columns are read by position, in the order of <see cref="ColumnNames"/>.
   /// </summary>
   /// <param name="reader">The reader, positioned on a row.</param>
   /// <returns>The result of the projection.</returns>
   public TResult Read(DbDataReader reader)
   {
      ArgumentNullException.ThrowIfNull(reader);

      return _projection(new BulkOperationOutput<T> { Inserted = _mapper.Read(reader, 0) });
   }

   /// <summary>
   /// Reads all rows of <paramref name="reader"/>.
   /// </summary>
   /// <param name="reader">The reader.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <returns>The results of the projection.</returns>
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

   // Collects the members of "output.Inserted" that the projection reads.
   private sealed class MemberCollector(ParameterExpression parameter) : ExpressionVisitor
   {
      public HashSet<string> Members { get; } = [];
      public bool All { get; private set; }

      protected override Expression VisitMember(MemberExpression node)
      {
         // output.Inserted.Name
         if (IsInserted(node.Expression))
         {
            Members.Add(node.Member.Name);
            return node;
         }

         // output.Inserted: the whole entity
         if (IsInserted(node))
         {
            All = true;
            return node;
         }

         return base.VisitMember(node);
      }

      protected override Expression VisitParameter(ParameterExpression node)
      {
         // The output row is used as a whole, for example passed to a method: load everything.
         if (node == parameter)
            All = true;

         return node;
      }

      private bool IsInserted(Expression? expression)
      {
         return expression is MemberExpression { Expression: ParameterExpression owner } member
                && owner == parameter
                && member.Member.Name == nameof(BulkOperationOutput<T>.Inserted);
      }
   }
}
