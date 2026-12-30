# Test Execution Runbook

This is the source-aligned runbook for selecting and reporting tests in
MorWalPizVideo. Project files, package manifests, and workflow files are
authoritative if this document becomes stale.

## Start Narrow

1. Identify the owning project or frontend workspace.
2. List or run the smallest relevant class, test name, feature, or category.
3. Broaden to the owning project, then to the CI-equivalent filter.
4. Report the exact command, working directory, selected path/filter, and
   result when asking for help.

Do not use a historical `TestResults` artifact as current pass/fail evidence.

## Prerequisites and Working Directories

- Backend tests require the .NET 11 SDK used by CI. Run the commands below
  from the repository root.
- `MorWalPiz.InsightScanner.Tests` and `MorWalPiz.VideoImporter.Tests` target
  `net11.0-windows` and enable WPF. Run them on Windows with the required
  Windows desktop runtime.
- Frontend tests require Node.js `>=18.0.0` and Yarn Classic `1.22.22`.
  Central CI uses Node 26; the BackOffice SPA deployment workflow uses Node
  20. Run frontend commands from the repository root; `--cwd frontend`
  selects the Yarn workspace root.
- Install frontend dependencies with the committed lockfile before testing:

  ```powershell
  yarn --cwd frontend install --frozen-lockfile
  ```

- Shared frontend packages are built in dependency order. The Admin SPA
  `pretest` builds models and services, while CI explicitly builds all shared
  packages:

  ```powershell
  yarn --cwd frontend build:shared
  ```

- Most backend tests use fake services, test authentication, and isolated
  mock scenarios. Shooting Range API host tests explicitly use the EF Core
  in-memory database and need no Azure SQL configuration. They do not prove
  SQL transaction, index, or locking behavior. The separate Shooting Range
  SQL Server integration gate requires
  separate `SHOOTING_RANGE_TEST_SQL_HOST`, `SHOOTING_RANGE_TEST_SQL_PORT`,
  `SHOOTING_RANGE_TEST_SQL_DATABASE`, and
  `SHOOTING_RANGE_TEST_SQL_USERNAME` settings, plus an optional
  `SHOOTING_RANGE_TEST_SQL_PASSWORD`, for an explicitly disposable SQL Server
  that can create and drop uniquely named databases. Keep any password in
  environment-managed configuration, not documentation or source.

## .NET Test Projects

All current .NET test projects are listed below. Use the project path as the
first narrowing boundary.

| Project | Repository-relative path | Platform and coverage |
|---|---|---|
| BackOffice and mixed API coverage | `MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj` | `net11.0`; BackOffice, ServerAPI, shared, cross-API, and BackOffice management/Reqnroll tests |
| ShortLinks host coverage | `MorWalPizVideo.ShortLinks.Tests/MorWalPizVideo.ShortLinks.Tests.csproj` | `net11.0`; redirect, resolution, and click behavior |
| Shooting Range API coverage | `MorWalPizVideo.ShootingRange.Tests/MorWalPizVideo.ShootingRange.Tests.csproj` | `net11.0`; API and startup configuration tests |
| FreezerAnalysis API coverage | `FreezerAnalysis.Api.Tests/FreezerAnalysis.Api.Tests.csproj` | `net11.0`; FreezerAnalysis host, import diagnostics, and deterministic engine behavior |
| YouTube utilities | `MorWalPizVideo.YouTubeUtilities.Tests/MorWalPizVideo.YouTubeUtilities.Tests.csproj` | `net11.0`; parsing and transformation reliability |
| InsightScanner Windows tests | `MorWalPiz.InsightScanner.Tests/MorWalPiz.InsightScanner.Tests.csproj` | `net11.0-windows`, WPF; fake scan-service coverage |
| VideoImporter Windows tests | `MorWalPiz.VideoImporter.Tests/MorWalPiz.VideoImporter.Tests.csproj` | `net11.0-windows`, WPF; image, database compatibility, channel settings synchronization, per-user paths, and tenant selection persistence |

Restore a selected project, then run it:

```powershell
dotnet restore MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --verbosity normal
```

Do not run overlapping build/test commands against the same checkout. They can
race while replacing assemblies in shared `bin/` and `obj/` folders. For a
focused run, build once with MSBuild parallelism disabled, then test with
`--no-build`:

```bash
dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~ChannelTenancyAuthorizationTests"
```

If a command times out, confirm that its `dotnet`, `testhost`, and `vstest`
processes have exited before starting the same project again.

Replace the project path in both commands for another project. The Windows
projects use the CI-compatible form below:

```powershell
dotnet restore MorWalPiz.InsightScanner.Tests/MorWalPiz.InsightScanner.Tests.csproj -p:Platform=AnyCPU
dotnet test MorWalPiz.InsightScanner.Tests/MorWalPiz.InsightScanner.Tests.csproj --configuration Release --no-restore -p:Platform=AnyCPU --logger trx --results-directory TestResults
```

List discovered tests before selecting one:

```powershell
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --list-tests
```

Select a class, method, or unique name with the standard VSTest filter:

```powershell
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~CrossApiServiceContractTests"
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~HttpClientLifetimeAuditTests"
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~VideoImporterSettingsEndpointTests"
dotnet test MorWalPiz.VideoImporter.Tests/MorWalPiz.VideoImporter.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~ChannelConfigurationSyncTests"
```

For Reqnroll-generated xUnit tests, select the category emitted by the
generated source or narrow by the feature/test name:

```powershell
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "Category=TestGroup:BackOffice"
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~Compilations"
```

The `.feature` files under
`MorWalPizVideo.BackOffice.Tests/Features/` are the scenario sources.
Generated `.feature.cs` files are checked-in generated output and must not be
edited; regenerate them only through the project's established Reqnroll
tooling.

## BackOffice Admin SPA Tests

“BackOffice Admin SPA tests” means the `back-office-spa` Yarn workspace, not
the .NET `MorWalPizVideo.BackOffice.Tests` project. The workspace is at
`frontend/back-office-spa`; its test script is `vitest run`.


CI callers pass `--passWithNoTests=false` so the nonempty-suite requirement is
owned by the workflow command and is not duplicated in the package script.

Run the complete Admin SPA suite, equivalent to the focused CI test command:

```powershell
yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false
```

Run a single Admin SPA test file or test name:

```powershell
yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false --run src/path/to/example.test.ts
yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false --run -t "renders the expected state"
```

For real-router component tests, `createMemoryRouter` initializes the router;
do not call `router.initialize()` again. Await form interactions with
Testing Library `userEvent` before checking actions and navigation. The toast
navigation regression checks that initial loading occurs once and that one
successful action leaves exactly one notification after navigation.

Useful local variants defined by the workspace manifest are:

```powershell
yarn --cwd frontend workspace back-office-spa test:watch
yarn --cwd frontend workspace back-office-spa test:coverage
```

The Admin SPA `pretest` builds the shared models and services packages. If
shared package output or dependencies are stale, run
`yarn --cwd frontend build:shared` first. CI also requires the checked
`back-office-spa` build after its test gate:

```powershell
yarn --cwd frontend workspace back-office-spa build
```

If a report says “ffice-spaq” or “admin spa,” first confirm whether it means
the `frontend/back-office-spa` workspace and include that path and command in
the report.

## Other Frontend Suites

The central CI frontend matrix runs these workspaces with
`--passWithNoTests=false`:

| Suite | Repository-relative workspace |
|---|---|
| Admin SPA | `frontend/back-office-spa` |
| Ask | `frontend/ask.client` |
| Public video | `frontend/morwalpizvideo.client` |
| Shooting ITA | `frontend/shooting-ita-frontend` |
| Shooting Range | `frontend/shooting-range.client` |
| Shoot Recorder | `frontend/shoot-recorder` |
| Shared services | `frontend/fe-packages/services` |

Run any matrix workspace using its package name:

```powershell
yarn --cwd frontend workspace ask.client test --passWithNoTests=false
yarn --cwd frontend workspace morwalpizvideo.client test --passWithNoTests=false
yarn --cwd frontend workspace shooting-ita-frontend test --passWithNoTests=false
yarn --cwd frontend workspace shooting-range.client test --passWithNoTests=false
yarn --cwd frontend workspace shoot-recorder test --passWithNoTests=false
yarn --cwd frontend workspace @morwalpizvideo/services test --passWithNoTests=false
```

The shop client and shared `models` and `layout` packages currently do not
define a test script and are not active entries in the central test matrix.
`frontend/TelePrompter` and `frontend/stage-designer` are outside the
architecture guide's active test scope.

### Shooter Workshop browser test

The Workshop workspace has an opt-in Playwright test for the local browser
flow. It verifies anonymous API denial, creates a disposable account through
the public registration and login screens, records a firearm, opens its
account-protected detail route, and writes a screenshot to
`/tmp/workshop-authenticated-firearm.png` by default. Override the output with
`WORKSHOP_SCREENSHOT_PATH`. It does not use a committed test account or persist
authentication state.

Run ServerAPI in Development (the checked-in Development configuration uses
mock repositories), and in another terminal start the Workshop Vite server:

```bash
ASPNETCORE_ENVIRONMENT=Development dotnet run --project MorWalPizVideo.ServerAPI --launch-profile http
yarn --cwd frontend dev:shooter-workshop-client
```

Then run the browser test from the repository root:

```bash
WORKSHOP_LOCAL_MOCK_API=1 yarn --cwd frontend workspace shooter-workshop.client test:browser
```

The Development configuration enables mock repositories. The explicit
`WORKSHOP_LOCAL_MOCK_API=1` acknowledgment prevents accidentally targeting a
production service; it does not turn mock mode on in ServerAPI. The test
defaults to `http://127.0.0.1:5180`. For the AppHost Workshop endpoint, set
`WORKSHOP_BASE_URL=http://127.0.0.1:5179`. The development server proxies
`/api` to ServerAPI; registration and login stay same-origin with the Workshop
UI so the real HttpOnly account cookie and CSRF transport work. This test
proves the application flow and installed Chromium, not the availability of a
Copilot/Impeccable browser integration or production authentication/deployment.

## CI-Equivalent Focused Runs

These commands are copied from the current workflows. They include TRX
logging and results directories where the workflow consumes test results.
Deployment jobs reject an empty selected or executed test set.

### BackOffice and ServerAPI deployment gates

```powershell
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "Category=TestGroup:BackOffice|Category=TestGroup:Shared|Category=TestGroup:CrossApi" --logger "trx;LogFileName=backoffice-related.trx" --results-directory ./TestResults/backoffice --verbosity normal
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "Category=TestGroup:ServerAPI|Category=TestGroup:Shared|Category=TestGroup:CrossApi" --logger "trx;LogFileName=serverapi-related.trx" --results-directory ./TestResults/serverapi --verbosity normal
```

### ShortLinks deployment gate

```powershell
dotnet test MorWalPizVideo.ShortLinks.Tests/MorWalPizVideo.ShortLinks.Tests.csproj --configuration Release --no-restore --filter "Category=TestGroup:ShortLinks" --logger "trx;LogFileName=shortlinks-related.trx" --results-directory ./TestResults/shortlinks --verbosity normal
```

### Shooting Range deployment gates

```powershell
dotnet test MorWalPizVideo.ShootingRange.Tests/MorWalPizVideo.ShootingRange.Tests.csproj --configuration Release --no-restore --filter FullyQualifiedName~ShootingRange --logger "trx;LogFileName=shooting-range-related.trx" --results-directory ./TestResults/shooting-range --verbosity normal
dotnet test MorWalPizVideo.ShootingRange.Tests/MorWalPizVideo.ShootingRange.Tests.csproj --configuration Release --no-build --filter FullyQualifiedName~ShootingRangeSqlServerTests --logger "trx;LogFileName=shooting-range-sqlserver.trx" --results-directory ./TestResults/shooting-range --verbosity normal
```

The second command is the environment-dependent real-SQL-Server gate. It
creates and drops an isolated database, so use only a disposable SQL Server
instance. It must not be substituted for the normal local in-memory API run.

### Central frontend CI shape

The central workflow installs dependencies, builds shared packages, and then
runs each matrix workspace:

```powershell
yarn --cwd frontend install --frozen-lockfile
yarn --cwd frontend build:shared
yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false
```

Replace `back-office-spa` with another workspace from the frontend table.

## Reporting a Failure

Include:

- the exact repository-relative project or workspace path;
- the exact command, including filter, test name, configuration, and working
  directory;
- whether dependencies were restored or installed;
- the platform and SDK/Node/Yarn versions;
- the first failing test name and whether the result came from local output or
  a TRX file.

This makes a request such as “BackOffice Admin SPA tests are failing”
actionable without guessing whether the failing surface is the frontend
workspace, the mixed .NET BackOffice project, or a deployment-specific filter.
