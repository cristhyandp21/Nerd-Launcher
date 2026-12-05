using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;

internal static partial class Vanilla
{
    internal static string LoaderName(string loader)
    {
        switch(loader??""){case "fabric":return "Fabric";case "quilt":return "Quilt";case "forge":return "Forge";case "neoforge":return "NeoForge";default:return "Vanilla";}
    }
    internal static bool LoaderSelection(string loader,string version)
    {
        return string.IsNullOrEmpty(loader)?string.IsNullOrEmpty(version):
            (loader=="fabric"||loader=="quilt"||ForgeFamily(loader))&&Regex.IsMatch(version??"",@"\A[0-9][A-Za-z0-9.+_-]{0,79}\z");
    }
    private static string LoaderMeta(string loader)
    {
        if(loader=="fabric")return "https://meta.fabricmc.net/v2";
        if(loader=="quilt")return "https://meta.quiltmc.org/v3";
        throw new IOException("Este loader ainda não está disponível.");
    }
    internal static string[] LoaderVersions(string loader,string game)
    {
        if(!Supports(game))throw new IOException("Versão do Minecraft inválida."); if(ForgeFamily(loader))return ForgeVersions(loader,game);
        var meta=LoaderMeta(loader);
        var bytes=Fetch(meta+"/versions/loader/"+game,new[]{new Uri(meta).Host},16*1024*1024);
        var rows=(object[])new JavaScriptSerializer{MaxJsonLength=16*1024*1024,RecursionLimit=40}.DeserializeObject(Utf8.GetString(bytes));
        return rows.Select(Object).Select(x=>Object(x["loader"])).Select(x=>Field(x,"version"))
            .Where(x=>LoaderSelection(loader,x)).Distinct().OrderBy(x=>x.IndexOf('-')>=0?1:0).ThenByDescending(x=>VersionRank(x)).ThenByDescending(x=>x,StringComparer.Ordinal).ToArray();
    }
    private static Version VersionRank(string text)
    {
        Version v;var part=text.Split('-','+')[0];return Version.TryParse(part,out v)?v:new Version(0,0);
    }
    internal sealed class LoaderProfile
    {
        internal string Main,Id;internal List<string> Libraries=new List<string>();internal List<string> Jvm=new List<string>();internal List<string> Game=new List<string>();
    }
    private static string MavenPath(string coordinate)
    {
        var parts=coordinate.Split(':');
        if(parts.Length!=3&&parts.Length!=4)throw new IOException("Coordenada Maven inválida.");
        if(parts.Any(x=>!Regex.IsMatch(x,@"\A[A-Za-z0-9_+-][A-Za-z0-9_.+-]{0,159}\z")||x.EndsWith(".")||x.Contains("..")))throw new IOException("Coordenada Maven inválida.");
        return parts[0].Replace('.','/')+"/"+parts[1]+"/"+parts[2]+"/"+parts[1]+"-"+parts[2]+(parts.Length==4?"-"+parts[3]:"")+".jar";
    }
    private static string LibraryKey(string path)
    {
        var file=new FileInfo(path);
        if(file.Directory==null||file.Directory.Parent==null)return path;
        string parent=file.Directory.Parent.FullName;int cut=parent.LastIndexOf("\\libraries\\",StringComparison.OrdinalIgnoreCase);string key=cut<0?parent:parent.Substring(cut+11);string prefix=file.Directory.Parent.Name+"-"+file.Directory.Name;string classifier=file.Name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)?file.Name.Substring(prefix.Length):file.Name;return key+"|"+classifier;
    }
    internal static LoaderProfile PrepareLoader(string root,string game,string loader,string version,Action<string> report,CancellationToken token)
    {
        if(!LoaderSelection(loader,version)||string.IsNullOrEmpty(loader)||!Supports(game))throw new IOException("Loader ou versão inválida.");
        var meta=LoaderMeta(loader);
        string folder=SafePath(root,"loader-profiles/"+loader+"/"+game+"/"+version);
        Directory.CreateDirectory(folder);string cache=Path.Combine(folder,"profile.json");
        byte[] bytes;
        token.ThrowIfCancellationRequested();
        // Refresh from official metadata when first installing; retain it for offline repairs.
        if(File.Exists(cache)&&new FileInfo(cache).Length<=2*1024*1024)bytes=File.ReadAllBytes(cache);
        else bytes=Fetch(meta+"/versions/loader/"+game+"/"+Uri.EscapeDataString(version)+"/profile/json",new[]{new Uri(meta).Host},2*1024*1024);
        var json=Json(bytes);
        string main=Field(json,"mainClass"),id=Field(json,"id");
        string expected=loader=="fabric"?"net.fabricmc.loader.impl.launch.knot.KnotClient":"org.quiltmc.loader.impl.launch.knot.KnotClient";
        string legacy=loader=="fabric"?"net.fabricmc.loader.launch.knot.KnotClient":expected;
        if(Field(json,"inheritsFrom")!=game||id!=loader+"-loader-"+version+"-"+game||(main!=expected&&main!=legacy))throw new IOException("Perfil do loader não corresponde à seleção.");
        var result=new LoaderProfile{Main=main,Id=id};
        var args=Object(json["arguments"]);
        if(((object[])args["game"]).Length!=0)throw new IOException("Argumentos de jogo do loader ainda não suportados.");
        foreach(var item in (object[])args["jvm"]){
            var flag=item as string;
            if(flag!="-XX:+UnlockDiagnosticVMOptions"&&flag!="-XX:-UseBASE64Intrinsics"&&flag!="-DFabricMcEmu= net.minecraft.client.main.Main ")
                throw new IOException("Argumento JVM do loader não reconhecido: "+flag);
            result.Jvm.Add(flag);
        }
        var libs=(object[])json["libraries"];
        if(libs.Length==0||libs.Length>150)throw new IOException("Lista de bibliotecas do loader inválida.");
        int count=0;var allowed=new[]{"maven.fabricmc.net","maven.quiltmc.org","libraries.minecraft.net","repo.maven.apache.org"};
        foreach(var item in libs){
            token.ThrowIfCancellationRequested();
            var lib=Object(item);var coord=Field(lib,"name");
            string relative=MavenPath(coord),repo=Field(lib,"url");
            Uri uri;
            if(!Uri.TryCreate(repo,UriKind.Absolute,out uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.Query.Length!=0||uri.Fragment.Length!=0||!allowed.Contains(uri.Host,StringComparer.OrdinalIgnoreCase)||!repo.EndsWith("/"))
                throw new IOException("Repositório de bibliotecas não autorizado.");
            string url=repo+relative,path=SafePath(root,"libraries/"+relative);
            object raw;string hash=lib.TryGetValue("sha1",out raw)?raw as string:null;
            string receipt=Path.Combine(folder,Regex.Replace(coord,@"[^A-Za-z0-9_.+-]","_")+".sha1");
            if(string.IsNullOrEmpty(hash)){
                if(File.Exists(receipt)&&new FileInfo(receipt).Length==40)hash=File.ReadAllText(receipt);
                else{
                    string content=Encoding.ASCII.GetString(Fetch(url+".sha1",allowed,4096)).Trim();
                    var m=Regex.Match(content,@"\A([a-fA-F0-9]{40})(?:\s|$)");
                    if(!m.Success)throw new IOException("Checksum Maven inválido: "+coord);
                    hash=m.Groups[1].Value.ToLowerInvariant();
                }
            }
            hash=hash.ToLowerInvariant();
            long? size=lib.TryGetValue("size",out raw)?(long?)Convert.ToInt64(raw):null;
            Download(url,path,hash,size,allowed,128L*1024*1024,null,token);
            AtomicText(receipt,hash);
            result.Libraries.Add(path);
            report(LoaderName(loader)+" · bibliotecas "+(++count)+"/"+libs.Length);
        }
        AtomicText(cache,Utf8.GetString(bytes));return result;
    }
    private static List<string> MergeLoaderLibraries(List<string> vanilla,List<string> extra)
    {
        var keys=new HashSet<string>(extra.Select(LibraryKey),StringComparer.OrdinalIgnoreCase);
        return extra.Concat(vanilla.Where(x=>!keys.Contains(LibraryKey(x)))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    internal static void TestLoaderProfiles()
    {
        if(!CompatibleLoader("forge","1.20.1","47.4.10")||CompatibleLoader("forge","1.21.1","47.4.10")||LoaderSelection("fabric","../../x")||!LoaderSelection("quilt","0.28.1")||!LoaderSelection(null,null))throw new IOException("Validação de loader incorreta.");
        if(MavenPath("net.fabricmc:intermediary:1.21.1")!="net/fabricmc/intermediary/1.21.1/intermediary-1.21.1.jar")throw new IOException("Caminho Maven incorreto.");
        bool rejected=false;try{MavenPath("bad..group:artifact:1");}catch(IOException){rejected=true;}if(!rejected)throw new IOException("Coordenada inválida aceita.");
        string root=Path.Combine(Path.GetTempPath(),"libs");
        var old=Path.Combine(root,@"org\ow2\asm\asm\9.5\asm-9.5.jar");
        var fresh=Path.Combine(root,@"org\ow2\asm\asm\9.9\asm-9.9.jar");
        var untouched=Path.Combine(root,@"net\minecraft\client\1\client.jar");
        var merged=MergeLoaderLibraries(new List<string>{old,untouched},new List<string>{fresh});
        if(merged.Count!=2||merged[0]!=fresh||merged.Contains(old)||!merged.Contains(untouched))throw new IOException("Conflito de bibliotecas não resolvido.");
    }
}
internal sealed partial class Dashboard
{
    private void LoaderPicker(Popup dialog,FlowLayoutPanel fields,ComboBox game,Instance source,out ComboBox loader,out ComboBox release)
    {
        var kind=new StyledComboBox{Width=520,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
        kind.Items.AddRange(new object[]{"Vanilla","Fabric","Quilt","Forge (1.20.1)","NeoForge (1.21.1)"});
        kind.SelectedIndex=source==null?0:source.Loader=="fabric"?1:source.Loader=="quilt"?2:source.Loader=="forge"?3:source.Loader=="neoforge"?4:0;
        Field(fields,"Tipo de instalação",kind);
        var versions=new StyledComboBox{Width=520,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
        Field(fields,"Versão do loader",versions);
        var message=LabelText("",10,Muted,false,520);fields.Controls.Add(message);
        var refresh=Btn("Consultar versões do loader",null);refresh.Width=260;fields.Controls.Add(refresh);
        int revision=0;
        Action reset=()=>{
            revision++;versions.Items.Clear();versions.Enabled=kind.SelectedIndex>0&&Vanilla.LoaderGameSupported(kind.SelectedIndex==1?"fabric":kind.SelectedIndex==2?"quilt":kind.SelectedIndex==3?"forge":"neoforge",game.SelectedItem as string);
            refresh.Enabled=versions.Enabled;
            message.Text=kind.SelectedIndex>0&&!versions.Enabled?(kind.SelectedIndex==3?"Forge: selecione Minecraft 1.20.1.":kind.SelectedIndex==4?"NeoForge: selecione Minecraft 1.21.1.":"Combinação indisponível."):kind.SelectedIndex==0?"Minecraft original, sem loader.":"Consulte o catálogo oficial e escolha uma versão.";
        };
        refresh.Click+=async(s,e)=>{
            int request=++revision;
            string selected=kind.SelectedIndex==1?"fabric":kind.SelectedIndex==2?"quilt":kind.SelectedIndex==3?"forge":"neoforge",mc=game.SelectedItem as string;
            refresh.Enabled=false;message.Text="Consultando versões oficiais…";
            try{
                var entries=await Task.Run(()=>Vanilla.LoaderVersions(selected,mc));
                if(dialog.IsDisposed||request!=revision)return;
                versions.Items.Clear();versions.Items.AddRange(entries.Cast<object>().ToArray());
                if(entries.Length>0)versions.SelectedIndex=0;
                message.Text=entries.Length>0?entries.Length+" versões disponíveis. Versões estáveis aparecem primeiro.":"Nenhuma versão compatível publicada.";
            }catch(Exception ex){if(!dialog.IsDisposed&&request==revision)message.Text=ErrorText(ex);}
            finally{if(!dialog.IsDisposed&&request==revision)refresh.Enabled=true;}
        };
        kind.SelectedIndexChanged+=(s,e)=>reset();game.SelectedIndexChanged+=(s,e)=>reset();reset();
        if(source!=null&&Vanilla.LoaderSelection(source.Loader,source.LoaderVersion)&&!string.IsNullOrEmpty(source.Loader)){
            versions.Items.Add(source.LoaderVersion);versions.SelectedIndex=0;message.Text="Versão configurada nesta instância.";
        }
        loader=kind;release=versions;
    }

    internal void TestLoaderPicker()
    {
        var fields=Column();
        using(var dialog=Dialog("Testar loaders",fields))
        using(var game=new StyledComboBox{DropDownStyle=ComboBoxStyle.DropDownList}){
            game.Items.AddRange(new object[]{"1.20.1","1.21.1"});
            game.SelectedIndex=1;
            ComboBox kind,release;
            LoaderPicker(dialog,fields,game,null,out kind,out release);
            if(kind.Items.Count!=5||release.Enabled)throw new IOException("Seletor inicial inválido.");
            kind.SelectedIndex=3;if(release.Enabled)throw new IOException("Forge habilitado em combinação não validada.");
            game.SelectedIndex=0;if(!release.Enabled)throw new IOException("Forge 1.20.1 indisponível.");
            kind.SelectedIndex=4;if(release.Enabled)throw new IOException("NeoForge habilitado em combinação não validada.");
            game.SelectedIndex=1;if(!release.Enabled)throw new IOException("NeoForge 1.21.1 indisponível.");
            kind.SelectedIndex=1;if(!release.Enabled)throw new IOException("Fabric indisponível.");
            kind.SelectedIndex=2;if(!release.Enabled)throw new IOException("Quilt indisponível.");
        }
        var temp=Path.Combine(Path.GetTempPath(),"nerd-loader-pref-"+Guid.NewGuid().ToString("N"),"profiles.json");
        try{
            var prefs=new Preferences();
            prefs.Instances.Add(new Instance{Id=new string('a',32),Name="Forge teste",GameVersion="1.20.1",Loader="forge",LoaderVersion="47.4.10",Memory=4096});
            prefs.Instances.Add(new Instance{Id=new string('b',32),Name="NeoForge teste",GameVersion="1.21.1",Loader="neoforge",LoaderVersion="21.1.265",Memory=4096});
            prefs.Instances.Add(new Instance{Id=new string('c',32),Name="Vanilla teste",GameVersion="1.21.1",Memory=4096});
            prefs.Save(temp);var loaded=Preferences.Load(temp);
            if(loaded.Instances.Count!=3||loaded.Instances[0].LoaderVersion!="47.4.10"||loaded.Instances[1].Loader!="neoforge"||!string.IsNullOrEmpty(loaded.Instances[2].Loader))throw new IOException("Preferências de loader inválidas.");
        }finally{if(Directory.Exists(Path.GetDirectoryName(temp)))Directory.Delete(Path.GetDirectoryName(temp),true);}
    }

}
