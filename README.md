# Taskly

**An offline to-do list for Windows.** Type a task, press Enter for the next one, and use Tab to turn it into a subtask. Taskly saves your lists on your PC. You don't need an account or an internet connection to use it.

[Get started](#get-started) · [User guide](docs/USER_GUIDE.md) · [Release notes](docs/RELEASE_NOTES.md) · [Contribute](CONTRIBUTING.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/taskly-dark.png">
  <img src="docs/screenshots/taskly-light.png" alt="Taskly showing a weekend hiking list with a completed task, nested steps and a reminder to check the weather" width="1036">
</picture>

[Light theme](docs/screenshots/taskly-light.png) · [Dark theme](docs/screenshots/taskly-dark.png) · [Settings](docs/screenshots/phase03/settings.png) · [Search](docs/screenshots/phase03/search.png)

## Get started

Taskly runs on **64-bit Windows 10 (version 2004 or later) or Windows 11**.

This repository contains the source code. To run Taskly now, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and open PowerShell. If you have Git installed, run the following commands.

```powershell
git clone https://github.com/buildwithzia/Taskly.git
cd Taskly
dotnet run --project src/Taskly -c Release
```

You can also use **Code → Download ZIP**, extract the source, open PowerShell in the folder containing `Taskly.slnx` and run the last command. The first build downloads dependencies from NuGet.

### Install Taskly in Windows

To build the installer locally, close the running app and run `.\scripts\publish.ps1` from the repository root in an interactive Windows session. The script builds and tests the app before creating the files in `artifacts\release`.

| Choose | What to open |
| --- | --- |
| **Install for your account** | Run `Taskly-Setup-1.1.0.exe`. It adds Taskly to Start and Installed apps, with an optional desktop shortcut. No administrator rights required. |
| **Run a portable copy** | Extract `Taskly-1.1.0-win-x64.zip` and open `Taskly.exe`. The runtime is included. |

Both builds are unsigned. They use the same local data for your Windows account. Moving the EXE to another computer leaves your lists behind. [Back up and transfer your lists](docs/BACKUP_AND_RECOVERY.md) before switching PCs.

## Everyday use

- **Organize a list.** Add headings, drag the six-dot handle to reorder tasks, and fold a section to hide its contents. Completing a parent leaves its subtasks unchanged.
- **Find a task.** Press **Ctrl+F** and select **All lists** to search every list. Reopen finished tasks from **Completed** and recover deleted items from **Trash**.
- **Set a reminder.** Hover over a task and select the bell. Pick a date and time, then choose Once, Daily or Weekly. Windows notifications let you snooze for 5, 10 or 30 minutes or mark the task done.
- **Keep reminders running.** Press **Ctrl+B** and open the gear at the bottom of Lists. Enable **Keep Taskly in the tray on close** to receive reminders with the window closed. **Start Taskly with Windows** opens the app at sign-in. Both default to off. On reopening, Taskly shows one missed reminder per overdue task.

## Keyboard shortcuts

| Keys | Action |
| --- | --- |
| Ctrl+N / Ctrl+Shift+N / Ctrl+Alt+N | Add a task, heading or list |
| Enter / Shift+Enter | Start the next task or add a line break |
| Tab / Shift+Tab | Indent or outdent a task |
| Alt+Up / Alt+Down | Move a task among its siblings |
| Ctrl+D | Duplicate a task and its subtasks |
| Ctrl+Z / Ctrl+Y | Undo or redo |

[All shortcuts and editing commands](docs/USER_GUIDE.md#keyboard-shortcuts)

## Where your data lives

Taskly saves to `%LOCALAPPDATA%\Taskly\Data\taskly.db` using SQLite. Automatic backups cover the last seven days with changes. Use **Settings → Create backup** for a verified copy before upgrading. Uninstalling Taskly leaves your lists and backups in place.

The database, snapshots and JSON exports contain readable task text. Windows can also display reminder text on the lock screen. Use sample data when [reporting a problem](https://github.com/buildwithzia/Taskly/issues/new/choose).

## Development

Taskly uses C#, WPF, .NET 10 and SQLite. The [contributing guide](CONTRIBUTING.md) explains how to run a disposable workspace, test changes and build the installer.

[Database design](docs/DATABASE.md) · [Design system](docs/DESIGN_SYSTEM.md) · [Performance](docs/PERFORMANCE_REPORT.md) · [Test coverage](docs/PROJECT_TRACKER.md) · [Roadmap](docs/PROJECT_PLAN.md)

Taskly is available under the [MIT license](LICENSE).
