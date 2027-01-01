# FreezerAnalysis public-account erasure

**Status:** Implemented locally; not deployed. No production data was read or
modified.

## Behavior

FreezerAnalysis exposes `POST /api/v1/internal/account-deletion/{accountId}`
for the parent public-account lifecycle. Configure
`FreezerAnalysis:AccountDeletion:InternalServiceKey` from a secret provider;
the caller supplies it as `X-Internal-Service-Key`. A missing/invalid request
key is rejected before the cleanup service is called. The internal route uses
no Freezer account cookie and is exempt only from the browser CSRF check; it
remains protected by the dedicated service key.

The repository removes account-owned profiles, imports, drafts, snapshots,
field events, verification reports, parameter records, identities,
resolutions, and artifact manifests. Published matches remain with their
`OwnerAccountId` changed to `anonymous`. Unpublished account-owned matches are
removed along with revisions they own; results are removed only if no remaining
revision references them.

Source, input-package, and artifact objects are deleted only after the
corresponding account manifests have been removed and all remaining Freezer
manifests have been checked for those keys. A private Mongo cleanup journal
stores candidate content-addressed keys under a SHA-256 account identifier so
retries can finish object deletion after manifest cleanup. The journal is
removed only after storage succeeds. Mongo and storage exceptions propagate to
the host error handler; the route does not return success for incomplete work.

The Freezer endpoint does not delete central PublicAccount records and adds no
API-to-API project reference. The parent lifecycle must configure the service
origin/key and call this endpoint before removing central account data.

## Files

| File | Change |
| --- | --- |
| `FreezerAnalysis.Api/Controllers/FreezerAccountDeletionController.cs` | Internal route and constant-time configured-key check |
| `FreezerAnalysis.Api/Services/FreezerAccountDeletionService.cs` | Ordered database cleanup, unreferenced storage deletion, journal completion |
| `FreezerAnalysis.Api/Services/PrivateObjectStorage.cs` | Idempotent file/blob deletion |
| `FreezerAnalysis.Api/Program.cs` | Service registration and narrow CSRF exemption |
| `FreezerAnalysis.Api/appsettings.json` | Empty configuration placeholder; no secret value |
| `MorWalPizVideo.Domain/FreezerAnalysis/IFreezerAnalysisRepository.cs` | Account-erasure repository contract |
| `MorWalPizVideo.Domain/FreezerAnalysis/IFreezerPrivateObjectStorage.cs` | Storage delete contract |
| `MorWalPizVideo.Domain/FreezerAnalysis/FreezerAnalysisMongoRepository.cs` | Mongo cleanup/anonymization/orphan handling and retry journal |
| `MorWalPizVideo.Domain/FreezerAnalysis/InMemoryFreezerAnalysisRepository.cs` | Matching in-memory behavior for host tests |
| `FreezerAnalysis.Api.Tests/FreezerAccountDeletionTests.cs` | Erasure, anonymization, shared-object, authorization, and retry cases |
| `docs/features/freezer-analysis.md` | Durable feature/security note |

## Validation

- `dotnet test FreezerAnalysis.Api.Tests/FreezerAnalysis.Api.Tests.csproj
  --no-restore --filter FullyQualifiedName~FreezerAccountDeletionTests`:
  passed, 3 tests, 0 failures before the final Mongo retry-journal change. This
  compiled FreezerAnalysis.Api and its Domain dependencies and exercised
  deletion, auth rejection, shared data/object retention, storage failure
  reporting, and retry behavior.
- The same focused command was rerun after the final repository change but
  stopped before tests at unrelated compile errors in
  `MorWalPizVideo.Domain/Accounts/PublicAccountErasureService.cs`:
  `Feedback` and `EmailHistory` resolve as namespaces, not types. That file is
  outside the approved Freezer scope and was left untouched. The compiler
  reported no errors in the changed Freezer files; the final code's behavior
  tests still need a rerun after the unrelated compile errors are corrected.
- Compilation also reports existing unrelated nullability/unused-field
  warnings in Domain and MvcHelpers.
- No live MongoDB, Azure Blob, production-data, or deployment validation was
  performed.

## Residual risks

- The parent must provision the secret setting and configure the Freezer API
  origin/key in its lifecycle caller; no BackOffice or deployment configuration
  was changed here.
- Mongo/Blob integration and concurrent in-flight Freezer writes were not
  exercised. The parent lifecycle should prevent new account writes before
  invoking Freezer cleanup.
- Failed cleanup leaves a hashed-account journal with candidate object,
  match, revision, and result identifiers until a successful retry; this is
  necessary to recover from failures after manifests or other private records
  have been removed.
