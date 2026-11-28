using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

internal class BulkInsertContext : ISqlServerBulkOperationContext
{
   private readonly IReadOnlyList<PropertyWithNavigations> _externalProperties;
   private readonly DbContext _ctx;
   // The entity type of the root context; null for an owned type context, which keeps the reader without entity type.
   private readonly IEntityType? _entityType;
   private readonly IEntityDataReaderFactory _readerFactory;

   public SqlConnection Connection { get; }
   public SqlTransaction? Transaction { get; }
   public IReadOnlyList<PropertyWithNavigations> Properties { get; }
   public SqlServerBulkInsertOptions Options { get; }
   public bool HasExternalProperties => _externalProperties.Count != 0;

   public IEntityDataReader<T> CreateReader<T>(IEnumerable<T> entities)
   {
      return _entityType is null
                ? _readerFactory.Create(_ctx, entities, Properties, HasExternalProperties)
                : _readerFactory.Create(_ctx, _entityType, entities, Properties, HasExternalProperties);
   }

   public BulkInsertContext(
      DbContext ctx,
      IEntityType? entityType,
      IEntityDataReaderFactory factory,
      SqlConnection connection,
      SqlTransaction? transaction,
      SqlServerBulkInsertOptions options,
      IReadOnlyList<PropertyWithNavigations> properties)
   {
      _ctx = ctx;
      _entityType = entityType;
      _readerFactory = factory;
      Connection = connection;
      Transaction = transaction;
      var (ownProperties, externalProperties) = properties.SeparateProperties();
      Properties = ownProperties;
      _externalProperties = externalProperties;
      Options = options;
   }

   public IReadOnlyList<ISqlServerOwnedTypeBulkOperationContext> GetChildren(IReadOnlyList<object> entities)
   {
      if (!HasExternalProperties)
         return Array.Empty<ISqlServerOwnedTypeBulkOperationContext>();

      var childCtx = new List<ISqlServerOwnedTypeBulkOperationContext>();

      foreach (var (navigation, ownedEntities, properties) in _externalProperties.GroupExternalProperties(entities))
      {
         var ownedTypeCtx = new OwnedTypeBulkInsertContext(_ctx, _readerFactory, Connection, Transaction, Options, properties, navigation.TargetEntityType, ownedEntities);
         childCtx.Add(ownedTypeCtx);
      }

      return childCtx;
   }

   private class OwnedTypeBulkInsertContext : BulkInsertContext, ISqlServerOwnedTypeBulkOperationContext
   {
      public IEntityType EntityType { get; }
      public IEnumerable<object> Entities { get; }

      public OwnedTypeBulkInsertContext(
         DbContext ctx,
         IEntityDataReaderFactory factory,
         SqlConnection connection,
         SqlTransaction? transaction,
         SqlServerBulkInsertOptions options,
         IReadOnlyList<PropertyWithNavigations> properties,
         IEntityType entityType,
         IEnumerable<object> entities)
         : base(ctx, null, factory, connection, transaction, options, properties)
      {
         EntityType = entityType;
         Entities = entities;
      }
   }
}
