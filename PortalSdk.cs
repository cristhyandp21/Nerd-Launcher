using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

internal static class PortalSdk
{
    internal const string Version = "1.0.2903.40";
    private const string CoreName = "Microsoft.Web.WebView2.Core";
    private static readonly object Gate = new object();
    private static Assembly core;
    internal static string DirectoryPath
    {
        get {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RN Team", "Nerd Launcher", "components", "webview2", Version, "x64");
        }
    }

    internal static void Register()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
        {
            var name = new AssemblyName(args.Name);
            if (name.Name != CoreName || name.Version == null || name.Version.ToString() != Version ||
                BitConverter.ToString(name.GetPublicKeyToken() ?? new byte[0]).Replace("-", "") != "2A8AB48044D2601E") return null;
            lock (Gate)
            {
                if (core != null) return core;
                Vanilla.RejectLinkedPath(DirectoryPath);Directory.CreateDirectory(DirectoryPath);
                Extract("portal.loader.dll", "WebView2Loader.dll");
                core = Assembly.LoadFrom(Extract("portal.core.dll", CoreName + ".dll"));
                return core;
            }
        };
    }

    private static string Extract(string resource, string file)
    {
                return ExtractVerified(DirectoryPath,resource,file);
    }
    private static string ExtractVerified(string directory,string resource,string file)
    {
        var path=Vanilla.SafePath(directory,file);
        string expected=resource=="portal.core.dll"?"88a3b62f45225a811cdb85df6dfd95c2bff9a0e43e3b04f813b125eaca56cc9f":
            resource=="portal.loader.dll"?"462b36fd1be6ca9f7563466a89e57c41ef4a4def3e0a84fa885d203aea4a3aaf":null;
        if(expected==null)throw new IOException("Componente não autorizado.");
        using (var embedded = typeof(PortalSdk).Assembly.GetManifestResourceStream(resource))
        using (var sha = SHA256.Create())
        {
            if (embedded == null) throw new FileNotFoundException("Componente do portal ausente.", file);
            if(!string.Equals(BitConverter.ToString(sha.ComputeHash(embedded)).Replace("-",""),expected,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Hash do componente incorporado não confere.");
            embedded.Position=0;
            var info = new FileInfo(path);
            if (info.Exists && info.Length == embedded.Length)
            {
                using (var installed = File.OpenRead(path))
                    if (sha.ComputeHash(installed).SequenceEqual(sha.ComputeHash(embedded))) return path;
                embedded.Position = 0;
            }
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    embedded.CopyTo(output);
                Vanilla.RejectLinkedPath(path);if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            Vanilla.RejectLinkedPath(path);
            using(var verified=File.OpenRead(path))if(!string.Equals(BitConverter.ToString(sha.ComputeHash(verified)).Replace("-",""),expected,StringComparison.OrdinalIgnoreCase))throw new IOException("Componente instalado divergente.");
            return path;
        }
    }
    internal static bool ResourceAllowed(string address,string method,string context)
    {
        Uri uri;
        if(!Uri.TryCreate(address,UriKind.Absolute,out uri)||uri.Scheme!="https"||!uri.IsDefaultPort||
            uri.UserInfo.Length!=0||!uri.Host.Equals("redenerds.com.br",StringComparison.OrdinalIgnoreCase)||
            (method!="GET"&&method!="HEAD"))return false;
        string path=uri.AbsolutePath;
        switch(context){
            case "Document":return PortalCatalog.IsOfficial(address,@"\A/\z")||PortalCatalog.ServerPage(address);
            case "Script":return path.EndsWith(".js",StringComparison.OrdinalIgnoreCase);
            case "Stylesheet":return path.EndsWith(".css",StringComparison.OrdinalIgnoreCase);
            case "XmlHttpRequest":case "Fetch":
                return new[]{"/api/servidores_api.php","/api/parceiros_api.php","/api/novidades_api.php","/api/status_wiki.php","/shared/navbar.html","/shared/footer.html"}.Contains(path,StringComparer.OrdinalIgnoreCase);
            case "Image":
                return path.StartsWith("/assets/novidades/",StringComparison.OrdinalIgnoreCase)||
                    path.StartsWith("/assets/servidores/icons/",StringComparison.OrdinalIgnoreCase);
            default:return false;
        }
    }
    internal static void TestSecurity()
    {
        if(!ResourceAllowed("https://redenerds.com.br/index.js?v=10","GET","Script")||
            !ResourceAllowed("https://redenerds.com.br/api/novidades_api.php?limit=3","GET","Fetch")||
            !ResourceAllowed("https://redenerds.com.br/assets/servidores/icons/a.png","GET","Image")||
            ResourceAllowed("https://example.com/a.js","GET","Script")||
            ResourceAllowed("https://redenerds.com.br.example.com/a.js","GET","Script")||
            ResourceAllowed("https://redenerds.com.br/api/servidores_api.php","POST","Fetch")||
            ResourceAllowed("https://redenerds.com.br/api/other.php","GET","Fetch")||
            ResourceAllowed("https://redenerds.com.br/index.js","GET","Websocket")||
            ResourceAllowed("http://redenerds.com.br/index.js","GET","Script"))
            throw new IOException("Política de recursos do portal inválida.");
        string root=Path.Combine(Path.GetTempPath(),"nl-sdk-fixture-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string path=ExtractVerified(root,"portal.loader.dll","WebView2Loader.dll");
            byte[] original=File.ReadAllBytes(path);
            File.WriteAllText(path,"fixture; not a DLL");
            ExtractVerified(root,"portal.loader.dll","WebView2Loader.dll");
            if(!File.ReadAllBytes(path).SequenceEqual(original))throw new IOException("Componente alterado não reparado.");
            bool rejected=false;try{ExtractVerified(root,"unknown.dll","bad.dll");}catch(IOException){rejected=true;}
            if(!rejected)throw new IOException("Componente desconhecido aceito.");
        }finally{Directory.Delete(root,true);}
    }

}
