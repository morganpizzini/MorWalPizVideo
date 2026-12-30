# Windows Applications

## VideoImporter

### Responsibility

VideoImporter is a .NET 11 WPF application for tenant-aware local media preparation, scheduling, YouTube upload, and BackOffice integration.

### Current Architecture

- EF Core SQLite persists settings, tenants, schedules, and local state.
- `ITenantContext` and `ITenantService` coordinate tenant behavior.
- Configuration loads JSON, user secrets, environment variables, and optional Key Vault.
- Packaged JSON is resolved relative to the application base directory. The per-user SQLite database and tenant selection are stored under `%LOCALAPPDATA%\MorWalPiz.VideoImporter\`; `DOTNET_ENVIRONMENT=Development` selects a separate `Development` subdirectory. Neither path depends on the launch directory.
- The repository's manually triggered `Build VideoImporter installer` workflow tests, publishes a self-contained `win-x64` application, compiles a per-user Inno Setup installer, and uploads a versioned 90-day artifact. Installer files live under `%LOCALAPPDATA%\Programs\MorWalPiz.VideoImporter\`; user data remains outside the installation and is retained by uninstall.
- First-time Azure/Key Vault setup and local install/update steps are in the [VideoImporter install and update runbook](operations/video-importer-install-and-update.md); the accepted distribution and data-path decision is [ADR-037](adr/ADR-037-video-importer-windows-installer.md).
- YouTube upload is abstracted through `IYouTubeUploadService`.
- A Generic Host owns configuration and DI; `IHttpClientFactory` creates the named BackOffice client used by `IApiServiceFactory`.
- Startup pins one absolute SQLite path, applies pending EF migrations, rejects migration history from a newer binary, and verifies the physical tables, columns, primary keys, indexes, and foreign keys against EF's relational model before resolving the main window or database consumers. Migration or schema failure shows a fatal Italian notification, disposes the host, and exits nonzero; startup does not recreate or repair the database.
- Startup resolves the constructor-injected `MainWindow` from the host only after database readiness; `StartupUri` is no longer used. Remote-settings degraded mode is available only after the local schema passes this gate.
- BackOffice calls preserve API-key authentication and existing DTOs.
- Selected-channel general preferences, language/disclaimer values, and publish schedules synchronize through the versioned BackOffice settings endpoint. Remote Mongo data is authoritative; tenant-filtered SQLite remains a transactional working cache. An explicit scoped `204` is the only first-use seed signal, and user mutations are remotely acknowledged before local projection.
- Connection endpoint/key and the selected local tenant/channel remain bootstrap state. The typed snapshot excludes credentials, provider tokens, machine paths, local IDs, hashtag history, and other operational state. Channel settings are read-only when no previously synchronized local state can safely be used and BackOffice cannot be reached.
- Static `App` properties remain compatibility facades for untouched child windows; main-window dependencies are injected. Tenant refreshes are serialized, and shutdown unsubscribes tenant events, cancels window work, awaits the active refresh, then stops/disposes the host.

### Target Direction

- Adopt Generic Host composition and constructor injection incrementally.
- Keep persisted SQLite schemas backward compatible through migrations.
- Move network and long-running work off the UI thread.
- Replace directly constructed `HttpClient` instances with managed factory/typed clients.
- Move touched UI behavior toward MVVM without rewriting unrelated legacy screens.
- Store API keys in user secrets, environment configuration, Key Vault, or OS-protected storage, never SQLite seed data.

### VideoImporter channel settings slice

The importer resolves the tenant's stored channel before pulling channel settings.
On an explicit `204`, it validates and uploads the existing local snapshot; any
other HTTP, auth, channel, malformed-response, or cancellation outcome does not
seed. A `200` snapshot is validated and applied transactionally without changing
bootstrap fields or other tenant/operational records. Every touched settings
dialog uses the same remote-first boundary and exposes pending/error/degraded
text status. If BackOffice is unavailable after a successful synchronization,
the existing cache remains readable; a retry is remote-first and never reports
an unsaved local change as durable. See [ADR-021](adr/ADR-021-video-importer-channel-settings.md)
and the [rollout runbook](operations/video-importer-channel-settings-rollout.md).

## InsightScanner

### Responsibility

InsightScanner is a .NET 11 WPF application that scans external sources and submits normalized insight data to BackOffice using API-key authentication.

### Current Architecture

- Configuration loads JSON, user secrets, and environment variables.
- `HybridInsightScanner` composes source strategies.
- A Generic Host owns configuration and DI.
- `IBackOfficeInsightClient` is a typed factory-managed client and owns API-key submission behavior.
- Startup resolves/shows the constructor-injected `MainWindow` through the host, without `StartupUri`; `App` retains its existing static dependency API as a compatibility bridge.
- WebView2 and code-behind coordinate parts of the workflow.

### Target Direction

- Use Generic Host and DI.
- Use a typed/factory-managed BackOffice client.
- Preserve source-strategy extensibility.
- Add deterministic fake source strategies and a fake BackOffice client for offline development.
- Keep API-key material out of source and logs.

## Shared Desktop Rules

- Both applications consume .NET Contracts, not API persistence entities.
- Service-to-service endpoints use the BackOffice API-key scheme and explicit scopes/permissions when introduced.
- Configuration precedence is documented and secrets remain external.
- UI errors are user-safe while structured diagnostic details go to logs.
- Cancellation and progress reporting are required for long-running work.
- Desktop builds are included in CI on a Windows runner.
- Both existing desktop xUnit/VSTest suites now execute on Windows in central CI with positive TRX executed-count checks. Local Release reruns pass: VideoImporter 9/9 and InsightScanner 4/4. See [delivery matrix](deployment.md#delivery-and-test-matrix).

## Testing Gaps

Neither WPF application has a complete automated suite. VideoImporter tests cover migration upgrades, physical schema drift, unknown migration history, explicit database paths, tenant-selection persistence, and fail-closed startup. The installer workflow and its artifact must still be exercised on GitHub and installed/updated interactively on Windows; cross-target compilation on Linux does not prove runtime startup or installer behavior. Continue prioritizing tenant isolation, contract serialization, retry/cancellation behavior, and fake external providers before UI automation.

## Desktop Slice 8 Verification (2026-10-01)

The bounded main-window constructor-DI source work is complete, and the full local desktop test gate now passes. Child-window static facades remain; this is not TD-018 closure or a full MVVM migration. No production visuals, SQLite schema/migrations, routes, DTOs, or child dependency APIs were changed by the fixture repair.

The Importer fixture runs on an STA dispatcher and constructs the real `App` and host-resolved base `MainWindow`. It captures/aborts the application's queued automatic startup callback before calling `InitializeComponent`, then explicitly starts the test host. This avoids real startup configuration/user-secret/Key Vault access. The generated resource URI is `/MorWalPiz.VideoImporter;component/app.xaml`, owned by the Importer assembly, not the test assembly. The fixture checks the loaded `BackgroundBrush` is the window's actual background; no replacement styles are supplied.

Only a unique temporary directory is used for SQLite, with an asserted connection path. The host test uses `EnsureCreated` and the existing initializer seam to preserve seeded local data, switch tenants, check tenant filters/channel selection, validate initialization once, cancel window work, unsubscribe tenant events, await an in-flight refresh before service disposal, and reopen the temporary database. It does NOT prove existing-database upgrades beyond the compatibility fixture; no production database was read.

Fresh commands, run on Windows with SDK `10.0.400-preview.0.26322.102` (VSTest/xUnit):

| Command | Result |
|---|---|
| `dotnet test MorWalPiz.VideoImporter.Tests/MorWalPiz.VideoImporter.Tests.csproj --filter FullyQualifiedName~Desktop_host --verbosity minimal` | After repair: 2 passed, 0 failed, 0 skipped; exit 0. Before repair: 1 passed, 1 failed, 0 skipped (test-subclass WPF resource mismatch). |
| `dotnet build MorWalPiz.VideoImporter/MorWalPiz.VideoImporter.csproj --verbosity minimal` | Passed; exit 0. |
| `dotnet build MorWalPiz.InsightScanner/MorWalPiz.InsightScanner.csproj --verbosity minimal` | Passed; exit 0. |
| `dotnet test MorWalPiz.VideoImporter.Tests/MorWalPiz.VideoImporter.Tests.csproj --configuration Release --no-restore --verbosity minimal` | 9 passed, 0 failed, 0 skipped. |
| `dotnet test MorWalPiz.InsightScanner.Tests/MorWalPiz.InsightScanner.Tests.csproj --configuration Release --no-restore --verbosity minimal` | 4 passed, 0 failed, 0 skipped. |

Residual gates: complete real interactive startup/child-window/long-running-operation validation and prove existing-database upgrades beyond the compatibility fixture. The fixture's manually controlled startup is not end-to-end WPF launch evidence. No assertions were deleted or waived; no commit, deployment, production access, or secret retrieval was performed.

## VideoImporter Channel Settings Verification (2026-11-02)

The channel settings slice adds a remote-first BackOffice boundary while
retaining SQLite compatibility. On Windows, the complete VideoImporter test
project passed **19/19** in Debug and Release. The tests cover the temporary
database startup/migration fixture, channel pull/seed/save, error/no-seed
scenarios, secret/bootstrap exclusion, tenant isolation, and local cache
projection. The BackOffice endpoint/index focused filter passed **17/17** in
Release.

These are source/test-runner results, not interactive visual or release
evidence. Normal-scaling WPF dialog layout, keyboard/screen-reader behavior,
live API-key scopes, target Mongo index application, and cross-workstation
staging recovery still require the [rollout runbook](operations/video-importer-channel-settings-rollout.md).