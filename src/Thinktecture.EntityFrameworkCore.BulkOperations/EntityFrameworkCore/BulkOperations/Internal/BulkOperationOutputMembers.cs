using System.Linq.Expressions;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

/// <summary>
/// Describes how the projection of a bulk operation result uses one member of the returned row, for example <c>row.New</c> or <c>row.RowNumber</c>.
/// This is an internal API. It may be changed or removed without notice.
/// </summary>
public sealed class BulkOperationOutputMembers
{
   private readonly List<string> _names = [];
   private readonly HashSet<string> _uniqueNames = [];

   /// <summary>
   /// The names of the members that the projection reads from the member of the row, for example <c>Name</c> for <c>row.New.Name</c>, in the order in which they are first read.
   /// </summary>
   public IReadOnlyList<string> Names => _names;

   /// <summary>
   /// Indication whether the projection uses the member of the row as a whole, for example returns it or passes it to a method.
   /// </summary>
   public bool IsWholeEntity { get; private set; }

   /// <summary>
   /// Indication whether the projection compares the member of the row with <c>null</c>.
   /// </summary>
   public bool IsNullChecked { get; private set; }

   /// <summary>
   /// Indication whether the projection uses the member of the row at all.
   /// </summary>
   public bool IsUsed => IsWholeEntity || IsNullChecked || _names.Count != 0;

   private BulkOperationOutputMembers()
   {
   }

   /// <summary>
   /// Collects the usage of the members of the returned row by <paramref name="output"/>.
   /// </summary>
   /// <param name="output">The projection. Its first parameter is the returned row.</param>
   /// <param name="entityMemberNames">The names of the members of the row to track, for example <c>New</c> and <c>RowNumber</c>.</param>
   /// <returns>One result per name of <paramref name="entityMemberNames"/>, in the same order.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="entityMemberNames"/> is <c>null</c>.</exception>
   public static BulkOperationOutputMembers[] Collect(LambdaExpression output, params string[] entityMemberNames)
   {
      ArgumentNullException.ThrowIfNull(output);
      ArgumentNullException.ThrowIfNull(entityMemberNames);

      var members = entityMemberNames.Select(static _ => new BulkOperationOutputMembers()).ToArray();
      new MemberCollector(output.Parameters[0], entityMemberNames, members).Visit(output.Body);

      return members;
   }

   private void AddName(string name)
   {
      if (_uniqueNames.Add(name))
         _names.Add(name);
   }

   private sealed class MemberCollector(
      ParameterExpression row,
      string[] entityMemberNames,
      BulkOperationOutputMembers[] members)
      : ExpressionVisitor
   {
      protected override Expression VisitMember(MemberExpression node)
      {
         // row.New.Name
         if (FindEntity(node.Expression) is { } entity)
         {
            entity.AddName(node.Member.Name);
            return node;
         }

         // row.New in any other position, for example returned or cast
         if (FindEntity(node) is { } wholeEntity)
         {
            wholeEntity.IsWholeEntity = true;
            return node;
         }

         // Another member of the row, for example row.Action
         if (node.Expression == row)
            return node;

         return base.VisitMember(node);
      }

      protected override Expression VisitBinary(BinaryExpression node)
      {
         // row.Old == null, row.Old != null
         if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
             && (FindNullCheckedEntity(node.Left, node.Right) ?? FindNullCheckedEntity(node.Right, node.Left)) is { } entity)
         {
            entity.IsNullChecked = true;
            return node;
         }

         return base.VisitBinary(node);
      }

      protected override Expression VisitParameter(ParameterExpression node)
      {
         // The row is used as a whole, for example passed to a method, so every member is needed.
         if (node == row)
         {
            foreach (var member in members)
            {
               member.IsWholeEntity = true;
            }
         }

         return node;
      }

      private BulkOperationOutputMembers? FindNullCheckedEntity(Expression entity, Expression nullConstant)
      {
         return nullConstant is ConstantExpression { Value: null } or UnaryExpression { NodeType: ExpressionType.Convert, Operand: ConstantExpression { Value: null } }
                   ? FindEntity(RemoveUpcasts(entity))
                   : null;
      }

      private BulkOperationOutputMembers? FindEntity(Expression? expression)
      {
         if (expression is not MemberExpression { Expression: { } owner } member || owner != row)
            return null;

         var index = Array.IndexOf(entityMemberNames, member.Member.Name);

         return index < 0 ? null : members[index];
      }

      // Only an upcast is removed, because a cast to a derived type needs the whole entity.
      private static Expression RemoveUpcasts(Expression expression)
      {
         while (expression is UnaryExpression { NodeType: ExpressionType.Convert } convert && convert.Type.IsAssignableFrom(convert.Operand.Type))
         {
            expression = convert.Operand;
         }

         return expression;
      }
   }
}
