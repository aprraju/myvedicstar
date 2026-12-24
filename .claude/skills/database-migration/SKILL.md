---
name: database-migration
description: Create and verify safe schema and data migrations with rollback planning. Use for any change to tables, indexes, constraints or stored data.
---

# Database Migration

Rules: `database-standards` in `.agent-framework/standards/`.

## Expand, migrate, contract

1. **Expand:** add nullable columns, tables or indexes. The running version still works.
2. **Migrate:** deploy code that writes both shapes, then backfill in small, restartable batches.
3. **Contract:** remove the old shape in a later release, after confirming nothing uses it.

## Before merge

- Review the generated SQL, not only the migration class.
- Run it on a disposable database of the same engine and version: empty, then with realistic data.
- Record locks, duration, disk use and index build method.
- Test the running application version against the new schema.
- Write the recovery path. When a down migration would lose data, plan a forward fix and a restore point.

## Needs owner approval

Drops, type narrowing, large rewrites, personal-data changes, and anything not reversible without a restore.
