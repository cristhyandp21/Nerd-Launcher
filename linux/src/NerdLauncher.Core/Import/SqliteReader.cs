using System.Buffers.Binary;
using System.Text;

namespace NerdLauncher.Core.Import;

/// <summary>
/// Leitor SQLite mínimo, somente leitura e 100% gerenciado, para o app.db do Modrinth App.
/// Implementa só o necessário do formato oficial (https://www.sqlite.org/fileformat2.html): cabeçalho, páginas de
/// tabela (b-tree folha/interior), registros, páginas de overflow, sqlite_master e o arquivo WAL (frames
/// confirmados, com verificação de salt e checksum). Não usa biblioteca nativa: evita a libe_sqlite3 (que exige
/// glibc 2.28 e quebraria o Ubuntu 18.04) e nunca abre o banco para escrita. Ver docs/linux/DECISOES.md.
/// </summary>
public sealed class SqliteReader
{
    readonly byte[] db;
    readonly byte[]? wal;
    readonly Dictionary<uint, int> walFrames = new();
    readonly int pageSize, usable, encoding;
    readonly long pageCount;

    public SqliteReader(byte[] database, byte[]? walFile = null)
    {
        db = database;
        if (db.Length < 512 || Encoding.ASCII.GetString(db, 0, 16) != "SQLite format 3\0") throw new InvalidDataException("Não é um banco SQLite.");
        int ps = BinaryPrimitives.ReadUInt16BigEndian(db.AsSpan(16));
        pageSize = ps == 1 ? 65536 : ps;
        if (pageSize < 512 || pageSize > 65536 || (pageSize & (pageSize - 1)) != 0) throw new InvalidDataException("Tamanho de página SQLite inválido.");
        usable = pageSize - db[20];
        if (usable < 480) throw new InvalidDataException("Área útil da página SQLite inválida.");
        encoding = (int)BinaryPrimitives.ReadUInt32BigEndian(db.AsSpan(56));
        if (encoding == 0) encoding = 1;
        if (encoding is < 1 or > 3) throw new InvalidDataException("Codificação SQLite desconhecida.");
        long count = db.Length / pageSize;
        if (walFile != null && walFile.Length >= 32) { wal = walFile; count = Math.Max(count, LoadWal()); }
        pageCount = count;
    }

    /// <summary>Lê app.db e app.db-wal só para leitura (compartilhado: o Modrinth App pode estar aberto).</summary>
    public static SqliteReader Open(string path, long limit)
    {
        static byte[] Read(string p, long limit)
        {
            using var s = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (s.Length > limit) throw new InvalidDataException("Banco SQLite muito grande.");
            var buffer = new byte[s.Length];
            s.ReadExactly(buffer);
            return buffer;
        }
        var walPath = path + "-wal";
        byte[]? walBytes = null;
        if (File.Exists(walPath) && new FileInfo(walPath).LinkTarget == null) walBytes = Read(walPath, limit);
        return new SqliteReader(Read(path, limit), walBytes);
    }

    // ---------- WAL ----------

    long LoadWal()
    {
        var w = wal!;
        uint magic = BinaryPrimitives.ReadUInt32BigEndian(w);
        if (magic is not (0x377f0682 or 0x377f0683)) return 0;
        bool bigEndianChecksum = magic == 0x377f0683;
        int walPageSize = (int)BinaryPrimitives.ReadUInt32BigEndian(w.AsSpan(8));
        if (walPageSize != pageSize) return 0;
        uint salt1 = BinaryPrimitives.ReadUInt32BigEndian(w.AsSpan(16)), salt2 = BinaryPrimitives.ReadUInt32BigEndian(w.AsSpan(20));
        var (s1, s2) = Checksum(w.AsSpan(0, 24), 0, 0, bigEndianChecksum);
        if (s1 != BinaryPrimitives.ReadUInt32BigEndian(w.AsSpan(24)) || s2 != BinaryPrimitives.ReadUInt32BigEndian(w.AsSpan(28))) return 0;
        var pending = new Dictionary<uint, int>();
        long maxPages = 0;
        for (int offset = 32; offset + 24 + pageSize <= w.Length; offset += 24 + pageSize)
        {
            var header = w.AsSpan(offset, 24);
            if (BinaryPrimitives.ReadUInt32BigEndian(header[8..]) != salt1 || BinaryPrimitives.ReadUInt32BigEndian(header[12..]) != salt2) break;
            (s1, s2) = Checksum(header[..8], s1, s2, bigEndianChecksum);
            (s1, s2) = Checksum(w.AsSpan(offset + 24, pageSize), s1, s2, bigEndianChecksum);
            if (s1 != BinaryPrimitives.ReadUInt32BigEndian(header[16..]) || s2 != BinaryPrimitives.ReadUInt32BigEndian(header[20..])) break;
            uint page = BinaryPrimitives.ReadUInt32BigEndian(header);
            pending[page] = offset + 24;
            uint commit = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);
            if (commit != 0)
            {
                // Só frames até um commit valem (transação incompleta no fim do WAL é descartada).
                foreach (var kv in pending) walFrames[kv.Key] = kv.Value;
                pending.Clear();
                maxPages = commit;
            }
        }
        return maxPages;
    }

    static (uint, uint) Checksum(ReadOnlySpan<byte> data, uint s1, uint s2, bool bigEndian)
    {
        for (int i = 0; i + 8 <= data.Length; i += 8)
        {
            uint x0 = bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data[i..]) : BinaryPrimitives.ReadUInt32LittleEndian(data[i..]);
            uint x1 = bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data[(i + 4)..]) : BinaryPrimitives.ReadUInt32LittleEndian(data[(i + 4)..]);
            s1 += x0 + s2;
            s2 += x1 + s1;
        }
        return (s1, s2);
    }

    // ---------- páginas e b-trees ----------

    ReadOnlySpan<byte> Page(long number)
    {
        if (number < 1 || number > pageCount) throw new InvalidDataException("Página SQLite fora do arquivo: " + number);
        if (walFrames.TryGetValue((uint)number, out var offset)) return wal.AsSpan(offset, pageSize);
        long start = (number - 1) * pageSize;
        if (start + pageSize > db.Length) throw new InvalidDataException("Página SQLite ausente: " + number);
        return db.AsSpan((int)start, pageSize);
    }

    static long Varint(ReadOnlySpan<byte> s, ref int pos)
    {
        long value = 0;
        for (int i = 0; i < 8; i++)
        {
            byte b = s[pos++];
            value = (value << 7) | (long)(b & 0x7f);
            if ((b & 0x80) == 0) return value;
        }
        return (value << 8) | s[pos++];
    }

    /// <summary>Percorre a b-tree da tabela e devolve cada registro (colunas já decodificadas; o rowid vai no fim).</summary>
    public IEnumerable<object?[]> Rows(long rootPage)
    {
        var stack = new Stack<long>();
        var visited = new HashSet<long>();
        stack.Push(rootPage);
        while (stack.Count > 0)
        {
            var number = stack.Pop();
            if (!visited.Add(number) || visited.Count > pageCount + 1) throw new InvalidDataException("Ciclo na b-tree do SQLite.");
            var rows = new List<object?[]>();
            var children = new List<long>();
            ReadPage(number, rows, children);
            for (int i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
            foreach (var r in rows) yield return r;
        }
    }

    void ReadPage(long number, List<object?[]> rows, List<long> children)
    {
        var page = Page(number);
        int h = number == 1 ? 100 : 0;
        byte type = page[h];
        int cells = BinaryPrimitives.ReadUInt16BigEndian(page[(h + 3)..]);
        if (type == 0x05)
        {
            for (int i = 0; i < cells; i++)
            {
                int cell = BinaryPrimitives.ReadUInt16BigEndian(page[(h + 12 + 2 * i)..]);
                children.Add(BinaryPrimitives.ReadUInt32BigEndian(page[cell..]));
            }
            children.Add(BinaryPrimitives.ReadUInt32BigEndian(page[(h + 8)..]));
        }
        else if (type == 0x0D)
        {
            for (int i = 0; i < cells; i++)
            {
                int pos = BinaryPrimitives.ReadUInt16BigEndian(page[(h + 8 + 2 * i)..]);
                long payload = Varint(page, ref pos);
                long rowid = Varint(page, ref pos);
                rows.Add(Record(Payload(page, pos, payload), rowid));
            }
        }
        else throw new InvalidDataException("Página SQLite de tipo inesperado (" + type + ") na tabela.");
    }

    byte[] Payload(ReadOnlySpan<byte> page, int pos, long size)
    {
        if (size < 0 || size > 64L * 1024 * 1024) throw new InvalidDataException("Registro SQLite grande demais.");
        int x = usable - 35;
        int local;
        if (size <= x) local = (int)size;
        else
        {
            int m = ((usable - 12) * 32 / 255) - 23;
            int k = m + (int)((size - m) % (usable - 4));
            local = k <= x ? k : m;
        }
        var result = new byte[size];
        page.Slice(pos, local).CopyTo(result);
        int done = local;
        if (done < size)
        {
            long next = BinaryPrimitives.ReadUInt32BigEndian(page[(pos + local)..]);
            int guard = 0;
            while (done < size)
            {
                if (next == 0 || ++guard > pageCount) throw new InvalidDataException("Cadeia de overflow do SQLite inválida.");
                var overflow = Page(next);
                int take = (int)Math.Min(usable - 4, size - done);
                overflow.Slice(4, take).CopyTo(result.AsSpan(done));
                done += take;
                next = BinaryPrimitives.ReadUInt32BigEndian(overflow);
            }
        }
        return result;
    }

    object?[] Record(byte[] data, long rowid)
    {
        int pos = 0;
        long headerSize = Varint(data, ref pos);
        var types = new List<long>();
        while (pos < headerSize) types.Add(Varint(data, ref pos));
        int body = (int)headerSize;
        var values = new object?[types.Count + 1];
        values[^1] = rowid;
        for (int i = 0; i < types.Count; i++)
        {
            long t = types[i];
            switch (t)
            {
                case 0: values[i] = null; break;
                case 1: values[i] = (long)(sbyte)data[body]; body += 1; break;
                case 2: values[i] = (long)BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(body)); body += 2; break;
                case 3: values[i] = (long)((data[body] << 16 | data[body + 1] << 8 | data[body + 2]) << 8 >> 8); body += 3; break;
                case 4: values[i] = (long)BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(body)); body += 4; break;
                case 5: { long v = 0; for (int j = 0; j < 6; j++) v = v << 8 | data[body + j]; values[i] = v << 16 >> 16; body += 6; break; }
                case 6: values[i] = BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(body)); body += 8; break;
                case 7: values[i] = BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(body))); body += 8; break;
                case 8: values[i] = 0L; break;
                case 9: values[i] = 1L; break;
                case 10 or 11: throw new InvalidDataException("Tipo serial reservado no SQLite.");
                default:
                    int len = (int)((t - (t % 2 == 0 ? 12 : 13)) / 2);
                    var span = data.AsSpan(body, len);
                    values[i] = t % 2 == 0 ? span.ToArray() : encoding switch
                    {
                        2 => Encoding.Unicode.GetString(span), 3 => Encoding.BigEndianUnicode.GetString(span), _ => Encoding.UTF8.GetString(span)
                    };
                    body += len;
                    break;
            }
        }
        return values;
    }

    // ---------- esquema ----------

    public sealed record TableInfo(string Name, long RootPage, string[] Columns);

    public Dictionary<string, TableInfo> Tables()
    {
        var tables = new Dictionary<string, TableInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows(1))
        {
            if (row.Length < 5 || row[0] as string != "table" || row[1] is not string name || row[3] is not long root || row[4] is not string sql) continue;
            tables[name] = new TableInfo(name, root, ColumnNames(sql));
        }
        return tables;
    }

    /// <summary>Linhas da tabela como dicionário coluna → valor (colunas adicionadas depois por ALTER TABLE ficam null).</summary>
    public IEnumerable<Dictionary<string, object?>> Table(TableInfo table)
    {
        foreach (var row in Rows(table.RootPage))
        {
            var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < table.Columns.Length; i++) d[table.Columns[i]] = i < row.Length - 1 ? row[i] : null;
            yield return d;
        }
    }

    /// <summary>Extrai os nomes das colunas de um CREATE TABLE (ignora PRIMARY KEY/UNIQUE/CHECK/FOREIGN/CONSTRAINT).</summary>
    public static string[] ColumnNames(string sql)
    {
        int open = sql.IndexOf('('), close = sql.LastIndexOf(')');
        if (open < 0 || close <= open) return Array.Empty<string>();
        var body = sql[(open + 1)..close];
        var parts = new List<string>();
        int depth = 0, start = 0; char quote = '\0';
        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"' or '\u0060') quote = c;
            else if (c == '[') quote = ']';
            else if (c == '-' && i + 1 < body.Length && body[i + 1] == '-') { int end = body.IndexOf('\n', i); i = end < 0 ? body.Length - 1 : end; }
            else if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ',' && depth == 0) { parts.Add(body[start..i]); start = i + 1; }
        }
        parts.Add(body[start..]);
        var names = new List<string>();
        foreach (var raw in parts)
        {
            var lines = raw.Split('\n').Select(l => { int c = l.IndexOf("--", StringComparison.Ordinal); return c >= 0 ? l[..c] : l; });
            var text = string.Join(' ', lines).Trim();
            if (text.Length == 0) continue;
            string first;
            char q = text[0] == '[' ? ']' : text[0];
            if (q is '"' or '\'' or ']' or '\u0060')
            {
                int end = text.IndexOf(q, 1);
                first = end > 0 ? text[1..end] : text[1..];
                names.Add(first);
                continue;
            }
            first = text.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries)[0];
            if (first.ToUpperInvariant() is "CONSTRAINT" or "PRIMARY" or "UNIQUE" or "CHECK" or "FOREIGN") continue;
            names.Add(first.Trim('"', '\u0060', '[', ']', '\''));
        }
        return names.ToArray();
    }
}
