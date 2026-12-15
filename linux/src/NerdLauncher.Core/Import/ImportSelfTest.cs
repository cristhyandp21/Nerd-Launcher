using NerdLauncher.Core.Profiles;

namespace NerdLauncher.Core.Import;

/// <summary>
/// Autotestes da importação (rodam offline com "nerd-launcher --import-self-test", dentro de "--self-test" e no xUnit).
/// Cada teste gera as fixtures em uma pasta temporária própria e apaga tudo no final.
/// </summary>
public static class ImportSelfTest
{
    public static readonly (string Name, Action Run)[] All =
    {
        ("Importação: detecção CurseForge (instância, raiz, Instances)", DetectCurseForge),
        ("Importação: detecção Modrinth (app.db 2026, app.db 2024, profile.json)", DetectModrinth),
        ("Importação: motivos de incompatibilidade e Forge/NeoForge marcados", Compatibility),
        ("Importação: cópia completa e itens ignorados", CopyAndIgnore),
        ("Importação: origem intacta (SHA-256 antes/depois)", SourceUntouched),
        ("Importação: nomes duplicados", DuplicateNames),
        ("Importação: caminhos longos, espaços e acentos", LongPaths),
        ("Importação: links simbólicos não saem da origem", Symlinks),
        ("Importação: maiúsculas do Windows normalizadas", CaseNormalized),
        ("Importação: exportação com overrides (manifest.json)", ManifestOverrides),
        ("Importação: só mundos", WorldsOnly),
        ("Importação: profiles.json aceita as importadas", ProfilesAccepted),
        ("Importação: cancelamento não deixa lixo", Cancellation),
    };

    public static int Run(Action<string> log)
    {
        int failed = 0;
        foreach (var (name, run) in All)
        {
            try { run(); log("OK    " + name); }
            catch (Exception ex) { failed++; log("FALHA " + name + ": " + ex.GetType().Name + ": " + ex.Message); }
        }
        log(failed == 0 ? "Todos os " + All.Length + " testes de importação passaram." : failed + " de " + All.Length + " testes de importação falharam.");
        return failed;
    }

    sealed class Env : IDisposable
    {
        public readonly string Dir = Path.Combine(Path.GetTempPath(), "nerd-import-" + Guid.NewGuid().ToString("N")[..10]);
        public readonly ImportFixtures.Paths P;
        public readonly string Storage;
        public Env() { P = ImportFixtures.Create(Path.Combine(Dir, "origem com espaço")); Storage = Path.Combine(Dir, "destino"); Directory.CreateDirectory(Storage); }
        public void Dispose() { try { Directory.Delete(Dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        public string Dest(ImportResult r) => r.Directory;
    }

    static void Check(bool ok, string message) { if (!ok) throw new IOException(message); }
    static ExternalInstance Find(ExternalInstance[] list, string name, string provider)
        => list.FirstOrDefault(i => i.Name == name && i.Provider == provider) ?? throw new IOException("Não detectada: " + name + " (" + provider + "). Achadas: " + string.Join(", ", list.Select(i => i.Name)));

    static void DetectCurseForge()
    {
        using var e = new Env();
        var fromRoot = LauncherImport.Discover(e.P.CurseForgeRoot);
        var fromInstances = LauncherImport.Discover(e.P.CurseForgeInstances);
        var single = LauncherImport.Discover(Path.Combine(e.P.CurseForgeInstances, "All the Fabric"));
        Check(fromRoot.Length == 6 && fromInstances.Length == 6, "Esperadas 6 instâncias CurseForge, achadas " + fromRoot.Length + "/" + fromInstances.Length);
        Check(single.Length == 1, "Pasta da instância não detectada sozinha.");
        var f = single[0];
        Check(f.Provider == "curseforge" && f.GameVersion == "1.21.1" && f.Loader == "fabric" && f.LoaderVersion == ImportFixtures.FabricLoader && f.RunsOnLinux,
            "Metadados Fabric incorretos (com BOM): " + f.Summary);
        var forge = Find(fromRoot, "Modpack Forge 1.20.1", "curseforge");
        Check(forge.Loader == "forge" && forge.LoaderVersion == "47.3.0", "Forge lido errado: " + forge.Summary);
        var vanilla = Find(fromRoot, "Survival", "curseforge");
        Check(vanilla.Loader == null && vanilla.Supported, "Vanilla CurseForge errado.");
        // Pasta Instances com outra caixa (cópia vinda do Windows) e caminho com ~ não quebram.
        var lower = Path.Combine(e.Dir, "copia-ntfs"); Directory.CreateDirectory(lower);
        Directory.Move(e.P.CurseForgeInstances, Path.Combine(lower, "instances"));
        Check(LauncherImport.Discover(lower).Length == 6, "Pasta 'instances' minúscula não aceita.");
    }

    static void DetectModrinth()
    {
        using var e = new Env();
        var root = LauncherImport.Discover(e.P.ModrinthRoot);
        var profiles = LauncherImport.Discover(Path.Combine(e.P.ModrinthRoot, "profiles"));
        var single = LauncherImport.Discover(Path.Combine(e.P.ModrinthRoot, "profiles", "Fabulously Optimized"));
        Check(root.Length == 4 && profiles.Length == 4, "Esperados 4 perfis Modrinth, achados " + root.Length + "/" + profiles.Length);
        Check(single.Length == 1 && single[0].MetadataSource == "app.db (instances)" && single[0].Loader == "fabric" && single[0].LoaderVersion == ImportFixtures.FabricLoader,
            "Perfil único do app.db errado: " + (single.Length > 0 ? single[0].Summary + " " + single[0].MetadataSource : "nenhum"));
        Check(Find(root, "Survival", "modrinth").Loader == null, "Vanilla do Modrinth errado.");
        var orphan = Find(root, "perfil-orfao", "modrinth");
        Check(!orphan.Supported, "Perfil sem registro no app.db deveria ser incompatível.");
        var db24 = LauncherImport.Discover(e.P.Modrinth2025Root);
        Check(db24.Length == 1 && db24[0].Loader == "quilt" && db24[0].GameVersion == "1.20.1" && db24[0].MetadataSource == "app.db (profiles)", "Esquema profiles (2024) não lido.");
        var legacy = LauncherImport.Discover(e.P.ModrinthLegacyRoot);
        Check(legacy.Length == 1 && legacy[0].Loader == "fabric" && legacy[0].LoaderVersion == "0.15.11" && legacy[0].MetadataSource == "profile.json", "profile.json legado não lido.");
        // app.db corrompido: perfis aparecem com o motivo, sem derrubar a tela.
        File.WriteAllText(Path.Combine(e.P.ModrinthRoot, "app.db"), "isto não é sqlite");
        var broken = LauncherImport.Discover(e.P.ModrinthRoot);
        Check(broken.Length == 4 && broken.All(i => !i.Supported && i.UnsupportedReason!.Contains("app.db")), "app.db inválido não foi relatado.");
    }

    static void Compatibility()
    {
        using var e = new Env();
        var list = LauncherImport.Discover(e.P.CurseForgeInstances);
        var old = Find(list, "Pack Antigo 1.19.2", "curseforge");
        Check(!old.Supported && old.UnsupportedReason!.Contains("1.20.1"), "Forge 1.19.2 deveria ser recusado com motivo.");
        var forge = Find(list, "Modpack Forge 1.20.1", "curseforge");
        Check(forge.Supported && forge.RunsOnLinux && forge.Warning == null, "Forge 1.20.1 deveria importar marcado, sem aviso.");
        var neo = Find(LauncherImport.Discover(e.P.ModrinthRoot), "NeoForge Pack", "modrinth");
        Check(neo.Supported && neo.RunsOnLinux && neo.Warning == null, "NeoForge 1.21.1 deveria importar marcado, sem aviso.");
        bool rejected = false;
        try { LauncherImport.ImportInstance(e.Storage, old, 4096, Array.Empty<string>()); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Importação incompatível aceita.");
        Check(LauncherImport.CompatibilityMessage("1.21.1", "liteloader", "1") != null, "Loader desconhecido aceito.");
        Check(LauncherImport.CompatibilityMessage("1.21.1", "fabric", null) != null, "Fabric sem versão aceito.");
        Check(LauncherImport.NormalizeLoaderVersion("forge", "1.20.1-47.3.0", "1.20.1") == "47.3.0", "Prefixo da versão do MC não removido.");
    }

    static void CopyAndIgnore()
    {
        using var e = new Env();
        var src = Find(LauncherImport.Discover(e.P.CurseForgeInstances), "All the Fabric", "curseforge");
        var progress = new List<ImportProgress>();
        var r = LauncherImport.ImportInstance(e.Storage, src, 6144, Array.Empty<string>(), progress.Add);
        var d = r.Directory;
        Check(d == Path.Combine(e.Storage, "instances", "1.21.1", r.Instance.Id), "Pasta de destino inesperada: " + d);
        foreach (var rel in new[] { "mods/fabric-api-0.102.0+1.21.1.jar", "mods/sodium-fabric-0.6.0+mc1.21.1.jar", "config/sodium-options.json", "config/jei/jei-client.ini",
                     "defaultconfigs/ftbchunks-world.snbt", "kubejs/server_scripts/receitas.js", "scripts/crafttweaker.zs", "datapacks/meu-datapack.zip",
                     "saves/Mundo Ação/level.dat", "saves/Mundo Ação/region/r.0.0.mca", "saves/Mundo Ação/playerdata/0f8fad5b-d9cb-469f-a165-70867728950e.dat",
                     "resourcepacks/Faithful 32x.zip", "shaderpacks/ComplementaryReimagined_r5.3.zip", "options.txt", "servers.dat" })
        {
            var a = Path.Combine(src.SourcePath, Path.Combine(rel.Split('/'))); var b = Path.Combine(d, Path.Combine(rel.Split('/')));
            Check(File.Exists(b), "Não copiado: " + rel);
            Check(File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b)), "Conteúdo diferente: " + rel);
        }
        Check(Directory.Exists(Path.Combine(d, "saves", "Mundo Ação", "datapacks")), "Pasta vazia do mundo não criada.");
        foreach (var rel in new[] { "logs", "crash-reports", "cache", "downloads", "natives", ".mixin.out", "usercache.json", "modlist.html", "minecraftinstance.json", "saves/Mundo Ação/session.lock" })
            Check(!Path.Exists(Path.Combine(d, Path.Combine(rel.Split('/')))), "Item ignorado foi copiado: " + rel);
        Check(r.Ignored.Contains("logs") && r.Ignored.Contains("minecraftinstance.json"), "Lista de ignorados incompleta.");
        Check(r.Instance.Memory == 6144 && r.Instance.Loader == "fabric" && r.Instance.LoaderVersion == ImportFixtures.FabricLoader, "Instance gerada errada.");
        Check(progress.Count > 0 && progress[^1].Fraction == 1, "Progresso não chegou a 100%.");
        Check(!Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(d)!).Any(x => x.Contains(".import-") || x.EndsWith(".part")), "Sobrou pasta temporária.");
    }

    static void SourceUntouched()
    {
        using var e = new Env();
        ImportFixtures.AddSymlinks(e.P, Path.Combine(e.Dir, "fora.txt"));
        File.WriteAllText(Path.Combine(e.Dir, "fora.txt"), "segredo");
        var before = ImportFixtures.Snapshot(e.P.Root);
        var storage = new List<string>();
        foreach (var root in new[] { e.P.CurseForgeInstances, e.P.ModrinthRoot, e.P.Modrinth2025Root, e.P.ModrinthLegacyRoot })
            foreach (var item in LauncherImport.Discover(root).Where(i => i.Supported))
                storage.Add(LauncherImport.ImportInstance(e.Storage, item, 4096, storage).Instance.Name);
        var target = Path.Combine(e.Storage, "instances", "1.21.1", new string('a', 32)); Directory.CreateDirectory(target);
        LauncherImport.ImportWorlds(Path.Combine(e.P.CurseForgeInstances, "All the Fabric"), target);
        var after = ImportFixtures.Snapshot(e.P.Root);
        Check(storage.Count >= 9, "Poucas instâncias importadas: " + storage.Count);
        var diff = before.Keys.Union(after.Keys).Where(k => !before.TryGetValue(k, out var x) || !after.TryGetValue(k, out var y) || x != y).ToList();
        Check(diff.Count == 0, "A origem mudou: " + string.Join(", ", diff.Take(5)));
        Check(before.Count > 100, "Snapshot pequeno demais: " + before.Count);
    }

    static void DuplicateNames()
    {
        using var e = new Env();
        var cf = Find(LauncherImport.Discover(e.P.CurseForgeInstances), "Survival", "curseforge");
        var mr = Find(LauncherImport.Discover(e.P.ModrinthRoot), "Survival", "modrinth");
        var names = new List<string> { "survival (2)" };
        var a = LauncherImport.ImportInstance(e.Storage, cf, 4096, names); names.Add(a.Instance.Name);
        var b = LauncherImport.ImportInstance(e.Storage, mr, 4096, names); names.Add(b.Instance.Name);
        var c = LauncherImport.ImportInstance(e.Storage, cf, 4096, names);
        Check(a.Instance.Name == "Survival" && b.Instance.Name == "Survival (3)" && c.Instance.Name == "Survival (4)", "Nomes: " + a.Instance.Name + " / " + b.Instance.Name + " / " + c.Instance.Name);
        Check(a.Instance.Id != c.Instance.Id && a.Directory != c.Directory, "Mesma origem importada duas vezes deveria gerar pastas diferentes.");
        var longName = LauncherImport.UniqueName(new string('x', 48), new[] { new string('x', 48) });
        Check(longName.Length <= 48 && longName.EndsWith(" (2)"), "Sufixo estourou 48 caracteres.");
    }

    static void LongPaths()
    {
        using var e = new Env();
        var src = Find(LauncherImport.Discover(e.P.CurseForgeInstances), ImportFixtures.LongName, "curseforge");
        var r = LauncherImport.ImportInstance(e.Storage, src, 4096, Array.Empty<string>());
        var file = Directory.EnumerateFiles(Path.Combine(r.Directory, "config"), "*arquivo final.json", SearchOption.AllDirectories).SingleOrDefault();
        Check(file != null && File.ReadAllText(file) == "{\"profundo\":true}", "Arquivo profundo não copiado.");
        Check(file!.Length > 1000, "Caminho de teste curto demais: " + file.Length);
        Check(File.Exists(Path.Combine(r.Directory, "saves", "Mundo de Férias ☀", "level.dat")), "Mundo com acento/emoji não copiado.");
        Check(r.Instance.Name == ImportFixtures.LongName, "Nome com acentos alterado: " + r.Instance.Name);
    }

    static void Symlinks()
    {
        using var e = new Env();
        var outside = Path.Combine(e.Dir, "fora.txt"); File.WriteAllText(outside, "segredo");
        ImportFixtures.AddSymlinks(e.P, outside);
        var src = Find(LauncherImport.Discover(e.P.ModrinthRoot), "Fabulously Optimized", "modrinth");
        var r = LauncherImport.ImportInstance(e.Storage, src, 4096, Array.Empty<string>());
        var inner = new FileInfo(Path.Combine(r.Directory, "mods", "link-interno.jar"));
        Check(inner.Exists && inner.LinkTarget == null && inner.Length == 2048, "Link interno de arquivo deveria virar arquivo comum.");
        Check(!File.Exists(Path.Combine(r.Directory, "config", "segredo-fora.txt")), "Link para fora da origem foi seguido.");
        Check(!Path.Exists(Path.Combine(r.Directory, "saves-atalho")), "Link de pasta foi seguido.");
        Check(!Path.Exists(Path.Combine(r.Directory, "config", "quebrado.txt")), "Link quebrado copiado.");
        Check(r.Skipped.Count(s => s.Contains("link simbólico")) == 3, "Pulados: " + string.Join(" | ", r.Skipped));
        Check(!Directory.EnumerateFiles(r.Directory, "*", SearchOption.AllDirectories).Any(f => new FileInfo(f).LinkTarget != null), "Destino contém links.");
        // Pasta escolhida que é um link (ex.: disco montado via link) continua aceita.
        var linkRoot = Path.Combine(e.Dir, "atalho-modrinth"); Directory.CreateSymbolicLink(linkRoot, e.P.ModrinthRoot);
        Check(LauncherImport.Discover(linkRoot).Length == 4, "Pasta escolhida via link não aceita.");
    }

    static void CaseNormalized()
    {
        using var e = new Env();
        var src = Find(LauncherImport.Discover(e.P.CurseForgeInstances), "Modpack Forge 1.20.1", "curseforge");
        var r = LauncherImport.ImportInstance(e.Storage, src, 8192, Array.Empty<string>());
        var top = Directory.EnumerateFileSystemEntries(r.Directory).Select(Path.GetFileName).ToHashSet();
        Check(top.Contains("mods") && top.Contains("config") && top.Contains("saves") && top.Contains("options.txt") && top.Contains("resourcepacks"),
            "Nomes não normalizados: " + string.Join(",", top));
        Check(!top.Contains("Mods") && !top.Contains("Options.txt") && !top.Contains("manifest.json"), "Sobrou nome com maiúscula/metadado: " + string.Join(",", top));
        Check(r.Instance.Loader == "forge" && r.Instance.LoaderVersion == "47.3.0", "Forge importado errado.");
    }

    static void ManifestOverrides()
    {
        using var e = new Env();
        var src = Find(LauncherImport.Discover(e.P.CurseForgeInstances), "Exportação Quilt", "curseforge");
        Check(src.Loader == "quilt" && src.LoaderVersion == "0.26.4" && src.ContentPath.EndsWith("overrides") && src.Warning!.Contains("2 mods"), "Exportação lida errada: " + src.Summary);
        var r = LauncherImport.ImportInstance(e.Storage, src, 4096, Array.Empty<string>());
        Check(File.Exists(Path.Combine(r.Directory, "config", "quilt-loader.txt")) && File.Exists(Path.Combine(r.Directory, "options.txt")), "Overrides não copiados.");
        Check(!File.Exists(Path.Combine(r.Directory, "modlist.html")) && !Directory.Exists(Path.Combine(r.Directory, "overrides")), "Copiou fora de overrides.");
    }

    static void WorldsOnly()
    {
        using var e = new Env();
        var target = Path.Combine(e.Storage, "instances", "1.21.1", new string('e', 32)); Directory.CreateDirectory(target);
        var inst = Path.Combine(e.P.CurseForgeInstances, "All the Fabric");
        var a = LauncherImport.ImportWorlds(inst, target);
        var b = LauncherImport.ImportWorlds(Path.Combine(inst, "saves"), target);
        var c = LauncherImport.ImportWorlds(Path.Combine(inst, "saves", "Mundo Ação"), target);
        Check(a.SequenceEqual(new[] { "Mundo Ação" }) && b.SequenceEqual(new[] { "Mundo Ação (2)" }) && c.SequenceEqual(new[] { "Mundo Ação (3)" }), "Nomes: " + string.Join(",", a.Concat(b).Concat(c)));
        Check(File.Exists(Path.Combine(target, "saves", "Mundo Ação (3)", "region", "r.0.0.mca")) && !File.Exists(Path.Combine(target, "saves", "Mundo Ação", "session.lock")), "Mundo copiado errado.");
        Check(!Directory.Exists(Path.Combine(target, "mods")), "Importar só mundos copiou mods.");
        bool none = false;
        try { LauncherImport.ImportWorlds(Path.Combine(inst, "mods"), target); } catch (InvalidDataException) { none = true; }
        Check(none, "Pasta sem mundos aceita.");
    }

    static void ProfilesAccepted()
    {
        using var e = new Env();
        var prefs = new Preferences();
        foreach (var item in LauncherImport.Discover(e.P.CurseForgeInstances).Concat(LauncherImport.Discover(e.P.ModrinthRoot)).Where(i => i.Supported))
            prefs.Instances.Add(LauncherImport.ImportInstance(e.Storage, item, 4096, prefs.Instances.Select(i => i.Name)).Instance);
        var file = Path.Combine(e.Storage, "profiles.json");
        prefs.Save(file);
        var loaded = Preferences.Load(file);
        Check(loaded.Instances.Count == prefs.Instances.Count && loaded.Instances.Count == 8, "profiles.json recusou instâncias importadas: " + loaded.Instances.Count);
        Check(loaded.Instances.Count(i => NerdLauncher.Core.Game.Versions.ForgeFamily(i.Loader)) == 2 && loaded.Instances.All(i => NerdLauncher.Core.Game.Versions.LinuxSupportsLoader(i.Loader)), "Forge/NeoForge deveriam constar e rodar no Linux.");
    }

    static void Cancellation()
    {
        using var e = new Env();
        var src = Find(LauncherImport.Discover(e.P.CurseForgeInstances), "All the Fabric", "curseforge");
        using var cts = new CancellationTokenSource();
        bool cancelled = false;
        try { LauncherImport.ImportInstance(e.Storage, src, 4096, Array.Empty<string>(), p => { if (p.Files >= 1) cts.Cancel(); }, cts.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled, "Cancelamento ignorado.");
        var versionDir = Path.Combine(e.Storage, "instances", "1.21.1");
        Check(!Directory.Exists(versionDir) || !Directory.EnumerateFileSystemEntries(versionDir).Any(), "Cancelamento deixou arquivos para trás.");
    }
}
