# Thinktecture.EntityFrameworkCore

![Build](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/workflows/CI/badge.svg)
![NuGet Downloads](https://img.shields.io/nuget/dt/Thinktecture.EntityFrameworkCore.Relational)
![TestResults](https://gist.githubusercontent.com/PawelGerr/2311eb236eb4a66e7c422005bd498060/raw/badge.svg)

[![Thinktecture.EntityFrameworkCore.Relational](https://img.shields.io/nuget/vpre/Thinktecture.EntityFrameworkCore.Relational.svg?label=Thinktecture.EntityFrameworkCore.Relational&maxAge=3600)](https://www.nuget.org/packages/Thinktecture.EntityFrameworkCore.Relational/)  
[![Thinktecture.EntityFrameworkCore.SqlServer](https://img.shields.io/nuget/vpre/Thinktecture.EntityFrameworkCore.SqlServer.svg?label=Thinktecture.EntityFrameworkCore.SqlServer&maxAge=3600)](https://www.nuget.org/packages/Thinktecture.EntityFrameworkCore.SqlServer/)  
[![Thinktecture.EntityFrameworkCore.PostgreSQL](https://img.shields.io/nuget/vpre/Thinktecture.EntityFrameworkCore.PostgreSQL.svg?label=Thinktecture.EntityFrameworkCore.PostgreSQL&maxAge=3600)](https://www.nuget.org/packages/Thinktecture.EntityFrameworkCore.PostgreSQL/)  
[![Thinktecture.EntityFrameworkCore.MySql](https://img.shields.io/nuget/vpre/Thinktecture.EntityFrameworkCore.MySql.svg?label=Thinktecture.EntityFrameworkCore.MySql&maxAge=3600)](https://www.nuget.org/packages/Thinktecture.EntityFrameworkCore.MySql/)  
[![Thinktecture.EntityFrameworkCore.Sqlite.Core](https://img.shields.io/nuget/vpre/Thinktecture.EntityFrameworkCore.Sqlite.Core.svg?label=Thinktecture.EntityFrameworkCore.Sqlite.Core&maxAge=3600)](https://www.nuget.org/packages/Thinktecture.EntityFrameworkCore.Sqlite.Core/)  
[![Thinktecture.EntityFrameworkCore.Sqlite](https://img.shields.io/nuget/vpre/Thinktecture.EntityFrameworkCore.Sqlite.svg?label=Thinktecture.EntityFrameworkCore.Sqlite&maxAge=3600)](https://www.nuget.org/packages/Thinktecture.EntityFrameworkCore.Sqlite/)  

Thinktecture.EntityFrameworkCore is a set of NuGet packages that extend [Entity Framework Core](https://docs.microsoft.com/en-us/ef/core/) for relational databases. The features are bulk insert, bulk update and bulk upsert of entities, bulk insert and bulk update from a query, temp tables, collection parameters, window functions, bitwise aggregates (PostgreSQL, MySQL), table hints, nested transactions, truncate, queries across databases (tenant databases), the change of the default schema at runtime, and migration helpers. There is no CLI tool and no dotnet tool. The extension methods for application code are in the namespace `Thinktecture`.

## Packages

| Package | Purpose | Depends on | Install it directly? |
|---------|---------|------------|----------------------|
| `Thinktecture.EntityFrameworkCore.SqlServer` | Features for SQL Server | `Thinktecture.EntityFrameworkCore.BulkOperations`, `Microsoft.EntityFrameworkCore.SqlServer` | Yes |
| `Thinktecture.EntityFrameworkCore.PostgreSQL` | Features for PostgreSQL (Npgsql) | `Thinktecture.EntityFrameworkCore.BulkOperations`, `Npgsql.EntityFrameworkCore.PostgreSQL` | Yes |
| `Thinktecture.EntityFrameworkCore.MySql` | Features for MySQL (MariaDB is not tested) | `Thinktecture.EntityFrameworkCore.BulkOperations`, `Microting.EntityFrameworkCore.MySql` (MySqlConnector) | Yes |
| `Thinktecture.EntityFrameworkCore.Sqlite` | Features for SQLite, with the native SQLite library | `Thinktecture.EntityFrameworkCore.Sqlite.Core`, `Microsoft.EntityFrameworkCore.Sqlite` (brings the native SQLite library) | Yes |
| `Thinktecture.EntityFrameworkCore.Sqlite.Core` | The SQLite implementation, without a native SQLite library | `Thinktecture.EntityFrameworkCore.BulkOperations`, `Microsoft.EntityFrameworkCore.Sqlite.Core` | Only for an application that brings its own SQLite build |
| `Thinktecture.EntityFrameworkCore.BulkOperations` | Provider-independent contracts of the bulk operations, temp tables and collection parameters | `Thinktecture.EntityFrameworkCore.Relational` | No, the provider packages reference it |
| `Thinktecture.EntityFrameworkCore.Relational` | Foundation of all packages | `Microsoft.EntityFrameworkCore.Relational` | No, the provider packages reference it |

Install one provider package per database provider. The packages `SqlServer`, `PostgreSQL` and `MySql` reference `BulkOperations`, which references `Relational`. The package `Sqlite` references `Sqlite.Core`, which references `BulkOperations`.

## Getting started

Install the package of your database provider:

```bash
dotnet add package Thinktecture.EntityFrameworkCore.SqlServer
```

Enable the features that you use when you register the `DbContext`:

```csharp
using Thinktecture; // required for every extension below

services.AddDbContext<MyDbContext>(builder => builder
   .UseSqlServer(connectionString, sql => sql
      .AddBulkOperationSupport()       // bulk insert/update/upsert, temp tables, truncate
      .AddWindowFunctionsSupport()     // RowNumber, NTile, windowed aggregates
      .AddCollectionParameterSupport() // pass a collection as a query parameter
      .AddTableHintSupport())          // WithTableHints(...), SQL Server only
   .AddNestedTransactionSupport());    // provider-independent, on the outer builder
```

Then call the feature, for example a bulk insert:

```csharp
await ctx.BulkInsertAsync(products);
```

Most features are opt-in and are enabled by a registration method such as `AddBulkOperationSupport`. The wiki pages of the features name the registration of each feature. PostgreSQL, MySQL and SQLite have the same methods on their options builders where the feature exists, see the feature lists in [Performance](#performance) and [Features](#features).

## Versions and EF Core compatibility

Since version 7.0, the major version of the packages equals the major version of EF Core. Versions 1.x, 2.x, 3.x and 4.x target EF Core 2.2, 3.1, 5 and 6. The column "Provider packages" names the packages without the prefix `Thinktecture.EntityFrameworkCore.`.

| Version | EF Core | Target framework | Provider packages | Notes |
|---------|---------|------------------|-------------------|-------|
| 9.x | EF Core 9 | `net8.0`, since 9.1.0 also `net9.0` | `SqlServer`, `Sqlite` | |
| 10.x | EF Core 10 | `net10.0` | `SqlServer`, `Sqlite`, `Sqlite.Core` since 10.0.1, `PostgreSQL` since 10.1.0, `MySql` since 10.6.0 | TPH support since 10.6.0 |
| 11.x | EF Core 11 | `net11.0` | `SqlServer`, `PostgreSQL`, `MySql`, `Sqlite`, `Sqlite.Core` | `AddRowNumberSupport` and the `*.Testing` packages are removed |

From version 7.3 to 10.x, `AddRowNumberSupport` is an obsolete alias of `AddWindowFunctionsSupport`. The packages `Thinktecture.EntityFrameworkCore.Testing`, `.SqlServer.Testing` and `.Sqlite.Testing` exist up to version 10.x. Version 11.0 removed the alias and these packages. The wiki describes the newest version. A difference of an older version is named where it exists.

The section [Choosing the right approach](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki#choosing-the-right-approach) of the wiki explains when to use a bulk operation, a collection parameter or a temp table.

## Performance
* [Temp-Tables](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Temp-Tables) (SQL Server, PostgreSQL, MySQL, SQLite)
* [Bulk-Insert](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Bulk-Insert) (SQL Server, PostgreSQL, MySQL, SQLite)
* [Bulk-Update](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Bulk-Update) (SQL Server, PostgreSQL, MySQL, SQLite)
* [Bulk-Upsert (Insert-or-Update)](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Bulk-Upsert-(Insert-or-Update)) (SQL Server, PostgreSQL, MySQL, SQLite)
* [Entity Inheritance (TPH) in bulk operations and temp tables](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Entity-Inheritance-(TPH)) (SQL Server, PostgreSQL, MySQL, SQLite)
* [Truncate Tables](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Truncate-Tables) (SQL Server, PostgreSQL, MySQL, SQLite)

## Features
* [Collection Parameters (temp-tables *light*)](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Collection-Parameters-(temp-tables-light)) (SQL Server, PostgreSQL, MySQL)
* [Window Functions Support (RowNumber, Sum, Average, Min, Max)](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Window-Functions-Support-(RowNumber,-Sum,-Average,-Min,-Max)) (SQL Server, PostgreSQL, MySQL, SQLite*)
* [Bitwise Aggregates (BitOr, BitAnd, BitXor)](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Bitwise-Aggregates-(PostgreSQL)) (PostgreSQL, MySQL)
* [Nested (virtual) Transactions](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Nested-(virtual)-Transactions)
* [Table Hints](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Table-Hints-(SQL-Server)) (SQL Server)
* [Queries across multiple databases](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Queries-accross-multiple-databases-(SQL-Server)) (SQL Server)
* [Changing default schema at runtime](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Changing-default-schema-at-runtime)
* [If-Exists / If-Not-Exists checks in migrations](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/If-(Not-)Exists-checks-in-migrations) (SQL Server, PostgreSQL)

> \* SQLite supports RowNumber and NTile; Sum, Average, Min, Max are available on SQL Server, PostgreSQL and MySQL.

MySQL bulk operations insert rows with multi-row `INSERT` statements by default. The registration `AddBulkOperationSupport(useBulkCopy: true)` switches every insert of the bulk operations to `MySqlBulkCopy` (`LOAD DATA LOCAL INFILE`). Bulk copy needs `AllowLoadLocalInfile=true` in the connection string and `local_infile=ON` on the server.
A MySQL bulk upsert returns the number of matched rows of its UPDATE plus the number of inserted rows.

## Convenience
* [Migrations: include-columns](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Migrations-Include-columns) (SQL Server, PostgreSQL)
* [Migrations: identity column](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Migrations-Identity-column) (SQL Server, PostgreSQL)
* [Migrations: (non-)clustered PK](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Migrations-(Non-)Clustered-PK-(SQL-Server)) (SQL Server)

## Best Practices
* [DbContext Lifetime and Change-Tracking](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/DbContext-Lifetime-and-Change-Tracking)

## Extensibility
* [Adding custom IRelationalTypeMappingSourcePlugin](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Adding-custom-IRelationalTypeMappingSourcePlugin)
* [Adding custom IEvaluatableExpressionFilter](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/Adding-custom-IEvaluatableExpressionFilter)

## AI Coding Assistants

An AI agent skill teaches AI coding agents how to consume these packages. The skill lives in the repository [PawelGerr/agent-skills](https://github.com/PawelGerr/agent-skills) under `skills/thinktecture-entityframeworkcore`. Install it with the [`skills`](https://github.com/vercel-labs/skills) CLI:

``` bash
npx skills@latest add PawelGerr/agent-skills --skill thinktecture-entityframeworkcore
```

In Claude Code, you can install the skill as a plugin instead:

```
/plugin marketplace add PawelGerr/agent-skills
/plugin install thinktecture-entityframeworkcore@pawelgerr
```

The library is also indexed by Context7 (MCP) under the id `/pawelgerr/thinktecture.entityframeworkcore`. See [AI Coding Assistants](https://github.com/PawelGerr/Thinktecture.EntityFrameworkCore/wiki/AI-Coding-Assistants) for details.
