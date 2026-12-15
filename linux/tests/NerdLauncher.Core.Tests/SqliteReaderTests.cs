using System.Text;
using Microsoft.Data.Sqlite;
using NerdLauncher.Core.Import;
using Xunit;

namespace NerdLauncher.Core.Tests;

/// <summary>
/// Confere o leitor SQLite gerenciado (SqliteReader) contra o SQLite real (Microsoft.Data.Sqlite, só nos testes)
/// e gera os bancos de fixture embutidos em ImportFixtureDatabases.cs (NERD_REGENERATE_FIXTURES=1).
/// </summary>
public class SqliteReaderTests
{
    static string Temp() { var d = Path.Combine(Path.GetTempPath(), "nerd-sqlite-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    static SqliteConnection Open(string path, int pageSize, bool walMode)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
        c.Open();
        Exec(c, "PRAGMA page_size=" + pageSize + ";");
        Exec(c, walMode ? "PRAGMA journal_mode=WAL;" : "PRAGMA journal_mode=DELETE;");
        return c;
    }

    static void Exec(SqliteConnection c, string sql, params (string, object?)[] args)
    {
        using var cmd = c.CreateCommand(); cmd.CommandText = sql;
        foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    static byte[] ReadShared(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var b = new byte[s.Length]; s.ReadExactly(b); return b;
    }

    // Esquemas copiados das migrações do Modrinth App (packages/app-lib/migrations).
    const string Schema2026 = @"CREATE TABLE instances (
	id TEXT NOT NULL,
	path TEXT NOT NULL,
	applied_content_set_id TEXT NULL,
	install_stage TEXT NOT NULL,
	launcher_feature_version TEXT NOT NULL,
	update_channel TEXT NOT NULL DEFAULT 'release',
	name TEXT NOT NULL,
	icon_path TEXT NULL,
	created INTEGER NOT NULL,
	modified INTEGER NOT NULL,
	last_played INTEGER NULL,
	submitted_time_played INTEGER NOT NULL DEFAULT 0,
	recent_time_played INTEGER NOT NULL DEFAULT 0,
	PRIMARY KEY (id),
	UNIQUE (path)
);
CREATE INDEX instances_path ON instances(path);
CREATE TABLE instance_content_sets (
	id TEXT NOT NULL,
	instance_id TEXT NOT NULL,
	name TEXT NOT NULL,
	source_kind TEXT NOT NULL,
	status TEXT NOT NULL,
	game_version TEXT NOT NULL,
	protocol_version INTEGER NULL,
	loader TEXT NOT NULL,
	loader_version TEXT NULL,
	created INTEGER NOT NULL,
	modified INTEGER NOT NULL,
	PRIMARY KEY (id),
	FOREIGN KEY (instance_id) REFERENCES instances(id) ON DELETE CASCADE
);
CREATE INDEX instance_content_sets_instance_id ON instance_content_sets(instance_id);";

    const string Schema2024 = @"CREATE TABLE profiles (
    path TEXT NOT NULL,
    install_stage TEXT NOT NULL,

    name TEXT NOT NULL,
    icon_path TEXT NULL,

    game_version TEXT NOT NULL,
    mod_loader TEXT NOT NULL,
    mod_loader_version TEXT NULL,

    -- array of strings
    groups JSONB NOT NULL,

    linked_project_id TEXT NULL,
    linked_version_id TEXT NULL,
    locked INTEGER NULL,

    created INTEGER NOT NULL,
    modified INTEGER NOT NULL,
    last_played INTEGER NULL,

    submitted_time_played INTEGER NOT NULL DEFAULT 0,
    recent_time_played INTEGER NOT NULL DEFAULT 0,

    override_java_path TEXT NULL,

    -- array of strings
    override_extra_launch_args JSONB NOT NULL,
    -- array of (string, string)
    override_custom_env_vars JSONB NOT NULL,

    PRIMARY KEY (path)
);
ALTER TABLE profiles ADD COLUMN protocol_version INTEGER NULL;
ALTER TABLE profiles ADD COLUMN launcher_feature_version TEXT NOT NULL DEFAULT 'none';";

    static void AddInstance(SqliteConnection c, string path, string game, string loader, string? lv)
    {
        var id = Guid.NewGuid().ToString(); var set = Guid.NewGuid().ToString();
        Exec(c, @"INSERT INTO instances (id, path, applied_content_set_id, install_stage, launcher_feature_version, name, created, modified)
                  VALUES ($id, $path, $set, 'installed', '1', $path, 1765400000, 1765400000)", ("$id", id), ("$path", path), ("$set", set));
        Exec(c, @"INSERT INTO instance_content_sets (id, instance_id, name, source_kind, status, game_version, loader, loader_version, created, modified)
                  VALUES ($set, $id, 'default', 'local', 'applied', $game, $loader, $lv, 1765400000, 1765400000)",
             ("$set", set), ("$id", id), ("$game", game), ("$loader", loader), ("$lv", lv));
    }

    /// <summary>Gera (app.db, app.db-wal) do esquema 2026 e o app.db do esquema 2024 com o SQLite real.</summary>
    static (byte[] Db2026, byte[] Wal2026, byte[] Db2024) BuildFixtureDatabases()
    {
        var d = Temp();
        try
        {
            var p26 = Path.Combine(d, "app.db");
            byte[] db26, wal26;
            using (var c = Open(p26, 1024, true))
            {
                foreach (var stmt in Schema2026.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) Exec(c, stmt);
                AddInstance(c, "Fabulously Optimized", "1.21.1", "fabric", ImportFixtures.FabricLoader);
                AddInstance(c, "Survival", "1.21.1", "vanilla", null);
                Exec(c, "PRAGMA wal_checkpoint(TRUNCATE);");
                Exec(c, "PRAGMA wal_autocheckpoint=0;");
                AddInstance(c, "NeoForge Pack", "1.21.1", "neoforge", "21.1.77");
                // Copia com a conexão aberta: a última instância só existe no WAL (Modrinth App aberto).
                db26 = ReadShared(p26); wal26 = ReadShared(p26 + "-wal");
            }
            var p24 = Path.Combine(d, "app24.db");
            using (var c = Open(p24, 1024, false))
            {
                foreach (var stmt in Schema2024.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) Exec(c, stmt);
                Exec(c, @"INSERT INTO profiles (path, install_stage, name, game_version, mod_loader, mod_loader_version, groups, created, modified, override_extra_launch_args, override_custom_env_vars, launcher_feature_version)
                          VALUES ('Quilt Legado', 'installed', 'Quilt Legado', '1.20.1', 'quilt', '0.26.4', '[]', 1730000000, 1730000000, '[]', '[]', 'none')");
                Exec(c, "VACUUM;");
            }
            return (db26, wal26, File.ReadAllBytes(p24));
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(d, true); }
    }

    [Fact]
    public void GerarBancosDeFixture()
    {
        if (Environment.GetEnvironmentVariable("NERD_REGENERATE_FIXTURES") != "1") return;
        var (db26, wal26, db24) = BuildFixtureDatabases();
        var dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "src", "NerdLauncher.Core"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        static string Wrap(string b64) => string.Join("\" +\n        \"", b64.Chunk(150).Select(c => new string(c)));
        var code = new StringBuilder();
        code.Append("namespace NerdLauncher.Core.Import;\n\n");
        code.Append("/// <summary>\n/// app.db de teste gerados pelo SQLite real (Microsoft.Data.Sqlite) com os esquemas das migrações do Modrinth App.\n");
        code.Append("/// Arquivo GERADO: NERD_REGENERATE_FIXTURES=1 dotnet test --filter GerarBancosDeFixture (tests/SqliteReaderTests.cs).\n");
        code.Append("/// Embutidos em base64 para o pacote não precisar de SQLite nativo para criar as fixtures.\n/// </summary>\n");
        code.Append("public static class ImportFixtureDatabases\n{\n");
        code.Append("    /// <summary>Esquema 2026 (instances + instance_content_sets), página de 1024 bytes, modo WAL.</summary>\n");
        code.Append("    public const string App2026 =\n        \"" + Wrap(Convert.ToBase64String(db26)) + "\";\n\n");
        code.Append("    /// <summary>WAL do App2026 com a instância \"NeoForge Pack\" ainda não copiada para o banco.</summary>\n");
        code.Append("    public const string App2026Wal =\n        \"" + Wrap(Convert.ToBase64String(wal26)) + "\";\n\n");
        code.Append("    /// <summary>Esquema 2024 (tabela profiles + colunas adicionadas por ALTER TABLE).</summary>\n");
        code.Append("    public const string App2024 =\n        \"" + Wrap(Convert.ToBase64String(db24)) + "\";\n}\n");
        File.WriteAllText(Path.Combine(dir!, "src", "NerdLauncher.Core", "Import", "ImportFixtureDatabases.cs"), code.ToString());
    }

    [Fact]
    public void BancosEmbutidosSaoSqliteReal()
    {
        var d = Temp();
        try
        {
            var p = Path.Combine(d, "app.db");
            File.WriteAllBytes(p, Convert.FromBase64String(ImportFixtureDatabases.App2026));
            File.WriteAllBytes(p + "-wal", Convert.FromBase64String(ImportFixtureDatabases.App2026Wal));
            var managed = SqliteReader.Open(p, 1 << 20);
            var t = managed.Tables();
            var paths = managed.Table(t["instances"]).Select(r => (string)r["path"]!).OrderBy(x => x).ToArray();
            Assert.Equal(new[] { "Fabulously Optimized", "NeoForge Pack", "Survival" }, paths);
            using (var c = new SqliteConnection("Data Source=" + p + ";Mode=ReadOnly;Pooling=False"))
            {
                c.Open();
                using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT path FROM instances ORDER BY path";
                using var r = cmd.ExecuteReader(); var real = new List<string>(); while (r.Read()) real.Add(r.GetString(0));
                Assert.Equal(paths, real);
            }
            // Sem o WAL, só as duas primeiras (prova de que o leitor aplica o WAL).
            var noWal = new SqliteReader(Convert.FromBase64String(ImportFixtureDatabases.App2026));
            Assert.Equal(2, noWal.Table(noWal.Tables()["instances"]).Count());
            var db24 = new SqliteReader(Convert.FromBase64String(ImportFixtureDatabases.App2024));
            var row = db24.Table(db24.Tables()["profiles"]).Single();
            Assert.Equal("quilt", row["mod_loader"]); Assert.Equal("0.26.4", row["mod_loader_version"]); Assert.Equal("none", row["launcher_feature_version"]);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(d, true); }
    }

    [Theory]
    [InlineData(512, false)]
    [InlineData(1024, true)]
    [InlineData(4096, false)]
    [InlineData(4096, true)]
    [InlineData(65536, true)]
    public void LeitorBateComSqliteReal(int pageSize, bool wal)
    {
        var d = Temp();
        try
        {
            var p = Path.Combine(d, "x.db");
            var rnd = new Random(pageSize);
            var expected = new List<(long Id, string? Text, long? Num, double Real, byte[]? Blob)>();
            byte[] dbBytes; byte[]? walBytes = null;
            using (var c = Open(p, pageSize, wal))
            {
                Exec(c, "CREATE TABLE t (\"nome com espaço\" TEXT, num INTEGER, real REAL, [blob] BLOB, -- comentário, com vírgula\n extra TEXT DEFAULT 'x', CHECK (num IS NULL OR num = num))");
                if (wal) { Exec(c, "PRAGMA wal_autocheckpoint=0;"); }
                using (var tx = c.BeginTransaction())
                {
                    for (int i = 0; i < 2500; i++)
                    {
                        int len = i % 97 == 0 ? 20000 + i : rnd.Next(0, 300);
                        string? text = i % 13 == 0 ? null : string.Concat(Enumerable.Range(0, len).Select(k => new[] { "a", "ã", "ç", "é", "€", "😀" }[k % 6]));
                        long? num = i % 7 == 0 ? null : (long)(rnd.NextDouble() * long.MaxValue) * (i % 2 == 0 ? 1 : -1) >> (i % 60);
                        double real = rnd.NextDouble() * 1e6;
                        byte[]? blob = i % 11 == 0 ? null : Enumerable.Range(0, i % 50).Select(k => (byte)k).ToArray();
                        Exec(c, "INSERT INTO t (\"nome com espaço\", num, real, [blob]) VALUES ($t, $n, $r, $b)", ("$t", text), ("$n", num), ("$r", real), ("$b", blob));
                        expected.Add((i + 1, text, num, real, blob));
                    }
                    tx.Commit();
                }
                Exec(c, "DELETE FROM t WHERE rowid % 10 = 3");
                expected.RemoveAll(e => e.Id % 10 == 3);
                Exec(c, "ALTER TABLE t ADD COLUMN depois TEXT");
                dbBytes = ReadShared(p);
                if (wal) walBytes = ReadShared(p + "-wal");
            }
            var reader = new SqliteReader(dbBytes, walBytes);
            var table = reader.Tables()["t"];
            Assert.Equal(new[] { "nome com espaço", "num", "real", "blob", "extra", "depois" }, table.Columns);
            var rows = reader.Rows(table.RootPage).ToList();
            Assert.Equal(expected.Count, rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var (id, text, num, real, blob) = expected[i];
                Assert.Equal(id, rows[i][^1]);
                Assert.Equal(text, rows[i][0]);
                Assert.Equal(num, rows[i][1]);
                Assert.Equal(real, (double)rows[i][2]!);
                if (blob == null || blob.Length == 0) Assert.True(rows[i][3] == null || ((byte[])rows[i][3]!).Length == 0); else Assert.Equal(blob, (byte[])rows[i][3]!);
            }
            var named = reader.Table(table).First();
            Assert.True(named.ContainsKey("depois") && named["depois"] == null);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(d, true); }
    }

    [Fact]
    public void LixoNaoDerrubaOLeitor()
    {
        Assert.Throws<InvalidDataException>(() => new SqliteReader(Encoding.UTF8.GetBytes(new string('x', 4096))));
        var db = Convert.FromBase64String(ImportFixtureDatabases.App2024);
        var broken = (byte[])db.Clone();
        for (int i = 1024; i < broken.Length; i++) broken[i] = 0xff; // páginas depois da 1 corrompidas
        Assert.ThrowsAny<Exception>(() => { var r = new SqliteReader(broken); r.Table(r.Tables()["profiles"]).ToList(); });
    }
}
