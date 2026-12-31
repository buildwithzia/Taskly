using Microsoft.Toolkit.Uwp.Notifications;
using Windows.UI.Notifications;
using Taskly.Models;

namespace Taskly.Services;

internal static class WindowsReminders
{
    internal static void Listen(Action<string> activate) =>
        ToastNotificationManagerCompat.OnActivated += e => activate(e.Argument);

    internal static string Tag(Guid id) => id.ToString("N")[..16];

    internal static void Remove(Guid id) => ToastNotificationManagerCompat.History.Remove(Tag(id));

    internal static ToastNotification Create(Entry task, bool sound)
    {
        var prefix = $"{task.Id:N}/{task.Reminder!.Ticket:N}/";
        var text = task.Text;
        if (text.Length > 240) text = text[..(char.IsHighSurrogate(text[239]) ? 239 : 240)] + "…";
        var content = new ToastContentBuilder()
            .AddText("Task reminder").AddText(text)
            .AddButton(new ToastButton("Snooze 5 min", prefix + "5"))
            .AddButton(new ToastButton("10 min", prefix + "10"))
            .AddButton(new ToastButton("30 min", prefix + "30"))
            .AddButton(new ToastButton("Mark as Done", prefix + "0"))
            .GetToastContent();
        content.Launch = prefix + "open";
        if (!sound) content.Audio = new ToastAudio { Silent = true };
        return new ToastNotification(content.GetXml())
        {
            Tag = Tag(task.Id),
            ExpirationTime = DateTimeOffset.Now.AddDays(1)
        };
    }

    internal static void Show(Entry task, bool sound, Action<Exception> failed)
    {
        var notifier = ToastNotificationManagerCompat.CreateToastNotifier();
        if (notifier.Setting != NotificationSetting.Enabled)
            throw new InvalidOperationException("Notifications are disabled in Windows.");
        var toast = Create(task, sound);
        toast.Failed += (_, e) => failed(e.ErrorCode);
        notifier.Show(toast);
    }
}
