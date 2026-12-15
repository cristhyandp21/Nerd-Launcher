using System.Text.RegularExpressions;

namespace NerdLauncher.Core.Game;

public static partial class Versions
{
    [GeneratedRegex(@"\A[1-9][0-9]?\.[0-9]{1,2}(\.[0-9]{1,2})?\z")] private static partial Regex IdRegex();

    /// <summary>Mesma regra do Windows: releases a partir da 1.12.2 (inclui o novo esquema 26.x).</summary>
    public static bool Supports(string? id)
        => id != null && IdRegex().IsMatch(id) && Version.TryParse(id, out var v) && v >= new Version(1, 12, 2);

    public static readonly string[] IncludedReleases = (
        "26.2 26.1 1.21.11 1.21.10 1.21.9 1.21.8 1.21.7 1.21.6 1.21.5 1.21.4 1.21.3 1.21.2 1.21.1 1.21 " +
        "1.20.6 1.20.5 1.20.4 1.20.3 1.20.2 1.20.1 1.20 1.19.4 1.19.3 1.19.2 1.19.1 1.19 " +
        "1.18.2 1.18.1 1.18 1.17.1 1.17 1.16.5 1.16.4 1.16.3 1.16.2 1.16.1 1.16 " +
        "1.15.2 1.15.1 1.15 1.14.4 1.14.3 1.14.2 1.14.1 1.14 1.13.2 1.13.1 1.13 1.12.2").Split(' ');

    // Manifestos Vanilla conhecidos byte a byte (copiados do GameFiles.cs do Windows).
    internal static readonly Dictionary<string, string> OfflineMetadata = new()
    {
        { "1.12.2", "832d95b9f40699d4961394dcf6cf549e65f15dc5" },
        { "1.13.2", "fa3ddc22146c46bfeb0e9d322c6f83b937e25005" },
        { "1.16.5", "fba9f7833e858a1257d810d21a3a9e3c967f9077" },
        { "1.20.1", "3ecf2cab995685d345a257326ba72192b7911250" },
        { "1.21.1", "ff28881989ffb510d0a02b605b0aeff6aebc314b" },
        { "1.21.11", "c31ecfe312733cd148b29153a67639c60c640b0f" },
        { "26.1", "b8f6498ca1d64b8bdec8f9fa2c639b910121e574" },
        { "26.2", "d367f3dfbc0b3e14688df2311359deb609b234e3" }
    };

    public static bool ForgeFamily(string? loader) => loader is "forge" or "neoforge";

    public static string LoaderName(string? loader) => loader switch
    {
        "fabric" => "Fabric", "quilt" => "Quilt", "forge" => "Forge", "neoforge" => "NeoForge", _ => "Vanilla"
    };

    [GeneratedRegex(@"\A[0-9][A-Za-z0-9.+_-]{0,79}\z")] private static partial Regex LoaderVersionRegex();

    public static bool LoaderSelection(string? loader, string? version)
        => string.IsNullOrEmpty(loader) ? string.IsNullOrEmpty(version)
         : (loader is "fabric" or "quilt" || ForgeFamily(loader)) && LoaderVersionRegex().IsMatch(version ?? "");

    public static bool LoaderGameSupported(string? loader, string? game) => loader switch
    {
        "forge" => game == "1.20.1",
        "neoforge" => game == "1.21.1",
        _ => Supports(game)
    };

    /// <summary>Mesma regra do Windows (aceita perfis criados lá); ver LinuxSupportsLoader para o que roda aqui.</summary>
    public static bool CompatibleLoader(string? loader, string? game, string? version)
        => LoaderSelection(loader, version) && LoaderGameSupported(loader, game) &&
           (loader != "forge" || Regex.IsMatch(version ?? "", @"\A47\.\d+\.\d+\z")) &&
           (loader != "neoforge" || Regex.IsMatch(version ?? "", @"\A21\.1\.\d+(?:-beta)?\z"));

    /// <summary>Loaders que a edição Linux sabe instalar: Vanilla, Fabric, Quilt, Forge (1.20.1) e NeoForge (1.21.1).
    /// As versões aceitas de Forge/NeoForge são as mesmas do Windows (CompatibleLoader), ver ADR-025.</summary>
    public static bool LinuxSupportsLoader(string? loader) => string.IsNullOrEmpty(loader) || loader is "fabric" or "quilt" || ForgeFamily(loader);

    internal static Version Rank(string text)
        => Version.TryParse(text.Split('-', '+')[0], out var v) ? v : new Version(0, 0);
}
