using Taskly.Models;

namespace Taskly.ViewModels;

public sealed partial class DocumentViewModel
{
    // Iterative traversal also includes separately deleted descendants for FK-safe moves.
    private IEnumerable<DocumentEntry> Tree(DocumentEntry root, bool includeDeleted)
    {
        var all = includeDeleted ? _items.Values.ToLookup(x => x.Value.Owner ?? Guid.Empty) : null;
        var stack = new Stack<DocumentEntry>();
        stack.Push(root);
        while (stack.TryPop(out var item))
        {
            yield return item;
            foreach (var child in all?[item.Id] ?? Children(item.Id)) stack.Push(child);
        }
    }

    public bool CanMove(DocumentEntry source, DocumentEntry target, Placement placement)
    {
        if (source == target || source.Value.Inbox || !Contains(source) || !Contains(target) ||
            source.Value.Deleted != null || target.Value.Deleted != null) return false;
        if (source is TaskPage) return target is TaskPage && placement != Placement.Inside;
        if (source is Category) return target is Category && !target.Value.Inbox &&
            placement != Placement.Inside && source.Value.ListId == target.Value.ListId;
        if (target is not TaskItem) return placement == Placement.Inside;
        for (var ancestor = target; ancestor.Value.ParentId is Guid id; ancestor = _items[id])
            if (source.Id == id) return false;
        return true;
    }

    private void Relocate(Dictionary<Guid, Entry?> batch, TaskItem task, Guid category, Guid? parent, long order)
    {
        var now = DateTime.UtcNow;
        batch[task.Id] = task.Value with { CategoryId = category, ParentId = parent, Order = order, Updated = now };
        if (category == task.Value.CategoryId) return;
        foreach (var child in Tree(task, true).Skip(1))
            batch[child.Id] = child.Value with { CategoryId = category, Updated = now };
    }

    public bool Move(DocumentEntry source, DocumentEntry target, Placement placement)
    {
        if (!CanMove(source, target, placement)) return false;
        if (source is TaskItem && target is TaskPage list)
            target = Children(list.Id).First(x => x.Value.Inbox);
        bool inside = placement == Placement.Inside;
        var owner = inside ? target.Id : target.Value.Owner;
        var siblings = Children(owner).Where(x => x != source).ToList();
        int index = inside ? siblings.Count : siblings.IndexOf(target) + (placement == Placement.After ? 1 : 0);
        var order = Slot(siblings, index);
        var batch = new Dictionary<Guid, Entry?>();
        if (source is TaskItem task)
        {
            var category = target is Category ? target.Id : target.Value.CategoryId!.Value;
            Relocate(batch, task, category, owner == category ? null : owner, order);
            if (inside && target.Collapsed)
                batch[target.Id] = target.Value with { Collapsed = false, Updated = DateTime.UtcNow };
        }
        else batch[source.Id] = source.Value with { Order = order, Updated = DateTime.UtcNow };
        Commit(batch);
        return true;
    }

    public IEnumerable<Category> Headings(TaskPage list) => Children(list.Id).Cast<Category>();

    public void IndentDraft(TaskItem task, int direction)
    {
        if (task != Draft) return;
        var value = task.Value;
        if (direction > 0)
        {
            var previous = Children(value.Owner).TakeWhile(x => x != task).LastOrDefault();
            if (previous == null) return;
            if (previous.Collapsed) Fold(previous);
            value = value with { ParentId = previous.Id, Order = End(previous.Id) };
        }
        else if (value.ParentId is Guid parent)
        {
            var owner = _items[parent];
            var siblings = Children(owner.Value.Owner).ToList();
            value = value with { ParentId = owner.Value.ParentId, Order = Slot(siblings, siblings.IndexOf(owner) + 1) };
        }
        Apply(new() { [task.Id] = value }, Settings.Current, false);
    }

    public bool Nudge(DocumentEntry row, int delta, bool indent = false)
    {
        if (indent && delta < 0)
            return row.Value.ParentId is Guid id && Move(row, _items[id], Placement.After);
        var siblings = Children(row.Value.Owner).Where(x => !x.Value.Inbox).ToList();
        int index = siblings.IndexOf(row) + (indent ? -1 : delta);
        return index >= 0 && index < siblings.Count && Move(row, siblings[index],
            indent ? Placement.Inside : delta < 0 ? Placement.Before : Placement.After);
    }

    public DocumentEntry Duplicate(DocumentEntry source)
    {
        var siblings = Children(source.Value.Owner).ToList();
        var order = Slot(siblings, siblings.IndexOf(source) + 1);
        var ids = new Dictionary<Guid, Guid>();
        var changes = new Dictionary<Guid, Entry?>();
        Guid? Remap(Guid? id) => id is Guid key && ids.TryGetValue(key, out var mapped) ? mapped : id;
        var now = DateTime.UtcNow;
        foreach (var node in Tree(source, false))
        {
            var row = node.Value;
            var id = ids[row.Id] = Guid.NewGuid();
            changes[id] = row with
            {
                Id = id,
                Reminder = null,
                Created = now,
                Updated = now,
                Order = node == source ? order : row.Order,
                Text = node is TaskPage ? row.Text + " (copy)" : row.Text,
                ListId = Remap(row.ListId),
                CategoryId = Remap(row.CategoryId),
                ParentId = Remap(row.ParentId)
            };
        }
        Commit(changes, source is TaskPage ? ids[source.Id] : null);
        return _items[ids[source.Id]];
    }

    public void Delete(DocumentEntry item, bool preserveTasks = false)
    {
        if (item.Value.Inbox || !Contains(item) || item.Value.Deleted != null) return;
        var now = DateTime.UtcNow;
        var changes = new Dictionary<Guid, Entry?>
        {
            [item.Id] = item.Value with { Deleted = now, Reminder = null, Updated = now }
        };
        var current = Settings.Current;
        if (item is Category && preserveTasks)
        {
            var inbox = Inbox;
            var order = End(inbox.Id);
            foreach (var task in Children(item.Id).Cast<TaskItem>())
            {
                Relocate(changes, task, inbox.Id, null, order);
                order += Step;
            }
        }
        else
        {
            foreach (var child in Tree(item, false).Skip(1))
                if (child.Value.Reminder != null)
                    changes[child.Id] = child.Value with { Reminder = null, Updated = now };
        }
        if (item.Id == current)
        {
            if (Lists.Count > 1) current = Lists.First(x => x != item).Id;
            else
            {
                var page = Entry.New(Kind.List, "To-do list", End(null));
                var inbox = Entry.New(Kind.Heading, "", 0, list: page.Id, inbox: true);
                changes[page.Id] = page;
                changes[inbox.Id] = inbox;
                current = page.Id;
            }
        }
        Commit(changes, current);
    }

    private bool Active(DocumentEntry item)
    {
        while (item.Value.Deleted == null)
        {
            if (item.Value.Owner is not Guid parent) return true;
            item = _items[parent];
        }
        return false;
    }

    public void Restore(DocumentEntry item)
    {
        if (item.Value.Deleted == null) return;
        var changes = new Dictionary<Guid, Entry?>();
        var entry = item.Value;
        if (entry.Owner is Guid owner && !Active(_items[owner]))
        {
            if (item is TaskItem task)
            {
                var category = CategoryOf(task);
                if (!Active(category)) category = Inbox;
                Relocate(changes, task, category.Id, null, End(category.Id));
                entry = changes[item.Id]!;
            }
            else if (item is Category) entry = entry with { ListId = Current.Id, Order = End(Current.Id) };
        }
        changes[item.Id] = entry with { Deleted = null, Updated = DateTime.UtcNow };
        Commit(changes);
    }

    public void Purge(DocumentEntry? selected)
    {
        var remove = new Dictionary<Guid, Entry?>();
        var children = _items.Values.ToLookup(x => x.Value.Owner);
        var stack = new Stack<DocumentEntry>(_items.Values.Where(x => x.Value.Deleted != null &&
            (selected == null || selected == x)));
        while (stack.TryPop(out var item))
        {
            if (!remove.TryAdd(item.Id, null)) continue;
            foreach (var child in children[item.Id]) stack.Push(child);
        }
        if (remove.Count == 0) return;
        _undo.Clear();
        _redo.Clear();
        Apply(remove, Settings.Current);
    }

    public IEnumerable<Result> Results(PanelMode mode, string query = "", bool all = false)
    {
        var candidates = mode switch
        {
            PanelMode.Trash => _items.Values.Where(x => x.Value.Deleted != null).OrderByDescending(x => x.Value.Deleted),
            PanelMode.Completed => _items.Values.Where(x => x.IsComplete && Active(x)).OrderByDescending(x => x.Value.Completed),
            _ => _items.Values.Where(x => !x.Value.Inbox && query.Length > 0 &&
                x.Text.Contains(query, StringComparison.OrdinalIgnoreCase) && (all || PageOf(x) == Current) && Active(x))
        };
        foreach (var item in candidates)
        {
            var context = item is TaskPage ? "List" : PageOf(item).Text;
            if (item is TaskItem task && !CategoryOf(task).Value.Inbox)
                context += "  /  " + CategoryOf(task).Text;
            if (mode == PanelMode.Completed)
                context += "  ·  " + item.Value.Completed!.Value.ToLocalTime().ToString("g");
            yield return new(item, context, query);
        }
    }

    public void Reveal(DocumentEntry item)
    {
        var expanded = new Dictionary<Guid, Entry?>();
        for (var child = item; child.Value.Owner is Guid owner; child = _items[owner])
        {
            var parent = _items[owner].Value;
            if (parent.Collapsed) expanded[owner] = parent with { Collapsed = false, Updated = DateTime.UtcNow };
        }
        var revealCompleted = item.IsComplete && !Settings.ShowCompleted;
        if (revealCompleted) Settings = Settings with { ShowCompleted = true };
        var page = PageOf(item).Id;
        var filterOnly = Settings.Current == page && expanded.Count == 0;
        Apply(expanded, page);
        if (revealCompleted && filterOnly) Refresh();
    }
}
