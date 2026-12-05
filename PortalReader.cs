using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

public sealed class PublicHome
{
    public NetworkArticle[] News { get; set; }
    public NetworkServer[] Servers { get; set; }
    public bool EmptyNews { get; set; } public bool ImagesPending { get; set; }
    public bool EmptyServers { get; set; }
}

public sealed class PublicConnection
{
    public string Name { get; set; }
    public string Address { get; set; }
    public string Pack { get; set; }
    public bool ComingSoon { get; set; }
}

// Reads the same published cards a visitor sees. The site owns its requests and authentication.
internal sealed class PortalReader : IDisposable
{
    private CoreWebView2Controller controller;
    private CoreWebView2 web;
    private bool disposed;
    private static bool loaderConfigured;

    internal async Task Open(IntPtr parent, string root, CancellationToken token)
    {
        if (!loaderConfigured)
        {
            CoreWebView2Environment.SetLoaderDllFolderPath(PortalSdk.DirectoryPath);
            loaderConfigured = true;
        }
        string folder = Path.Combine(root, "portal-web");
        var env = await Bounded(CoreWebView2Environment.CreateAsync(null, folder, null), 15000, token);
        var options = env.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        var creating = env.CreateCoreWebView2ControllerAsync(parent, options);
        try { controller = await Bounded(creating, 10000, token); }
        catch
        {
            CloseLateController(creating);
            throw;
        }
        controller.Bounds = new Rectangle(0, 0, 1024, 768);
        controller.IsVisible = false;
        web = controller.CoreWebView2;
        var settings = web.Settings;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.AreDevToolsEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        web.PermissionRequested += (s, e) => e.State = CoreWebView2PermissionState.Deny;
        web.BasicAuthenticationRequested += (s, e) => e.Cancel = true;
        web.NewWindowRequested += (s, e) => e.Handled = true;
        web.DownloadStarting += (s, e) => e.Cancel = true;
        web.NavigationStarting += (s, e) => {
            if (!PortalCatalog.IsOfficial(e.Uri, @"\A/\z") && !PortalCatalog.ServerPage(e.Uri)) e.Cancel = true;
        };
        // The portal's cards only need the first-party page, its scripts, and their thumbnails.
        web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        web.WebResourceRequested += (s, e) =>
        {
            Uri uri;
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
                !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.Host != "redenerds.com.br" && e.ResourceContext != CoreWebView2WebResourceContext.Script &&
                    e.ResourceContext != CoreWebView2WebResourceContext.Stylesheet ||
                e.ResourceContext == CoreWebView2WebResourceContext.Media ||
                e.ResourceContext == CoreWebView2WebResourceContext.Font ||
                e.ResourceContext == CoreWebView2WebResourceContext.Image &&
                    !uri.AbsolutePath.StartsWith("/assets/novidades/", StringComparison.OrdinalIgnoreCase) &&
                    !uri.AbsolutePath.StartsWith("/assets/servidores/icons/", StringComparison.OrdinalIgnoreCase))
                e.Response = env.CreateWebResourceResponse(null, 204, "No Content", "");
        };
    }

    private static async void CloseLateController(Task<CoreWebView2Controller> creating)
    {
        try { (await creating).Close(); } catch (Exception) { }
    }

    private static async Task<T> Bounded<T>(Task<T> task, int milliseconds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using (var timer = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            if (await Task.WhenAny(task, Task.Delay(milliseconds, timer.Token)) == task)
            {
                timer.Cancel();
                return await task;
            }
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("O site demorou para responder.");
        }
    }

    private async Task Navigate(string url, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var complete = new TaskCompletionSource<bool>();
        EventHandler<CoreWebView2NavigationCompletedEventArgs> handler = (s, e) => complete.TrySetResult(e.IsSuccess);
        // Keep the original web reference so a cancelled navigation cannot detach from a newer controller.
        var page = web;
        page.NavigationCompleted += handler;
        try
        {
            page.Navigate(url);
            if (!await Bounded(complete.Task, 12000, token))
                throw new IOException("O portal está indisponível.");
        }
        finally { if (!disposed) page.NavigationCompleted -= handler; }
    }

    private async Task<T> Read<T>(string url, string script, Func<T, bool> ready, CancellationToken token,
        Func<T, bool> usable = null) where T : class
    {
        await Navigate(url, token);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        T partial = null;
        do
        {
            token.ThrowIfCancellationRequested();
            var json = await Bounded(web.ExecuteScriptAsync(script), 3000, token);
            if (!string.IsNullOrEmpty(json) && json != "null" && json.Length <= 16 * 1024 * 1024)
            {
                var result = PortalCatalog.Serializer().Deserialize<T>(json);
                if (result != null && ready(result)) return result;
                if (result != null && usable != null && usable(result)) partial = result;
            }
            await Task.Delay(300, token);
        } while (clock.ElapsedMilliseconds < 6500);
        if (partial != null) return partial;
        throw new IOException("O portal ainda não publicou os dados desta página.");
    }

    internal Task<PublicHome> Home(CancellationToken token)
    {
        return Read<PublicHome>(PortalCatalog.Site + "/", HomeScript,
            value => (value.News != null && value.News.Length > 0 || value.EmptyNews)
                && (value.Servers != null && value.Servers.Length > 0 || value.EmptyServers) && !value.ImagesPending, token,
            value => value.News != null && value.News.Length > 0 || value.EmptyNews ||
                value.Servers != null && value.Servers.Length > 0 || value.EmptyServers);
    }

    internal Task<PublicConnection> Connection(NetworkServer server, CancellationToken token)
    {
        if (!PortalCatalog.ServerPage(server.Page)) throw new InvalidDataException("Página de servidor inválida.");
        return Read<PublicConnection>(server.Page, ConnectionScript, info =>
        {
            Server endpoint;
            return string.Equals(PortalCatalog.Text(info.Name, 64), server.Name, StringComparison.OrdinalIgnoreCase) &&
                (info.ComingSoon || PortalCatalog.Endpoint(info.Address, server.Name, out endpoint));
        }, token);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (controller != null) { controller.Close(); controller = null; }
        web = null;
    }

    private const string HomeScript = @"(() => {
      if (location.origin !== 'https://redenerds.com.br' || location.pathname !== '/') return null;
      const news = document.querySelector('#news-container');
            const servers = document.querySelector('#servers-carousel-track');
      const images = Array.from(news?.querySelectorAll('img.news-img') || []).slice(0,3).concat(Array.from(servers?.querySelectorAll('img') || []).slice(0,24));
      images.forEach(img => img.loading = 'eager');
      const text = (el, sel) => el.querySelector(sel)?.textContent.trim() || '';
      const thumb = (img, w, h) => {
        if (!img || !img.complete || !img.naturalWidth) return null;
        try {
          if (new URL(img.currentSrc || img.src).origin !== location.origin) return null;
          const out = document.createElement('canvas');
          const scale = Math.min(1, w / img.naturalWidth, h / img.naturalHeight);
          out.width = Math.max(1, Math.round(img.naturalWidth * scale));
          out.height = Math.max(1, Math.round(img.naturalHeight * scale));
          const ctx = out.getContext('2d');
          ctx.fillStyle = '#191f2d';
          ctx.fillRect(0,0,out.width,out.height);
          ctx.imageSmoothingQuality = 'high';
          ctx.drawImage(img,0,0,out.width,out.height);
          let data = out.toDataURL('image/jpeg', .94);
          if (data.length > 550000) data = out.toDataURL('image/jpeg', .83);
          return data.length <= 550000 ? data : null;
        } catch { return null; }
      };
      return {
        News: Array.from(news?.querySelectorAll('a[href]') || []).slice(0,3).map(a=>({
          Title:text(a,'.news-div-title, h3'), Category:text(a,'.news-div-tag'), Date:text(a,'.news-div-date'),
          Author:text(a,'.author span'), Url:a.href, Thumbnail:thumb(a.querySelector('img.news-img'),1280,720)
        })),
        Servers:Array.from(servers?.querySelectorAll('a[href]') || []).slice(0,24).map(a=>({
          Name:text(a,'h3'), Page:a.href, Thumbnail:thumb(a.querySelector('img'),768,768)
        })),
        ImagesPending: images.some(img => !img.complete), EmptyNews: /nenhuma (novidade|atualização)|nenhum comunicado/i.test(news?.innerText || ''),
        EmptyServers: /nenhum servidor/i.test(servers?.innerText || '')
      };
    })()";

    private const string ConnectionScript = @"(() => {
      if (location.origin !== 'https://redenerds.com.br' || !/^\/servidores\/?$/.test(location.pathname)) return null;
      const button = document.querySelector('#btn-hero-copy-ip');
      const heading = document.querySelector('#server-section-title');
      if (!button || !heading) return null;
      let address = '', soon = false, parent = button.parentElement;
      for (let depth = 0; parent && depth < 4 && !address && !soon; depth++, parent = parent.parentElement) {
        const leaves = Array.from(parent.querySelectorAll('code,span,strong,p'), el=>el.childElementCount ? '' : el.innerText);
        for (const value of parent.innerText.split(/\r?\n/).concat(leaves).map(s=>(s || '').trim())) {
          if (/^em breve[.!…]*$/i.test(value)) { soon=true; break; }
          if (/^(?:[a-z0-9-]+(?:\.[a-z0-9-]+)+|\[[0-9a-f:]+\])(?::[0-9]{1,5})?$/i.test(value)) { address=value; break; }
        }
      }
      return { Name:heading.textContent.trim(), Address:address, ComingSoon:soon,
               Pack:document.querySelector('#btn-modpack[href]')?.href || null };
    })()";
}
