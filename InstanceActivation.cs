using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Diagnostics;

internal sealed class InstanceActivation : IDisposable
{
    private readonly EventWaitHandle signal;
    private bool disposed;
    private InstanceActivation(EventWaitHandle handle){signal=handle;}
    internal static string Name{
        get{using(var identity=WindowsIdentity.GetCurrent())return @"Local\RNTeam.NerdLauncher.Activate.v1."+identity.User.Value;}
    }
    internal static InstanceActivation Create(string name){
        using(var identity=WindowsIdentity.GetCurrent()){
            var security=new EventWaitHandleSecurity();
            security.SetAccessRuleProtection(true,false);
            security.AddAccessRule(new EventWaitHandleAccessRule(identity.User,EventWaitHandleRights.FullControl,AccessControlType.Allow));
            bool created;
            return new InstanceActivation(new EventWaitHandle(false,EventResetMode.AutoReset,name,out created,security));
        }
    }
    internal static bool Signal(string name,int timeout){
        var clock=Stopwatch.StartNew();
        do{
            try{
                using(var handle=EventWaitHandle.OpenExisting(name,EventWaitHandleRights.Modify))
                    return handle.Set();
            }catch(WaitHandleCannotBeOpenedException){}
            catch(UnauthorizedAccessException){return false;}
            if(clock.ElapsedMilliseconds>=timeout)break;
            Thread.Sleep(75);
        }while(true);
        return false;
    }
    internal bool Pending(){return !disposed&&signal.WaitOne(0);}
    public void Dispose(){if(disposed)return;disposed=true;signal.Dispose();}
    internal static void Test(){
        string name=Name+".test."+Guid.NewGuid().ToString("N");
        if(Signal(name,0))throw new IOException("Evento de ativação inexistente foi encontrado.");
        using(var activation=Create(name)){
            if(activation.Pending()||!Signal(name,0)||!activation.Pending()||activation.Pending())
                throw new IOException("Sinalização de instância inválida.");
            if(!Signal(name,0)||!Signal(name,0)||!activation.Pending()||activation.Pending())
                throw new IOException("Eventos repetidos não foram agrupados.");
        }
        if(Signal(name,0))throw new IOException("Evento permaneceu aberto após encerramento.");
    }
}
