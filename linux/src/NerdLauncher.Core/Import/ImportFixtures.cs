using System.Security.Cryptography;
using System.Text;

namespace NerdLauncher.Core.Import;

/// <summary>
/// Gera pastas de teste com o formato real do CurseForge App (minecraftinstance.json / manifest.json) e do Modrinth App
/// (app.db SQLite nos dois esquemas e profile.json legado). Usado pelos autotestes, pelo xUnit e por
/// "nerd-launcher --make-import-fixtures &lt;pasta&gt;" nos testes em Docker. Os .jar/.zip são bytes fictícios.
/// </summary>
public static class ImportFixtures
{
    public const string FabricLoader = "0.16.14";
    public const string LongName = "Ação e Aventura — Ñandú com espaços";

    public sealed record Paths(string Root, string CurseForgeRoot, string CurseForgeInstances, string ModrinthRoot, string Modrinth2025Root, string ModrinthLegacyRoot);

    static void W(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    static void B(string path, int size, int seed)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var data = new byte[size];
        new Random(seed).NextBytes(data);
        File.WriteAllBytes(path, data);
    }

    static string CurseInstanceJson(string name, string game, string? loaderName, string? loaderVersion, int type, string winPath, int memory)
    {
        var loader = loaderName == null ? "null" :
            "{\"forgeVersion\":\"" + loaderVersion + "\",\"name\":\"" + loaderName + "\",\"type\":" + type + ",\"downloadUrl\":\"https://edge.forgecdn.net/files/" + loaderName + ".json\"," +
            "\"filename\":\"" + loaderName + ".json\",\"installMethod\":1,\"latest\":false,\"recommended\":true,\"approved\":true,\"dateModified\":\"2026-08-11T17:02:44.11Z\"," +
            "\"mavenVersionString\":\"" + loaderName + "\",\"versionJson\":\"{\\\"id\\\":\\\"" + loaderName + "\\\",\\\"inheritsFrom\\\":\\\"" + game + "\\\"}\"," +
            "\"librariesInstallLocation\":\"\",\"minecraftVersion\":\"" + game + "\",\"additionalFilesJson\":null,\"modLoaderGameVersionId\":0," +
            "\"modLoaderGameVersionTypeId\":0,\"modLoaderGameVersionStatus\":1,\"modLoaderGameVersionTypeStatus\":1,\"mcGameVersionId\":11779,\"mcGameVersionTypeId\":77784," +
            "\"mcGameVersionStatus\":1,\"mcGameVersionTypeStatus\":1,\"installProfileJson\":null}";
        return "{\"baseModLoader\":" + loader + ",\"isUnlocked\":true,\"javaArgsOverride\":null,\"lastPlayed\":\"2026-12-10T23:41:07.123Z\",\"playedCount\":12," +
            "\"manifest\":null,\"fileDate\":\"0001-01-01T00:00:00\",\"installedModpack\":null,\"projectID\":0,\"fileID\":0,\"customAuthor\":null," +
            "\"modpackOverrides\":[],\"isMemoryOverride\":true,\"allocatedMemory\":" + memory + ",\"profileImagePath\":null,\"isVanilla\":" + (loaderName == null ? "true" : "false") + "," +
            "\"guid\":\"" + Guid.NewGuid() + "\",\"gameTypeID\":432,\"installPath\":\"" + winPath.Replace("\\", "\\\\") + "\",\"name\":\"" + name + "\"," +
            "\"cachedScans\":[],\"isValid\":true,\"lastPreviousMatchUpdate\":\"2026-12-10T22:00:00Z\",\"lastRefreshAttempt\":\"2026-12-10T22:00:00Z\",\"isEnabled\":true," +
            "\"gameVersion\":\"" + game + "\",\"gameVersionFlavor\":null,\"gameVersionTypeId\":null,\"preferenceAlternateFile\":false,\"preferenceAutoInstallUpdates\":false," +
            "\"preferenceQuickDeleteLibraries\":false,\"preferenceDeleteSavedVariables\":false,\"preferenceProcessFileCommands\":false,\"preferenceReleaseType\":1," +
            "\"preferenceModdingFolderPath\":null,\"syncProfile\":false,\"installDate\":\"2026-11-02T20:15:00Z\"," +
            "\"installedAddons\":[{\"addonID\":306612,\"gameID\":432,\"instanceID\":\"" + Guid.NewGuid() + "\",\"name\":\"Fabric API\",\"authors\":[{\"Name\":\"modmuss50\"}]," +
            "\"installedFile\":{\"id\":5383715,\"displayName\":\"Fabric API 0.102.0+1.21.1\",\"fileName\":\"fabric-api-0.102.0+1.21.1.jar\",\"fileDate\":\"2024-08-08T15:56:24.983Z\"," +
            "\"fileLength\":2207390,\"releaseType\":1,\"fileStatus\":4,\"isAvailable\":true,\"modules\":[{\"foldername\":\"fabric.mod.json\",\"fingerprint\":2843156098}]}}]," +
            "\"wasNameManuallyChanged\":false}";
    }

    static void GameContent(string dir, int seed, bool capitalized = false)
    {
        string N(string n) => capitalized ? char.ToUpperInvariant(n[0]) + n[1..] : n;
        B(Path.Combine(dir, N("mods"), "fabric-api-0.102.0+1.21.1.jar"), 4096, seed);
        B(Path.Combine(dir, N("mods"), "sodium-fabric-0.6.0+mc1.21.1.jar"), 2048, seed + 1);
        W(Path.Combine(dir, N("config"), "sodium-options.json"), "{\"quality\":{\"weather_quality\":\"FANCY\"}}");
        W(Path.Combine(dir, N("config"), "jei", "jei-client.ini"), "[advanced]\nGiveMode = MOUSE_PICKUP\n");
        W(Path.Combine(dir, "defaultconfigs", "ftbchunks-world.snbt"), "{ max_claimed_chunks: 500 }");
        W(Path.Combine(dir, "kubejs", "server_scripts", "receitas.js"), "ServerEvents.recipes(e => { e.remove({ output: 'minecraft:stick' }) })");
        W(Path.Combine(dir, "scripts", "crafttweaker.zs"), "craftingTable.remove(<item:minecraft:stick>);");
        B(Path.Combine(dir, "datapacks", "meu-datapack.zip"), 512, seed + 2);
        var world = Path.Combine(dir, N("saves"), "Mundo Ação");
        B(Path.Combine(world, "level.dat"), 900, seed + 3);
        B(Path.Combine(world, "region", "r.0.0.mca"), 8192, seed + 4);
        B(Path.Combine(world, "playerdata", "0f8fad5b-d9cb-469f-a165-70867728950e.dat"), 300, seed + 5);
        W(Path.Combine(world, "session.lock"), "☃");
        Directory.CreateDirectory(Path.Combine(world, "datapacks"));
        B(Path.Combine(dir, N("resourcepacks"), "Faithful 32x.zip"), 1024, seed + 6);
        B(Path.Combine(dir, N("shaderpacks"), "ComplementaryReimagined_r5.3.zip"), 1024, seed + 7);
        W(Path.Combine(dir, capitalized ? "Options.txt" : "options.txt"), "version:3955\nfov:0.25\nlang:pt_br\n");
        B(Path.Combine(dir, "servers.dat"), 128, seed + 8);
        // Itens que NÃO podem ser copiados.
        W(Path.Combine(dir, "logs", "latest.log"), "[main/INFO]: log da origem");
        W(Path.Combine(dir, "crash-reports", "crash-2026-12-10_23.41.07-client.txt"), "---- Minecraft Crash Report ----");
        W(Path.Combine(dir, "cache", "x.bin"), "cache");
        W(Path.Combine(dir, "downloads", "log.json"), "{}");
        W(Path.Combine(dir, "natives", "liblwjgl.so"), "so");
        W(Path.Combine(dir, ".mixin.out", "class.txt"), "mixin");
        W(Path.Combine(dir, "usercache.json"), "[]");
        W(Path.Combine(dir, "modlist.html"), "<ul></ul>");
    }

    public static Paths Create(string root)
    {
        Directory.CreateDirectory(root);
        // ---------- CurseForge (como em G:\CurseForge\Instances) ----------
        var cfRoot = Path.Combine(root, "CurseForge");
        var cfi = Path.Combine(cfRoot, "Instances");
        var fabric = Path.Combine(cfi, "All the Fabric");
        GameContent(fabric, 10);
        File.WriteAllBytes(Path.Combine(fabric, "minecraftinstance.json"),
            new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(CurseInstanceJson("All the Fabric", "1.21.1", "fabric-" + FabricLoader + "-1.21.1", FabricLoader, 4, @"G:\CurseForge\Instances\All the Fabric", 6144))).ToArray());

        var forge = Path.Combine(cfi, "Modpack Forge 1.20.1");
        GameContent(forge, 20, capitalized: true);
        W(Path.Combine(forge, "minecraftinstance.json"), CurseInstanceJson("Modpack Forge 1.20.1", "1.20.1", "forge-47.3.0", "47.3.0", 1, @"G:\CurseForge\Instances\Modpack Forge 1.20.1", 8192));
        W(Path.Combine(forge, "manifest.json"), "{\"minecraft\":{\"version\":\"1.20.1\",\"modLoaders\":[{\"id\":\"forge-47.3.0\",\"primary\":true}]},\"manifestType\":\"minecraftModpack\",\"manifestVersion\":1,\"name\":\"Modpack Forge 1.20.1\",\"version\":\"1.4.2\",\"author\":\"RN Team\",\"files\":[{\"projectID\":238222,\"fileID\":5101366,\"required\":true}],\"overrides\":\"overrides\"}");

        var old = Path.Combine(cfi, "Pack Antigo");
        B(Path.Combine(old, "mods", "create-1.19.2.jar"), 256, 30);
        W(Path.Combine(old, "minecraftinstance.json"), CurseInstanceJson("Pack Antigo 1.19.2", "1.19.2", "forge-43.2.0", "43.2.0", 1, @"G:\CurseForge\Instances\Pack Antigo", 4096));

        var survival = Path.Combine(cfi, "Survival");
        GameContent(survival, 40);
        W(Path.Combine(survival, "minecraftinstance.json"), CurseInstanceJson("Survival", "1.21.1", null, null, 0, @"G:\CurseForge\Instances\Survival", 4096));

        var export = Path.Combine(cfi, "Exportação Quilt");
        W(Path.Combine(export, "manifest.json"), "{\"minecraft\":{\"version\":\"1.21.1\",\"modLoaders\":[{\"id\":\"quilt-0.26.4\",\"primary\":true}]},\"manifestType\":\"minecraftModpack\",\"manifestVersion\":1,\"name\":\"Exportação Quilt\",\"version\":\"1.0\",\"author\":\"Chelzin\",\"files\":[{\"projectID\":634179,\"fileID\":5521307,\"required\":true},{\"projectID\":394468,\"fileID\":5608877,\"required\":true}],\"overrides\":\"overrides\"}");
        W(Path.Combine(export, "modlist.html"), "<ul><li>QSL</li></ul>");
        W(Path.Combine(export, "overrides", "config", "quilt-loader.txt"), "ok");
        W(Path.Combine(export, "overrides", "options.txt"), "lang:pt_br");

        var longInst = Path.Combine(cfi, LongName);
        W(Path.Combine(longInst, "minecraftinstance.json"), CurseInstanceJson(LongName, "1.21.1", "fabric-" + FabricLoader + "-1.21.1", FabricLoader, 4, @"G:\CurseForge\Instances\" + LongName, 4096));
        var deep = Path.Combine(longInst, "config");
        for (int i = 0; i < 24; i++) deep = Path.Combine(deep, "pasta com espaço e acentuação nº " + i + " çãõéü");
        W(Path.Combine(deep, new string('é', 60) + " arquivo final.json"), "{\"profundo\":true}");
        W(Path.Combine(longInst, "saves", "Mundo de Férias ☀", "level.dat"), "level");

        // ---------- Modrinth App atual (app.db com instances + instance_content_sets) ----------
        var mr = Path.Combine(root, "ModrinthApp");
        var mrp = Path.Combine(mr, "profiles");
        var fo = Path.Combine(mrp, "Fabulously Optimized");
        GameContent(fo, 50);
        W(Path.Combine(fo, "profile.json.bak"), "{}");
        var mrSurvival = Path.Combine(mrp, "Survival");
        GameContent(mrSurvival, 60);
        var neo = Path.Combine(mrp, "NeoForge Pack");
        B(Path.Combine(neo, "mods", "neoforge-mod.jar"), 128, 70);
        Directory.CreateDirectory(Path.Combine(mrp, "perfil-orfao", "mods"));
        // Banco gerado pelo SQLite real (ver ImportFixtureDatabases.cs); "NeoForge Pack" só existe no app.db-wal,
        // como acontece com o Modrinth App aberto (transação ainda não copiada para o app.db).
        File.WriteAllBytes(Path.Combine(mr, "app.db"), Convert.FromBase64String(ImportFixtureDatabases.App2026));
        File.WriteAllBytes(Path.Combine(mr, "app.db-wal"), Convert.FromBase64String(ImportFixtureDatabases.App2026Wal));

        // ---------- Modrinth App 0.8–0.10 (2024–2026: tabela profiles) ----------
        var mr25 = Path.Combine(root, "ModrinthApp-2025");
        var quilt = Path.Combine(mr25, "profiles", "Quilt Legado");
        B(Path.Combine(quilt, "mods", "qsl.jar"), 256, 80);
        W(Path.Combine(quilt, "options.txt"), "lang:pt_br");
        File.WriteAllBytes(Path.Combine(mr25, "app.db"), Convert.FromBase64String(ImportFixtureDatabases.App2024));

        // ---------- Modrinth App até 0.7 (profile.json) ----------
        var legacy = Path.Combine(root, "com.modrinth.theseus");
        var lp = Path.Combine(legacy, "profiles", "Perfil Antigo");
        B(Path.Combine(lp, "mods", "lithium.jar"), 256, 90);
        W(Path.Combine(lp, "profile.json"), "{\"install_stage\":\"installed\",\"path\":\"Perfil Antigo\",\"metadata\":{\"name\":\"Perfil Antigo\",\"icon\":null,\"groups\":[],\"game_version\":\"1.20.1\",\"loader\":\"fabric\",\"loader_version\":{\"id\":\"0.15.11\",\"url\":\"https://meta.modrinth.com/fabric/v0/versions/0.15.11.json\",\"stable\":true},\"linked_data\":null,\"date_created\":\"2023-09-01T12:00:00Z\",\"date_modified\":\"2023-09-01T12:00:00Z\",\"last_played\":null,\"submitted_time_played\":0,\"recent_time_played\":0},\"java\":null,\"memory\":{\"maximum\":4096},\"resolution\":null,\"fullscreen\":null,\"hooks\":null,\"projects\":{}}");
        return new Paths(root, cfRoot, cfi, mr, mr25, legacy);
    }

    /// <summary>Adiciona links simbólicos de teste ao perfil "Fabulously Optimized" do Modrinth App.</summary>
    public static void AddSymlinks(Paths p, string outsideFile)
    {
        var fo = Path.Combine(p.ModrinthRoot, "profiles", "Fabulously Optimized");
        File.CreateSymbolicLink(Path.Combine(fo, "mods", "link-interno.jar"), "sodium-fabric-0.6.0+mc1.21.1.jar");
        File.CreateSymbolicLink(Path.Combine(fo, "config", "segredo-fora.txt"), outsideFile);
        Directory.CreateSymbolicLink(Path.Combine(fo, "saves-atalho"), Path.Combine(fo, "saves"));
        File.CreateSymbolicLink(Path.Combine(fo, "config", "quebrado.txt"), Path.Combine(fo, "nao-existe.txt"));
    }

    /// <summary>SHA-256 de cada arquivo (links registrados pelo destino, sem seguir) + lista de pastas: prova de origem intacta.</summary>
    public static SortedDictionary<string, string> Snapshot(string root)
    {
        var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var stack = new Stack<string>(); stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var e in Directory.EnumerateFileSystemEntries(dir))
            {
                var rel = Path.GetRelativePath(root, e);
                var info = new FileInfo(e);
                if (info.LinkTarget != null) { map[rel] = "link:" + info.LinkTarget; continue; }
                if (Directory.Exists(e)) { map[rel + "/"] = "dir"; stack.Push(e); continue; }
                using var s = File.OpenRead(e);
                map[rel] = Convert.ToHexStringLower(SHA256.HashData(s)) + ":" + info.Length + ":" + info.LastWriteTimeUtc.Ticks;
            }
        }
        return map;
    }
}
