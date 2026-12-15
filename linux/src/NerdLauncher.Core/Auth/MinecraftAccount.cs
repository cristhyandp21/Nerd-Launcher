namespace NerdLauncher.Core.Auth;

/// <summary>Sessão Microsoft/Minecraft (equivalente ao MicrosoftSession do Windows).</summary>
public sealed class MinecraftAccount
{
    public string Name { get; set; } = "";
    public string Id { get; set; } = "";
    public string AccessToken { get; set; } = "";
    public string? RefreshToken { get; set; }
    public DateTime Expires { get; set; }
}
