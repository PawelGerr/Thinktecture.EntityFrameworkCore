using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
public sealed class BulkOperationOutputDelegateCacheTests : IDisposable
{
   private readonly BulkOperationOutputDelegateCache _sut = new();
   private readonly List<DbContext> _contexts = [];

   [Fact]
   public void Should_return_the_same_delegates_When_the_same_metadata_is_requested_twice()
   {
      var (context, entityType, _) = GetEntityTypeAndTable<ItemWithName>(options => new DefaultAccessModeDbContext(options));
      var property = entityType.GetProperty(nameof(ItemWithName.Name));
      var source = context.GetService<IStructuralTypeMaterializerSource>();

      _sut.GetReader(property).Should().BeSameAs(_sut.GetReader(property));
      _sut.GetMaterializer(entityType, source).Should().BeSameAs(_sut.GetMaterializer(entityType, source));
   }

   [Fact]
   public void Should_build_new_delegates_When_the_model_is_rebuilt()
   {
      var (context, entityType, _) = GetEntityTypeAndTable<ItemWithName>(options => new DefaultAccessModeDbContext(options));
      var (otherContext, otherEntityType, _) = GetEntityTypeAndTable<ItemWithName>(options => new OtherDefaultAccessModeDbContext(options));
      var property = entityType.GetProperty(nameof(ItemWithName.Name));
      var otherProperty = otherEntityType.GetProperty(nameof(ItemWithName.Name));

      _sut.GetReader(property).Should().NotBeSameAs(_sut.GetReader(otherProperty));
      _sut.GetMaterializer(entityType, context.GetService<IStructuralTypeMaterializerSource>())
          .Should().NotBeSameAs(_sut.GetMaterializer(otherEntityType, otherContext.GetService<IStructuralTypeMaterializerSource>()));
   }

   [Fact]
   public void Should_write_the_backing_field_When_the_access_mode_is_Field()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithNullRejectingSetter>(options => new FieldAccessModeDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithNullRejectingSetter>.Create(context, entityType, storeObject, false, [nameof(ItemWithNullRejectingSetter.Name)], _sut);

      var entity = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithNullRejectingSetter.Name)] = null });

      entity.Name.Should().BeNull();
   }

   [Fact]
   public void Should_call_the_setter_When_the_access_mode_is_Property()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithName>(options => new PropertyAccessModeDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithName>.Create(context, entityType, storeObject, false, [nameof(ItemWithName.Name)], _sut);

      var entity = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithName.Name)] = "abc" });

      entity.Name.Should().Be("ABC");
   }

   [Fact]
   public void Should_write_the_backing_field_When_the_access_mode_is_the_default()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithName>(options => new DefaultAccessModeDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithName>.Create(context, entityType, storeObject, false, [nameof(ItemWithName.Name)], _sut);

      var entity = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithName.Name)] = "abc" });

      entity.Name.Should().Be("abc");
   }

   [Fact]
   public void Should_write_the_backing_field_When_the_column_is_NULL_and_the_setter_rejects_null()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithNullRejectingSetter>(options => new NullRejectingSetterDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithNullRejectingSetter>.Create(context, entityType, storeObject, false, [nameof(ItemWithNullRejectingSetter.Name)], _sut);

      var item = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithNullRejectingSetter.Name)] = null });

      item.Name.Should().BeNull();
   }

   [Fact]
   public void Should_write_an_init_only_property()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithInitOnlyName>(options => new InitOnlyDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithInitOnlyName>.Create(context, entityType, storeObject, false, [nameof(ItemWithInitOnlyName.Name)], _sut);

      var entity = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithInitOnlyName.Name)] = "abc" });

      entity.Name.Should().Be("abc");
   }

   [Fact]
   public void Should_call_the_init_only_setter_When_the_access_mode_is_Property()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithInitOnlyName>(options => new InitOnlyPropertyAccessModeDbContext(options));
      entityType.GetProperty(nameof(ItemWithInitOnlyName.Name)).GetMemberInfo(forMaterialization: true, forSet: true).Should().BeAssignableTo<PropertyInfo>();
      var mapper = BulkOperationOutputMapper<ItemWithInitOnlyName>.Create(context, entityType, storeObject, false, [nameof(ItemWithInitOnlyName.Name)], _sut);

      var entity = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithInitOnlyName.Name)] = "abc" });

      entity.Name.Should().Be("abc");
   }

   [Fact]
   public void Should_write_a_readonly_backing_field()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithReadOnlyField>(options => new ReadOnlyFieldDbContext(options));
      entityType.GetProperty(nameof(ItemWithReadOnlyField.Name)).FieldInfo!.IsInitOnly.Should().BeTrue();
      var mapper = BulkOperationOutputMapper<ItemWithReadOnlyField>.Create(context, entityType, storeObject, false, [nameof(ItemWithReadOnlyField.Name)], _sut);

      var entity = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithReadOnlyField.Name)] = "abc" });

      entity.Name.Should().Be("abc");
   }

   [Fact]
   public void Should_apply_the_reader_customization_of_the_type_mapping()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithUpperCaseColumn>(options => new UpperCaseDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithUpperCaseColumn>.Create(context, entityType, storeObject, false, [nameof(ItemWithUpperCaseColumn.Name)], _sut);

      var item = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithUpperCaseColumn.Name)] = "abc" });

      item.Name.Should().Be("ABC");
   }

   [Fact]
   public void Should_convert_the_provider_value_When_the_property_has_a_value_converter()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithConvertibleClass>(options => new ConverterDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithConvertibleClass>.Create(context, entityType, storeObject, false, [nameof(ItemWithConvertibleClass.ConvertibleClass)], _sut);

      var item = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithConvertibleClass.ConvertibleClass)] = 42 });

      item.ConvertibleClass!.Key.Should().Be(42);
   }

   [Fact]
   public void Should_create_an_entity_When_it_has_no_parameterless_constructor()
   {
      var (context, entityType, storeObject) = GetEntityTypeAndTable<ItemWithoutParameterlessConstructor>(options => new ConstructorDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithoutParameterlessConstructor>.Create(context, entityType, storeObject, false, [], _sut);
      var id = new Guid("3F6E1D0B-8A5C-4F7D-B2E9-7C4A5B6D8E44");

      var entity = BulkOperationOutputMapperTests.ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithoutParameterlessConstructor.Id)] = id });

      entity.Should().BeOfType<ItemWithoutParameterlessConstructor>();
      entity.Id.Should().Be(id);
   }

   public void Dispose()
   {
      _contexts.ForEach(context => context.Dispose());
   }

   private (DbContext Context, IEntityType EntityType, StoreObjectIdentifier StoreObject) GetEntityTypeAndTable<T>(Func<DbContextOptions, DbContext> createContext)
   {
      var builder = new DbContextOptionsBuilder().UseSqlite("Data Source=:memory:");
      builder.AddRelationalTypeMappingSourcePlugin<UpperCaseTypeMappingSourcePlugin>();
      var context = createContext(builder.Options);
      _contexts.Add(context);

      var entityType = context.Model.FindEntityType(typeof(T))!;

      return (context, entityType, StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value);
   }

   private sealed class DefaultAccessModeDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithName>();
   }

   private sealed class OtherDefaultAccessModeDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithName>();
   }

   private sealed class PropertyAccessModeDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<ItemWithName>().Property(item => item.Name).UsePropertyAccessMode(PropertyAccessMode.Property);
      }
   }

   private sealed class FieldAccessModeDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<ItemWithNullRejectingSetter>().Property(item => item.Name).UsePropertyAccessMode(PropertyAccessMode.Field);
      }
   }

   private sealed class NullRejectingSetterDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithNullRejectingSetter>();
   }

   private sealed class InitOnlyDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithInitOnlyName>();
   }

   private sealed class InitOnlyPropertyAccessModeDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<ItemWithInitOnlyName>().Property(item => item.Name).UsePropertyAccessMode(PropertyAccessMode.Property);
      }
   }

   private sealed class ReadOnlyFieldDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithReadOnlyField>().Property(item => item.Name);
   }

   private sealed class UpperCaseDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<ItemWithUpperCaseColumn>().Property(item => item.Name).HasColumnType(UpperCaseTypeMappingSourcePlugin.STORE_TYPE);
      }
   }

   private sealed class ConverterDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<ItemWithConvertibleClass>().Property(item => item.ConvertibleClass)
                     .HasConversion(c => c!.Key, k => new ConvertibleClass(k));
      }
   }

   private sealed class ConstructorDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithoutParameterlessConstructor>();
   }

   private sealed class UpperCaseTypeMappingSourcePlugin : IRelationalTypeMappingSourcePlugin
   {
      public const string STORE_TYPE = "upper_text";

      public RelationalTypeMapping? FindMapping(in RelationalTypeMappingInfo mappingInfo)
      {
         return mappingInfo.StoreTypeName == STORE_TYPE && (mappingInfo.ClrType is null || mappingInfo.ClrType == typeof(string))
                   ? new UpperCaseStringTypeMapping(STORE_TYPE)
                   : null;
      }
   }

   private sealed class UpperCaseStringTypeMapping : StringTypeMapping
   {
      public UpperCaseStringTypeMapping(string storeType)
         : base(storeType, null)
      {
      }

      private UpperCaseStringTypeMapping(RelationalTypeMappingParameters parameters)
         : base(parameters)
      {
      }

      protected override RelationalTypeMapping Clone(RelationalTypeMappingParameters parameters)
      {
         return new UpperCaseStringTypeMapping(parameters);
      }

      public override Expression CustomizeDataReaderExpression(Expression expression)
      {
         return Expression.Call(expression, typeof(string).GetMethod(nameof(string.ToUpperInvariant), Type.EmptyTypes)!);
      }
   }

   private sealed class ItemWithName
   {
      private string? _name;

      public Guid Id { get; set; }

      public string? Name
      {
         get => _name;
         set => _name = value?.ToUpperInvariant();
      }
   }

   private sealed class ItemWithNullRejectingSetter
   {
      private string? _name = "initial";

      public Guid Id { get; set; }

      public string? Name
      {
         get => _name;
         set => _name = value ?? throw new ArgumentNullException(nameof(value));
      }
   }

   private sealed class ItemWithInitOnlyName
   {
      public Guid Id { get; set; }
      public string? Name { get; init; }
   }

   // The compiler generates a readonly backing field for a get-only auto-property.
   private sealed class ItemWithReadOnlyField
   {
      public Guid Id { get; set; }
      public string? Name { get; }
   }

   private sealed class ItemWithUpperCaseColumn
   {
      public Guid Id { get; set; }
      public string? Name { get; set; }
   }

   private sealed class ItemWithConvertibleClass
   {
      public Guid Id { get; set; }
      public ConvertibleClass? ConvertibleClass { get; set; }
   }

   private sealed class ItemWithoutParameterlessConstructor
   {
      public Guid Id { get; set; }

      public ItemWithoutParameterlessConstructor(Guid id)
      {
         Id = id;
      }
   }
}
