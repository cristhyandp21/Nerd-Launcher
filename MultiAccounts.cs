using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public sealed class LauncherAccount
{
    public string Id {get;set;}
    public string Mode {get;set;}
    public string Name {get;set;}
    public string MinecraftId {get;set;}
}
internal sealed class AccountStore
{
    public string ActiveId {get;set;}
    public List<LauncherAccount> Accounts {get;set;}
    public AccountStore(){Accounts=new List<LauncherAccount>();}
    internal LauncherAccount Active {get{return Accounts.FirstOrDefault(a=>a.Id==ActiveId);}}
    private static bool IdValid(string s){return Regex.IsMatch(s??"",@"\A[a-f0-9]{32}\z");}
    private static string FilePath(string root){return Vanilla.SafePath(root,"accounts.json");}
    internal static string CredentialRoot(string root,string id){
        if(!IdValid(id))throw new IOException("Identificador de conta inválido.");
        return Vanilla.SafePath(root,"credentials/"+id);
    }
    private static void Validate(AccountStore store){
        if(store==null||store.Accounts==null||store.Accounts.Count>2000||store.Accounts.Any(a=>a==null||!IdValid(a.Id)||!Preferences.NicknameValid(a.Name)||
            (a.Mode!="offline"&&a.Mode!="microsoft")||(a.Mode=="microsoft"?!IdValid(a.MinecraftId):a.MinecraftId!=null))||
            store.Accounts.Select(a=>a.Id).Distinct().Count()!=store.Accounts.Count||
            store.Accounts.Where(a=>a.Mode=="microsoft").Select(a=>a.MinecraftId).Distinct().Count()!=store.Accounts.Count(a=>a.Mode=="microsoft")||
            store.Accounts.Where(a=>a.Mode=="offline").Select(a=>a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=store.Accounts.Count(a=>a.Mode=="offline")||
            (store.ActiveId!=null&&!store.Accounts.Any(a=>a.Id==store.ActiveId)))
            throw new IOException("O registro de contas está inválido. Nenhuma conta foi substituída.");
    }
    internal static AccountStore Load(string root,Preferences legacy){
        string path=FilePath(root);
        if(File.Exists(path)){
            if(new FileInfo(path).Length>2*1024*1024)throw new IOException("Registro de contas excede o limite.");
            var store=new JavaScriptSerializer().Deserialize<AccountStore>(File.ReadAllText(path));Validate(store);return store;
        }
        var result=new AccountStore();
        if(legacy.AccountMode=="offline"&&Preferences.NicknameValid(legacy.Nickname))result.AddOffline(root,legacy.Nickname);
        else if(legacy.AccountMode=="microsoft"){
            var session=MicrosoftAuth.LoadSession(root);
            if(session!=null){
                result.AddMicrosoft(root,session,null);
                var check=result.Session(root,result.Active);
                if(check==null||check.Id!=session.Id)throw new IOException("Não foi possível verificar a migração da sessão.");
                MicrosoftAuth.ClearSession(root);
            }
        }
        return result;
    }
    internal void Save(string root){
        Validate(this);Directory.CreateDirectory(root);
        string path=FilePath(root),temp=Path.Combine(root,".accounts-"+Guid.NewGuid().ToString("N")+".part");
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){var bytes=new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(this));stream.Write(bytes,0,bytes.Length);stream.Flush(true);} Vanilla.RejectLinkedPath(path);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    private static string Binding(LauncherAccount a){return a.Id+":"+a.MinecraftId;}
    internal bool HasCredential(string root,LauncherAccount a){
        try{return a!=null&&a.Mode=="microsoft"&&File.Exists(Vanilla.SafePath(CredentialRoot(root,a.Id),"microsoft-session.dat"));}
        catch(InvalidDataException){return false;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    internal MicrosoftSession Session(string root,LauncherAccount a){
        if(a==null||a.Mode!="microsoft")return null;
        MicrosoftSession session;
        try{session=MicrosoftAuth.LoadSession(CredentialRoot(root,a.Id),Binding(a));}
        catch(InvalidDataException){return null;}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        return session!=null&&string.Equals(session.Id,a.MinecraftId,StringComparison.OrdinalIgnoreCase)?session:null;
    }
    internal LauncherAccount AddOffline(string root,string name){
        name=(name??"").Trim();
        if(!Preferences.NicknameValid(name))throw new IOException("Use de 3 a 16 letras, números ou sublinhados.");
        if(Accounts.Any(a=>a.Mode=="offline"&&string.Equals(a.Name,name,StringComparison.OrdinalIgnoreCase)))throw new IOException("Já existe uma conta offline com esse apelido.");
        return Add(root,new LauncherAccount{Id=Guid.NewGuid().ToString("N"),Mode="offline",Name=name});
    }
    private LauncherAccount Add(string root,LauncherAccount a){
        string old=ActiveId;Accounts.Add(a);if(ActiveId==null&&Accounts.Count==1)ActiveId=a.Id;
        try{Save(root);}catch{Accounts.Remove(a);ActiveId=old;throw;}return a;
    }
    internal LauncherAccount AddMicrosoft(string root,MicrosoftSession session,string expectedId){
        if(session==null||!Preferences.NicknameValid(session.Name)||!IdValid((session.Id??"").ToLowerInvariant())||string.IsNullOrEmpty(session.AccessToken))throw new IOException("Sessão Microsoft inválida.");
        string uuid=session.Id.ToLowerInvariant();
        var existing=Accounts.FirstOrDefault(a=>a.Mode=="microsoft"&&a.MinecraftId==uuid);
        if(expectedId!=null&&(existing==null||existing.Id!=expectedId))throw new IOException("Você entrou em outra conta Microsoft. A sessão selecionada não foi alterada.");
        if(existing!=null){
            SaveRenewed(root,existing,session);
            return existing;
        }
        var aNew=new LauncherAccount{Id=Guid.NewGuid().ToString("N"),Mode="microsoft",Name=session.Name,MinecraftId=uuid};
        MicrosoftAuth.SaveSession(CredentialRoot(root,aNew.Id),session,Binding(aNew));
        try{return Add(root,aNew);}catch{MicrosoftAuth.ClearSession(CredentialRoot(root,aNew.Id));throw;}
    }
    internal void SaveRenewed(string root,LauncherAccount a,MicrosoftSession session){
        if(a==null||a.Mode!="microsoft"||!Accounts.Contains(a)||session==null||!string.Equals(a.MinecraftId,session.Id,StringComparison.OrdinalIgnoreCase)||!Preferences.NicknameValid(session.Name))
            throw new IOException("A identidade da conta autenticada mudou.");
        MicrosoftAuth.SaveSession(CredentialRoot(root,a.Id),session,Binding(a));
        if(a.Name!=session.Name){string old=a.Name;a.Name=session.Name;try{Save(root);}catch{a.Name=old;throw;}}
    }
    internal void Select(string root,string id){
        if(!Accounts.Any(a=>a.Id==id))throw new IOException("Conta não encontrada.");
        if(ActiveId==id)return;
        string old=ActiveId;ActiveId=id;try{Save(root);}catch{ActiveId=old;throw;}
    }
    internal void RenameOffline(string root,LauncherAccount a,string name){
        name=(name??"").Trim();
        if(a==null||!Accounts.Contains(a)||a.Mode!="offline"||!Preferences.NicknameValid(name))throw new IOException("Apelido inválido.");
        if(Accounts.Any(x=>x!=a&&x.Mode=="offline"&&string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)))throw new IOException("Já existe uma conta offline com esse apelido.");
        string old=a.Name;a.Name=name;try{Save(root);}catch{a.Name=old;throw;}
    }
    internal void Remove(string root,LauncherAccount a){
        if(a==null||!Accounts.Contains(a))throw new IOException("Conta não encontrada.");
        if(a.Id==ActiveId&&Accounts.Count>1)throw new IOException("Selecione manualmente outra conta antes de remover a conta ativa.");
        int index=Accounts.IndexOf(a);string old=ActiveId;
        // Remove the credential from its live path before committing the account removal.
        string credential=a.Mode=="microsoft"?Vanilla.SafePath(CredentialRoot(root,a.Id),"microsoft-session.dat"):null;
        string staged=credential==null?null:credential+".remove-"+Guid.NewGuid().ToString("N");
        bool moved=credential!=null&&File.Exists(credential);
        if(moved)File.Move(credential,staged);
        Accounts.RemoveAt(index);if(ActiveId==a.Id)ActiveId=null;
        try{Save(root);}catch{Accounts.Insert(index,a);ActiveId=old;if(moved)File.Move(staged,credential);throw;}
        if(moved)File.Delete(staged);
    }
    internal static void Test(){
        string root=Path.Combine(Path.GetTempPath(),"nl-account-"+Guid.NewGuid().ToString("N").Substring(0,8));
        try{
            var old=new Preferences{AccountMode="offline",Nickname="LegacyUser"};
            var store=Load(root,old);string first=store.ActiveId;
            var second=store.AddOffline(root,"Builder");
            if(store.ActiveId!=first||store.Accounts.Count!=2)throw new IOException("Cadastro alterou a conta ativa.");
            var session=new MicrosoftSession{Name="MicrosoftUser",Id=new string('a',32),AccessToken="synthetic-test-token",RefreshToken="synthetic-refresh",Expires=DateTime.UtcNow.AddHours(1)};
            var ms=store.AddMicrosoft(root,session,null);
            if(store.ActiveId!=first||store.AddMicrosoft(root,session,null).Id!=ms.Id||store.Accounts.Count!=3)throw new IOException("Duplicata Microsoft ou troca automática.");
            var third=store.AddMicrosoft(root,new MicrosoftSession{Name="OtherUser",Id=new string('b',32),AccessToken="separate-fixture-token",RefreshToken="separate-fixture-refresh",Expires=DateTime.UtcNow.AddHours(1)},null);
            if(store.ActiveId!=first||store.Accounts.Count!=4||store.Session(root,third).AccessToken==store.Session(root,ms).AccessToken)throw new IOException("Sessões não isoladas.");
            bool duplicate=false;try{store.AddOffline(root,"builder");}catch(IOException){duplicate=true;}if(!duplicate)throw new IOException("Duplicata offline aceita.");
            string msPath=Vanilla.SafePath(CredentialRoot(root,ms.Id),"microsoft-session.dat"),thirdPath=Vanilla.SafePath(CredentialRoot(root,third.Id),"microsoft-session.dat");
            byte[] thirdBytes=File.ReadAllBytes(thirdPath),msBytes=File.ReadAllBytes(msPath);
            File.WriteAllBytes(thirdPath,msBytes);
            if(store.Session(root,third)!=null)throw new IOException("Credencial copiada de outra conta aceita.");
            File.WriteAllBytes(thirdPath,thirdBytes);
            var legacyScoped=Path.Combine(root,"legacy-scoped");
            MicrosoftAuth.SaveSession(legacyScoped,session);
            if(MicrosoftAuth.LoadSession(legacyScoped,Binding(ms))==null||MicrosoftAuth.LoadSession(legacyScoped,Binding(ms))==null)throw new IOException("Migração de credencial vinculada falhou.");
            if(MicrosoftAuth.LoadSession(legacyScoped)!=null||MicrosoftAuth.LoadSession(legacyScoped,Binding(third))!=null)throw new IOException("Vínculo DPAPI não foi aplicado.");
            store.Select(root,ms.Id);store=Load(root,old);
            if(store.ActiveId!=ms.Id||store.Session(root,store.Active).AccessToken!=session.AccessToken||File.ReadAllText(FilePath(root)).Contains(session.AccessToken))throw new IOException("Persistência de conta inválida.");
            var wrong=new MicrosoftSession{Name="OtherUser",Id=new string('b',32),AccessToken="fixture",Expires=DateTime.UtcNow.AddHours(1)};
            bool rejected=false;try{store.AddMicrosoft(root,wrong,ms.Id);}catch(IOException){rejected=true;}if(!rejected)throw new IOException("Renovação de identidade errada aceita.");
            rejected=false;try{store.Remove(root,store.Active);}catch(IOException){rejected=true;}if(!rejected)throw new IOException("Remoção de conta ativa aceita.");
            store.Select(root,second.Id);store.Remove(root,store.Accounts.Single(a=>a.Id==ms.Id));
            if(File.Exists(Path.Combine(CredentialRoot(root,ms.Id),"microsoft-session.dat"))||store.Accounts.Count!=3||store.Session(root,store.Accounts.Single(a=>a.Id==third.Id)).AccessToken!="separate-fixture-token")throw new IOException("Credencial não removida ou sessão diferente alterada.");
            var remaining=store.Accounts.Single(a=>a.Id==third.Id);
            store.Select(root,remaining.Id);
            MicrosoftAuth.ClearSession(CredentialRoot(root,remaining.Id));
            store=Load(root,old);
            if(store.ActiveId!=third.Id||store.Session(root,store.Active)!=null)throw new IOException("Sessão ausente trocou a conta automaticamente.");
            store.Select(root,second.Id);store.Remove(root,store.Accounts.Single(a=>a.Id==third.Id));
            store.Remove(root,store.Accounts.Single(a=>a.Id==first));
            store.Remove(root,store.Active);
            store=Load(root,old);
            if(store.ActiveId!=null||store.Accounts.Count!=0)throw new IOException("Conta removida reapareceu.");
            string migration=Path.Combine(root,"migration");MicrosoftAuth.SaveSession(migration,session);
            var migrated=Load(migration,new Preferences{AccountMode="microsoft"});
            if(migrated.Session(migration,migrated.Active)==null||File.Exists(Path.Combine(migration,"microsoft-session.dat")))throw new IOException("Migração Microsoft falhou.");
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
