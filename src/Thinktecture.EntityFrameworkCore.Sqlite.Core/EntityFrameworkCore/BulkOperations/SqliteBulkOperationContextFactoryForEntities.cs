using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

internal class SqliteBulkOperationContextFactoryForEntities : ISqliteBulkOperationContextFactory
{
   public static readonly ISqliteBulkOperationContextFactory Instance = new SqliteBulkOperationContextFactoryForEntities();

   public ISqliteBulkOperationContext CreateForBulkInsert(DbContext ctx, IEntityType entityType, SqliteBulkInsertOptions options, IReadOnlyList<PropertyWithNavigations> properties)
   {
      return new BulkInsertContext(ctx,
                                   entityType,
                                   ctx.GetService<IEntityDataReaderFactory>(),
                                   (SqliteConnection)ctx.Database.GetDbConnection(),
                                   options,
                                   properties);
   }
}
