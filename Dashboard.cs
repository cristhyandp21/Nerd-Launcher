using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

internal static class Entry
{
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length>0&&args[0]=="--apply-update")return LauncherUpdates.Apply(args); if(args.Length>0&&args[0]=="--apply-signed-update")return SignedUpdateInstaller.Apply(args);
        if(args.Length==2&&args[0]=="--cf-visual-self-test"){try{ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;Vanilla.TestCfVisualLive(args[1]);return 0;}catch(Exception ex){File.WriteAllText("nerd-cf-visual-test-error.txt",ex.ToString());return 1;}} if (args.Length == 1 && args[0] == "--catalog-self-test")
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                CurseForgeCatalog.TestProviderFallback();
                CurseForgeCatalog.TestLiveCatalog();
                return 0;
            }
            catch (Exception ex) { File.WriteAllText("nerd-catalog-test-error.txt", ex.ToString()); return 1; }
        }
        if(args.Length==1&&args[0]=="--cf-override-self-test"){
            try{Vanilla.TestCfPackOverrides();return 0;}
            catch(Exception ex){File.WriteAllText("nerd-cf-override-test-error.txt",ex.ToString());return 1;}
        }
        if(args.Length==1&&args[0]=="--security-self-test"){
            try{InstancePackArt.Test();Dashboard.TestUninstallRegistration();LauncherUpdates.Test();UpdateSignature.Test();OfficialPackManifest.Test();Vanilla.TestOfficialPackEndpoint();SignedUpdateInstaller.Test();Vanilla.TestSecurePaths();Vanilla.TestRuntimeIntegrity();Vanilla.TestJavaDetection();Vanilla.TestCfManual();Vanilla.TestCfExternal();Vanilla.TestCfPackOverrides();CurseForgeCatalog.TestProviderFallback();Vanilla.TestTrustedCache();MicrosoftAuth.TestCallback();InstanceActivation.Test();AccountStore.Test();PortalSdk.TestSecurity();PortalImages.Test();Dashboard.TestPrivacyRevision();Dashboard.TestGameLogRedaction();return 0;}
            catch(Exception ex){File.WriteAllText("nerd-security-test-error.txt",ex.ToString());return 1;}
        }
        if(args.Length==3&&args[0]=="--official-install-self-test"){try{ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;Vanilla.TestRnInstall(args[1],args[2]);return 0;}catch(Exception ex){File.WriteAllText("nerd-official-install-test-error.txt",ex.ToString());return 1;}} if(args.Length==1&&args[0]=="--official-self-test"){try{ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;Vanilla.TestRnOfficial();return 0;}catch(Exception ex){File.WriteAllText("nerd-official-test-error.txt",ex.ToString());return 1;}} if(args.Length==1&&args[0]=="--curseforge-self-test"){try{ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;Vanilla.TestCurseForgeLive();return 0;}catch(Exception ex){File.WriteAllText("nerd-cf-test-error.txt",ex.ToString());return 1;}} PortalSdk.Register();
        return Run(args);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int Run(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        ServicePointManager.DefaultConnectionLimit = 10;
        if (args.Length == 1 && args[0] == "--self-test")
        {
            try
            {
                using (var test = new Dashboard(true))
                {
                    foreach (var page in Dashboard.Pages) test.Go(page);
                    test.ExportPreview(); test.ExportNetworkPreview(); test.TestPopups();test.TestUninstallSettings(); test.TestAvatar(); test.TestNetworkTiles(); test.TestHeaderSearch(); test.TestResponsive(); test.TestLaunchStatus(); test.TestSkins(); test.TestQuickSearch(); test.TestGrassLogo(); test.TestPopularShortcuts(); test.TestHomeServers();test.TestTransferPages(); test.TestTray(); test.TestUpdateNotice(); InstancePackArt.Test();Dashboard.TestUninstallRegistration();LauncherUpdates.Test();UpdateSignature.Test();OfficialPackManifest.Test();Vanilla.TestOfficialPackEndpoint();SignedUpdateInstaller.Test(); Vanilla.TestSecurePaths(); Vanilla.TestRuntimeIntegrity();Vanilla.TestJavaDetection();Vanilla.TestCfManual();Vanilla.TestCfExternal();Vanilla.TestCfPackOverrides();CurseForgeCatalog.TestProviderFallback();Vanilla.TestTrustedCache(); MicrosoftAuth.TestCallback();InstanceActivation.Test(); PortalSdk.TestSecurity();PortalImages.Test();Dashboard.TestPrivacyRevision(); Vanilla.TestLoaderProfiles(); Vanilla.TestPackInstall();Vanilla.TestExplorePlay();test.TestExplorePlayCards(); Vanilla.TestPackManager(); Vanilla.TestPackMigration(); Vanilla.TestCompactPackBackup(); Vanilla.TestPackRestore(); Vanilla.TestModManager(); test.TestLoaderPicker(); test.TestModManagerUi(); test.TestStableRendering(); test.TestStyledSelect(); test.TestNavigationHistory(); test.TestDetailedServers(); AccountStore.Test(); test.TestMultiAccountsUi(); test.TestNavigationMotion(); LauncherSplash.ExportPreview();
                }
                return 0;
            }
            catch (Exception ex) { File.WriteAllText("nerd-self-test-error.txt", ex.ToString()); return 1; }
        }
        bool first;
        using (var gate = new Mutex(true, @"Local\RNTeam.NerdLauncher", out first))
        {
            if(!first){
                if(!InstanceActivation.Signal(InstanceActivation.Name,3000))
                    Dashboard.StandaloneNotice("Nerd Launcher","Não foi possível restaurar a janela. Abra o ícone na bandeja do Windows ou encerre a versão anterior do launcher.");
                return 0;
            }
            using(var activation=InstanceActivation.Create(InstanceActivation.Name)){
                LauncherSplash.ShowIntro();
                using(var window=new Dashboard(false))
                using(var activationTimer=window.ListenForActivation(activation)){
                    SignedUpdateInstaller.SignalHealthy(args);
                    if(window.EnsureAccount())Application.Run(window);
                }
            }
        }
        return 0;
    }
}

internal sealed partial class Dashboard : Form
{
    internal static readonly string[] Pages = { "Início", "Instâncias", "Explorar", "Servidores", "Downloads", "Skins", "Conta", "Configurações" };
    private static readonly Color Bg = Color.FromArgb(12, 15, 23);
    private static readonly Color Nav = Color.FromArgb(19, 23, 35);
    private static readonly Color Surface = Color.FromArgb(25, 31, 45);
    private static readonly Color Border = Color.FromArgb(52, 61, 82);
    private static readonly Color Ink = Color.FromArgb(244, 247, 255);
    private static readonly Color Muted = Color.FromArgb(161, 175, 198);
    private static readonly Color Blue = Color.FromArgb(122, 190, 255);
    private static readonly Color Purple = Color.FromArgb(92, 75, 220);
    private readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
    private readonly Dictionary<string, string> serverResults = new Dictionary<string, string>();
    private readonly Image[] art; private readonly Image grass = GrassIcon();
    private readonly BufferedViewport viewport = new BufferedViewport { Dock = DockStyle.Fill }; private ViewportWheel viewportWheel;
    private readonly TextBox global = Input(370, 100);
    private readonly Button user = Btn("", null);
    private readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RN Team", "Nerd Launcher");
    private readonly System.Windows.Forms.Timer resizeDelay = new System.Windows.Forms.Timer { Interval = 100 };
    private readonly string preferences;
    private readonly bool testing;
    private bool preserveDamagedPreferences;
    private Preferences data;
    private string current = "Início";
    private string notice, activity = "Nenhuma atividade nesta sessão.";
    private bool busy, searching, readingServers;
    private string query = "", packError = "";
    private int filter;
    private Pack[] packs;

    private MicrosoftSession microsoftAccount; private bool signingIn;

    internal Dashboard(bool testing)
    {
        this.testing = testing;
        portal = testing ? PortalCatalog.Included() : PortalCatalog.Load(root);
        preferences = Path.Combine(root, "profiles.json");
        try { data = testing ? new Preferences() : Preferences.Load(preferences); }
        catch (Exception)
        {
            preserveDamagedPreferences = true;
            if (File.Exists(preferences + ".bak"))
            {
                try { data = Preferences.Load(preferences + ".bak"); }
                catch (Exception) { }
            }
            notice = data == null ? "Falha ao ler os perfis. Uma cópia do arquivo original será preservada ao salvar." :
                "Os perfis foram recuperados da última cópia de segurança.";
            if (data == null) data = new Preferences();
        }
        InitAccounts();
        art = new[] { "city", "farm", "castle", "sky" }.Select(ReadArt).ToArray();
        using (var iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("nerd.ico"))
            if (iconStream != null) using (var icon = new Icon(iconStream)) Icon = (Icon)icon.Clone();
        Text = "Nerd Launcher · RN Team";
        StartPosition = FormStartPosition.CenterScreen;
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize = new Size(Math.Min(1040, screen.Width), Math.Min(680, screen.Height));
        ClientSize = new Size(Math.Min(1280, screen.Width - 32), Math.Min(800, screen.Height - 56));
        BackColor = Bg;
        ForeColor = Ink;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        DoubleBuffered = true;

        var side = new NavigationPanel();
        side.FlowDirection = FlowDirection.TopDown;
        side.WrapContents = false;
        side.AutoSize = false;
        side.Dock = DockStyle.Left;
        side.AutoScroll = true;
        side.Width = 224;
        side.BackColor = Nav;
        side.Padding = new Padding(16, 24, 16, 16);
        side.Controls.Add(new Mark());
        var symbols = new[] { "\uE80F", "\uE8B7", "\uE721", "\uE968", "\uE896", "\uE790", "\uE77B", "\uE713" };
        for (int i = 0; i < Pages.Length; i++)
        {
            string label = Pages[i];
            var link = (AccentButton)Btn(label, () => Go(label));
            link.Glyph = symbols[i];
            link.AutoSize = false;
            link.Size = new Size(192, 48);
            link.TextAlign = ContentAlignment.MiddleLeft;
            link.FlatAppearance.BorderSize = 0;
            link.Margin = new Padding(0, 0, 0, 8);
            buttons.Add(label, link);
            side.Controls.Add(link);
        }

        var header = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Nav, Padding = new Padding(24, 16, 24, 16) };
        global.AccessibleName = "Buscar modpacks (Ctrl+K)";
        user.Click += (sender, e) => ShowAccountMenu();
        user.Dock = DockStyle.None;
        user.Width = 232;
        headerSearch = new SearchBar(global, StartQuickSearch);

        var searchRow = new Panel { BackColor = Nav }; searchRow.Controls.Add(headerSearch);
        searchRow.Dock = DockStyle.None;
        searchRow.AutoSize = false;
        header.Controls.Add(searchRow);
        header.Controls.Add(user);
        InitHistory(header); Action arrangeHeader=()=>{
            int w=header.ClientSize.Width;
            int accountWidth=Math.Min(232,Math.Max(168,w/4));
            const int buttonSize=40, gap=10;
            int top=Math.Max(0,(header.ClientSize.Height-buttonSize)/2);
            user.Bounds=new Rectangle(Math.Max(0,w-24-accountWidth),top,accountWidth,buttonSize);
            int x=24;
            if(HistoryTarget(-1)>=0){backPage.Bounds=new Rectangle(x,top,buttonSize,buttonSize);x+=buttonSize+gap;}
            if(HistoryTarget(1)>=0){forwardPage.Bounds=new Rectangle(x,top,buttonSize,buttonSize);x+=buttonSize+gap;}
            searchRow.Bounds=new Rectangle(x,top,Math.Max(1,user.Left-x-16),buttonSize);
            headerSearch.Width=Math.Min(552,Math.Max(180,searchRow.ClientSize.Width));
        };
        arrangeNavigation=()=>{arrangeHeader();PositionResults();}; header.SizeChanged+=(sender,e)=>arrangeNavigation();
        arrangeHeader();
        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(viewport); body.Controls.Add(viewport.Rail); viewportWheel = new ViewportWheel(viewport); Application.AddMessageFilter(viewportWheel);
        body.Controls.Add(header);
        Controls.Add(body);
        Controls.Add(side); InitQuickSearch();
        windowMotion.Tick += WindowFrame;
        Go(current);
        Opacity = 1; Shown += (sender, e) =>
        {
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));

            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
                Go(current);
            StartNetwork(); CheckLauncherUpdate(false); Opacity = 1;
        };
        viewport.ClientSizeChanged += (sender,e) => QueueResponsiveLayout();
        ClientSizeChanged += (sender,e) => QueueResponsiveLayout();
        resizeDelay.Tick += (sender,e) => ApplyResponsiveLayout();
        InitTray(); InitStableRendering(); InitUpdateNotice();
        FormClosing += (sender,e)=>HandleLauncherClosing(e);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr parameter, string text);

    internal void ExportPreview()
    {
        Go("Início");
        if (!testing) return;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-2500, -2500);
        ShowInTaskbar = false;
        Show();
        ShowWindow(Handle, 4);
        Application.DoEvents();
        PerformLayout();
        using (var image = new Bitmap(Width, Height))
        {
            TestMenu();
            DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
            image.Save("nerd-dashboard-preview.png", System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    internal void ExportNetworkPreview()
    {
        if (!testing) return;
        portal = PortalCatalog.Load(root);
        Go("Início");
        Application.DoEvents();
        PerformLayout();
        var news = Descendants(viewport).OfType<FixedNewsCard>().ToArray();
        if (news.Length > 0 && news.Any(card => card.Height != 344 || card.Width != news[0].Width))
            throw new InvalidOperationException("Os cards de novidades não têm tamanho uniforme.");
        using (var image = new Bitmap(Width, Height)) {
            DrawToBitmap(image, new Rectangle(0,0,Width,Height));
            image.Save("nerd-network-preview.png", System.Drawing.Imaging.ImageFormat.Png);
        }
        if (news.Length > 0) {
            viewport.ScrollControlIntoView(news[0]);
            Application.DoEvents();
            using (var image = new Bitmap(Width, Height)) {
                DrawToBitmap(image, new Rectangle(0,0,Width,Height));
                image.Save("nerd-news-preview.png", System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        if (viewport.ScrollRange > 0) {
            int range = viewport.ScrollRange;
            viewport.ScrollTo(range);
            if (viewport.Position != range || viewport.AutoScrollPosition.Y != -range || viewport.Controls[0].Top != -range)
                throw new InvalidOperationException("A rolagem personalizada não alcançou o fim.");
            viewport.ScrollBy(-56);
            if (viewport.Position != Math.Max(0,range-56))
                throw new InvalidOperationException("O deslocamento da rolagem falhou.");
            viewport.ScrollTo(0);
            if (viewport.Position != 0 || viewport.Controls[0].Top != 0)
                throw new InvalidOperationException("A rolagem não voltou ao início.");
        } else throw new InvalidOperationException("A página de teste deveria permitir rolagem.");
        Go("Conta");
        var animated = viewport.Controls[0];
        viewport.AttachPage(animated,true);
        if (!viewport.Animating || animated.Top != BufferedViewport.EntranceDistance)
            throw new InvalidOperationException("A animação de entrada não iniciou.");
        var motionWait = Stopwatch.StartNew();
        bool intermediate = false;
        while (viewport.Animating && motionWait.ElapsedMilliseconds < 1600) {
            Application.DoEvents();
            if (animated.Top > 0 && animated.Top < BufferedViewport.EntranceDistance) intermediate = true;
            Thread.Sleep(16);
        }
        if (!intermediate || viewport.Animating || animated.Top != 0)
            throw new InvalidOperationException("A animação não percorreu os quadros esperados.");
        busy = true; activity = "Baixando Modpack de teste · 42%"; Go("Downloads");
        Application.DoEvents(); PerformLayout();
        var progressWait = Stopwatch.StartNew();
        while (progressWait.ElapsedMilliseconds < 300) { Application.DoEvents(); Thread.Sleep(16); }
        if (!activityProgress.HasPercentage || Math.Abs(activityProgress.Fraction-.42f)>.001f) throw new InvalidOperationException("Progresso do download inválido.");
        using (var image = new Bitmap(Width,Height)) {
            DrawToBitmap(image,new Rectangle(0,0,Width,Height));
            image.Save("nerd-progress-preview.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        var originalBar = activityProgress;
        activity = "Recursos verificados: 250/1000."; UpdateActivityView();
        if (originalBar != activityProgress || !activityProgress.HasPercentage || Math.Abs(activityProgress.Fraction-.25f)>.001f) throw new InvalidOperationException("Progresso de recursos inválido.");
        activity = "Minecraft em execução."; UpdateActivityView();
        if (activityProgress.HasPercentage) throw new InvalidOperationException("Execução apresentou percentual fictício.");
        busy = false; activity = "Nenhuma atividade nesta sessão.";
        // Only the in-memory test profile is modified, never the user's saved instances.
        var savedInstances = data.Instances;
        try {
            data.Instances = new List<Instance>();
            for (int count=1;count<=3;count++) {
                data.Instances.Add(new Instance { Name = count == 1 ? "Teste" : "Instância "+count, Id = Guid.NewGuid().ToString("N"), Memory = 4096 });
                Go("Início"); Application.DoEvents(); PerformLayout();
                var tiles = Descendants(viewport).OfType<AccentButton>().Where(tile => tile.Cover != null && tile.AccessibleName.StartsWith("▶ Jogar ")).ToArray();
                if (tiles.Length != count || tiles.Any(tile => tile.Width != RecentCardWidth || tile.Height != RecentCardHeight))
                    throw new InvalidOperationException("Dimensões dos cards de instâncias inconsistentes.");
                if (count == 1 || count == 3) {
                    viewport.ScrollControlIntoView(tiles[0]);
                    Application.DoEvents();
                    using (var image = new Bitmap(Width,Height)) {
                        DrawToBitmap(image,new Rectangle(0,0,Width,Height));
                        image.Save("nerd-recent-"+count+"-preview.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
        } finally { data.Instances = savedInstances; }
        for (int cycle=0;cycle<3;cycle++) foreach (var page in Pages.Where(p=>p!="Skins"||CanManageSkins)) {
            Go(page);
            if (viewport.Controls.Count != 1 || current != page) throw new InvalidOperationException("Troca de página inválida.");
        }
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls) {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !portalLifetime.IsCancellationRequested)
        {
            networkTimer.Dispose();
            portalLifetime.Cancel();
            portalLifetime.Dispose();
        }
        if(disposing){DisposeHistory();DisposeTray();DisposeQuickSearch();} if (disposing && viewportWheel != null) { Application.RemoveMessageFilter(viewportWheel); viewportWheel = null; } base.Dispose(disposing);
        if (!disposing) return;
        windowMotion.Dispose();
        resizeDelay.Dispose(); networkViewDelay.Dispose(); updateNoticeDelay.Dispose();
        foreach (var image in art) if (image != null) image.Dispose(); grass.Dispose();

    }

    private bool testPageMotion;
    private bool ShouldAnimatePage(string page){
        return (!testing||testPageMotion)&&MotionEnabled&&current!=page&&Visible&&viewport.IsHandleCreated&&viewport.Controls.Count==1&&
            !inTray&&!changingTray&&!minimizeQueued&&!exiting&&!fadingOut&&WindowState!=FormWindowState.Minimized&&popups.Count==0;
    }
    internal void Go(string page)
    {
        bool changedPage=current!=page;if(changedPage)CloseQuickSearch(); SyncSkinAccount(); if(page=="Skins"&&!CanManageSkins)page="Conta"; bool animate=ShouldAnimatePage(page); RecordNavigation(page); viewport.FinishEntrance(); // Build off-screen.
        // controls; never render page screenshots over live WinForms controls.
        homeTransfer=null;transferButtons.Clear();
        var body = Column();
        body.Dock = DockStyle.Top;
        body.Padding = new Padding(24, 24, 24, 24);
        body.Width = viewport.ClientSize.Width;
        current = page; layoutWidth = WidthForPage; UpdateHistoryButtons();
        user.Text = !testing&&(accountStore==null||accountStore.Active==null)?"Selecionar conta":microsoftAccount == null ? data.Nickname : microsoftAccount.Name; user.AccessibleName = "Conta: " + user.Text; RefreshAvatar();
        foreach (var link in buttons) {
            Color selected = link.Key == page ? Purple : Nav;
            if (link.Value.BackColor != selected) link.Value.BackColor = selected;
        }
        if (notice != null) { body.Controls.Add(LabelText(notice, 10, Blue)); notice = null; }
        switch (page)
        {
            case "Início": AddHomeUpdate(body); Home(body); break;
            case "Instâncias": Instances(body); break;
            case "Explorar": Explore(body); break;
            case "Servidores": Servers(body); break;
            case "Downloads": Downloads(body); break;
            case "Skins": Skins(body); break;
            case "Conta": Account(body); break;
            case "Configurações": Settings(body); break;
        }
        if(page=="Início"||page=="Servidores")CaptureNetworkStamps(); bool freeze = viewport.IsHandleCreated && viewport.Visible;
        if (freeze) RedrawMessage(viewport.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
        viewport.SuspendLayout();
        try {
            var previous = viewport.Controls.Cast<Control>().ToArray();
            viewport.Controls.Add(body); viewport.AttachPage(body, animate,true);
            foreach (Control old in previous) old.Dispose();
            if (!animate) viewport.AutoScrollPosition = Point.Empty;
        }
        finally {
            viewport.ResumeLayout(true); viewport.RefreshMetrics();
            if (freeze) {
                RedrawMessage(viewport.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
                RedrawWindow(viewport.Handle, IntPtr.Zero, IntPtr.Zero, 0x0181);
            }
        }
        if(animate)viewport.BeginEntrance();if(page=="Instâncias"&&!testing&&IsHandleCreated)BeginInvoke((Action)RepairMissingPackArt);
        if(changedPage&&Visible&&IsHandleCreated&&!testing&&PrivacyAccepted&&(page=="Início"||page=="Servidores"))BeginInvoke((Action)StartNetwork);
    }


    private sealed class BufferedFlow : FlowLayoutPanel
    {
        internal BufferedFlow() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="SendMessageW")]
    private static extern IntPtr RedrawMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr handle, IntPtr rect, IntPtr region, uint flags);


    private int layoutWidth;
    private bool resizingLayout;
    private void QueueResponsiveLayout()
    {
        if (resizingLayout || inTray || changingTray || minimizeQueued || IsDisposed || Disposing || !Visible || WindowState==FormWindowState.Minimized) return;
        resizeDelay.Stop();
        resizeDelay.Start();
    }
    private void ApplyResponsiveLayout()
    {
        resizeDelay.Stop();
        if (resizingLayout || inTray || changingTray || minimizeQueued || IsDisposed || Disposing || !Visible || WindowState==FormWindowState.Minimized || viewport.Controls.Count!=1) return;
        int width=WidthForPage;
        if(width==layoutWidth)return;
        resizingLayout=true;
        try {
            int scroll=viewport.Position;
            if(current=="Início"){
                Go(current);
            } else {
                // Keep live form fields, selected loaders and active download controls.
                var content=viewport.Controls[0];
                content.SuspendLayout();
                try {
                    foreach(Control child in content.Controls){
                        var card=child as RoundedCard;
                        if(card==null)continue;
                        int cardWidth=Math.Min(760,width);
                        card.MinimumSize=new Size(cardWidth,0);
                        card.MaximumSize=new Size(cardWidth,0);
                        card.Width=cardWidth;
                        foreach(Control item in card.Controls){
                            var row=item as FlowLayoutPanel;
                            if(row!=null && row.FlowDirection==FlowDirection.LeftToRight){
                                row.MaximumSize=new Size(Math.Max(120,cardWidth-32),0);
                                row.WrapContents=true;
                            }
                        }
                        card.PerformLayout();
                    }
                } finally {content.ResumeLayout(true);}
                layoutWidth=width;
            }
            viewport.RefreshMetrics();
            viewport.ScrollTo(scroll);
            viewport.Invalidate();
        } finally {resizingLayout=false;}
    }

    internal void TestResponsive()
    {
        var original=ClientSize;
        var originalSlide=slide;
        try {
            int[] widths={Math.Max(1040,MinimumSize.Width),1600,1280,1920,1040,1280};
            foreach(int width in widths){
                ClientSize=new Size(width,width>=1600?980:740);
                PerformLayout();Application.DoEvents();
                Go("Início");PerformLayout();
                int previousIndex=carousel.Index;
                carousel.RotateSlide(1,true);
                ClientSize=new Size(width+48,ClientSize.Height+24);
                PerformLayout();Application.DoEvents();
                ApplyResponsiveLayout();PerformLayout();
                if(carousel.Width!=WidthForPage || carousel.Height!=264 ||
                   carousel.Index!=(previousIndex+1)%3 || carousel.Animating)
                    throw new InvalidOperationException("Banner não se adaptou ao redimensionamento.");
                var news=Descendants(viewport).OfType<FixedNewsCard>().ToArray();
                if(news.Any(n=>n.Height!=344 || n.Width!=news[0].Width))
                    throw new InvalidOperationException("Cards deformados após redimensionar.");
                if(headerSearch.Right>headerSearch.Parent.ClientSize.Width || user.Right>user.Parent.ClientSize.Width || headerSearch.Parent.Right>user.Left)
                    throw new InvalidOperationException("Pesquisa ultrapassou o espaço disponível.");
                if(width==1040||width==1920){
                    viewport.ScrollTo(0);Application.DoEvents();
                    using(var preview=new Bitmap(Width,Height)){
                        DrawToBitmap(preview,new Rectangle(0,0,Width,Height));
                        preview.Save("nerd-responsive-"+width+".png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
            Go("Conta");
            var field=Descendants(viewport).OfType<TextBox>().First();
            field.Text="TesteResize";
            ClientSize=new Size(1100,760);PerformLayout();ApplyResponsiveLayout();
            if(field.IsDisposed||field.Text!="TesteResize")
                throw new InvalidOperationException("Redimensionamento perdeu os dados do formulário.");
        }finally{
            ClientSize=original;slide=originalSlide;Go("Início");PerformLayout();
        }
    }


    private int WidthForPage { get { return Math.Max(480, viewport.ClientSize.Width - 64); } }

    private const int RecentCardWidth = 184, RecentCardHeight = 176;

    private void Home(FlowLayoutPanel body)
    {
        var width = WidthForPage;
        body.Controls.Add(Spotlight(width));

        bool stack = width < 810;
        int leftWidth = stack ? width : width - NetworkPanelWidth - 16;
        var left = Column();
        left.Width = leftWidth;
        if(data.Instances.Count>0){
            left.Controls.Add(Row(LabelText("Continuar jogando",17,Ink,true),Btn("Ver instâncias →",()=>Go("Instâncias"))));
        }
        AddLaunchStatus(left);
        if(data.Instances.Count>0){
            var cards=Row();cards.WrapContents=true;cards.MaximumSize=new Size(leftWidth,0);
            foreach(var instance in data.Instances.Take(3))
                cards.Controls.Add(RecentInstance(instance));
            left.Controls.Add(cards);
        }
        HomeTransfers(left,leftWidth); QuickAccess(left,leftWidth);
        homeSectionWidth=leftWidth;homeServersSection=Column();homeNewsSection=Column();
        left.Controls.Add(homeServersSection);left.Controls.Add(homeNewsSection);
        HomeServers(homeServersSection,leftWidth);NewsCards(homeNewsSection,leftWidth);


        var right = Card(NetworkPanelWidth);
        right.MinimumSize = new Size(NetworkPanelWidth, 240);
        right.Margin = new Padding(stack ? 0 : 8, 0, 0, 0);
        homeStatusSection=right;FillNetworkStatus(right);
        if (stack) body.Controls.AddRange(new Control[] { left, right });
        else body.Controls.Add(Row(left, right));
    }

    private void FillNetworkStatus(FlowLayoutPanel right)
    {
        right.Controls.Add(LabelText("Status da rede", 16, Ink, true));
        foreach (var server in portal.Servers.Take(4)) right.Controls.Add(NetworkTile(server));
        if (portal.Servers.Length == 0)
        {
            foreach (var server in data.Servers.Take(3)) right.Controls.Add(NetworkTile(server));
            if (data.Servers.Count == 0) right.Controls.Add(LabelText("Nenhum servidor publicado.", 10));
        }
        var allServers = Btn("Ver servidores →", () => Go("Servidores")); allServers.Width = NetworkPanelWidth - 32; allServers.Margin = new Padding(0); right.Controls.Add(allServers);
    }

    private static Control Feature(string title, string caption, Image image, int width, Action click, string action = "Abrir", int height = 192)
    {
        var tile = new AccentButton {
            Cover = image, Caption = caption, ContainCover = true,
            Text = title, AccessibleName = action + " " + title + " — " + caption,
            Width = width, Height = height, Margin = new Padding(0, 0, 8, 8),
            BackColor = Surface, ForeColor = Ink
        };
        tile.Click += (sender, e) => click();
        return tile;
    }

    private static Bitmap GrassIcon()
    {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("vanilla-grass.png"))
        {
            if(stream==null)throw new InvalidDataException("Logo padrão ausente.");
            using(var image=Image.FromStream(stream,false,true))return new Bitmap(image);
        }
    }

    private sealed class InstanceLogo : Control
    {
        private readonly Image image;
        internal InstanceLogo(Image source)
        {
            image=source;Size=new Size(72,72);Margin=new Padding(0,0,16,8);
            BackColor=Surface;DoubleBuffered=true;AccessibleName="Logo da instância Minecraft";
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.Clear(BackColor);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            float scale=Math.Min(Width/(float)image.Width,Height/(float)image.Height);
            int w=Math.Max(1,(int)Math.Round(image.Width*scale)),h=Math.Max(1,(int)Math.Round(image.Height*scale));
            g.DrawImage(image,new Rectangle((Width-w)/2,(Height-h)/2,w,h),0,0,image.Width,image.Height,GraphicsUnit.Pixel);
        }
    }

    internal void TestGrassLogo()
    {
        using(var image=GrassIcon()){
            if(image.Width!=1254||image.Height!=1254||image.GetPixel(0,0).A>5||image.GetPixel(image.Width-1,image.Height-1).A>5)
                throw new InvalidOperationException("Logo padrão incorreta ou sem transparência.");
        }
        using(var missing=new PackLogo(new Pack{Title="Sem logo"})){
            using(var preview=new Bitmap(missing.Width,missing.Height)){
                missing.DrawToBitmap(preview,missing.ClientRectangle);
                preview.Save("nerd-fallback-preview.png",System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        Go("Início");Application.DoEvents();PerformLayout();
        using(var preview=new Bitmap(Width,Height)){
            DrawToBitmap(preview,new Rectangle(0,0,Width,Height));
            preview.Save("nerd-grass-preview.png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    private static Image ReadArt(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".jpg"))
        {
            if (stream == null) return null;
            using (var image = Image.FromStream(stream)) return new Bitmap(image);
        }
    }

    private static FlowLayoutPanel Column()
    {
        return new BufferedFlow { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
    }

    private static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new BufferedFlow { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
        row.Controls.AddRange(items);
        return row;
    }

    private static FlowLayoutPanel Card(int width)
    {
        var card = new RoundedCard { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        card.MinimumSize = new Size(width, 0); card.MaximumSize = new Size(width, 0); card.Width = width;
        card.Height = 0;
        card.BackColor = Surface;
        card.Padding = new Padding(16); card.ControlAdded += (s, e) => { var flow = e.Control as FlowLayoutPanel; if (flow != null && flow.FlowDirection == FlowDirection.LeftToRight) { flow.WrapContents = true; flow.MaximumSize = new Size(Math.Max(120, card.Width - 32), 0); } var label = e.Control as Label; if (label != null) label.MaximumSize = new Size(label.MaximumSize.Width > 0 ? Math.Min(label.MaximumSize.Width, card.Width - 36) : card.Width - 36, 0); };
        card.Margin = new Padding(0, 0, 8, 16);
        return card;
    }

    private static Label LabelText(string text, int size = 10, Color? color = null, bool bold = false, int max = 0)
    {
        return new Label { Text = text, Font = new Font("Segoe UI", size >= 30 ? 28 : size >= 19 ? 22 : size >= 16 ? 17 : size >= 13 ? 14 : size >= 10 ? 11 : 10, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color ?? Muted, AutoSize = true, MaximumSize = new Size(max, 0), UseMnemonic = false, Margin = new Padding(0, 0, 8, 8) };
    }

    private static Button Btn(string text, Action action, bool main = false)
    {
        var button = new AccentButton { Text = text, AutoSize = false, Size = new Size(168, 40), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 10, FontStyle.Regular),
            BackColor = main ? Purple : Surface, ForeColor = Ink, Padding = new Padding(8, 0, 8, 0), Margin = new Padding(0, 0, 8, 8), UseMnemonic = false };
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(49, 61, 92);
        if (action != null) button.Click += (sender, e) => action();
        return button;
    }

    private static TextBox Input(int width, int max)
    {
        return new TextBox { Width = width, Height = 40, AutoSize = false, Font = new Font("Segoe UI", 11), MaxLength = max, BackColor = Surface, ForeColor = Ink,
            BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 8, 8) };
    }

    private static NumericUpDown Number(int value, int min, int max, int step)
    {
        return new StyledNumber { Minimum = min, Maximum = max, Increment = step, Value = value,
            Width = 168, Height = 40, AutoSize = false, Font = new Font("Segoe UI", 11), BackColor = Surface, ForeColor = Ink, Margin = new Padding(0, 0, 8, 8) };
    }

    private static void Field(FlowLayoutPanel owner, string name, Control element)
    {
        owner.Controls.Add(LabelText(name, 10, Ink));
        element.AccessibleName = name;
        owner.Controls.Add(element);
    }

    private sealed class ArtPanel : Panel
    {
        private readonly Image image;
        private readonly bool shade;
        private Bitmap background;
        private bool drawnAsPixels, drawnNoUpscale, drawnFit;
        internal bool Pixels = false; internal bool NoUpscale; internal bool FitImage;

        internal ArtPanel(Image image, bool shade) { this.image = image; this.shade = shade; DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw,true); }
        protected override void OnPaintBackground(PaintEventArgs e) { PaintSurface(e.Graphics); }
        internal void PaintSurface(Graphics graphics)
        {
            if (Width < 1 || Height < 1) return;
            if (background == null || background.Size != ClientSize || drawnAsPixels != Pixels || drawnNoUpscale != NoUpscale || drawnFit != FitImage)
            {
                if (background != null) background.Dispose();
                background = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var canvas = Graphics.FromImage(background)) RenderBackground(canvas);
                drawnAsPixels = Pixels; drawnNoUpscale = NoUpscale; drawnFit = FitImage;
            }
            graphics.DrawImageUnscaled(background, 0, 0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && background != null) background.Dispose();
            base.Dispose(disposing);
        }

        private void RenderBackground(Graphics graphics)
        {
            if (Width < 1 || Height < 1) return;
            if (image != null)
            {
                graphics.InterpolationMode = Pixels ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                float zoom = FitImage ? Math.Min(Width / (float)image.Width, Height / (float)image.Height) : Math.Max(Width / (float)image.Width, Height / (float)image.Height);
                if (NoUpscale) zoom = Math.Min(1f, zoom); float w = image.Width * zoom, h = image.Height * zoom;
                graphics.Clear(shade ? Bg : Surface); graphics.DrawImage(image, new Rectangle((int)Math.Round(shade && NoUpscale ? Width-w : (Width-w)/2), (int)Math.Round((Height-h)/2), Math.Max(1,(int)Math.Round(w)), Math.Max(1,(int)Math.Round(h))), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
            }
            if (shade || image == null)
            {
                using (var brush = new LinearGradientBrush(ClientRectangle, Color.FromArgb(248, 10, 17, 32),
                    Color.FromArgb(image == null ? 255 : 18, 66, 39, 116), 0f)) graphics.FillRectangle(brush, ClientRectangle);
            }
        }
    }

    private sealed class NavigationPanel : FlowLayoutPanel
    {
        private readonly Image landscape = ReadArt("sidebar");
                internal NavigationPanel() {
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Invalidate(true); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Paint the whole background at a stable origin. Never stretch old pixels.
            var g=e.Graphics;
            g.Clear(Nav);
            if (landscape==null || Controls.Count==0 || Width<1 || Height<1)return;
            var bottomLink=Controls[Controls.Count-1];
            int available=Math.Max(0,Height-Math.Max(0,bottomLink.Bottom+10));
            if(available==0)return;
            float scale=Width/(float)landscape.Width;
            int naturalHeight=Math.Max(1,(int)Math.Round(landscape.Height*scale));
            int height=Math.Min(available,naturalHeight);
            int top=Height-height;
            var state=g.Save();
            g.SetClip(new Rectangle(0,top,Width,height),CombineMode.Intersect);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(landscape,new Rectangle(0,Height-naturalHeight,Width,naturalHeight),0,0,landscape.Width,landscape.Height,GraphicsUnit.Pixel);
            int fadeHeight=Math.Min(48,height);
            using(var fade=new LinearGradientBrush(new Rectangle(0,top,Width,fadeHeight),Nav,Color.FromArgb(0,Nav),90f))
                g.FillRectangle(fade,0,top,Width,fadeHeight);
            g.Restore(state);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && landscape != null) landscape.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class Mark : Control
    {
        private readonly Image symbol;

        internal Mark()
        {
            Width = 192;
            Height = 72;
            Margin = new Padding(0, 0, 0, 24);
            AccessibleName = "Nerd Launcher by RN Team";
            AccessibleRole = AccessibleRole.Graphic;
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("wordmark.png"))
            using (var image = Image.FromStream(source)) symbol = new Bitmap(image);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) symbol.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float ratio = Math.Min(Width / (float)symbol.Width, Height / (float)symbol.Height);
            float height = symbol.Height * ratio;
            e.Graphics.DrawImage(symbol, 0, (Height - height) / 2, symbol.Width * ratio, height);
        }
    }
}
