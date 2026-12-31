using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Taskly.Controls;
using Taskly.Models;
using Taskly.Services;
using Taskly.ViewModels;

namespace Taskly;

public partial class MainWindow : Window
{
    private DocumentViewModel _document;
    private readonly SaveQueue _save;
    private readonly DispatcherTimer _midnight = new();
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _bounds = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _toast = new() { Interval = TimeSpan.FromSeconds(5) };
    private TextBox? _editor;
    private DocumentEntry? _editing;
    private bool _previewed, _closing, _allowClose, _syncing;
    private PanelMode _mode;

    public MainWindow(DocumentViewModel document, SaveQueue save)
    {
        _document = document;
        _save = save;
        InitializeComponent();
        var settings = document.Settings;
        Resources["SideInset"] = new Thickness(61, 0, 61, 0);
        DataContext = document;
        Width = Math.Clamp(settings.Width, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
        Height = Math.Clamp(settings.Height, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
        if (settings.Left is double left && settings.Top is double top &&
            left + Width > SystemParameters.VirtualScreenLeft + 100 &&
            left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            top >= SystemParameters.VirtualScreenTop - 10 &&
            top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }
        else
        {
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        }
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (MonitorFromWindow(handle, 0) == IntPtr.Zero)
            {
                var area = SystemParameters.WorkArea;
                Width = Math.Min(Width, area.Width);
                Height = Math.Min(Height, area.Height);
                Left = area.Left + (area.Width - Width) / 2;
                Top = area.Top + (area.Height - Height) / 2;
            }
            if (settings.Maximized) WindowState = WindowState.Maximized;
            ApplyTheme();
        };
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            if (_editing != null && _editor != null && !string.IsNullOrWhiteSpace(_editor.Text))
            {
                _document.Preview(_editing, _editor.Text);
                _previewed = true;
            }
        };
        _bounds.Tick += (_, _) => SavePlacement();
        _toast.Tick += (_, _) => { _toast.Stop(); if (_save.Error == null) Notice.Visibility = Visibility.Collapsed; };
        _midnight.Tick += (_, _) => ScheduleDaily();
        _save.StatusChanged += SaveError;
        _save.BackupFailed += BackupFailure;
        _document.HistoryChanged += DismissUndo;
        LocationChanged += (_, _) => BoundsChanged();
        StateChanged += (_, _) => BoundsChanged();
        Closing += OnClosing;
        Closed += (_, _) => { _document.HistoryChanged -= DismissUndo; _save.StatusChanged -= SaveError; _save.BackupFailed -= BackupFailure; _toast.Stop(); _bounds.Stop(); _typing.Stop(); _midnight.Stop(); _scroll.Stop(); };
        Sync();
        Loaded += (_, _) =>
        {
            ScheduleDaily();
            if (_document.Rows.Count == 3 && _document.Rows[1] is AddTaskRow { Empty: true })
                NewTask(_document.Inbox);
        };
    }

    private void ScheduleDaily()
    {
        _midnight.Stop();
        if (!_transferring && !_closing) _save.CheckDaily();
        var now = DateTime.Now;
        _midnight.Interval = now.Date.AddDays(1).AddSeconds(2) - now;
        _midnight.Start();
    }

    private void Sync()
    {
        _syncing = true;
        Pages.SelectedItem = _document.Current;
        _syncing = false;
        Sidebar.Visibility = _document.Settings.Sidebar ? Visibility.Visible : Visibility.Collapsed;
        SidebarToggle.Visibility = _document.Settings.Sidebar || _mode != PanelMode.None ? Visibility.Collapsed : Visibility.Visible;
        ResizeColumn();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) ResizeColumn();
        BoundsChanged();
    }

    private void ResizeColumn()
    {
        Sidebar.Width = Math.Clamp(ActualWidth * .28, 145, 220);
        double width = ActualWidth - (_document.Settings.Sidebar ? Sidebar.Width : 0);
        var inset = Math.Clamp((width - 480) / 10 + 37, 37, 61);
        Resources["SideInset"] = new Thickness(inset, 0, Math.Max(16, inset - (width < 500 ? 16 : 0)), 0);
    }

    private void BoundsChanged()
    {
        if (!IsLoaded || _closing || _transferring) return;
        _bounds.Stop();
        _bounds.Start();
    }

    private void SavePlacement()
    {
        _bounds.Stop();
        var rect = RestoreBounds;
        if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0) return;
        var updated = _document.Settings with
        {
            Left = rect.Left,
            Top = rect.Top,
            Width = rect.Width,
            Height = rect.Height,
            Maximized = WindowState == WindowState.Maximized ||
                WindowState == WindowState.Minimized && _document.Settings.Maximized
        };
        if (_document.Settings != updated) _document.Preferences(updated);
    }

    private async void OnClosing(object? sender, CancelEventArgs args)
    {
        if (_allowClose) return;
        args.Cancel = true;
        if (_closing || _transferring) return;
        if (!_exiting && _tray != null && _save.Error == null)
        {
            LeaveEditor();
            SavePlacement();
            Hide();
            return;
        }
        _closing = true;
        _alarm.Stop();
        Finish();
        SavePlacement();
        IsEnabled = false;
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (await _save.FlushAsync(true))
        {
            _allowClose = true;
            Close();
        }
        else
        {
            _closing = _exiting = false;
            IsEnabled = true;
            OpenTaskly();
            Arm();
            SaveError();
            MessageBox.Show(this, "Some changes could not be saved. Taskly will stay open. Check disk space and database access, then choose Retry.",
                "Unsaved changes", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveError() => Dispatcher.InvokeAsync(() =>
    {
        if (_save.Error == null) return;
        _toast.Stop();
        NoticeText.Text = "Changes are in memory. Couldn’t save to disk.";
        Notice.ToolTip = _save.Error.Message;
        NoticeAction.Content = "Retry";
        Notice.Visibility = Visibility.Visible;
    });

    private void DismissUndo()
    {
        if (!Equals(NoticeAction.Content, "Undo")) return;
        _toast.Stop();
        Notice.Visibility = Visibility.Collapsed;
    }

    private void Deleted()
    {
        if (_save.Error != null) return;
        NoticeText.Text = "Moved to Trash";
        Notice.ToolTip = null;
        NoticeAction.Content = "Undo";
        Notice.Visibility = Visibility.Visible;
        _toast.Stop();
        _toast.Start();
    }

    private async void Respond(object sender, RoutedEventArgs e)
    {
        if (_save.Error == null && Equals(NoticeAction.Content, "Dismiss")) { Notice.Visibility = Visibility.Collapsed; return; }
        if (_save.Error == null && Equals(NoticeAction.Content, "Undo")) History(false);
        else
        {
            NoticeAction.IsEnabled = false;
            var saved = await _save.FlushAsync(true);
            NoticeAction.IsEnabled = true;
            if (!saved) { SaveError(); return; }
            Arm();
        }
        Notice.Visibility = Visibility.Collapsed;
    }

    private Category? CategoryFor(object? row) => row switch
    {
        Category category => category,
        TaskItem task => _document.CategoryOf(task),
        AddTaskRow button => button.Category,
        _ => null
    };

    private void UpdateHover(object sender, MouseEventArgs e)
    {
        var row = (ListBoxItem)sender;
        if (row.DataContext is DocumentEntry entry && !_document.Contains(entry)) return;
        if (CategoryFor(row.DataContext) is { } category) _document.SetHover(category, row.IsMouseOver);
    }

    private void OnFocusChanged(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is FrameworkElement element && CategoryFor(element.DataContext) is { } category)
            _document.ActiveCategory = category;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_editor is { IsMouseOver: false }) LeaveEditor();
    }

    private void OnEditorFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not TextBox { DataContext: DocumentEntry item } editor) return;
        if (_editor != editor) Finish();
        _editor = editor;
        _editing = item;
    }

    private void OnTyping(object sender, TextChangedEventArgs e)
    {
        if (sender != _editor) return;
        DismissUndo();
        _typing.Stop();
        _typing.Start();
    }

    private void OnEditorBlur(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender == _editor) Finish();
    }

    private void Finish(bool cancel = false)
    {
        _typing.Stop();
        if (_editing == null || _editor == null) return;
        var item = _editing;
        var editor = _editor;
        _editing = null;
        _editor = null;
        var text = editor.Text;
        _document.Finish(item, text, cancel, _previewed);
        _previewed = false;
        if (cancel || string.IsNullOrWhiteSpace(text)) editor.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
    }

    private void LeaveEditor(bool cancel = false)
    {
        Finish(cancel);
        Document.Focus();
    }

    private void NewTask(Category category, TaskItem? after = null)
    {
        LeaveEditor();
        if (!_document.Contains(category)) category = _document.Inbox;
        if (after != null && !_document.Contains(after)) after = null;
        StartEditing(_document.BeginDraft(category, after));
    }

    private void AddTask(object sender, RoutedEventArgs e) =>
        NewTask(((AddTaskRow)((Button)sender).DataContext).Category);

    private void AddCategory(object sender, RoutedEventArgs e)
    {
        LeaveEditor();
        StartEditing(_document.BeginDraft());
    }

    private void NewList(object sender, RoutedEventArgs e)
    {
        LeaveEditor();
        ShowPanel(PanelMode.None);
        var page = _document.AddList();
        Sync();
        StartEditing(page, true);
    }

    private void Complete(object sender, RoutedEventArgs e)
    {
        var check = (CheckBox)sender;
        if (check.DataContext is TaskItem item && _document.Contains(item)) _document.Toggle(item);
        check.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateTarget();
    }

    private void Fold(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is DocumentEntry item && _document.Contains(item)) _document.Fold(item);
    }

    private void StartEditing(DocumentEntry entry, bool select = false, int? caret = null)
    {
        Document.ScrollIntoView(entry);
        Dispatcher.InvokeAsync(() =>
        {
            if (_closing || !_document.Contains(entry)) return;
            Document.UpdateLayout();
            if (Document.ItemContainerGenerator.ContainerFromItem(entry) is not ListBoxItem row) return;
            var editor = Find<TextBox>(row);
            if (editor == null) return;
            editor.Focus();
            if (select) editor.SelectAll();
            else editor.CaretIndex = Math.Min(caret ?? editor.Text.Length, editor.Text.Length);
            var caretRect = editor.GetRectFromCharacterIndex(editor.CaretIndex);
            if (!caretRect.IsEmpty) editor.BringIntoView(caretRect);
            if (entry is TaskItem && entry == _document.Draft) Motion.Fade(row, 1, 130, 0.3);
        }, DispatcherPriority.Loaded);
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T match) return match;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            if (Find<T>(VisualTreeHelper.GetChild(parent, i)) is { } child) return child;
        return null;
    }

    private void ToggleTheme(object sender, RoutedEventArgs e)
    {
        _document.Preferences(_document.Settings with { Dark = !_document.Settings.Dark });
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        var app = (App)Application.Current;
        app.Theme(_document.Settings.Dark);
        Resources["ThemeIcon"] = FindResource(app.IsDark ? "Sun" : "Moon");
        int dark = app.IsDark ? 1 : 0;
        int attribute = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985) ? 20 : 19;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, attribute, ref dark, sizeof(int));
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
