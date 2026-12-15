using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NerdLauncher.Core.Platform;

namespace NerdLauncher.Core.Auth;

/// <summary>
/// Porte do MicrosoftAuth.cs: OAuth 2.0 Authorization Code + PKCE com retorno em http://localhost:&lt;porta&gt;/
/// (mesmo Client ID do Windows, que já usa redirect loopback). No Linux o navegador é aberto com xdg-open.
/// Depois troca o token por Xbox Live → XSTS → Minecraft Services, igual ao Windows.
/// </summary>
public static partial class MicrosoftAuth
{
    public const string ClientId = "684f9918-de13-4fad-967d-28b0530338ff";
    const string Base = "https://login.microsoftonline.com/consumers/oauth2/v2.0/";
    const string Scope = "XboxLive.signin offline_access";
    static readonly string[] Hosts = { "login.microsoftonline.com", "user.auth.xboxlive.com", "xsts.auth.xboxlive.com", "api.minecraftservices.com" };
    static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };

    static async Task<JsonObject> Request(string url, HttpContent? body, string? bearer, bool oauth, CancellationToken token)
    {
        var uri = Net.SafeHttp.Authorize(url, Hosts);
        if (bearer != null && (uri.Host != "api.minecraftservices.com" || uri.AbsolutePath != "/minecraft/profile")) throw new IOException("Destino de credencial não autorizado.");
        using var msg = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, uri) { Content = body };
        msg.Headers.Accept.ParseAdd("application/json");
        if (bearer != null) msg.Headers.Authorization = new("Bearer", bearer);
        using var response = await Http.SendAsync(msg, token);
        var text = await response.Content.ReadAsStringAsync(token);
        if (text.Length > 1048576) throw new IOException("Resposta de autenticação inválida.");
        if (!response.IsSuccessStatusCode && !oauth)
        {
            if (url.EndsWith("/minecraft/profile") && response.StatusCode == HttpStatusCode.NotFound)
                throw new IOException("Esta conta não possui um perfil Minecraft Java. Verifique sua licença e crie seu perfil no launcher oficial.");
            throw new IOException("O serviço de autenticação respondeu com HTTP " + (int)response.StatusCode + ".");
        }
        return JsonNode.Parse(text) as JsonObject ?? throw new IOException("Resposta de autenticação inválida.");
    }

    static string Get(JsonObject d, string k) => d[k] switch { JsonValue v when v.TryGetValue<string>(out var s) => s, JsonValue v => v.ToJsonString(), _ => "" };
    static string Required(JsonObject d, string k) { var v = Get(d, k); return string.IsNullOrWhiteSpace(v) ? throw new IOException("Resposta de autenticação incompleta.") : v; }

    static Task<JsonObject> OAuth(string route, CancellationToken token, params string[] pairs)
    {
        var form = new List<KeyValuePair<string, string>>();
        for (int i = 0; i < pairs.Length; i += 2) form.Add(new(pairs[i], pairs[i + 1]));
        return Request(Base + route, new FormUrlEncodedContent(form), null, true, token);
    }

    static Task<JsonObject> Post(string url, object payload, CancellationToken token) => Request(url, JsonContent.Create(payload), null, false, token);

    static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static bool TokenValid(string? value, bool required)
        => string.IsNullOrEmpty(value) ? !required : value.Length <= 65536 && !value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c));

    /// <summary>Valida a primeira requisição do navegador no retorno local (mesmas regras do Windows).</summary>
    public static bool ParseCallback(string header, int port, string state, out string? code, out string? error)
    {
        code = error = null;
        if (string.IsNullOrEmpty(header) || header.Length > 16384 || !header.EndsWith("\r\n\r\n", StringComparison.Ordinal)) return false;
        var lines = header.Split("\r\n");
        var line = lines[0].Split(' ');
        if (line.Length != 3 || line[0] != "GET" || line[2] is not ("HTTP/1.1" or "HTTP/1.0") || !line[1].StartsWith("/?", StringComparison.Ordinal) || line[1].Contains('#')) return false;
        var hosts = lines.Skip(1).Where(x => x.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (hosts.Length != 1 || !string.Equals(hosts[0][5..].Trim(), "localhost:" + port, StringComparison.OrdinalIgnoreCase)) return false;
        if (lines.Skip(1).Any(x => x.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase) || x.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))) return false;
        var query = System.Web.HttpUtility.ParseQueryString(line[1][1..]);
        var states = query.GetValues("state");
        if (states is not { Length: 1 } || !string.Equals(states[0], state, StringComparison.Ordinal)) return false;
        var codes = query.GetValues("code"); var errors = query.GetValues("error");
        if (codes is { Length: 1 } && errors == null && TokenValid(codes[0], true) && codes[0].Length <= 8192) { code = codes[0]; return true; }
        if (errors is { Length: 1 } && codes == null && TokenValid(errors[0], true) && errors[0].Length <= 256) { error = errors[0]; return true; }
        return false;
    }

    public static void OpenBrowser(string url)
    {
        // xdg-open é o padrão freedesktop (GNOME, KDE, XFCE...). Argumento passado sem shell.
        var start = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
        start.ArgumentList.Add(url);
        try { Process.Start(start); }
        catch (Exception ex) { throw new IOException("Não foi possível abrir o navegador (xdg-open). Instale o pacote xdg-utils.", ex); }
    }

    static byte[] Page(bool ok) => Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>Nerd Launcher</title><body style='font-family:sans-serif;background:#0d1117;color:#e6edf3;text-align:center;padding-top:15vh'><h1>" +
        (ok ? "Login recebido ✔" : "Não foi possível concluir o login") + "</h1><p>Você já pode fechar esta aba e voltar ao Nerd Launcher.</p><p style='opacity:.6'>Conexão local · Nerd Launcher Open Source · RN Team</p></body>");

    public static async Task<MinecraftAccount> SignIn(Action<string> openBrowser, CancellationToken token)
    {
        var state = Base64Url(RandomNumberGenerator.GetBytes(32));
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var redirect = "http://localhost:" + port + "/";
        try
        {
            var address = Base + "authorize?client_id=" + ClientId + "&response_type=code&redirect_uri=" + Uri.EscapeDataString(redirect) +
                "&response_mode=query&scope=" + Uri.EscapeDataString(Scope) + "&state=" + state + "&code_challenge=" + challenge +
                "&code_challenge_method=S256&prompt=select_account";
            openBrowser(address);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(10));
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(deadline.Token); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new IOException("O tempo para entrar na Microsoft acabou. Tente novamente."); }
                string? code = null, error = null;
                using (client)
                {
                    client.ReceiveTimeout = 3000; client.SendTimeout = 3000;
                    var stream = client.GetStream();
                    var header = new List<byte>();
                    var clock = Stopwatch.StartNew();
                    try
                    {
                        while (header.Count < 16384 && clock.ElapsedMilliseconds < 3000)
                        {
                            int value = stream.ReadByte(); if (value < 0) break;
                            header.Add((byte)value); int n = header.Count;
                            if (n >= 4 && header[n - 4] == 13 && header[n - 3] == 10 && header[n - 2] == 13 && header[n - 1] == 10) break;
                        }
                        bool valid = ParseCallback(Encoding.ASCII.GetString(header.ToArray()), port, state, out code, out error);
                        var body = Page(valid && !string.IsNullOrEmpty(code));
                        var head = Encoding.ASCII.GetBytes((valid ? "HTTP/1.1 200 OK" : "HTTP/1.1 400 Bad Request") + "\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + body.Length +
                            "\r\nCache-Control: no-store\r\nConnection: close\r\nX-Content-Type-Options: nosniff\r\n\r\n");
                        stream.Write(head); stream.Write(body);
                    }
                    catch (IOException) { }
                }
                if (!string.IsNullOrEmpty(error)) throw new IOException("A autenticação Microsoft foi recusada ou cancelada.");
                if (string.IsNullOrEmpty(code)) continue;
                var result = await OAuth("token", token, "client_id", ClientId, "grant_type", "authorization_code", "code", code,
                    "redirect_uri", redirect, "code_verifier", verifier, "scope", Scope);
                if (Get(result, "error").Length != 0) throw new IOException("A Microsoft recusou o retorno do login.");
                return await Exchange(result, null, token);
            }
        }
        finally { listener.Stop(); }
    }

    public static bool SessionValid(MinecraftAccount? a)
        => a != null && Regex.IsMatch(a.Name, @"\A[A-Za-z0-9_]{3,16}\z") && Regex.IsMatch(a.Id, @"\A[a-fA-F0-9]{32}\z") &&
           TokenValid(a.AccessToken, true) && TokenValid(a.RefreshToken, false) && a.Expires.Kind == DateTimeKind.Utc &&
           a.Expires <= DateTime.UtcNow.AddDays(7) && (a.Expires > DateTime.UtcNow.AddMinutes(5) || !string.IsNullOrEmpty(a.RefreshToken));

    public static async Task<MinecraftAccount> Renew(MinecraftAccount session, CancellationToken token)
    {
        if (!SessionValid(session)) throw new IOException("Sua sessão é inválida. Entre novamente na conta Microsoft.");
        if (session.Expires > DateTime.UtcNow.AddMinutes(5)) return session;
        if (string.IsNullOrEmpty(session.RefreshToken)) throw new IOException("Sua sessão expirou. Entre novamente na conta Microsoft.");
        var result = await OAuth("token", token, "client_id", ClientId, "grant_type", "refresh_token", "refresh_token", session.RefreshToken, "scope", Scope);
        if (Get(result, "error").Length != 0) throw new IOException("Sua sessão expirou. Entre novamente na conta Microsoft.");
        var renewed = await Exchange(result, session.RefreshToken, token);
        if (!string.Equals(renewed.Id, session.Id, StringComparison.OrdinalIgnoreCase)) throw new IOException("A identidade da conta renovada não corresponde à conta selecionada.");
        return renewed;
    }

    static async Task<MinecraftAccount> Exchange(JsonObject msa, string? previousRefresh, CancellationToken token)
    {
        var xbl = await Post("https://user.auth.xboxlive.com/user/authenticate", new
        {
            Properties = new { AuthMethod = "RPS", SiteName = "user.auth.xboxlive.com", RpsTicket = "d=" + Required(msa, "access_token") },
            RelyingParty = "http://auth.xboxlive.com", TokenType = "JWT"
        }, token);
        var xsts = await Post("https://xsts.auth.xboxlive.com/xsts/authorize", new
        {
            Properties = new { SandboxId = "RETAIL", UserTokens = new[] { Required(xbl, "Token") } },
            RelyingParty = "rp://api.minecraftservices.com/", TokenType = "JWT"
        }, token);
        var uhs = Required((JsonObject)((JsonArray)((JsonObject)xsts["DisplayClaims"]!)["xui"]!)[0]!, "uhs");
        var mc = await Post("https://api.minecraftservices.com/authentication/login_with_xbox", new { identityToken = "XBL3.0 x=" + uhs + ";" + Required(xsts, "Token") }, token);
        var access = Required(mc, "access_token");
        var profile = await Request("https://api.minecraftservices.com/minecraft/profile", null, access, false, token);
        string id = Required(profile, "id"), name = Required(profile, "name");
        if (!Regex.IsMatch(id, @"\A[a-fA-F0-9]{32}\z") || !Regex.IsMatch(name, @"\A[A-Za-z0-9_]{3,16}\z")) throw new IOException("Perfil Minecraft inválido.");
        var refresh = Get(msa, "refresh_token");
        return new MinecraftAccount { Name = name, Id = id, AccessToken = access, RefreshToken = refresh.Length == 0 ? previousRefresh : refresh,
            Expires = DateTime.UtcNow.AddSeconds(int.Parse(Get(mc, "expires_in"))) };
    }
}

/// <summary>Sessão salva cifrada (LocalProtector) em microsoft-session.dat, permissão 0600.</summary>
public sealed class SessionStore
{
    readonly string path; readonly LocalProtector protector;
    const string Purpose = "RNTeam.NerdLauncher.Session.v2";
    public SessionStore(string root, LocalProtector protector) { path = Path.Combine(root, "microsoft-session.dat"); this.protector = protector; }

    public void Save(MinecraftAccount account)
    {
        if (!MicrosoftAuth.SessionValid(account)) throw new IOException("Sessão Microsoft inválida.");
        var plain = JsonSerializer.SerializeToUtf8Bytes(new { name = account.Name, id = account.Id, access = account.AccessToken, refresh = account.RefreshToken, expires = account.Expires.Ticks });
        try { LocalProtector.WritePrivateFile(path, protector.Protect(plain, Purpose)); }
        finally { Array.Clear(plain); }
    }

    public MinecraftAccount? Load()
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 1048576) return null;
            var plain = protector.Unprotect(File.ReadAllBytes(path), Purpose);
            try
            {
                var d = JsonNode.Parse(plain) as JsonObject;
                if (d == null) return null;
                var a = new MinecraftAccount
                {
                    Name = (string?)d["name"] ?? "", Id = (string?)d["id"] ?? "", AccessToken = (string?)d["access"] ?? "", RefreshToken = (string?)d["refresh"],
                    Expires = new DateTime((long?)d["expires"] ?? 0, DateTimeKind.Utc)
                };
                return MicrosoftAuth.SessionValid(a) ? a : null;
            }
            finally { Array.Clear(plain); }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or JsonException or InvalidOperationException or FormatException or ArgumentException) { return null; }
    }

    public void Clear() { if (File.Exists(path)) File.Delete(path); }
}
