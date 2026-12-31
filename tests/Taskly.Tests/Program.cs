using System.Diagnostics;
using System.IO;
using Microsoft.Data.Sqlite;
using Taskly.Models;
using Taskly.Services;
using Taskly.ViewModels;
using static SampleData;

internal static partial class Program
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "TasklyTests", Guid.NewGuid().ToString("N"));
    private static int _passed;
    [STAThread]
    private static int Main(string[] args)
    {
        Directory.CreateDirectory(Root);
        Console.WriteLine("Isolated test directory " + Root);
        try
        {
            if (args.Length == 3 && args[0] == "--seed")
            {
                Seed(Guid.Parse(args[1]), int.Parse(args[2]));
                return 0;
            }
            if (args.Contains("--visual") || args.Contains("--scale")) Visual(args.Contains("--scale"));
            else
            {
                Core().GetAwaiter().GetResult();
                Reminders().GetAwaiter().GetResult();
                Failure().GetAwaiter().GetResult();
                Recovery().GetAwaiter().GetResult();
                foreach (var size in new[] { 100, 1000, 10000 }) Measure(size);
            }
            Console.WriteLine($"{_passed} checks passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void Assert(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
        _passed++;
    }

    private static async Task Core()
    {
        var store = new TaskStore(Path.Combine(Root, "core.db"));
        var queue = new SaveQueue(store);
        var vm = new DocumentViewModel(store.Load(), queue);
        var firstPage = vm.Current;
        vm.Delete(firstPage);
        Assert(vm.Lists.Count == 1 && vm.Current.Id != firstPage.Id && vm.Undo() && vm.Current.Id == firstPage.Id,
            "last list deletion and recovery");
        await queue.FlushAsync();
        vm = new DocumentViewModel(store.Load(), queue);
        firstPage = vm.Current;
        Assert(vm.Lists.Count == 1 && vm.Current.Text == "To-do list" && vm.Rows.Count == 3 &&
            !vm.Settings.Sidebar && vm.Settings.ShowCompleted, "one empty list, no samples, hidden sidebar");
        var initial = vm.Inbox;
        var blank = vm.BeginDraft(initial);
        vm.Finish(blank, "   ");
        Assert(!vm.Contains(blank) && vm.HistoryCount == 0, "empty drafts are discarded");
        const string unicode = "Hello — اردو متن\r\n안녕하세요 👋🏽 'SQL' %_";
        var item = Add<TaskItem>(vm, unicode, initial);
        await queue.FlushAsync();
        var loaded = store.Load();
        Assert(loaded.Entries.Single(x => x.Id == item.Id).Text == unicode, "reopen with English, Urdu, Korean, emoji and multiline");
        for (int i = 0; i < 300; i++) vm.Preview(item, "edit " + i);
        Assert(await queue.FlushAsync() && store.Load().Entries.Single(x => x.Id == item.Id).Text == "edit 299", "serialized rapid previews");
        vm.Finish(item, "edit 299", true, true);
        Assert(await queue.FlushAsync() && store.Load().Entries.Single(x => x.Id == item.Id).Text == unicode, "Escape restores persisted original");
        var temporary = vm.BeginDraft(initial);
        vm.Preview(temporary, "temporary");
        await queue.FlushAsync();
        vm.Finish(temporary, "", true, true);
        Assert(await queue.FlushAsync() && store.Load().Entries.All(x => x.Id != temporary.Id), "cancel auto-saved new task");
        var longText = string.Concat(Enumerable.Repeat(unicode, 1500));
        vm.Finish(item, longText);
        Assert(await queue.FlushAsync() && store.Load().Entries.Single(x => x.Id == item.Id).Text == longText, "long description round trip");
        vm.Finish(item, unicode);
        var child = Add<TaskItem>(vm, "Child", initial);
        var grandchild = Add<TaskItem>(vm, "Grandchild", initial);
        Assert(vm.Nudge(child, 1, true) && vm.Move(grandchild, child, Placement.Inside) && grandchild.Depth == 2, "multi-level indent");
        Assert(!vm.Move(item, grandchild, Placement.Inside) && !vm.Move(item, item, Placement.After), "cycle rejection");
        vm.Toggle(item);
        Assert(item.IsComplete && !child.IsComplete && item.Value.Completed?.Kind == DateTimeKind.Utc, "completion independent and UTC");
        vm.Fold(item);
        vm.Preferences(vm.Settings with { ShowCompleted = false });
        Assert(!vm.Rows.Contains(item) && vm.Rows.Contains(child), "unfinished descendants accessible");
        vm.Preferences(vm.Settings with { ShowCompleted = true });
        Assert(!vm.Rows.Contains(child), "collapsed tasks");
        vm.Fold(item);
        vm.Toggle(item);
        Assert(vm.Nudge(grandchild, -1, true) && grandchild.Value.ParentId == item.Id, "outdent preserves order");
        Assert(vm.Move(grandchild, child, Placement.Before) && vm.Rows.IndexOf(grandchild) < vm.Rows.IndexOf(child), "drag before sibling");
        Assert(vm.Undo() && vm.Rows.IndexOf(child) < vm.Rows.IndexOf(grandchild) && vm.Undo(true), "order undo and redo");
        var section = Add<Category>(vm, "Test heading");
        vm.Move(item, section, Placement.Inside);
        vm.Fold(section);
        vm.Fold(item);
        await queue.FlushAsync();
        Assert(store.Load().Entries.Count(x => x.Collapsed) == 2, "collapsed heading and parent survive reopen");
        vm.Fold(section);
        vm.Fold(item);
        Assert(new[] { item, child, grandchild }.All(x => vm.CategoryOf(x) == section), "move subtree between headings");
        var secondPage = vm.AddList("Personal");
        var target = vm.Inbox;
        Assert(vm.Move(item, secondPage, Placement.Inside) && vm.PageOf(child) == secondPage && vm.PageOf(grandchild) == secondPage, "cross-list drop");
        Assert(await queue.FlushAsync() && store.Load().Entries.Single(x => x.Id == child.Id).CategoryId == target.Id, "cross-list links persisted");
        var copy = (TaskPage)vm.Duplicate(secondPage);
        var copied = vm.Rows.OfType<TaskItem>().ToArray();
        Assert(copy.Id != secondPage.Id && copied.Length == 3 && copied[1].Value.ParentId == copied[0].Id &&
            copied[0].Id != item.Id && copied[1].Id != grandchild.Id, "list copy creates independent IDs and links");
        vm.Nudge(copy, -1);
        Assert(vm.Lists.IndexOf(copy) < vm.Lists.IndexOf(secondPage), "list order");
        var clone = vm.Duplicate(copied[0]);
        Assert(vm.Rows.OfType<TaskItem>().Count() == 6, "duplicate subtree");
        vm.Delete(clone);
        Assert(vm.Results(PanelMode.Trash).Single().Item == clone && vm.Rows.OfType<TaskItem>().Count() == 3, "soft-delete subtree");
        vm.Restore(clone);
        Assert(vm.Rows.OfType<TaskItem>().Count() == 6, "restore subtree");
        vm.Delete(copy);
        Assert(!vm.Lists.Contains(copy) && vm.Undo() && vm.Lists.Contains(copy), "list deletion undo");
        vm.Delete(copy);
        vm.Restore(copy);
        Assert(vm.Lists.Contains(copy), "restore list");
        vm.Switch(firstPage);
        var kept = Add<TaskItem>(vm, "Keep", section);
        vm.Delete(section, true);
        Assert(vm.CategoryOf(kept) == initial && vm.Rows.Contains(kept), "remove heading and keep tasks");
        vm.Undo();
        vm.Delete(section);
        Assert(!vm.Rows.Contains(kept), "trash entire heading");
        vm.Restore(section);
        Assert(vm.Rows.Contains(kept) && vm.CategoryOf(kept) == section, "restore heading");
        vm.Switch(secondPage);
        vm.Delete(child);
        vm.Delete(item);
        vm.Restore(child);
        Assert(child.Value.ParentId == null && vm.Rows.Contains(child), "restore without original parent");
        vm.Purge(item);
        Assert(!vm.Contains(item) && !vm.Contains(grandchild) && vm.Contains(child), "permanent removal scoped to subtree");
        vm.Delete(copy);
        vm.Purge(null);
        Assert(!vm.Results(PanelMode.Trash).Any(), "empty trash");
        vm.Finish(child, "Český 한국어");
        vm.Toggle(child);
        Assert(vm.Results(PanelMode.Completed).Single().Item == child && vm.Results(PanelMode.Search, "čESKÝ").Any() &&
            vm.Results(PanelMode.Search, "test HEADING", true).Any() && !vm.Results(PanelMode.Search, "test heading").Any() &&
            vm.Results(PanelMode.Search, "personal").Any(), "completion history and Unicode search scopes");
        vm.Preferences(vm.Settings with { Dark = true, Sidebar = true, Width = 851, Height = 634, Left = 12, Top = 280, Maximized = true, ShowCompleted = false });
        Assert(await queue.FlushAsync(), "pending shutdown flush");
        var restart = new DocumentViewModel(store.Load(), queue);
        Assert(restart.Settings == vm.Settings && restart.Current.Id == secondPage.Id, "theme, last list, visibility and placement persisted");
        Assert(restart[child.Id].Value.Completed == child.Value.Completed && restart[child.Id].Text == child.Text, "text and timestamp persisted");
        for (int i = 0; i < 100; i++) vm.Finish(child, "Revision " + i);
        Assert(vm.HistoryCount == 80, "bounded edit history");
        for (int i = 0; i < 50; i++) vm.Undo();
        await queue.FlushAsync();
        Assert(store.Load().Entries.Single(x => x.Id == child.Id).Text == "Revision 49", "50 undos agree with SQLite");
        for (int i = 0; i < 50; i++) vm.Undo(true);
        Assert(await queue.FlushAsync() && store.Load().Entries.Single(x => x.Id == child.Id).Text == "Revision 99", "50 redos agree with SQLite");
    }

    private static SqliteConnection Open(string file)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        db.Open();
        return db;
    }

    private static void Sql(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static async Task Failure()
    {
        var file = Path.Combine(Root, "migrate.db");
        var store = new TaskStore(file);
        var loaded = store.Load();
        var queue = new SaveQueue(store);
        var vm = new DocumentViewModel(loaded, queue);
        var item = Add<TaskItem>(vm, "v1 data", vm.Inbox);
        await queue.FlushAsync();
        using (var db = Open(file)) Sql(db, "ALTER TABLE tasks DROP COLUMN reminder; ALTER TABLE tasks DROP COLUMN collapsed; ALTER TABLE categories DROP COLUMN collapsed; PRAGMA user_version=1");
        Assert(store.Load().Entries.Any(x => x.Text == "v1 data" && !x.Collapsed), "migration retains v1 rows");
        var migrated = Directory.GetFiles(store.BackupDirectory, "Taskly-Migration-*.db").Single();
        Assert(TaskStore.ReadBackup(migrated).Entries.Any(x => x.Text == "v1 data"), "verified v1 backup precedes migration");
        using (var db = Open(file))
        {
            Sql(db, "BEGIN IMMEDIATE");
            vm.Finish(item, "pending");
            Assert(!await queue.FlushAsync() && queue.Error is SqliteException && item.Text == "pending", "locked writer retains memory and reports failure");
            vm.Finish(item, "latest");
            Sql(db, "ROLLBACK");
        }
        Assert(await queue.FlushAsync(true) && store.Load().Entries.Any(x => x.Text == "latest"), "retry saves latest change");
        var invalid = item.Value with { ParentId = Guid.NewGuid() };
        bool rejected = false;
        try { store.Save(new Dictionary<Guid, Entry?> { [item.Id] = invalid }, vm.Settings); }
        catch (SqliteException) { rejected = true; }
        Assert(rejected && store.Load().Entries.Single(x => x.Id == item.Id).ParentId == null, "foreign key rollback");
        using (var db = Open(file)) Sql(db, "PRAGMA user_version=999");
        try { store.Load(); throw new Exception("future database accepted"); }
        catch (InvalidDataException) { Assert(true, "reject future schema"); }
        var bad = Path.Combine(Root, "bad.db");
        File.WriteAllText(bad, "not a SQLite database");
        try { new TaskStore(bad).Load(); throw new Exception("invalid database accepted"); }
        catch (SqliteException) { Assert(File.ReadAllText(bad) == "not a SQLite database", "invalid file preserved"); }
    }

    private static void Seed(Guid id, int size)
    {
        string path = Path.Combine(Path.GetTempPath(), "TasklyChecks", id.ToString("N"), "Data", "taskly.db");
        if (File.Exists(path)) throw new IOException("Test profile already exists.");
        var store = new TaskStore(path);
        var data = store.Load();
        var inbox = data.Entries.Single(x => x.Inbox);
        var tasks = Enumerable.Range(0, size).Select(i => Entry.New(Kind.Task, $"Task {i} — Review quarterly update with the editorial team", i * 100000L, category: inbox.Id))
            .ToDictionary(x => x.Id, x => (Entry?)x);
        store.Save(tasks, data.Settings);
        store.Daily(DateTime.Now);
    }

    private static void Measure(int size)
    {
        var store = new TaskStore(Path.Combine(Root, $"scale-{size}.db"));
        var state = store.Load();
        var inbox = state.Entries.Single(x => x.Inbox);
        var tasks = Enumerable.Range(0, size).Select(i => Entry.New(Kind.Task, $"Review quarterly report {i} — update the draft", i * 1000, category: inbox.Id))
            .ToDictionary(x => x.Id, x => (Entry?)x);
        var sw = Stopwatch.StartNew();
        store.Save(tasks, state.Settings);
        long write = sw.ElapsedMilliseconds;
        sw.Restart();
        var queue = new SaveQueue(store);
        var doc = new DocumentViewModel(store.Load(), queue);
        long load = sw.ElapsedMilliseconds;
        sw.Restart();
        int found = doc.Results(PanelMode.Search, "quarterly").Count();
        long search = sw.ElapsedMilliseconds;
        sw.Restart();
        var task = (TaskItem)doc.Rows[1];
        doc.Toggle(task);
        queue.FlushAsync().GetAwaiter().GetResult();
        var edit = sw.ElapsedMilliseconds;
        Assert(found == size && doc.Rows.Count == size + 3 && queue.Error == null, $"{size:N0} rows | insert {write} ms | reopen + project {load} ms | search {search} ms | toggle + flush {edit} ms");
    }
}
