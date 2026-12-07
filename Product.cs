using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public sealed class Instance
{
    public Instance() { GameVersion = Vanilla.DefaultVersion; }
    public string GameVersion { get; set; } public string Loader { get; set; } public string LoaderVersion { get; set; }
    public string Id { get; set; } public string PackProjectId { get; set; } public string PackReleaseId { get; set; } public string PackVersion { get; set; } public string PackProvider { get; set; } public int SkippedClientVisuals { get; set; }
    public string Name { get; set; }
    public int Memory { get; set; }
}

public sealed class Server
{
    public string Name { get; set; }
    public string Host { get; set; }
    public int Port { get; set; }
}

public sealed class Preferences
{
    public string Nickname { get; set; }
    public string AccountMode { get; set; }
    public string CloseBehavior { get; set; } public bool AutoUpdateCheck { get; set; } public bool PrivacyAcknowledged { get; set; } public int PrivacyRevision { get; set; } public bool BackgroundNetwork { get; set; } public bool AllowAvatarLookup { get; set; }
    public string LastPlayedInstanceId { get; set; }
    public string Java { get; set; }
    public int Memory { get; set; }
    public List<Instance> Instances { get; set; }
    public List<Server> Servers { get; set; }

    public Preferences()
    {
        Nickname = "NerdPlayer"; CloseBehavior = "ask"; AutoUpdateCheck=false;
        Java = "";
        Memory = 4096;
        Instances = new List<Instance>();
        Servers = new List<Server>();
    }

    internal static Preferences Load(string path)
    {
        if (!File.Exists(path)) return new Preferences();
        if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("O arquivo de configuração excede o limite.");
        var data = new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(path));
        if (data == null || data.Instances == null || data.Servers == null ||
            data.Instances.Any(item => item == null || !Vanilla.Supports(item.GameVersion) || !Vanilla.CompatibleLoader(item.Loader,item.GameVersion,item.LoaderVersion) || string.IsNullOrWhiteSpace(item.Name) || item.Name.Length > 48 || !Regex.IsMatch(item.Id ?? "", @"\A[a-f0-9]{32}\z") || !MemoryValid(item.Memory)) ||
            data.Instances.Select(item => item.Id).Distinct().Count() != data.Instances.Count ||
            data.Servers.Any(server => !ValidServer(server)) ||
            !MemoryValid(data.Memory) || !NicknameValid(data.Nickname) || (data.AccountMode != null && data.AccountMode != "offline" && data.AccountMode != "microsoft"))
            throw new InvalidDataException("Há dados inválidos no arquivo de configuração.");
        if(data.CloseBehavior!="background"&&data.CloseBehavior!="exit")data.CloseBehavior="ask";
        if(!data.Instances.Any(i=>i.Id==data.LastPlayedInstanceId))data.LastPlayedInstanceId=null;
        return data;
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            File.WriteAllText(temporary, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal static bool NicknameValid(string name) { return Regex.IsMatch(name ?? "", @"\A[A-Za-z0-9_]{3,16}\z"); }
    internal static bool MemoryValid(int value) { return value >= 1024 && value <= 16384 && value % 256 == 0; }

    internal static bool ValidServer(Server server)
    {
        return server != null && !string.IsNullOrWhiteSpace(server.Name) && server.Port >= 1 && server.Port <= 65535 &&
            !string.IsNullOrWhiteSpace(server.Host) && server.Host.Length <= 253 &&
            Uri.CheckHostName(server.Host) != UriHostNameType.Unknown;
    }
}

internal sealed class Pack
{
    internal string Id, Title, Author, Description, IconUrl; internal byte[] IconBytes;
    internal string Provider, PageUrl; internal long Downloads; public override string ToString(){return Title+" · "+Author;}

    internal static Pack[] Search(string term, string loader, string root, out DateTime? cached, int limit = 24, string game=null, int sort=0)
    {
        var groups=new List<string[]>{new[]{"project_type:modpack"}};
        if(!string.IsNullOrEmpty(loader))groups.Add(new[]{"categories:"+loader});
        if(!string.IsNullOrEmpty(game))groups.Add(new[]{"versions:"+game});
        var facets=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(groups);
        var address="https://api.modrinth.com/v2/search?limit="+Math.Max(1,Math.Min(100,limit))+"&facets="+Uri.EscapeDataString(facets)+"&query="+Uri.EscapeDataString(term)+"&index="+(sort==1?"updated":sort==2?"newest":term.Length==0?"downloads":"relevance");
        var json = Vanilla.Json(ModrinthCatalog.Read(root, address, 3 * 1024 * 1024, out cached));
        return ((object[])json["hits"]).Select(Vanilla.Object).Select(pack => new Pack {
            Id = Vanilla.Field(pack, "project_id"),
            Title = Vanilla.Field(pack, "title"), IconUrl = pack.ContainsKey("icon_url") ? pack["icon_url"] as string : null,
            Author = Vanilla.Field(pack, "author"),
            Description = Vanilla.Field(pack, "description"),
            Downloads = Convert.ToInt64(pack["downloads"])
        }).Where(pack => Regex.IsMatch(pack.Id, @"\A[A-Za-z0-9]{8}\z")).ToArray();
    }
}

internal static class ServerStatus
{
    internal static string Query(Server server) { string version; return QueryVersion(server,out version); }
    internal static string QueryVersion(Server server,out string version){byte[] icon;return QueryDetails(server,out version,out icon);}
    internal static bool ValidIcon(byte[] b){
        if(b==null||b.Length<33||b.Length>128*1024)return false;
        byte[] header={137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82,0,0,0,64,0,0,0,64};
        return b.Take(header.Length).SequenceEqual(header);
    }
    internal static byte[] StatusIcon(string value){
        const string prefix="data:image/png;base64,";
        if(string.IsNullOrEmpty(value)||!value.StartsWith(prefix,StringComparison.Ordinal)||value.Length>180000)return null;
        try{var bytes=Convert.FromBase64String(value.Substring(prefix.Length));return ValidIcon(bytes)?bytes:null;}catch(FormatException){return null;}
    }
    internal static string QueryDetails(Server server,out string version,out byte[] icon)
    {
        version = ""; icon=null; if (!Preferences.ValidServer(server)) throw new ArgumentException("Endereço de servidor inválido.");
        var destination = MinecraftDns.Resolve(server);
        var watch = Stopwatch.StartNew();
        using (var client = new TcpClient())
        {
            var connection = client.BeginConnect(destination.Host, destination.Port, null, null);
            using (var signal = connection.AsyncWaitHandle)
                if (!signal.WaitOne(3500)) throw new IOException("O servidor demorou para responder.");
            client.EndConnect(connection);
            client.ReceiveTimeout = client.SendTimeout = 3500;
            using (var stream = client.GetStream())
            using (var handshake = new MemoryStream())
            {
                var host = Encoding.UTF8.GetBytes(server.Host);
                WriteVar(handshake, 0);
                WriteVar(handshake, 767);
                WriteVar(handshake, host.Length);
                handshake.Write(host, 0, host.Length);
                handshake.WriteByte((byte)(server.Port >> 8));
                handshake.WriteByte((byte)server.Port);
                WriteVar(handshake, 1);
                WriteVar(stream, (int)handshake.Length);
                handshake.WriteTo(stream);
                stream.Write(new byte[] { 1, 0 }, 0, 2);
                stream.Flush();

                int length = ReadVar(stream);
                if (length < 2 || length > 262144) throw new InvalidDataException("Resposta de status inválida.");
                var payload = ReadExact(stream, length, watch);
                using (var packet = new MemoryStream(payload))
                {
                    if (ReadVar(packet) != 0) throw new InvalidDataException("Resposta de status inválida.");
                    int size = ReadVar(packet);
                    if (size < 0 || size != packet.Length - packet.Position) throw new InvalidDataException("Tamanho de status inválido.");
                    var status = Vanilla.Json(ReadExact(packet, size, watch));
                    object v; if(status.TryGetValue("version",out v)) { object n; if(Vanilla.Object(v).TryGetValue("name",out n)) version=PortalCatalog.Text(n as string,100); }
                    object favicon;if(status.TryGetValue("favicon",out favicon))icon=StatusIcon(favicon as string); var players = Vanilla.Object(status["players"]);
                    return Convert.ToInt32(players["online"]) + "/" + Convert.ToInt32(players["max"]) +
                        " jogadores";
                }
            }
        }
    }

    private static byte[] ReadExact(Stream stream, int length, Stopwatch watch)
    {
        var buffer = new byte[length];
        for (int offset = 0; offset < length;)
        {
            if (watch.ElapsedMilliseconds >= 8000) throw new IOException("O servidor demorou para responder.");
            var size = stream.Read(buffer, offset, length - offset);
            if (size <= 0) throw new EndOfStreamException();
            offset += size;
        }
        return buffer;
    }

    private static void WriteVar(Stream stream, int value)
    {
        while (value >= 128)
        {
            stream.WriteByte((byte)((value & 127) | 128));
            value >>= 7;
        }
        stream.WriteByte((byte)value);
    }

    private static int ReadVar(Stream stream)
    {
        int result = 0;
        for (int shift = 0; shift <= 28; shift += 7)
        {
            int value = stream.ReadByte();
            if (value < 0) throw new EndOfStreamException();
            if (shift == 28 && (value & 240) != 0) throw new InvalidDataException("Número de pacote inválido.");
            result |= (value & 127) << shift;
            if ((value & 128) == 0) return result;
        }
        throw new InvalidDataException("Número de pacote inválido.");
    }
}
