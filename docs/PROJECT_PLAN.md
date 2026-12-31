# Taskly roadmap

## Phase 01 · Foundation and document UI — complete

- Establish the .NET 10 WPF solution, lightweight MVVM structure and CLI workflow.
- Match the supplied document layout, native window behavior, vector notebook, checkboxes and light and dark themes.
- Support in-memory inline editing, keyboard navigation, completion, task insertion and deletion, and category creation.
- Verify both build configurations, inspect WPF captures, exercise the interactions and record performance observations.

## Phase 02 · Task management and local data — complete

- Initialize a blank document and local SQLite schema v2 with stable identifiers, migrations, ordering, serialized automatic saves and failed-write recovery.
- Support multiple lists, categories, nested subtasks, drag-and-drop ordering and undo/redo.
- Add cross-list search, completed task history, preference restoration, Trash, confirmation for permanent removal and keyboard alternatives.
- Validate restart behavior, recovery and document interactions on isolated databases. See the [verification log](PROJECT_TRACKER.md) and [database guide](DATABASE.md).

## Phase 03 · Taskly 1.1.0 — implemented and packaged

- Migrate safely to schema 3 for per-task reminders, add a settings page, optional Windows startup and tray operation, and provide verified local recovery, daily retention, safety snapshots, JSON interchange and a small file menu.
- Reduce rendering memory and repeated tree work, bound error reports, coordinate activation and flush pending edits at shutdown.
- Build and exercise three x64 variants, run scale tests through 50,000 tasks and record [measurements](PERFORMANCE_REPORT.md).
- Record [coverage and outstanding environment checks](PROJECT_TRACKER.md). Cold boot, clean Windows machines, additional displays and physical input still need independent verification. The preferred memory and warm startup goals remain open.

Keep every phase offline. Preserve the document layout and keep secondary actions out of the reading path.
