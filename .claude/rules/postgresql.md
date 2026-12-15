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
- **Bulk operation output (PostgreSQL)**: `RETURNING d.<cols>` on the bulk update (qualified, because the temp table has the same column names) and `RETURNING <cols>` on the upsert. `ON CONFLICT DO NOTHING` (`ConflictDoNothing`, or no column left to update) returns only the inserted rows (tests `Should_return_only_the_inserted_rows_When_no_column_is_left_to_update` and, with `RowNumber`, `Should_return_the_position_of_the_inserted_rows_When_no_column_is_left_to_update`). The executor opens no transaction.
  - Position: the staging table gets the column `"__ThinktectureRowNumber" integer GENERATED ALWAYS AS IDENTITY (START WITH 0 MINVALUE 0 CYCLE)` (PostgreSQL 10 or newer). `CYCLE` is necessary, because the calls without `RowNumber` truncate a reused staging table without `RESTART IDENTITY`, so their `COPY` advances the sequence; without `CYCLE` the `COPY` fails with error 2200H when the sequence reaches the maximum of `integer`. A call with `RowNumber` restarts the sequence at 0. `COPY` names its columns, so the fill does not know the column, and PostgreSQL numbers the rows in the order of the `COPY`. The bulk update returns `s."__ThinktectureRowNumber"` at the end of its `RETURNING` clause.
  - The `RETURNING` clause of an `INSERT` cannot read the staging table, so the upsert with `RowNumber` is `WITH "__ThinktectureBulkOperationOutput" ("r0", ..., "k0", ...) AS (INSERT ... RETURNING <cols>, <key cols>) SELECT o."r0", ..., s."__ThinktectureRowNumber" FROM "__ThinktectureBulkOperationOutput" AS o LEFT JOIN <staging> AS s ON (o."k0" = s.<key>) [AND ...];`. `MERGE ... RETURNING` is not used, because it needs PostgreSQL 17 and has another concurrency behavior than `ON CONFLICT`.
  - Rejected before the first statement with `NotSupportedException`, only when `RowNumber` is used: a nullable key property (`EnsureNoNullableUpsertKey`, because two new rows with a NULL key part are both inserted and match each other; the keys are compared with `=` only) and a key column that is not inserted (`EnsureKeyIsInserted`, because the join finds no staged key). A bulk update accepts a nullable key.
  - A returned row whose stored key differs from the staged key (a `BEFORE INSERT` trigger that changes the key, or a target column type that changes the value) has no position. The executor throws `InvalidOperationException` after the write, and the rows stay written.
  - Tests: `Should_stage_the_position_as_an_identity_column_only_When_the_projection_reads_it`, `Should_join_the_returned_rows_to_the_staging_table_When_an_upsert_reads_RowNumber`, `Should_return_the_position_When_the_upsert_matches_on_several_key_columns`, `Should_return_the_position_When_BulkUpdate_matches_on_a_nullable_key`, `Should_throw_NotSupportedException_When_RowNumber_is_read_and_a_key_column_is_not_inserted`, `Should_throw_NotSupportedException_When_RowNumber_is_read_and_a_key_property_of_the_upsert_is_nullable`, `Should_throw_InvalidOperationException_after_the_write_When_a_trigger_changes_the_key_of_an_inserted_row`.

## Common Pitfalls

| Pitfall | Symptom | Fix |
|---------|---------|-----|
| `PropertiesToInclude.DeterminePropertiesForTempTable(entityType)` as the column list of a PostgreSQL temp table | Error 42701 "column name "xmin" conflicts with a system column name" for an entity that maps a system column (`[Timestamp] uint`, `tableoid`) | `NpgsqlTempTableCreationOptions.DetermineProperties(entityType)`, which omits the system columns. A system column in `KeyProperties` of a bulk update throws `NotSupportedException` (`EnsureNoSystemColumnIsKey`). `tempTable.Query` returns the system columns of the temp table, not the values of the entities. Tests: `*system_column*` |
| PostgreSQL upsert with `RowNumber` (also `row => Map(row)`) and a key column that is not inserted | `NotSupportedException` "PostgreSQL cannot return 'RowNumber' for an upsert whose key column '...' is not inserted ..." before the first statement | Match on a key that the upsert inserts (`KeyProperties`), or use `row => Map(row.New)` or a member projection without `RowNumber` |
| `INNER JOIN` between the returned rows and the staging table in the PostgreSQL upsert with `RowNumber` | A row whose stored key differs from the staged key is missing in the result, without an error | `LEFT JOIN` and the check for a NULL position (`ReadUpsertRowsWithRowNumberAsync`) |
