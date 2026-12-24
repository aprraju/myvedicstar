# Database Standards

> Schema design, queries, migrations and transactions.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=428-446 -->
# 5. Database Architecture and Optimization

- Design normalized database schemas with appropriate relationships, keys, constraints, and indexes.
- Denormalize only when there is a measured or well-understood performance or read-model requirement.
- Optimize queries using query analysis, execution plans, appropriate indexing, and caching strategies.
- Avoid N+1 queries, unbounded result sets, unnecessary eager loading, and inefficient materialization.
- Use asynchronous database APIs for I/O-bound operations.
- Implement database migrations and version control for schema changes.
- Design for data integrity with validation, transactions, and consistency checks.
- Use transactions only where required and keep their scope appropriately short.
- Define transaction boundaries explicitly.
- Recommend database technologies based on use-case requirements, operational constraints, scalability, consistency, and cost.
- Use EF Core appropriately; do not assume every query must use EF Core when a more suitable data-access approach is justified.
- Keep EF Core configurations, mappings, and database-specific code in Data.
- Do not leak database entities or DbContext outside the Data boundary.
- Avoid storing secrets or sensitive values in plain text.
- Consider connection pooling, command timeouts, retry behavior, and database capacity.
- Measure before applying database optimizations; document important trade-offs.

<!-- /source -->
