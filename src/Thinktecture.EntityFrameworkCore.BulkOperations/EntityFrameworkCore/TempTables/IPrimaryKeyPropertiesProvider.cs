using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;
using Thinktecture.Internal;

namespace Thinktecture.EntityFrameworkCore.TempTables;

/// <summary>
/// Provides the properties to be used for creation of the primary key.
/// </summary>
public interface IPrimaryKeyPropertiesProvider
{
   /// <summary>
   /// Provides no properties, i.e. no primary key will be created.
   /// </summary>
   public static readonly IPrimaryKeyPropertiesProvider None = new NoPrimaryKeyPropertiesProvider();

   /// <summary>
   /// Provides the primary key properties configured for the corresponding <see cref="IEntityType"/>.
   /// If the entity is keyless then no primary key is created.
   /// </summary>
   /// <exception cref="ArgumentException">Is thrown when not all key properties are part of the current temp table.</exception>
   public static readonly IPrimaryKeyPropertiesProvider EntityTypeConfiguration = new ConfiguredPrimaryKeyPropertiesProvider();

   /// <summary>
   /// Provides the primary key properties configured for the corresponding <see cref="IEntityType"/>.
   /// If the entity is keyless then no primary key is created.
   /// Columns which are not part of the actual temp table are skipped.
   /// </summary>
   public static readonly IPrimaryKeyPropertiesProvider AdaptiveEntityTypeConfiguration = new AdaptiveEntityTypeConfigurationPrimaryKeyPropertiesProvider();

   /// <summary>
   /// Provides the primary key properties configured for the corresponding <see cref="IEntityType"/>.
   /// If the entity is keyless then all its properties are used for creation of the primary key.
   /// Properties which are not part of the actual temp table are skipped.
   /// </summary>
   public static readonly IPrimaryKeyPropertiesProvider AdaptiveForced = new AdaptiveForcedPrimaryKeyPropertiesProvider();

   /// <summary>
   /// Extracts members from the provided <paramref name="projection"/>.
   /// </summary>
   /// <param name="projection">Projection to extract the members from.</param>
   /// <typeparam name="T">Type of the entity.</typeparam>
   /// <returns>An instance of <see cref="IPrimaryKeyPropertiesProvider"/> containing members extracted from <paramref name="projection"/>.</returns>
   /// <remarks>
   /// The projection may select a member through a cast to a derived type, for example <c>x =&gt; ((Derived)x).Id</c>.
   /// Such a member is accepted when it is declared on the entity type or on one of its base types.
   /// </remarks>
   /// <exception cref="ArgumentNullException"><paramref name="projection"/> is <c>null</c>.</exception>
   /// <exception cref="ArgumentException">No members couldn't be extracted.</exception>
   /// <exception cref="NotSupportedException">The <paramref name="projection"/> contains unsupported expressions.</exception>
   public static IPrimaryKeyPropertiesProvider From<T>(Expression<Func<T, object?>> projection)
   {
      ArgumentNullException.ThrowIfNull(projection);

      var members = projection.ExtractMembers(allowCastToDerivedType: true);

      if (members.Count == 0)
         throw new ArgumentException("The provided projection contains no properties.");

      return new KeyPropertiesProvider(members);
   }

   /// <summary>
   /// Gets the primary key properties.
   /// </summary>
   /// <param name="entityType">Entity type to get the primary key properties for.</param>
   /// <param name="tempTableProperties">Actual properties of the temp table.</param>
   /// <returns>Properties to use for creation of the primary key.</returns>
   /// <exception cref="NotSupportedException">A key member is declared on a derived type of <paramref name="entityType"/>, or a member of a derived type is selected for an entity type without a table-per-hierarchy (TPH) mapping.</exception>
   IReadOnlyCollection<IProperty> GetPrimaryKeyProperties(IEntityType entityType, IReadOnlyCollection<IProperty> tempTableProperties);
}
