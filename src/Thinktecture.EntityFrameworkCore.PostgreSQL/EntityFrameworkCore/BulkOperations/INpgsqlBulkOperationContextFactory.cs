using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

internal interface INpgsqlBulkOperationContextFactory
{
   INpgsqlBulkOperationContext CreateForBulkInsert(DbContext ctx, IEntityType entityType, NpgsqlBulkInsertOptions options, IReadOnlyList<PropertyWithNavigations> properties);
}
