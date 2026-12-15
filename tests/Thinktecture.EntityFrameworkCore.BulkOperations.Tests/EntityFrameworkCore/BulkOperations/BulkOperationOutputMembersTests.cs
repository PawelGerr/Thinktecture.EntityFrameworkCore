using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
public class BulkOperationOutputMembersTests
{
   [Fact]
   public void Should_collect_the_member_names_When_the_projection_reads_members_of_New()
   {
      var (newMembers, oldMembers) = Collect(row => new { row.New.Id, row.New.Name });

      newMembers.Names.Should().Equal("Id", "Name");
      newMembers.IsWholeEntity.Should().BeFalse();
      newMembers.IsUsed.Should().BeTrue();
      oldMembers.IsUsed.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_the_whole_entity_When_the_projection_returns_New()
   {
      var (newMembers, oldMembers) = Collect(row => row.New);

      newMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsUsed.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_the_whole_entity_When_New_is_cast_to_a_derived_type()
   {
      var (newMembers, oldMembers) = Collect(row => ((DerivedItem)row.New).Extra);

      newMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsUsed.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_every_entity_as_whole_When_the_row_is_passed_to_a_method()
   {
      var (newMembers, oldMembers) = Collect(row => Describe(row));

      newMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsWholeEntity.Should().BeTrue();
   }

   [Fact]
   public void Should_mark_every_entity_as_whole_When_the_projection_returns_the_row()
   {
      var (newMembers, oldMembers) = Collect(row => row);

      newMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsWholeEntity.Should().BeTrue();
   }

   [Fact]
   public void Should_only_mark_the_null_check_When_Old_is_equal_to_null()
   {
      var (newMembers, oldMembers) = Collect(row => row.Old == null ? 0 : 1);

      newMembers.IsUsed.Should().BeFalse();
      oldMembers.IsNullChecked.Should().BeTrue();
      oldMembers.IsWholeEntity.Should().BeFalse();
      oldMembers.Names.Should().BeEmpty();
   }

   [Fact]
   public void Should_only_mark_the_null_check_When_Old_is_not_equal_to_null()
   {
      var (newMembers, oldMembers) = Collect(row => row.Old != null ? 0 : 1);

      newMembers.IsUsed.Should().BeFalse();
      oldMembers.IsNullChecked.Should().BeTrue();
      oldMembers.IsWholeEntity.Should().BeFalse();
      oldMembers.Names.Should().BeEmpty();
   }

   [Fact]
   public void Should_only_mark_the_null_check_When_Old_is_cast_to_object_and_compared_with_null()
   {
      var (_, oldMembers) = Collect(row => (object?)row.Old == null);

      oldMembers.IsNullChecked.Should().BeTrue();
      oldMembers.IsWholeEntity.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_the_whole_entity_When_Old_is_cast_to_a_derived_type_and_compared_with_null()
   {
      var (_, oldMembers) = Collect(row => (DerivedItem?)row.Old == null);

      oldMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsNullChecked.Should().BeFalse();
   }

   [Fact]
   public void Should_collect_the_members_of_Old_When_they_are_read_behind_a_null_check()
   {
      var (newMembers, oldMembers) = Collect(row => row.Old == null ? null : row.Old.Name);

      newMembers.IsUsed.Should().BeFalse();
      oldMembers.IsNullChecked.Should().BeTrue();
      oldMembers.Names.Should().Equal("Name");
      oldMembers.IsWholeEntity.Should().BeFalse();
   }

   [Fact]
   public void Should_ignore_other_members_of_the_row()
   {
      var (newMembers, oldMembers) = Collect(row => row.Action);

      newMembers.IsUsed.Should().BeFalse();
      oldMembers.IsUsed.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_the_whole_entity_When_Old_is_used_with_a_type_test()
   {
      var (_, oldMembers) = Collect(row => row.Old is DerivedItem);

      oldMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsNullChecked.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_the_whole_entity_When_Old_is_coalesced()
   {
      var (newMembers, oldMembers) = Collect(row => (row.Old ?? row.New).Name);

      newMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsNullChecked.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_the_whole_entity_When_Old_is_passed_to_ReferenceEquals()
   {
      var (_, oldMembers) = Collect(row => ReferenceEquals(row.Old, null));

      oldMembers.IsWholeEntity.Should().BeTrue();
      oldMembers.IsNullChecked.Should().BeFalse();
   }

   [Fact]
   public void Should_keep_the_order_of_the_first_use_When_a_member_is_read_twice()
   {
      var (newMembers, oldMembers) = Collect(row => new { row.New.Name, row.New.Id, Again = row.New.Name });

      newMembers.Names.Should().Equal("Name", "Id");
      oldMembers.IsUsed.Should().BeFalse();
   }

   [Fact]
   public void Should_report_nothing_When_the_projection_reads_no_member()
   {
      var (newMembers, oldMembers) = Collect(_ => 1);

      newMembers.IsUsed.Should().BeFalse();
      oldMembers.IsUsed.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_RowNumber_as_used_When_the_projection_reads_it()
   {
      var (newMembers, rowNumber) = CollectRowNumber(row => row.RowNumber);

      rowNumber.IsUsed.Should().BeTrue();
      newMembers.IsUsed.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_RowNumber_as_used_When_it_is_read_inside_another_expression()
   {
      var (newMembers, rowNumber) = CollectRowNumber(row => new { N = row.RowNumber + 1, row.New.Name });

      rowNumber.IsUsed.Should().BeTrue();
      newMembers.Names.Should().Equal("Name");
      newMembers.IsWholeEntity.Should().BeFalse();
   }

   [Fact]
   public void Should_mark_RowNumber_as_used_When_the_row_is_passed_to_a_method()
   {
      var (newMembers, rowNumber) = CollectRowNumber(row => Describe(row));

      rowNumber.IsUsed.Should().BeTrue();
      newMembers.IsWholeEntity.Should().BeTrue();
   }

   [Fact]
   public void Should_not_mark_RowNumber_as_used_When_the_projection_reads_only_members_of_New()
   {
      var (newMembers, rowNumber) = CollectRowNumber(row => new { row.New.Id, row.New.Name });

      rowNumber.IsUsed.Should().BeFalse();
      newMembers.Names.Should().Equal("Id", "Name");
   }

   [Fact]
   public void Should_not_mark_RowNumber_as_used_When_New_is_passed_to_a_method()
   {
      var (newMembers, rowNumber) = CollectRowNumber(row => Map(row.New));

      rowNumber.IsUsed.Should().BeFalse();
      newMembers.IsWholeEntity.Should().BeTrue();
   }

   private static (BulkOperationOutputMembers New, BulkOperationOutputMembers Old) Collect<TResult>(Expression<Func<Row, TResult>> output)
   {
      var members = BulkOperationOutputMembers.Collect(output, nameof(Row.New), nameof(Row.Old));

      members.Should().HaveCount(2);

      return (members[0], members[1]);
   }

   private static (BulkOperationOutputMembers New, BulkOperationOutputMembers RowNumber) CollectRowNumber<TResult>(Expression<Func<Row, TResult>> output)
   {
      var members = BulkOperationOutputMembers.Collect(output, nameof(Row.New), nameof(Row.Old), nameof(Row.RowNumber));

      members.Should().HaveCount(3);

      return (members[0], members[2]);
   }

   private static string Describe(Row row) => row.Action.ToString();

   private static string? Map(Item item) => item.Name;

   private sealed class Row
   {
      public Item New { get; set; } = null!;
      public Item? Old { get; set; }
      public int Action { get; set; }
      public int RowNumber { get; set; }
   }

   private class Item
   {
      public Guid Id { get; set; }
      public string? Name { get; set; }
   }

   private sealed class DerivedItem : Item
   {
      public int Extra { get; set; }
   }
}
