using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

internal interface ISqliteBulkOperationContextFactory
{
   ISqliteBulkOperationContext CreateForBulkInsert(DbContext ctx, IEntityType entityType, SqliteBulkInsertOptions options, IReadOnlyList<PropertyWithNavigations> properties);
}
