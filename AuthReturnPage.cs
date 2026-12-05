using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

internal static class AuthReturnPage
{
    private const string Script="try{history.replaceState(null,'',location.pathname);}catch(e){}";
    private const string Css=@"
*{box-sizing:border-box}
:root{color-scheme:dark;font-family:'Segoe UI',system-ui,sans-serif;color:#f4f7ff;background:#000008}
body{margin:0;min-height:100vh;display:grid;place-items:center;padding:28px 18px;background:radial-gradient(ellipse at 50% 26%,#17132c 0%,#080b15 42%,#000008 80%)}
main{width:min(100%,510px);text-align:center}
.brand{display:block;position:relative;width:min(260px,74vw);margin:-10px auto -12px}
.brand img{display:block;width:100%;height:auto;mix-blend-mode:screen;-webkit-mask-image:radial-gradient(ellipse at center,#000 49%,#000 58%,transparent 80%);mask-image:radial-gradient(ellipse at center,#000 49%,#000 58%,transparent 80%)}
.brandtext{font-size:19px;font-weight:700;letter-spacing:.18em;padding:18px;color:#b9d5ff}
.card{background:linear-gradient(155deg,#171d2a,#10131f);border:1px solid #30384c;border-radius:24px;padding:34px 30px 26px;box-shadow:0 24px 70px #0008;position:relative;overflow:hidden}
.card:before{content:'';position:absolute;top:0;left:18%;right:18%;height:1px;background:linear-gradient(90deg,transparent,#7abeff,#9c70ff,transparent)}
.state{width:62px;height:62px;display:grid;place-items:center;margin:0 auto 19px;border-radius:50%;background:#17362e;color:#66e3aa;border:1px solid #275747;font-size:31px;font-weight:600}
.cancel .state,.invalid .state{background:#382c24;color:#ffcf8d;border-color:#634b36}
.eyebrow{margin:0;color:#93b9ff;font-size:11px;font-weight:700;letter-spacing:.18em;text-transform:uppercase}
h1{font-size:clamp(25px,5vw,32px);line-height:1.15;letter-spacing:-.035em;margin:11px 0 14px}
p{font-size:15px;line-height:1.65;margin:0;color:#aab7cd}
.next{font-weight:600;color:#e5ebf8;margin-top:18px}
.hint{border-top:1px solid #30384c;margin-top:25px;padding-top:19px;font-size:13px;color:#a1afc6}
footer{margin-top:22px;color:#8b9ab6;font-size:12px;line-height:1.7}
.dot{display:inline-block;width:7px;height:7px;border-radius:50%;background:#7abeff;box-shadow:0 0 9px #7abeff66;margin-right:6px}
@media(max-width:420px){body{padding:20px 14px}.card{padding:25px 19px 22px;border-radius:18px}.brand{width:215px}.state{width:52px;height:52px}}
";
    private static readonly Lazy<string> Animation=new Lazy<string>(()=>Resource("auth-logo.gif",1024*1024,"image/gif"));
    private static readonly Lazy<string> Still=new Lazy<string>(()=>Resource("auth-logo-still.png",1024*1024,"image/png"));
    private static string Resource(string name,int limit,string type){
        using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){
            if(input==null||input.Length<1||input.Length>limit)return null;
            using(var output=new MemoryStream()){input.CopyTo(output);return "data:"+type+";base64,"+Convert.ToBase64String(output.ToArray());}
        }
    }
    private static string Hash(string value){
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
    }
    internal static string Policy{
        get{return "default-src 'none'; img-src data:; style-src 'sha256-"+Hash(Css.Replace("\r\n","\n"))+"'; script-src 'sha256-"+Hash(Script)+"'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; object-src 'none'; connect-src 'none'";}
    }
    internal static byte[] Body(bool valid,bool received,bool cancelled){
        string kind=!valid?"invalid":received?"received":cancelled?"cancel":"invalid";
        string heading=!valid?"Retorno inválido":received?"Autorização recebida!":cancelled?"Login cancelado":"Não foi possível autorizar";
        string message=!valid?"Este retorno não corresponde à solicitação de login ativa.":received?"O Nerd Launcher recebeu a autorização da Microsoft.":cancelled?"A autorização da conta Microsoft foi cancelada ou recusada.":"A Microsoft retornou uma falha de autorização.";
        string next=received&&valid?"Retorne ao Nerd Launcher para concluir a autenticação.":"Retorne ao Nerd Launcher e tente entrar novamente.";
        // Invalid requests get the small, static brand version, without the animated payload.
        string brand="<div class='brandtext'>NERD LAUNCHER · RN TEAM</div>";
        if(valid&&Animation.Value!=null&&Still.Value!=null)
            brand="<picture class='brand'><source media='(prefers-reduced-motion: reduce)' srcset='"+Still.Value+"'><img width='300' height='300' src='"+Animation.Value+"' alt='RN Team'></picture>";
        // No user-controlled text, authorization code, state or token is interpolated.
        string html="<!doctype html><html lang='pt-BR'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><meta name='referrer' content='no-referrer'><title>Nerd Launcher · Autenticação</title><style>"+Css.Replace("\r\n","\n")+"</style><script>"+Script+"</script></head><body><main>"+brand+
            "<section class='card "+kind+"' aria-labelledby='title'><div class='state' aria-hidden='true'>"+(valid&&received?"&#10003;":"!")+"</div><div class='eyebrow'>Autenticação Microsoft</div><h1 id='title'>"+heading+"</h1><p>"+message+"</p><p class='next'>"+next+"</p><p class='hint'>Você já pode fechar esta aba com segurança.</p></section><footer><span class='dot'></span>Conexão local · Nerd Launcher Open Source<br>RN Team</footer></main></body></html>";
        return Encoding.UTF8.GetBytes(html);
    }
    internal static byte[] Headers(bool valid,int length){
        return Encoding.ASCII.GetBytes("HTTP/1.1 "+(valid?"200 OK":"400 Bad Request")+"\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store, max-age=0\r\nPragma: no-cache\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nContent-Security-Policy: "+Policy+"\r\nConnection: close\r\nContent-Length: "+length.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\r\n\r\n");
    }
    internal static void Test(){
        string ok=Encoding.UTF8.GetString(Body(true,true,false));
        string cancelled=Encoding.UTF8.GetString(Body(true,false,true));
        string failed=Encoding.UTF8.GetString(Body(true,false,false));
        string invalid=Encoding.UTF8.GetString(Body(false,false,false));
        if(!ok.Contains("Autorização recebida!")||!ok.Contains("data:image/gif;base64,")||!ok.Contains("data:image/png;base64,")||
           !ok.Contains("concluir a autenticação")||!ok.Contains(Script)||!cancelled.Contains("Login cancelado")||
           !failed.Contains("Não foi possível autorizar")||!invalid.Contains("Retorno inválido")||invalid.Contains("data:image/gif")||
           ok.Length>2*1024*1024||invalid.Length>16000||ok.Contains("https://")||ok.Contains("http://"))
            throw new IOException("Página de retorno inválida.");
        string headers=Encoding.ASCII.GetString(Headers(true,123));
        if(!headers.StartsWith("HTTP/1.1 200 OK\r\n")||!headers.Contains("Content-Length: 123\r\n")||!headers.Contains("Cache-Control: no-store")||
           !headers.Contains("Referrer-Policy: no-referrer")||!headers.Contains("Content-Security-Policy: default-src 'none'")||
           !Encoding.ASCII.GetString(Headers(false,0)).StartsWith("HTTP/1.1 400 Bad Request"))
            throw new IOException("Cabeçalhos de retorno inválidos.");
    }
}
