using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static partial class Vanilla
{
    internal const string DefaultVersion = "1.21.1";
    internal const string UserAgent = "RN-Team/Nerd-Launcher/0.33.0 (https://redenerds.com.br)";
    private const string Manifest = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    private static readonly string[] MojangMeta = { "piston-meta.mojang.com" };
    private static readonly string[] MojangData = { "piston-meta.mojang.com", "piston-data.mojang.com", "libraries.minecraft.net", "resources.download.minecraft.net" };
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    internal static Dictionary<string, object> Object(object value)
    {
        var result = value as Dictionary<string, object>;
        if (result == null) throw new InvalidDataException("Objeto ausente nos metadados.");
        return result;
    }

    internal static string Field(Dictionary<string, object> data, string key)
    {
        var value = data[key] as string;
        if (value == null) throw new InvalidDataException("Campo inválido nos metadados: " + key);
        return value;
    }

    internal static Dictionary<string, object> Json(byte[] bytes)
    {
        var serializer = new JavaScriptSerializer { MaxJsonLength = 24 * 1024 * 1024, RecursionLimit = 32 };
        return Object(serializer.DeserializeObject(Utf8.GetString(bytes)));
    }

    private static HttpWebResponse Request(string url, string[] hosts)
    {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 || !hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Fonte de rede não autorizada.");

        var request = (HttpWebRequest)WebRequest.Create(uri);
        request.UserAgent = UserAgent;
        request.AllowAutoRedirect = false;
        request.Timeout = 15000;
        request.ReadWriteTimeout = 20000;
        var response = (HttpWebResponse)request.GetResponse();
        if (response.StatusCode == HttpStatusCode.OK) return response;
        response.Dispose();
        throw new IOException("Resposta inesperada da fonte.");
    }

    internal static byte[] Fetch(string address, string[] hosts, int maximum)
    {
        using (var response = Request(address, hosts))
        using (var input = response.GetResponseStream())
        using (var output = new MemoryStream())
        {
            Copy(input, output, maximum);
            return output.ToArray();
        }
    }

    private static void Copy(Stream input, Stream output, long maximum, CancellationToken token = default(CancellationToken), MicrosoftSession account = null)
    {
        var buffer = new byte[32768];
        long received = 0;
        int read;
        var clock = Stopwatch.StartNew();
        while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
        {
            token.ThrowIfCancellationRequested();
            received += read;
            if (received > maximum || clock.Elapsed > TimeSpan.FromMinutes(maximum > 16L * 1024 * 1024 ? 45 : 10))
                throw new IOException("O download ultrapassou o limite de tamanho ou tempo.");
            output.Write(buffer, 0, read);
        }
    }

    internal static void RejectLinkedPath(string path)
    {
        string full=Path.GetFullPath(path);
        string volume=Path.GetPathRoot(full);
        if(string.IsNullOrEmpty(volume)||volume.StartsWith(@"\\",StringComparison.Ordinal))
            throw new InvalidDataException("Use uma pasta local, sem caminhos de rede.");
        for(string current=full;!string.IsNullOrEmpty(current);current=Path.GetDirectoryName(current)){
            try{
                if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("Vínculo de sistema de arquivos não autorizado.");
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
            if(string.Equals(current,volume,StringComparison.OrdinalIgnoreCase))break;
        }
    }

    internal static string SafePath(string root, string relative)
    {
        if(string.IsNullOrEmpty(relative)||relative.Length>1024||Path.IsPathRooted(relative))
            throw new InvalidDataException("Caminho inválido nos metadados.");
        var parts=relative.Split('/');
        foreach(string part in parts)
            if(part=="."||part==".."||!Regex.IsMatch(part,@"\A[A-Za-z0-9_.+@-]+\z")||part.EndsWith(".",StringComparison.Ordinal)||
                Regex.IsMatch(part,@"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|\z)",RegexOptions.IgnoreCase))
                throw new InvalidDataException("Caminho inválido nos metadados.");
        string prefix=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        string result=Path.GetFullPath(Path.Combine(prefix,Path.Combine(parts)));
        if(!result.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||result.Length<=prefix.Length)
            throw new InvalidDataException("Caminho fora da pasta autorizada.");
        RejectLinkedPath(result);return result;
    }

    internal static void TestSecurePaths()
    {
        string folder=Path.Combine(Path.GetTempPath(),"nerd-path-fixture-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try{
            foreach(string path in new[]{"../outside","a/../b","./a","C:/outside","a\\b","a/CON.txt","a//b","a/file."}){
                ExpectInvalidRuntime(()=>SafePath(folder,path));
            }
            if(SafePath(folder,"lib/deploy/splash@2x.gif")!=Path.Combine(folder,"lib","deploy","splash@2x.gif"))throw new IOException("Nome oficial do Java 8 rejeitado.");
            if(SafePath(folder,"libraries/a.jar")!=Path.Combine(folder,"libraries","a.jar"))throw new IOException("Caminho válido alterado.");
        }finally{Directory.Delete(folder,true);}
    }

    private static bool Valid(string path, string hash, long? size)
    {
        RejectLinkedPath(path); if (!File.Exists(path)) return false;
        using (var file = File.OpenRead(path))
        using (var sha = SHA1.Create())
        {
            if (file.Length > 256L * 1024 * 1024 || size.HasValue && file.Length != size.Value) return false;
            return Hex(sha.ComputeHash(file)) == hash;
        }
    }

    private static void Download(string url, string path, string hash, long? size, string[] hosts, long limit,
        IEnumerable<string> sources = null, CancellationToken token = default(CancellationToken), MicrosoftSession account = null)
    {
        if (!Regex.IsMatch(hash, @"\A[0-9a-f]{40}\z") || size.HasValue && (size.Value < 0 || size.Value > limit))
            throw new InvalidDataException("Tamanho ou hash inválido nos metadados.");
        token.ThrowIfCancellationRequested();
        RejectLinkedPath(path); if (Valid(path, hash, size)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var temp = Path.Combine(Path.GetDirectoryName(path),".nerd-"+Guid.NewGuid().ToString("N")+".part");
        try
        {
            bool available = false;
            if (sources != null)
                foreach (var source in sources)
                {
                    token.ThrowIfCancellationRequested();
                    if (!File.Exists(source)) continue;
                    var length = new FileInfo(source).Length;
                    if (length > limit || size.HasValue && length != size.Value) continue;
                    using (var input = File.OpenRead(source))
                    using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                        Copy(input, file, size ?? limit, token);
                    if (Valid(temp, hash, size)) { available = true; break; }
                }
            if (!available)
            {
                using (var response = Request(url, hosts))
                using (var input = response.GetResponseStream())
                using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    Copy(input, file, size ?? limit, token);
                if (!Valid(temp, hash, size)) throw new IOException("A verificação de integridade falhou em " + Path.GetFileName(path));
            }
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static void Artifact(Dictionary<string, object> spec, string path, string[] existing, string relative, CancellationToken token)
    {
        Download(Field(spec, "url"), path, Field(spec, "sha1"),
            Convert.ToInt64(spec["size"], CultureInfo.InvariantCulture), MojangData, 256L * 1024 * 1024,
            existing.Select(dir => SafePath(dir, relative)), token);
    }

    private static bool WindowsLibrary(Dictionary<string, object> library)
    {
        object raw;
        if (!library.TryGetValue("rules", out raw)) return true;
        var allowed = false;
        foreach (var item in (object[])raw)
        {
            var rule = Object(item);
            if (rule.ContainsKey("features")) continue;
            object os;
            if (rule.TryGetValue("os", out os))
            {
                var system = Object(os);
                object value;
                if (system.TryGetValue("name", out value) && (string)value != "windows") continue;
                if (system.TryGetValue("arch", out value) &&
                    (string)value != "x86_64" && (string)value != "amd64") continue;
                if (system.ContainsKey("version")) continue;
            }
            allowed = Field(rule, "action") == "allow";
        }
        return allowed;
    }

    internal static ProcessStartInfo Prepare(string root, string name, int memory, string java, Action<string> report,
        string instanceId = null, string gameVersion = DefaultVersion, CancellationToken token = default(CancellationToken), MicrosoftSession account = null, string loader = null, string loaderVersion = null)
    {
        if (!Regex.IsMatch(name, @"\A[A-Za-z0-9_]{3,16}\z") || memory < 1024 || memory > 16384)
            throw new ArgumentException("Escolha um apelido válido e RAM entre 1024 e 16384 MiB.");
        if (!Supports(gameVersion)||!CompatibleLoader(loader,gameVersion,loaderVersion)) throw new ArgumentException("Versão ou loader incompatível.");
        if (!Environment.Is64BitOperatingSystem)
            throw new ArgumentException("É necessário um sistema Windows x64.");
        if (root.Contains(";")) throw new IOException("A pasta do launcher contém ponto e vírgula.");
        if (instanceId != null && !Regex.IsMatch(instanceId, @"\A[a-f0-9]{32}\z")) throw new ArgumentException("Identificador de instância inválido.");
        Directory.CreateDirectory(root);
        using (var gate = new FileStream(SafePath(root, "installation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            return PrepareLocked(root, name, memory, java, report, instanceId, gameVersion, token, account,loader,loaderVersion);
    }

    private static ProcessStartInfo PrepareLocked(string root, string name, int memory, string java, Action<string> report,
        string instanceId, string gameVersion, CancellationToken token, MicrosoftSession account,string loader,string loaderVersion)
    {
        var existing = new string[0];
        report("Lendo a versão " + gameVersion + ".");
        var details = ReadMetadata(root, gameVersion, existing, token);
        var runtime = Object(details["javaVersion"]);
        int major = Convert.ToInt32(runtime["majorVersion"], CultureInfo.InvariantCulture);
        if (ManagedJavaPath(root,java)||JavaMajor(java)!=major)java=null;
        if(string.IsNullOrEmpty(java))java=ManagedJava(root,Field(runtime,"component"),major,report,token);else{RejectLinkedPath(java);report("Usando Java externo selecionado. O runtime externo não é validado pelo manifesto Mojang.");}
        var id = account == null ? OfflineId(name) : account.Id;
        string game=SafePath(root,"instances/"+gameVersion+"/"+(instanceId??id));
        Directory.CreateDirectory(game);
        string natives=SafePath(root,"natives/"+gameVersion);
        Directory.CreateDirectory(natives);
        report("Verificando o cliente e as bibliotecas de " + gameVersion + ".");
        var client=SafePath(root,gameVersion+".jar");
        Artifact(Object(Object(details["downloads"])["client"]), client, existing, "versions/" + gameVersion + "/" + gameVersion + ".jar", token);
        var classpath = PrepareLibraries(details, root, natives, existing, token);
        LoaderProfile modded=null; if(!string.IsNullOrEmpty(loader)){modded=ForgeFamily(loader)?PrepareForgeLoader(root,gameVersion,loader,loaderVersion,java,client,Path.Combine(root,gameVersion+".json"),report,token):PrepareLoader(root,gameVersion,loader,loaderVersion,report,token);classpath=MergeLoaderLibraries(classpath,modded.Libraries);Directory.CreateDirectory(Path.Combine(game,"mods"));} classpath.Add(client);

        var assets = Path.Combine(root, "assets");
        var index = Object(details["assetIndex"]);
        var indexId = Field(index, "id");
        string relativeIndex = "assets/indexes/" + indexId + ".json";
        var indexPath = SafePath(root, relativeIndex);
        if (Convert.ToInt64(index["size"], CultureInfo.InvariantCulture) > 16 * 1024 * 1024)
            throw new IOException("O índice de recursos é grande demais.");
        Artifact(index, indexPath, existing, relativeIndex, token);
        var objects = Object(Json(File.ReadAllBytes(indexPath))["objects"]).Values.Select(Object)
            .GroupBy(spec => Field(spec, "hash")).Select(group => group.First()).ToArray();
        int done = 0;
        report("Verificando recursos do jogo (0/" + objects.Length + ").");
        Parallel.ForEach(objects, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = token }, spec =>
        {
            var hash = Field(spec, "hash");
            if (!Regex.IsMatch(hash, @"\A[0-9a-f]{40}\z")) throw new IOException("Identificador de recurso inválido.");
            var suffix = hash.Substring(0, 2) + "/" + hash;
            var relative = "assets/objects/" + suffix;
            Download("https://resources.download.minecraft.net/" + suffix, SafePath(root, relative), hash,
                Convert.ToInt64(spec["size"], CultureInfo.InvariantCulture), MojangData, 64L * 1024 * 1024,
                existing.Select(dir => SafePath(dir, relative)), token);
            int count = Interlocked.Increment(ref done);
            if (count % 250 == 0 || count == objects.Length) report("Recursos verificados: " + count + "/" + objects.Length + ".");
        });

        var args = new List<string> { "-Xmx" + memory + "M", "-Dlog4j2.formatMsgNoLookups=true",
            "-Dminecraft.launcher.brand=NerdLauncher", "-Dminecraft.launcher.version=0.33.0",
            "-Djava.library.path=" + natives, "-Djna.tmpdir=" + natives,
            "-Dorg.lwjgl.system.SharedLibraryExtractPath=" + natives, "-Dio.netty.native.workdir=" + natives };
        if (major >= 25) { args.Add("--enable-native-access=ALL-UNNAMED"); args.Add("--sun-misc-unsafe-memory-access=allow"); }
        object raw;
        if (details.TryGetValue("logging", out raw))
        {
            var log = Object(Object(Object(raw)["client"])["file"]);
            var relative = "assets/log_configs/" + Field(log, "id");
            var target = SafePath(root, relative);
            Artifact(log, target, existing, relative, token);
            args.Add("-Dlog4j.configurationFile=" + new Uri(target).AbsoluteUri);
        }
        if(modded!=null)args.AddRange(modded.Jvm); args.AddRange(new[] { "-cp", string.Join(";", classpath), modded==null?"net.minecraft.client.main.Main":modded.Main,
            "--username", name, "--version", modded==null?gameVersion:modded.Id, "--gameDir", game, "--assetsDir", assets,
            "--assetIndex", indexId, "--uuid", id, "--accessToken", account == null ? "0" : account.AccessToken, "--versionType", "release" });
        var modern = details.ContainsKey("arguments") ? (object[])Object(details["arguments"])["game"] : new object[0];
        if (modern.Length == 0 || modern.Contains("--userType")) args.AddRange(new[] { "--userType", account == null ? "legacy" : "msa" });
        if (modern.Contains("--clientId")) args.AddRange(new[] { "--clientId", account == null ? "" : MicrosoftAuth.ClientId });
        if (modern.Contains("--xuid")) args.AddRange(new[] { "--xuid", "" });

        if(modded!=null)args.AddRange(modded.Game); var start = new ProcessStartInfo(java, string.Join(" ", args.Select(Quote))) {
            WorkingDirectory = game, UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (string variable in new[] { "_JAVA_OPTIONS", "JAVA_TOOL_OPTIONS", "JDK_JAVA_OPTIONS" })
            start.EnvironmentVariables.Remove(variable);
        token.ThrowIfCancellationRequested();
        if (!InstanceServers.Seed(root, game))
            report("Não foi possível adicionar os endereços à lista Multiplayer existente. Eles estão disponíveis na aba Servidores.");
        AtomicText(Path.Combine(game, "nerd-installed.txt"), gameVersion+(modded==null?"":"|"+loader+"|"+loaderVersion));
        return start;
    }

    internal static string Quote(string value)
    {
        // Windows CommandLineToArgvW quoting, including backslashes before quotes and at the end.
        return "\"" + Regex.Replace(value, "(\\\\*)(\"|$)", match =>
        {
            var slash = match.Groups[1].Value;
            return slash + slash + (match.Groups[2].Success && match.Groups[2].Value.Length != 0 ? "\\\"" : "");
        }) + "\"";
    }

    internal static string OfflineId(string name)
    {
        using (var md5 = MD5.Create())
        {
            var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
            bytes[6] = (byte)((bytes[6] & 15) | 48);
            bytes[8] = (byte)((bytes[8] & 63) | 128);
            return Hex(bytes);
        }
    }

    private static string Hex(byte[] bytes)
    {
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }

    // The official jlink image may omit OS_ARCH. Read the PE machine and optional header
    // rather than assuming that metadata field is present or executing an untrusted Java.
    private static bool JavaExecutableX64(string path){
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))using(var reader=new BinaryReader(stream)){
            if(stream.Length<256||reader.ReadUInt16()!=0x5a4d)return false;
            stream.Position=0x3c;int pe=reader.ReadInt32();if(pe<64||pe>1024*1024||pe>stream.Length-26)return false;
            stream.Position=pe;if(reader.ReadUInt32()!=0x00004550||reader.ReadUInt16()!=0x8664)return false;
            stream.Position=pe+20;int optional=reader.ReadUInt16();int flags=reader.ReadUInt16();
            return optional>=112&&pe+24L+optional<=stream.Length&&(flags&2)!=0&&(flags&0x2000)==0&&reader.ReadUInt16()==0x20b;
        }
    }
    private static int ParseJavaRelease(string text){
        var versions=Regex.Matches(text,@"(?m)^JAVA_VERSION=""(?:1\.)?([0-9]{1,2})(?:[._+\-][A-Za-z0-9._+\-]+)?""\r?$");
        if(versions.Count!=1)return 0;
        var arch=Regex.Matches(text,@"(?mi)^OS_ARCH\s*=[^\r\n]*");
        if(arch.Count>1||arch.Count==1&&!Regex.IsMatch(arch[0].Value,@"\AOS_ARCH=""(?:x86_64|amd64|x64)""\z",RegexOptions.IgnoreCase))return 0;
        int major;return int.TryParse(versions[0].Groups[1].Value,out major)&&major>=8&&major<=99?major:0;
    }
    internal static int JavaMajor(string path){
        try{
            if(string.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path)||!string.Equals(Path.GetFileName(path),"java.exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return 0;
            RejectLinkedPath(path);
            var parent=Directory.GetParent(Path.GetDirectoryName(path));if(parent==null)return 0;
            string release=Path.Combine(parent.FullName,"release");RejectLinkedPath(release);
            if(!File.Exists(release)||new FileInfo(release).Length>65536||!JavaExecutableX64(path))return 0;
            return ParseJavaRelease(File.ReadAllText(release));
        }catch(IOException){return 0;}catch(UnauthorizedAccessException){return 0;}catch(ArgumentException){return 0;}catch(System.Security.SecurityException){return 0;}
    }
    internal static void TestJavaDetection(){
        string dir=Path.Combine(Path.GetTempPath(),"nerd-java-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Path.Combine(dir,"bin"));
        string java=Path.Combine(dir,"bin","java.exe"),release=Path.Combine(dir,"release");
        try{
            // Non-executable synthetic PE fixture; it is never started.
            byte[] pe=new byte[512];using(var m=new MemoryStream(pe))using(var w=new BinaryWriter(m)){w.Write((ushort)0x5a4d);m.Position=0x3c;w.Write(128);m.Position=128;w.Write((uint)0x00004550);w.Write((ushort)0x8664);m.Position=148;w.Write((ushort)240);w.Write((ushort)2);w.Write((ushort)0x20b);}
            File.WriteAllBytes(java,pe);File.WriteAllText(release,"JAVA_VERSION=\"21.0.13.1\"\nMODULES=\"java.base\"\n");
            if(JavaMajor(java)!=21)throw new IOException("Official Java without OS_ARCH rejected.");
            File.WriteAllText(release,"JAVA_VERSION=\"1.8.0_462\"\r\nOS_ARCH=\"amd64\"\r\n");if(JavaMajor(java)!=8)throw new IOException("Java 8 detection failed.");
            File.WriteAllText(release,"JAVA_VERSION=\"17.0.17\"\nOS_ARCH=\"x86\"\n");if(JavaMajor(java)!=0)throw new IOException("Conflicting architecture accepted.");
            File.WriteAllText(release,"JAVA_VERSION=\"21.0.13.1\"\n");pe[132]=0x4c;pe[133]=0x01;File.WriteAllBytes(java,pe);if(JavaMajor(java)!=0)throw new IOException("32-bit PE accepted.");
            pe[132]=0x64;pe[133]=0xaa;File.WriteAllBytes(java,pe);if(JavaMajor(java)!=0)throw new IOException("ARM64 PE accepted.");
            pe[132]=0x64;pe[133]=0x86;File.WriteAllBytes(java,pe);File.WriteAllText(release,"JAVA_VERSION=\"21\"\nJAVA_VERSION=\"17\"\n");if(JavaMajor(java)!=0)throw new IOException("Conflicting Java versions accepted.");
            File.WriteAllText(release,"JAVA_VERSION=\"21\"\n");File.WriteAllBytes(java,new byte[]{77,90});if(JavaMajor(java)!=0)throw new IOException("Truncated PE accepted.");
        }finally{Directory.Delete(dir,true);}
    }

    internal static string FindJava(int major = 0)
    {
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').ToList();
        var home = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(home)) paths.Insert(0, Path.Combine(home, "bin"));
        foreach (var installation in LocalInstalls())
        {
            foreach (var component in new[] { "java-runtime-delta", "java-runtime-gamma", "java-runtime-epsilon",
                "java-runtime-gamma-snapshot", "java-runtime-beta", "java-runtime-alpha", "jre-legacy", "Jre_21" })
            {
                paths.Add(Path.Combine(installation, "java", component, "bin"));
                paths.Add(Path.Combine(installation, "runtime", component, "windows-x64", component, "bin"));
            }
        }
        foreach (var vendor in new[] { "Eclipse Adoptium", "Java", "Microsoft", "Zulu" })
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), vendor);
            try
            {
                if (Directory.Exists(folder))
                    paths.AddRange(Directory.GetDirectories(folder).Select(dir => Path.Combine(dir, "bin")));
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
        foreach (var dir in paths)
        {
            try
            {
                var path = Path.Combine(dir.Trim('"'), "java.exe");
                int actual = JavaMajor(path);
                if (actual >= 8 && (major == 0 || major == actual)) return path;
            }
            catch (ArgumentException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
        return "";
    }
}
