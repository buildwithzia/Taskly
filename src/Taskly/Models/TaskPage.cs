using CommunityToolkit.Mvvm.ComponentModel;

namespace Taskly.Models;

public enum Kind { List, Heading, Task }

// Immutable values can safely cross from the dispatcher to the SQLite writer.
public sealed record Entry(Guid Id, Kind Kind, string Text, long Order, DateTime Created,
    DateTime Updated, Guid? ListId = null, Guid? CategoryId = null, Guid? ParentId = null,
    bool Inbox = false, bool Collapsed = false, DateTime? Completed = null, DateTime? Deleted = null,
    Reminder? Reminder = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? Owner => ParentId ?? CategoryId ?? ListId;
    public static Entry New(Kind kind, string text, long order, Guid? list = null,
        Guid? category = null, Guid? parent = null, bool inbox = false)
    {
        var now = DateTime.UtcNow;
        return new(Guid.NewGuid(), kind, text, order, now, now, list, category, parent, inbox);
    }
}

public sealed record Preferences(Guid Current, bool Dark = false, bool Sidebar = false,
    bool ShowCompleted = true, double Width = 1000, double Height = 800,
    double? Left = null, double? Top = null, bool Maximized = false,
    bool Notifications = true, bool Sound = true, bool Background = false,
    bool StartMinimized = false);

public sealed record Workspace(IReadOnlyList<Entry> Entries, Preferences Settings);

public abstract partial class DocumentEntry(Entry value) : ObservableObject
{
    public Entry Value { get; private set; } = value;
    public Guid Id => Value.Id;
    public string Text => Value.Text;
    public bool Collapsed => Value.Collapsed;
    public bool Scheduled => Value.Reminder?.Due != null;
    public string ReminderHint => Value.Reminder?.Due is DateTime due
        ? $"{due.ToLocalTime():g} · {Value.Reminder.Repeat}" : "Set reminder";
    public bool IsComplete => Value.Completed != null;
    public string FoldIcon => Collapsed ? "›" : "⌄";
    [ObservableProperty] private bool _hasChildren;
    [ObservableProperty] private int _depth;

    public void Update(Entry value)
    {
        var old = Value;
        Value = value;
        if (old.Reminder != value.Reminder)
        {
            OnPropertyChanged(nameof(Scheduled));
            OnPropertyChanged(nameof(ReminderHint));
        }
        if (old.Text != value.Text) OnPropertyChanged(nameof(Text));
        if (old.Completed != value.Completed) OnPropertyChanged(nameof(IsComplete));
        if (old.Collapsed != value.Collapsed)
        {
            OnPropertyChanged(nameof(Collapsed));
            OnPropertyChanged(nameof(FoldIcon));
        }
    }

    public static DocumentEntry Wrap(Entry value) => value.Kind switch
    {
        Kind.List => new TaskPage(value),
        Kind.Heading => new Category(value),
        _ => new TaskItem(value)
    };
}

public sealed class TaskPage(Entry value) : DocumentEntry(value);
public sealed class Category(Entry value) : DocumentEntry(value);
public sealed class TaskItem(Entry value) : DocumentEntry(value);
