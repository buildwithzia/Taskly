using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Taskly.Models;
using Taskly.Services;

namespace Taskly.ViewModels;

public sealed partial class AddTaskRow(Category category) : ObservableObject
{
    public Category Category { get; } = category;
    [ObservableProperty] private bool _isHovered;
    [ObservableProperty] private bool _empty;
}

public sealed record AddCategoryRow;
public sealed record Result(DocumentEntry Item, string Context, string Query = "");
public enum Placement { Before, After, Inside }
public enum PanelMode { None, Search, Completed, Trash, Settings }

internal sealed class DocumentRows : ObservableCollection<object>
{
    public void Replace(IEnumerable<object> values)
    {
        Items.Clear();
        foreach (var item in values) Items.Add(item);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}

public sealed partial class DocumentViewModel : ObservableObject
{
    private const long Step = 1L << 30;
    private readonly Dictionary<Guid, DocumentEntry> _items;
    private readonly Dictionary<Guid, AddTaskRow> _buttons = [];
    private readonly AddCategoryRow _footer = new();
    private readonly SaveQueue _save;
    private readonly Dictionary<Guid, List<DocumentEntry>> _children = [];
    private static readonly IComparer<DocumentEntry> ByOrder = Comparer<DocumentEntry>.Create((a, b) =>
    {
        var order = a.Value.Order.CompareTo(b.Value.Order);
        return order != 0 ? order : a.Id.CompareTo(b.Id);
    });
    private readonly List<Change> _undo = [], _redo = [];
    private sealed record Change(Dictionary<Guid, Entry?> Before, Dictionary<Guid, Entry?> After, Guid From, Guid To);
    public Preferences Settings { get; private set; }
    public TaskPage Current => (TaskPage)_items[Settings.Current];
    public Category Inbox => (Category)Children(Current.Id).First(x => x.Value.Inbox);
    public Category ActiveCategory { get; set; } = null!;
    public ObservableCollection<TaskPage> Lists { get; } = [];
    public ObservableCollection<object> Rows { get; } = new DocumentRows();
    public DocumentEntry? Draft { get; private set; }
    public DocumentEntry this[Guid id] => _items[id];
    public bool Contains(DocumentEntry entry) => _items.GetValueOrDefault(entry.Id) == entry;
    public int HistoryCount => _undo.Count;
    public event Action? HistoryChanged;

    public DocumentViewModel(Workspace workspace, SaveQueue save)
    {
        _save = save;
        Settings = workspace.Settings;
        _items = workspace.Entries.ToDictionary(x => x.Id, DocumentEntry.Wrap);
        foreach (var item in _items.Values)
        {
            if (item.Value.Deleted == null) Group(item.Value.Owner).Add(item);
            if (item.Value.Reminder?.Due is DateTime due && Active(item)) _scheduled.Add((due, item.Id));
        }
        foreach (var group in _children.Values) group.Sort(ByOrder);
        Refresh();
    }

    private IReadOnlyList<DocumentEntry> Children(Guid? owner) =>
        _children.TryGetValue(owner ?? Guid.Empty, out var list) ? list : Array.Empty<DocumentEntry>();

    private List<DocumentEntry> Group(Guid? owner)
    {
        var key = owner ?? Guid.Empty;
        if (!_children.TryGetValue(key, out var members)) _children[key] = members = [];
        return members;
    }

    public Category CategoryOf(TaskItem item) => (Category)_items[item.Value.CategoryId!.Value];
    public TaskPage PageOf(DocumentEntry entry) => entry switch
    {
        TaskPage page => page,
        Category c => (TaskPage)_items[c.Value.ListId!.Value],
        _ => PageOf(CategoryOf((TaskItem)entry))
    };

    public void SetHover(Category category, bool hovered)
    {
        if (_buttons.TryGetValue(category.Id, out var button)) button.IsHovered = hovered;
    }

    private static void Reconcile<T>(ObservableCollection<T> current, List<T> next) where T : class
    {
        int start = 0, tail = 0;
        while (start < current.Count && start < next.Count && current[start] == next[start]) start++;
        while (tail < current.Count - start && tail < next.Count - start && current[^(tail + 1)] == next[^(tail + 1)]) tail++;
        if (current.Count + next.Count - 2 * (start + tail) > 100)
        {
            if (current is DocumentRows rows) rows.Replace(next);
            else
            {
                current.Clear();
                foreach (var row in next) current.Add(row);
            }
            return;
        }
        while (current.Count > start + tail) current.RemoveAt(start);
        for (int i = start; i < next.Count - tail; i++) current.Insert(i, next[i]);
    }

    private void Refresh()
    {
        Reconcile(Lists, Children(null).Cast<TaskPage>().ToList());
        var next = new List<object> { Current };
        var categories = Children(Current.Id).Cast<Category>().OrderByDescending(x => x.Value.Inbox).ToArray();
        Current.HasChildren = categories.Length > 1;
        if (ActiveCategory == null || !categories.Contains(ActiveCategory)) ActiveCategory = Inbox;
        foreach (var category in categories)
        {
            if (!category.Value.Inbox) next.Add(category);
            if (category.Collapsed) continue;
            // Keep just the ancestor cursors, even for a flat list with 50,000 siblings.
            int start = next.Count;
            var stack = new Stack<(IReadOnlyList<DocumentEntry> Items, int Index, int Level)>();
            stack.Push((Children(category.Id), 0, 0));
            while (stack.TryPop(out var cursor))
            {
                var (siblings, index, level) = cursor;
                if (index >= siblings.Count) continue;
                var task = (TaskItem)siblings[index];
                stack.Push((siblings, index + 1, level));
                var descendants = Children(task.Id);
                bool visible = !task.IsComplete || Settings.ShowCompleted;
                if (visible)
                {
                    task.Depth = level;
                    task.HasChildren = descendants.Count > 0;
                    next.Add(task);
                }
                if (descendants.Count > 0 && (!visible || !task.Collapsed))
                    stack.Push((descendants, 0, visible ? level + 1 : level));
            }
            bool empty = next.Count == start;
            if (empty && category.Value.Inbox && categories.Length > 1) continue;
            if (!_buttons.TryGetValue(category.Id, out var button))
                _buttons[category.Id] = button = new(category);
            button.Empty = empty;
            next.Add(button);
        }
        next.Add(_footer);
        Reconcile(Rows, next);
    }

    public void Preferences(Preferences settings)
    {
        var previous = Settings;
        Settings = settings;
        if (previous.Current != settings.Current || previous.ShowCompleted != settings.ShowCompleted) Refresh();
        _save.Enqueue([], Settings);
    }

    public void Switch(TaskPage page)
    {
        if (page.Value.Deleted == null && Contains(page)) Preferences(Settings with { Current = page.Id });
    }

    private void Apply(Dictionary<Guid, Entry?> changes, Guid current, bool persist = true)
    {
        bool layout = current != Settings.Current;
        foreach (var (id, value) in changes)
        {
            var previous = _items.GetValueOrDefault(id);
            var old = previous?.Value;
            if (old?.Reminder != value?.Reminder)
            {
                if (old?.Reminder?.Due is DateTime prior) _scheduled.Remove((prior, id));
                if (value?.Reminder?.Due is DateTime next) _scheduled.Add((next, id));
                ReminderChanged?.Invoke(id, old?.Reminder, value?.Reminder);
            }
            if (old == null || value == null || old.Owner != value.Owner || old.Order != value.Order ||
                old.Deleted != value.Deleted || old.Collapsed != value.Collapsed ||
                (!Settings.ShowCompleted && old.Completed != value.Completed)) layout = true;
            var reindex = old == null || value == null || old.Owner != value.Owner ||
                old.Order != value.Order || old.Deleted != value.Deleted;
            if (reindex && old is { Deleted: null })
            {
                var members = Group(old.Owner);
                members.Remove(previous!);
                if (members.Count == 0) _children.Remove(old.Owner ?? Guid.Empty);
            }
            if (value == null)
            {
                _items.Remove(id);
                _buttons.Remove(id);
            }
            else if (previous == null) _items.Add(id, DocumentEntry.Wrap(value));
            else previous.Update(value);
            if (reindex && value is { Deleted: null })
            {
                var siblings = Group(value.Owner);
                var item = _items[id];
                siblings.Insert(~siblings.BinarySearch(item, ByOrder), item);
            }
        }
        Settings = Settings with { Current = current };
        if (layout)
        {
            Refresh();
        }
        if (persist) _save.Enqueue(changes, Settings);
    }

    private void Commit(Dictionary<Guid, Entry?> changes, Guid? current = null, Guid? created = null)
    {
        if (changes.Count == 0) return;
        var before = changes.Keys.ToDictionary(id => id, id => id == created ? null : _items.GetValueOrDefault(id)?.Value);
        var target = current ?? Settings.Current;
        _undo.Add(new(before, changes, Settings.Current, target));
        if (_undo.Count > 80) _undo.RemoveAt(0);
        _redo.Clear();
        Apply(changes, target);
        HistoryChanged?.Invoke();
    }

    public bool Undo(bool redo = false)
    {
        var source = redo ? _redo : _undo;
        if (source.Count == 0) return false;
        var command = source[^1];
        source.RemoveAt(source.Count - 1);
        (redo ? _undo : _redo).Add(command);
        Apply(redo ? command.After : command.Before, redo ? command.To : command.From);
        HistoryChanged?.Invoke();
        return true;
    }

    public void Toggle(TaskItem task)
    {
        var now = DateTime.UtcNow;
        Commit(new() { [task.Id] = task.Value with { Completed = task.IsComplete ? null : now, Reminder = null, Updated = now } });
    }

    public void Fold(DocumentEntry entry)
    {
        if (entry.Value.Inbox || entry is TaskPage) return;
        Commit(new() { [entry.Id] = entry.Value with { Collapsed = !entry.Collapsed, Updated = DateTime.UtcNow } });
    }

    public TaskPage AddList(string title = "Untitled list")
    {
        var page = Entry.New(Kind.List, title, End(null));
        var inbox = Entry.New(Kind.Heading, "", 0, list: page.Id, inbox: true);
        Commit(new() { [page.Id] = page, [inbox.Id] = inbox }, page.Id);
        return Current;
    }

    private long End(Guid? parent) => (Children(parent).LastOrDefault()?.Value.Order ?? 0) + Step;

    public DocumentEntry BeginDraft(Category? category = null, TaskItem? after = null)
    {
        // A second shortcut can arrive before the previous row has been realized.
        if (Draft != null) return Draft;
        if (category?.Collapsed == true) Fold(category);
        var parent = after?.Value.ParentId;
        var owner = parent ?? category?.Id ?? Current.Id;
        var order = End(owner);
        if (after != null)
        {
            var siblings = Children(owner).ToList();
            order = Slot(siblings, siblings.IndexOf(after) + 1);
        }
        var entry = category == null ? Entry.New(Kind.Heading, "", order, list: Current.Id)
            : Entry.New(Kind.Task, "", order, category: category.Id, parent: parent);
        Apply(new() { [entry.Id] = entry }, Settings.Current, false);
        return Draft = _items[entry.Id];
    }

    // A preview only changes the queued database value. The original stays available for Escape.
    public void CancelPreview(DocumentEntry entry) => _save.Enqueue([new(entry.Id, null)], Settings);

    public void Preview(DocumentEntry entry, string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
            _save.Enqueue([new(entry.Id, entry.Value with { Text = text, Updated = DateTime.UtcNow })], Settings);
    }

    public void Finish(DocumentEntry entry, string text, bool cancel = false, bool previewed = false)
    {
        var draft = Draft == entry;
        if (draft) Draft = null;
        if (cancel || string.IsNullOrWhiteSpace(text) || text == entry.Text)
        {
            if (draft) Apply(new() { [entry.Id] = null }, Settings.Current, previewed);
            else if (previewed) _save.Enqueue([new(entry.Id, entry.Value)], Settings);
            return;
        }
        Commit(new() { [entry.Id] = entry.Value with { Text = text, Updated = DateTime.UtcNow } }, created: draft ? entry.Id : null);
    }

    private long Slot(List<DocumentEntry> siblings, int index)
    {
        if (siblings.Count == 0) return Step;
        if (index == 0) return siblings[0].Value.Order - Step;
        if (index == siblings.Count) return siblings[^1].Value.Order + Step;
        long left = siblings[index - 1].Value.Order, right = siblings[index].Value.Order;
        if (right - left > 1) return left + (right - left) / 2;
        // Re-space exhausted integer gaps. This changes no visible ordering.
        var normalized = new Dictionary<Guid, Entry?>();
        for (int i = 0; i < siblings.Count; i++)
            normalized[siblings[i].Id] = siblings[i].Value with { Order = (i + 1) * Step };
        Commit(normalized);
        return index * Step + Step / 2;
    }
}
