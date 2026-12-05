using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private PortalCatalog portal;
    private bool syncingPortal;
    private string portalMessage;
    private DateTime nextPortalAttempt, nextStatusCheck;
    private readonly CancellationTokenSource portalLifetime = new CancellationTokenSource();
    private readonly System.Windows.Forms.Timer networkTimer = new System.Windows.Forms.Timer { Interval = 60000 };

    private bool networkStarted; private void StartNetwork()
    {
        if (testing || !data.PrivacyAcknowledged || !data.BackgroundNetwork) return; if(!networkStarted){networkStarted=true;
        networkTimer.Tick += (sender, e) => {
            if (!data.BackgroundNetwork || busy || WindowState == FormWindowState.Minimized || current != "Início" && current != "Servidores") return;
            SyncPortal(false); if(current=="Início")RefreshPopular();
            if (DateTime.UtcNow >= nextStatusCheck) RefreshServers();
        };
        networkTimer.Start(); } RefreshPopular();
        RefreshServers();
        SyncPortal(false);
    }

    private void RefreshNetworkView()
    {
        if (IsDisposed || Disposing || (current != "Início" && current != "Servidores")) return;
        var scroll = viewport.AutoScrollPosition;
        Go(current);
        if (scroll != Point.Empty) viewport.AutoScrollPosition = new Point(-scroll.X, -scroll.Y);
    }

    private Server[] PingTargets()
    {
        var result = new List<Server>();
        foreach (var record in portal.Servers)
        {
            Server s;
            if (PortalCatalog.Endpoint(record.Address, record.Name, out s)) result.Add(s);
        }
        result.AddRange(data.Servers);
        return result.GroupBy(PortalCatalog.AddressKey, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToArray();
    }

    private void UpdateNetwork()
    {
        SyncPortal(true);
        RefreshServers();
    }

    private async void SyncPortal(bool force)
    {
        if (syncingPortal || testing || portalLifetime.IsCancellationRequested || !force &&
            (DateTime.UtcNow < nextPortalAttempt || PortalCatalog.Recent(portal.NewsChecked) && PortalCatalog.Recent(portal.ServersChecked))) return;
        syncingPortal = true;
        nextPortalAttempt = DateTime.UtcNow.AddMinutes(10);
        portalMessage = null;
        RefreshNetworkView();
        bool changed = false;
        try
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(portalLifetime.Token))
            using (var reader = new PortalReader())
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(65));
                var token = deadline.Token;
                await reader.Open(Handle, root, token);
                var home = await reader.Home(token); portal.ImageRevision = 2;
                token.ThrowIfCancellationRequested();
                var articles = PortalCatalog.Articles(home.News);
                if (articles.Length > 0 || home.EmptyNews)
                {
                    foreach (var item in articles)
                    {
                        var previous = portal.News.FirstOrDefault(n => n.Url == item.Url);
                        if (previous != null && item.Thumbnail == null) item.Thumbnail = previous.Thumbnail;
                    }
                    portal.News = articles;
                    portal.NewsChecked = PortalCatalog.Now;
                    changed = true;
                }
                var servers = PortalCatalog.DirectoryEntries(home.Servers);
                if (servers.Length > 0 || home.EmptyServers)
                {
                    foreach (var server in servers)
                    {
                        var previous = portal.Servers.FirstOrDefault(s => s.Page == server.Page);
                        if (previous == null) continue;
                        PortalCatalog.SetConnection(server, previous.Address, previous.ComingSoon);
                        server.Pack = previous.Pack;
                        server.DetailsChecked = previous.DetailsChecked;
                        if (server.Thumbnail == null) server.Thumbnail = previous.Thumbnail;
                    }
                    portal.Servers = PortalCatalog.IncludeConfiguredServers(servers);
                    changed = true;
                    // Save the headlines immediately, even when a server detail page is slow or unavailable.
                    SavePortal();
                    RefreshNetworkView();
                    foreach (var server in servers.OrderBy(s => s.DetailsChecked))
                    {
                        if (!force && PortalCatalog.Recent(server.DetailsChecked)) continue;
                        try
                        {
                            var details = await reader.Connection(server, token);
                            token.ThrowIfCancellationRequested();
                            PortalCatalog.SetConnection(server, details.Address, details.ComingSoon);
                            server.Pack = PortalCatalog.ValidPack(details.Pack) ? details.Pack : null;
                            server.DetailsChecked = PortalCatalog.Now;
                        }
                        catch (IOException) { }
                        catch (TimeoutException) { }
                    }
                    bool allDetailsRead = servers.All(s => PortalCatalog.Recent(s.DetailsChecked));
                    portal.ServersChecked = allDetailsRead ? PortalCatalog.Now : 0;
                    if (!allDetailsRead) portalMessage = "Algumas fichas de servidor aguardam atualização.";
                }
            }
        }
        catch (OperationCanceledException) { if (!portalLifetime.IsCancellationRequested) portalMessage = "A consulta ao site demorou para responder."; }
        catch (Exception) { portalMessage = "Site indisponível para sincronização."; }
        finally
        {
            syncingPortal = false;
            if (!portalLifetime.IsCancellationRequested && !IsDisposed && !Disposing)
            {
                if (changed) SavePortal();
                RefreshNetworkView();
                if (PingTargets().Any(s => !serverResults.ContainsKey(Address(s)))) RefreshServers();
            }
        }
    }

    private void SavePortal()
    {
        try { portal.Save(root); }
        catch (IOException) { portalMessage = "Não foi possível salvar a leitura para uso offline."; }
        catch (UnauthorizedAccessException) { portalMessage = "Não foi possível salvar a leitura para uso offline."; }
    }

    private static Bitmap DecodeThumbnail(string thumbnail)
    {
        if (PortalCatalog.Thumbnail(thumbnail) == null) return null;
        try
        {
            byte[] bytes = Convert.FromBase64String(thumbnail.Substring("data:image/jpeg;base64,".Length));
            using (var file = new MemoryStream(bytes))
            using (var img = Image.FromStream(file, false, true))
                return img.Width <= 1280 && img.Height <= 768 && img.RawFormat.Guid == System.Drawing.Imaging.ImageFormat.Jpeg.Guid ? new Bitmap(img) : null;
        }
        catch (ArgumentException) { return null; }
        catch (FormatException) { return null; }
        catch (OutOfMemoryException) { return null; } // GDI+ reports some invalid image streams as out of memory.
    }

    private sealed class FixedNewsCard : Panel
    {
        internal FixedNewsCard(int width)
        {
            Size = new Size(width, 344);
            Margin = new Padding(0, 0, 8, 16);
            BackColor = Surface;
            DoubleBuffered = true;
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); ClipRounded(this, 14); }
    }

    private sealed class NewsTitle : Control
    {
        internal NewsTitle(string value, int width)
        {
            Text = value;
            AccessibleName = value;
            Size = new Size(width, 55);
            ForeColor = Ink;
            DoubleBuffered = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
            for (int size = 14; size >= 10; size--)
            {
                using (var font = new Font("Segoe UI", size, FontStyle.Bold))
                {
                    var measured = TextRenderer.MeasureText(e.Graphics, Text, font, new Size(Width, 4096), flags);
                    if (measured.Height <= Height || size == 10)
                    {
                        TextRenderer.DrawText(e.Graphics, Text, font, ClientRectangle, Ink, flags | TextFormatFlags.EndEllipsis);
                        break;
                    }
                }
            }
        }
    }

    private static Label NewsLine(string value, int width, Color color, bool bold)
    {
        var label = LabelText(value, 10, color, bold);
        label.AutoSize = false;
        label.Size = new Size(width, 22);
        label.AutoEllipsis = true;
        return label;
    }

    private void NewsCards(FlowLayoutPanel owner, int width)
    {
        owner.Controls.Add(Row(LabelText("Novidades", 17, Ink, true),
            Btn("Ver todas no site ↗", () => OpenUrl(PortalCatalog.NewsPage)),
            Btn("Atualizar", () => SyncPortal(true))));
        string freshness = portal.NewsChecked == 0 ? "Edição incluída de 04/12/2026" :
            "Última leitura em " + new DateTime(portal.NewsChecked, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM HH:mm");
        owner.Controls.Add(LabelText(syncingPortal ? "Atualizando pelo site da Rede Nerds…" :
            string.IsNullOrEmpty(portalMessage) ? freshness : portalMessage + " " + freshness + ".", 9, Muted, false, width - 20));
        if (portal.News.Length == 0) { owner.Controls.Add(LabelText("Nenhuma novidade publicada no site.")); return; }
        int columns = width >= 870 ? 3 : width >= 630 ? 2 : 1;
        int cardWidth = (width - 8 * columns) / columns;
        FlowLayoutPanel row = null;
        for (int i = 0; i < portal.News.Length; i++)
        {
            if (i % columns == 0) { row = Row(); owner.Controls.Add(row); }
            var article = portal.News[i];
            var card = new FixedNewsCard(cardWidth);
            int inner = cardWidth - 32;
            var image = DecodeThumbnail(article.Thumbnail);
            var cover = new ArtPanel(image, false) { Location = new Point(16,16), Size = new Size(inner,160), NoUpscale = true, FitImage = true };
            ClipRounded(cover, 10);
            if (image != null) cover.Disposed += (s,e) => image.Dispose();
            else {
                var placeholder = LabelText("Rede Nerds", 14, Muted, true);
                placeholder.BackColor = Color.Transparent;
                placeholder.Location = new Point(12,12);
                cover.Controls.Add(placeholder);
            }
            card.Controls.Add(cover);
            var meta = NewsLine(string.Join(" · ", new[] { article.Category, article.Date }.Where(s => !string.IsNullOrEmpty(s))), inner, Blue, true);
            meta.Location = new Point(16,184); card.Controls.Add(meta);
            var title = new NewsTitle(article.Title,inner) { Location = new Point(16,208) };
            card.Controls.Add(title);
            var author = NewsLine(article.Author ?? "", inner, Muted, false);
            author.Location = new Point(16,266); card.Controls.Add(author);
            var read = Btn("Ler no site ↗", () => OpenUrl(article.Url));
            read.Location = new Point(16,292); read.Width = Math.Min(168,inner); card.Controls.Add(read);
            row.Controls.Add(card);
        }
    }


    private Control OfficialLine(NetworkServer record)
    {
        Server target;
        if (PortalCatalog.Endpoint(record.Address, record.Name, out target)) return ServerLine(target);
        var panel = Column();
        panel.Controls.Add(LabelText(record.Name, 11, Ink, true, 202));
        panel.Controls.Add(LabelText(record.ComingSoon ? "Em breve" : "Endereço a confirmar", 9, Color.FromArgb(232, 191, 118), false, 202));
        return panel;
    }

    private void OfficialCards(FlowLayoutPanel body)
    {
        body.Controls.Add(LabelText("Rede Nerds", 17, Ink, true));
        foreach (var record in portal.Servers)
        {
            var card = Card(Math.Min(760, WidthForPage));
            card.Name = record.Page;
            card.Controls.Add(OfficialLine(record));
            var actions = Row();
            Server server;
            if (PortalCatalog.Endpoint(record.Address, record.Name, out server))
            {
                card.Controls.Add(LabelText(record.Address, 11, Blue));
                actions.Controls.Add(Btn("Copiar endereço", () => CopyAddress(record.Address), true));
            }
            actions.Controls.Add(Btn("Página do servidor ↗", () => OpenUrl(record.Page)));
            if (PortalCatalog.ValidPack(record.Pack)) actions.Controls.Add(Btn("Modpack oficial ↗", () => OpenUrl(record.Pack)));
            card.Controls.Add(actions);
            body.Controls.Add(card);
        }
        if (portal.Servers.Length == 0) body.Controls.Add(LabelText("Nenhum servidor publicado no site."));
        body.Controls.Add(LabelText("Meus servidores", 17, Ink, true));
    }

    private void CopyAddress(string address)
    {
        try { Clipboard.SetText(address); notice = "Endereço copiado: " + address; }
        catch (System.Runtime.InteropServices.ExternalException) { notice = "Não foi possível acessar a área de transferência."; }
        Go(current);
    }

    private void NetworkShortcuts(FlowLayoutPanel row, int width)
    {

        foreach (var server in portal.Servers.Take(2))
        {
            var image = DecodeThumbnail(server.Thumbnail);
            var tile = QuickTile(server.Name, server.ComingSoon ? "Em breve" : "Ver servidor", image ?? grass, width, () =>
            {
                Go("Servidores");
                var card = viewport.Controls.Find(server.Page, true).FirstOrDefault();
                if (card != null) viewport.ScrollControlIntoView(card);
            });
            if (image != null) { ((AccentButton)tile).ContainCover = true; tile.Disposed += (s, e) => image.Dispose(); }
            row.Controls.Add(tile);

        }
        row.Controls.Add(QuickTile("Minecraft Vanilla", "Criar instância", grass, width, () => Edit(null)));
    }
}
