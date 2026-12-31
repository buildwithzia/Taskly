using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Taskly;
using Taskly.Models;
using Taskly.Controls;
using Taskly.Services;
using Taskly.ViewModels;
using static SampleData;

internal static partial class Program
{
    private static MainWindow window = null!;
    private static DocumentViewModel document = null!;
    private static SaveQueue saves = null!;
    private static readonly string Screens = Path.Combine(Root, "screenshots");

    private static void Visual(bool scale)
    {
        Directory.CreateDirectory(Screens);
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var host = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        host.InitializeComponent();
        var store = new TaskStore(Path.Combine(Root, "visual.db"));
        saves = new(store);
        document = new(store.Load(), saves);
        var trace = new StringWriter();
        PresentationTraceSources.Refresh();
        var source = PresentationTraceSources.DataBindingSource;
        source.Switch.Level = SourceLevels.Warning;
        source.Listeners.Add(new TextWriterTraceListener(trace));
        Exception? error = null;
        host.DispatcherUnhandledException += (_, e) => { error = e.Exception; e.Handled = true; host.Shutdown(1); };
        window = new MainWindow(document, saves);
        host.MainWindow = window;
        window.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (scale)
                {
                    window.Close();
                    await Wait(200);
                    foreach (var size in new[] { 100, 1000, 10000, 50000 })
                        await Scale(new TaskStore(Path.Combine(Root, "scale" + size, "Data", "taskly.db")), size);
                }
                else
                {
                    await Exercise(store);
                    await LargeWindow();
                    await CaptureReadme();
                }
                source.Flush();
                Assert(trace.ToString().Length == 0, "WPF binding diagnostics " + trace);
            }
            catch (Exception e) { error = e; }
            finally { host.Shutdown(); }
        }, DispatcherPriority.ApplicationIdle);
        host.Run(window);
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
    }

    private static IEnumerable<T> Visuals<T>(DependencyObject node) where T : DependencyObject
    {
        if (node is T value) yield return value;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var descendant in Visuals<T>(VisualTreeHelper.GetChild(node, i))) yield return descendant;
    }

    private static TextBox Editor(DocumentEntry item) =>
        Visuals<TextBox>(window.Document).First(x => x.DataContext == item);

    private static void Click(ButtonBase button) =>
        typeof(ButtonBase).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(button, null);

    private static async Task Wait(int delay = 180)
    {
        await Task.Delay(delay);
        window.UpdateLayout();
    }

    private static async Task Press(Key key, ModifierKeys mods = ModifierKeys.None)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
            Source = Keyboard.FocusedElement ?? window.Document
        };
        window.HandleKey(args, mods);
        await Wait();
    }

    private static async Task Capture(string name)
    {
        await Wait();
        var root = (FrameworkElement)window.Content;
        var image = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(root);
        if (window.OpenMenu is { IsOpen: true } menu)
        {
            // WPF hosts popups in a separate HWND. Capture the live visual at its screen offset.
            var origin = root.PointFromScreen(menu.PointToScreen(new Point()));
            var popup = new DrawingVisual();
            using (var dc = popup.RenderOpen())
                dc.DrawRectangle(new VisualBrush(menu), null, new Rect(origin, menu.RenderSize));
            image.Render(popup);
        }
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(Screens, name + ".png"));
        png.Save(file);
        Console.WriteLine($"Captured {name} {image.PixelWidth}x{image.PixelHeight}");
    }

    private static async Task Exercise(TaskStore store)
    {
        const ModifierKeys ctrl = ModifierKeys.Control, shift = ModifierKeys.Shift, alt = ModifierKeys.Alt;
        window.Activate();
        await Wait();
        Console.WriteLine($"DPI {VisualTreeHelper.GetDpi(window).PixelsPerInchX}");
        await Capture("first-launch");
        Assert(document.Draft is TaskItem && Editor(document.Draft).IsKeyboardFocused, "initial input ready");
        var draft = Editor(document.Draft!);
        draft.SelectedText = "Write immediately";
        await Wait(420);
        await saves.FlushAsync();
        Assert(store.Load().Entries.Any(x => x.Text == "Write immediately"), "live 300 ms autosave");
        await Press(Key.Escape);
        await saves.FlushAsync();
        Assert(document.Draft == null && store.Load().Entries.Count == 2, "Escape removes autosaved draft");
        await Press(Key.N, ctrl);
        var editor = Editor(document.Draft!);
        editor.SelectedText = "A";
        editor.CaretIndex = 1;
        await Press(Key.Enter, shift);
        editor.SelectedText = "B";
        await Press(Key.Enter);
        Assert(document.Rows.OfType<TaskItem>().First().Text == "A\r\nB" && document.Draft != null, "Ctrl+N and Shift+Enter, Enter");
        await Press(Key.Tab);
        Assert(document.Draft is TaskItem { Depth: 1 }, "indent empty draft");
        await Press(Key.Tab, shift);
        Assert(document.Draft is TaskItem { Depth: 0 }, "outdent empty draft");
        await Press(Key.Escape);
        await Press(Key.Z, ctrl);
        Assert(!document.Rows.OfType<TaskItem>().Any(), "Ctrl+Z");
        await Press(Key.Y, ctrl);
        Assert(document.Rows.OfType<TaskItem>().Count() == 1, "Ctrl+Y");
        await Press(Key.Z, ctrl);
        await Press(Key.Z, ctrl | shift);
        Assert(document.Rows.OfType<TaskItem>().Count() == 1, "Ctrl+Shift+Z");
        await Press(Key.Z, ctrl);
        await Press(Key.N, ctrl | shift);
        Assert(document.Draft is Category, "Ctrl+Shift+N");
        await Press(Key.Escape);
        await Press(Key.N, ctrl | alt);
        Assert(document.Lists.Count == 2 && document.Current.Text == "Untitled list", "Ctrl+Alt+N");
        await Press(Key.Escape);
        await Press(Key.Z, ctrl);
        Assert(document.Lists.Count == 1, "undo new list");
        Populate(document);
        await Wait();
        window.Width += 887 - window.Document.ActualWidth;
        await Wait();
        window.Document.Focus();
        await Capture("light");
        var options = Visuals<Button>(window.Document).First(b => Equals(b.ToolTip, "List options"));
        Click(options);
        await Capture("backup-export");
        Assert(window.OpenMenu is { IsOpen: true } && window.OpenMenu.Items.OfType<MenuItem>().Any(x => Equals(x.Header, "Create backup")), "backup and export menu");
        window.OpenMenu!.IsOpen = false;
        window.Document.Focus();
        await Wait();
        var tasks = document.Rows.OfType<TaskItem>().ToArray();
        var first = tasks[0];
        var checkbox = Visuals<CheckBox>(window.Document).First(x => x.DataContext == first);
        Click(checkbox);
        Assert(first.IsComplete, "checkbox click");
        var theme = Visuals<Button>(window.Document).Single(b => b.ToolTip?.ToString()?.StartsWith("Switch light") == true);
        Click(theme);
        await Capture("dark");
        Click(theme);
        Click(checkbox);
        Editor(first).Focus();
        var before = first.Text;
        Editor(first).SelectAll();
        Editor(first).SelectedText = "Temporary change";
        await Wait(420);
        await Press(Key.Escape);
        Assert(first.Text == before && Editor(first).Text == before, "Escape editor rollback");
        Editor(first).Focus();
        await Press(Key.Delete);
        Assert(document.Contains(first), "Delete in editor leaves task intact");
        await Press(Key.D, ctrl);
        Assert(document.Rows.OfType<TaskItem>().Count() == 7, "Ctrl+D");
        await Press(Key.Escape);
        await Press(Key.Z, ctrl);
        Editor(tasks[1]).Focus();
        await Press(Key.Up, alt);
        Assert(document.Rows.OfType<TaskItem>().First() == tasks[1], "Alt+Up");
        await Press(Key.Down, alt);
        Assert(document.Rows.OfType<TaskItem>().First() == first, "Alt+Down");
        await Press(Key.Tab);
        Assert(tasks[1].Depth == 1, "Tab");
        await Press(Key.Tab, shift);
        Assert(tasks[1].Depth == 0, "Shift+Tab");
        await Press(Key.Escape);
        var original = document.Current;
        document.AddList("Website projects");
        document.AddList("Personal");
        document.Switch(original);
        await Press(Key.B, ctrl);
        window.Width = 1100;
        await Capture("sidebar");
        var grips = Visuals<Border>(window.Document).Where(b => Equals(b.ToolTip, "Drag to move")).ToArray();
        Assert(grips.Length == 8 && grips.All(b => b.ActualWidth >= 14 && b.ActualHeight >= 29), "heading and task drag targets");
        foreach (var b in grips.Where(b => VisualTreeHelper.GetParent(b) is Grid { IsMouseOver: true }))
            Assert(b.Opacity > 0 && b.Child.RenderSize.Width > 0, "six-dot handle on hovered row");
        Assert(window.Sidebar.IsVisible, "Ctrl+B");
        Click(window.Gear);
        await Capture("settings");
        var settings = (SettingsPage)window.PreferencesHost.Content;
        Assert(settings.IsVisible && settings.VersionLabel.Text == "Taskly v" +
            typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion, "settings version");
        Click(Visuals<Button>(settings).Single(b => Equals(b.Content, "Create backup")));
        for (var attempt = 0; !settings.IsEnabled && attempt < 50; attempt++) await Wait(100);
        Assert(settings.IsEnabled && Directory.GetFiles(store.BackupDirectory, "Taskly-Backup-*.db").Length == 1,
            "settings creates a verified backup");
        window.Notice.Visibility = Visibility.Collapsed;
        Click(settings.Sound);
        Click(settings.Dark);
        Click(settings.Notifications);
        Click(settings.BackgroundMode);
        await saves.FlushAsync();
        Assert(store.Load().Settings is { Dark: true, Notifications: false, Background: true, Sound: false } && !settings.Sound.IsEnabled,
            "settings auto-save and sound dependency");
        await Capture("settings-dark");
        Click(settings.Light);
        Click(settings.Notifications);
        Click(settings.Sound);
        Click(settings.BackgroundMode);
        await Press(Key.Escape);
        var bell = Visuals<Button>(window.Document).Single(b => b.DataContext == first && Equals(b.ToolTip, "Set reminder"));
        _ = window.Dispatcher.InvokeAsync(() =>
        {
            var dialog = window.OwnedWindows.OfType<ReminderDialog>().Single();
            dialog.Day.SelectedDate = DateTime.Today.AddDays(1);
            dialog.Clock.Text = "09:15";
            Click(dialog.Weekly);
            Click(Visuals<Button>(dialog).Single(b => Equals(b.Content, "Save")));
        }, DispatcherPriority.ApplicationIdle);
        Click(bell);
        await Wait();
        Assert(first.Scheduled && first.Value.Reminder?.Repeat == Frequency.Weekly && bell.Opacity > 0,
            "bell opens editor, saves weekly reminder and remains visible");
        document.SetReminder(first, null);
        await Press(Key.B, ctrl);
        document.Move(tasks[1], first, Placement.Inside);
        document.Move(tasks[2], tasks[1], Placement.Inside);
        await Capture("nested");
        await Press(Key.F, ctrl);
        Assert(window.Query.IsKeyboardFocused, "search input receives focus");
        window.Query.Text = "YouTube";
        await Capture("search");
        Assert(window.Results.Items.Count == 2, "Ctrl+F and heading + task matches");
        await Press(Key.Enter);
        Assert(!window.Panel.IsVisible, "result navigation");
        window.Document.Focus();
        document.Toggle(first);
        document.Toggle(tasks[4]);
        await Press(Key.B, ctrl);
        Click(Visuals<Button>(window.Sidebar).Single(b => Equals(b.Content, "Completed")));
        await Capture("completed");
        Assert(window.Results.Items.Count == 2 && window.ReopenButtons() == 2, "completed history");
        await Press(Key.Escape);
        var target = Visuals<CheckBox>(window.Document).First(x => x.DataContext == tasks[3]);
        target.Focus();
        await Press(Key.Delete);
        Assert(tasks[3].Value.Deleted != null, "Delete on focused checkbox");
        document.Delete(document.Lists.Last());
        window.Notice.Visibility = Visibility.Collapsed;
        Click(Visuals<Button>(window.Sidebar).Single(b => Equals(b.Content, "Trash")));
        await Capture("trash");
        Assert(window.Results.Items.Count == 2 && Visuals<Button>(window.Results).Count(x => x.IsVisible && Equals(x.Content, "Restore")) == 2, "Trash actions");
        Click(Visuals<Button>(window.Results).First(b => b.IsVisible && Equals(b.Content, "Restore")));
        await Wait();
        Assert(window.Results.Items.Count == 1, "restore selected Trash entry");
        await Press(Key.Escape);
        await saves.FlushAsync();
        using (var connection = Open(Path.Combine(Root, "visual.db")))
        {
            Sql(connection, "BEGIN IMMEDIATE");
            document.Toggle(tasks[1]);
            await saves.FlushAsync();
            await Wait();
            Assert(window.Notice.IsVisible && Equals(window.NoticeAction.Content, "Retry"), "failed save shows Retry");
            Sql(connection, "ROLLBACK");
            Click(window.NoticeAction);
            await Wait(350);
            Assert(!window.Notice.IsVisible && saves.Error == null &&
                store.Load().Entries.Single(x => x.Id == tasks[1].Id).Completed != null, "Retry recovers failed changes");
        }
        window.Width = 480; window.Height = 400;
        await Wait();
        Assert(Visuals<ScrollViewer>(window.Document).First().ScrollableWidth == 0, "narrow window");
        foreach (var (w, h) in new[] { (1366, 768), (1600, 900), (1920, 1080), (2560, 1440) })
        {
            var dpi = VisualTreeHelper.GetDpi(window);
            window.Width = w / dpi.DpiScaleX;
            window.Height = h / dpi.DpiScaleY;
            await Wait();
            var actualW = (int)Math.Round(window.ActualWidth * dpi.DpiScaleX);
            var actualH = (int)Math.Round(window.ActualHeight * dpi.DpiScaleY);
            Assert(Visuals<ScrollViewer>(window.Document).First().ScrollableWidth == 0, $"requested {w}x{h}, window {actualW}x{actualH}, no horizontal scroll");
        }
        window.WindowState = WindowState.Maximized;
        await Wait();
        Assert(window.WindowState == WindowState.Maximized, "maximize and layout");
        window.WindowState = WindowState.Normal;
        window.Width = 1000; window.Height = 800;
        await Wait();
        var unicode = Add<TaskItem>(document, "اردو متن — 한국어 👋🏽", document.Inbox);
        await Wait();
        Assert(Editor(unicode).Text == unicode.Text && Editor(unicode).ActualHeight > 0, "Unicode WPF editor content");
        Assert(Visuals<Button>(window.Document).Where(b => b.IsVisible).All(b => b.Content is string || !string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(b))), "document button labels");
        await Capture("unicode");
        await Wait();
        var title = Editor(document.Current);
        title.Focus();
        title.SelectAll();
        title.SelectedText = "Closing edit";
        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(6));
        Assert(store.Load().Entries.Any(x => x.Text == "Closing edit"), "window close flushes pending text");
    }

    // Keep the public screenshots reproducible and independent of anyone's real lists.
    private static async Task CaptureReadme()
    {
        var store = new TaskStore(Path.Combine(Root, "preview.db"));
        saves = new(store);
        document = new(store.Load(), saves);
        document.Finish(document.Current, "Inbox");
        var trip = document.AddList("Weekend in the hills");
        document.AddList("Reading list");
        document.AddList("Home projects");
        document.Switch(trip);
        document.Preferences(document.Settings with { Sidebar = true, Width = 1050, Height = 858 });

        var before = Add<Category>(document, "Before we leave");
        document.Toggle(Add<TaskItem>(document, "Book the cabin", before));
        var route = Add<TaskItem>(document, "Plan the hike", before);
        foreach (var text in new[] { "Download the trail map", "Share the route with Sam" })
            document.Move(Add<TaskItem>(document, text, before), route, Placement.Inside);
        var weather = Add<TaskItem>(document, "Check the weather on Friday", before);
        document.SetReminder(weather, new Reminder(DateTime.UtcNow.AddDays(3), Frequency.Once));
        var pack = Add<Category>(document, "Pack for the trail");
        Add<TaskItem>(document, "Water bottles and snacks", pack);
        Add<TaskItem>(document, "Rain jackets", pack);
        Add<TaskItem>(document, "Camera and spare battery", pack);

        window = new MainWindow(document, saves);
        window.Show();
        await Wait();
        window.Document.Focus();
        await Capture("taskly-light");
        Click(Visuals<Button>(window.Document).Single(b => b.ToolTip?.ToString()?.StartsWith("Switch light") == true));
        await Capture("taskly-dark");
        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(6));
    }

    private static async Task LargeWindow()
    {
        var store = new TaskStore(Path.Combine(Root, "large-visual.db"));
        var initial = store.Load();
        var inbox = initial.Entries.Single(x => x.Inbox);
        var tasks = Enumerable.Range(1, 10000).Select(i =>
            Entry.New(Kind.Task, $"Task {i} — follow up on the weekly report", i * 1000, category: inbox.Id))
            .ToDictionary(x => x.Id, x => (Entry?)x);
        store.Save(tasks, initial.Settings);
        saves = new(store);
        document = new(store.Load(), saves);
        window = new MainWindow(document, saves);
        window.Show();
        await Wait(300);
        var count = Visuals<TextBox>(window.Document).Count();
        Assert(count is > 0 and < 100, $"10,000 tasks virtualized to {count} editors at launch");
        var last = document.Rows.OfType<TaskItem>().Last();
        window.Document.ScrollIntoView(last);
        await Wait(300);
        Assert(Editor(last).Text == last.Text && Visuals<TextBox>(window.Document).Count() < 100, "recycling at last task");
        var page = document.Current;
        document.AddList("Test list");
        await Wait();
        document.Switch(page);
        await Wait();
        Assert(window.Document.Items.Count == 10003, "large list switch");
        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(6));
    }

    private static int ReopenButtons(this MainWindow window) =>
        Visuals<Button>(window.Results).Count(x => x.IsVisible && Equals(x.Content, "Mark unfinished"));
}
