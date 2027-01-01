using System.Globalization;
using Microsoft.Data.Sqlite;

namespace SmartDental.Core;

/// <summary>Fichier SQLite. Chaque modification est écrite tout de suite.</summary>
public sealed class Store : IDisposable
{
    readonly SqliteConnection _db;
    SqliteTransaction? _tx;

    public Store(string path)
    {
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        Exec("PRAGMA foreign_keys = ON");
        Exec("""
            CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS years(year INTEGER PRIMARY KEY, extra_books INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS doctors(id INTEGER PRIMARY KEY, name TEXT NOT NULL, city TEXT NOT NULL DEFAULT '', place TEXT NOT NULL DEFAULT '');
            CREATE TABLE IF NOT EXISTS types(id INTEGER PRIMARY KEY, name TEXT NOT NULL, price TEXT);
            CREATE TABLE IF NOT EXISTS prices(doctor_id INTEGER NOT NULL REFERENCES doctors(id) ON DELETE CASCADE,
                type_id INTEGER NOT NULL REFERENCES types(id) ON DELETE CASCADE, price TEXT NOT NULL, PRIMARY KEY(doctor_id, type_id));
            CREATE TABLE IF NOT EXISTS books(year INTEGER NOT NULL, start INTEGER NOT NULL,
                doctor_id INTEGER NOT NULL REFERENCES doctors(id), PRIMARY KEY(year, start));
            CREATE TABLE IF NOT EXISTS lines(id INTEGER PRIMARY KEY, doctor_id INTEGER NOT NULL REFERENCES doctors(id),
                year INTEGER NOT NULL, month INTEGER NOT NULL, book_year INTEGER NOT NULL, num INTEGER, sf TEXT, date TEXT,
                qty TEXT, descr TEXT NOT NULL DEFAULT '', teeth TEXT NOT NULL DEFAULT '', shade TEXT NOT NULL DEFAULT '',
                price TEXT, cancelled INTEGER NOT NULL DEFAULT 0, picked INTEGER NOT NULL DEFAULT 0, pos REAL NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_lines_month ON lines(doctor_id, year, month);
            CREATE TABLE IF NOT EXISTS months(doctor_id INTEGER NOT NULL REFERENCES doctors(id) ON DELETE CASCADE,
                year INTEGER NOT NULL, month INTEGER NOT NULL, reste TEXT NOT NULL, PRIMARY KEY(doctor_id, year, month));
            CREATE TABLE IF NOT EXISTS avances(id INTEGER PRIMARY KEY, doctor_id INTEGER NOT NULL REFERENCES doctors(id) ON DELETE CASCADE,
                year INTEGER NOT NULL, month INTEGER NOT NULL, label TEXT NOT NULL, amount TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS ventes(doctor_id INTEGER NOT NULL REFERENCES doctors(id) ON DELETE CASCADE,
                year INTEGER NOT NULL, month INTEGER NOT NULL, num INTEGER NOT NULL, date TEXT NOT NULL, PRIMARY KEY(doctor_id, year, month));

            CREATE TABLE IF NOT EXISTS suppliers(id INTEGER PRIMARY KEY, name TEXT NOT NULL, phone TEXT NOT NULL DEFAULT '', address TEXT NOT NULL DEFAULT '', archived INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS materials(id INTEGER PRIMARY KEY, name TEXT NOT NULL, unit TEXT NOT NULL, min_qty TEXT NOT NULL DEFAULT '2',
                supplier_id INTEGER REFERENCES suppliers(id), archived INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS orders(id INTEGER PRIMARY KEY, year INTEGER NOT NULL, num INTEGER NOT NULL, date TEXT NOT NULL,
                supplier_id INTEGER REFERENCES suppliers(id), note TEXT NOT NULL DEFAULT '', state INTEGER NOT NULL DEFAULT 0, UNIQUE(year, num));
            CREATE TABLE IF NOT EXISTS order_lines(id INTEGER PRIMARY KEY, order_id INTEGER NOT NULL REFERENCES orders(id), material_id INTEGER NOT NULL REFERENCES materials(id), qty TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS purchases(id INTEGER PRIMARY KEY, supplier_id INTEGER NOT NULL REFERENCES suppliers(id), ref TEXT NOT NULL, date TEXT NOT NULL,
                order_id INTEGER REFERENCES orders(id), cancelled INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS lots(id INTEGER PRIMARY KEY, material_id INTEGER NOT NULL REFERENCES materials(id), supplier_id INTEGER REFERENCES suppliers(id),
                purchase_id INTEGER REFERENCES purchases(id), date TEXT NOT NULL, qty TEXT NOT NULL, price TEXT, vat TEXT NOT NULL DEFAULT '0');
            CREATE TABLE IF NOT EXISTS uses(id INTEGER PRIMARY KEY, material_id INTEGER NOT NULL REFERENCES materials(id), date TEXT NOT NULL,
                is_fix INTEGER NOT NULL DEFAULT 0, cancelled INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS use_lots(use_id INTEGER NOT NULL REFERENCES uses(id), lot_id INTEGER NOT NULL REFERENCES lots(id), qty TEXT NOT NULL, PRIMARY KEY(use_id, lot_id));
            """);
        AddColumn("lines", "ppa", "INTEGER NOT NULL DEFAULT 0");
        AddColumn("lines", "ppa_up", "INTEGER NOT NULL DEFAULT 0");
        AddColumn("lines", "ppa_low", "INTEGER NOT NULL DEFAULT 0");
        AddColumn("doctors", "phone", "TEXT NOT NULL DEFAULT ''");
        AddColumn("ventes", "client", "TEXT NOT NULL DEFAULT ''");
        Exec("PRAGMA user_version = 3");
    }

    /// <summary>Les fichiers des anciennes versions reçoivent les nouvelles colonnes, sans toucher aux données.</summary>
    void AddColumn(string table, string name, string type)
    {
        if (!Query($"PRAGMA table_info({table})", r => r.GetString(1)).Contains(name)) Exec($"ALTER TABLE {table} ADD COLUMN {name} {type}");
    }

    public void Dispose() => _db.Dispose();

    /// <summary>Tout ou rien : utilisé pour l'import et les modifications de plusieurs lignes.</summary>
    public void InTransaction(Action work)
    {
        if (_tx != null) { work(); return; }
        using var tx = _db.BeginTransaction();
        _tx = tx;
        try { work(); tx.Commit(); }
        finally { _tx = null; }
    }

    public void BackupTo(string path)
    {
        using var dest = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        dest.Open();
        _db.BackupDatabase(dest);
    }

    SqliteCommand Cmd(string sql, (string, object?)[] args)
    {
        var c = _db.CreateCommand();
        c.CommandText = sql;
        c.Transaction = _tx;
        foreach (var (k, v) in args) c.Parameters.AddWithValue(k, v switch
        {
            null => DBNull.Value,
            decimal m => m.ToString(CultureInfo.InvariantCulture),
            DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            bool b => b ? 1 : 0,
            _ => v,
        });
        return c;
    }

    public void Exec(string sql, params (string, object?)[] args)
    {
        using var c = Cmd(sql, args);
        c.ExecuteNonQuery();
    }

    public long Insert(string sql, params (string, object?)[] args)
    {
        using var c = Cmd(sql + "; SELECT last_insert_rowid()", args);
        return (long)c.ExecuteScalar()!;
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map)
    {
        using var c = Cmd(sql, []);
        using var r = c.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }

    public static decimal? Dec(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : decimal.Parse(r.GetString(i), CultureInfo.InvariantCulture);
    public static DateTime? Day(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : DateTime.ParseExact(r.GetString(i), "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
