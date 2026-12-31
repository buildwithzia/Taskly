using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Taskly.Controls;
using Taskly.Models;
using Taskly.Services;
using Taskly.ViewModels;

namespace Taskly;

public partial class MainWindow
{
    private readonly DispatcherTimer _alarm = new();
    private readonly List<(Guid Id, Guid Ticket)> _pendingAlerts = [];
    private WindowsStartup? _startup;
    private Tray? _tray;
    private bool _exiting, _delivering, _listening, _desktop;

    internal void StartDesktop(bool normalProfile, bool startup, bool toastActivation)
    {
        _desktop = true;
        if (normalProfile) _startup = new();
        _document.ReminderChanged += ReminderChanged;
        _alarm.Tick += Deliver;
        SystemEvents.PowerModeChanged += PowerChanged;
        SystemEvents.TimeChanged += ClockChanged;
        Closed += (_, _) =>
        {
            _desktop = false;
            _alarm.Stop();
            SystemEvents.PowerModeChanged -= PowerChanged;
            SystemEvents.TimeChanged -= ClockChanged;
            _document.ReminderChanged -= ReminderChanged;
            _tray?.Dispose();
        };
        ConfigureTray();
        if (toastActivation || _document.HasTickets) ListenForActions();
        if (startup && _document.Settings.StartMinimized && _tray != null)
        {
            new WindowInteropHelper(this).EnsureHandle();
            ScheduleDaily();
        }
        else
        {
            if (startup && _document.Settings.StartMinimized)
                SourceInitialized += (_, _) => WindowState = WindowState.Minimized;
            Show();
        }
        Arm();
    }

    internal void OpenTaskly()
    {
        if (_closing) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized)
            WindowState = _document.Settings.Maximized ? WindowState.Maximized : WindowState.Normal;
        Activate();
    }

    private void ExitTaskly()
    {
        if (_transferring || !IsEnabled) { OpenTaskly(); return; }
        _exiting = true;
        Close();
    }

    private void ConfigureTray()
    {
        if (!_desktop) return;
        if (_document.Settings.Background)
        {
            try { _tray ??= new Tray(OpenTaskly, () => Dispatcher.InvokeAsync(ExitTaskly)); }
            catch (Exception ex)
            {
                ErrorLog.Write(_save.Store.Root, "tray", ex);
                _document.Preferences(_document.Settings with { Background = false });
                Inform("The tray is unavailable. Keep Taskly open for reminders.", true);
            }
        }
        else
        {
            _tray?.Dispose();
            _tray = null;
        }
    }

    private void OpenSettings(object sender, RoutedEventArgs e) => ShowPanel(PanelMode.Settings);

    private void ShowSettings()
    {
        if (PreferencesHost.Content is not SettingsPage page)
        {
            page = new SettingsPage();
            PreferencesHost.Content = page;
            page.Edited += ChangeSettings;
            page.Transfer += restore => Transfer(restore ? TransferAction.Restore : TransferAction.Backup);
        }
        try { page.Display(_document.Settings, _startup?.Enabled == true, _startup != null); }
        catch (Exception error)
        {
            ErrorLog.Write(_save.Store.Root, "read startup", error);
            page.Display(_document.Settings, false, false);
            Inform("Windows startup settings are unavailable.", true);
        }
    }

    private void ChangeSettings(Preferences edited, bool startup)
    {
        var old = _document.Settings;
        try
        {
            if (_startup != null && _startup.Enabled != startup) _startup.Enabled = startup;
        }
        catch (Exception error)
        {
            ErrorLog.Write(_save.Store.Root, "write startup", error);
            Inform("Couldn’t change Windows startup. Check permissions and the app path.", true);
        }
        _document.Preferences(old with
        {
            Dark = edited.Dark, Notifications = edited.Notifications, Sound = edited.Sound,
            Background = edited.Background, StartMinimized = edited.StartMinimized
        });
        if (old.Dark != edited.Dark) ApplyTheme();
        if (old.Background != edited.Background) ConfigureTray();
        if (old.Notifications && !edited.Notifications)
            foreach (var id in _document.TicketIds) RemoveToast(id);
        Arm();
        ShowSettings();
    }

    private void EditReminder(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TaskItem task }) Schedule(task);
    }

    private void Schedule(TaskItem task)
    {
        LeaveEditor();
        if (_document.LiveTask(task.Id) != task) return;
        var dialog = new ReminderDialog(task.Value, _document.Settings) { Owner = this };
        if (dialog.ShowDialog() == true) _document.SetReminder(task, dialog.Result);
    }

    private void ClockChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(Arm);
    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatcher.InvokeAsync(Arm);
    }

    private void ReminderChanged(Guid id, Reminder? before, Reminder? after)
    {
        if (before?.Ticket != null && before.Ticket != after?.Ticket) RemoveToast(id);
        Arm();
    }

    private void RemoveToast(Guid id)
    {
        try { WindowsReminders.Remove(id); }
        catch (Exception error) { ErrorLog.Write(_save.Store.Root, "remove toast", error); }
    }

    private void Arm()
    {
        _alarm.Stop();
        if (!_desktop || _closing || _delivering || _transferring || _save.Error != null ||
            !_document.Settings.Notifications) return;
        var due = _pendingAlerts.Count > 0 ? DateTime.UtcNow : _document.NextDue;
        if (due == null) return;
        // DispatcherTimer accepts at most Int32.MaxValue milliseconds.
        _alarm.Interval = TimeSpan.FromMilliseconds(Math.Clamp((due.Value - DateTime.UtcNow).TotalMilliseconds, 1, int.MaxValue - 1));
        _alarm.Start();
    }

    private void ListenForActions()
    {
        if (_listening) return;
        WindowsReminders.Listen(args => Dispatcher.InvokeAsync(() => HandleAction(args)));
        _listening = true;
    }

    private async void Deliver(object? sender, EventArgs e)
    {
        _alarm.Stop();
        if (_delivering || _transferring || _closing) return;
        _delivering = true;
        try
        {
            _pendingAlerts.AddRange(_document.TakeDue(DateTime.UtcNow));
            if (_pendingAlerts.Count == 0) return;
            if (_previewed && _editing != null && _editor != null)
                _document.Preview(_editing, _editor.Text);
            // Commit tickets and advance recurring times before handing alerts to Windows.
            if (!await _save.FlushAsync() || _closing || _transferring || !_document.Settings.Notifications) return;
            foreach (var (id, ticket) in _pendingAlerts)
            {
                var task = _document.LiveTask(id);
                if (task?.Value.Reminder?.Ticket != ticket) continue;
                try
                {
                    ListenForActions();
                    WindowsReminders.Show(task.Value, _document.Settings.Sound,
                        error => Dispatcher.InvokeAsync(() => AlertFailed(error)));
                }
                catch (Exception error) { AlertFailed(error); }
            }
            _pendingAlerts.Clear();
        }
        finally { _delivering = false; Arm(); }
    }

    private void AlertFailed(Exception error)
    {
        ErrorLog.Write(_save.Store.Root, "notification", error);
        Inform("A reminder couldn’t be shown. Check Taskly in Windows notification settings.", true);
    }

    internal void HandleAction(string args)
    {
        if (_closing || _transferring || !_desktop) return;
        var parts = args.Split('/');
        if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "N", out var id) ||
            !Guid.TryParseExact(parts[1], "N", out var ticket) ||
            _document.LiveTask(id) is not { } task || task.Value.Reminder?.Ticket != ticket) return;
        if (parts[2] == "open")
        {
            OpenTaskly();
            Go(task);
        }
        else if (int.TryParse(parts[2], out var minutes))
        {
            if (task == _editing) LeaveEditor();
            if (_document.RespondToReminder(id, ticket, minutes, DateTime.UtcNow)) RefreshResults();
        }
    }
}
