using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Taskly.Services;
using Taskly.ViewModels;

namespace Taskly;

public partial class App : Application
{
    private FileStream? _lease;
    private LocalSession? _session;
    public bool IsDark { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (MainWindow != null) return; // An embedded WPF host supplies its own isolated store.
        var temp = Array.IndexOf(e.Args, "--temporary");
        var profile = temp < 0 ? "default" :
            (Guid.TryParse(e.Args.ElementAtOrDefault(temp + 1), out var key) ? key : Guid.NewGuid()).ToString("N");
        var path = temp < 0 ? TaskStore.DefaultPath :
            Path.Combine(Path.GetTempPath(), "TasklyChecks", profile, "Data", "taskly.db");
        var store = new TaskStore(path);
        try
        {
            _session = new LocalSession(profile);
            if (!_session.IsPrimary) { Shutdown(); return; }
            if (temp < 0 || !e.Args.Contains("--hardware")) RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            _lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var queue = new SaveQueue(store);
            var data = store.Load();
            var model = new DocumentViewModel(data, queue);
            var window = new MainWindow(model, queue);
            MainWindow = window;
            _session.Listen(window);
            SessionEnding += (_, args) => args.Cancel = !window.FlushForSessionEnd();
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception error) ErrorLog.Write(store.Root, "fatal", error);
            };
            DispatcherUnhandledException += (_, args) =>
            {
                ErrorLog.Write(store.Root, "dispatcher", args.Exception);
                args.Handled = true;
                try { window.FlushForSessionEnd(); }
                catch (Exception failure) { ErrorLog.Write(store.Root, "emergency save", failure); }
                MessageBox.Show("Taskly encountered an unexpected error. Check the current document and backup before continuing. Recent changes may be unsaved.",
                    "Taskly", MessageBoxButton.OK, MessageBoxImage.Error);
            };
            bool desktopCheck = temp >= 0 && e.Args.Contains("--probe") && e.Args.Contains("--check-desktop");
            if (!desktopCheck && temp >= 0 && e.Args.Contains("--probe"))
                window.EnableProbe(store, model, e.Args);
            window.StartDesktop(temp < 0, e.Args.Contains("--startup"), e.Args.Contains("-ToastActivated"));
            if (desktopCheck) window.CheckDesktop(e.Args.Contains("--startup"));
        }
        catch (Exception error)
        {
            ErrorLog.Write(store.Root, "open", error);
            if (temp < 0 || !e.Args.Contains("--probe"))
                MessageBox.Show($"Taskly could not open its data. Check for another running version, available disk space and folder permissions. Your database was not reset.\n\n{path}\n{error.GetType().Name}",
                    "Taskly", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _lease?.Dispose();
        _session?.Dispose();
        base.OnExit(e);
    }

    public void Theme(bool dark)
    {
        if (SystemParameters.HighContrast)
        {
            var palette = new ResourceDictionary();
            foreach (var brush in new[] { "Ink", "Secondary", "Muted", "Outline", "Accent", "Completed", "Focus" })
                palette[brush] = SystemColors.WindowTextBrush;
            palette["Paper"] = palette["CheckInk"] = SystemColors.WindowBrush;
            palette["Hover"] = palette["Selection"] = SystemColors.ControlBrush;
            Resources.MergedDictionaries[0] = palette;
            IsDark = dark;
            return;
        }
        if (IsDark == dark) return;
        var name = dark ? "Dark" : "Light";
        Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"/Taskly;component/Themes/{name}.xaml", UriKind.Relative)
        };
        IsDark = dark;
    }
}
