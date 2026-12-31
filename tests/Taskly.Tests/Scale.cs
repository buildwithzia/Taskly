using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Taskly;
using Taskly.Models;
using Taskly.Services;
using Taskly.ViewModels;

internal static partial class Program
{
    private static double Time(Action action)
    {
        long start = Stopwatch.GetTimestamp();
        action();
        return Math.Round(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 2);
    }

    private static async Task Scale(TaskStore store, int size)
    {
        var initial = store.Load();
        var category = initial.Entries.Single(x => x.Inbox);
        var target = Entry.New(Kind.Heading, "Archive", 1L << 30, list: initial.Settings.Current);
        var root = Entry.New(Kind.Task, "Move this group", 1, category: category.Id);
        var batch = Enumerable.Range(2, size - 1).Select(i => Entry.New(Kind.Task,
            $"Task {i} — review the quarterly report for the project team", i * 10000L, category: category.Id,
            parent: i <= 100 ? root.Id : null)).Append(root).Append(target).ToDictionary(x => x.Id, x => (Entry?)x);
        store.Save(batch, initial.Settings);
        store.Daily(DateTime.Now);
        batch.Clear();
        var session = Stopwatch.StartNew();
        saves = new SaveQueue(store);
        Workspace state = null!;
        double read = Time(() => state = store.Load());
        double projection = Time(() => document = new DocumentViewModel(state, saves));
        state = null!;
        var original = document.Current;
        window = new MainWindow(document, saves);
        window.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var interactive = session.ElapsedMilliseconds;
        var last = document.Rows.OfType<TaskItem>().Last();
        var starting = Visuals<TextBox>(window.Document).Count();
        var scroll = Stopwatch.StartNew();
        window.Document.ScrollIntoView(last);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var scrollMs = scroll.ElapsedMilliseconds;
        Assert(Editor(last).Text == last.Text && starting < 100, $"reached row {size} with {starting} initial editors");
        int hits = 0;
        var search = Time(() => hits = document.Results(PanelMode.Search, "review").Count());
        var other = document.AddList("Notes");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var switchTime = Stopwatch.StartNew();
        document.Switch(original);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var switchMs = switchTime.ElapsedMilliseconds;
        await saves.FlushAsync();
        async Task<double> Saved(Action action)
        {
            var sw = Stopwatch.StartNew();
            action();
            if (!await saves.FlushAsync()) throw saves.Error!;
            return Math.Round(sw.Elapsed.TotalMilliseconds, 2);
        }
        var add = await Saved(() => SampleData.Add<TaskItem>(document, "new", document.Inbox));
        var check = await Saved(() => document.Toggle(last));
        var move = await Saved(() => document.Move(document[root.Id], document[target.Id], Placement.Inside));
        var backup = Time(() => store.Backup());
        var export = Time(() => store.Export(Path.Combine(store.Root, "all.json")));
        var process = Process.GetCurrentProcess();
        string Memory()
        {
            process.Refresh();
            return $"{process.WorkingSet64 / 1048576.0:F1}/{process.PrivateMemorySize64 / 1048576.0:F1}/{GC.GetTotalMemory(false) / 1048576.0:F1}";
        }
        Assert(hits == size - 1 && store.Snapshot().Entries.Count(x => x.CategoryId == target.Id) == 100, "search and 100-task subtree persisted");
        Console.WriteLine($"SIZE {size} read={read} projection={projection} layoutReady={interactive} jump={scrollMs} switch={switchMs} search={search} create={add} toggle={check} move100={move} backup={backup} export={export} WS/private/managed={Memory()}");
        if (size == 1000)
        {
            var app = (App)Application.Current;
            for (int i = 1; i <= 80; i++)
            {
                document.Switch(other);
                document.Switch(original);
                document.Finish(last, "Changed " + i);
                var added = SampleData.Add<TaskItem>(document, "temporary", document.Inbox);
                document.Delete(added);
                document.Undo();
                document.Undo(true);
                _ = document.Results(PanelMode.Search, "review").ToList();
                app.Theme(i % 2 == 1);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (i % 20 == 0) Console.WriteLine($"STRESS {i} WS/private/managed={Memory()}");
            }
            Assert(await saves.FlushAsync() && document.HistoryCount == 80, "80 cycles with bounded history");
        }
        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(20));
        process.Dispose();
    }
}
