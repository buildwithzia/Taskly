# Taskly v1.1.0 · Phase 03

## Changes

- Open **Settings** from the gear at the bottom of Lists. Choose Light or Dark, control notifications and sound, change startup and tray behavior, or create and restore backups. The app shows its build version and saves changes automatically.
- Hover over an unfinished task to set a local date and time. Choose Once, Daily or Weekly. Windows desktop alerts support 5, 10 and 30 minute snoozes and **Mark as Done**. The bell stays visible while a reminder is scheduled.
- Enable **Start Taskly with Windows** for the current account. Optional minimized startup uses the taskbar or tray. Choose **Exit** from the tray to save and quit. Startup and background operation default to off.
- Missed occurrences are combined into one notification per task when Taskly resumes. The app arms one reminder timer and stops it when there is no deadline.

## Upgrade

Use Windows 10 version 2004 or newer, or Windows 11 x64. Close any older Taskly process first. Run `Taskly-Setup-1.1.0.exe` from the [local build](../README.md#install-taskly-in-windows) for a per-user installation with a Start Menu entry, optional desktop icon and Windows uninstall support. An existing Taskly startup command follows the installed copy. For portable use, keep the EXE in a stable location before enabling startup. The [packaging script](../scripts/publish.ps1) creates the unsigned installer, single-file, folder and framework-dependent distributions plus SHA-256 checksums.

The first launch verifies a migration backup before upgrading an existing v1 or v2 database to schema 3. Schema 3 still accepts earlier backups and v2 JSON. Older applications cannot open an upgraded database. See [recovery](BACKUP_AND_RECOVERY.md).

## Verification limits

The published single-file EXE registered and removed a temporary per-user startup value, started minimized in the tray, posted a silent test reminder to Windows and exited through its tray menu. The check inspected the native notification and called its action handlers directly. A full Windows sign-out, physical banner button clicks, audible playback, sleep across a deadline and installation on a second PC remain unverified.

Windows settings may block notifications or sign-in launch. To prevent duplicates, Taskly saves the advanced schedule before sending a toast. A crash or failure between these operations can skip an alert. [User guide](USER_GUIDE.md) · [Verification log](PROJECT_TRACKER.md)
