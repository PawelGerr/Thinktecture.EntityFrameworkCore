---
paths:
  - "docs/**"
  - "agent-skills/**"
  - "skills/**"
---

# Documentation Maintenance: Docs Structure and Agent Skill

### Docs Structure

- **Format:** GitHub Wiki markdown in `docs/` folder
- **File naming:** Title-Case-With-Hyphens (e.g., `Bulk-Insert.md`, `Table-Hints-(SQL-Server).md`)
- **Provider annotations:** parenthesized on sidebar entries, e.g., `(SQL Server, PostgreSQL)`
- **Sidebar organization** (`docs/_Sidebar.md`): sections are Performance, Features, Convenience, Best Practices, Extensibility, AI Coding Assistants
- **Version statements:** name the first GA version of every affected major version, for example "since 10.6.0 and 11.0.0". Name a prerelease only when it differs silently, i.e. without a compile error or an exception, for example the SQL Server staging table without `KeepIdentity` ("up to 10.6.0-beta05 and 11.0.0-beta03"). A major version without an older GA version needs no "before" statement, so "Before version 10.6.0" is complete. The same rule applies to the agent skill.
- **PostgreSQL gap:** Docs predate the PostgreSQL provider — when touching any page, check for missing PostgreSQL examples

### Agent Skill

The agent skill `thinktecture-entityframeworkcore` lives in the `agent-skills/` submodule (repo `PawelGerr/agent-skills`, branch `main`). Its `references/*.md` pages mirror the `docs/` pages, so a change to user-facing behavior updates both.

- `SKILL.md` is the entry point and summarizes behavior itself: the pitfalls table (§5, one row per exception or misuse with its fix and a reference link), the feature catalog (§3), the approach guide (§4) and the provider feature matrix (§6). A change that adds or changes an exception, an option, a factory, or a provider capability updates the matching row there as well, not only the `references/*.md` page. `SKILL.md` has CRLF line endings; keep them.
- Edit only `agent-skills/skills/thinktecture-entityframeworkcore/`, its entry in `agent-skills/.claude-plugin/marketplace.json`, and its row in `agent-skills/README.md`. Never touch `agent-skills/skills/thinktecture-runtime-extensions/`; that folder belongs to the Thinktecture.Runtime.Extensions repo.
- Commit in `agent-skills` first (normal commit on top of `main`, never amend or force-push), then commit the updated gitlink in this repo. `push.recurseSubmodules=on-demand` pushes `agent-skills` before this repo.
- Verify with `claude plugin validate ./agent-skills`.
