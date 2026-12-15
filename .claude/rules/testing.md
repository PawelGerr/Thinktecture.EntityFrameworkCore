---
paths:
  - "tests/**"
---

# Testing: Provider Templates, SQL Verification, Entities and Configuration

### Provider-Specific Test Templates

#### SQL Server

```csharp
[Collection("SqlServerTests")]
public class IntegrationTestsBase : SqlServerDbContextIntegrationTests<TestDbContext>
{
   protected IntegrationTestsBase(ITestOutputHelper testOutputHelper, SqlServerFixture sqlServerFixture)
      : this(sqlServerFixture.ConnectionString, testOutputHelper,
              ITestIsolationOptions.DeleteData(NonExistingTableFilter)) { }
}
```

- Inherits `SqlServerDbContextIntegrationTests<TestDbContext>` (in `EntityFrameworkCore/Testing/` of the same project)
- `ArrangeDbContext`, `ActDbContext`, `AssertDbContext` accessed via `TestCtxProvider` property
- `ExecutedCommands` accessed via `TestCtxProvider.ExecutedCommands`
- Per-test config: `ConfigureModel` and `Configure` properties set in builder's `InitializeContext()`
- Schema isolation: `OneTimeMigrationStrategy`, shared schema

**Template:** `tests/Thinktecture.EntityFrameworkCore.SqlServer.Tests/IntegrationTestsBase.cs`

#### PostgreSQL

```csharp
[Collection("NpgsqlTests")]
public class IntegrationTestsBase : IAsyncLifetime, IAsyncDisposable
{
   private TestDbContext? _arrangeDbContext;
   private TestDbContext? _actDbContext;
   private TestDbContext? _assertDbContext;

   protected TestDbContext ArrangeDbContext => _arrangeDbContext ??= CreateDbContext();
   protected TestDbContext ActDbContext => _actDbContext ??= CreateDbContext();
   protected TestDbContext AssertDbContext => _assertDbContext ??= CreateDbContext();

   protected IntegrationTestsBase(ITestOutputHelper testOutputHelper, NpgsqlFixture npgsqlFixture) { ... }
}
```

- Does **not** inherit a base testing class — implements `IAsyncLifetime, IAsyncDisposable` directly
- DbContexts are lazy via nullable backing fields with null-coalescing
- `ExecutedCommands` captured via `CommandCapturingInterceptor.Commands` (added to options with `.AddInterceptors()`)
- Per-test config: `ConfigureModel` and `Configure` properties set on `TestDbContext` during `CreateDbContext()`
- Schema isolation: per-test schema created in `InitializeAsync()`, tables truncated before each test
- `DisposeAsync()` disposes all three DbContexts

**Template:** `tests/Thinktecture.EntityFrameworkCore.PostgreSQL.Tests/IntegrationTestsBase.cs`

#### SQLite

```csharp
public abstract class IntegrationTestsBase : IAssemblyFixture<DbContextProviderFactoryFixture>
{
   protected IntegrationTestsBase(
      ITestOutputHelper testOutputHelper,
      DbContextProviderFactoryFixture providerFactoryFixture) { ... }
}
```

- Uses `IAssemblyFixture<DbContextProviderFactoryFixture>` for shared factory
- `ArrangeDbContext`, `ActDbContext`, `AssertDbContext` accessed via `TestCtxProvider` (from fixture)
- Per-test config: `ConfigureModel` set in builder's `InitializeContext()`
- No collection attribute (assembly fixture handles sharing)
- The bulk operation executor runs its commands directly on the `SqliteConnection`, so `ExecutedCommands` does not contain them. `BulkStatementCapture` (an `ILoggerProvider` in the root of the test project) collects the statements from the "Executed DbCommand" log messages of the executor and ignores the log messages of EF Core commands; a test class adds it with `LoggerFactory.AddProvider(_capture)` in its constructor (`BulkOperationOutputAsync`, `BulkOperationsWithoutOutput`).

**Template:** `tests/Thinktecture.EntityFrameworkCore.Sqlite.Tests/IntegrationTestsBase.cs`

#### MySQL

```csharp
[Collection(MySqlTestCollection.NAME)]
public sealed class MyTests : MySqlIntegrationTestsBase
{
   public MyTests(ITestOutputHelper testOutputHelper, MySqlContainerFixture fixture)
      : base(testOutputHelper, fixture)
   {
   }
}
```

- Inherits `MySqlIntegrationTestsBase` (implements `IAsyncLifetime, IAsyncDisposable`); the collection `MySqlTestCollection.NAME` (`"MySqlTests"`) shares one `MySqlContainerFixture` and disables parallelization.
- `ArrangeDbContext`, `ActDbContext`, `AssertDbContext` are lazy `MySqlTestDbContext` instances. `ExecutedCommands` comes from `CommandCapturingInterceptor.Commands`; it also contains the setup statements, so the query-based test classes pick a statement by its start (private helper `GetExecutedStatement("UPDATE ")`) instead of `ExecutedCommands.Last()`.
- Per-test config: `ConfigureModel`, `Configure` and `ConfigureMySql` (`Action<MySqlDbContextOptionsBuilder>`, e.g. `AddCollectionParameterSupport()`), set before the first context access. `UseBulkCopy = true` registers `AddBulkOperationSupport(useBulkCopy: true)` and adds `AllowLoadLocalInfile=true` to the connection string. The base contexts register `AddBulkOperationSupport()`, `AddWindowFunctionsSupport()` and `AddNestedTransactionSupport()`, and the logger writes to `ITestOutputHelper`.
- `MySqlTestDbContext.CreateOptionsBuilder()` ignores `CoreEventId.ManyServiceProvidersCreatedWarning`, because the tests create many option combinations. A test with `ConfigureModel` replaces `IModelCacheKeyFactory` with `CachePerContextModelCacheKeyFactory`.
- Isolation: `InitializeAsync()` runs `EnsureCreatedAsync()` and truncates every non-empty table of the database (`SET FOREIGN_KEY_CHECKS = 0`), which also resets AUTO_INCREMENT counters. `EnsureCreatedAsync` does nothing when the database already has tables, so drop the configured database after a model change (same limit as the PostgreSQL tests).

**Template:** `tests/Thinktecture.EntityFrameworkCore.MySql.Tests/EntityFrameworkCore/MySqlIntegrationTestsBase.cs`

### How to Access the SUT and Services in Tests

| Need | How |
|------|-----|
| Bulk operation executor | `ActDbContext.GetService<IBulkInsertExecutor>()` (or provider-specific type) |
| Temp table creator | `ActDbContext.GetService<ITempTableCreator>()` |
| Per-test model config | Set `ConfigureModel = modelBuilder => { ... };` **before** first DbContext access |
| Per-test options config | Set `Configure = optionsBuilder => { ... };` **before** first DbContext access |
| Capture executed SQL | SQL Server/SQLite: `TestCtxProvider.ExecutedCommands`; PostgreSQL/MySQL: `_commandCapturingInterceptor.Commands` |
| Verify SQL (post-exec) | `ExecutedCommands.Last().Should().Contain("expected SQL")` |
| Verify SQL (pre-exec) | `query.ToQueryString().Should().Contain("expected SQL")` |

### SQL Verification

```csharp
// Post-execution (via CollectExecutedCommands())
ExecutedCommands.Last().Should().Contain("WITH (NOLOCK)");

// Pre-execution
query.ToQueryString().Should().Contain("WITH (NOLOCK)");
```

### Custom Model Configuration

Override per-test: `ConfigureModel = modelBuilder => { ... };`

This must be set **before** the first access to `ArrangeDbContext`/`ActDbContext`/`AssertDbContext`. It is invoked inside `TestDbContext.OnModelCreating()` after standard entity configuration.

### Test Entities

Shared in `tests/Thinktecture.EntityFrameworkCore.TestHelpers/TestDatabaseContext/`: `TestEntity`, `TestEntityWithAutoIncrement`, `TestEntityWithRowVersion`, `TestEntityWithShadowProperties`, `TestEntityWithSqlDefaultValues`, `TestEntityWithComplexType`, `TestEntityWithNullableComplexTypes`, `TestEntityWithStructsInOptionalComplexType` (struct complex types inside an optional class; `StructColumns`/`QueryStructColumns` read the member columns with raw SQL), `KeylessTestEntity`, `TestEntityWithJsonColumns`, `OwnedEntity` and variants. Each has a static `Configure(ModelBuilder)` method. Each provider's test project has its own `TestDbContext`. The MySQL test project uses `MySqlTestDbContext` with the shared entities (`TestEntityWithRowVersion` is SQL Server only) and its own entities (`MySqlTestEntity`, `MySqlCompositeEntity`, `MySqlQuerySource`, `MySqlQueryTarget`, `MySqlTypedEntity`, `MySqlTemporalEntity`, `MySqlOwnerEntity`, `MySqlCollatedEntity`, `MySqlAutoIncrementEntity` and others); `ConfigureSharedEntities` configures the MySQL equivalent where a shared entity uses a provider-specific feature. The TPH hierarchies are in `TestDatabaseContext/Tph/` of TestHelpers: `Shape` (concrete base with a shadow string discriminator; `Circle`, `Rectangle` and `Square : Rectangle`; the column `Color` is shared by `Circle` and `Rectangle`; `Rectangle.Style` has a value converter; `UnmappedCircle` is an unmapped CLR subclass), `Document` (abstract base with the CLR `int` discriminator `Kind`; `Invoice`, `Report`; `UnmappedDocument` is an unmapped CLR subclass), `Vehicle` (abstract base with a shadow `int` discriminator and the owned type `Inline` on the base; `Car`, `Truck`) and `Parcel` (owned type `Inline` on the derived `HeavyParcel`; registered only through `ConfigureModel`, because it is the rejected case). `TphTestData` holds the ids and a mixed `Shape` list. BulkOperations.Tests and Relational.Tests do not reference TestHelpers, so their csproj files link the TPH files they need (`<Compile Include="..." Link="..." />`).

### Bulk Operation Output Tests

Bulk operation output tests: `MergeOutput` (SQL Server) and `BulkOperationOutputAsync` (PostgreSQL, SQLite, MySQL) in the executor test folders; `BulkOperationOutputTypesTests` (SQL Server, PostgreSQL, SQLite) in `EntityFrameworkCore/BulkOperations/`; the guards `BulkOperationsWithoutOutput` of the `Task<int>` overloads in the executor test folders of the four providers; `BulkOperationOutputContractTests`, `BulkOperationOutputMembersTests`, `BulkOperationOutputMapperTests`, `BulkOperationOutputRowNumberTests` and `BulkOperationOutputDelegateCacheTests` in BulkOperations.Tests. The tests of `RowNumber` are the `*position*` and `*RowNumber*` tests in `MergeOutput` and `BulkOperationOutputAsync`, and the test of `MySqlStagingOrderColumnTests` for an entity column with the name of the order column; each provider has `Should_return_the_position_of_the_input_entity_When_BulkInsertOrUpdate_is_used`, `Should_return_the_position_of_the_input_entity_When_BulkUpdate_is_used` and `Should_return_the_position_When_the_projection_passes_the_row_to_a_method`. `MergeOutput.ConfigureTrigger<TEntity>()` declares a trigger in the model only and assigns `ConfigureModel`, so a test that needs more model configuration writes its own `ConfigureModel`.

### Connection Configuration

- SQL Server: `appsettings.json` with `UseSqlServerContainer` + `ConnectionStrings:default`
- PostgreSQL: `appsettings.json` with `UsePostgreSqlContainer` + `ConnectionStrings:default`
- MySQL: `appsettings.json` with `UseMySqlContainer` (default `true`: Testcontainers `mysql:8.4` with `--local-infile=1`; the EF server version is `MySqlContainerFixture.ServerVersion`) + `ConnectionStrings:default` (a dedicated database; the default value uses `root` and `AllowLoadLocalInfile=true`). Environment variables override both (`UseMySqlContainer=false`, `ConnectionStrings__default=...`). A configured server needs `local_infile=ON`, because the bulk copy tests use `LOAD DATA LOCAL INFILE`.
- SQL Server uses `OneTimeMigrationStrategy`; PostgreSQL uses `EnsureCreatedAsync` with schema isolation; MySQL uses `EnsureCreatedAsync` in one database and truncates the non-empty tables before each test

### Test Utilities

- `expectedSql.WithEnvironmentLineBreaks()` — cross-platform multiline string normalization
- Global usings in test projects: `AwesomeAssertions`, `NSubstitute`, `Xunit`, `Xunit.Abstractions`

## Common Pitfalls

| Pitfall | Symptom | Fix |
|---------|---------|-----|
| `ConfigureModel` set too late | Per-test model config ignored | Set `ConfigureModel` before first DbContext access |
