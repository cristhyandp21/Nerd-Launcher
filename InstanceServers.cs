using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

// Java Edition's servers.dat is big-endian NBT. Keep the existing payload intact and append only new defaults.
internal static class InstanceServers
{
    private const int Limit = 24 * 1024 * 1024;
    private const string Receipt = "nerd-network-defaults.json";

    internal static bool Seed(string root, string game)
    {
        try
        {
            var records = PortalCatalog.Load(root).Servers.Where(s => !string.IsNullOrEmpty(s.Address)).ToArray();
            if (records.Length == 0) return true;
            var receipt = Path.Combine(game, Receipt);
            var known = ReadReceipt(receipt);
            var pending = new List<NetworkServer>();
            foreach (var record in records)
            {
                Server server;
                if (!PortalCatalog.Endpoint(record.Address, record.Name, out server)) continue;
                if (known.Add(PortalCatalog.AddressKey(server))) pending.Add(record);
            }
            // A player can remove a suggestion in-game. Seed each address once per instance.
            if (pending.Count == 0) return true;
            Directory.CreateDirectory(game);
            var path = Path.Combine(game, "servers.dat");
            bool exists = File.Exists(path);
            bool gzip;
            using (var current = exists ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null)
            {
                var original = ReadList(current, out gzip);
                var directory = new NbtDirectory(original);
                var additions = new List<NetworkServer>();
                foreach (var item in pending)
                {
                    Server address;
                    if (PortalCatalog.Endpoint(item.Address, item.Name, out address) && directory.Addresses.Add(PortalCatalog.AddressKey(address)))
                        additions.Add(item);
                }
                if (additions.Count != 0)
                {
                    string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
                    try
                    {
                        using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            if (gzip) using (var zipped = new GZipStream(file, CompressionMode.Compress, true)) directory.Write(zipped, additions);
                            else directory.Write(file, additions);
                        }
                        if (exists) File.Replace(temp, path, path + ".nerd-backup");
                        else File.Move(temp, path);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
            }
            string marker = receipt + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                File.WriteAllText(marker, PortalCatalog.Serializer().Serialize(known.ToArray()), new UTF8Encoding(false));
                if (File.Exists(receipt)) File.Replace(marker, receipt, null);
                else File.Move(marker, receipt);
            }
            finally { if (File.Exists(marker)) File.Delete(marker); }
            return true;
        }
        catch (IOException) { return false; }
        catch (InvalidDataException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static HashSet<string> ReadReceipt(string path)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var file = new FileInfo(path);
        if (!file.Exists || file.Length > 128 * 1024) return set;
        try
        {
            var values = PortalCatalog.Serializer().Deserialize<string[]>(File.ReadAllText(path));
            if (values != null) set.UnionWith(values.Where(s => s != null && s.Length <= 280));
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        return set;
    }

    private static byte[] ReadList(Stream file, out bool gzip)
    {
        gzip = false;
        if (file == null) return new byte[] { 10, 0, 0, 9, 0, 7, 115, 101, 114, 118, 101, 114, 115, 10, 0, 0, 0, 0, 0 };
        if (file.Length > Limit || file.Length < 4) throw Invalid();
        gzip = file.ReadByte() == 31 && file.ReadByte() == 139;
        file.Position = 0;
        using (var output = new MemoryStream())
        {
            var input = gzip ? new GZipStream(file, CompressionMode.Decompress, true) : null;
            try
            {
                var stream = (Stream)input ?? file;
                var buffer = new byte[32768];
                int size;
                while ((size = stream.Read(buffer, 0, buffer.Length)) != 0)
                {
                    if (output.Length + size > Limit) throw Invalid();
                    output.Write(buffer, 0, size);
                }
                return output.ToArray();
            }
            finally { if (input != null) input.Dispose(); }
        }
    }

    private static InvalidDataException Invalid()
    {
        return new InvalidDataException("A lista Multiplayer existente tem um formato inesperado.");
    }

    private static void Integer(Stream file, int value)
    {
        file.WriteByte((byte)(value >> 24)); file.WriteByte((byte)(value >> 16));
        file.WriteByte((byte)(value >> 8)); file.WriteByte((byte)value);
    }

    private static void Utf(Stream file, string value)
    {
        // Java DataOutput.writeUTF encodes UTF-16 code units, including surrogate pairs.
        using (var utf = new MemoryStream())
        {
            foreach (char c in value)
            {
                if (c > 0 && c < 128) utf.WriteByte((byte)c);
                else if (c < 2048) { utf.WriteByte((byte)(192 | c >> 6)); utf.WriteByte((byte)(128 | c & 63)); }
                else { utf.WriteByte((byte)(224 | c >> 12)); utf.WriteByte((byte)(128 | c >> 6 & 63)); utf.WriteByte((byte)(128 | c & 63)); }
            }
            if (utf.Length > 65535) throw Invalid();
            file.WriteByte((byte)(utf.Length >> 8)); file.WriteByte((byte)utf.Length);
            utf.WriteTo(file);
        }
    }

    private sealed class NbtDirectory
    {
        internal readonly HashSet<string> Addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly byte[] bytes;
        private int pos, count, listHeader = -1, listEnd, rootEnd, visited;

        internal NbtDirectory(byte[] source)
        {
            bytes = source;
            if (Byte() != 10) throw Invalid();
            SkipString();
            for (int type; (type = Byte()) != 0; )
            {
                string key = ReadString();
                if (key != "servers") { Skip(type, 0); continue; }
                if (type != 9 || listHeader >= 0) throw Invalid();
                listHeader = pos;
                int element = Byte();
                count = Length();
                if (element != 10 && !(count == 0 && element == 0) || count > 100000) throw Invalid();
                for (int i = 0; i < count; i++) ReadServer();
                listEnd = pos;
            }
            rootEnd = pos - 1;
            if (pos != bytes.Length) throw Invalid();
        }

        internal void Write(Stream file, List<NetworkServer> additions)
        {
            if (listHeader < 0)
            {
                file.Write(bytes, 0, rootEnd);
                file.WriteByte(9);
                Utf(file, "servers");
            }
            else file.Write(bytes, 0, listHeader);
            file.WriteByte(10);
            Integer(file, count + additions.Count);
            if (listHeader >= 0) file.Write(bytes, listHeader + 5, listEnd - (listHeader + 5));
            foreach (var entry in additions)
            {
                file.WriteByte(8); Utf(file, "name"); Utf(file, entry.Name);
                file.WriteByte(8); Utf(file, "ip"); Utf(file, entry.Address);
                file.WriteByte(0);
            }
            int tail = listHeader < 0 ? rootEnd : listEnd;
            file.Write(bytes, tail, bytes.Length - tail);
        }

        private void ReadServer()
        {
            for (int type; (type = Byte()) != 0; )
            {
                string key = ReadString();
                if (key == "ip" && type == 8)
                {
                    Server address;
                    if (PortalCatalog.Endpoint(ReadString(), "Minecraft", out address)) Addresses.Add(PortalCatalog.AddressKey(address));
                }
                else Skip(type, 0);
            }
        }

        private void Advance(long n)
        {
            if (n < 0 || n > bytes.Length - pos) throw Invalid();
            pos += (int)n;
        }
        private int Byte() { Advance(1); return bytes[pos - 1]; }
        private int Length()
        {
            int value = Byte() << 24 | Byte() << 16 | Byte() << 8 | Byte();
            if (value < 0) throw Invalid();
            return value;
        }
        private int StringSize() { return Byte() << 8 | Byte(); }
        private void SkipString() { Advance(StringSize()); }
        private string ReadString()
        {
            int length = StringSize();
            Advance(length);
            return Encoding.UTF8.GetString(bytes, pos - length, length);
        }
        private void Skip(int type, int depth)
        {
            if (depth > 64 || ++visited > 1000000) throw Invalid();
            switch (type)
            {
                case 1: Advance(1); return;
                case 2: Advance(2); return;
                case 3: case 5: Advance(4); return;
                case 4: case 6: Advance(8); return;
                case 7: Advance(Length()); return;
                case 8: SkipString(); return;
                case 9:
                    int element = Byte(), length = Length();
                    if (length > 1000000 || element == 0 && length > 0) throw Invalid();
                    for (int i = 0; i < length; i++) Skip(element, depth + 1);
                    return;
                case 10:
                    for (int child; (child = Byte()) != 0; ) { SkipString(); Skip(child, depth + 1); }
                    return;
                case 11: Advance((long)Length() * 4); return;
                case 12: Advance((long)Length() * 8); return;
                default: throw Invalid();
            }
        }
    }
}
