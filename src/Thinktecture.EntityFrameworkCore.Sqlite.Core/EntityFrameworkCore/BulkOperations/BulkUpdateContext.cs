using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

[SuppressMessage("Usage", "EF1001:Internal EF Core API usage.")]
internal class BulkUpdateContext : ISqliteBulkOperationContext
{
   private readonly IReadOnlyList<IProperty> _keyProperties;
   private readonly IReadOnlyList<PropertyWithNavigations> _propertiesToUpdate;
   private readonly IReadOnlyList<PropertyWithNavigations> _externalProperties;
   private readonly DbContext _ctx;
   // The entity type of the root context; null for an owned type context, which keeps the reader without entity type.
   private readonly IEntityType? _entityType;
   private readonly IEntityDataReaderFactory _readerFactory;

   public IReadOnlyList<PropertyWithNavigations> Properties { get; }
   public SqliteConnection Connection { get; }

   public bool HasExternalProperties => _externalProperties.Count != 0;

   /// <inheritdoc />
   public IEntityDataReader<T> CreateReader<T>(IEnumerable<T> entities)
   {
      return _entityType is null
                ? _readerFactory.Create(_ctx, entities, Properties, HasExternalProperties)
                : _readerFactory.Create(_ctx, _entityType, entities, Properties, HasExternalProperties);
   }

   public SqliteAutoIncrementBehavior AutoIncrementBehavior { get; }

   public BulkUpdateContext(
      DbContext ctx,
      IEntityType? entityType,
      IEntityDataReaderFactory factory,
      SqliteConnection connection,
      IReadOnlyList<IProperty> keyProperties,
      IReadOnlyList<PropertyWithNavigations> propertiesForUpdate,
      SqliteAutoIncrementBehavior autoIncrementBehavior)
   {
      _ctx = ctx;
      _entityType = entityType;
      _readerFactory = factory;
      Connection = connection;
      _keyProperties = keyProperties;
      var (ownProperties, externalProperties) = propertiesForUpdate.SeparateProperties();
      _propertiesToUpdate = ownProperties;
      _externalProperties = externalProperties;
      Properties = ownProperties.Union(keyProperties.Select(p => new PropertyWithNavigations(p, Array.Empty<Navigation>()))).ToList();
      AutoIncrementBehavior = autoIncrementBehavior;
   }

   /// <inheritdoc />
   public SqliteCommandBuilder CreateCommandBuilder()
   {
      return SqliteCommandBuilder.Update(_propertiesToUpdate, _keyProperties);
   }

   /// <inheritdoc />
   public IReadOnlyList<ISqliteOwnedTypeBulkOperationContext> GetChildren(IReadOnlyList<object> entities)
   {
      if (!HasExternalProperties)
         return Array.Empty<ISqliteOwnedTypeBulkOperationContext>();

      var childCtx = new List<ISqliteOwnedTypeBulkOperationContext>();

      foreach (var (navigation, ownedEntities, properties) in _externalProperties.GroupExternalProperties(entities))
      {
         var ownedTypeCtx = new OwnedTypeBulkUpdateContext(_ctx, _readerFactory, Connection, properties, navigation.TargetEntityType, ownedEntities, AutoIncrementBehavior);
         childCtx.Add(ownedTypeCtx);
      }

      return childCtx;
   }

   private class OwnedTypeBulkUpdateContext : BulkUpdateContext, ISqliteOwnedTypeBulkOperationContext
   {
      public IEntityType EntityType { get; }
      public IEnumerable<object> Entities { get; }

      public OwnedTypeBulkUpdateContext(
         DbContext ctx,
         IEntityDataReaderFactory factory,
         SqliteConnection sqlCon,
         IReadOnlyList<PropertyWithNavigations> properties,
         IEntityType entityType,
         IEnumerable<object> entities,
         SqliteAutoIncrementBehavior autoIncrementBehavior)
         : base(ctx, null, factory, sqlCon, IEntityPropertiesProvider.Default.DetermineKeyProperties(entityType), properties, autoIncrementBehavior)
      {
         EntityType = entityType;
         Entities = entities;
      }
   }
}
