# Taskly design system

## Layout

Use a resizable native window centered on launch. Start at 1000 × 800 DIP, capped to the work area, with a 480 × 400 minimum. Use Per-Monitor V2 DPI awareness and layout rounding. Center a single left-aligned reading column capped at 900 DIP. Side insets scale from 37 to 61 DIP to leave room for the drag and collapse targets. Below 500 DIP of available width, reduce the right inset by another 16 DIP.

Begin 24 DIP below the caption. The notebook occupies about 44 DIP. Leave 24 DIP before the title, 37 before the section, 19 before the first category and about 20 before the first task. Allow 9 DIP between task blocks. Reserve 36 DIP for the category’s add action so revealing it never moves a row.

## Type

Use Segoe UI Variable Text or Segoe UI Variable when available, then Segoe UI. Use WPF display text formatting. The sizes below reflect comparison with the supplied image.

| Element | Size in DIP | Weight |
| --- | ---: | --- |
| Page title | 38.5 | SemiBold |
| Section | 28 | SemiBold |
| Category | 23 | SemiBold |
| Task | 18.25 with 30 line height | Regular |
| Secondary controls | 14 | Regular |

Keep headings and visible checkbox edges on the same left axis. Wrapped lines start directly beneath their first word. Use natural wrapping and vertical scrolling only.

## Palette

| Resource | Light | Dark |
| --- | --- | --- |
| Paper | #FCFCFC | #191919 |
| Ink | #111111 | #F2F2F2 |
| Secondary | #555555 | #C6C6C6 |
| Muted | #858585 | #969696 |
| Outline | #A5A5A5 | #737373 |
| Hover | #F3F3F3 | #252525 |
| Accent | #00B75A | #32D583 |
| Completed | #929292 | #858585 |
| Selection | #E8F7EE | #203B2B |
| CheckInk | #FFFFFF | #FFFFFF |
| Focus | #00733B | #67DE9E |

Start in light mode. Replace the palette dictionary on theme change. Resolve colors with dynamic resources and use the stronger focus color for keyboard cues. Keep the native caption and standard Windows system commands.

## Components and interaction

- Use an 18 DIP rounded checkbox on a 32 DIP hit area. Align it to the first line and leave about 10 DIP before text. Show a white vector tick on green and a thin strike on completed text. Restore normal contrast while editing.
- Use the same borderless text presenter for reading and editing, with a focus underline. Text clicks edit independently of completion.
- Reveal Add task on category hover or button focus. Keep it visible in named empty categories. Use the context menu for deletion, alternative move commands and heading removal.
- Fade hover and completion states over 110 ms and new tasks over 130 ms. Honor Windows client-area animation settings.
- Keep the paper surface free of cards, persistent toolbars, shadows, gradients, dashboard metrics and promotional content.

## Phase 02 additions

- First launch focuses a blank task with a muted Add a task hint. A list can have unheaded tasks. Show the section label only when the list contains named headings.
- Keep the sidebar hidden initially. A small toggle opens a 220 DIP column that narrows to 145 DIP on small windows. Use the hover color for its surface, selection color for the active list and monochrome notebook outlines for navigation.
- Indent subtasks by 24 DIP per level. Cap visual indentation as the column narrows. Preserve the true parent chain at every depth. Keep the fold chevron separate from the checkbox.
- Show the six-dot grip on row hover. A green line represents a sibling insertion. A green outline and tint represent a drop inside the target. Escape cancels dragging.
- Keep the magnifier, theme switch and list menu aligned with the notebook. Search, Completed and Trash temporarily replace the document. Use secondary type for context, focus-colored text for matches and the selection brush for highlighting.
- Show an Undo notice for five seconds after ordinary deletion. Dismiss it when another edit begins. A save failure takes precedence and keeps Retry visible until recovery.
- See the [current WPF captures](../README.md) and [keyboard guide](USER_GUIDE.md#keyboard-shortcuts).

## Phase 03 · Settings and task reminders

- Use a single gear below Trash. [Settings](screenshots/phase03/settings.png) shares the document panel, sidebar, typography, existing brushes and Escape behavior.
- Reserve a small area at the right of each task for the bell. Show it on hover and keyboard focus. Keep the green outline visible when scheduled. Completed rows have no bell.
- Keep reminder editing in a compact owner-centered dialog. Windows handles notifications and the tray menu.

## Phase 03 · Files and recovery

- Keep the five file actions together inside the existing right-aligned [document menu](screenshots/phase03/backup-export.png). Allow scrolling within the work area. Use native Windows file dialogs.
- Show list, heading and task totals before import. Default to adding independent lists. Default destructive confirmation to No. Show a brief notice after success and a persistent message for errors.
- Keep a native editor for each realized row to preserve selection, text wrapping, composition and caret placement. Recycle rows outside the viewport. Keep the caret visible and return focus near the deleted item.
- Apply system brushes when high contrast is active at theme initialization. Keep keyboard cues and accessible button names. Use the original green multi-resolution notebook for executable and window. See [test limits](PROJECT_TRACKER.md) for physical device coverage.
