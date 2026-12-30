# VideoImporter Windows install and update

## Build and download the installer

The repository workflow builds a self-contained Windows x64 installer. It does
not publish a GitHub Release or require repository secrets.

1. Confirm **Build VideoImporter installer** is present on the repository's
   default branch. GitHub only exposes manually triggered workflows after their
   workflow file reaches that branch.
2. Open **Actions** → **Build VideoImporter installer** → **Run workflow**.
   Select the source branch and enter a new numeric `major.minor.patch` version
   (for example `1.2.3`). Use the default branch unless intentionally testing a
   different revision.
3. Wait for tests, publish, and installer compilation to succeed. A failed
   workflow does not upload an installer.
4. Download the run's `VideoImporter-<version>-win-x64` artifact and extract the
   zip. Keep the prior installer locally for recovery. Workflow artifacts
   expire after 90 days (subject to repository retention policy).

The workflow uses .NET 11 and Inno Setup 6.4.3 on a Windows runner. The target
machine does not need either tool or a separately installed .NET runtime.
Artifacts follow repository access policy; for a public repository, assume
anyone with repository read access can download them. The installer is
unsigned, so Windows may show an unknown-publisher warning. Only run it when
the workflow and source revision are trusted.

The version is enforced by the installer: it upgrades the same per-user
installation and refuses a version older than the currently installed one.

## First install

1. Before first launch, configure Azure access for the Windows user that will
   run VideoImporter:
   - Install Azure CLI and sign in with `az login` (add `--tenant <tenant-id>`
     when your organization requires an explicit tenant).
   - Ask the vault administrator to grant the signed-in identity the **Key
     Vault Secrets User** role on the vault.
   - Set the vault URL in that user's environment. From PowerShell:

     ```powershell
     [Environment]::SetEnvironmentVariable(
         "KeyVaultUrl",
         "https://<vault-name>.vault.azure.net/",
         "User")
     ```

     Sign out and back in so the Start-menu process inherits the updated
     environment. Alternatively, with the source checkout and .NET 11 SDK,
     configure the same non-secret value using:

     ```powershell
     dotnet user-secrets set "KeyVaultUrl" "https://<vault-name>.vault.azure.net/" --project MorWalPiz.VideoImporter/MorWalPiz.VideoImporter.csproj
     ```

   The vault must contain the YouTube OAuth client configuration as the secret
   `credentials-morwalpiz`. VideoImporter requires it at startup. The optional
   image-generation feature reads `ImageGenerationApiKey` from the same vault.
   Do not put secret values in appsettings, the repository, workflow inputs,
   command history, or the installer artifact.

   VideoImporter currently shares its .NET user-secrets identifier with
   InsightScanner. User secrets are local to the Windows account, not included
   in the installer, and both applications read from that same user-secrets
   store. Preserve that identifier when configuring the application.
2. Run the extracted installer. It installs for the current user under
   `%LOCALAPPDATA%\Programs\MorWalPiz.VideoImporter` and adds a Start-menu
   shortcut; administrator rights are not required.
3. Launch **MorWalPiz VideoImporter** from the Start menu.
4. In the application's Settings page, configure the BackOffice endpoint and
   channel-scoped API key that the operator provided. These bootstrap settings
   remain local and are stored in the user's SQLite database. Protect access to
   the Windows account and its local profile accordingly.

The first launch creates the SQLite database and applies the existing EF
migrations. The installed application stores it and the selected tenant at
`%LOCALAPPDATA%\MorWalPiz.VideoImporter\`. A development run using
`DOTNET_ENVIRONMENT=Development` stores them in the `Development` subdirectory
instead. Packaged `appsettings.json` contains only checked-in defaults and is
loaded relative to the installed application, not the current working
directory.

## Manual update

1. Keep a local copy of the last installer and back up
   `%LOCALAPPDATA%\MorWalPiz.VideoImporter\VideoImporter.db` and
   `tenant-settings.json`. Close VideoImporter before copying the database.
2. Run the workflow with a higher version, download and extract its artifact.
3. Close VideoImporter and run the new installer. It updates the same per-user
   installation and does not remove the user-data directory or external
   credentials.
4. Launch from the Start menu and check the expected tenant/settings.

SQLite migrations are forward-only. Do not reinstall an older version against a
database migrated by a newer version unless you first preserve the newer
database and intentionally restore its pre-update backup. Restoring SQLite
does not undo changes already made in BackOffice or YouTube.

## Uninstall and development

The uninstaller removes installed program files and the Start-menu shortcut. It
does not delete `%LOCALAPPDATA%\MorWalPiz.VideoImporter\`, user secrets, Azure
CLI sign-in, YouTube OAuth tokens, or upload-intent records. Remove those
separately only when you intentionally want to delete the user's application
data; review and protect any backups because local state can contain credentials.

For source development on Windows, install the .NET 11 SDK and run the existing
desktop tests from the repository root:

```powershell
dotnet test MorWalPiz.VideoImporter.Tests/MorWalPiz.VideoImporter.Tests.csproj --configuration Release -p:Platform=AnyCPU
```

Set `DOTNET_ENVIRONMENT=Development` only for development launches to keep
their SQLite database separate from the installed app's database. Live
YouTube/BackOffice features still require the credentials and API settings
described above. Inno Setup is needed only when compiling an installer locally;
the GitHub workflow already supplies it.
