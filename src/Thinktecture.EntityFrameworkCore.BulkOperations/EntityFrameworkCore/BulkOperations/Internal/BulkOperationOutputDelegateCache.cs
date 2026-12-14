using System.Collections.Concurrent;
using System.Data.Common;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;

namespace Thinktecture.EntityFrameworkCore.BulkOperations.Internal;

/// <summary>
/// Builds and caches the delegates that read a returned column, and caches the delegates of EF Core that create an entity.
/// This is an internal API. It may be changed or removed without notice.
/// </summary>
/// <remarks>
/// The cache is keyed by metadata: the type mapping of a property and the materializer of an entity type of a finalized model do not change, and a rebuilt model has new metadata objects.
/// Like <see cref="Thinktecture.EntityFrameworkCore.Data.PropertyGetterCache"/>, the cache keeps the models alive as long as the internal service provider lives.
/// </remarks>
public sealed class BulkOperationOutputDelegateCache
{
   private readonly ConcurrentDictionary<IProperty, Func<DbDataReader, int, object?>> _readers = new();
   private readonly ConcurrentDictionary<IEntityType, Func<MaterializationContext, object>> _materializers = new();

   /// <summary>
   /// Gets the delegate that reads the model value of <paramref name="property"/> from a column that is not NULL.
   /// </summary>
   /// <param name="property">The property that is mapped to the column.</param>
   /// <returns>The delegate that takes the reader and the ordinal of the column.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="property"/> is <c>null</c>.</exception>
   public Func<DbDataReader, int, object?> GetReader(IProperty property)
   {
      ArgumentNullException.ThrowIfNull(property);

      return _readers.GetOrAdd(property, static p => CreateReader(p));
   }

   /// <summary>
   /// Gets the delegate of EF Core that creates an instance of <paramref name="entityType"/> from a value buffer.
   /// </summary>
   /// <param name="entityType">The entity type to create. It must not be abstract.</param>
   /// <param name="source">The service of EF Core that builds the delegate.</param>
   /// <returns>The delegate that takes the value buffer and the context, and creates the entity.</returns>
   /// <exception cref="ArgumentNullException"><paramref name="entityType"/> or <paramref name="source"/> is <c>null</c>.</exception>
   public Func<MaterializationContext, object> GetMaterializer(IEntityType entityType, IStructuralTypeMaterializerSource source)
   {
      ArgumentNullException.ThrowIfNull(entityType);
      ArgumentNullException.ThrowIfNull(source);

      return _materializers.GetOrAdd(entityType, static (type, s) => s.GetMaterializer(type), source);
   }

   // The order is the same as in EF Core's materializer: reader method, customization of the type mapping, conversion from the provider type.
   private static Func<DbDataReader, int, object?> CreateReader(IProperty property)
   {
      var typeMapping = property.GetRelationalTypeMapping();
      var reader = Expression.Parameter(typeof(DbDataReader));
      var ordinal = Expression.Parameter(typeof(int));
      var method = typeMapping.GetDataReaderMethod();

      // Some methods are declared on the reader of the provider, e.g. SqlDataReader.GetDateTimeOffset.
      var declaringType = method.DeclaringType ?? throw new InvalidOperationException($"The data reader method '{method.Name}' has no declaring type.");
      Expression instance = declaringType.IsAssignableFrom(typeof(DbDataReader))
                               ? reader
                               : Expression.Convert(reader, declaringType);
      var value = typeMapping.CustomizeDataReaderExpression(Expression.Call(instance, method, ordinal));
      var type = typeMapping.Converter?.ProviderClrType ?? Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;

      if (value.Type != type)
         value = Expression.Convert(value, type);

      var read = Expression.Lambda<Func<DbDataReader, int, object?>>(Expression.Convert(value, typeof(object)), reader, ordinal).Compile();

      if (typeMapping.Converter is null)
         return read;

      var convert = typeMapping.Converter.ConvertFromProvider;

      return (r, i) => convert(read(r, i));
   }
}
