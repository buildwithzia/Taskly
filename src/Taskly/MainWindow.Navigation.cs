using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Taskly.Models;
using Taskly.ViewModels;

namespace Taskly;

public partial class MainWindow
{
    private void ToggleSidebar(object sender, RoutedEventArgs e)
    {
        _document.Preferences(_document.Settings with { Sidebar = !_document.Settings.Sidebar });
        Sync();
    }

    private void SelectPage(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && Pages.SelectedItem is TaskPage page && page != _document.Current && _document.Contains(page))
            Go(page);
    }

    private void PageClicked(object sender, MouseButtonEventArgs e)
    {
        if (((Grid)sender).DataContext is TaskPage page && _mode != PanelMode.None) Go(page);
    }

    private void Go(DocumentEntry entry)
    {
        LeaveEditor();
        _document.Reveal(entry);
        ShowPanel(PanelMode.None);
        Document.ScrollIntoView(entry);
        if (entry is not TaskPage) StartEditing(entry, true);
    }

    private void OpenSearch(object sender, RoutedEventArgs e) => ShowPanel(PanelMode.Search);
    private void OpenTrash(object sender, RoutedEventArgs e) => ShowPanel(PanelMode.Trash);
    private void OpenCompleted(object sender, RoutedEventArgs e) => ShowPanel(PanelMode.Completed);
    private void ClosePanel(object sender, RoutedEventArgs e) => ShowPanel(PanelMode.None);

    private void ShowPanel(PanelMode mode)
    {
        Finish();
        _mode = mode;
        Panel.Visibility = mode == PanelMode.None ? Visibility.Collapsed : Visibility.Visible;
        Document.Visibility = mode == PanelMode.None ? Visibility.Visible : Visibility.Collapsed;
        Sync();
        if (mode == PanelMode.None)
        {
            Results.ItemsSource = null;
            Document.Focus();
            return;
        }
        PanelTitle.Text = mode.ToString();
        SearchBar.Visibility = mode == PanelMode.Search ? Visibility.Visible : Visibility.Collapsed;
        EmptyTrash.Visibility = mode == PanelMode.Trash ? Visibility.Visible : Visibility.Collapsed;
        PreferencesHost.Visibility = mode == PanelMode.Settings ? Visibility.Visible : Visibility.Collapsed;
        ResultsPanel.Visibility = mode == PanelMode.Settings ? Visibility.Collapsed : Visibility.Visible;
        if (mode == PanelMode.Settings)
        {
            Results.ItemsSource = null;
            ShowSettings();
            return;
        }
        RefreshResults();
        if (mode == PanelMode.Search) { Query.Focus(); Query.SelectAll(); }
        else Results.Focus();
    }

    private void Find(object sender, RoutedEventArgs e)
    {
        if (_mode == PanelMode.Search) RefreshResults();
    }

    private void RefreshResults()
    {
        if (_mode is PanelMode.None or PanelMode.Settings) return;
        var query = _mode == PanelMode.Search ? Query.Text.Trim() : "";
        var results = _document.Results(_mode, query, AllLists.IsChecked == true).ToList();
        Results.ItemsSource = results;
        EmptyTrash.IsEnabled = results.Count > 0;
        if (results.Count > 0)
        {
            Results.SelectedIndex = 0;
            Results.ScrollIntoView(results[0]);
        }
        NoResults.Text = results.Count > 0 ? "" : _mode switch
        {
            PanelMode.Completed => "No completed tasks.",
            PanelMode.Trash => "Trash is empty.",
            _ => query.Length == 0 ? "Search tasks, headings and lists." : "No matches."
        };
    }

    private void ResultClicked(object sender, MouseButtonEventArgs e)
    {
        if (_mode != PanelMode.Trash && ((FrameworkElement)sender).DataContext is Result result)
            Go(result.Item);
    }

    private void Reopen(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is Result { Item: TaskItem task } && task.IsComplete)
            _document.Toggle(task);
        RefreshResults();
    }

    private void Restore(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is Result result) _document.Restore(result.Item);
        Sync();
        RefreshResults();
    }

    private void Purge(object sender, RoutedEventArgs e)
    {
        var item = (((Button)sender).DataContext as Result)?.Item;
        if (item == null && sender != EmptyTrash) return;
        var name = item == null ? "everything in Trash" : $"“{item.Text}” and all its contents";
        if (MessageBox.Show(this, $"Permanently delete {name}? This clears undo history and cannot be undone.",
            "Delete forever", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _document.Purge(item);
        Notice.Visibility = Visibility.Collapsed;
        if (_save.Error != null) SaveError();
        RefreshResults();
    }

    private void History(bool redo)
    {
        LeaveEditor();
        _document.Undo(redo);
        Sync();
        RefreshResults();
        if (_save.Error == null) Notice.Visibility = Visibility.Collapsed;
    }

    private void Delete(DocumentEntry item, bool preserve = false)
    {
        LeaveEditor();
        if (!_document.Contains(item)) return;
        var index = _document.Rows.IndexOf(item);
        _document.Delete(item, preserve);
        if (index >= 0 && _mode == PanelMode.None)
        {
            var neighbor = _document.Rows[Math.Min(index, _document.Rows.Count - 1)];
            Document.ScrollIntoView(neighbor);
            Dispatcher.InvokeAsync(() =>
            {
                if (Document.ItemContainerGenerator.ContainerFromItem(neighbor) is ListBoxItem container)
                    (Find<CheckBox>(container) as Control ?? Find<Button>(container) ?? (Control?)Find<TextBox>(container))?.Focus();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
        Sync();
        RefreshResults();
        Deleted();
    }

    private void RowMenu(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DocumentEntry entry } target) return;
        if (entry == _document.Draft && string.IsNullOrWhiteSpace(_editor?.Text)) { e.Handled = true; return; }
        e.Handled = true;
        ShowMenu(target, entry, false);
    }

    private void ListOptions(object sender, RoutedEventArgs e) => ShowMenu((Button)sender, _document.Current, true);

    internal ContextMenu? OpenMenu { get; private set; }

    private void ShowMenu(FrameworkElement target, DocumentEntry item, bool options)
    {
        LeaveEditor();
        if (!_document.Contains(item)) return;
        var menu = new ContextMenu { PlacementTarget = target, Placement = options ? PlacementMode.Bottom : PlacementMode.MousePoint };
        if (options)
        {
            menu.Style = (Style)FindResource("DocumentMenu");
            menu.Placement = PlacementMode.Custom;
            menu.CustomPopupPlacementCallback = (popup, button, _) =>
            [
                new CustomPopupPlacement(new Point(button.Width-popup.Width,button.Height+3),PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(button.Width-popup.Width,-popup.Height-3),PopupPrimaryAxis.Horizontal)
            ];
        }
        menu.SetResourceReference(BackgroundProperty, "Paper");
        menu.SetResourceReference(ForegroundProperty, "Ink");
        menu.SetResourceReference(BorderBrushProperty, "Outline");
        MenuItem Add(string text, Action action, ItemsControl? parent = null)
        {
            var option = new MenuItem { Header = text };
            option.Click += (_, _) => { if (_document.Contains(item)) action(); };
            (parent ?? menu).Items.Add(option);
            return option;
        }
        if (options)
        {
            Add(_document.Settings.ShowCompleted ? "Hide completed tasks" : "Show completed tasks",
                () => _document.Preferences(_document.Settings with { ShowCompleted = !_document.Settings.ShowCompleted }));
            Add("Completed", () => ShowPanel(PanelMode.Completed));
            Add("Trash", () => ShowPanel(PanelMode.Trash));
            menu.Items.Add(new Separator());
            Add("New list", () => NewList(this, new()));
            menu.Items.Add(new Separator());
            Add("Export all data…", () => Transfer(TransferAction.Export));
            Add("Export current list…", () => Transfer(TransferAction.ExportList));
            Add("Import JSON…", () => Transfer(TransferAction.Import));
            Add("Create backup", () => Transfer(TransferAction.Backup));
            Add("Restore backup…", () => Transfer(TransferAction.Restore));
            menu.Items.Add(new Separator());
        }
        if (item is not TaskItem)
            Add(item is Category ? "Rename heading" : "Rename list", () => { Go(item); StartEditing(item, true); });
        if (item is TaskPage or TaskItem)
            Add(item is TaskPage ? "Duplicate list" : "Duplicate task", () =>
            {
                var copy = _document.Duplicate(item);
                ShowPanel(PanelMode.None);
                StartEditing(copy, true);
            });
        if (item is TaskItem task)
        {
            if (!task.IsComplete) Add(task.Scheduled ? "Edit reminder…" : "Set reminder…", () => Schedule(task));
            Add("Add task below", () => NewTask(_document.CategoryOf(task), task));
            Add("Indent", () => _document.Nudge(item, 1, true));
            Add("Outdent", () => _document.Nudge(item, -1, true)).IsEnabled = item.Value.ParentId != null;
            var destinations = new MenuItem { Header = "Move to" };
            foreach (var page in _document.Lists)
            {
                var group = new MenuItem { Header = page.Text };
                foreach (var category in _document.Headings(page))
                    Add(category.Value.Inbox ? "Without heading" : category.Text,
                        () => _document.Move(item, category, Placement.Inside), group);
                destinations.Items.Add(group);
            }
            menu.Items.Add(destinations);
        }
        Add("Move up", () => _document.Nudge(item, -1));
        Add("Move down", () => _document.Nudge(item, 1));
        menu.Items.Add(new Separator());
        if (item is Category)
        {
            Add("Remove heading and keep tasks", () => Delete(item, true));
            Add("Move heading and tasks to Trash", () => Delete(item));
        }
        else Add(item is TaskPage ? "Move list to Trash" : "Move task to Trash", () => Delete(item));
        OpenMenu = menu;
        menu.Closed += (_, _) => OpenMenu = null;
        menu.IsOpen = true;
    }

    private void OnKeyDown(object sender, KeyEventArgs e) => HandleKey(e, Keyboard.Modifiers);

    internal void HandleKey(KeyEventArgs e, ModifierKeys modifiers)
    {
        const ModifierKeys ctrl = ModifierKeys.Control, shift = ModifierKeys.Shift, alt = ModifierKeys.Alt;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.ImeProcessed or Key.DeadCharProcessed || _dragging ||
            modifiers == (ctrl | alt) && Keyboard.IsKeyDown(Key.RightAlt)) return;
        var editor = e.OriginalSource as TextBox;
        var row = (e.OriginalSource as FrameworkElement)?.DataContext as TaskItem;
        e.Handled = true;
        if (key == Key.Escape && _mode != PanelMode.None) ShowPanel(PanelMode.None);
        else if (key == Key.B && modifiers == ctrl) ToggleSidebar(this, new());
        else if (key == Key.F && modifiers == ctrl) ShowPanel(PanelMode.Search);
        else if (key == Key.N && modifiers is ctrl or (ctrl | shift) or (ctrl | alt))
        {
            if (e.IsRepeat) return;
            LeaveEditor();
            ShowPanel(PanelMode.None);
            if (modifiers == (ctrl | alt)) NewList(this, new());
            else if (modifiers == (ctrl | shift)) AddCategory(this, new());
            else NewTask(_document.ActiveCategory);
        }
        else if (_mode == PanelMode.Settings) e.Handled = false;
        else if (key == Key.Enter && _mode != PanelMode.None && e.OriginalSource is not ButtonBase)
        {
            if (Results.SelectedItem is Result result && _mode != PanelMode.Trash) Go(result.Item);
        }
        else if (editor == Query && key is Key.Up or Key.Down && Results.Items.Count > 0)
        {
            Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + (key == Key.Up ? -1 : 1), 0, Results.Items.Count - 1);
            Results.ScrollIntoView(Results.SelectedItem);
        }
        else if (editor == Query) e.Handled = false;
        else if (key == Key.Z && modifiers is ctrl or (ctrl | shift) || key == Key.Y && modifiers == ctrl)
            History(key == Key.Y || modifiers == (ctrl | shift));
        else if (_mode != PanelMode.None) e.Handled = false;
        else if (key == Key.Escape && editor != null) LeaveEditor(true);
        else if (key == Key.Escape && _document.Settings.Sidebar) ToggleSidebar(this, new());
        else if (key == Key.Delete && row != null && editor == null && modifiers == ModifierKeys.None) Delete(row);
        else if (row != null && key == Key.D && modifiers == ctrl)
        {
            LeaveEditor();
            if (_document.Contains(row)) StartEditing(_document.Duplicate(row), true);
        }
        else if (key == Key.Tab && editor != null && modifiers is ctrl or (ctrl | shift))
            editor.MoveFocus(new TraversalRequest(modifiers == ctrl ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous));
        else if (row != null && (key == Key.Tab && editor != null && modifiers is ModifierKeys.None or shift ||
                 key is Key.Up or Key.Down && modifiers == alt))
        {
            var index = editor?.CaretIndex;
            var delta = key == Key.Up || modifiers == shift ? -1 : 1;
            if (_document.Draft == row && string.IsNullOrWhiteSpace(editor?.Text))
            {
                if (key == Key.Tab)
                {
                    _typing.Stop();
                    _editor = null;
                    _editing = null;
                    if (_previewed) _document.CancelPreview(row);
                    _previewed = false;
                    _document.IndentDraft(row, delta);
                    _editor = editor;
                    _editing = row;
                }
                StartEditing(row);
                return;
            }
            LeaveEditor();
            if (_document.Contains(row))
            {
                _document.Nudge(row, delta, key == Key.Tab);
                StartEditing(row, caret: index);
            }
        }
        else if (editor != null && row != null && key == Key.Enter && modifiers == shift)
        {
            int start = editor.SelectionStart;
            editor.SelectedText = Environment.NewLine;
            editor.CaretIndex = start + Environment.NewLine.Length;
        }
        else if (editor?.DataContext is DocumentEntry entry && key == Key.Enter && modifiers == ModifierKeys.None)
        {
            if (e.IsRepeat) return;
            bool valid = !string.IsNullOrWhiteSpace(editor.Text);
            bool draft = _document.Draft == entry;
            LeaveEditor();
            if (valid && row != null) NewTask(_document.CategoryOf(row), row);
            else if (valid && draft && entry is Category heading) NewTask(heading);
        }
        else e.Handled = false;
    }
}
