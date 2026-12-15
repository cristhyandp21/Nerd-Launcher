using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private DateTime? searchCache; private string exploreProviderNotice; private bool exploreModrinth=false; private string exploreGame=""; private int exploreSort=0;

    private bool InstanceReady(Instance instance)
    {
        try{
            var marker=Path.Combine(root,"instances",instance.GameVersion,instance.Id,"nerd-installed.txt");
            return File.Exists(marker)&&new FileInfo(marker).Length<512&&File.ReadAllText(marker)==instance.GameVersion+(string.IsNullOrEmpty(instance.Loader)?"":"|"+instance.Loader+"|"+instance.LoaderVersion);
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    private void Instances(FlowLayoutPanel body)
    {
        body.Controls.Add(Row(LabelText("Minhas instâncias", 24, Ink, true), Btn("+ Nova instância", () => Edit(null), true), Btn("Importar de outro launcher", ImportFromOtherLaunchers)));
        AddLaunchStatus(body); HomeTransfers(body,WidthForPage); if (data.Instances.Count == 0) body.Controls.Add(LabelText("Crie uma instância para preparar o Minecraft Vanilla."));
        foreach (var instance in data.Instances)
        {
            var ready=InstanceReady(instance);
            var card = Card(Math.Min(760, WidthForPage));
            var instanceDetails=Column(); instanceDetails.Controls.Add(LabelText(instance.Name,15,Ink,true,card.Width-124));
            instanceDetails.Controls.Add(LabelText("Minecraft " + instance.GameVersion + "   ·   "+Vanilla.LoaderName(instance.Loader)+" "+(instance.LoaderVersion??"")+"   ·   " +
                (string.IsNullOrEmpty(instance.PackVersion)?"":(instance.PackProvider=="curseforge"?"CurseForge ":"Modrinth ")+instance.PackVersion+" · ")+instance.Memory.ToString("N0") + " MiB   ·   " + (ready ? "Instalada" : "A instalar"), 10, ready ? Blue : Muted,false,card.Width-124)); card.Controls.Add(Row(InstanceIcon(instance),instanceDetails));if(instance.SkippedClientVisuals>0)card.Controls.Add(LabelText("Instalado sem "+instance.SkippedClientVisuals+" pacote(s) visual(is) de cliente. Efeitos ou texturas podem variar.",10,Waiting,false,card.Width-48));
            if(!string.IsNullOrEmpty(instance.PackReleaseId)&&instance.PackProvider!="curseforge")card.Controls.Add(Btn("Nerd Pack Manager",()=>ManagePack(instance),true)); card.Controls.Add(Row(TrackTransferButton(Btn(ready ? "▶ Jogar" : "Instalar", () => Play(instance, ready), true),instance.Name),
                Btn("Editar versão e perfil", () => Edit(instance)), Btn("Gerenciar mods",()=>ManageMods(instance)), Btn("Recursos e shaders",()=>ManageVisuals(instance)),
                ready ? Btn(string.IsNullOrEmpty(instance.PackReleaseId)?"Reparar arquivos":"Reparar Minecraft/loader", () => Play(instance, false)) : TrackTransferButton(Btn("Instalar e jogar", () => Play(instance)),instance.Name),
                Btn("Abrir pasta", () => OpenFolder(Path.Combine(root, "instances", instance.GameVersion, instance.Id)))));
            card.Controls.Add(Row(
                Btn("Duplicar perfil", () =>
                {
                    if(busy)return; if(!string.IsNullOrEmpty(instance.PackReleaseId)){PopupMessage(this,"Para duplicar um modpack, instale novamente a partir do catálogo em outra versão.");return;} data.Instances.Add(new Instance { GameVersion = instance.GameVersion, Loader=instance.Loader,LoaderVersion=instance.LoaderVersion, Id = Guid.NewGuid().ToString("N"), Name = (instance.Name.Length > 40 ? instance.Name.Substring(0, 40) : instance.Name) + " (cópia)", Memory = instance.Memory });
                    Save("Instâncias");
                }),
                Btn("Remover", () =>
                {
                    if(busy)return; if (PopupMessage(this, "Remover da biblioteca? Os saves continuarão na pasta da instância.",
                        "Remover perfil", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    data.Instances.Remove(instance);
                    Save("Instâncias");
                })));
            body.Controls.Add(card);
        }
    }

    private void Edit(Instance source)
    { if(busy)return;
        var fields = Column();
        using (var dialog = Dialog(source == null ? "Criar instância" : "Editar instância", fields))
        {
            var name = Input(520, 48);
            name.Text = source == null ? "Minecraft Vanilla" : source.Name;
            dialog.ClientSize = new Size(600, 600);
            var ram = Number(source == null ? data.Memory : source.Memory, 1024, 16384, 256);
            fields.Controls.Add(LabelText("Configure a versão, o loader e a memória do Minecraft.", 11, Muted, false, 520));
            Field(fields, "Nome da instância", name);
            var versions = VersionPicker(dialog, fields, source == null ? Vanilla.DefaultVersion : source.GameVersion);
            StyledComboBox loader,loaderVersion;LoaderPicker(dialog,fields,versions,source,out loader,out loaderVersion); if(source!=null&&!string.IsNullOrEmpty(source.PackReleaseId)){versions.Enabled=false;loader.Enabled=false;loaderVersion.Enabled=false;} Field(fields, "RAM máxima (MiB)", ram);
            fields.Controls.Add(LabelText("Cada versão mantém sua própria pasta de mundos.", 9, Muted, false, 365));
            bool installNow = false;
            Instance saved = null;
            Action<bool> submit = shouldInstall =>
            {
                if (name.Text.Trim().Length == 0 || !Preferences.MemoryValid((int)ram.Value) || !Vanilla.Supports(versions.SelectedItem as string))
                {
                    PopupMessage(dialog, "Informe o nome e use RAM em múltiplos de 256 MiB.");
                    return;
                }
                string kind=loader.SelectedIndex==1?"fabric":loader.SelectedIndex==2?"quilt":loader.SelectedIndex==0?null:loader.SelectedIndex==3?"forge":"neoforge";string selected=kind==null?null:loaderVersion.SelectedItem as string;if(!Vanilla.CompatibleLoader(kind,versions.SelectedItem as string,selected)){PopupMessage(dialog,"Selecione um loader disponível e uma versão oficial.");return;} if(source!=null&&!string.IsNullOrEmpty(source.PackReleaseId)&&(source.GameVersion!=(string)versions.SelectedItem||source.Loader!=kind||source.LoaderVersion!=selected)){PopupMessage(dialog,"A versão de um modpack é definida pelo seu manifesto. Instale outra versão pelo catálogo.");return;} if(source!=null&&(source.Loader??"")!=(kind??"")){PopupMessage(dialog,"Crie uma nova instância para trocar o tipo de loader e preservar seus mundos.");return;} var instance = source ?? new Instance { Id = Guid.NewGuid().ToString("N") };
                instance.GameVersion = (string)versions.SelectedItem; instance.Loader=kind;instance.LoaderVersion=selected;
                instance.Name = name.Text.Trim();
                instance.Memory = (int)ram.Value;
                if (source == null) data.Instances.Insert(0, instance);
                saved = instance;
                installNow = shouldInstall;
                dialog.DialogResult = DialogResult.OK;
            };
            var install = Btn(source == null ? "Criar e instalar" : "Salvar e instalar", () => submit(true), true);
            var save = Btn(source == null ? "Só criar perfil" : "Salvar alterações", () => submit(false));
            var cancel = Btn("Cancelar", () => dialog.DialogResult = DialogResult.Cancel);
            fields.Controls.Add(Row(install, save, cancel));
            dialog.CancelButton = cancel;
            dialog.AcceptButton = source == null ? install : save;
            if (dialog.ShowDialog(this) != DialogResult.OK || !Save("Instâncias")) return;
            if (source == null && !testing && !InstanceServers.Seed(root, Path.Combine(root, "instances", saved.GameVersion, saved.Id)))
            {
                notice = "O perfil foi criado. Os endereços da rede continuam disponíveis em Servidores.";
                Go("Instâncias");
            }
            if (installNow) Play(saved, false);
        }
    }

    private static readonly string[] Loaders = { "", "fabric", "forge", "neoforge", "quilt" };

    private void StartGlobalSearch()
    {
        if (!searching) { query = global.Text.Trim(); filter = 0; exploreModrinth=false; exploreGame=""; exploreSort=0; Search(); }
        else Go("Explorar");
    }

    private void Explore(FlowLayoutPanel body)
    {
        body.Controls.Add(LabelText("Explorar modpacks", 24, Ink, true));HomeTransfers(body,WidthForPage);

        var input=Input(360,100);input.Text=query;input.AccessibleName="Pesquisar modpacks";
        var game=new StyledComboBox{Width=160,BackColor=Surface,ForeColor=Ink,AccessibleName="Versão Minecraft"};
        game.Items.Add("Todas as versões");game.Items.AddRange(Vanilla.AvailableReleases(root));game.SelectedIndex=Math.Max(0,game.Items.IndexOf(exploreGame));
        var loader=new StyledComboBox{Width=160,BackColor=Surface,ForeColor=Ink,AccessibleName="Loader"};
        loader.Items.AddRange(new object[]{"Todos os loaders","Fabric","Forge","NeoForge","Quilt"});loader.SelectedIndex=filter;
        var sort=new StyledComboBox{Width=160,BackColor=Surface,ForeColor=Ink,AccessibleName="Ordenação"};
        sort.Items.AddRange(new object[]{"Padrão","Atualizados","Mais recentes"});sort.SelectedIndex=exploreSort;
        Action capture=()=>{query=input.Text.Trim();filter=loader.SelectedIndex;exploreGame=game.SelectedIndex<=0?"":(string)game.SelectedItem;exploreSort=sort.SelectedIndex;};
        var cf=Btn("CurseForge",()=>{capture();SwitchExploreProvider(false);},!exploreModrinth);var mr=Btn("Modrinth",()=>{capture();SwitchExploreProvider(true);},exploreModrinth);cf.Enabled=mr.Enabled=!searching;body.Controls.Add(Row(cf,mr));
        var button=Btn("Buscar",()=>{capture();Search();},true);button.Enabled=!searching;
        input.KeyDown+=(sender,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;button.PerformClick();}};
        body.Controls.Add(Row(input,button));
        var clear=Btn("Limpar",()=>{query="";filter=0;exploreGame="";exploreSort=0;Search();});clear.Width=92;clear.Enabled=!searching;
        body.Controls.Add(Row(game,loader,sort,clear));
        if (searching) { body.Controls.Add(LabelText("Consultando "+(exploreModrinth?"Modrinth":"CurseForge")+"...", 10, Blue)); return; }
        if (!string.IsNullOrEmpty(exploreProviderNotice))
            body.Controls.Add(LabelText(exploreProviderNotice, 10, Waiting, false, Math.Max(240, WidthForPage - 60)));
        if (packError.Length > 0)
        {
            body.Controls.Add(LabelText(packError, 10, Blue, false, Math.Max(240, WidthForPage - 60)));
            return;
        }
        if (packs == null)
        {
            body.Controls.Add(LabelText("Os modpacks mais baixados aparecem aqui."));
            if (IsHandleCreated && !testing) BeginInvoke((Action)(() => { if (!IsDisposed && current == "Explorar" && !searching && packs == null && packError.Length == 0) Search(); }));
            return;
        }
        if (searchCache.HasValue) body.Controls.Add(LabelText("Última consulta salva em " + searchCache.Value.ToString("dd/MM/yyyy HH:mm"), 9, Blue));
        if (packs.Length == 0) body.Controls.Add(LabelText("Nenhum modpack encontrado."));
        foreach (var pack in packs)
        {
            var card = Card(Math.Min(760, WidthForPage));
            var details = Column(); details.Controls.Add(LabelText(pack.Title, 15, Ink, true, card.Width - 152));
            details.Controls.Add(LabelText(pack.Author + "   ·   " + pack.Downloads.ToString("N0") + " downloads", 10, Blue));
            details.Controls.Add(LabelText(pack.Description, 10, Muted, false, card.Width - 152)); card.Controls.Add(Row(new PackLogo(pack), details));
            card.Controls.Add(Row(TrackTransferButton(Btn("Jogar",()=>PlayLatestPack(pack,exploreGame,Loaders[filter]),true),pack.Title),Btn("Ver versões", () => {if(pack.Provider=="curseforge")ChooseCurseForgePack(pack,exploreGame,Loaders[filter]);else ChoosePackRelease(pack,exploreGame,Loaders[filter]);}),
                Btn(pack.Provider=="curseforge"?"Página no CurseForge ↗":"Página no Modrinth ↗", () => {if(pack.Provider=="curseforge"){if(CurseForgeCatalog.ValidPage(pack.PageUrl))OpenUrl(pack.PageUrl);}else OpenUrl("https://modrinth.com/modpack/"+pack.Id);})));
            body.Controls.Add(card);
        }
    }

    private void SwitchExploreProvider(bool modrinth){if(searching||exploreModrinth==modrinth)return;exploreModrinth=modrinth;packs=null;searchCache=null;packError="";Search();}
    private async void Search()
    {
        if (searching) return;
        searching = true;
        packError = ""; exploreProviderNotice = null;
        Go("Explorar");
        try
        {
            var term = query;
            var loader = Loaders[filter];
            string gameVersion = exploreGame; int sort = exploreSort; bool useModrinth = exploreModrinth;
            var result = await Task.Run(() => CurseForgeCatalog.SearchModpacks(term, gameVersion, loader, sort, root, useModrinth));
            packs = result.Packs;
            exploreModrinth = result.Modrinth;
            searchCache = result.Cached;
            if (result.Fallback)
                exploreProviderNotice = "CurseForge temporariamente indisponível. Exibindo resultados do Modrinth. Selecione CurseForge para tentar novamente.";
            var results = packs;
            await Task.Run(() => Parallel.ForEach(results, new ParallelOptions { MaxDegreeOfParallelism = 6 }, pack => pack.IconBytes = PackIcons.Load(root, pack)));
            try { var dir = new DirectoryInfo(Path.Combine(root, "catalog", exploreModrinth?"modrinth-icons":"curseforge-icons")); if (dir.Exists) foreach (var old in dir.GetFiles("*.png").OrderByDescending(f => f.LastWriteTimeUtc).Skip(400)) old.Delete(); } catch (Exception) { }

        }
        catch (Exception error) { packError = ErrorText(error); }
        finally { searching = false; if (!IsDisposed && current == "Explorar") Go(current); }
    }

    private void Servers(FlowLayoutPanel body)
    {
        body.Controls.Add(Row(LabelText("Servidores", 24, Ink, true), Btn("+ Adicionar", AddServer, true), Btn("Atualizar rede", UpdateNetwork)));
        body.Controls.Add(LabelText("Os endereços publicados são adicionados à lista Multiplayer das instâncias. Para entrar, use a versão, o modpack e a conta aceitos pelo servidor.", 10, Muted, false, WidthForPage - 30));
        if(!String.IsNullOrEmpty(portalMessage))body.Controls.Add(LabelText(portalMessage,10,Muted,false,WidthForPage-30));
        HomeTransfers(body,WidthForPage);OfficialCards(body);
        if (data.Servers.Count == 0) body.Controls.Add(LabelText("Você ainda não adicionou um servidor pessoal."));
        foreach(var server in data.Servers)body.Controls.Add(DetailedServerCard(null,server));
    }

    private static string Address(Server server)
    {
        var host = server.Host.Contains(":") && !server.Host.StartsWith("[") ? "[" + server.Host + "]" : server.Host;
        return host + ":" + server.Port;
    }

    private Control ServerLine(Server server)
    {
        var card = Column();
        string result;
        serverResults.TryGetValue(Address(server), out result);
        card.Controls.Add(LabelText(server.Name, 11, Ink, true, 202));
        card.Controls.Add(LabelText(result ?? (readingServers ? "Consultando…" : "Aguardando consulta"), 9, Blue, false, 202));
        return card;
    }

    private void AddServer()
    {
        var fields = Column();
        using (var dialog = Dialog("Adicionar servidor", fields))
        {
            var name = Input(520, 48);
            var host = Input(520, 253);
            var port = Number(25565, 1, 65535, 1);
            Field(fields, "Nome do servidor", name);
            Field(fields, "Host (domínio ou IP)", host);
            Field(fields, "Porta", port);
            var add = Btn("Adicionar", () =>
            {
                var server = new Server { Name = name.Text.Trim(), Host = host.Text.Trim().Trim('[', ']'), Port = (int)port.Value };
                if (!Preferences.ValidServer(server)) { PopupMessage(dialog, "Informe um nome, host e porta válidos."); return; }
                data.Servers.Add(server);
                dialog.DialogResult = DialogResult.OK;
            }, true);
            fields.Controls.Add(add);
            dialog.AcceptButton = add;
            if (dialog.ShowDialog(this) == DialogResult.OK && Save("Servidores")) RefreshServers();
        }
    }

    private async void RefreshServers()
    {
        if (readingServers || testing || !PrivacyAccepted || IsDisposed || Disposing) return;
        var servers = PingTargets();
        if (servers.Length == 0) return;
        nextStatusCheck = DateTime.UtcNow.AddMinutes(5);
        readingServers = true; var versions = new string[servers.Length]; var icons=new byte[servers.Length][];
        RefreshNetworkView();
        try
        {
            var results = await Task.Run(() =>
            {
                var text = new string[servers.Length];
                Parallel.For(0, servers.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, index =>
                {
                    try { text[index] = ServerStatus.QueryDetails(servers[index],out versions[index],out icons[index]); }
                    catch (Exception ex) { text[index] = "Sem resposta";PortalLog("status Minecraft: "+ex.GetType().Name); }
                });
                return text;
            });
            for (int i = 0; i < servers.Length; i++) { serverResults[Address(servers[i])] = results[i]; serverVersions[Address(servers[i])] = versions[i]??""; if(icons[i]!=null)serverIcons[Address(servers[i])]=icons[i]; }
        }
        finally
        {
            readingServers = false;
            RefreshNetworkView();
        }
    }

    private void Downloads(FlowLayoutPanel body)
    {
        body.Controls.Add(LabelText("Downloads", 24, Ink, true));
        var card = Card(Math.Min(760, WidthForPage));
        card.Controls.Add(LabelText("Instalação e execução", 15, Ink, true));
        activityLabel = LabelText(activity, 10, Ink, false, card.Width - 40); card.Controls.Add(activityLabel); activityProgress = null; cancelActivityButton = null;
        if (busy)
        {
            activityProgress = new NerdProgress(Math.Max(120,card.Width - 40)); card.Controls.Add(activityProgress); activityProgress.SetStatus(activity);
            if (canCancel && preparation != null)
                card.Controls.Add(cancelActivityButton = Btn("Cancelar preparação", () =>
                {
                    preparation.Cancel();
                    canCancel = false;
                    activity = "Cancelando a preparação…";
                    Go("Downloads");
                }));
        }
        else card.Controls.Add(Btn("Ver instâncias", () => Go("Instâncias")));
        body.Controls.Add(card);
        var packages = Path.Combine(root, "downloads", "modrinth");
        if (Directory.Exists(packages))
        {
            var files = new DirectoryInfo(packages).GetFiles("*.mrpack").OrderByDescending(item => item.LastWriteTime).Take(10).ToArray();
            if (files.Length > 0)
            {
                var history = Card(Math.Min(760, WidthForPage));
                history.Controls.Add(LabelText("Modpacks baixados", 15, Ink, true));
                foreach (var item in files) history.Controls.Add(LabelText(item.Name, 10, Ink, false, 575));
                history.Controls.Add(Btn("Abrir pasta dos pacotes", () => OpenFolder(packages)));
                body.Controls.Add(history);
            }
        }
    }

    private static TextBox NicknameInput(){var field=Input(260,16);field.AutoSize=true;field.Height=field.PreferredHeight;return field;}

    internal bool EnsureAccount()
    {
        if(!EnsurePrivacy())return false;
        if(accountStore==null){Go("Conta");return true;}
        if(accountStore.Accounts.Count>0){if(accountStore.Active==null||(data.AccountMode=="microsoft"&&microsoftAccount==null))Go("Conta");else Go("Início");return true;}
        var fields = Column();
        using (var dialog = Dialog("Bem-vindo ao Nerd Launcher", fields))
        {
            dialog.ClientSize = new Size(600, 440);
            fields.Controls.Add(LabelText("Sua aventura começa aqui", 15, Blue, true, 440));
            fields.Controls.Add(LabelText("Escolha como você quer jogar. Configure uma conta para continuar.", 11, Muted, false, 440));
            var online = Btn("Entrar com Microsoft", () => {
                if (SignInMicrosoft(dialog)) dialog.DialogResult = DialogResult.OK;
            }, true);
            fields.Controls.Add(LabelText("Conta Microsoft · Minecraft Java original", 13, Ink, true));
            fields.Controls.Add(online);
            fields.Controls.Add(LabelText("Conta offline · Perfil local", 13, Ink, true));
            var nickname = NicknameInput();
            Field(fields, "Escolha seu nick", nickname);
            var offline = Btn("Continuar offline", () => {
                if (AddOfflineAccount(nickname.Text, dialog)) dialog.DialogResult = DialogResult.OK;
            }, true);
            offline.Enabled = false;
            nickname.TextChanged += (s,e) => offline.Enabled = Preferences.NicknameValid(nickname.Text.Trim());
            fields.Controls.Add(offline);
            if (dialog.ShowDialog() != DialogResult.OK) return false;
        }
        Go("Início");
        return true;
    }

    private bool SignInMicrosoft(IWin32Window owner,string expectedId=null)
    {
        if (AccountsLocked || testing) return false;
        signingIn = true;
        bool completed = false;
        try {
    var fields = Column();
            using (var dialog = Dialog("Entrar com Microsoft", fields))
            {
                dialog.ClientSize = new Size(600, 320);
                var cancel = new CancellationTokenSource();
                fields.Controls.Add(LabelText("Autenticação segura", 15, Blue, true));
                fields.Controls.Add(LabelText("O navegador abrirá a página oficial da Microsoft. Entre na sua conta e volte aqui. Não é necessário copiar códigos.", 11, Muted, false, 400));
                var loginProgress = new NerdProgress(400); fields.Controls.Add(loginProgress); loginProgress.SetStatus("Autenticação Microsoft");
                fields.Controls.Add(Btn("Cancelar", () => dialog.Close()));
                dialog.FormClosed += (s,e) => { if (!completed && !cancel.IsCancellationRequested) cancel.Cancel(); };
                dialog.Shown += async (s,e) =>
                {
                    try {
                        var result = await Task.Run(() => MicrosoftAuth.SignIn(cancel.Token));
                        if (cancel.IsCancellationRequested || dialog.IsDisposed) return;
                        accountStore.AddMicrosoft(accountRoot,result,expectedId);
                        SyncActiveAccount();
                        completed = true;
                        dialog.Close();
                    } catch (OperationCanceledException) { }
                    catch (Exception ex) { if (!dialog.IsDisposed) { PopupMessage(dialog, ErrorText(ex)); dialog.Close(); } }
                    finally { cancel.Dispose(); }
                };
                dialog.ShowDialog(owner);
            }
        } finally { signingIn = false; Go("Conta"); }
        return completed;
    }


    private void Settings(FlowLayoutPanel body)
    {
        body.Controls.Add(LabelText("Configurações", 24, Ink, true));
        var card = Card(Math.Min(760, WidthForPage));
        var java = Input(520, 512);
        java.Text = data.Java ?? "";
        java.ReadOnly = true;
        Field(card, "Java preferido (Windows x64)", java);
        card.Controls.Add(LabelText("Deixe vazio para usar o Java oficial verificado da Mojang. Após a instalação, o cache protegido permite jogar offline. Um Java externo escolhido é de sua confiança.", 9, Muted, false, 550));
        card.Controls.Add(Row(Btn("Selecionar java.exe", () =>
        {
            using (var dialog = new OpenFileDialog { Filter = "Java (java.exe)|java.exe", CheckFileExists = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) java.Text = dialog.FileName;
        }), Btn("Detectar Java", () => java.Text = Vanilla.FindJava()), Btn("Usar Java oficial",()=>java.Text="")));
        var refreshTrust=Btn("Revalidar metadados oficiais",()=>{
            if(busy||signingIn||testing)return;
            if(PopupMessage(this,"Renovar o cache protegido na próxima preparação? Será necessária internet. Nenhum mundo ou mod será apagado.","Revalidar metadados",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            try{Vanilla.ResetTrustedCache(root);PopupMessage(this,"Pronto. Na próxima preparação, os metadados serão obtidos das fontes oficiais.");}
            catch(Exception ex){PopupMessage(this,ErrorText(ex));}
        });
        refreshTrust.Enabled=!busy&&!signingIn;card.Controls.Add(refreshTrust);
        var ram = Number(data.Memory, 1024, 16384, 256);
        Field(card, "RAM padrão de novas instâncias (MiB)", ram);
        card.Controls.Add(Row(Btn("Salvar configurações", () =>
        {
            try
            {
                if (java.Text.Length > 0 && Vanilla.JavaMajor(java.Text) < 8) throw new IOException("Selecione uma instalação de Java para Windows x64.");
                if (!Preferences.MemoryValid((int)ram.Value)) throw new IOException("Use RAM em múltiplos de 256 MiB.");
                data.Java = java.Text;
                data.Memory = (int)ram.Value;
                Save("Configurações");
            }
            catch (Exception error) { PopupMessage(this, ErrorText(error)); }
        }, true), Btn("Abrir pasta de dados", () => OpenFolder(root))));
        body.Controls.Add(card); AddTraySettings(body); AddUpdateSettings(body); AddPrivacySettings(body); AddUninstallSettings(body);
    }

    private string launchInstance, launchMessage;
    private Color launchColor=Muted;
    private Label launchStatus;
    private void AddLaunchStatus(FlowLayoutPanel parent)
    {
        launchStatus=LabelText("",11,Blue,true,Math.Min(700,WidthForPage-32));
        launchStatus.Margin=new Padding(0,0,0,12);
        parent.Controls.Add(launchStatus);
        RefreshLaunchStatus();
    }
    private void RefreshLaunchStatus()
    {
        if(launchStatus==null||launchStatus.IsDisposed)return;
        launchStatus.Text=launchMessage??"";
        launchStatus.ForeColor=launchColor;
        launchStatus.Visible=!string.IsNullOrEmpty(launchMessage);
    }
    private void SetLaunchStatus(string message,Color color)
    {
        launchMessage=message; launchColor=color;
        RefreshLaunchStatus();
    }
    private bool BeginInstanceOperation(Instance instance,bool launch)
    {
        if(busy)return false;
        launchInstance=instance.Name;
        SetLaunchStatus((launch?"Preparando ":"Instalando ")+launchInstance+"…",Blue);
        return true;
    }
    private void ReportInstanceActivity(string value)
    {
        if(value=="Minecraft em execução.")
            SetLaunchStatus(launchInstance+" está em execução.",OnlineGreen);
        UpdateActivityView();
    }
    internal void TestLaunchStatus()
    {
        var instance=new Instance{Name="Teste",Id=Guid.NewGuid().ToString("N"),Memory=4096};
        Go("Início"); var original=viewport.Controls[0];
        if(!BeginInstanceOperation(instance,true))throw new InvalidOperationException("Preparação não iniciou.");
        busy=true;
        if(BeginInstanceOperation(instance,true)||current!="Início")throw new InvalidOperationException("Clique repetido mudou a página.");
        ReportInstanceActivity("Minecraft em execução.");
        if(current!="Início"||viewport.Controls[0]!=original||launchStatus.Text!="Teste está em execução."||!launchStatus.Visible)
            throw new InvalidOperationException("Status de execução não foi exibido na página inicial.");
        Go("Início");
        if(launchStatus.Text!="Teste está em execução.")throw new InvalidOperationException("Status perdido após reconstrução.");
        Go("Instâncias");
        if(launchStatus.Text!="Teste está em execução.")throw new InvalidOperationException("Status perdido ao navegar.");
        busy=false;launchInstance=null;SetLaunchStatus(null,Muted);
        if(launchStatus.Visible)throw new InvalidOperationException("Status não ocultado após encerramento.");
        Go("Início");
    }


    private CancellationTokenSource preparation;
    private bool canCancel;

    private async void Play(Instance instance, bool launch = true, string officialHost = null)
    {
        if(busy||signingIn||launch&&!ReadyToLaunch())return; if (!BeginInstanceOperation(instance,launch)) return;
        var operation = new CancellationTokenSource();
        preparation = operation;
        canCancel = true;
        busy = true;
        activity = "Preparando “" + instance.Name + "”…";
        BeginHomeTransfer(instance.Name); var selectedAccount = launch ? microsoftAccount : null; var player = selectedAccount == null ? data.Nickname : selectedAccount.Name;
        var java = data.Java;
        var id = instance.Id;
        var memory = instance.Memory;
        var version = instance.GameVersion; var selectedLoader=instance.Loader;var selectedLoaderVersion=instance.LoaderVersion;
        IProgress<string> progress = new Progress<string>(value => {
            if (preparation != operation || operation.IsCancellationRequested) return;
            activity = value; if(launch&&value=="Minecraft em execução.")RecordLastPlayed(id); ReportInstanceActivity(value);
        });
        try
        {
            int exit = await Task.Run(() =>
            {
                                if (selectedAccount != null) {
                    selectedAccount = MicrosoftAuth.Renew(selectedAccount); operation.Token.ThrowIfCancellationRequested();
                    Invoke((Action)(() => { SaveActiveSession(selectedAccount); }));
                }
                var process = Vanilla.Prepare(root, player, memory, java, progress.Report, id, version, operation.Token, selectedAccount,selectedLoader,selectedLoaderVersion);
                if (!launch) return 0; if(officialHost!=null)Vanilla.RnQuickPlay(process,officialHost,version);
                Invoke((Action)(() => { canCancel = false; UpdateActivityView(); }));
                operation.Token.ThrowIfCancellationRequested();
                return RunGame(process, progress, selectedAccount == null ? null : selectedAccount.AccessToken);
            });
            activity = !launch ? "Minecraft " + version + " instalado e verificado. Abra Instâncias para jogar." :
                                exit == 0 ? "Minecraft encerrado." : "Minecraft encerrou com código " + exit + ". Consulte nerd-launcher.log na pasta da instância.";
            SetLaunchStatus(exit!=0?launchInstance+": "+activity:launch?null:launchInstance+" instalado.",exit!=0?Unavailable:OnlineGreen);
        }
        catch (OperationCanceledException) { activity = "Preparação cancelada. Os arquivos verificados serão aproveitados na próxima instalação."; SetLaunchStatus(launchInstance+": preparação cancelada.",Muted); }
        catch (Exception error) { activity = operation.IsCancellationRequested ? "Preparação cancelada." : ErrorText(error); SetLaunchStatus(launchInstance+": "+activity,Unavailable); }
        finally { busy = canCancel = false; preparation = null; launchInstance=null; operation.Dispose(); if (current == "Downloads") Go(current); else RefreshLaunchStatus(); EndHomeTransfer(true); }
    }

    internal static string RedactGameLine(string line,string token)
    {
        if(string.IsNullOrEmpty(line))return line;
        if(!string.IsNullOrEmpty(token))line=line.Replace(token,"[redacted]");
        line=System.Text.RegularExpressions.Regex.Replace(line,@"(?i)(--accessToken(?:\s+|=))(?:""[^""]*""|[^\s,;]+)","$1[redacted]");
        line=System.Text.RegularExpressions.Regex.Replace(line,@"(?i)(Authorization\s*:\s*Bearer\s+)[^\s,;]+","$1[redacted]");
        return line;
    }
    internal static void TestGameLogRedaction()
    {
        const string token="synthetic-credential";
        var line=RedactGameLine("start --accessToken "+token+" Authorization: Bearer other-fixture",token);
        if(line.Contains(token)||line.Contains("other-fixture")||!line.Contains("[redacted]"))throw new IOException("Credencial não ocultada no log.");
    }

    private static int RunGame(ProcessStartInfo start, IProgress<string> progress, string microsoftRedaction)
    {
        string logPath=Vanilla.SafePath(start.WorkingDirectory,"nerd-launcher.log"); using (var log = new StreamWriter(logPath,false,new UTF8Encoding(false)))
        using (var process = new Process { StartInfo = start })
        {
            int size = 0;
            DataReceivedEventHandler write = (sender, e) =>
            {
                if (e.Data == null) return;
                lock (log)
                {
                    if (size >= 2097152) return;
                    var line=RedactGameLine(e.Data,microsoftRedaction);int bytes=Encoding.UTF8.GetByteCount(line)+2;if(bytes>2097152-size)return;log.WriteLine(line);
                    size+=bytes;
                }
            };
            process.OutputDataReceived += write;
            process.ErrorDataReceived += write;
            if (!process.Start()) throw new IOException("O processo Java não iniciou.");
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            progress.Report("Minecraft em execução.");
            process.WaitForExit();
            return process.ExitCode;
        }
    }

    private bool Save(string page)
    {
        try
        {
            if (!testing)
            {
                if (preserveDamagedPreferences && File.Exists(preferences))
                {
                    File.Copy(preferences, preferences + ".recovery-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));
                    preserveDamagedPreferences = false;
                }
                data.Save(preferences);
            }
        }
        catch (Exception ex) { notice = ErrorText(ex); Go(page); return false; }
        Go(page);
        return true;
    }

    private void OpenFolder(string path)
    {
        try { Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { notice = ErrorText(ex); Go(current); }
    }

    private void OpenUrl(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
        catch (Exception) { notice = "Não foi possível abrir o navegador."; Go(current); }
    }

    private static string ErrorText(Exception error)
    {
        var group = error as AggregateException;
        if (group != null) error = group.Flatten().InnerExceptions.First();
        var web = error as WebException;
        if (web != null)
            using (var result = web.Response as HttpWebResponse)
                return result == null ? "Não foi possível acessar a fonte. Confira a conexão e tente novamente." :
                    "A fonte respondeu com HTTP " + (int)result.StatusCode + ".";
        if (error is IOException || error is ArgumentException || error is UnauthorizedAccessException) return error.Message;
        return "Não foi possível concluir a operação. Verifique os dados e tente novamente.";
    }
}
