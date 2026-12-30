# ADR-037: VideoImporter Windows Installer and Local Data

- **Status:** Accepted
- **Date:** 2026-12-30

## Context

VideoImporter is a Windows x64 WPF application without an install/update
procedure. Its SQLite database and tenant selection previously depended on the
process working directory, and its `appsettings.json` was not included in
publish output. An installed application must run from a stable per-user
installation location, preserve user data on update, and keep credentials out
of its artifact.

The operator has confirmed x64, manual updates by installer, and no existing
database to migrate.

## Decision

- Build a self-contained `win-x64` application and per-user Inno Setup installer
  using a manually triggered GitHub Actions workflow. The workflow runs the
  Windows VideoImporter tests, uses .NET 11 and pinned Inno Setup 6.4.3, and
  uploads a versioned artifact with 90-day retention.
- Install application files under the current user's LocalAppData Programs
  directory. Reusing the stable Inno Setup AppId lets a higher-version
  installer update the existing installation; the installer rejects a
  downgrade based on its stored display version. Uninstall leaves application
  data intact.
- Store SQLite and tenant selection under
  `%LOCALAPPDATA%\MorWalPiz.VideoImporter\`; development runs use a separate
  `Development` subdirectory. Resolve paths independent of process working
  directory. Do not attempt legacy database discovery or import.
- Load packaged default JSON relative to the application base directory. Keep
  user secrets, Key Vault access, OAuth state, and local API configuration out
  of the installer artifact.
- Updates are manually built and run by the operator. Automatic update
  discovery, GitHub Releases, signing, and publication to an external host are
  out of scope.

## Consequences

- The installed app does not require a separately installed .NET runtime.
- GitHub Actions artifacts are temporary and obey repository access settings;
  operators retain previous installers and database backups locally.
- The unsigned installer can trigger Windows unknown-publisher warnings.
- The target user must configure Azure identity and Key Vault access for the
  `credentials-morwalpiz` secret before the first launch; API endpoint/key are
  configured separately in the app.
- Application updates preserve SQLite, but the database has forward-only
  migrations. Running an older binary after an update may fail until a
  compatible backup is restored.

## Validation

The source, workflow, and Inno Setup definition are checked in. A GitHub
workflow run, compiled Windows installer, and interactive install/update on the
target machine are separate operational evidence and are not implied by this
ADR.

The Windows-targeted test project cross-built on Linux with 168 warnings and no
errors (including nullable diagnostics in existing classes). A self-contained
`win-x64` publish succeeded; its
`appsettings.json` matched the checked-in defaults, and no SQLite database,
tenant settings, or credential JSON was included. Focused WPF tests could not
run because the Linux host lacks `Microsoft.WindowsDesktop.App`. The workflow,
Inno Setup compilation, Windows tests, and interactive install/update remain
unverified until run on Windows.
