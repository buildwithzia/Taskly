using System.IO;
using System.Windows;
using Microsoft.Win32;
using Taskly.Models;
using Taskly.Services;
using Taskly.ViewModels;

namespace Taskly;

public partial class MainWindow
{
    private enum TransferAction { Export, ExportList, Import, Backup, Restore }
    private bool _transferring;

    internal bool FlushForSessionEnd()
    {
        if (_transferring) return false;
        Finish();
        SavePlacement();
        return _save.FlushAsync(true).GetAwaiter().GetResult();
    }

    private void BackupFailure() => Dispatcher.InvokeAsync(() =>
        Inform("Changes saved. Daily backup failed. Check disk space and create a backup.", true));

    private void Inform(string message, bool persistent = false)
    {
        if (_save.Error != null) { SaveError(); return; }
        _toast.Stop();
        NoticeText.Text = message;
        NoticeAction.Content = "Dismiss";
        Notice.ToolTip = null;
        Notice.Visibility = Visibility.Visible;
        if (!persistent) _toast.Start();
    }

    private void LoadDocument(Workspace workspace)
    {
        _document.ReminderChanged -= ReminderChanged;
        _pendingAlerts.Clear();
        _document.HistoryChanged -= DismissUndo;
        _document = new DocumentViewModel(workspace, _save);
        _document.HistoryChanged += DismissUndo;
        _document.ReminderChanged += ReminderChanged;
        ConfigureTray();
        _syncing = true;
        DataContext = _document;
        _syncing = false;
        ShowPanel(PanelMode.None);
        ApplyTheme();
        var placement = workspace.Settings;
        WindowState = WindowState.Normal;
        Width = Math.Clamp(placement.Width, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
        Height = Math.Clamp(placement.Height, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
        if (placement.Left is double x && placement.Top is double y &&
            x >= SystemParameters.VirtualScreenLeft && y >= SystemParameters.VirtualScreenTop &&
            x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60)
        {
            Left = x;
            Top = y;
        }
        if (MonitorFromWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle, 0) == IntPtr.Zero)
        {
            Left = SystemParameters.WorkArea.Left;
            Top = SystemParameters.WorkArea.Top;
        }
        if (placement.Maximized) WindowState = WindowState.Maximized;
        Document.ScrollIntoView(_document.Current);
    }

    private async void Transfer(TransferAction action)
    {
        if (_closing || _transferring) return;
        LeaveEditor();
        SavePlacement();
        _transferring = true;
        var store = _save.Store;
        var surface = (UIElement)Content;
        surface.IsEnabled = false;
        try
        {
            if (!await _save.FlushAsync(true)) { SaveError(); return; }
            if (action == TransferAction.Backup)
            {
                var path = await Task.Run(() => store.Backup());
                Inform("Backup verified in " + Path.GetDirectoryName(path));
                return;
            }
            if (action is TransferAction.Export or TransferAction.ExportList)
            {
                var dialog = new SaveFileDialog
                {
                    Title = "Export Taskly JSON",
                    Filter = "Taskly JSON (*.json)|*.json",
                    FileName = $"Taskly-{DateTime.Now:yyyy-MM-dd-HHmmss}.json",
                    DefaultExt = ".json"
                };
                if (dialog.ShowDialog(this) != true) return;
                Guid? id = action == TransferAction.ExportList ? _document.Current.Id : null;
                var destination = dialog.FileName;
                await Task.Run(() => store.Export(destination, id));
                Inform("Exported " + Path.GetFileName(destination));
                return;
            }

            bool restore = action == TransferAction.Restore;
            var open = new OpenFileDialog
            {
                Title = restore ? "Restore Taskly backup" : "Import Taskly JSON",
                Filter = restore ? "Taskly database (*.db)|*.db" : "Taskly JSON (*.json)|*.json",
                InitialDirectory = restore && Directory.Exists(store.BackupDirectory) ? store.BackupDirectory : ""
            };
            if (open.ShowDialog(this) != true) return;
            var file = open.FileName;
            var incoming = await Task.Run(() => restore ? TaskStore.ReadBackup(file) : TaskStore.ReadJson(file));
            var rows = incoming.Entries;
            string summary = $"{rows.Count(x => x.Kind == Kind.List)} list(s), {rows.Count(x => x.Kind == Kind.Heading && !x.Inbox)} heading(s), " +
                $"{rows.Count(x => x.Kind == Kind.Task)} task(s), including any trashed items.";
            bool replace = restore;
            if (!restore)
            {
                var answer = MessageBox.Show(this, summary + "\n\nAdd as new lists?\nYes adds independent copies. No opens the replacement option.",
                    "Import JSON", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
                if (answer == MessageBoxResult.Cancel) return;
                replace = answer == MessageBoxResult.No;
            }
            if (replace && MessageBox.Show(this, summary + "\n\nReplace all current lists, Trash and preferences? Taskly will verify a safety backup before replacing your data.",
                restore ? "Restore backup" : "Replace all data", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;

            var workspace = await Task.Run(() => store.Import(incoming, replace, restore));
            LoadDocument(workspace);
            _save.CheckDaily();
            Inform(restore ? "Backup restored" : replace ? "Data replaced" : "Lists imported");
        }
        catch (Exception error)
        {
            ErrorLog.Write(store.Root, action.ToString(), error);
            Inform(error is InvalidDataException or System.Text.Json.JsonException
                ? "This file is damaged or incompatible. Choose a valid Taskly file."
                : "Couldn’t complete the file operation. Check the file, permissions and free space.", true);
        }
        finally
        {
            surface.IsEnabled = true;
            _transferring = false;
            Arm();
        }
    }
}
