using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.TestDatabaseContext;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
public sealed class BulkOperationOutputMapperTests : IDisposable
{
   private readonly BulkOperationOutputDelegateCache _cache = new();
   private readonly List<DbContext> _contexts = [];

   [Fact]
   public void Should_reject_the_whole_entity_When_it_has_a_complex_property()
   {
      var (context, entityType, storeObject) = GetEntityType<TestEntityWithComplexType>(TestEntityWithComplexType.Configure);

      var act = () => BulkOperationOutputMapper<TestEntityWithComplexType>.Create(context, entityType, storeObject, true, [], _cache);

      act.Should().Throw<NotSupportedException>().WithMessage("*complex property 'Boundary'*");
   }

   [Fact]
   public void Should_create_the_entity_When_it_has_complex_properties_and_scalar_members_are_read()
   {
      var (context, entityType, storeObject) = GetEntityType<TestEntityWithComplexType>(TestEntityWithComplexType.Configure);

      var mapper = BulkOperationOutputMapper<TestEntityWithComplexType>.Create(context, entityType, storeObject, false, [nameof(TestEntityWithComplexType.Id)], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal("Id", "Boundary_Upper", "Boundary_Lower");

      var id = new Guid("5C3AF2E8-7E0F-4E1C-9F0D-0B7E3A0D6A11");
      var entity = ReadSingle(mapper, new Dictionary<string, object?> { ["Id"] = id, ["Boundary_Upper"] = 10, ["Boundary_Lower"] = 1 });

      entity.Id.Should().Be(id);
      entity.Boundary.Upper.Should().Be(10);
      entity.Boundary.Lower.Should().Be(1);
   }

   [Fact]
   public void Should_reject_the_whole_entity_When_it_has_an_owned_type_in_the_same_table()
   {
      var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("Data Source=:memory:").Options;
      using var context = new TestDbContext(options);
      var entityType = context.Model.GetEntityType(typeof(Vehicle));
      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value;

      var act = () => BulkOperationOutputMapper<Vehicle>.Create(context, entityType, storeObject, true, [], _cache);

      act.Should().Throw<NotSupportedException>().WithMessage("*owned type 'Inline'*");
   }

   [Fact]
   public void Should_reject_the_whole_entity_When_an_owned_type_in_the_same_table_is_inherited()
   {
      var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("Data Source=:memory:").Options;
      using var context = new TestDbContext(options);
      var entityType = context.Model.GetEntityType(typeof(Car));
      var storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value;

      // Vehicle owns Inline, Car inherits it.
      var act = () => BulkOperationOutputMapper<Car>.Create(context, entityType, storeObject, true, [], _cache);

      act.Should().Throw<NotSupportedException>().WithMessage("*owned type 'Inline'*");
   }

   [Fact]
   public void Should_not_request_the_discriminator_When_the_projection_reads_members()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Shape>();

      var mapper = BulkOperationOutputMapper<Shape>.Create(context, entityType, storeObject, false, [nameof(Shape.Name)], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal("Name");
   }

   [Fact]
   public void Should_request_the_discriminator_When_the_whole_entity_of_a_type_with_derived_types_is_read()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Shape>();

      var mapper = BulkOperationOutputMapper<Shape>.Create(context, entityType, storeObject, true, [], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Contain("Discriminator");
   }

   [Fact]
   public void Should_not_request_the_discriminator_When_the_whole_entity_of_a_leaf_type_is_read()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Circle>();

      var mapper = BulkOperationOutputMapper<Circle>.Create(context, entityType, storeObject, true, [], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().NotContain("Discriminator");
   }

   [Fact]
   public void Should_create_the_stored_type_When_the_discriminator_is_known()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Shape>();
      var mapper = BulkOperationOutputMapper<Shape>.Create(context, entityType, storeObject, true, [], _cache);

      var shape = ReadSingle(mapper, new Dictionary<string, object?> { ["Discriminator"] = GetDiscriminatorValue<Circle>(entityType) });

      shape.Should().BeOfType<Circle>();
   }

   [Fact]
   public void Should_fall_back_to_T_When_the_discriminator_belongs_to_a_sibling_type()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Rectangle>();
      var mapper = BulkOperationOutputMapper<Rectangle>.Create(context, entityType, storeObject, true, [], _cache);

      var rectangle = ReadSingle(mapper, new Dictionary<string, object?> { ["Discriminator"] = GetDiscriminatorValue<Circle>(entityType) });

      rectangle.Should().BeOfType<Rectangle>();
   }

   [Fact]
   public void Should_throw_When_the_discriminator_is_unknown_and_T_is_abstract()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Document>();
      var mapper = BulkOperationOutputMapper<Document>.Create(context, entityType, storeObject, true, [], _cache);

      var act = () => ReadSingle(mapper, new Dictionary<string, object?> { [nameof(Document.Kind)] = 99 });

      act.Should().Throw<InvalidOperationException>().WithMessage("*discriminator value '99'*is abstract*");
   }

   [Fact]
   public void Should_fall_back_to_T_When_the_discriminator_is_NULL()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Rectangle>();
      var mapper = BulkOperationOutputMapper<Rectangle>.Create(context, entityType, storeObject, true, [], _cache);

      var rectangle = ReadSingle(mapper, new Dictionary<string, object?>());

      rectangle.Should().BeOfType<Rectangle>();
   }

   [Fact]
   public void Should_throw_When_the_discriminator_is_NULL_and_T_is_abstract()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Document>();
      var mapper = BulkOperationOutputMapper<Document>.Create(context, entityType, storeObject, true, [], _cache);

      var act = () => ReadSingle(mapper, new Dictionary<string, object?> { [nameof(Document.Kind)] = null });

      act.Should().Throw<InvalidOperationException>().WithMessage("*discriminator value 'NULL'*is abstract*");
   }

   [Fact]
   public void Should_create_an_instance_without_columns_When_no_member_is_read()
   {
      var (context, entityType, storeObject) = GetTestEntityType<Shape>();

      var mapper = BulkOperationOutputMapper<Shape>.Create(context, entityType, storeObject, false, [], _cache);

      mapper.Columns.Should().BeEmpty();
      ReadSingle(mapper, new Dictionary<string, object?>()).Should().BeOfType<Shape>();
   }

   [Fact]
   public void Should_allow_the_whole_entity_When_an_owned_type_is_stored_in_a_table_with_the_same_name_in_another_schema()
   {
      var (context, entityType, storeObject) = GetEntityType<OwnerInSchema>(options => new OwnedTypeInOtherSchemaDbContext(options));

      var mapper = BulkOperationOutputMapper<OwnerInSchema>.Create(context, entityType, storeObject, true, [], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal(nameof(OwnerInSchema.Id));
   }

   [Fact]
   public void Should_reset_the_property_When_the_column_is_NULL()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithDefaultName>(options => new DefaultNameDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithDefaultName>.Create(context, entityType, storeObject, false, [nameof(ItemWithDefaultName.Name)], _cache);

      var item = ReadSingle(mapper, new Dictionary<string, object?> { [nameof(ItemWithDefaultName.Name)] = null });

      item.Name.Should().BeNull();
   }

   [Fact]
   public void Should_read_a_shadow_column_without_a_setter_When_it_is_the_dummy_column()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithShadowKey>(options => new ShadowKeyDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithShadowKey>.Create(context, entityType, storeObject, false, [ShadowKeyDbContext.KEY_NAME], _cache);

      var item = ReadSingle(mapper, new Dictionary<string, object?> { [ShadowKeyDbContext.KEY_NAME] = 42 });

      item.Should().NotBeNull();
   }

   [Fact]
   public void Should_call_the_constructor_with_the_read_values_When_the_entity_binds_constructor_parameters()
   {
      var (context, entityType, storeObject) = GetEntityType<PositionalItem>(options => new PositionalItemDbContext(options));
      var mapper = BulkOperationOutputMapper<PositionalItem>.Create(context, entityType, storeObject, false, [nameof(PositionalItem.Name)], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal("Name", "Id");

      var id = new Guid("0C0B5F5D-3B0C-4B5B-8B0A-6A1F0E2D9C22");
      var item = ReadSingle(mapper, new Dictionary<string, object?> { ["Name"] = "abc", ["Id"] = id });

      item.Should().Be(new PositionalItem(id, "abc"));
   }

   [Fact]
   public void Should_load_the_constructor_bound_properties_When_the_projection_does_not_read_them()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithValidatingConstructor>(options => new ValidatingConstructorDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithValidatingConstructor>.Create(context, entityType, storeObject, false, [nameof(ItemWithValidatingConstructor.Count)], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal("Count", "Name");

      var item = ReadSingle(mapper, new Dictionary<string, object?> { ["Count"] = 3, ["Name"] = "n" });

      item.Count.Should().Be(3);
      item.Name.Should().Be("n");
   }

   [Fact]
   public void Should_load_the_constructor_bound_properties_of_a_required_complex_type_When_the_projection_does_not_read_them()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithPrice>(options => new PriceDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithPrice>.Create(context, entityType, storeObject, false, [nameof(ItemWithPrice.Id)], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal("Id", "Price_Amount", "Price_Currency");

      var item = ReadSingle(mapper, new Dictionary<string, object?> { ["Price_Amount"] = 5m, ["Price_Currency"] = "EUR" });

      item.Price.Amount.Should().Be(5);
      item.Price.Currency.Should().Be("EUR");
   }

   [Fact]
   public void Should_leave_an_unread_optional_complex_property_null()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithParts>(options => new PartsDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithParts>.Create(context, entityType, storeObject, false, [nameof(ItemWithParts.Id)], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal("Id");

      var item = ReadSingle(mapper, new Dictionary<string, object?>());

      item.Opt.Should().BeNull();
      item.OptStruct.Should().BeNull();
      item.Req.Should().NotBeNull();
      item.Req.Count.Should().Be(0);
   }

   [Fact]
   public void Should_create_the_entity_When_it_has_a_complex_collection_and_scalar_members_are_read()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithPartCollection>(options => new PartCollectionDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithPartCollection>.Create(context, entityType, storeObject, false, [nameof(ItemWithPartCollection.Name)], _cache);

      var item = ReadSingle(mapper, new Dictionary<string, object?> { ["Name"] = "abc" });

      item.Name.Should().Be("abc");
      item.Parts.Should().ContainSingle();
   }

   [Fact]
   public void Should_create_the_entity_When_it_has_a_JSON_complex_property_and_scalar_members_are_read()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithJsonParts>(options => new JsonPartsDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithJsonParts>.Create(context, entityType, storeObject, false, [nameof(ItemWithJsonParts.Id)], _cache);

      mapper.Columns.Select(column => column.ColumnName).Should().Equal("Id");

      var id = new Guid("9D1B7C64-52B0-4A0E-8D7B-1E5F4C3B2A33");
      var item = ReadSingle(mapper, new Dictionary<string, object?> { ["Id"] = id });

      item.Id.Should().Be(id);
      item.OptionalAddress.Should().BeNull();
   }

   [Fact]
   public void Should_set_unread_properties_to_the_default_value_of_their_type()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithInitializers>(options => new InitializersDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithInitializers>.Create(context, entityType, storeObject, false, [nameof(ItemWithInitializers.Id)], _cache);

      var item = ReadSingle(mapper, new Dictionary<string, object?>());

      item.Text.Should().BeNull();
      item.Count.Should().Be(0);
   }

   [Fact]
   public void Should_set_the_default_value_When_the_column_of_a_non_nullable_value_type_is_NULL()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithInitializers>(options => new InitializersDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithInitializers>.Create(context, entityType, storeObject, false, [nameof(ItemWithInitializers.Count)], _cache);

      var item = ReadSingle(mapper, new Dictionary<string, object?> { ["Count"] = null });

      item.Count.Should().Be(0);
   }

   [Fact]
   public void Should_throw_When_the_setter_of_an_unread_property_rejects_the_default_value_and_the_access_mode_is_Property()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithValidatingSetter>(options => new PropertyAccessModeNullRejectingSetterDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithValidatingSetter>.Create(context, entityType, storeObject, false, [nameof(ItemWithValidatingSetter.Id)], _cache);

      var act = () => ReadSingle(mapper, new Dictionary<string, object?>());

      act.Should().Throw<ArgumentNullException>();
   }

   [Fact]
   public void Should_call_the_materialization_interceptor()
   {
      var interceptor = new CountingInterceptor();
      var (context, entityType, storeObject) = GetEntityType<ItemWithInitializers>(options => new InterceptorDbContext(new DbContextOptionsBuilder(options).AddInterceptors(interceptor).Options));
      var mapper = BulkOperationOutputMapper<ItemWithInitializers>.Create(context, entityType, storeObject, false, [nameof(ItemWithInitializers.Id)], _cache);

      ReadSingle(mapper, new Dictionary<string, object?>());

      interceptor.Count.Should().Be(1);
   }

   [Fact]
   public void Should_write_an_indexer_property_When_the_whole_entity_is_read()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithIndexer>(options => new IndexerDbContext(options));
      entityType.GetProperty(ItemWithIndexer.NAME).IsIndexerProperty().Should().BeTrue();
      var mapper = BulkOperationOutputMapper<ItemWithIndexer>.Create(context, entityType, storeObject, true, [], _cache);

      var entity = ReadSingle(mapper, new Dictionary<string, object?> { [ItemWithIndexer.NAME] = "abc" });

      entity[ItemWithIndexer.NAME].Should().Be("abc");
   }

   [Fact]
   public void Should_load_a_constructor_bound_shadow_property_When_the_whole_entity_is_read()
   {
      var (context, entityType, storeObject) = GetEntityType<ItemWithConstructorBoundShadowProperty>(options => new ConstructorBoundShadowPropertyDbContext(options));
      var mapper = BulkOperationOutputMapper<ItemWithConstructorBoundShadowProperty>.Create(context, entityType, storeObject, true, [], _cache);

      var item = ReadSingle(mapper, new Dictionary<string, object?> { [ConstructorBoundShadowPropertyDbContext.TENANT] = "abc" });

      item.GetTenant().Should().Be("abc");
   }

   public void Dispose()
   {
      _contexts.ForEach(context => context.Dispose());
   }

   private static object? GetDiscriminatorValue<TDerived>(IEntityType entityType)
   {
      return entityType.Model.FindEntityType(typeof(TDerived))!.GetDiscriminatorValue();
   }

   internal static T ReadSingle<T>(BulkOperationOutputMapper<T> mapper, IReadOnlyDictionary<string, object?> valuesByColumnName)
      where T : class
   {
      using var connection = new SqliteConnection("Data Source=:memory:");
      connection.Open();

      using var command = connection.CreateCommand();

      if (mapper.Columns.Count == 0)
      {
         command.CommandText = "SELECT 1";
      }
      else
      {
         command.CommandText = "SELECT " + String.Join(", ", mapper.Columns.Select((_, index) => $"$p{index}"));

         for (var i = 0; i < mapper.Columns.Count; i++)
         {
            command.Parameters.AddWithValue($"$p{i}", valuesByColumnName.GetValueOrDefault(mapper.Columns[i].ColumnName) ?? DBNull.Value);
         }
      }

      using var reader = command.ExecuteReader();
      reader.Read().Should().BeTrue();

      return mapper.Read(reader, 0);
   }

   private (DbContext Context, IEntityType EntityType, StoreObjectIdentifier StoreObject) GetTestEntityType<T>()
   {
      var options = new DbContextOptionsBuilder<TestDbContext>().UseSqlite("Data Source=:memory:").Options;

      return GetEntityType<T>(_ => new TestDbContext(options));
   }

   private (DbContext Context, IEntityType EntityType, StoreObjectIdentifier StoreObject) GetEntityType<T>(Action<ModelBuilder> configure)
   {
      return GetEntityType<T>(options => new MapperDbContext(options, configure));
   }

   private (DbContext Context, IEntityType EntityType, StoreObjectIdentifier StoreObject) GetEntityType<T>(Func<DbContextOptions, DbContext> createContext)
   {
      var context = createContext(new DbContextOptionsBuilder().UseSqlite("Data Source=:memory:").Options);
      _contexts.Add(context);

      var entityType = context.Model.FindEntityType(typeof(T))!;

      return (context, entityType, StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)!.Value);
   }

   private sealed class MapperDbContext(DbContextOptions options, Action<ModelBuilder> configure) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => configure(modelBuilder);
   }

   private sealed class OwnedTypeInOtherSchemaDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<OwnerInSchema>(builder =>
                                            {
                                               builder.ToTable("T", "a");
                                               builder.OwnsOne(owner => owner.Part, part => part.ToTable("T", "b"));
                                            });
      }
   }

   private sealed class DefaultNameDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithDefaultName>();
   }

   private sealed class ShadowKeyDbContext(DbContextOptions options) : DbContext(options)
   {
      public const string KEY_NAME = "Id";

      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         modelBuilder.Entity<ItemWithShadowKey>(builder =>
                                                {
                                                   builder.Property<int>(KEY_NAME);
                                                   builder.HasKey(KEY_NAME);
                                                });
      }
   }

   private sealed class PositionalItemDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<PositionalItem>();
   }

   private sealed class ValidatingConstructorDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithValidatingConstructor>();
   }

   private sealed class PriceDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithPrice>().ComplexProperty(item => item.Price);
   }

   private sealed class PartsDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         var builder = modelBuilder.Entity<ItemWithParts>();
         builder.ComplexProperty(item => item.Req);
         builder.ComplexProperty(item => item.Opt);
         builder.ComplexProperty(item => item.OptStruct);
      }
   }

   private sealed class PartCollectionDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithPartCollection>().ComplexCollection(item => item.Parts, parts => parts.ToJson());
   }

   private sealed class JsonPartsDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder)
      {
         var builder = modelBuilder.Entity<ItemWithJsonParts>();
         builder.ComplexProperty(item => item.Address, address => address.ToJson());
         builder.ComplexProperty(item => item.OptionalAddress, address => address.ToJson());
      }
   }

   private sealed class InitializersDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithInitializers>();
   }

   private sealed class InterceptorDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithInitializers>();
   }

   private sealed class PropertyAccessModeNullRejectingSetterDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithValidatingSetter>().Property(item => item.Name).UsePropertyAccessMode(PropertyAccessMode.Property);
   }

   private sealed class IndexerDbContext(DbContextOptions options) : DbContext(options)
   {
      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithIndexer>().IndexerProperty<string>(ItemWithIndexer.NAME);
   }

   private sealed class ConstructorBoundShadowPropertyDbContext(DbContextOptions options) : DbContext(options)
   {
      public const string TENANT = "Tenant";

      protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<ItemWithConstructorBoundShadowProperty>().Property<string>(TENANT);
   }

   private sealed class OwnerInSchema
   {
      public Guid Id { get; set; }
      public OwnedPart Part { get; set; } = null!;
   }

   private sealed class OwnedPart
   {
      public string? Value { get; set; }
   }

   private sealed class ItemWithDefaultName
   {
      public Guid Id { get; set; }
      public string? Name { get; set; } = "default";
   }

   private sealed class ItemWithShadowKey
   {
      public string? Name { get; set; }
   }

   private sealed record PositionalItem(Guid Id, string Name);

   private sealed class ItemWithValidatingConstructor
   {
      public Guid Id { get; set; }
      public string Name { get; private set; }
      public int Count { get; set; }

      public ItemWithValidatingConstructor(string name)
      {
         Name = name ?? throw new ArgumentNullException(nameof(name));
      }
   }

   private sealed class ItemWithPrice
   {
      public Guid Id { get; set; }
      public required Money Price { get; set; }
   }

   private sealed class Money
   {
      public decimal Amount { get; private set; }
      public string Currency { get; private set; }

      public Money(decimal amount, string currency)
      {
         Amount = amount;
         Currency = currency ?? throw new ArgumentNullException(nameof(currency));
      }
   }

   private sealed class ItemWithParts
   {
      public Guid Id { get; set; }
      public required Part Req { get; set; }
      public Part? Opt { get; set; }
      public Point? OptStruct { get; set; }
   }

   private sealed class ItemWithPartCollection
   {
      public Guid Id { get; set; }
      public string? Name { get; set; }
      public List<Part> Parts { get; set; } = [new Part()];
   }

   private sealed class ItemWithJsonParts
   {
      public Guid Id { get; set; }
      public required Part Address { get; set; }
      public Part? OptionalAddress { get; set; }
   }

   private sealed class Part
   {
      public int Count { get; set; }
      public string? Text { get; set; }
   }

   private struct Point
   {
      public int X { get; set; }
      public int Y { get; set; }
   }

   private sealed class ItemWithInitializers
   {
      public Guid Id { get; set; }
      public string? Text { get; set; } = "initial";
      public int Count { get; set; } = 5;
   }

   private sealed class ItemWithValidatingSetter
   {
      private string? _name;

      public Guid Id { get; set; }

      public string? Name
      {
         get => _name;
         set => _name = value ?? throw new ArgumentNullException(nameof(value));
      }
   }

   private sealed class ItemWithConstructorBoundShadowProperty
   {
      private readonly string _value;

      public Guid Id { get; set; }

      public ItemWithConstructorBoundShadowProperty(string tenant)
      {
         _value = tenant ?? throw new ArgumentNullException(nameof(tenant));
      }

      public string GetTenant() => _value;
   }

   private sealed class CountingInterceptor : IMaterializationInterceptor
   {
      public int Count { get; private set; }

      public object CreatedInstance(MaterializationInterceptionData materializationData, object entity)
      {
         Count++;

         return entity;
      }
   }

   private sealed class ItemWithIndexer
   {
      public const string NAME = "Name";

      private readonly Dictionary<string, object?> _values = [];

      public Guid Id { get; set; }

      public object? this[string key]
      {
         get => _values.GetValueOrDefault(key);
         set => _values[key] = value;
      }
   }
}
