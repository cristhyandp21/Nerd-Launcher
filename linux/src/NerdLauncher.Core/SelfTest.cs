using System.IO.Compression;
using System.Text.Json.Nodes;
using NerdLauncher.Core.Auth;
using NerdLauncher.Core.Game;
using NerdLauncher.Core.IO;
using NerdLauncher.Core.Net;
using NerdLauncher.Core.Platform;
using NerdLauncher.Core.Profiles;

namespace NerdLauncher.Core;

/// <summary>
/// Autotestes offline do núcleo (mesma ideia dos Test* do Windows). Rodam com "nerd-launcher --self-test"
/// no Ubuntu do usuário, sem SDK, e também pelos testes xUnit.
/// </summary>
public static class SelfTest
{
    static readonly (string Name, Action Run)[] CoreTests =
    {
        ("Caminhos seguros", SecurePaths),
        ("Links simbólicos recusados", SymlinkRejected),
        ("Regras de bibliotecas Linux", LibraryRules),
        ("Natives .so extraídos", NativeExtraction),
        ("Detecção de Java (ELF x86-64)", JavaDetection),
        ("Integridade do runtime", RuntimeIntegrity),
        ("Cache protegido (AES-GCM)", ProtectedCache),
        ("Chave local com permissão 0600", KeyPermissions),
        ("Sessão Microsoft cifrada", SessionRoundTrip),
        ("Callback OAuth", OAuthCallback),
        ("Loaders e Maven", Loaders),
        ("profiles.json compatível com Windows", ProfilesCompat),
        ("Instância única (flock)", SingleInstance),
        ("Comando de lançamento", LaunchCommand),
    };

    /// <summary>Autotestes do núcleo + os da importação de outros launchers (Import/ImportSelfTest.cs).</summary>
    public static readonly (string Name, Action Run)[] All = CoreTests.Concat(Import.ImportSelfTest.All).ToArray();

    public static int Run(Action<string> log)
    {
        int failed = 0;
        foreach (var (name, run) in All)
        {
            try { run(); log("OK    " + name); }
            catch (Exception ex) { failed++; log("FALHA " + name + ": " + ex.GetType().Name + ": " + ex.Message); }
        }
        log(failed == 0 ? "Todos os " + All.Length + " autotestes passaram." : failed + " de " + All.Length + " autotestes falharam.");
        return failed;
    }

    static string TempDir(string tag) { var d = Path.Combine(Path.GetTempPath(), "nerd-" + tag + "-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }
    static void Check(bool ok, string message) { if (!ok) throw new IOException(message); }
    static void Rejects(Action a, string message)
    {
        try { a(); } catch (InvalidDataException) { return; } catch (IOException) { return; }
        throw new IOException(message);
    }

    static void SecurePaths()
    {
        var d = TempDir("path");
        try
        {
            foreach (var p in new[] { "../outside", "a/../b", "./a", "/etc/passwd", "C:/outside", "a\\b", "a/CON.txt", "a//b", "a/file.", "a/b:c" })
                Rejects(() => SafeFs.SafePath(d, p), "Caminho perigoso aceito: " + p);
            Check(SafeFs.SafePath(d, "lib/deploy/splash@2x.gif") == Path.Combine(d, "lib", "deploy", "splash@2x.gif"), "Nome oficial do Java 8 rejeitado.");
            Check(SafeFs.SafePath(d, "libraries/a.jar") == Path.Combine(d, "libraries", "a.jar"), "Caminho válido alterado.");
            Check(!SafeFs.SafePath(d, "x/y.jar").Contains('\\'), "Separador do Windows no caminho Linux.");
        }
        finally { Directory.Delete(d, true); }
    }

    static void SymlinkRejected()
    {
        var d = TempDir("link"); var outside = TempDir("outside");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(d, "libraries"), outside);
            Rejects(() => SafeFs.SafePath(d, "libraries/evil.jar"), "Link simbólico dentro da raiz aceito.");
        }
        finally { Directory.Delete(d, true); Directory.Delete(outside, true); }
    }

    static JsonObject Lib(string json) => (JsonObject)JsonNode.Parse(json)!;

    static void LibraryRules()
    {
        Check(GameInstaller.LinuxLibrary(Lib("{\"name\":\"a:b:1\"}")), "Biblioteca sem regras recusada.");
        Check(GameInstaller.LinuxLibrary(Lib("{\"rules\":[{\"action\":\"allow\",\"os\":{\"name\":\"linux\"}}]}")), "Regra linux recusada.");
        Check(!GameInstaller.LinuxLibrary(Lib("{\"rules\":[{\"action\":\"allow\",\"os\":{\"name\":\"windows\"}}]}")), "Biblioteca Windows aceita no Linux.");
        Check(!GameInstaller.LinuxLibrary(Lib("{\"rules\":[{\"action\":\"allow\"},{\"action\":\"disallow\",\"os\":{\"name\":\"linux\"}}]}")), "Disallow linux ignorado.");
        Check(GameInstaller.LinuxLibrary(Lib("{\"rules\":[{\"action\":\"allow\"},{\"action\":\"disallow\",\"os\":{\"name\":\"osx\"}}]}")), "Disallow osx aplicado no Linux.");
        Check(GameInstaller.ForeignNative("org.lwjgl:lwjgl:3.3.3:natives-linux-arm64"), "Native arm64 aceito em x64.");
        Check(GameInstaller.ForeignNative("org.lwjgl:lwjgl:3.3.3:natives-windows"), "Native Windows aceito no Linux.");
        Check(!GameInstaller.ForeignNative("org.lwjgl:lwjgl:3.3.3:natives-linux"), "Native linux x64 recusado.");
    }

    static void NativeExtraction()
    {
        var d = TempDir("natives");
        try
        {
            var zipPath = Path.Combine(d, "n.jar");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var name in new[] { "liblwjgl64.so", "lwjgl.dll", "META-INF/MANIFEST.MF", "META-INF/evil.so", "../escape.so" })
                    using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write("fixture");
            }
            var outDir = Path.Combine(d, "out"); Directory.CreateDirectory(outDir);
            GameInstaller.ExtractNatives(zipPath, outDir, CancellationToken.None);
            var names = Directory.GetFiles(outDir).Select(Path.GetFileName).OrderBy(x => x).ToArray();
            Check(names.SequenceEqual(new[] { "escape.so", "liblwjgl64.so" }), "Extração de natives inesperada: " + string.Join(",", names));
            Check(!File.Exists(Path.Combine(d, "escape.so")), "Zip slip aceito.");
        }
        finally { Directory.Delete(d, true); }
    }

    static byte[] Elf(byte machine)
    {
        var b = new byte[128]; b[0] = 0x7f; b[1] = (byte)'E'; b[2] = (byte)'L'; b[3] = (byte)'F'; b[4] = 2; b[5] = 1; b[16] = 2; b[18] = machine; return b;
    }

    static void JavaDetection()
    {
        var d = TempDir("java"); Directory.CreateDirectory(Path.Combine(d, "bin"));
        var java = Path.Combine(d, "bin", "java"); var release = Path.Combine(d, "release");
        try
        {
            File.WriteAllBytes(java, Elf(0x3e));
            File.WriteAllText(release, "JAVA_VERSION=\"21.0.13.1\"\nMODULES=\"java.base\"\n");
            Check(JavaRuntime.JavaMajor(java) == 21, "Java oficial sem OS_ARCH recusado.");
            File.WriteAllText(release, "JAVA_VERSION=\"1.8.0_462\"\nOS_ARCH=\"amd64\"\n"); Check(JavaRuntime.JavaMajor(java) == 8, "Java 8 não detectado.");
            File.WriteAllText(release, "JAVA_VERSION=\"17.0.17\"\nOS_ARCH=\"aarch64\"\n"); Check(JavaRuntime.JavaMajor(java) == 0, "Arquitetura conflitante aceita.");
            File.WriteAllText(release, "JAVA_VERSION=\"21\"\n");
            File.WriteAllBytes(java, Elf(0xb7)); Check(JavaRuntime.JavaMajor(java) == 0, "ELF ARM64 aceito.");
            File.WriteAllBytes(java, new byte[] { 0x4d, 0x5a }); Check(JavaRuntime.JavaMajor(java) == 0, "Executável truncado aceito.");
            File.WriteAllBytes(java, Elf(0x3e)); File.WriteAllText(release, "JAVA_VERSION=\"21\"\nJAVA_VERSION=\"17\"\n"); Check(JavaRuntime.JavaMajor(java) == 0, "Versões conflitantes aceitas.");
            // Link de sistema (como /usr/bin/java -> alternatives) deve ser resolvido.
            File.WriteAllText(release, "JAVA_VERSION=\"21\"\n");
            var linkDir = Path.Combine(d, "usrbin"); Directory.CreateDirectory(linkDir);
            File.CreateSymbolicLink(Path.Combine(linkDir, "java"), java);
            Check(JavaRuntime.JavaMajor(Path.Combine(linkDir, "java")) == 21, "Link do Java do sistema não resolvido.");
            Check(JavaRuntime.JavaMajor(Path.Combine(d, "bin", "java.exe")) == 0, "java.exe aceito no Linux.");
        }
        finally { Directory.Delete(d, true); }
    }

    static void RuntimeIntegrity()
    {
        var d = TempDir("runtime"); Directory.CreateDirectory(Path.Combine(d, "bin"));
        try
        {
            var file = Path.Combine(d, "bin", "java");
            var fixture = System.Text.Encoding.UTF8.GetBytes("not an executable; integrity fixture");
            File.WriteAllBytes(file, fixture);
            var hash = SafeFs.Hex(System.Security.Cryptography.SHA1.HashData(fixture));
            JsonObject Files() => new()
            {
                ["bin"] = new JsonObject { ["type"] = "directory" },
                ["bin/java"] = new JsonObject { ["type"] = "file", ["executable"] = true, ["downloads"] = new JsonObject { ["raw"] = new JsonObject { ["sha1"] = hash, ["size"] = fixture.Length, ["url"] = "https://piston-data.mojang.com/fixture" } } }
            };
            JavaRuntime.VerifyFixture(d, Files());
            File.WriteAllText(file, "changed"); Rejects(() => JavaRuntime.VerifyFixture(d, Files()), "Arquivo alterado aceito.");
            File.WriteAllBytes(file, fixture);
            var extra = Path.Combine(d, "bin", "unexpected.so"); File.WriteAllText(extra, "x");
            Rejects(() => JavaRuntime.VerifyFixture(d, Files()), "Arquivo extra aceito.");
            File.Delete(extra); JavaRuntime.VerifyFixture(d, Files());
            var withLink = Files(); withLink["bin/link"] = new JsonObject { ["type"] = "link", ["target"] = "../../outside" };
            Rejects(() => JavaRuntime.VerifyFixture(d, withLink), "Link para fora do runtime aceito.");
            Check(JavaRuntime.IsManaged(d, Path.Combine(d, "runtime", "x", "bin", "java")) && !JavaRuntime.IsManaged(d, file), "Identificação de runtime incorreta.");
        }
        finally { Directory.Delete(d, true); }
    }

    static void ProtectedCache()
    {
        var d = TempDir("cache");
        try
        {
            var protector = new LocalProtector(Path.Combine(d, "config"));
            var cache = new TrustedCache(Path.Combine(d, "data"), protector);
            var data = System.Text.Encoding.UTF8.GetBytes("fixture");
            const string key = "https:fixture\nhttps://piston-meta.mojang.com/fixture";
            cache.Write(key, data, 1024);
            Check(cache.Read(key, 1024)!.SequenceEqual(data), "Cache protegido não recuperado.");
            Check(cache.Fetch("fixture", "https://piston-meta.mojang.com/fixture", new[] { "piston-meta.mojang.com" }, 1024, CancellationToken.None).GetAwaiter().GetResult().SequenceEqual(data), "Cache offline não reutilizado.");
            var dir = Path.Combine(d, "data", "trusted-cache");
            var source = Directory.GetFiles(dir).Single();
            File.Copy(source, Path.Combine(dir, SafeFs.Hex(System.Security.Cryptography.SHA256.HashData(SafeFs.Utf8.GetBytes("other"))) + ".dat"));
            Rejects(() => cache.Read("other", 1024), "Cache de outro propósito aceito.");
            var corrupt = File.ReadAllBytes(source); corrupt[^3] ^= 1; File.WriteAllBytes(source, corrupt);
            Rejects(() => cache.Read(key, 1024), "Cache adulterado aceito.");
            Check(cache.Read("absent", 1024) == null, "Cache ausente incorreto.");
            Check(cache.Reset() && cache.Read(key, 1024) == null, "Revalidação de cache inválida.");
            // Outra chave (outra máquina/usuário) não abre.
            var other = new LocalProtector(Path.Combine(d, "config2"));
            Rejects(() => { try { other.Unprotect(protector.Protect(data, "p"), "p"); } catch (System.Security.Cryptography.CryptographicException) { throw new InvalidDataException(); } }, "Chave diferente abriu o conteúdo.");
        }
        finally { Directory.Delete(d, true); }
    }

    static void KeyPermissions()
    {
        var d = TempDir("perm");
        try
        {
            _ = new LocalProtector(d);
            var mode = File.GetUnixFileMode(Path.Combine(d, "local.key"));
            Check(mode == (UnixFileMode.UserRead | UnixFileMode.UserWrite), "Permissão da chave: " + mode);
            Check(File.GetUnixFileMode(d) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute), "Permissão da pasta de configuração incorreta.");
        }
        finally { Directory.Delete(d, true); }
    }

    static void SessionRoundTrip()
    {
        var d = TempDir("session");
        try
        {
            var store = new SessionStore(d, new LocalProtector(Path.Combine(d, "cfg")));
            var a = new MinecraftAccount { Name = "Nerd_Player", Id = new string('a', 32), AccessToken = "synthetic.token", RefreshToken = "synthetic-refresh", Expires = DateTime.UtcNow.AddHours(1) };
            store.Save(a);
            var raw = File.ReadAllText(Path.Combine(d, "microsoft-session.dat"));
            Check(!raw.Contains("synthetic"), "Token salvo em texto puro.");
            Check(File.GetUnixFileMode(Path.Combine(d, "microsoft-session.dat")) == (UnixFileMode.UserRead | UnixFileMode.UserWrite), "Sessão sem permissão 0600.");
            var b = store.Load();
            Check(b != null && b.Name == a.Name && b.AccessToken == a.AccessToken && b.RefreshToken == a.RefreshToken, "Sessão não recuperada.");
            store.Clear(); Check(store.Load() == null, "Sessão não apagada.");
        }
        finally { Directory.Delete(d, true); }
    }

    static void OAuthCallback()
    {
        const string state = "synthetic-state"; const int port = 12345;
        var prefix = "GET /?state=" + state + "&"; var suffix = " HTTP/1.1\r\nHost: localhost:12345\r\n\r\n";
        Check(MicrosoftAuth.ParseCallback(prefix + "code=synthetic-code" + suffix, port, state, out var code, out var error) && code == "synthetic-code" && error == null, "Callback válido rejeitado.");
        foreach (var req in new[] { prefix + "code=a&code=b" + suffix, prefix + "code=a&error=denied" + suffix, prefix + "code=a&state=other" + suffix,
            prefix + "code=a" + suffix.Replace("localhost:12345", "example.com"), prefix + "code=a" + suffix.TrimEnd('\r', '\n'),
            prefix + "code=a" + suffix.Replace("\r\n\r\n", "\r\nTransfer-Encoding: chunked\r\n\r\n"), "GET //localhost:12345/?state=" + state + "&code=a" + suffix })
            Check(!MicrosoftAuth.ParseCallback(req, port, state, out _, out _), "Callback ambíguo aceito.");
    }

    static void Loaders()
    {
        Check(Versions.CompatibleLoader("forge", "1.20.1", "47.4.10") && !Versions.CompatibleLoader("forge", "1.21.1", "47.4.10"), "Regra Forge incorreta.");
        Check(!Versions.LoaderSelection("fabric", "../../x") && Versions.LoaderSelection("quilt", "0.28.1") && Versions.LoaderSelection(null, null), "Validação de loader incorreta.");
        Check(LoaderProfiles.MavenPath("net.fabricmc:intermediary:1.21.1") == "net/fabricmc/intermediary/1.21.1/intermediary-1.21.1.jar", "Caminho Maven incorreto.");
        Check(Versions.LinuxSupportsLoader("fabric") && Versions.LinuxSupportsLoader(null) && Versions.LinuxSupportsLoader("forge") && Versions.LinuxSupportsLoader("neoforge") && !Versions.LinuxSupportsLoader("liteloader"), "Suporte a loaders no Linux incorreto.");
        ForgeFamilyChecks();
        var merged = LoaderProfiles.MergeLibraries(
            new List<string> { "/r/libraries/org/ow2/asm/asm/9.3/asm-9.3.jar", "/r/libraries/com/x/y/1/y-1.jar" },
            new List<string> { "/r/libraries/org/ow2/asm/asm/9.6/asm-9.6.jar" });
        Check(merged.SequenceEqual(new[] { "/r/libraries/org/ow2/asm/asm/9.6/asm-9.6.jar", "/r/libraries/com/x/y/1/y-1.jar" }), "Mescla de bibliotecas do loader incorreta: " + string.Join(",", merged));
    }

    static void ForgeFamilyChecks()
    {
        var D = "$";
        Check(ForgeLoaders.ProfileId("forge", "1.20.1", "47.4.29") == "1.20.1-forge-47.4.29" && ForgeLoaders.ProfileId("neoforge", "1.21.1", "21.1.268") == "neoforge-21.1.268", "Id de perfil Forge/NeoForge incorreto.");
        Check(ForgeLoaders.InstallerUrl("forge", "1.20.1", "47.4.29") == "https://maven.minecraftforge.net/net/minecraftforge/forge/1.20.1-47.4.29/forge-1.20.1-47.4.29-installer.jar", "URL do instalador Forge incorreta.");
        Check(ForgeLoaders.InstallerUrl("neoforge", "1.21.1", "21.1.268") == "https://maven.neoforged.net/releases/net/neoforged/neoforge/21.1.268/neoforge-21.1.268-installer.jar", "URL do instalador NeoForge incorreta.");
        Check(ForgeLoaders.ProcessorPath("de.oceanlabs.mcp:mcp_config:1.20.1-20230612.114412@zip") == "de/oceanlabs/mcp/mcp_config/1.20.1-20230612.114412/mcp_config-1.20.1-20230612.114412.zip", "Caminho @zip incorreto.");
        Check(ForgeLoaders.InstallerArguments("/i.jar", "/x").SequenceEqual(new[] { "-Djava.awt.headless=true", "-jar", "/i.jar", "--installClient", "/x" }), "Argumentos do instalador incorretos.");
        var flags = new System.Text.Json.Nodes.JsonArray("-DlibraryDirectory=" + D + "{library_directory}", "-p", D + "{library_directory}/a/a.jar" + D + "{classpath_separator}" + D + "{library_directory}/b/b.jar",
            "-DignoreList=client-extra," + D + "{version_name}.jar", "--add-modules", "ALL-MODULE-PATH");
        var jvm = ForgeLoaders.ExpandJvm(flags, "/home/u/libs", "1.21.1");
        Check(jvm[2] == "/home/u/libs/a/a.jar:/home/u/libs/b/b.jar" && jvm[3] == "-DignoreList=client-extra,1.21.1.jar" && jvm.All(x => !x.Contains(D + "{") && !x.Contains(';')), "Expansão de argumentos JVM incorreta: " + string.Join(" ", jvm));
        Rejects(() => ForgeLoaders.ExpandJvm(new System.Text.Json.Nodes.JsonArray("-Dx=" + D + "{natives_directory}"), "/l", "v"), "Variável desconhecida aceita nos argumentos JVM.");
        Rejects(() => ForgeLoaders.GameArguments(new System.Text.Json.Nodes.JsonArray("--x", D + "{auth_player_name}")), "Variável aceita nos argumentos de jogo.");
        var xml = SafeFs.Utf8.GetBytes("<metadata><versioning><versions><version>1.20.1-47.4.28</version><version>1.20.1-47.4.29</version><version>1.21.1-52.0.1</version><version>1.20.1-46.0.1</version></versions></versioning></metadata>");
        var list = ForgeLoaders.ParseVersions("forge", "1.20.1", xml);
        Check(list.SequenceEqual(new[] { "47.4.29", "47.4.28" }), "Lista de versões Forge incorreta: " + string.Join(",", list));
        var neo = ForgeLoaders.ParseVersions("neoforge", "1.21.1", SafeFs.Utf8.GetBytes("<metadata><versioning><versions><version>21.1.1-beta</version><version>21.1.268</version><version>21.4.1</version></versions></versioning></metadata>"));
        Check(neo.SequenceEqual(new[] { "21.1.268", "21.1.1-beta" }), "Lista de versões NeoForge incorreta: " + string.Join(",", neo));
        Check(ForgeLoaders.ParseVersions("forge", "1.21.1", xml).Length == 0, "Forge fora da 1.20.1 listado.");
        Rejects(() => ForgeLoaders.ParseVersions("forge", "1.20.1", SafeFs.Utf8.GetBytes("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><metadata>&e;</metadata>")), "DTD aceita no maven-metadata.xml.");
    }

    static void ProfilesCompat()
    {
        var d = TempDir("profiles");
        try
        {
            var path = Path.Combine(d, "profiles.json");
            // Trecho no formato gerado pelo JavaScriptSerializer do Windows.
            File.WriteAllText(path, "{\"Nickname\":\"Michel\",\"AccountMode\":\"offline\",\"CloseBehavior\":\"ask\",\"AutoUpdateCheck\":false,\"PrivacyAcknowledged\":true,\"PrivacyRevision\":3,\"BackgroundNetwork\":false,\"AllowAvatarLookup\":false,\"LastPlayedInstanceId\":\"0123456789abcdef0123456789abcdef\",\"Java\":\"\",\"Memory\":4096,\"Instances\":[{\"GameVersion\":\"1.20.1\",\"Loader\":\"forge\",\"LoaderVersion\":\"47.4.10\",\"Id\":\"0123456789abcdef0123456789abcdef\",\"PackProjectId\":null,\"PackReleaseId\":null,\"PackVersion\":null,\"PackProvider\":null,\"SkippedClientVisuals\":0,\"Name\":\"Modpack\",\"Memory\":6144}],\"Servers\":[{\"Name\":\"RN\",\"Host\":\"play.redenerds.com.br\",\"Port\":25565}]}");
            var p = Preferences.Load(path);
            Check(p.Nickname == "Michel" && p.Instances.Count == 1 && p.Instances[0].Loader == "forge" && p.Servers[0].Port == 25565, "profiles.json do Windows não lido.");
            p.Instances.Add(new Instance { Name = "Vanilla", GameVersion = "1.21.1" });
            p.Save(path);
            var again = Preferences.Load(path);
            Check(again.Instances.Count == 2 && File.ReadAllText(path).Contains("\"GameVersion\""), "profiles.json não regravado no formato compatível.");
            File.WriteAllText(path, "{\"Nickname\":\"x\",\"Instances\":[],\"Servers\":[],\"Memory\":4096}");
            Rejects(() => Preferences.Load(path), "Apelido inválido aceito.");
        }
        finally { Directory.Delete(d, true); }
    }

    static void SingleInstance()
    {
        var d = TempDir("lock");
        try
        {
            using var first = SingleInstanceLock.TryAcquire(d);
            Check(first != null, "Primeiro lock não obtido.");
            // Outro processo seria bloqueado pelo flock; no mesmo processo o .NET também recusa o compartilhamento.
            Check(SingleInstanceLock.TryAcquire(d) == null, "Segunda instância aceita.");
            first!.Dispose();
            using var again = SingleInstanceLock.TryAcquire(d);
            Check(again != null, "Lock não liberado.");
        }
        finally { Directory.Delete(d, true); }
    }

    static void LaunchCommand()
    {
        var plan = new LaunchPlan
        {
            Java = "/opt/java/bin/java", GameDirectory = "/tmp/g", Classpath = "/a.jar:/b.jar", MainClass = "net.minecraft.client.main.Main", JavaMajor = 21,
            Arguments = new[] { "-Xmx4096M", "-cp", "/a.jar:/b.jar", "net.minecraft.client.main.Main", "--username", "Nerd", "--gameDir", "/home/u/RN Team/x", "--accessToken", "secret-token" }
        };
        var start = plan.ToStartInfo();
        Check(start.ArgumentList.Count == plan.Arguments.Count && start.ArgumentList[6] == "--gameDir" && start.ArgumentList[7] == "/home/u/RN Team/x", "Argumentos com espaço quebrados.");
        Check(Path.PathSeparator == ':' && !plan.Classpath.Contains(';'), "Classpath não usa ':'.");
        var shown = plan.Display();
        Check(!shown.Contains("secret-token") && shown.Contains("'/home/u/RN Team/x'"), "Exibição do comando expõe token ou quebra aspas.");
        Check(!start.Environment.ContainsKey("JAVA_TOOL_OPTIONS"), "JAVA_TOOL_OPTIONS não removido.");
        Rejects(() => new GameInstaller("/tmp/a:b", null!), "Pasta com ':' aceita.");
        Check(GameInstaller.OfflineId("Nerd") == GameInstaller.OfflineId("Nerd") && GameInstaller.OfflineId("Nerd").Length == 32, "UUID offline incorreto.");
    }
}
