using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Taskly.Models;

namespace Taskly.Services;

public sealed partial class TaskStore
{
    public string FileName => Path.GetFullPath(path);
    public string Root
    {
        get
        {
            var directory = new DirectoryInfo(Path.GetDirectoryName(FileName)!);
            return directory.Name == "Data" ? directory.Parent!.FullName : directory.FullName;
        }
    }
    public string BackupDirectory => Path.Combine(Root, "Backups");
    private string Pending => FileName + ".changed";
    private DateOnly? _checked;
    private void Changed()
    {
        try
        {
            if (!File.Exists(Pending)) using (File.Create(Pending)) { }
        }
        catch (Exception e) { ErrorLog.Write(Root, "backup marker", e); }
    }

    // Called only by the serialized writer, on activity or when reopening with pending changes.
    internal bool Daily(DateTime now, bool changed = false)
    {
        var today = DateOnly.FromDateTime(now);
        if (_checked == today || (!changed && !File.Exists(Pending))) return false;
        if (Directory.Exists(BackupDirectory) &&
            Directory.EnumerateFiles(BackupDirectory, $"Taskly-Daily-{now:yyyy-MM-dd}-*.db").Any())
        {
            _checked = today;
            return false;
        }
        Backup("Daily", now);
        _checked = today;
        File.Delete(Pending);
        foreach (var old in Directory.EnumerateFiles(BackupDirectory, "Taskly-Daily-*.db")
            .Where(x => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(x),
                @"^Taskly-Daily-\d{4}-\d{2}-\d{2}-\d{6}-\d{7}\.db$"))
            .OrderDescending(StringComparer.Ordinal).Skip(7))
            File.Delete(old);
        return true;
    }

    internal string Backup(string reason = "Backup", DateTime? timestamp = null)
    {
        Directory.CreateDirectory(BackupDirectory);
        var stamp = (timestamp ?? DateTime.Now).ToString("yyyy-MM-dd-HHmmss-fffffff", System.Globalization.CultureInfo.InvariantCulture);
        var target = Path.Combine(BackupDirectory, $"Taskly-{reason}-{stamp}.db");
        var staging = target + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            using (var source = Open(readOnly: true))
            using (var copy = new TaskStore(staging).Open(true))
                source.BackupDatabase(copy);
            ReadBackup(staging);
            File.Move(staging, target);
            return target;
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }

    internal static Workspace ReadBackup(string file)
    {
        using var db = new TaskStore(file).Open(readOnly: true);
        using var tx = db.BeginTransaction(deferred: true);
        using var integrity = Command(tx, "PRAGMA integrity_check");
        if (!Equals(integrity.ExecuteScalar(), "ok")) throw new InvalidDataException("Damaged backup.");
        using var version = Command(tx, "PRAGMA user_version");
        var number = Convert.ToInt32(version.ExecuteScalar());
        if (number is < 1 or > SchemaVersion) throw new InvalidDataException("Incompatible backup version.");
        return Read(tx, number);
    }

    internal Workspace Snapshot()
    {
        using var db = Open(readOnly: true);
        using var tx = db.BeginTransaction(deferred: true);
        return Read(tx, SchemaVersion);
    }

    private sealed record Package(int FormatVersion, int SchemaVersion, Workspace Data);
    private static readonly JsonSerializerOptions Format = new()
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter<Kind>(allowIntegerValues: false) }
    };

    internal void Export(string destination, Guid? page = null)
    {
        if (!Path.GetExtension(destination).Equals(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a JSON file.");
        var snapshot = Snapshot();
        if (page is Guid id)
        {
            var sections = snapshot.Entries.Where(e => e.ListId == id).Select(e => e.Id).ToHashSet();
            var rows = snapshot.Entries.Where(e => e.Id == id || e.ListId == id ||
                (e.CategoryId is Guid category && sections.Contains(category))).ToArray();
            snapshot = new(rows, snapshot.Settings with { Current = id });
            Validate(rows, snapshot.Settings);
        }
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new Package(1, SchemaVersion, snapshot), Format);
                stream.Flush(true);
            }
            File.Move(temp, destination, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static Workspace ReadJson(string file)
    {
        using var stream = File.OpenRead(file);
        var package = JsonSerializer.Deserialize<Package>(stream, Format);
        if (package is not { FormatVersion: 1, SchemaVersion: >= 2 and <= SchemaVersion, Data: not null })
            throw new InvalidDataException("Unsupported export.");
        Validate(package.Data.Entries, package.Data.Settings);
        return package.Data;
    }

    // Replace only validated records inside a transaction. Never install third-party SQL or database files.
    internal Workspace Import(Workspace incoming, bool replace = false, bool restore = false)
    {
        Validate(incoming.Entries, incoming.Settings);
        if (replace) Backup(restore ? "BeforeRestore" : "BeforeImport");
        using var db = Open();
        using var tx = db.BeginTransaction();
        var settings = incoming.Settings;
        IEnumerable<Entry> values = incoming.Entries;
        if (replace)
        {
            using var clear = Command(tx, "DELETE FROM tasks; DELETE FROM categories; DELETE FROM lists;");
            clear.ExecuteNonQuery();
        }
        else
        {
            var original = Read(tx, SchemaVersion);
            var ids = values.ToDictionary(x => x.Id, _ => Guid.NewGuid());
            Guid? Map(Guid? key) => key is Guid value ? ids[value] : null;
            var order = original.Entries.Where(x => x.Kind == Kind.List).Max(x => x.Order);
            var orders = values.Where(x => x.Kind == Kind.List).OrderBy(x => x.Order)
                .ToDictionary(x => x.Id, _ => checked(order += 1L << 30));
            values = values.Select(x => x with
            {
                Id = ids[x.Id],
                ListId = Map(x.ListId),
                CategoryId = Map(x.CategoryId),
                ParentId = Map(x.ParentId),
                Order = orders.GetValueOrDefault(x.Id, x.Order)
            });
            settings = original.Settings with { Current = ids[incoming.Settings.Current] };
        }
        Apply(tx, values.Select(x => new KeyValuePair<Guid, Entry?>(x.Id, x)), settings);
        var result = Read(tx, SchemaVersion);
        tx.Commit();
        Changed();
        return result;
    }

    private static void Validate(IReadOnlyList<Entry> rows, Preferences settings)
    {
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Invalid Taskly data or relationships.");
        }
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(settings);
        Require(double.IsFinite(settings.Width) && double.IsFinite(settings.Height) &&
            settings.Width > 0 && settings.Height > 0 && double.IsFinite(settings.Left ?? 0) && double.IsFinite(settings.Top ?? 0));
        var map = new Dictionary<Guid, Entry>(rows.Count);
        var inboxes = new HashSet<Guid>();
        foreach (var row in rows)
        {
            ArgumentNullException.ThrowIfNull(row);
            Require(row.Id != Guid.Empty && map.TryAdd(row.Id, row) && row.Text != null &&
                (row.Inbox || !string.IsNullOrWhiteSpace(row.Text)) &&
                row.Created.Kind == DateTimeKind.Utc && row.Updated.Kind == DateTimeKind.Utc &&
                (row.Completed == null || row.Completed.Value.Kind == DateTimeKind.Utc) &&
                (row.Deleted == null || row.Deleted.Value.Kind == DateTimeKind.Utc) &&
                row.Order is > long.MinValue / 2 and < long.MaxValue / 2);
            if (row.Reminder != null)
                Require(row.Kind == Kind.Task && row.Completed == null && row.Deleted == null && row.Reminder.Valid);
            if (row.Inbox) Require(row.Kind == Kind.Heading && row.ListId.HasValue && row.Deleted == null &&
                !row.Collapsed && inboxes.Add(row.ListId.Value));
        }
        Require(map.GetValueOrDefault(settings.Current) is { Kind: Kind.List, Deleted: null });
        // A three-state walk validates the entire forest without a per-row HashSet or recursion.
        var verified = new HashSet<Guid>();
        var chain = new HashSet<Guid>();
        foreach (var row in rows)
        {
            switch (row.Kind)
            {
                case Kind.List:
                    Require(inboxes.Contains(row.Id) && row.Owner == null && row.Completed == null);
                    break;
                case Kind.Heading:
                    Require(row.ListId is Guid list && map.GetValueOrDefault(list)?.Kind == Kind.List &&
                        row.CategoryId == null && row.ParentId == null && row.Completed == null);
                    break;
                case Kind.Task:
                    Require(row.ListId == null && row.CategoryId is Guid section &&
                        map.GetValueOrDefault(section)?.Kind == Kind.Heading);
                    if (row.ParentId is not Guid) break;
                    chain.Clear();
                    for (var node = row; node.ParentId is Guid parent && !verified.Contains(node.Id);)
                    {
                        Require(chain.Add(node.Id) && map.GetValueOrDefault(parent) is { Kind: Kind.Task } p &&
                            p.CategoryId == node.CategoryId);
                        node = map[parent];
                    }
                    verified.UnionWith(chain);
                    break;
                default: throw new InvalidDataException("Unknown record type.");
            }
        }
    }
}
