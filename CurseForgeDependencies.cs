using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

internal static partial class Vanilla
{
    internal static List<Dictionary<string,object>> CfResolve(Instance i,int category,Dictionary<string,object> selected,Func<string,Dictionary<string,object>[]> files,CancellationToken token){
        var pending=new Dictionary<string,Dictionary<string,object>>();
        var ordered=new List<Dictionary<string,object>>();
        Action<Dictionary<string,object>,int> visit=null;
        visit=(f,depth)=>{
            token.ThrowIfCancellationRequested();
            string id=CfValue(f,"modId");
            if(depth>20||!CurseForgeCatalog.Id(id)||!CfCanInstall(f,i,category))throw new IOException("Dependencia incompativel ou indisponivel.");
            Dictionary<string,object> prior;
            if(pending.TryGetValue(id,out prior)){
                if(CfValue(prior,"id")!=CfValue(f,"id"))throw new IOException("Conflito entre versoes de dependencias.");
                return;
            }
            if(pending.Count>=80)throw new IOException("Limite de dependencias excedido.");
            pending.Add(id,f);
            foreach(var d in CurseForgeCatalog.Array(f,"dependencies").Select(Object)){
                string relation=CfValue(d,"relationType"),project=CfValue(d,"modId");
                if(relation=="5")throw new IOException("Incompatibilidade declarada; verificacao manual necessaria.");
                if(relation!="3")continue;
                if(category!=6||!CurseForgeCatalog.Id(project))throw new IOException("Dependencia externa exige instalacao manual.");
                if(pending.ContainsKey(project))continue;
                var dep=files(project).Where(x=>CfValue(x,"modId")==project&&CfCanInstall(x,i,6)).OrderBy(x=>CfValue(x,"releaseType")=="1"?0:1).FirstOrDefault();
                if(dep==null)throw new IOException("Dependencia obrigatoria indisponivel: "+project);
                visit(dep,depth+1);
            }
            ordered.Add(f);
        };
        visit(selected,0);
        return ordered;
    }
    internal static void CfInstallResolved(string root,Instance i,int category,Dictionary<string,object> selected,Action<string> report,CancellationToken token){
        report("Resolvendo dependencias obrigatorias...");
        var plan=CfResolve(i,category,selected,id=>CurseForgeCatalog.Files(id,i.GameVersion,i.Loader),token);
        var paths=new List<string>();
        string dir=category==6?Path.Combine(ModFolder(root,i),"mods"):VisualDirectory(root,i,category==12?"resourcepack":"shader");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in plan){
            string name=CfValue(f,"fileName"),target=PackPath(dir,name);
            if(!names.Add(name)||File.Exists(target+".disabled"))throw new IOException("Conflito de arquivo: "+name);
            if(File.Exists(target)&&!CfValid(target,Convert.ToInt64(f["fileLength"]),CfHash(f,1)))throw new IOException("Arquivo existente diferente: "+name);
        }
        try{
            int n=0;
            foreach(var f in plan){
                token.ThrowIfCancellationRequested();
                string target=PackPath(dir,CfValue(f,"fileName"));
                report("Instalando dependencias: "+(++n)+"/"+plan.Count);
                if(File.Exists(target)&&CfValid(target,Convert.ToInt64(f["fileLength"]),CfHash(f,1)))continue;
                CfInstall(root,i,category,f,report,token,true);
                paths.Add(target);
            }
        }catch{
            foreach(string path in paths)if(File.Exists(path))File.Delete(path);
            throw;
        }
        report("Instalacao concluida: "+plan.Count+" arquivo(s) verificado(s).");
    }
}
