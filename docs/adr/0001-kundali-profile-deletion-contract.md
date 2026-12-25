# ADR-0001: A narrow public contract for deleting a profile's Kundali data

- Status: accepted
- Date: 2026-12-24
- Approved by: the owner, for the profile deletion fix (pull request 386)

## Context

Deleting a Vedic profile starts in VedicProfiles. The Kundali module has to remove its rows, its report records and the stored PDFs. `IKundaliFacade` cannot be used for that: it reads profiles through VedicProfiles, so the two would depend on each other. The deletion participant therefore called the repository directly and skipped the reports.

## Decision

- Kundali.Business has a public `IKundaliProfileDeletion` with one method. Its implementation is internal. The facade and the participant both use it.
- Report records are removed first, then the profile's whole document folder, then the rows. A report that is being made finds its record gone and removes its own document.
- VedicProfiles runs the deletion participants before and after it removes the profile row. The second pass removes what a request that was already running wrote in between.

## Standards affected

Business logic stays behind a public module contract, and no internal class becomes public.

## Alternatives considered

- The steps in the participant: that puts business logic in Integration.
- Resolving the facade late: that hides the cycle instead of removing it.
- A lock or a "deleted" marker on the profile: this is the only complete protection against requests that run at the same time. It changes the schema or adds locking to every write, so it is a separate decision.

## Consequences

- The storage identity needs permission to list and delete blobs. A storage failure fails the deletion, which can be repeated.
- A request that writes after the second pass can still leave rows of a deleted profile. Only a leftover report record can still be read, and only by its owner.
- Cached results are not removed. They expire.
- Azure keeps a deleted PDF as an old version until the storage retention period ends.

## Migration and rollback

No schema or API change. Reverting the commit is enough.
