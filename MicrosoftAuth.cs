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
                Uri uri;
        if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||
            !new[]{"login.microsoftonline.com","user.auth.xboxlive.com","xsts.auth.xboxlive.com","api.minecraftservices.com"}.Contains(uri.Host,StringComparer.OrdinalIgnoreCase))
            throw new IOException("Serviço de autenticação não autorizado.");
        if(bearer!=null&&(uri.Host!="api.minecraftservices.com"||uri.AbsolutePath!="/minecraft/profile"))throw new IOException("Destino de credencial não autorizado.");
        var request = (HttpWebRequest)WebRequest.Create(uri);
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
    internal static bool ParseCallback(string header,int port,string state,out string code,out string error)
    {
        code=error=null;
        if(string.IsNullOrEmpty(header)||header.Length>16384||!header.EndsWith("\r\n\r\n",StringComparison.Ordinal))return false;
        string[] lines=header.Split(new[]{"\r\n"},StringSplitOptions.None);
        var line=lines[0].Split(' ');
        if(line.Length!=3||line[0]!="GET"||(line[2]!="HTTP/1.1"&&line[2]!="HTTP/1.0")||!line[1].StartsWith("/?",StringComparison.Ordinal)||line[1].Contains("#"))return false;
        string[] hosts=lines.Skip(1).Where(x=>x.StartsWith("Host:",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(hosts.Length!=1||!string.Equals(hosts[0].Substring(5).Trim(),"localhost:"+port,StringComparison.OrdinalIgnoreCase))return false;
        if(lines.Skip(1).Any(x=>x.StartsWith("Transfer-Encoding:",StringComparison.OrdinalIgnoreCase)||x.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase)))return false;
        var query=System.Web.HttpUtility.ParseQueryString(line[1].Substring(1));
        var states=query.GetValues("state");
        if(states==null||states.Length!=1||!string.Equals(states[0],state,StringComparison.Ordinal))return false;
        var codes=query.GetValues("code");var errors=query.GetValues("error");
        if(codes!=null&&codes.Length==1&&errors==null&&TokenValid(codes[0],true)&&codes[0].Length<=8192){code=codes[0];return true;}
        if(errors!=null&&errors.Length==1&&codes==null&&TokenValid(errors[0],true)&&errors[0].Length<=256){error=errors[0];return true;}
        return false;
    }
    internal static void TestCallback()
    {
        const string state="synthetic-state";
        const int port=12345;
        string prefix="GET /?state="+state+"&";
        string suffix=" HTTP/1.1\r\nHost: localhost:12345\r\n\r\n";
        string code,error;
        if(!ParseCallback(prefix+"code=synthetic-code"+suffix,port,state,out code,out error)||code!="synthetic-code"||error!=null)throw new IOException("Callback válido rejeitado.");
        foreach(var request in new[]{prefix+"code=a&code=b"+suffix,prefix+"code=a&error=denied"+suffix,prefix+"code=a&state=other"+suffix,
            prefix+"code=a"+suffix.Replace("localhost:12345","example.com"),prefix+"code=a"+suffix.TrimEnd('\r','\n'),
            prefix+"code=a"+suffix.Replace("\r\n\r\n","\r\nTransfer-Encoding: chunked\r\n\r\n"),
            "GET //localhost:12345/?state="+state+"&code=a"+suffix}){
            if(ParseCallback(request,port,state,out code,out error))throw new IOException("Callback ambíguo aceito.");
        }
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
                    client.ReceiveTimeout=1000;client.SendTimeout=1000;
                    using (var stream = client.GetStream())
                    {
                        try
                        {
                            var header=new List<byte>();
                            var requestClock=Stopwatch.StartNew();
                            int value;
                            while(header.Count<16384&&requestClock.ElapsedMilliseconds<3000&&DateTime.UtcNow<deadline){
                                token.ThrowIfCancellationRequested();
                                value=stream.ReadByte();if(value<0)break;
                                header.Add((byte)value);
                                int n=header.Count;
                                if(n>=4&&header[n-4]==13&&header[n-3]==10&&header[n-2]==13&&header[n-1]==10)break;
                            }
                            bool valid=ParseCallback(Encoding.ASCII.GetString(header.ToArray()),new Uri(redirect).Port,state,out code,out error);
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

    private static readonly byte[] BoundHeader=Encoding.ASCII.GetBytes("NLA2");
    private static string SessionPath(string root){return Vanilla.SafePath(root,"microsoft-session.dat");}
    private static byte[] Binding(string value)
    {
        if(value==null)return null;
        if(!Regex.IsMatch(value,@"\A[a-f0-9]{32}:[a-f0-9]{32}\z"))throw new IOException("Vínculo de credencial inválido.");
        return Encoding.UTF8.GetBytes("RNTeam.NerdLauncher.Session.v2:"+value);
    }
    private static bool TokenValid(string value,bool required)
    {
        if(string.IsNullOrEmpty(value))return !required;
        return value.Length<=65536&&!value.Any(c=>char.IsControl(c)||char.IsWhiteSpace(c));
    }
    private static bool SessionValid(MicrosoftSession account)
    {
        return account!=null&&Preferences.NicknameValid(account.Name)&&Regex.IsMatch(account.Id??"",@"\A[a-fA-F0-9]{32}\z")&&
            TokenValid(account.AccessToken,true)&&TokenValid(account.RefreshToken,false)&&account.Expires.Kind==DateTimeKind.Utc&&
            account.Expires<=DateTime.UtcNow.AddDays(7)&&(account.Expires>DateTime.UtcNow.AddMinutes(5)||!string.IsNullOrEmpty(account.RefreshToken));
    }
    internal static void SaveSession(string root,MicrosoftSession account,string binding=null)
    {
        if(!SessionValid(account))throw new IOException("Sessão Microsoft inválida.");
        if(binding!=null&&!binding.EndsWith(":"+account.Id.ToLowerInvariant(),StringComparison.Ordinal))throw new IOException("Credencial de outra identidade.");
        string path=SessionPath(root);
        Directory.CreateDirectory(root);
        byte[] entropy=Binding(binding),plain=null,protectedBytes=null;
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            var json=new JavaScriptSerializer().Serialize(new Dictionary<string,object>{
                {"name",account.Name},{"id",account.Id},{"access",account.AccessToken},{"refresh",account.RefreshToken},{"expires",account.Expires.Ticks}
            });
            plain=Encoding.UTF8.GetBytes(json);
            protectedBytes=System.Security.Cryptography.ProtectedData.Protect(plain,entropy,System.Security.Cryptography.DataProtectionScope.CurrentUser);
            Vanilla.RejectLinkedPath(path);
            using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                if(binding!=null)output.Write(BoundHeader,0,BoundHeader.Length);
                output.Write(protectedBytes,0,protectedBytes.Length);output.Flush(true);
            }
            Vanilla.RejectLinkedPath(path);
            if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
        }finally{
            if(plain!=null)Array.Clear(plain,0,plain.Length);
            if(protectedBytes!=null)Array.Clear(protectedBytes,0,protectedBytes.Length);
            if(entropy!=null)Array.Clear(entropy,0,entropy.Length);
            if(File.Exists(temporary))File.Delete(temporary);
        }
    }
    internal static MicrosoftSession LoadSession(string root,string binding=null)
    {
        byte[] raw=null,encrypted=null,plain=null,entropy=null;
        try{
            string path=SessionPath(root);
            if(!File.Exists(path))return null;
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(input.Length<1||input.Length>1048576)return null;
                raw=new byte[(int)input.Length];int offset=0,n;
                while(offset<raw.Length&&(n=input.Read(raw,offset,raw.Length-offset))>0)offset+=n;
                if(offset!=raw.Length)return null;
            }
            bool bound=raw.Length>BoundHeader.Length&&raw.Take(BoundHeader.Length).SequenceEqual(BoundHeader);
            if(bound&&binding==null)return null;
            entropy=bound?Binding(binding):null;
            encrypted=bound?raw.Skip(BoundHeader.Length).ToArray():raw;
            plain=System.Security.Cryptography.ProtectedData.Unprotect(encrypted,entropy,System.Security.Cryptography.DataProtectionScope.CurrentUser);
            var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(plain));
            var account=new MicrosoftSession{Name=Required(data,"name"),Id=Required(data,"id"),AccessToken=Required(data,"access"),RefreshToken=Get(data,"refresh"),
                Expires=new DateTime(Convert.ToInt64(data["expires"]),DateTimeKind.Utc)};
            if(!SessionValid(account)||binding!=null&&!binding.EndsWith(":"+account.Id.ToLowerInvariant(),StringComparison.Ordinal))return null;
            if(!bound&&binding!=null)SaveSession(root,account,binding);
            return account;
        }catch(InvalidDataException){return null;}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(System.Security.Cryptography.CryptographicException){return null;}
        catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}catch(FormatException){return null;}catch(InvalidCastException){return null;}catch(OverflowException){return null;}catch(KeyNotFoundException){return null;}
        finally{
            if(plain!=null)Array.Clear(plain,0,plain.Length);
            if(encrypted!=null&&!ReferenceEquals(encrypted,raw))Array.Clear(encrypted,0,encrypted.Length);
            if(raw!=null)Array.Clear(raw,0,raw.Length);
            if(entropy!=null)Array.Clear(entropy,0,entropy.Length);
        }
    }
    internal static void ClearSession(string root){File.Delete(SessionPath(root));}

    internal static MicrosoftSession Renew(MicrosoftSession session)
    {
        if(!SessionValid(session))throw new IOException("Sua sessão é inválida. Entre novamente na conta Microsoft.");
        if(session.Expires>DateTime.UtcNow.AddMinutes(5))return session;
        if(string.IsNullOrEmpty(session.RefreshToken))throw new IOException("Sua sessão expirou. Entre novamente na conta Microsoft.");
        var result=OAuth("token","client_id",ClientId,"grant_type","refresh_token","refresh_token",session.RefreshToken,"scope",Scope);
        if(Get(result,"error").Length!=0)throw new IOException("Sua sessão expirou. Entre novamente na conta Microsoft.");
        var renewed=Exchange(result,session.RefreshToken);
        if(!string.Equals(renewed.Id,session.Id,StringComparison.OrdinalIgnoreCase))throw new IOException("A identidade da conta renovada não corresponde à conta selecionada.");
        return renewed;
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
