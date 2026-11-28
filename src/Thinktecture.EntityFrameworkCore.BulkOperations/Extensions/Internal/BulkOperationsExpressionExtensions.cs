using System.Linq.Expressions;
using System.Reflection;

namespace Thinktecture.Internal;

/// <summary>
/// This is an internal API.
/// </summary>
public static class BulkOperationsExpressionExtensions
{
   /// <summary>
   /// This is an internal API.
   /// </summary>
   public static IReadOnlyList<MemberInfo> ExtractMembers<T, TResult>(this Expression<Func<T, TResult?>> projection)
   {
      return projection.ExtractMembers(allowCastToDerivedType: false);
   }

   /// <summary>
   /// Extracts the members of the <paramref name="projection"/>.
   /// With <paramref name="allowCastToDerivedType"/>, a member behind a cast of the parameter (<c>x =&gt; ((Derived)x).Member</c>)
   /// is accepted, and its <see cref="MemberInfo.ReflectedType"/> is the cast type.
   /// </summary>
   internal static IReadOnlyList<MemberInfo> ExtractMembers<T, TResult>(this Expression<Func<T, TResult?>> projection, bool allowCastToDerivedType)
   {
      ArgumentNullException.ThrowIfNull(projection);

      var members = new List<MemberInfo>();
      ExtractMembers(members, projection.Parameters[0], projection.Body, allowCastToDerivedType);

      return members;
   }

   private static void ExtractMembers(List<MemberInfo> members, ParameterExpression paramExpression, Expression body, bool allowCastToDerivedType)
   {
      while (true)
      {
         switch (body.NodeType)
         {
            case ExpressionType.Convert:
            case ExpressionType.Quote:
               body = ((UnaryExpression)body).Operand;
               continue;

            // entity => entity.Member;
            case ExpressionType.MemberAccess:
               members.Add(ExtractMember(paramExpression, (MemberExpression)body, allowCastToDerivedType));
               break;

            // entity => new { Prop = entity.Member }
            case ExpressionType.New:
               ExtractMembers(members, paramExpression, (NewExpression)body, allowCastToDerivedType);
               break;

            // entity => new() { Prop = entity.Member }
            case ExpressionType.MemberInit:
               ExtractMembers(members, paramExpression, (MemberInitExpression)body, allowCastToDerivedType);
               break;

            default:
               throw new NotSupportedException($"The expression of type '{body.NodeType}' is not supported. Expression: {body}.");
         }

         break;
      }
   }

   private static void ExtractMembers(List<MemberInfo> members, ParameterExpression paramExpression, MemberInitExpression memberInit, bool allowCastToDerivedType)
   {
      foreach (var binding in memberInit.Bindings)
      {
         if (binding is not MemberAssignment assignment)
            throw new NotSupportedException($"Object initializer must have member assignments only, but found '{binding.GetType().FullName}'. Current expression: {binding}");

         ExtractMembers(members, paramExpression, assignment.Expression, allowCastToDerivedType);
      }
   }

   private static void ExtractMembers(List<MemberInfo> members, ParameterExpression paramExpression, NewExpression newExpression, bool allowCastToDerivedType)
   {
      foreach (var argument in newExpression.Arguments)
      {
         ExtractMembers(members, paramExpression, argument, allowCastToDerivedType);
      }
   }

   private static MemberInfo ExtractMember(ParameterExpression paramExpression, MemberExpression memberAccess, bool allowCastToDerivedType)
   {
      var member = memberAccess.Member;

      if (memberAccess.Expression != paramExpression)
      {
         if (!allowCastToDerivedType || !IsConversionOfParameter(paramExpression, memberAccess.Expression))
            throw new NotSupportedException($"Complex projections are not supported. Current expression: {memberAccess}");

         // The compiler emits the member of the declaring type; the member of the cast type carries the cast type as ReflectedType.
         var candidates = memberAccess.Expression!.Type.GetMember(member.Name, member.MemberType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
         member = candidates.FirstOrDefault(m => m.DeclaringType == memberAccess.Member.DeclaringType) ?? candidates.FirstOrDefault() ?? member;
      }

      if (member is PropertyInfo or FieldInfo)
         return member;

      throw new NotSupportedException($"The projection must have properties and fields only. Current expression: {memberAccess}");
   }

   private static bool IsConversionOfParameter(ParameterExpression paramExpression, Expression? expression)
   {
      // Only reference conversions within the type hierarchy of the parameter; a user-defined operator creates another object.
      while (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs, Method: null } conversion
             && (conversion.Type.IsAssignableFrom(paramExpression.Type) || paramExpression.Type.IsAssignableFrom(conversion.Type)))
      {
         expression = conversion.Operand;
      }

      return expression == paramExpression;
   }
}
