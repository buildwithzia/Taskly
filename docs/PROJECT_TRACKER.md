# Taskly project tracker

**Phase 03 · Taskly v1.1.0 · 31 December 2026**

## Phase 03 verification

The [publish script](../scripts/publish.ps1) creates the single-file EXE, self-contained folder and framework-dependent builds in the local `artifacts/release` directory. All three passed two temporary-profile launches, SQLite, transfer, restart and shutdown checks. The previous release is retained separately. All 484 entries in the local checksum manifest were rechecked.

| Check | Observed result |
| --- | --- |
| Debug and Release | Zero warnings and errors |
| Core and persistence | 107 checks passed, including v1/v2 migrations, blocked migration snapshot, old JSON, preference defaults, missed reminders, duplicate suppression, all three snoozes and cancellation |
| WPF | 49 checks passed, including theme, settings backup, notification and sound preferences, reminder editor, scheduled indicator and binding diagnostics |
| Scale | 10 checks passed through 50,000 tasks. [Performance report](PERFORMANCE_REPORT.md) |
| Published single-file EXE | A unique value under the actual user Run key was written, read back with quoted path and startup flag, and removed. The second launch used the startup flag and persisted tray and minimized preferences. |
| Windows notifications | Windows history contained one silent overdue toast with all action payloads. Programmatic action handlers snoozed, rejected a stale command and completed a task. |
| Installer | The per-user installation matched the published EXE. Windows registered the Start Menu entry, desktop shortcut and uninstaller. The installed copy passed a temporary-profile launch test. |
| Tray | The test invoked Open Taskly, closed to the tray and invoked Exit. The process exited successfully. A separate second-instance activation test also passed. |

Physical clicks on Windows notification buttons, sound, a real sign-in, suspend/resume and clean-machine installation remain unverified. File replacement and restore are tested at the storage layer. Native file-picker interaction remains manual. The settings screenshot uses an isolated test profile with startup registration disabled.

[Release notes](RELEASE_NOTES.md) · [Quick start](USER_GUIDE.md) · [Database](DATABASE.md)

## Phase 02 archive · 31 December 2026

## Delivered

- SQLite schema v2, a single local writer, transactional automatic saving, debounced text, explicit retry and shutdown protection. [Database guide](DATABASE.md)
- Blank first launch with a focused input, unheaded tasks, editable lists, duplication, sidebar navigation, ordered headings and nested subtasks.
- Native drag-and-drop with insertion or nesting cues, auto-scroll and context-menu or keyboard alternatives.
- Completed visibility and history, highlighted cross-list search, 80-operation session undo/redo, recoverable Trash and confirmed permanent removal.
- Saved theme, active list, sidebar, completed visibility, collapsed rows, placement and maximized state. [Shortcuts and development commands](../README.md)

## Verification

Windows 10 x64 build 19045 with SDK 10.0.405, Windows Desktop 10.0.16 and a 125% display. NuGet restore succeeded. Debug and Release each built with zero warnings and zero errors.

| Suite | Result |
| --- | --- |
| Isolated business logic and database | 49 checks passed, including reopening, rapid edits, Escape after autosave, Unicode and long text, ordering, subtree moves, undo/redo, Trash, migration, invalid files, foreign keys, locks and retry |
| WPF interaction and layout | 37 checks passed, including shortcuts, inline editing, visible recovery controls, closing with pending text, focus, narrow layout, real WPF captures and scrolling a 10,000-task document |
| WPF diagnostics | No binding warnings, binding errors or unhandled exceptions observed in the final run |
| Release launch | Three isolated launches opened responsive Taskly windows and exited with code 0 |

The executable test project uses temporary databases. Sample tasks are compiled only into tests. UI checks invoke WPF controls, handlers and keyboard paths programmatically. They do not simulate the complete Windows input stack.

## Measurements

Release test on this PC with generated English task descriptions in one list. Times are single observations in milliseconds, including transaction commit for writes. Reopen includes SQLite load, validation and document projection. Search counts all matches in memory. It excludes screen painting.

| Tasks | Insert | Reopen | Search | Toggle and flush |
| ---: | ---: | ---: | ---: | ---: |
| 100 | 13 | 3 | <1 | 11 |
| 1,000 | 28 | 10 | <1 | 11 |
| 10,000 | 187 | 148 | 8 | 12 |

At 10,000 tasks, the WPF test realized 18 editors at first layout. It reached the final task, recycled editors and switched lists successfully.

Three Release launches with separate empty test databases took 1,195, 852 and 926 ms from process start to the first detected window handle. These are neither controlled cold-start nor first-paint timings. Working set at nine seconds ranged from 146.0 to 147.2 MiB. On the final run it was 146.6 MiB at 20 seconds. Process CPU time increased by 296.875 ms over seconds 4–9 and by 31.25 ms over seconds 15–20. The initial editor was focused.

Phase 01 recorded 849 ms to a window handle, 153.6 MiB working set and 0 ms CPU over five seconds. The Phase 02 early idle sample is higher. Profile the focused editor and rendering in Phase 03. Memory remains above the original 80 MB target.

## Visual comparison

The client-area PNGs are WPF RenderTargetBitmap captures at 96 DPI from the running test window. They exclude native chrome. At the comparison width the Phase 01 and Phase 02 captures have the same sample line breaks, notebook, text alignment, checkbox spacing and section rhythm. New controls include navigation, search, list options and collapse affordances.

[Phase 01 light](screenshots/light.png) · [Phase 01 dark](screenshots/dark.png) · [First launch](screenshots/phase02/first-launch.png) · [Light](screenshots/phase02/light.png) · [Dark](screenshots/phase02/dark.png) · [Sidebar](screenshots/phase02/sidebar.png) · [Nested](screenshots/phase02/nested.png) · [Search](screenshots/phase02/search.png) · [Completed](screenshots/phase02/completed.png) · [Trash](screenshots/phase02/trash.png)

## Outstanding checks recorded at the end of Phase 02

- Validate actual pointer dragging, near-edge scrolling, drop cues, Escape during a native drag, physical shortcuts, IME composition, screen readers, reduced motion and multi-monitor disconnection. Move logic and keyboard handler checks passed. Real device coverage remains open.
- Search and data models are resident in memory. Only document visuals are virtualized. Profile larger, deeply nested and multilingual workloads.
- Test cold startup, idle CPU and private memory, additional DPI settings and 2560 × 1440 hardware. Phase 01 covered 1366 × 768 and 1920 × 1080 windows at 125%.
- Automatic backups, JSON import/export, production hardening and self-contained portable distribution remain scheduled for Phase 03.
