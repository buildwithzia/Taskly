using Taskly.Models;

namespace Taskly.ViewModels;

public sealed partial class DocumentViewModel
{
    private readonly SortedSet<(DateTime Due, Guid Id)> _scheduled = [];
    internal event Action<Guid, Reminder?, Reminder?>? ReminderChanged;
    internal IEnumerable<Guid> TicketIds => _items.Values.Where(item => item.Value.Reminder?.Ticket != null).Select(item => item.Id);
    internal bool HasTickets => TicketIds.Any();
    internal DateTime? NextDue => _scheduled.Count == 0 ? null : _scheduled.Min.Due;

    internal TaskItem? LiveTask(Guid id) =>
        _items.GetValueOrDefault(id) is TaskItem { IsComplete: false } task && Active(task) ? task : null;

    internal void SetReminder(TaskItem task, Reminder? reminder)
    {
        if (LiveTask(task.Id) != task || task == Draft || task.Value.Reminder == reminder) return;
        Commit(new() { [task.Id] = task.Value with { Reminder = reminder, Updated = DateTime.UtcNow } });
    }

    internal List<(Guid Id, Guid Ticket)> TakeDue(DateTime now)
    {
        var deliveries = new List<(Guid, Guid)>();
        if (!Settings.Notifications) return deliveries;
        var batch = new Dictionary<Guid, Entry?>();
        foreach (var (due, id) in _scheduled)
        {
            if (due > now) break;
            var item = _items[id];
            var next = Active(item) ? item.Value.Reminder!.Delivered(now) : null;
            if (next?.Ticket is Guid ticket) deliveries.Add((id, ticket));
            Advance(batch, item.Value, next);
        }
        if (batch.Count > 0) Apply(batch, Settings.Current);
        return deliveries;
    }

    internal bool RespondToReminder(Guid id, Guid ticket, int minutes, DateTime now)
    {
        if (minutes is not (0 or 5 or 10 or 30) || !Settings.Notifications ||
            LiveTask(id) is not { } task || task.Value.Reminder is not { } reminder ||
            reminder.Ticket != ticket) return false;
        var batch = new Dictionary<Guid, Entry?>();
        if (minutes == 0)
        {
            Advance(batch, task.Value, null);
            Apply(batch, Settings.Current);
            Toggle(task);
        }
        else
        {
            Advance(batch, task.Value, reminder with { SnoozeUtc = now.AddMinutes(minutes), Ticket = null });
            Apply(batch, Settings.Current);
        }
        return true;
    }

    // Text edits, folding and moves keep whole row snapshots. Undo must not replay an alarm.
    private void Advance(Dictionary<Guid, Entry?> batch, Entry row, Reminder? next)
    {
        void Patch(Dictionary<Guid, Entry?> snapshot)
        {
            if (snapshot.TryGetValue(row.Id, out var saved) && saved != null && saved.Reminder == row.Reminder)
                snapshot[row.Id] = saved with { Reminder = next };
        }
        foreach (var change in _undo.Concat(_redo))
        {
            Patch(change.Before);
            Patch(change.After);
        }
        batch[row.Id] = row with { Reminder = next };
    }
}
