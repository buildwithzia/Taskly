# Backup and recovery

Taskly saves to `%LOCALAPPDATA%\Taskly\Data\taskly.db`. Use **Settings → Create backup** for a verified snapshot while Taskly is open. Manual and automatic snapshots are stored in `%LOCALAPPDATA%\Taskly\Backups`. Copy important backups to another drive. Backups and exports contain readable task text and reminder times.

1. Save a current backup. Choose **Settings → Restore backup…** and select a Taskly database from schema 1, 2 or 3.
2. Review the item counts. Confirm only if you intend to replace all lists, Trash and workspace preferences. Taskly verifies a safety snapshot before replacement.
3. Check your lists and reminder times. An older snapshot may contain an overdue or previously delivered reminder. Windows sign-in registration remains local to this account.
4. To reverse a replacement, restore the matching **BeforeRestore** or **BeforeImport** snapshot.

The list menu also exports and imports JSON. Select **Yes** during import to append independent lists with new IDs. Appending scheduled tasks creates independent schedules. Select **No** to review the replacement option. Changes are transactional.

Automatic backups retain seven changed days. Before a schema upgrade, Taskly verifies a separate **Migration** snapshot. Older builds cannot read schema 3. For rollback, preserve the newer database and use the matching pre-upgrade backup with the old build. If opening or saving fails, keep your files, check permissions and disk space, and retry. Do not delete the database to recover from a startup error.
