namespace Thinktecture.EntityFrameworkCore.BulkOperations;

public class BulkOperationOutputContractTests
{
   [Fact]
   public async Task Should_throw_NotSupportedException_When_the_executor_does_not_implement_BulkUpdateAsync_with_output()
   {
      var executor = new ExecutorWithoutOutput();

      var act = () => ((IBulkUpdateExecutor)executor).BulkUpdateAsync<Item, Guid>([], Substitute.For<IBulkUpdateOptions>(), row => row.New.Id);

      await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*ExecutorWithoutOutput*cannot return the rows of a bulk update*");
   }

   [Fact]
   public async Task Should_throw_NotSupportedException_When_the_executor_does_not_implement_BulkInsertOrUpdateAsync_with_output()
   {
      var executor = new ExecutorWithoutOutput();

      var act = () => ((IBulkInsertOrUpdateExecutor)executor).BulkInsertOrUpdateAsync<Item, Guid>([], Substitute.For<IBulkInsertOrUpdateOptions>(), row => row.New.Id);

      await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*ExecutorWithoutOutput*cannot return the rows of a bulk insert-or-update*");
   }

   [Fact]
   public async Task Should_throw_ArgumentNullException_When_the_executor_does_not_implement_the_output_overload_and_output_is_null()
   {
      var executor = new ExecutorWithoutOutput();

      var update = () => ((IBulkUpdateExecutor)executor).BulkUpdateAsync<Item, Guid>([], Substitute.For<IBulkUpdateOptions>(), null!);
      var upsert = () => ((IBulkInsertOrUpdateExecutor)executor).BulkInsertOrUpdateAsync<Item, Guid>([], Substitute.For<IBulkInsertOrUpdateOptions>(), null!);

      (await update.Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("output");
      (await upsert.Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("output");
   }

   [Fact]
   public async Task Should_throw_InvalidOperationException_When_bulk_operation_support_is_not_registered()
   {
      var options = new DbContextOptionsBuilder<ContractDbContext>().UseSqlite("Data Source=:memory:").Options;
      await using var ctx = new ContractDbContext(options);
      var item = new Item { Id = Guid.NewGuid() };

      var act = () => ctx.BulkUpdateAsync(new[] { item }, Substitute.For<IBulkUpdateOptions>(), row => row.New.Id);

      await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*IBulkUpdateExecutor*");
   }

   [Fact]
   public async Task Should_throw_ArgumentNullException_When_the_context_is_null()
   {
      var item = new Item { Id = Guid.NewGuid() };

      var act = () => ((DbContext)null!).BulkUpdateAsync(new[] { item }, Substitute.For<IBulkUpdateOptions>(), row => row.New.Id);

      (await act.Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("ctx");
   }

   private sealed class Item
   {
      public Guid Id { get; set; }
   }

   private sealed class ContractDbContext(DbContextOptions options) : DbContext(options);

   private sealed class ExecutorWithoutOutput : IBulkUpdateExecutor, IBulkInsertOrUpdateExecutor
   {
      public IBulkUpdateOptions CreateOptions(IEntityPropertiesProvider? propertiesToUpdate = null, IEntityPropertiesProvider? keyProperties = null)
      {
         throw new NotImplementedException();
      }

      public Task<int> BulkUpdateAsync<T>(IEnumerable<T> entities, IBulkUpdateOptions options, CancellationToken cancellationToken = default)
         where T : class
      {
         throw new NotImplementedException();
      }

      IBulkInsertOrUpdateOptions IBulkInsertOrUpdateExecutor.CreateOptions(
         IEntityPropertiesProvider? propertiesToInsert,
         IEntityPropertiesProvider? propertiesToUpdate,
         IEntityPropertiesProvider? keyProperties)
      {
         throw new NotImplementedException();
      }

      public Task<int> BulkInsertOrUpdateAsync<T>(IEnumerable<T> entities, IBulkInsertOrUpdateOptions options, CancellationToken cancellationToken = default)
         where T : class
      {
         throw new NotImplementedException();
      }
   }
}
