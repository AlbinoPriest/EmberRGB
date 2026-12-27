# Manual app and companion updates

Preferences → **Check for updates** checks published EmberRGB releases, then compatible AmbientLite companion releases. It does not check on startup or run a background updater. Lighting and saved settings continue working offline.

If an update is available, **Download update** stages and validates it. **Restart to update** then closes EmberRGB and the companion it owns, replaces the validated files and reopens EmberRGB. Standard per-user installations are supported; portable copies should use Install.ps1 first. Settings remain in their existing AppData folders. A full app update retains a newer installed compatible companion rather than downgrading it to the older bundled copy. The updater never requests elevation, changes the protected network task/driver or runs a downloaded installer/script.

The 0.15.0 binary still checks the original development repository. Install updates manually from [public releases](https://github.com/AlbinoPriest/EmberRGB/releases). Version 0.16.0 and later use public GitHub HTTPS endpoints for both the app and companion. No GitHub account or CLI is required.

Setup-managed installs open the exact GitHub release selected by the update check. ZIP-based updates remove failed downloads immediately when possible. A manual check also clears marked download folders older than seven days. Unknown folders, redirected directories and stages with rollback backups are preserved.

## Independent AmbientLite releases

AmbientLite remains its own repository and standalone app. Its package.ps1 additionally creates `AmbientLite-<version>-companion.zip` and `AmbientLite-companion-update.json`. Publish both on the matching GitHub release. EmberRGB can install that compatible companion directly, without a new EmberRGB bundle or manual file copying.

Only releases carrying this metadata are eligible. An ordinary standalone installer/EXE, a source commit, or an older release without the companion manifest is not an engine update. The manifest declares schema 1, local control protocol 1 and minimum EmberRGB 0.12.0. Protocol changes need a compatible host release and tests before publishing new metadata. Old clients do not silently install incompatible engines.

## Package integrity and installation

Metadata and assets come from the fixed AlbinoPriest/EmberRGB or AlbinoPriest/ambientlite release repositories. Release tag/version must match. A SHA-256 digest covers the ZIP and each included file. Extraction rejects traversal, rooted/ADS/reserved paths, duplicate entries, links, unexpected files and oversized archives. Mandatory executable/license/marker files and executable version are checked before staging completes, and file hashes are checked again before replacement.

Hashes detect corruption or changes relative to the release metadata; they are not publisher signatures. The updater trusts the repository/release publisher and GitHub HTTPS/authentication. There is no claim that unsigned binaries are Authenticode verified.

The helper starts from a random cache folder, verifies the parent is the installed EmberRGB in the same Windows session, acknowledges readiness, then waits for that process to exit. It does not force-kill apps. A separately running bundled AmbientLite must close before replacement. Each new file is copied to a temporary file and atomically replaced; previous files are retained under that update's `backup` folder and prior replacements are rolled back if an operation fails. A rollback failure can require restoring those backup files after closing the app. Cache/backup folders are under `%LOCALAPPDATA%\EmberRGB\Updates` and can be removed manually after successful updates with the app closed.

## Publishing EmberRGB

Run `Package.ps1` and check the Windows release workflow for the same commit. Tag the tested revision as `v<version>`. Attach the setup executable, full ZIP, `EmberRGB-update.json` and SHA-256 checksums to a draft release. Verify the uploaded assets before publishing. The 0.16.0 desktop updater skips drafts and prereleases, then fetches only the newest eligible manifest. Setup-managed installs use Setup for upgrades.
