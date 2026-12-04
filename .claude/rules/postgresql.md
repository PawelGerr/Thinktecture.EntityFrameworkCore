---
paths:
  - "src/Thinktecture.EntityFrameworkCore.PostgreSQL/**"
  - "tests/Thinktecture.EntityFrameworkCore.PostgreSQL.Tests/**"
---

# PostgreSQL

### PostgreSQL `max`/`min` over `uuid`

PostgreSQL has no native `max(uuid)`/`min(uuid)` aggregate (`max`/`min` over a `Guid`-mapped
`uuid` column translates but fails at execution: `function max(uuid) does not exist`). The Npgsql
provider auto-rewrites these to `max(col::text)::uuid` / `min(col::text)::uuid` (text ordering of
canonical uuid strings matches uuid byte ordering, so results are identical). **Always-on** (no
feature flag) via `NpgsqlAggregateMethodCallTranslatorPlugin` →
`NpgsqlUuidAggregateMethodCallTranslator` (`IAggregateMethodCallTranslator`), registered
unconditionally in `NpgsqlDbContextOptionsExtension.ApplyServices`. Triggers only when the
operand's `TypeMapping.StoreType == "uuid"` (covers `Guid` and `Guid?`; a `Guid`→`text`
value-converter column is left untouched); returns `null` on every other path so EF falls through
to the built-in translator. SQL Server (`uniqueidentifier`) and SQLite (Guid as text/blob) already
support `max`/`min` and are not touched.

The **windowed** `EF.Functions.Max`/`Min` over a `uuid` column (window functions feature) gets the
same treatment: `NpgsqlDbFunctionsTranslator.CreateWindowFunctionExpression` rewrites it to
`(max(col::text) OVER (...))::uuid` when `aggregateFunction is "MAX" or "MIN"` and the operand's
`TypeMapping.StoreType == "uuid"`. Only `MAX`/`MIN` are rewritten (`SUM`/`AVG` over a uuid have no
meaning and are left untouched). Without this, the windowed path emitted bare `max(uuid) OVER (...)`
and failed at runtime with the same `function max(uuid) does not exist` error as the aggregate path.

### PostgreSQL bitwise aggregates (`bit_or`/`bit_and`/`bit_xor`)

`EF.Functions.BitOr` / `BitAnd` / `BitXor` (in `NpgsqlAggregateDbFunctionsExtensions`, root
`Thinktecture` namespace) translate to PostgreSQL's native `bit_or`/`bit_and`/`bit_xor` GROUP BY
aggregates. Usage: `GroupBy(...).Select(g => EF.Functions.BitOr(g.Select(e => e.Col)))`. Generic
`BitOr<T>(IEnumerable<T>)` returning `T` — supports `short`/`int`/`long`, their nullable forms, and
`[Flags]` enums (backed by an integer type). **Always-on** (no feature flag) via
`NpgsqlBitwiseAggregateMethodCallTranslator` (`IAggregateMethodCallTranslator`), added to
`NpgsqlAggregateMethodCallTranslatorPlugin.Translators` alongside the uuid translator. Detection:
`method.DeclaringType == typeof(NpgsqlAggregateDbFunctionsExtensions)` then `switch(method.Name)`.
**No cast** — the aggregate reuses the group element selector's own `TypeMapping` and CLR return
type, so enums/ints round-trip (PostgreSQL `bit_*` returns the input type). Built with
`nullable: true` because `bit_*` returns `NULL` when every value in the group is `NULL` (nulls are
otherwise ignored). GROUP BY form only — no window/`OVER` form. `bit_xor` requires PostgreSQL 14+.

### Bulk Operation Details

- PostgreSQL resolves `NpgsqlDbType` per column via `INpgsqlTypeMapping` for correct type handling (e.g., `jsonb`/`json` from `string`)
- PostgreSQL temp table collation: strings with `.` split into schema+name by default; set `SplitCollationComponents = false` to escape as single identifier
