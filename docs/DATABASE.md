# Local storage and recovery

## Files and ownership

Taskly creates `%LOCALAPPDATA%\Taskly\Data\taskly.db` on first normal launch. SQLite may create temporary journal files alongside it. An exclusive handle on `taskly.db.lock` prevents two Taskly writers. The empty lock file can remain after exit. Only the open handle signals ownership.

The database contains ordinary local SQLite data. It has no application-level encryption or network dependency. For a consistent live snapshot use **••• → Create backup**. [Backup and recovery](BACKUP_AND_RECOVERY.md) covers the file locations and restore options. A per-session Windows event named with the account SID and profile activates the primary window. The file handle still protects the database across sessions.

## Schema version 3

All three content tables use GUID text primary keys, integer `sort_order`, UTC `created_utc` and `updated_utc`, and nullable `deleted_utc`. The order is relative to the immediate parent. Sparse keys allow insertion between siblings. Exhausted gaps are renumbered in order.

| Table | Other columns and relationships |
| --- | --- |
| lists | title |
| categories | title, list_id → lists, inbox, collapsed |
| tasks | text, category_id → categories, nullable parent_id, collapsed, nullable completed_utc, generated is_complete and nullable reminder JSON |
| settings | Singleton id 1, preferences JSON with current list GUID, Dark, Sidebar, ShowCompleted, Width, Height, Left, Top, Maximized, Notifications, Sound, Background and StartMinimized |

Every list has one internal inbox category for tasks without a heading. A unique partial index protects it. A composite foreign key from (parent_id, category_id) to (id, category_id) keeps a child in the same category as its parent. Foreign keys are enabled for each connection and checked at transaction commit. The move logic rejects cycles before editing. Startup also checks foreign keys and walks parent chains.

Order indexes cover lists, categories and sibling tasks. A partial index covers completion times. Search is case-insensitive over the loaded in-memory Unicode text. The UI creates visual rows only for the visible document and its virtualization cache.

## Creation and migration

`TaskStore.Load` reads `PRAGMA user_version` within a transaction. A new empty database gets the base schema, collapsed states, nullable task reminders and one empty To-do list. Versions 1 and 2 upgrade in place only after a separate, verified SQLite migration snapshot succeeds. The migration adds a nullable column without rewriting existing tasks. New preferences have backward-compatible defaults. Unknown unversioned tables, newer versions, corrupt files and invalid hierarchies stop startup. Existing content is never reset to resolve an error.

For future migrations, append a versioned transactional step, validate the resulting relationships before commit, and test both upgrade and rollback on isolated copies. Keep the existing IDs and order.

## Writes and failures

The UI sends immutable changed rows and settings to one background queue. The writer coalesces pending updates by ID and commits parameterized inserts, updates and removals together. Structural changes queue immediately. Valid typing queues after 300 ms of inactivity. Focus loss, Enter, list changes and closing commit the current edit. Escape queues the original state or removes a previewed draft. The session history keeps the before and after values for up to 80 actions.

A failed transaction rolls back. The queue retains the latest value for each affected row. Retry drains it in order. A failed shutdown flush keeps Taskly open. Do not force-close the process while unsaved changes are reported. If opening fails, check for an existing instance, disk space, permissions, the database version and locks. Preserve the original file while investigating.

## Reminders

A task's reminder stores the next UTC instant, frequency, optional snooze and the last alert's unique ticket. The scheduler indexes due tasks in memory and arms one dispatcher timer. Clock changes, resume and startup reevaluate the next deadline. It advances overdue repeats to the next local calendar occurrence and commits the ticket before sending a Windows toast. Only the current ticket can act. A consumed one-time reminder retains the ticket so it can still be snoozed. A crash or notification failure after commit can lose a banner. This ordering prevents replay on restart.

Sign-in launch is stored separately in the Windows account's Run key. The app never enables it on import or restore.

## Trash

Ordinary deletion stamps the selected root. Its descendants keep their links and become hidden with it. Restore retains the original position where possible. If the original parent is unavailable, a task returns to the surviving category or the active list’s inbox. A heading without an available list returns to the active list. Removing the last list creates an empty replacement.

Confirmed permanent deletion removes the selected subtree, including its contents. Empty Trash removes all deleted roots and their descendants. Both clear session undo history. No automatic purge runs.

## Snapshots and interchange

The serialized writer marks changed content with an empty `taskly.db.changed` sidecar. It checks for a pending daily snapshot on opening, after commits and at the local day boundary. After the first successful daily snapshot the marker clears. Further changes that day retain the marker for the next day. A preferences-only write does not itself request a snapshot. Pruning matches generated daily names only. Backup failure is reported independently of a successful save.

`TaskStore.Backup` invokes SQLite BackupDatabase into a unique staging file, closes the connections, verifies integrity, schema, foreign keys and the loaded model, then renames it. Reads accept Taskly databases v1 through v3. No external database file replaces the live database. Restore imports validated records into the existing schema.

JSON is a UTF-8 object containing `FormatVersion` 1, `SchemaVersion` 3 (also reads 2) and `Data` with `Entries` and `Settings`. Entries use string kind names, GUIDs and UTC timestamps. The complete export includes Trash. A list export includes its inbox, headings and attached task trees, including deleted records. Export flushes a staging file before publishing it. The reader rejects duplicate properties, unsupported versions and unknown fields. Validation checks unique IDs, one inbox per list, active list, parent types, category boundaries, cycles, timestamps and finite placement.

File actions end editing and drain pending writes before reading. Input stays disabled while a transfer runs. Append creates a fresh ID map and adds lists in order, preserving local preferences except for the selected list. Replacement requires a verified pre-operation backup. Each import or restore applies rows and settings in one transaction and reads them back before commit. Failed transactions roll back. After success the UI reloads the document and starts a fresh history.

## Test isolation

The test runner uses unique directories beneath `%TEMP%\TasklyTests`. The executable’s `--temporary` option uses `%TEMP%\TasklyChecks`. Neither reads nor seeds the production database. The sample provider is compiled only in the test project.
