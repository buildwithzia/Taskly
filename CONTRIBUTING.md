# Contributing to Taskly

Taskly is a Windows desktop app for people who want to type a list and keep it on their PC. When proposing a change, describe the task you want to finish and where the current workflow gets in your way.

## Report a problem

Check [existing issues](https://github.com/buildwithzia/Taskly/issues) first. Include the version from **Settings**, your Windows version, how you installed Taskly and the smallest example that reproduces the issue. Use fictional tasks. Keep databases, backups, exports, usernames and private notification text out of public issues and screenshots.

If a save fails, keep Taskly open and try **Retry** before closing. Read the [recovery guide](docs/BACKUP_AND_RECOVERY.md) before replacing any files.

## Run a development copy

Use Windows 10 version 2004 or later or Windows 11 on x64, with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Run these commands in PowerShell from the repository root. The first restore needs access to NuGet.

```powershell
dotnet restore Taskly.slnx
dotnet build Taskly.slnx -c Release --no-restore
dotnet run --project src/Taskly -c Release --no-build -- --temporary
```

The last command opens a new workspace under `%TEMP%\TasklyChecks`. Startup registration is disabled in the temporary UI. Without `--temporary`, development builds share the installed app's database. Close a running build before rebuilding it. If Taskly stays in the tray, use **Exit**.

## Test a change

The tests run as a console application and return a nonzero exit code on failure. Each run uses a new directory under `%TEMP%\TasklyTests`.

```powershell
dotnet run --project tests/Taskly.Tests -c Release --no-build
dotnet run --project tests/Taskly.Tests -c Release --no-build -- --visual
dotnet run --project tests/Taskly.Tests -c Release --no-build -- --scale
```

- The first command covers editing, persistence, migrations, recovery and reminders.
- The visual suite opens real WPF windows. Give it an interactive desktop and leave focus with the test windows. It prints the folder containing screenshots, including the light and dark README examples.
- The scale suite exercises lists through 50,000 tasks and reports timings and memory. Use it when changing layout, search or storage.

## Package a Windows build

Run `.\scripts\publish.ps1` in an interactive Windows session. The script builds Debug and Release, runs the core and visual suites, and checks each Windows package on two launches. It writes the installer, ZIP files, extracted builds and checksums to `artifacts\release`. It moves a previous local release to a separate folder. Publishing here is a local build step. It does not upload anything to GitHub.

To rebuild just the installer from an existing matching single-file build, run `.\scripts\installer.ps1`. The script downloads the pinned Tools.InnoSetup 6.7.3 NuGet package on first use and checks its SHA-256 before extraction. The installer is unsigned.

For a separate Windows integration check, run the following with the matching version path.

```powershell
.\scripts\check-desktop.ps1 -Exe .\artifacts\release\Taskly-1.1.0-win-x64\Taskly.exe
```

This check briefly writes and removes a uniquely named startup value for the current Windows account, posts a silent notification, checks its actions and exercises the tray menu. It uses an isolated workspace. It cannot verify a real Windows sign-in or a physical click on a notification.

## Where to make changes

| Area | Location |
| --- | --- |
| Task records and reminder timing | [Models](src/Taskly/Models) |
| Editing, tree operations, undo and search | [ViewModels](src/Taskly/ViewModels) |
| SQLite, backups, notifications and Windows integration | [Services](src/Taskly/Services) |
| Window layout, keyboard input and navigation | [MainWindow.xaml](src/Taskly/MainWindow.xaml) and the adjacent partial classes |
| Shared controls and colors | [Controls](src/Taskly/Controls), [Styles](src/Taskly/Styles) and [Themes](src/Taskly/Themes) |
| Sample data and executable checks | [Taskly.Tests](tests/Taskly.Tests) |

## Open a pull request

Work on a branch in your fork and target `main`. Explain the user-visible change and list the checks you ran. For UI changes, include screenshots in both themes when practical. For schema changes, include an upgrade test with existing data and a failure case that verifies the original database survives. Keep generated packages and personal data out of commits.

[Design system](docs/DESIGN_SYSTEM.md) · [Database design](docs/DATABASE.md) · [Performance measurements](docs/PERFORMANCE_REPORT.md) · [MIT license](LICENSE)
