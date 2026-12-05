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
                Directory.CreateDirectory(DirectoryPath);
                Extract("portal.loader.dll", "WebView2Loader.dll");
                core = Assembly.LoadFrom(Extract("portal.core.dll", CoreName + ".dll"));
                return core;
            }
        };
    }

    private static string Extract(string resource, string file)
    {
        var path = Path.Combine(DirectoryPath, file);
        using (var embedded = typeof(PortalSdk).Assembly.GetManifestResourceStream(resource))
        using (var sha = SHA256.Create())
        {
            if (embedded == null) throw new FileNotFoundException("Componente do portal ausente.", file);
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
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return path;
        }
    }
}
