using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class MicrosoftSession
{
    internal string Name, Id, AccessToken, RefreshToken;
    internal DateTime Expires;
}

internal static class MicrosoftAuth
{
    internal const string ClientId = "684f9918-de13-4fad-967d-28b0530338ff";
    private const string Base = "https://login.microsoftonline.com/consumers/oauth2/v2.0/";
    private const string Scope = "XboxLive.signin offline_access";

    private static Dictionary<string, object> Request(string url, string body, string contentType, string bearer = null, bool oauth = false)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Method = body == null ? "GET" : "POST";
        request.AllowAutoRedirect = false;
        request.Timeout = 20000;
        request.ReadWriteTimeout = 20000;
        request.Accept = "application/json";
        if (bearer != null) request.Headers[HttpRequestHeader.Authorization] = "Bearer " + bearer;
        if (body != null)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            request.ContentType = contentType;
            request.ContentLength = bytes.Length;
            using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
        }
        HttpWebResponse response;
        try { response = (HttpWebResponse)request.GetResponse(); }
        catch (WebException ex)
        {
            response = ex.Response as HttpWebResponse;
            if (response == null) throw new IOException("Não foi possível conectar ao serviço de autenticação.");
            if (!oauth)
            {
                int status = (int)response.StatusCode;
                response.Dispose();
                if (url.EndsWith("/minecraft/profile") && status == 404)
                    throw new IOException("Esta conta não possui um perfil Minecraft Java. Verifique sua licença e crie seu perfil no launcher oficial.");
                throw new IOException("O serviço de autenticação respondeu com HTTP " + status + ".");
            }
        }
        using (response)
        using (var stream = response.GetResponseStream())
        using (var output = new MemoryStream())
        {
            byte[] buffer = new byte[4096]; int n;
            while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + n > 1048576) throw new IOException("Resposta de autenticação inválida.");
                output.Write(buffer, 0, n);
            }
            return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(output.ToArray()));
        }
    }
    private static string Get(Dictionary<string, object> data, string key)
    {
        object value;
        return data.TryGetValue(key, out value) ? Convert.ToString(value) : "";
    }
    private static string Required(Dictionary<string, object> data, string key)
    {
        string value = Get(data, key);
        if (string.IsNullOrWhiteSpace(value)) throw new IOException("Resposta de autenticação incompleta.");
        return value;
    }
    private static string Form(params string[] pairs)
    {
        var fields = new List<string>();
        for (int i = 0; i < pairs.Length; i += 2)
            fields.Add(Uri.EscapeDataString(pairs[i]) + "=" + Uri.EscapeDataString(pairs[i + 1]));
        return string.Join("&", fields);
    }
    private static Dictionary<string, object> OAuth(string route, params string[] pairs)
    {
        return Request(Base + route, Form(pairs), "application/x-www-form-urlencoded", null, true);
    }
    private static Dictionary<string, object> Post(string url, object payload)
    {
        return Request(url, new JavaScriptSerializer().Serialize(payload), "application/json");
    }
    private static string RandomUrl(int size)
    {
        var bytes = new byte[size];
        using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
        return Base64Url(bytes);
    }
    private static string Base64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
    internal static MicrosoftSession SignIn(CancellationToken token)
    {
        var state = RandomUrl(32);
        var verifier = RandomUrl(48);
        string challenge;
        using (var sha = System.Security.Cryptography.SHA256.Create())
            challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        string redirect = "http://localhost:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/";
        try
        {
            string address = Base + "authorize?" + Form("client_id", ClientId, "response_type", "code",
                "redirect_uri", redirect, "response_mode", "query", "scope", Scope, "state", state,
                "code_challenge", challenge, "code_challenge_method", "S256", "prompt", "select_account");
            token.ThrowIfCancellationRequested();
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
            DateTime deadline = DateTime.UtcNow.AddMinutes(10);
            while (DateTime.UtcNow < deadline)
            {
                token.ThrowIfCancellationRequested();
                if (!listener.Pending()) { if (token.WaitHandle.WaitOne(100)) token.ThrowIfCancellationRequested(); continue; }
                string code = null, error = null;
                using (var client = listener.AcceptTcpClient())
                {
                    client.ReceiveTimeout = client.SendTimeout = 3000;
                    using (var stream = client.GetStream())
                    {
                        try
                        {
                            var header = new List<byte>();
                            int value;
                            while (header.Count < 16384 && (value = stream.ReadByte()) >= 0)
                            {
                                header.Add((byte)value);
                                int n = header.Count;
                                if (n >= 4 && header[n-4] == 13 && header[n-3] == 10 && header[n-2] == 13 && header[n-1] == 10) break;
                            }
                            var line = Encoding.ASCII.GetString(header.ToArray()).Split('\n')[0].TrimEnd('\r').Split(' ');
                            Uri callback;
                            if (line.Length == 3 && line[0] == "GET" && line[1].StartsWith("/", StringComparison.Ordinal) &&
                                Uri.TryCreate(new Uri(redirect), line[1], out callback) && callback.AbsolutePath == "/" &&
                                callback.Host == "localhost" && callback.Port == new Uri(redirect).Port)
                            {
                                var query = System.Web.HttpUtility.ParseQueryString(callback.Query);
                                if (string.Equals(query["state"], state, StringComparison.Ordinal))
                                {
                                    code = query["code"]; error = query["error"];
                                }
                            }
                            bool valid = !string.IsNullOrEmpty(code) || !string.IsNullOrEmpty(error);
                            string html = valid ? "<html lang='pt-BR'><meta charset='utf-8'><title>Nerd Launcher</title><body><h1>Retorne ao Nerd Launcher</h1><p>Esta janela pode ser fechada. O resultado do login aparece no aplicativo.</p></body></html>" : "<html><body>Solicitacao invalida.</body></html>";
                            byte[] content = Encoding.UTF8.GetBytes(html);
                            byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 " + (valid ? "200 OK" : "400 Bad Request") + "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\nContent-Length: " + content.Length + "\r\n\r\n");
                            stream.Write(response, 0, response.Length);
                            stream.Write(content, 0, content.Length);
                        }
                        catch (IOException) { }
                    }
                }
                if (!string.IsNullOrEmpty(error)) throw new IOException("A autenticação Microsoft foi recusada ou cancelada.");
                if (string.IsNullOrEmpty(code)) continue;
                token.ThrowIfCancellationRequested();
                var result = OAuth("token", "client_id", ClientId, "grant_type", "authorization_code", "code", code,
                    "redirect_uri", redirect, "code_verifier", verifier, "scope", Scope);
                if (Get(result, "error").Length != 0) throw new IOException("A Microsoft recusou o retorno do login. Confira a configuração de http://localhost no registro do aplicativo.");
                token.ThrowIfCancellationRequested();
                return Exchange(result, null);
            }
            throw new IOException("O tempo para entrar na Microsoft acabou. Tente novamente.");
        }
        finally { listener.Stop(); }
    }

    private static string SessionPath(string root) { return Path.Combine(root, "microsoft-session.dat"); }
    internal static void SaveSession(string root, MicrosoftSession account)
    {
        Directory.CreateDirectory(root);
        var json = new JavaScriptSerializer().Serialize(new Dictionary<string, object> {
            {"name",account.Name}, {"id",account.Id}, {"access",account.AccessToken}, {"refresh",account.RefreshToken},
            {"expires",account.Expires.Ticks}
        });
        var bytes = System.Security.Cryptography.ProtectedData.Protect(Encoding.UTF8.GetBytes(json), null,
            System.Security.Cryptography.DataProtectionScope.CurrentUser);
        string path = SessionPath(root), temporary = path + "." + Guid.NewGuid().ToString("N") + ".part";
        try {
            File.WriteAllBytes(temporary, bytes);
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
        } finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    internal static MicrosoftSession LoadSession(string root)
    {
        try {
            string path = SessionPath(root);
            if (!File.Exists(path) || new FileInfo(path).Length > 1048576) return null;
            var bytes = System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(path), null,
                System.Security.Cryptography.DataProtectionScope.CurrentUser);
            var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(bytes));
            var account = new MicrosoftSession { Name = Required(data,"name"), Id = Required(data,"id"),
                AccessToken = Required(data,"access"), RefreshToken = Get(data,"refresh"),
                Expires = new DateTime(Convert.ToInt64(data["expires"]),DateTimeKind.Utc) };
            if (!Preferences.NicknameValid(account.Name) || !Regex.IsMatch(account.Id, @"\A[a-fA-F0-9]{32}\z") ||
                (account.Expires <= DateTime.UtcNow.AddMinutes(5) && string.IsNullOrEmpty(account.RefreshToken))) return null;
            return account;
        } catch (Exception) { return null; }
    }
    internal static void ClearSession(string root) { File.Delete(SessionPath(root)); }


    internal static MicrosoftSession Renew(MicrosoftSession session)
    {
        if (session.Expires > DateTime.UtcNow.AddMinutes(5)) return session;
        if (string.IsNullOrEmpty(session.RefreshToken)) throw new IOException("Sua sessão expirou. Entre novamente na conta Microsoft.");
        var result = OAuth("token", "client_id", ClientId, "grant_type", "refresh_token", "refresh_token", session.RefreshToken, "scope", Scope);
        if (Get(result, "error").Length != 0) throw new IOException("Sua sessão expirou. Entre novamente na conta Microsoft.");
        return Exchange(result, session.RefreshToken);
    }
    private static MicrosoftSession Exchange(Dictionary<string, object> msa, string previousRefresh)
    {
        var xbl = Post("https://user.auth.xboxlive.com/user/authenticate", new {
            Properties = new { AuthMethod = "RPS", SiteName = "user.auth.xboxlive.com", RpsTicket = "d=" + Required(msa, "access_token") },
            RelyingParty = "http://auth.xboxlive.com", TokenType = "JWT"
        });
        var xsts = Post("https://xsts.auth.xboxlive.com/xsts/authorize", new {
            Properties = new { SandboxId = "RETAIL", UserTokens = new[] { Required(xbl, "Token") } },
            RelyingParty = "rp://api.minecraftservices.com/", TokenType = "JWT"
        });
        var claims = (Dictionary<string, object>)xsts["DisplayClaims"];
        var users = (System.Collections.IList)claims["xui"];
        string uhs = Required((Dictionary<string, object>)users[0], "uhs");
        var mc = Post("https://api.minecraftservices.com/authentication/login_with_xbox",
            new { identityToken = "XBL3.0 x=" + uhs + ";" + Required(xsts, "Token") });
        string access = Required(mc, "access_token");
        var profile = Request("https://api.minecraftservices.com/minecraft/profile", null, null, access);
        string id = Required(profile, "id"), name = Required(profile, "name");
        if (!Regex.IsMatch(id, @"\A[a-fA-F0-9]{32}\z") || !Preferences.NicknameValid(name))
            throw new IOException("Perfil Minecraft inválido.");
        string refresh = Get(msa, "refresh_token");
        return new MicrosoftSession { Name = name, Id = id, AccessToken = access, RefreshToken = refresh.Length == 0 ? previousRefresh : refresh,
            Expires = DateTime.UtcNow.AddSeconds(Convert.ToInt32(mc["expires_in"])) };
    }
}
