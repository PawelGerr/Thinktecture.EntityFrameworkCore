---
paths:
  - "src/**/EntityFrameworkCore/Infrastructure/**"
  - "src/**/EntityFrameworkCore/Query/**"
  - "src/**/EntityFrameworkCore/Migrations/**"
  - "src/**/Extensions/*DbContextOptionsBuilderExtensions.cs"
  - "src/**/Extensions/*DbFunctionsExtensions.cs"
  - "tests/**/EntityFrameworkCore/Infrastructure/**"
  - "tests/**/EntityFrameworkCore/Migrations/**"
  - "tests/**/*DbContextOptionsBuilder*Tests/**"
---

# Extension Architecture and Implementation Recipes

### Extension Architecture

**Four-tier extension hierarchy:**
```
DbContextOptionsExtensionBase (shared utilities)
  ├─ RelationalDbContextOptionsExtension (provider-agnostic)
  ├─ SqlServerDbContextOptionsExtension
  ├─ NpgsqlDbContextOptionsExtension
  ├─ MySqlDbContextOptionsExtension
  └─ SqliteDbContextOptionsExtension
```

Each has boolean feature flags with cascading dependencies (e.g., `AddBulkOperationSupport` auto-enables `AddCustomQueryableMethodTranslatingExpressionVisitorFactory`). Services registered conditionally in `ApplyServices()`.

**Component Decorator Pattern** — Non-destructively wraps EF Core's internal services via `RelationalDbContextComponentDecorator`:
- `IModelCustomizer` → `DefaultSchemaModelCustomizer<T>`
- `IModelCacheKeyFactory` → `DefaultSchemaRespectingModelCacheKeyFactory<T>`
- `IMigrationsAssembly` → `DefaultSchemaRespectingMigrationAssembly<T>`
- `IQueryContextFactory` → `ThinktectureRelationalQueryContextFactory<T>`

**Singleton Options Bridge** — `ISingletonOptions` bridges scoped `IDbContextOptionsExtension` config to singleton services.

### Query Translation Pipeline

```
LINQ → IQueryableMethodTranslatingExpressionVisitorFactory
  ├─ ThinktectureSqlServerQueryableMethodTranslatingExpressionVisitor
  ├─ ThinktectureNpgsqlQueryableMethodTranslatingExpressionVisitor
  └─ ThinktectureMySqlQueryableMethodTranslatingExpressionVisitor

EF.Functions.* → IMethodCallTranslatorPlugin
  ├─ RelationalMethodCallTranslatorPlugin → RelationalDbFunctionsTranslator
  ├─ NpgsqlMethodCallTranslatorPlugin → NpgsqlDbFunctionsTranslator
  └─ MySqlMethodCallTranslatorPlugin → MySqlDbFunctionsTranslator

EF.Functions.Bit* (GROUP BY) → IAggregateMethodCallTranslatorPlugin
  ├─ NpgsqlAggregateMethodCallTranslatorPlugin
  └─ MySqlAggregateMethodCallTranslatorPlugin → MySqlBitwiseAggregateMethodCallTranslator

SQL Generation → IQuerySqlGeneratorFactory
  ├─ ThinktectureSqlServerQuerySqlGeneratorFactory
  ├─ ThinktectureNpgsqlQuerySqlGeneratorFactory
  └─ ThinktectureMySqlQuerySqlGeneratorFactory

Parameter-based SQL processing → IRelationalParameterBasedSqlProcessorFactory
  └─ ThinktectureMySqlParameterBasedSqlProcessorFactory
```

### Implementation Recipes

Follow these steps when adding a new feature. Read the referenced template files for exact patterns.

**1. Feature Flag** — Add boolean flag to the provider's `DbContextOptionsExtension`. Use a simple auto-property for independent features. For flags that enable shared infrastructure, use a cascading computed getter that OR's dependent flags (e.g., `AddBulkOperationSupport || AddWindowFunctionsSupport`).
Template: `src/.../SqlServer/EntityFrameworkCore/Infrastructure/SqlServerDbContextOptionsExtension.cs`

**2. Extension Method** — Add user-facing method on the provider's `DbContextOptionsBuilder`. Use the private `AddOrUpdateExtension()` helper, which ensures `RelationalDbContextOptionsExtension` is added first via `TryAddExtension`, then applies a callback to set the flag.
Template: `src/.../SqlServer/Extensions/SqlServerDbContextOptionsBuilderExtensions.cs`

**3. ExtensionInfo** — Update the inner `ExtensionInfo` class in **all three methods** (forgetting any one causes silent bugs):

| Method | What to add | Bug if forgotten |
|--------|------------|------------------|
| `GetServiceProviderHashCode()` | `hashCode.Add(Extension.YourFlag)` | Flag changes ignored at runtime |
| `ShouldUseSameServiceProvider()` | `&& Extension.YourFlag == other.Extension.YourFlag` | Different configs share service provider |
| `PopulateDebugInfo()` | `debugInfo["Thinktecture:YourFlag"] = ...` | Missing from diagnostics |

**4. ApplyServices()** — Register services conditionally. Key helpers:
- `GetLifetime<TService>()` — resolves EF Core's expected `ServiceLifetime` for that service
- `AddWithCheck<TService, TImpl, TEFDefault>()` — replaces an EF Core service, validating the current registration matches the expected default
- `TryAddSingleton` + `AddSingleton` factory delegates for sharing one options instance across multiple interfaces

**5. ISingletonOptions Bridge** — If your flag affects a singleton service, add a property to the provider's `*Options : ISingletonOptions` class. Implement `Initialize()` (read flag once at startup) and `Validate()` (throw if flag changed between contexts).
Template: `src/.../Relational/EntityFrameworkCore/Infrastructure/RelationalDbContextOptionsExtensionOptions.cs`

**6. Implementation** — Choose the EF Core extension point:

| Feature Type | Extension Point | Template |
|-------------|----------------|----------|
| Custom LINQ method | `IQueryableMethodTranslatingExpressionVisitorFactory` | `src/.../SqlServer/.../Query/ThinktectureSqlServerQueryableMethodTranslatingExpressionVisitor.cs` |
| `EF.Functions.*` | `IMethodCallTranslatorPlugin` | `src/.../Relational/.../Query/ExpressionTranslators/RelationalMethodCallTranslatorPlugin.cs` |
| Custom SQL generation | `IQuerySqlGeneratorFactory` | `src/.../SqlServer/.../Query/ThinktectureSqlServerQuerySqlGenerator.cs` |
| Model conventions | `IConventionSetPlugin` | EF Core convention pipeline |
| Migration SQL | `IMigrationsSqlGenerator` | `src/.../SqlServer/.../Migrations/` |

Key patterns (read templates for full code):
- **Visitor**: Two constructors (normal + protected copy ctor), override `CreateSubqueryVisitor()` to return `new(this)`, override `VisitMethodCall()` chaining translators with `??` before `base`
- **Translator plugin**: Inject singleton options, conditionally add `IMethodCallTranslator` instances to `Translators` list based on feature flags

**7. Tests** — Add integration tests with SQL verification. See [Testing](#testing) for provider-specific templates.

**8. Docs** — Add/update pages in `docs/` and sidebar. See [Documentation Maintenance](#documentation-maintenance).

**9. Update the guidance** — Add the feature to the **Core Features** table and to the **Provider Feature Matrix** in `.claude/CLAUDE.md`, update every other affected section of that file, and update every affected rule file under `.claude/rules/`.

## Common Pitfalls

| Pitfall | Symptom | Fix |
|---------|---------|-----|
| Forgot `GetServiceProviderHashCode()` | Feature flag changes ignored at runtime | Add `hashCode.Add(Extension.YourFlag)` |
| Forgot `ShouldUseSameServiceProvider()` | Different configs share service provider | Add equality comparison for new flag |
| Forgot `PopulateDebugInfo()` | Missing from diagnostics (no runtime error) | Add `"Thinktecture:YourFlag"` debug entry |
| Missing `CreateSubqueryVisitor()` override | Custom visitor works for top-level queries but not subqueries | Override to return new instance using copy constructor |
| Cascading flag not wired | Flag set on extension but service never registered | Add flag to computed getter's OR chain |
| Missing `ISingletonOptions` validation | Changing flag between contexts silently ignored | Add Initialize/Validate pair in singleton options class |
