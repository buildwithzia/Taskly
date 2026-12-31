using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Taskly.Models;
using Taskly.Services;
using Taskly.ViewModels;
using static SampleData;

internal static partial class Program
{
    private static bool Same(Workspace a, Workspace b) => a.Settings == b.Settings &&
        a.Entries.OrderBy(x => x.Id).SequenceEqual(b.Entries.OrderBy(x => x.Id));

    private static async Task Recovery()
    {
        var site = Path.Combine(Root, "recovery");
        var file = Path.Combine(site, "Data", "taskly.db");
        var store = new TaskStore(file);
        var queue = new SaveQueue(store);
        var vm = new DocumentViewModel(store.Load(), queue);
        var heading = Add<Category>(vm, "한국어");
        var task = Add<TaskItem>(vm, "English 🪴\r\nاردو متن", heading);
        var child = Add<TaskItem>(vm, "nested", heading);
        vm.Move(child, task, Placement.Inside);
        vm.Toggle(child);
        vm.Fold(task);
        var copy = (TaskPage)vm.Duplicate(vm.Current);
        vm.Delete(copy);
        vm.Preferences(vm.Settings with { Dark = true, Sidebar = true });
        Assert(await queue.FlushAsync(), "recovery fixture saved");
        var original = store.Snapshot();
        string json = Path.Combine(site, "data.json");
        string subset = Path.Combine(site, "single.json");
        store.Export(json);
        store.Export(subset, vm.Current.Id);
        Assert(Same(original, TaskStore.ReadJson(json)), "full JSON timestamps, Trash, Unicode, folds and settings");
        var single = TaskStore.ReadJson(subset);
        Assert(single.Entries.Count(x => x.Kind == Kind.List) == 1 &&
            single.Entries.Any(x => x.ParentId == task.Id), "single-list export preserves subtree");
        var manual = store.Backup();
        Assert(Same(original, TaskStore.ReadBackup(manual)), "verified manual snapshot");
        var appended = store.Import(single);
        Assert(appended.Entries.Count == original.Entries.Count + single.Entries.Count &&
            appended.Settings.Current != original.Settings.Current &&
            appended.Entries.Select(x => x.Id).Distinct().Count() == appended.Entries.Count, "append remaps IDs");
        var replacement = store.Import(TaskStore.ReadJson(json), true);
        Assert(Same(original, replacement) && Same(appended, TaskStore.ReadBackup(
            Directory.GetFiles(store.BackupDirectory, "Taskly-BeforeImport-*.db").Single())), "replacement keeps verified pre-import state");
        var restored = store.Import(TaskStore.ReadBackup(manual), true, true);
        Assert(Same(original, restored) && Directory.GetFiles(store.BackupDirectory, "Taskly-BeforeRestore-*.db").Length == 1,
            "manual restore with safety copy");
        using (var db = Open(file)) Sql(db, "CREATE TRIGGER fail_insert BEFORE INSERT ON tasks BEGIN SELECT RAISE(ABORT,'simulated'); END;");
        foreach (var restore in new[] { false, true })
        {
            bool failed = false;
            try { store.Import(single, true, restore); } catch (SqliteException) { failed = true; }
            Assert(failed && Same(original, store.Snapshot()), restore ? "restore transaction rollback" : "import transaction rollback");
        }
        using (var db = Open(file)) Sql(db, "DROP TRIGGER fail_insert");
        var bad = Path.Combine(site, "invalid.json");
        var text = File.ReadAllText(json);
        var node = JsonNode.Parse(text)!;
        var invalid = new List<string>{"{", "null",text.Replace("\"FormatVersion\":1","\"FormatVersion\":7"),
            text.Replace("\"SchemaVersion\":3","\"SchemaVersion\":99"),
            text.Replace("\"FormatVersion\":1","\"FormatVersion\":1,\"FormatVersion\":1")};
        var rows = node["Data"]!["Entries"]!.AsArray();
        var childNode = rows.First(x => x!["Id"]!.ToString() == child.Id.ToString())!;
        foreach (var parent in new[] { child.Id, Guid.NewGuid(), heading.Id })
        {
            childNode["ParentId"] = parent.ToString();
            invalid.Add(node.ToJsonString());
        }
        childNode["ParentId"] = task.Id.ToString();
        childNode["Id"] = task.Id.ToString();
        invalid.Add(node.ToJsonString());
        foreach (var input in invalid)
        {
            File.WriteAllText(bad, input);
            bool rejected = false;
            try { TaskStore.ReadJson(bad); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException) { rejected = true; }
            Assert(rejected, "reject malformed, incompatible or inconsistent JSON");
        }
        Assert(Same(original, store.Snapshot()), "invalid data leaves original unchanged");
        try { TaskStore.ReadBackup(bad); throw new InvalidOperationException("Bad backup accepted"); }
        catch (SqliteException) { Assert(true, "reject corrupt backup"); }

        var day = DateTime.Now.Date.AddDays(1);
        for (int i = 0; i < 9; i++)
        {
            Assert(store.Daily(day.AddDays(i), true) && !store.Daily(day.AddDays(i), true), "only one automatic snapshot on changed day");
        }
        Assert(!store.Daily(day.AddDays(10)) && File.Exists(manual) &&
            Directory.GetFiles(store.BackupDirectory, "Taskly-Daily-*.db").Length == 7, "skip unchanged day, retain seven daily and preserve manual");
        var protectedFile = Path.Combine(site, "blocked");
        File.WriteAllText(protectedFile, "existing");
        try { new TaskStore(Path.Combine(protectedFile, "data.db")).Load(); throw new InvalidOperationException(); }
        catch (IOException) { Assert(File.ReadAllText(protectedFile) == "existing", "blocked directory preserves file"); }
        var log = Path.Combine(site, "Logs", "Taskly.log");
        ErrorLog.Write(site, "test", new Exception(task.Text));
        File.WriteAllText(log, new string('x', 132000));
        ErrorLog.Write(site, "test", new Exception(task.Text));
        Assert(File.Exists(log + ".1") && !File.ReadAllText(log).Contains("English"), "bounded log excludes exception message");
        var key = Guid.NewGuid().ToString("N");
        using var primary = new LocalSession(key);
        using var secondary = new LocalSession(key);
        Assert(primary.IsPrimary && !secondary.IsPrimary, "single instance election");
    }
}
