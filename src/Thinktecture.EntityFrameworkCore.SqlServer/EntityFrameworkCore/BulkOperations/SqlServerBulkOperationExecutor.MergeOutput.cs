using System.Linq.Expressions;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

public sealed partial class SqlServerBulkOperationExecutor : IBulkOperationOutputExecutor
{
   /// <summary>
   /// Updates existing rows and inserts the missing ones (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="entities">Entities to insert or update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.Inserted.Id, row.Action }</c>. Only the properties that the expression reads are returned by the database.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per inserted or updated row. The order is not defined, it is not the order of <paramref name="entities"/>.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column.</exception>
   public async Task<List<TResult>> BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkInsertOrUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      var plan = SqlServerMergeOutputPlan<T, TResult>.Create(_ctx.Model.GetEntityTypeOrTempTableEntityType<T>(),
                                                           _sqlGenerationHelper,
                                                           output,
                                                           options.TempTableOptions.RowNumberColumnName);

      return await BulkInsertOrUpdateAsync(entities, options, plan.Sql, (statement, token) => ExecuteMergeAsync(plan, statement, token), cancellationToken);
   }

   /// <summary>
   /// Updates existing rows (<c>MERGE</c>) and returns the <c>OUTPUT</c> rows selected by <paramref name="output"/>.
   /// </summary>
   /// <param name="entities">Entities to update.</param>
   /// <param name="options">Options.</param>
   /// <param name="output">Selects the result, for example <c>row => new { row.Inserted.Id, OldName = row.Deleted.Name }</c>. Only the properties that the expression reads are returned by the database.</param>
   /// <param name="cancellationToken">Cancellation token.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <typeparam name="TResult">Type of the result.</typeparam>
   /// <returns>One result per updated row. The order is not defined, it is not the order of <paramref name="entities"/>.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="entities"/>, <paramref name="options"/> or <paramref name="output"/> is <c>null</c>.</exception>
   /// <exception cref="NotSupportedException"><paramref name="output"/> reads a member that is not a scalar property mapped to a column.</exception>
   public async Task<List<TResult>> BulkUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      SqlServerBulkUpdateOptions options,
      Expression<Func<SqlServerMergeOutput<T>, TResult>> output,
      CancellationToken cancellationToken = default)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(entities);
      ArgumentNullException.ThrowIfNull(options);
      ArgumentNullException.ThrowIfNull(output);

      var plan = SqlServerMergeOutputPlan<T, TResult>.Create(_ctx.Model.GetEntityTypeOrTempTableEntityType<T>(),
                                                           _sqlGenerationHelper,
                                                           output,
                                                           options.TempTableOptions.RowNumberColumnName);

      return await BulkUpdateAsync(entities, options, plan.Sql, (statement, token) => ExecuteMergeAsync(plan, statement, token), cancellationToken);
   }

   /// <inheritdoc />
   Task<List<TResult>> IBulkOperationOutputExecutor.BulkInsertOrUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkInsertOrUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqlServerBulkInsertOrUpdateOptions sqlServerOptions)
         sqlServerOptions = new SqlServerBulkInsertOrUpdateOptions(options);

      return BulkInsertOrUpdateAsync(entities, sqlServerOptions, ToMergeOutput(output), cancellationToken);
   }

   /// <inheritdoc />
   Task<List<TResult>> IBulkOperationOutputExecutor.BulkUpdateAsync<T, TResult>(
      IEnumerable<T> entities,
      IBulkUpdateOptions options,
      Expression<Func<BulkOperationOutput<T>, TResult>> output,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(options);

      if (options is not SqlServerBulkUpdateOptions sqlServerOptions)
         sqlServerOptions = new SqlServerBulkUpdateOptions(options);

      return BulkUpdateAsync(entities, sqlServerOptions, ToMergeOutput(output), cancellationToken);
   }

   private static Expression<Func<SqlServerMergeOutput<T>, TResult>> ToMergeOutput<T, TResult>(Expression<Func<BulkOperationOutput<T>, TResult>> output)
      where T : class
   {
      ArgumentNullException.ThrowIfNull(output);

      var mergeOutput = Expression.Parameter(typeof(SqlServerMergeOutput<T>), output.Parameters[0].Name);
      var body = new InsertedRewriter(output.Parameters[0], mergeOutput).Visit(output.Body);

      return Expression.Lambda<Func<SqlServerMergeOutput<T>, TResult>>(body, mergeOutput);
   }

   private sealed class InsertedRewriter(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
   {
      protected override Expression VisitMember(MemberExpression node)
      {
         return node.Expression == from
                   ? Expression.Property(to, node.Member.Name)
                   : base.VisitMember(node);
      }

      protected override Expression VisitParameter(ParameterExpression node)
      {
         return node == from
                   ? throw new NotSupportedException("The projection must read the properties of the 'Inserted' member of the output row, the output row itself cannot be used on SQL Server.")
                   : node;
      }
   }

   private Task<List<TResult>> ExecuteMergeAsync<T, TResult>(
      SqlServerMergeOutputPlan<T, TResult> plan,
      string mergeStatement,
      CancellationToken cancellationToken)
      where T : class
   {
      return BulkOperationsSqlExecutor.ExecuteReaderAsync(_ctx.Database, mergeStatement, plan.ReadAsync, cancellationToken);
   }
}
