using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Taskly.Models;

namespace Taskly.Controls;

public partial class SettingsPage : UserControl
{
    internal event Action<Preferences, bool>? Edited;
    internal event Action<bool>? Transfer;
    private Preferences _settings = null!;

    public SettingsPage()
    {
        InitializeComponent();
        var version = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        VersionLabel.Text = $"Taskly v{version}";
    }

    internal void Display(Preferences settings, bool startup, bool available)
    {
        _settings = settings;
        Light.IsChecked = !settings.Dark;
        Dark.IsChecked = settings.Dark;
        Notifications.IsChecked = settings.Notifications;
        Sound.IsChecked = settings.Sound;
        BackgroundMode.IsChecked = settings.Background;
        Startup.IsChecked = startup;
        Startup.IsEnabled = available;
        Startup.ToolTip = available ? null : "Available in the installed or portable app.";
        Minimized.IsChecked = settings.StartMinimized;
        BackgroundHint.Text = !settings.Notifications
            ? "Reminders are paused. Turn notifications on to catch up."
            : settings.Background
                ? "Closing the window keeps reminders running. Choose Exit in the tray to stop Taskly."
                : "Closing Taskly stops reminders. Missed reminders appear when you reopen it.";
    }

    private void Changed(object sender, RoutedEventArgs e) => Edited?.Invoke(_settings with
    {
        Dark = Dark.IsChecked == true,
        Notifications = Notifications.IsChecked == true,
        Sound = Sound.IsChecked == true,
        Background = BackgroundMode.IsChecked == true,
        StartMinimized = Minimized.IsChecked == true
    }, Startup.IsChecked == true);

    private void Backup(object sender, RoutedEventArgs e) => Transfer?.Invoke(false);
    private void Restore(object sender, RoutedEventArgs e) => Transfer?.Invoke(true);
}
