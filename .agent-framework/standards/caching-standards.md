# Caching Standards

> Bounded L1, optional PostgreSQL L2, cache-aside and key rules.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=550-605 -->
# 9. Caching Architecture

Use an in-memory cache (IMemoryCache) per API/application instance where appropriate.

All cache access must be behind an abstraction. Business and domain code must not depend directly on IMemoryCache or a particular cache provider.

The cache architecture must follow these project-specific requirements:
- Use the dedicated bounded L1 cache and optional PostgreSQL L2 cache.
- Do not reintroduce a bespoke memory store or Redis as a replacement for this architecture.
- Domain code owns normalized, versioned cache keys and cache validity rules.
- Calculation engines and pure domain algorithms must remain free of cache I/O.
- L1 is local to each process and is lost on restart.
- PostgreSQL L2 retains valid results according to the defined persistence/expiration policy.
- Native single-flight/coalescing is per process, not distributed.
- Cache only safe, derivable data.
- Never cache tokens, login responses, user profiles, authorization decisions, or other security-sensitive/user-specific data unless a separately reviewed design explicitly permits it.
- Follow docs/hybrid-cache.md for policies, bounded tag metadata, failure behavior, tests, and database-first rollout. Treat that document as the detailed implementation reference when it exists in the repository; inspect it before changing cache behavior.
- Do not invent a different cache architecture or introduce Redis without an explicit architecture change request and approval.

# 9.1 Cache Abstraction
- Define an appropriate cache abstraction, such as ICacheStore, so consumers are not coupled to the cache implementation.
- Keep cache provider implementations in the appropriate infrastructure/data boundary.
- Support asynchronous cache operations where required.
- Define expiration, invalidation, key normalization, and failure behavior explicitly.
- Keep cache keys deterministic, normalized, collision-resistant, and versioned.
- Avoid unbounded cache growth; enforce memory limits, entry limits, or an appropriate eviction policy.
- Do not store mutable shared objects that can be modified by callers.
- Ensure cached values are safe to reuse across requests and tenants.
- Treat cache failure as a dependency failure with a defined fallback policy; do not let a cache outage cause unsafe behavior.
# 9.2 Cache-Aside Pattern

Use cache-aside behavior.

Typical flow:
API Request
    ↓
Business Facade
    ↓
Business operation requests cache through abstraction
    ↓
Check cache
    ├── HIT  → Return cached result
    │
    └── MISS → Execute business/calculation operation
                 ↓
               Optionally persist appropriate calculated data
                 ↓
               Store cache entry
                 ↓
               Return result
Prevent cache stampedes when many requests simultaneously request the same uncached key.

ICacheStore.GetOrCreateAsync should coalesce concurrent misses for the same key within an application instance, so each instance performs the underlying calculation or retrieval once per key during the coalescing window. Multiple instances do not coordinate through native in-process single-flight. Do not describe this as distributed locking.

L2/database coordination must follow the approved hybrid-cache design. Do not add a distributed lock unless the architecture is explicitly reviewed and approved.

<!-- /source -->
