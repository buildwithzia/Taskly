using System.Globalization;
using System.Windows;
using Taskly.Models;

namespace Taskly.Controls;

public partial class ReminderDialog : Window
{
    internal Reminder? Result { get; private set; }

    internal ReminderDialog(Entry task, Preferences settings)
    {
        InitializeComponent();
        TaskName.Text = task.Text;
        var reminder = task.Reminder;
        var when = reminder?.Due?.ToLocalTime() ?? DateTime.Now.AddMinutes(15);
        Day.SelectedDate = when.Date;
        Clock.Text = when.ToString("HH:mm", CultureInfo.InvariantCulture);
        Once.IsChecked = reminder == null || reminder.Repeat == Frequency.Once;
        Daily.IsChecked = reminder?.Repeat == Frequency.Daily;
        Weekly.IsChecked = reminder?.Repeat == Frequency.Weekly;
        Remove.Visibility = reminder?.Due == null ? Visibility.Collapsed : Visibility.Visible;
        Hint.Text = !settings.Notifications ? "Notifications are paused in Settings."
            : settings.Background ? "Reminders also run in the tray."
            : "Keep Taskly open or enable the tray in Settings.";
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        if (Day.SelectedDate is not DateTime date || date.Year > 9998 ||
            !TimeOnly.TryParseExact(Clock.Text.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var time))
        {
            Hint.Text = "Choose a date and enter a time like 09:30.";
            return;
        }
        var local = date.Date + time.ToTimeSpan();
        var utc = local.ToUniversalTime();
        if (TimeZoneInfo.Local.IsInvalidTime(local) || utc <= DateTime.UtcNow)
        {
            Hint.Text = "Choose a valid local time in the future.";
            return;
        }
        Result = new(utc, Weekly.IsChecked == true ? Frequency.Weekly :
            Daily.IsChecked == true ? Frequency.Daily : Frequency.Once);
        DialogResult = true;
    }

    private void Clear(object sender, RoutedEventArgs e) => DialogResult = true;
}
