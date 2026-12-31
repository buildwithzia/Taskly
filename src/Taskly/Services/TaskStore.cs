using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Taskly.Models;

namespace Taskly.Services;

public sealed partial class TaskStore(string path)
{
    public const int SchemaVersion = 3;
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Taskly", "Data", "taskly.db");

    private SqliteConnection Open(bool create = false, bool readOnly = false)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            Pooling = false,
            DefaultTimeout = 1,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite
        }.ToString());
        try { db.Open(); return db; }
        catch { db.Dispose(); throw; }
    }

    private static SqliteCommand Command(SqliteTransaction tx, string sql)
    {
        var cmd = tx.Connection!.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        return cmd;
    }

    private const string Schema = """
        CREATE TABLE lists (
            id TEXT PRIMARY KEY, title TEXT NOT NULL, sort_order INTEGER NOT NULL,
            created_utc TEXT NOT NULL, updated_utc TEXT NOT NULL, deleted_utc TEXT);
        CREATE TABLE categories (
            id TEXT PRIMARY KEY, title TEXT NOT NULL, sort_order INTEGER NOT NULL,
            created_utc TEXT NOT NULL, updated_utc TEXT NOT NULL, deleted_utc TEXT,
            list_id TEXT NOT NULL REFERENCES lists(id) DEFERRABLE INITIALLY DEFERRED,
            inbox INTEGER NOT NULL CHECK(inbox IN (0,1)));
        CREATE TABLE tasks (
            id TEXT PRIMARY KEY, text TEXT NOT NULL, sort_order INTEGER NOT NULL,
            created_utc TEXT NOT NULL, updated_utc TEXT NOT NULL, deleted_utc TEXT,
            category_id TEXT NOT NULL REFERENCES categories(id) DEFERRABLE INITIALLY DEFERRED,
            parent_id TEXT, completed_utc TEXT,
            is_complete INTEGER GENERATED ALWAYS AS (completed_utc IS NOT NULL) VIRTUAL,
            UNIQUE(id,category_id), CHECK(parent_id IS NOT id),
            FOREIGN KEY(parent_id,category_id) REFERENCES tasks(id,category_id) DEFERRABLE INITIALLY DEFERRED);
        CREATE TABLE settings (id INTEGER PRIMARY KEY CHECK(id=1), preferences TEXT NOT NULL);
        CREATE UNIQUE INDEX inbox_per_list ON categories(list_id) WHERE inbox=1;
        CREATE INDEX list_order ON lists(deleted_utc,sort_order);
        CREATE INDEX category_order ON categories(list_id,deleted_utc,sort_order);
        CREATE INDEX task_order ON tasks(category_id,parent_id,deleted_utc,sort_order);
        CREATE INDEX completed_history ON tasks(completed_utc) WHERE completed_utc IS NOT NULL;
        PRAGMA user_version=1;
        """;

    public Workspace Load()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var db = Open(true);
        using (var probe = db.CreateCommand())
        {
            probe.CommandText = "PRAGMA user_version";
            var previous = Convert.ToInt32(probe.ExecuteScalar());
            if (previous is > 0 and < SchemaVersion) Backup("Migration");
        }
        using var tx = db.BeginTransaction();
        using var versionQuery = Command(tx, "PRAGMA user_version");
        var version = Convert.ToInt32(versionQuery.ExecuteScalar());
        if (version > SchemaVersion || version < 0)
            throw new InvalidDataException($"Unsupported Taskly schema version {version}.");
        if (version == 0)
        {
            using var check = Command(tx, "SELECT count(*) FROM sqlite_master WHERE name NOT LIKE 'sqlite_%'");
            if (Convert.ToInt32(check.ExecuteScalar()) != 0)
                throw new InvalidDataException("Unrecognized database. Existing tables were left intact.");
            using var schema = Command(tx, Schema);
            schema.ExecuteNonQuery();
        }
        if (version < 2)
        {
            using var migration = Command(tx, """
                ALTER TABLE categories ADD COLUMN collapsed INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE tasks ADD COLUMN collapsed INTEGER NOT NULL DEFAULT 0;
                PRAGMA user_version=2;
                """);
            migration.ExecuteNonQuery();
        }
        if (version < 3)
        {
            using var migration = Command(tx, """
                ALTER TABLE tasks ADD COLUMN reminder TEXT;
                PRAGMA user_version=3;
                """);
            migration.ExecuteNonQuery();
        }
        if (version == 0)
        {
            var page = Entry.New(Kind.List, "To-do list", 0);
            var inbox = Entry.New(Kind.Heading, "", 0, list: page.Id, inbox: true);
            Apply(tx, [new(page.Id, page), new(inbox.Id, inbox)], new(page.Id));
        }
        var result = Read(tx, SchemaVersion);
        tx.Commit();
        return result;
    }

    private static Workspace Read(SqliteTransaction tx, int version)
    {
        using var settings = Command(tx, "SELECT preferences FROM settings WHERE id=1");
        var preferences = JsonSerializer.Deserialize<Preferences>((string?)settings.ExecuteScalar() ?? "null")
            ?? throw new InvalidDataException("Missing Taskly preferences.");
        using var foreign = Command(tx, "PRAGMA foreign_key_check");
        if (foreign.ExecuteScalar() != null) throw new InvalidDataException("Broken links in Taskly data.");

        var reminder = version < 3 ? "NULL" : "reminder";
        var fold = version == 1 ? "0" : "collapsed";
        using var query = Command(tx, $"""
            SELECT 0,id,title,sort_order,created_utc,updated_utc,deleted_utc,NULL,NULL,NULL,0,0,NULL,NULL FROM lists
            UNION ALL
            SELECT 1,id,title,sort_order,created_utc,updated_utc,deleted_utc,list_id,NULL,NULL,inbox,{fold},NULL,NULL FROM categories
            UNION ALL
            SELECT 2,id,text,sort_order,created_utc,updated_utc,deleted_utc,NULL,category_id,parent_id,0,{fold},completed_utc,{reminder} FROM tasks
            """);
        var entries = new List<Entry>();
        using (var r = query.ExecuteReader())
        {
            Guid? Id(int i) => r.IsDBNull(i) ? null : r.GetGuid(i);
            DateTime? Time(int i) => r.IsDBNull(i) ? null : DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc);
            while (r.Read())
                entries.Add(new(r.GetGuid(1), (Kind)r.GetInt32(0), r.GetString(2), r.GetInt64(3),
                    Time(4)!.Value, Time(5)!.Value, Id(7), Id(8), Id(9), r.GetBoolean(10), r.GetBoolean(11),
                    Time(12), Time(6), r.IsDBNull(13) ? null :
                        JsonSerializer.Deserialize<Reminder>(r.GetString(13)) ?? throw new InvalidDataException("Invalid reminder.")));
        }
        Validate(entries, preferences);
        return new(entries, preferences);
    }

    public void Save(IReadOnlyDictionary<Guid, Entry?> changes, Preferences settings)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var check = Command(tx, "PRAGMA user_version");
        if (Convert.ToInt32(check.ExecuteScalar()) != SchemaVersion)
            throw new InvalidDataException("The database version has changed.");
        Apply(tx, changes, settings);
        tx.Commit();
        if (changes.Count != 0) Changed();
    }

    private static void Apply(SqliteTransaction tx, IEnumerable<KeyValuePair<Guid, Entry?>> changes, Preferences preferences)
    {
        // Column and table names are exclusively local constants.
        var statements = new Dictionary<Kind, SqliteCommand>();
        using var remove = Command(tx, "DELETE FROM tasks WHERE id=$id; DELETE FROM categories WHERE id=$id; DELETE FROM lists WHERE id=$id;");
        remove.Parameters.Add("$id", SqliteType.Text);
        try
        {
            foreach (var (id, row) in changes)
            {
                if (row == null)
                {
                    remove.Parameters[0].Value = id;
                    remove.ExecuteNonQuery();
                    continue;
                }
                if (!statements.TryGetValue(row.Kind, out var cmd))
                {
                    var (table, title, extra) = row.Kind switch
                    {
                        Kind.List => ("lists", "title", ""),
                        Kind.Heading => ("categories", "title", ",list_id,inbox,collapsed"),
                        _ => ("tasks", "text", ",category_id,parent_id,completed_utc,collapsed,reminder")
                    };
                    var columns = $"id,{title},sort_order,created_utc,updated_utc,deleted_utc{extra}".Split(',');
                    var parameters = columns.Select(c => "$" + c).ToArray();
                    var update = string.Join(",", columns.Skip(1).Select(c => $"{c}=excluded.{c}"));
                    cmd = Command(tx, $"INSERT INTO {table} ({string.Join(',', columns)}) VALUES ({string.Join(',', parameters)}) ON CONFLICT(id) DO UPDATE SET {update}");
                    foreach (var name in parameters) cmd.Parameters.Add(new SqliteParameter { ParameterName = name });
                    statements.Add(row.Kind, cmd);
                }
                var p = cmd.Parameters;
                p[0].Value = row.Id;
                p[1].Value = row.Text;
                p[2].Value = row.Order;
                p[3].Value = row.Created;
                p[4].Value = row.Updated;
                p[5].Value = (object?)row.Deleted ?? DBNull.Value;
                if (row.Kind == Kind.Heading)
                {
                    p[6].Value = row.ListId;
                    p[7].Value = row.Inbox;
                    p[8].Value = row.Collapsed;
                }
                else if (row.Kind == Kind.Task)
                {
                    p[6].Value = row.CategoryId;
                    p[7].Value = (object?)row.ParentId ?? DBNull.Value;
                    p[8].Value = (object?)row.Completed ?? DBNull.Value;
                    p[9].Value = row.Collapsed;
                    p[10].Value = row.Reminder == null ? DBNull.Value : JsonSerializer.Serialize(row.Reminder);
                }
                cmd.ExecuteNonQuery();
            }
            using var save = Command(tx, "INSERT INTO settings VALUES(1,$value) ON CONFLICT(id) DO UPDATE SET preferences=excluded.preferences");
            save.Parameters.AddWithValue("$value", JsonSerializer.Serialize(preferences));
            save.ExecuteNonQuery();
        }
        finally { foreach (var statement in statements.Values) statement.Dispose(); }
    }
}
