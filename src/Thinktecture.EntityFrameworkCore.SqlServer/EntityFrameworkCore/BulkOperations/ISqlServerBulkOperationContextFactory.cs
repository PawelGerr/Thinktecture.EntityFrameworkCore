using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

internal interface ISqlServerBulkOperationContextFactory
{
   ISqlServerBulkOperationContext CreateForBulkInsert(DbContext ctx, IEntityType entityType, SqlServerBulkInsertOptions options, IReadOnlyList<PropertyWithNavigations> properties);
}
