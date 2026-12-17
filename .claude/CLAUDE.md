# CLAUDE.md

This file contains the guidance that applies to every task in this repository. The guidance for one area is in the rule files under `.claude/rules/`, which the section [Rule Files](#rule-files) lists.

## Rule Files

Claude Code loads this file in every session. It loads a rule file under `.claude/rules/` only when it reads, writes or edits a file that matches the `paths` globs in the frontmatter of the rule file, or when it prints one matching file with Bash `cat` or `head`. After a compaction of the conversation, a rule file is loaded again only with the next such access to a matching file.

- Before you plan, change or review code of an area, read its rule files with the Read tool, because serena, the Grep tool and `git diff` do not load them. Read them again after a compaction of the conversation.
- Name the rule files in the prompt of every subagent that works in an area.
- A reference to a section that is missing in the file that you read, for example "Bulk Operation Details", "MySQL specifics" or "Agent Skill", means the rule files that the table lists for that section. The column "Sections" names the topic of each file.
- Each rule file contains the rows of "Common Pitfalls" that belong to its area.
- Every rule file has a `paths` frontmatter, because Claude Code loads a rule file without `paths` at the start of every session. The `paths` globs define the area of a rule file. The column "Area" is a summary.
- Size budget: this file has at most 30,000 characters, and each rule file has at most 30,000 characters, measured with `wc -m`. When a rule file grows beyond the budget, split it by topic and add the new file to the table. When this file grows beyond the budget, move the guidance for one area into a rule file. Reason: Claude Code warns when the instruction files that it loads at the start exceed its limit, and it cuts a rule file that exceeds its limit for one file.

| Rule file | Sections | Area |
|-----------|----------|------|
| `bulk-core.md` | "Bulk Operation Details": return values, statement execution, `TableNameProvider`, temp table collation | Bulk operations, temp tables, collection parameters and entity data readers of all packages, and their tests |
| `bulk-complex-types.md` | "Bulk Operation Details": complex types, nullable complex properties | Bulk operations, temp tables and entity data readers of all packages, and their tests |
| `bulk-tph.md` | "Bulk Operation Details": table-per-hierarchy (TPH) | Bulk operations, temp tables and entity data readers of all packages, and their tests |
| `bulk-from-query.md` | "Bulk Operation Details": query-based bulk update, query-based bulk insert, value expression evaluation, source entity type resolution | Query-based bulk operations of all packages, and their tests |
| `bulk-output.md` | "Bulk Operation Details": output of bulk update and upsert (projection, `RowNumber`, materialization, SQLite, limits) | Bulk operations and temp tables of all packages, and their tests |
| `mysql-bulk.md` | "MySQL specifics": package and registration, insert paths, XA and owned types, truncate, schema | MySQL package and its tests |
| `mysql-update-upsert.md` | "MySQL specifics": staging, bulk update, upsert and their output | MySQL package and its tests |
| `mysql-query-temp-tables.md` | "MySQL specifics": query-based bulk update, date and time literals, nested transactions, temp tables, collection parameters, window functions, bitwise aggregates, features that are not available or not tested | MySQL package and its tests, `Storage/` of the Relational package |
| `postgresql.md` | "PostgreSQL `max`/`min` over `uuid`", "PostgreSQL bitwise aggregates", the PostgreSQL bullets of "Bulk Operation Details", also the output of bulk update and upsert | PostgreSQL package and its tests |
| `sqlserver.md` | "Bulk Operation Details": SQL Server `MERGE` (bulk update and upsert) and its output | SQL Server package and its tests |
| `extension-architecture.md` | "Extension Architecture", "Query Translation Pipeline", "Implementation Recipes" | `Infrastructure/`, `Query/` and `Migrations/` of all packages, the `*DbContextOptionsBuilderExtensions` and `*DbFunctionsExtensions` classes, and their tests |
| `testing.md` | "Provider-Specific Test Templates", "How to Access the SUT and Services in Tests", "SQL Verification", "Custom Model Configuration", "Test Entities", "Bulk Operation Output Tests", "Connection Configuration", "Test Utilities" | `tests/**` |
| `docs-maintenance.md` | "Docs Structure", "Agent Skill" | `docs/**`, `agent-skills/**`, `skills/**` |

## Workflow

### Alignment Before Action
- For non-trivial tasks, do not jump straight into implementation. First summarize:
  (1) your understanding of the problem, (2) the proposed approach, (3) key trade-offs or risks.
  Keep this short (a few sentences, not an essay). Wait for confirmation before proceeding.
- **Act autonomously on clear bugs**: When the bug has a clear reproduction (failing test, error
  log, stack trace), go fix it — don't ask the user to guide each step. Still follow: write a
  failing test first, then fix, then validate. The alignment rule above still applies for ambiguous
  bugs where the root cause or intended behavior is unclear.
- When the user requests a different approach after seeing an implementation:
  briefly compare the old and new approaches — state the concrete pros and cons of each.
  If the new approach has significant drawbacks compared to the previous one, say so clearly before implementing.
  The user can still choose the new approach, but the decision should be informed.

### Context Management
- Offload codebase exploration and research to subagents (Explore/Plan types). The main context
  should contain decisions and results, not the search process.
- For multi-step implementations (e.g., feature + tests + adjustments), use subagents for isolated
  subtasks when the main context is already large. Prefer splitting into: (1) implement the feature,
  (2) write/adjust tests, (3) fix issues found in review.
- When the user requests adjustments or additional tests after an implementation, assess whether
  the main context has grown large. If so, delegate the follow-up work to a subagent with a clear
  description of what was implemented and what needs to change.

### Concurrency Awareness
This codebase has concurrency concerns in bulk operations, temp table management, and test
isolation. When modifying code in these areas:
- Identify shared mutable state and how it is protected (e.g., temp table suffix leasing,
  connection/transaction lifecycle in context factories).
- Consider whether new code respects existing isolation boundaries (e.g., the SQL Server test
  collection that runs without parallelization, `DbContext` single-thread usage).
- When adding async code, consider: cancellation propagation, `IAsyncDisposable` cleanup ordering,
  and whether operations need to be atomic within a transaction scope.
- Remember that `DbContext` is not thread-safe — never share instances across threads.

### Self-Review Before Completion
Before presenting work as complete:
- Re-read the final state of all changed files (not from memory — actually re-read them).
- Check for: unused variables, missing null checks, inconsistent naming, unhandled edge cases.
- Simplicity check: for each new variable, ask whether it's necessary — does it name a complex
  expression, get reused, or aid debugging? If it only holds a value used once immediately, inline it.
  Apply the same scrutiny to wrapper methods, intermediate collections, and extra parameters.
- Verify the changes compile (`dotnet build -c Release`).
- Run affected tests (`dotnet test -c Release --no-build`, or a specific test project).
- For query translation changes: verify the generated SQL matches expectations using
  `CollectExecutedCommands()`.
- Final gut-check: "Would a staff engineer approve this?" — if anything feels over-engineered,
  unnecessarily clever, or under-justified, simplify before presenting.

### Planning
- Enter plan mode for tasks that touch 3+ files or require architectural decisions.
- If an approach hits a wall (repeated failures, wrong assumptions), stop and re-plan rather than
  pushing through. Do this immediately — do not attempt further fixes on a broken approach.
  Re-planning means stepping back to reassess the strategy, not retrying the same idea with tweaks.

### Branches
- `master` targets the newest EF Core version. A release branch `releases/<version>.x` (for example `releases/10.0.x`) targets an older EF Core version.
- A fix for a defect that exists on a release branch and on `master` is committed on the release branch first. Then the release branch is merged into `master`, and the merge commit contains the adaptations for `master`. Do not cherry-pick the fix, because every fix commit must exist only once in the history.
- A correction of a fix that is not pushed yet is amended into the fix commit on the release branch, and the merge into `master` is made again from the previous `master` commit. Do not add a correction commit and a second merge, so that the history has one fix commit and one merge.
- `releases/10.0.x` and older release branches keep all guidance in the single file `.claude/CLAUDE.md`. `master` splits the guidance into this file and the rule files under `.claude/rules/`. When a release branch is merged into `master`, resolve a conflict in `.claude/CLAUDE.md` with the version of `master`. Then list the changes of the release branch with `git diff <merge base> <release branch> -- .claude/CLAUDE.md`, and apply each changed line to the file on `master` that owns it, which is this file or a rule file. The merge commit contains this adaptation.

### After Corrections
- When the user corrects a mistake that reflects a pattern or a convention of the project, update the guidance. A correction that concerns one area goes into the rule file under `.claude/rules/` that owns the topic. Only a rule that applies to the whole project goes into this file.
- A correction must become a **concrete rule in the relevant section**, not a vague lesson. For example, a correction about a missing `CancellationToken` goes into rule 1 of "Critical Rules", and a correction about the MySQL staging table goes into `.claude/rules/mysql-update-upsert.md`. Do not append a generic note at another place.

## Quick Reference

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release --no-build
dotnet test tests/Thinktecture.EntityFrameworkCore.SqlServer.Tests/ -c Release   # single project
```

| Aspect | Value |
|--------|-------|
| Target framework | `net11.0` |
| Language | C# 15.0, nullable enabled, implicit usings |
| EF Core | 11.0.0 (`Microsoft.EntityFrameworkCore.*`) |
| PostgreSQL | Npgsql.EntityFrameworkCore.PostgreSQL 11.0.0 |
| MySQL | Microting.EntityFrameworkCore.MySql 11.0.0 (MySqlConnector); tests use MySQL 8.4, MariaDB is not tested |
| Testing | xUnit 2.9.3 + AwesomeAssertions 9.6.0 + NSubstitute 6.2.0 |
| Logging | Serilog.Extensions.Logging 10.0.0 + Serilog.Sinks.XUnit 3.0.19 |
| SQL Server tests | Testcontainers.MsSql 4.16.0 (Docker) or configured connection string |
| PostgreSQL tests | Testcontainers.PostgreSql 4.16.0 (Docker) or configured connection string |
| MySQL tests | Testcontainers.MySql 4.16.0 (Docker, image `mysql:8.4` with `--local-infile=1`) or configured connection string |
| Root namespace | `Thinktecture` (set in Directory.Build.props) |
| Package versions | Centralized in `Directory.Packages.props` (no versions in `.csproj`) |

### MCP Servers

| Server | Points To | When To Use |
|--------|-----------|-------------|
| `serena` | This project (Thinktecture.EntityFrameworkCore) | All code exploration and editing in this repo |
| `serena-efcore` | Microsoft.EntityFrameworkCore source code | Looking into EF Core's internal implementation (e.g., understanding base classes, extension points, service registration patterns) |

### Project Layout

```
src/                                    # Runtime packages (7 projects)
  Thinktecture.EntityFrameworkCore.Relational/          # Foundation layer
  Thinktecture.EntityFrameworkCore.BulkOperations/      # Provider-agnostic bulk ops
  Thinktecture.EntityFrameworkCore.SqlServer/            # SQL Server implementation
  Thinktecture.EntityFrameworkCore.PostgreSQL/           # PostgreSQL implementation (Npgsql)
  Thinktecture.EntityFrameworkCore.MySql/                # MySQL implementation (Microting; MariaDB is not tested)
  Thinktecture.EntityFrameworkCore.Sqlite.Core/          # SQLite foundation
  Thinktecture.EntityFrameworkCore.Sqlite/               # SQLite full package
tests/                                  # Test projects (6 projects, mirror src/) and shared test projects (3 projects, not packed)
  Thinktecture.EntityFrameworkCore.TestHelpers/          # Shared test entities & DbContext
  Thinktecture.EntityFrameworkCore.Testing/              # Shared integration test infrastructure
  Thinktecture.EntityFrameworkCore.Sqlite.Testing/       # SQLite integration test infrastructure
samples/                                # Sample apps and benchmarks
agent-skills/                           # Git submodule PawelGerr/agent-skills; this repo owns only skills/thinktecture-entityframeworkcore/
skills/thinktecture-entityframeworkcore/SKILL.md   # Redirect stub for old `npx skills add PawelGerr/Thinktecture.EntityFrameworkCore` installs; keep it, add nothing else
docs/                                   # Git submodule: GitHub wiki
```

### Internal Provider Project Structure

Each provider project follows this directory layout:

```
EntityFrameworkCore/
  BulkOperations/              # Provider-specific bulk op implementations
  Infrastructure/              # DbContextOptionsExtension, ExtensionInfo, SingletonOptions
  Migrations/                  # Migration SQL generators
  Parameters/                  # Collection parameter implementations
  Query/                       # Query translation visitors, SQL generators
    ExpressionTranslators/     # IMethodCallTranslatorPlugin implementations
  TempTables/                  # Temp table creators and references
Extensions/                    # Public extension methods (Thinktecture namespace)
```

The Relational foundation adds: `Data/` (entity data readers), `Internal/` (annotations), `Storage/` (nested transactions), `Linq/Expressions/` (expression utilities).

### Package Dependency Graph

```
Relational (foundation)
  └─ BulkOperations (abstractions)
       ├─ SqlServer (SQL Server impl)
       ├─ PostgreSQL (PostgreSQL/Npgsql impl)
       ├─ MySql (MySQL/Microting impl)
       └─ Sqlite.Core → Sqlite
tests/: Testing (shared test infrastructure) ← Sqlite.Testing, SqlServer.Tests (not packed)
```

### Key Configuration Files

| File | Purpose |
|------|---------|
| `Thinktecture.EntityFrameworkCore.slnx` | Solution file (19 projects) |
| `Directory.Build.props` | Root MSBuild props (version, TFM, lang version) |
| `Directory.Packages.props` | Centralized NuGet versions |
| `src/Directory.Build.props` | Symbol packages and package assets (Source Link is part of the .NET SDK) |
| `tests/Directory.Build.props` | `IsPackable=false`, test dependencies, warning suppressions, global usings; non-test projects in `tests/` set `IsTestProject=false` |
| `global.json` | .NET SDK 11.0.100, rollForward: latestMajor |
| `context7.json` | Not maintained. The maintainer configures Context7 in the Context7 web GUI. Do not edit this file; report every needed Context7 change (rules, excluded folders or files) to the maintainer instead. |

## Critical Rules

1. **Always async with CancellationToken** — Every I/O method: `CancellationToken cancellationToken = default` as last param; pass through to all awaited calls
2. **Server-evaluable queries** — Never force client evaluation; keep operations in `IQueryable<T>`
3. **No raw SQL concatenation** — Use `FromSql` or parameterized helpers
4. **Internal by default** — Only `public` when needed across package boundaries; use `sealed` on non-inheritable classes
5. **Null checks** — `ArgumentNullException.ThrowIfNull()` for parameters (preferred); `?? throw new ArgumentNullException(nameof(...))` for constructor assignments
6. **XML documentation** — All public APIs must have XML docs with `<summary>`, `<param>`, `<typeparam>`, `<returns>`, `<exception>` as applicable
7. **No version numbers in PackageReference** — Versions centralized in `Directory.Packages.props`
8. **File-scoped namespaces** — All files use `namespace Thinktecture...;` syntax
9. **Keep documentation in sync** — After every substantial change, update the guidance (this file and the rule files under `.claude/rules/` that own the topic), the user-facing `docs/` folder and the agent skill in `agent-skills/` (see [Documentation Maintenance](#documentation-maintenance))

## Code Style

### Namespaces

- **Public extension methods** go in root `Thinktecture` namespace with `// ReSharper disable once CheckNamespace`
- **Internal types** use full feature-specific namespace (e.g., `Thinktecture.EntityFrameworkCore.BulkOperations`)
- `Microsoft.EntityFrameworkCore` is globally imported via Directory.Build.props

### Visibility

- `public` — Interfaces (API contracts), extension method classes, option types, enums, exceptions
- `internal sealed` — Implementation classes, factories, translators, visitors
- No `InternalsVisibleTo` between projects

### Naming & Types

- Extension method classes: `{Feature}{Target}Extensions` (static class, in `Thinktecture` namespace)
- Options: strongly-typed sealed classes implementing feature-specific interfaces (e.g., `SqlServerBulkInsertOptions : IBulkInsertOptions`)
- Records for simple data-transfer types; readonly structs for value types with custom equality
- Stateless implementations use singleton instance pattern: `public static readonly IFoo Instance = new Foo();` with private ctor

### C# 14 `field` Keyword

Prefer the C# 14 `field` keyword over explicit backing fields for lazy initialization and null-coalescing patterns:

```csharp
private NpgsqlBulkOperationExecutor SUT => field ??= ActDbContext.GetService<NpgsqlBulkOperationExecutor>();
```


### Error Handling

- `ArgumentNullException` (null params), `ArgumentException` (invalid values), `InvalidOperationException` (invalid state), `NotSupportedException`
- Custom exceptions use `[CallerArgumentExpression]` where appropriate

### Null-Forgiving Operator

- The null-forgiving operator `!` is the last resort. Use it only when an invariant holds that the compiler cannot see and no other form expresses it.
- Prefer, in this order: a `required` member instead of `= null!`, a non-nullable type or a pattern match, and `?? throw new InvalidOperationException(...)` with a message that names the broken assumption.
- Every remaining `!` in `src/` has a comment that names the invariant. Tests may use `!` for values that the test arranged itself.

### Abstractions in Internal Code

- Internal code paths receive the abstraction object (for example `IBulkOperationTableNameProvider`), never raw configuration values such as a table name and a schema. Overloads that take raw values exist only as public helpers that build the abstraction (for example `IBulkOperationTableNameProvider.ForRootEntity(tableName, schema)`).
- Use BCL types (for example `Array.Empty<T>()` or `ReadOnlyDictionary<TKey, TValue>.Empty`) instead of custom private static instances such as a shared empty dictionary.

### EF Core Internal API

- Use the public EF Core API first.
- Internal EF Core API (warning `EF1001`, "pubternal" types and members) is legitimate when the public API cannot do the job, or when the public API causes larger or different problems, for example a derived table in the generated SQL or a second translation path. Suppress the warning at the usage with `[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]`.

### DI Registration

- Feature registration via `DbContextOptionsBuilder` extension methods (`AddBulkOperationSupport()`, etc.)
- Internal DI: `AddXxx` naming, match EF Core's expected `ServiceLifetime` via `GetLifetime<TService>()`

### Expression-Bodied Members

- Use for simple one-liner properties/methods; prefer full bodies for anything non-trivial

### Suppressions

- **Global**: `CA1303`, `MSB3884`
- **Tests only**: `CA1062`, `EF1002`, `xUnit1041`, `CS1591`, `CA2000`

## Architecture

### Core Features

| Feature | Key Types | Notes |
|---------|-----------|-------|
| **Bulk Operations** | `IBulkInsertExecutor`, `IBulkUpdateExecutor`, `IBulkInsertOrUpdateExecutor` | SQL Server: `SqlBulkCopy`/MERGE; PostgreSQL: COPY protocol/INSERT ON CONFLICT; MySQL: prepared multi-row INSERT or `MySqlBulkCopy`, update and upsert through a staging temp table (`UPDATE ... JOIN`, `DELETE`, `INSERT ... SELECT`); SQLite: batched INSERT/UPDATE |
| **Bulk Operation Output** | `BulkOperationOutput<T>`, `SqlServerMergeOutput<T>`, `SqlServerMergeAction`, `SqlServerBulkOperationsDbContextExtensions`, `IBulkUpdateExecutor`, `IBulkInsertOrUpdateExecutor`, `BulkOperationOutputMapper<T>` | Entity-based `BulkUpdateAsync` and `BulkInsertOrUpdateAsync` with a projection `output` (`Expression<Func<BulkOperationOutput<T>, TResult>>`) return `Task<List<TResult>>` with one result per affected row; all four providers. `RowNumber` is the zero-based position of the input entity. SQL Server uses `OUTPUT`, PostgreSQL and SQLite use `RETURNING`, MySQL uses a `SELECT` after each write. See `bulk-output.md`, `sqlserver.md`, `postgresql.md` and `mysql-update-upsert.md` |
| **Bulk Update from Query** | `SqlServerBulkOperationsDbSetExtensions.BulkUpdateAsync`, `NpgsqlBulkOperationsDbSetExtensions.BulkUpdateAsync`, `MySqlBulkOperationsDbSetExtensions.BulkUpdateAsync`, `SqliteBulkOperationsDbSetExtensions.BulkUpdateAsync`, `SetPropertyBuilder<TTarget, TSource>` | All four providers; SQL Server: `UPDATE t SET ... FROM target INNER JOIN (subquery) AS s ON ...`; PostgreSQL/SQLite: `UPDATE target AS t SET ... FROM (subquery) AS s WHERE ...`; MySQL: `UPDATE target AS t INNER JOIN <source> AS s ON ... SET ... [WHERE filter]`; fluent `Set` builder; accepts `IQueryable<TSource>` as source; optional `filter` parameter (`Expression<Func<TTarget, TSource, bool>>`) restricts which rows are updated (can reference both target and source properties) |
| **Bulk Insert from Query** | `SqlServerBulkOperationsDbSetExtensions.BulkInsertAsync`, `NpgsqlBulkOperationsDbSetExtensions.BulkInsertAsync`, `MySqlBulkOperationsDbSetExtensions.BulkInsertAsync`, `SqliteBulkOperationsDbSetExtensions.BulkInsertAsync`, `InsertPropertyBuilder<TTarget, TSource>` | All four providers; generates `INSERT INTO target (cols) SELECT s.cols FROM (subquery) AS s`; fluent `Map` builder; accepts `IQueryable<TSource>` as source |
| **Temp Tables** | `ITempTableCreator`, `ITempTableReference`, `ITempTableQuery<T>`, `CreateTempTableAsync`, `BulkInsertIntoTempTableAsync`, `BulkInsertValuesIntoTempTableAsync` | Two workflows: all-in-one (create+insert via `BulkInsertIntoTempTableAsync`) or two-step (`CreateTempTableAsync` for empty table + insert later); auto-cleanup via `IAsyncDisposable`; name conflict prevention via `TempTableSuffixLeasing`; `BulkInsertValuesIntoTempTableAsync<TColumn1>` reads the values through `ValueDataReader`, which applies `GetValueConverter() ?? GetTypeMapping().Converter` to non-null values, the same rule as `PropertyGetterCache` |
| **TPH entities** | `BulkOperationHierarchy`, `HierarchyEntityDataReader<T>`, `IEntityDataReaderFactory.Create<T>(ctx, entityType, ...)` | Entity-based `BulkInsertAsync`, `BulkUpdateAsync`, `BulkInsertOrUpdateAsync`, `BulkInsertIntoTempTableAsync` and `CreateTempTableAsync` write a collection of base and derived types of a table-per-hierarchy (TPH) mapping in one call; see the TPH bullet in [Bulk Operation Details](#bulk-operation-details); user docs: `docs/Entity-Inheritance-(TPH).md` |
| **Window Functions** | `EF.Functions.RowNumber()`, `.NTile()`, `.Average()`, etc. | Fluent `PartitionBy()`/`OrderBy()`; all four providers. `NTile` is per-provider (SQL Server requires ORDER BY and returns `long`/bigint; PG/MySQL/SQLite return `int` and ORDER BY is optional) and lives in `{Provider}DbFunctionsExtensions`. |
| **Bitwise Aggregates** | `EF.Functions.BitOr`, `.BitAnd`, `.BitXor` | PostgreSQL (native `bit_or`/`bit_and`/`bit_xor`, no cast) and MySQL (`BIT_OR`/`BIT_AND`/`BIT_XOR` cast back to the type of the input, NULL for an empty group); GROUP BY aggregate over integer/`[Flags]`-enum columns |
| **Table Hints** | `query.WithTableHints(SqlServerTableHint.NoLock)` | SQL Server only |
| **Nested Transactions** | `NestedRelationalTransactionManager` | Root = real transaction; children = logical |
| **Collection Parameters** | `ScalarCollectionParameter<T>`, `JsonCollectionParameter`, `NpgsqlJsonCollectionParameter` | Provider-specific factories (MySQL: `MySqlCollectionParameterFactory` with `JSON_TABLE`) |
| **Tenant Databases** | `ITenantDatabaseProvider` | Per-tenant DB names; cache-key aware |

### Provider Feature Matrix

| Feature | SQL Server | PostgreSQL | MySQL | SQLite |
|---------|:---:|:---:|:---:|:---:|
| Bulk Insert | Y | Y | Y | Y |
| Bulk Update | Y | Y | Y | Y |
| Bulk Insert-or-Update (Upsert) | Y | Y | Y | Y |
| Return the affected rows of bulk update and upsert | Y | Y | Y (not for an upsert whose key column is store-generated or not inserted) | Y |
| Input position (`RowNumber`) of the returned rows | Y | Y (not for an upsert with a key column that is not inserted or with a nullable key property) | Y (not for an upsert with a nullable key property) | Y |
| Temp Tables | Y | Y | Y | Y |
| TPH entities in entity-based bulk operations and temp tables | Y | Y | Y | Y |
| Window Functions | Y | Y | Y | Y |
| Bitwise Aggregates (`bit_or`/`bit_and`/`bit_xor`) | - | Y | Y | - |
| Collection Parameters | Y | Y | Y | - |
| Nested Transactions | Y | Y | Y | Y |
| Tenant Database Support | Y | - | - | - |
| Table Hints | Y | - | - | - |
| Bulk Update from Query | Y | Y | Y | Y |
| Bulk Insert from Query | Y | Y | Y | Y |
| Truncate Table (dedicated) | Y | Y | Y | Y |
| Migrations `IfExists`/`IfNotExists` | Y | Y | - | - |

An analysis, a review or an answer that compares the behavior or the support of the providers covers all four providers of this matrix: SQL Server, PostgreSQL, MySQL and SQLite. A provider that does not support a feature gets an explicit statement and the reason.

## Common Pitfalls

| Pitfall | Symptom | Fix |
|---------|---------|-----|
| `ExecuteSqlRawAsync(sql, cancellationToken)` for SQL text that the library builds | `FormatException` "Input string was not in a correct format" for a brace in a default value or an identifier; `{{` is sent as `{` without an error | `BulkOperationsSqlExecutor.ExecuteNonQueryAsync(ctx.Database, sql, cancellationToken)` (`Thinktecture.Internal`) |

## Testing

The provider test templates, the test entities, the connection configuration, the test utilities and the other test sections that the table lists are in `.claude/rules/testing.md`.

### Test Projects

| Test Project | Tests For | Database |
|-------------|-----------|----------|
| `Relational.Tests` | Relational package | SQLite (in-memory) |
| `BulkOperations.Tests` | Bulk ops abstractions | SQLite (in-memory) |
| `SqlServer.Tests` | SQL Server features | SQL Server (Testcontainers or configured) |
| `PostgreSQL.Tests` | PostgreSQL features | PostgreSQL (Testcontainers or configured) |
| `MySql.Tests` | MySQL features | MySQL 8.4 (Testcontainers or configured) |
| `Sqlite.Tests` | SQLite features | SQLite (in-memory) |
| `TestHelpers` | Shared entities & DbContext (not a test project) | N/A |

### Naming & Structure

- Test methods: `Should_DoSomething` or `Should_DoSomething_When_Condition`
- `[Fact]` for single cases, `[Theory]` + `[InlineData]` for parameterized
- A test that awaits a call returns `async Task`. A test without I/O and without `await` may return `void`.
- A new provider test suite mirrors the directory structure, the test isolation and the feature coverage of the mature provider suites. Behavior that is explicitly provider-specific is not copied.

### AAA Pattern with Three DbContexts

All integration tests use `ArrangeDbContext` (setup), `ActDbContext` (execute), `AssertDbContext` (verify) — same database, independent change trackers, provided by `TestCtxProvider`.
The PostgreSQL and MySQL tests provide the three contexts through their base classes (`IntegrationTestsBase`, `MySqlIntegrationTestsBase`) and capture the executed SQL with `CommandCapturingInterceptor`.

## Documentation Maintenance

After substantial changes (new features, API changes, new entities/options, changed behavior, new provider support, architectural changes), update:

1. **This file and the rule files (`.claude/CLAUDE.md`, `.claude/rules/*.md`)** — Keep tables, rules, and patterns accurate in the file that owns the topic
2. **User-facing docs (`docs/` folder)** — Update existing docs for API changes; add new docs for new features; add PostgreSQL examples where applicable (docs predate PostgreSQL provider); update `docs/_Sidebar.md` for new pages
3. **Agent skill (`agent-skills/` submodule)** — Update the `references/*.md` page that mirrors each changed `docs/` page, and check `SKILL.md` (see [Agent Skill](#agent-skill))

**Skip** for: purely internal refactoring, trivial fixes, test-only changes without infrastructure changes.

## CI/CD

- GitHub Actions on every push (`.github/workflows/main.yml`)
- Build/test on Ubuntu with `dotnet build -c Release` / `dotnet test -c Release --no-build`
- SQL Server: `UseSqlServerContainer=true`; PostgreSQL: `UsePostgreSqlContainer=true`; MySQL: `UseMySqlContainer=true` (the default of `appsettings.json`)
- NuGet published to nuget.org on git tags
- Test results: `test-results/<TargetFramework>/` as TRX files
