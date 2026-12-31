# Taskly quick start

Type in the blank document and press Enter for the next task. Tab nests a task and Shift+Tab brings it back up. Open Lists with Ctrl+B. Select the gear at the bottom of Lists to open **Settings**. Changes save immediately. Close the page with Escape.

## Install or move Taskly

The [Windows build instructions](../README.md#install-taskly-in-windows) cover both the installer and the portable ZIP. The installer places Taskly in `%LOCALAPPDATA%\Programs\Taskly`. Open it from Start or the optional desktop shortcut. To remove the app, use **Windows Settings → Apps → Taskly → Uninstall**. Your lists and backups stay on the computer.

If you use the portable ZIP, extract it first. Keep the EXE in a stable location if you enable startup. Moving between builds on the same account keeps your data. Before switching computers, [make a backup](BACKUP_AND_RECOVERY.md) and copy it to the new PC.

## Working in the document

- Click a title, heading or task to edit it. Click away to confirm. Blank drafts disappear. Checkboxes and text work independently.
- Use the top-left toggle to open **Lists**. Right-click a list for rename, duplicate, reordering and deletion. Duplicates receive independent identifiers.
- Select **Add heading** to start a section. Its right-click menu offers removing only the heading or moving the whole section to Trash. The chevron folds the section or subtree.
- Drag the six-dot handle. Drop at a task edge to reorder, in its center to nest, on a heading to move into that section or on a sidebar list to move across lists. The notebook row targets the current list’s unheaded section. Right-click for move commands.
- The top-right menu controls completed visibility. Completed tasks stay in place. Completing a parent leaves its children unchanged. Unfinished descendants remain accessible when completed tasks are hidden.
- Use **Completed** to reopen a task. **Trash** supports restore and confirmed permanent deletion. Emptying Trash is always manual. Permanent removal clears undo history.

## Keyboard shortcuts

| Keys | Action |
| --- | --- |
| Ctrl+N / Ctrl+Shift+N / Ctrl+Alt+N | New task / heading / list |
| Ctrl+B | Show or hide lists |
| Ctrl+F | Search this list. Select **All lists** to widen the search. Use arrows and Enter to navigate. |
| Enter | Confirm a task and insert a sibling below it, or confirm a heading or title |
| Shift+Enter | Insert a line break in a task |
| Tab / Shift+Tab in task text | Indent under the preceding sibling / outdent |
| Ctrl+Tab / Ctrl+Shift+Tab in an editor | Move focus forward / backward without changing nesting |
| Alt+Up / Alt+Down | Reorder the focused task among siblings |
| Ctrl+D | Duplicate the focused task and its children |
| Delete | Move a task to Trash with its checkbox focused. In text, delete characters. |
| Space | Toggle a focused checkbox |
| Ctrl+Z / Ctrl+Y or Ctrl+Shift+Z | Undo / redo. The search field keeps its own text history. |
| Escape | Cancel editing or dragging, or dismiss a panel |

## Set a reminder

1. Hover over an unfinished task and select the bell, or right-click the task and select **Set reminder**.
2. Choose a local date, enter a 24-hour time such as 14:30, and choose Once, Daily or Weekly.
3. Select **Save**. A green bell stays beside scheduled tasks. Hover for the next time. Select it again to change or remove the schedule.

A Windows notification shows the task text. Select the notification body to open the task, snooze for 5, 10 or 30 minutes, or choose **Mark as Done**. Expand the notification if the buttons are hidden. Snoozing keeps the original repeat time. Completing a task cancels its schedule. Completing a parent leaves its unfinished children alone. Moving a branch to Trash cancels its reminders. Undo can restore them. Duplicate tasks start without reminders.

**Desktop notifications** pauses or resumes delivery. **Play a sound** follows Windows sound settings. Windows notification permissions, Focus Assist and Do Not Disturb can silence or hide alerts. Check Windows Settings → System → Notifications if a banner is missing. An alert already handed to Windows is treated as delivered. Notification text may be visible on the lock screen.

## Background reminders and startup

By default, closing the window exits Taskly. **Keep Taskly in the tray on close** lets reminders continue after closing the window. Double-click the tray icon or choose **Open Taskly**. Choose **Exit** to save and quit completely. A failed save needs attention before Taskly can close.

**Start Taskly with Windows** is off by default. Turn it on for this Windows account to launch the current EXE at sign-in. Choose **Start minimized** to start in the taskbar, or in the tray when background operation is enabled. Opening the EXE yourself always brings the window forward. After moving the EXE, turn startup off and back on from its new location. If Windows has disabled the entry, enable it under Settings → Apps → Startup.

Taskly cannot send new alerts while it is closed or the PC is asleep. On reopening, resuming or enabling notifications, Taskly shows one missed alert per overdue task. Repeating reminders continue at the next scheduled time.

## Backup and restore

Use **Create backup** or **Restore backup…** in Settings. Read the [recovery guide](BACKUP_AND_RECOVERY.md) before replacing data.
