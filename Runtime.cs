using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal static partial class Vanilla
{
    private const string RuntimeCatalog = "https://piston-meta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";
    private static readonly string[] RuntimeHosts = { "piston-meta.mojang.com", "piston-data.mojang.com", "launcher.mojang.com", "launchermeta.mojang.com" };

    private static string ManagedJava(string root, string component, int major, Action<string> report, CancellationToken token)
    {
        if (!Regex.IsMatch(component, @"\A[a-z0-9-]{1,48}\z") || major < 8 || major > 99)
            throw new InvalidDataException("Ambiente Java desconhecido.");
        var dir = Path.Combine(root, "runtime", component);
        Directory.CreateDirectory(dir);
        foreach (var release in Directory.GetDirectories(dir))
        {
            if (!Regex.IsMatch(Path.GetFileName(release), @"\A[0-9a-f]{40}\z")) continue;
            var installed = Path.Combine(release, "bin", "java.exe");
            if (JavaMajor(installed) == major) return installed;
        }
        token.ThrowIfCancellationRequested();
        report("Obtendo Java " + major + " x64 da Mojang.");
        var catalog = Object(Json(Fetch(RuntimeCatalog, RuntimeHosts, 4 * 1024 * 1024))["windows-x64"]);
        object items;
        if (!catalog.TryGetValue(component, out items) || ((object[])items).Length == 0)
            throw new IOException("O Java " + major + " não está disponível no catálogo. Selecione um java.exe dessa versão em Configurações.");
        var manifest = Object(Object(((object[])items)[0])["manifest"]);
        string hash = Field(manifest, "sha1");
        if (!Regex.IsMatch(hash, @"\A[0-9a-f]{40}\z")) throw new InvalidDataException("Identificador de runtime inválido.");
        string json = Path.Combine(dir, hash + ".json");
        Download(Field(manifest, "url"), json, hash, Convert.ToInt64(manifest["size"], CultureInfo.InvariantCulture),
            RuntimeHosts, 8 * 1024 * 1024, null, token);
        var files = Object(Json(File.ReadAllBytes(json))["files"]);
        if (files.Count > 15000) throw new InvalidDataException("Runtime maior do que o esperado.");
        var destination = Path.Combine(dir, hash);
        var staging = Directory.Exists(destination) ? destination : destination + ".partial";
        Directory.CreateDirectory(staging);
        var jobs = new List<Action>();
        var links = new List<Action>();
        long total = 0;
        int finished = 0;
        foreach (var file in files)
        {
            var descriptor = Object(file.Value);
            var path = SafePath(staging, file.Key);
            switch (Field(descriptor, "type"))
            {
                case "directory":
                    Directory.CreateDirectory(path);
                    break;
                case "file":
                    var raw = Object(Object(descriptor["downloads"])["raw"]);
                    long size = Convert.ToInt64(raw["size"], CultureInfo.InvariantCulture);
                    total += size;
                    if (total > 1200L * 1024 * 1024 || size < 0) throw new IOException("Runtime excede o limite de tamanho.");
                    jobs.Add(() =>
                    {
                        Download(Field(raw, "url"), path, Field(raw, "sha1"), size, RuntimeHosts, 256L * 1024 * 1024, null, token);
                        var count = Interlocked.Increment(ref finished);
                        if (count % 80 == 0) report("Java " + major + " · " + count + "/" + jobs.Count + " arquivos");
                    });
                    break;
                case "link":
                    var relative = Field(descriptor, "target");
                    var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path), relative));
                    if (Path.IsPathRooted(relative) || !source.StartsWith(Path.GetFullPath(staging) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Destino de runtime inválido.");
                    links.Add(() => {
                        token.ThrowIfCancellationRequested();
                        if (!File.Exists(source)) throw new IOException("Arquivo de runtime ausente.");
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.Copy(source, path, true);
                    });
                    break;
                default: throw new IOException("Entrada de runtime desconhecida.");
            }
        }
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = token }, install => install());
        foreach (var link in links) link();
        if (JavaMajor(Path.Combine(staging, "bin", "java.exe")) != major) throw new IOException("A verificação do Java " + major + " falhou.");
        if (staging != destination) Directory.Move(staging, destination);
        return Path.Combine(destination, "bin", "java.exe");
    }
}
