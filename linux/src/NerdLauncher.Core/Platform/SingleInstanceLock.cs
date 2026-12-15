namespace NerdLauncher.Core.Platform;

/// <summary>
/// Substitui o Mutex nomeado do Windows. No Linux o .NET aplica flock(LOCK_EX) quando o arquivo
/// é aberto com FileShare.None; o kernel libera o lock automaticamente se o processo morrer,
/// então não existe "lock órfão" para limpar.
/// </summary>
public sealed class SingleInstanceLock : IDisposable
{
    readonly FileStream stream;
    SingleInstanceLock(FileStream stream) { this.stream = stream; }

    public static SingleInstanceLock? TryAcquire(string root)
    {
        LinuxPaths.EnsurePrivateDirectory(root);
        try
        {
            var fs = new FileStream(Path.Combine(root, "launcher.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            fs.SetLength(0);
            var pid = System.Text.Encoding.ASCII.GetBytes(Environment.ProcessId.ToString());
            fs.Write(pid); fs.Flush();
            return new SingleInstanceLock(fs);
        }
        catch (IOException) { return null; }
    }

    public void Dispose() => stream.Dispose();
}
