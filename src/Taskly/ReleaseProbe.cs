using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Taskly.Models;
using Taskly.Services;
using Taskly.ViewModels;

namespace Taskly;

public partial class MainWindow
{
    // Reached only in explicitly isolated --temporary --probe launches. No production data is read.
    internal void EnableProbe(TaskStore store, DocumentViewModel model, string[] args)
    {
        string output = Path.Combine(store.Root, Environment.ProcessId.ToString());
        if (args.FirstOrDefault(x => x.StartsWith("--idle=")) is string check)
        {
            int slot = int.Parse(check.AsSpan(7));
            Title = "Taskly · 60 second idle test " + (slot + 1);
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = Math.Clamp(SystemParameters.WorkArea.Width / 2, 480, 800);
            Height = Math.Clamp(SystemParameters.WorkArea.Height / 2, 400, 600);
            Left = SystemParameters.WorkArea.Left + slot % 2 * Width;
            Top = SystemParameters.WorkArea.Top + slot / 2 * Height;
        }
        ContentRendered += Ready;
        async void Ready(object? sender, EventArgs e)
        {
            ContentRendered -= Ready;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            using var process = Process.GetCurrentProcess();
            var elapsed = (DateTime.Now - process.StartTime).TotalMilliseconds;
            try
            {
                if (!IsLoaded || !Document.IsVisible || Icon == null || Document.ActualHeight == 0)
                    throw new InvalidOperationException("Incomplete window");
                int nodes = 0, editors = 0;
                void Inspect(DependencyObject parent)
                {
                    nodes++;
                    if (parent is TextBox) editors++;
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) Inspect(VisualTreeHelper.GetChild(parent, i));
                }
                Inspect(this);
                if (args.Contains("--verify") && model.Draft is TaskItem && _editor != null && model.Rows.Count == 4)
                {
                    _editor.SelectedText = "Release verification — اردو 한국어";
                    LeaveEditor();
                    ToggleTheme(this, new());
                    if (!((App)Application.Current).IsDark) throw new InvalidOperationException();
                    if (!await _save.FlushAsync()) throw new IOException();
                    var backup = store.Backup();
                    var json = output + ".export.json";
                    store.Export(json);
                    var imported = store.Import(TaskStore.ReadJson(json));
                    if (imported.Entries.Count(x => x.Kind == Kind.Task) != 2) throw new InvalidOperationException();
                    LoadDocument(store.Import(TaskStore.ReadBackup(backup), true, true));
                }
                var snapshot = store.Snapshot();
                bool verified = snapshot.Entries.Any(x => x.Text == "Release verification — اردو 한국어") &&
                    snapshot.Settings.Dark && ((App)Application.Current).IsDark;
                if (args.Contains("--minimized")) WindowState = WindowState.Minimized;
                var result = new
                {
                    elapsed,
                    nodes,
                    editors,
                    verified,
                    count = snapshot.Entries.Count(x => x.Kind == Kind.Task),
                    heap = GC.GetTotalMemory(false),
                    icon = Icon.Width,
                    dark = ((App)Application.Current).IsDark
                };
                File.WriteAllText(output + ".tmp", JsonSerializer.Serialize(result));
                File.Move(output + ".tmp", output + ".ready", true);
            }
            catch (Exception error)
            {
                ErrorLog.Write(store.Root, "probe", error);
                File.WriteAllText(output + ".failed", error.GetType().Name);
                Close();
            }
        }
        StateChanged += (_, _) =>
        {
            try { File.WriteAllText(output + ".state", WindowState.ToString()); } catch (IOException) { }
        };
        Closed += (_, _) =>
        {
            try { File.WriteAllText(output + ".heap", GC.GetTotalMemory(false).ToString()); }
            catch (IOException) { }
        };
    }
}
