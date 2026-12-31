using System.IO;
using System.Windows;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Win32;
using Taskly.Models;
using Taskly.Services;

namespace Taskly;

public partial class MainWindow
{
    // Explicit desktop smoke test. Runs only in a temporary profile, with a unique Run value.
    internal async void CheckDesktop(bool startup)
    {
        var output = Path.Combine(_save.Store.Root, Environment.ProcessId + ".desktop");
        void Record(string result) => File.AppendAllText(output, result + Environment.NewLine);
        try
        {
            await Task.Delay(500);
            if (!startup)
            {
                var name = "Taskly-Test-" + Guid.NewGuid().ToString("N");
                var registration = new WindowsStartup(name);
                try
                {
                    registration.Enabled = true;
                    using var key = Registry.CurrentUser.OpenSubKey(WindowsStartup.RunKey);
                    if (!registration.Enabled || !Equals(key?.GetValue(name), WindowsStartup.Command))
                        throw new InvalidOperationException("Run entry did not match");
                }
                finally { registration.Enabled = false; }
                if (registration.Enabled) throw new InvalidOperationException("Startup removal failed");
                Record("PASS current-user startup registration, quoted path and removal");
                LeaveEditor();
                _document.Preferences(_document.Settings with { Background = true, StartMinimized = true, Sound = false });
                var draft = _document.BeginDraft(_document.Inbox);
                _document.Finish(draft, "Taskly release check");
                _document.SetReminder((TaskItem)draft, new(DateTime.UtcNow.AddSeconds(-1), Frequency.Once));
                // Exit before delivery. A second launch must catch up while hidden.
                ExitTaskly();
                return;
            }

            if (_tray == null || IsVisible) throw new InvalidOperationException("Expected hidden startup");
            Record("PASS start minimized to tray");
            await Task.Delay(2500);
            var task = _document.Rows.OfType<TaskItem>().Single();
            if (task.Value.Reminder?.Ticket is not Guid ticket || task.Scheduled ||
                _save.Store.Snapshot().Entries.Single(x => x.Id == task.Id).Reminder?.Ticket != ticket)
                throw new InvalidOperationException("Missing committed delivery");
            Record("PASS missed reminder consumed once and persisted");
            var history = ToastNotificationManagerCompat.History.GetHistory()
                .Where(t => t.Tag == WindowsReminders.Tag(task.Id)).ToList();
            if (history.Count != 1) throw new InvalidOperationException("Expected one toast in Windows history, got " + history.Count);
            var xml = history.Single().Content.GetXml();
            var prefix = $"{task.Id:N}/{ticket:N}/";
            if (!new[] { "0", "5", "10", "30", "open" }.All(s => xml.Contains(prefix + s)))
                throw new InvalidOperationException("Missing action in native toast");
            Record("PASS Windows notification history and action payloads");
            HandleAction(prefix + "10");
            HandleAction(prefix + "0");
            if (task.IsComplete || _document.NextDue is not DateTime due || Math.Abs((due - DateTime.UtcNow).TotalMinutes - 10) > .1)
                throw new InvalidOperationException("Snooze failed");
            _document.SetReminder(task, new(DateTime.UtcNow.AddMinutes(-1), Frequency.Daily));
            var done = _document.TakeDue(DateTime.UtcNow).Single();
            HandleAction($"{task.Id:N}/{done.Ticket:N}/0");
            if (!task.IsComplete || _document.NextDue != null) throw new InvalidOperationException("Done failed");
            Record("PASS action handlers and stale ticket rejection");
            _tray.OpenItem.PerformClick();
            if (!IsVisible) throw new InvalidOperationException("Tray open failed");
            Close();
            if (IsVisible) throw new InvalidOperationException("Close to tray failed");
            Record("PASS tray Open Taskly and close to tray");
            _tray.ExitItem.PerformClick();
        }
        catch (Exception error)
        {
            Record("FAIL " + error);
            if (Notice.IsVisible) Record(NoticeText.Text);
            ExitTaskly();
        }
    }
}
