using System.IO;
using Taskly.Models;
using Taskly.Services;
using Taskly.ViewModels;
using static SampleData;

internal static partial class Program
{
    private static async Task Reminders()
    {
        var site = Path.Combine(Root, "reminders");
        var store = new TaskStore(Path.Combine(site, "Data", "taskly.db"));
        var saves = new SaveQueue(store);
        var vm = new DocumentViewModel(store.Load(), saves);
        var parent = Add<TaskItem>(vm, "Check mail", vm.Inbox);
        var task = Add<TaskItem>(vm, "Reply", vm.Inbox);
        vm.Move(task, parent, Placement.Inside);
        await saves.FlushAsync();
        using (var db = Open(store.FileName))
            Sql(db, "ALTER TABLE tasks DROP COLUMN reminder; UPDATE settings SET preferences=json_remove(preferences,'$.Notifications','$.Sound','$.Background','$.StartMinimized'); PRAGMA user_version=2");
        var blocked = new TaskStore(Path.Combine(Root, "blocked-upgrade", "Data", "taskly.db"));
        Directory.CreateDirectory(Path.GetDirectoryName(blocked.FileName)!);
        File.Copy(store.FileName, blocked.FileName);
        File.WriteAllText(blocked.BackupDirectory, "prevent snapshot");
        var bytes = File.ReadAllBytes(blocked.FileName);
        bool stopped = false;
        try { blocked.Load(); }
        catch (IOException) { stopped = true; }
        Assert(stopped && bytes.SequenceEqual(File.ReadAllBytes(blocked.FileName)), "failed snapshot preserves original schema 2 database");

        vm = new DocumentViewModel(store.Load(), saves);
        Assert(vm.Settings is { Notifications: true, Sound: true, Background: false, StartMinimized: false } &&
            vm[task.Id].Value.ParentId == parent.Id && vm.NextDue == null, "schema 2 upgrade and preference defaults");
        var backup = Directory.GetFiles(store.BackupDirectory, "Taskly-Migration-*.db").Single();
        Assert(TaskStore.ReadBackup(backup).Entries.Any(x => x.Id == task.Id), "version 2 migration snapshot");
        var export = Path.Combine(site, "legacy.json");
        store.Export(export);
        File.WriteAllText(export, File.ReadAllText(export).Replace("\"SchemaVersion\":3", "\"SchemaVersion\":2")
            .Replace(",\"Reminder\":null", "").Replace(",\"Notifications\":true,\"Sound\":true,\"Background\":false,\"StartMinimized\":false", ""));
        Assert(TaskStore.ReadJson(export).Settings.Notifications, "schema 2 JSON compatibility");
        task = (TaskItem)vm[task.Id];
        var now = new DateTime(2026, 12, 10, 10, 30, 0, DateTimeKind.Utc);
        vm.Preferences(vm.Settings with { Notifications = false, Background = true, Sound = false, StartMinimized = true });
        vm.SetReminder(task, new(now.AddDays(-16), Frequency.Weekly));
        await saves.FlushAsync();
        vm = new DocumentViewModel(store.Load(), saves);
        task = (TaskItem)vm[task.Id];
        parent = (TaskItem)vm[parent.Id];
        Assert(task.Scheduled && vm.Settings is { Background: true, StartMinimized: true, Sound: false } &&
            vm.TakeDue(now).Count == 0, "restart, paused reminders and preference persistence");
        vm.Preferences(vm.Settings with { Notifications = true });
        vm.Finish(task, "Reply today");
        var ticket = vm.TakeDue(now).Single().Ticket;
        Assert(vm.NextDue == now.AddDays(5) && vm.TakeDue(now).Count == 0, "missed weeks coalesce without drift");
        vm.Undo();
        Assert(vm.NextDue == now.AddDays(5) && task.Text == "Reply", "undo text does not replay a reminder");
        foreach (var minutes in new[] { 5, 10, 30 })
        {
            Assert(vm.RespondToReminder(task.Id, ticket, minutes, now) && !vm.RespondToReminder(task.Id, ticket, 0, now)
                && vm.NextDue == now.AddMinutes(minutes), $"snooze {minutes} and ignore stale activation");
            await saves.FlushAsync();
            vm = new DocumentViewModel(store.Load(), saves);
            task = (TaskItem)vm[task.Id];
            now = now.AddMinutes(minutes);
            ticket = vm.TakeDue(now).Single().Ticket;
            Assert(vm.NextDue == new DateTime(2026, 12, 15, 10, 30, 0, DateTimeKind.Utc), "snooze preserves weekly time");
        }
        Assert(vm.RespondToReminder(task.Id, ticket, 0, now) && task.IsComplete && vm.NextDue == null, "Mark as Done cancels recurrence");
        vm.Toggle(task);
        vm.SetReminder(task, new(now, Frequency.Once));
        ticket = vm.TakeDue(now).Single().Ticket;
        await saves.FlushAsync();
        vm = new DocumentViewModel(store.Load(), saves);
        task = (TaskItem)vm[task.Id];
        parent = (TaskItem)vm[parent.Id];
        Assert(!task.Scheduled && vm.TakeDue(now.AddDays(1)).Count == 0 &&
            vm.RespondToReminder(task.Id, ticket, 5, now), "once stays consumed, toast remains actionable after restart");
        vm.SetReminder(task, new(now, Frequency.Daily));
        vm.TakeDue(now);
        Assert(vm.NextDue == now.AddDays(1), "daily advances");
        Assert(vm.TakeDue(now.AddDays(1).AddSeconds(-1)).Count == 0, "future alarms stay pending");
        var invalid = task.Value with { Reminder = new(DateTime.Now, Frequency.Once) };
        var invalidData = new Workspace([vm.Current.Value, vm.Inbox.Value, parent.Value, invalid], vm.Settings);
        bool rejected = false;
        try { store.Import(invalidData); }
        catch (InvalidDataException) { rejected = true; }
        Assert(rejected, "reject invalid local timestamps in reminder imports");
        Assert(!((TaskItem)vm.Duplicate(task)).Scheduled, "copy does not duplicate a schedule");
        await saves.FlushAsync();
        var snapshot = TaskStore.ReadBackup(store.Backup());
        store.Export(export);
        Assert(Same(snapshot, TaskStore.ReadJson(export)) && snapshot.Entries.Single(x => x.Id == task.Id).Reminder == task.Value.Reminder,
            "reminders survive SQLite backups and JSON");
        vm.Delete(parent);
        Assert(vm.NextDue == null && task.Value.Reminder == null, "deleting parent cancels children");
        vm.Undo();
        Assert(task.Scheduled, "undo deletion restores schedule");
        vm.Toggle(task);
        Assert(vm.NextDue == null, "checkbox cancels reminder");
        await saves.FlushAsync();
        Assert(store.Load().Entries.Single(x => x.Id == task.Id).Reminder == null, "cancellation persisted");
    }
}
