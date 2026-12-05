using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

internal static class MinecraftDns
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SrvRecord
    {
        internal IntPtr Next, Owner;
        internal ushort Type, DataLength;
        internal uint Flags, Ttl, Reserved;
        internal IntPtr Target;
        internal ushort Priority, Weight, Port, Padding;
    }

    [DllImport("dnsapi.dll", EntryPoint = "DnsQuery_W", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DnsQuery(string name, ushort type, uint options, IntPtr extra, out IntPtr records, IntPtr reserved);

    [DllImport("dnsapi.dll", ExactSpelling = true)]
    private static extern void DnsFree(IntPtr records, int freeType);

    internal static Server Resolve(Server requested)
    {
        if (requested.Port != 25565 || Uri.CheckHostName(requested.Host) != UriHostNameType.Dns) return requested;
        IntPtr records = IntPtr.Zero;
        try
        {
            if (DnsQuery("_minecraft._tcp." + requested.Host.TrimEnd('.'), 33, 0, IntPtr.Zero, out records, IntPtr.Zero) != 0)
                return requested;
            var available = new List<SrvRecord>();
            var node = records;
            for (int i = 0; node != IntPtr.Zero && i < 64; i++, node = Marshal.ReadIntPtr(node))
            {
                if (Marshal.ReadInt16(node, 2 * IntPtr.Size) != 33 ||
                    Marshal.ReadInt16(node, 2 * IntPtr.Size + 2) < IntPtr.Size + 6) continue;
                var entry = (SrvRecord)Marshal.PtrToStructure(node, typeof(SrvRecord));
                if (entry.Target != IntPtr.Zero) available.Add(entry);
            }
            if (available.Count == 0) return requested;
            int priority = available.Min(item => item.Priority);
            var best = available.Where(item => item.Priority == priority).ToArray();
            var random = new Random(Guid.NewGuid().GetHashCode());
            int total = best.Sum(item => (int)item.Weight);
            var selected = best[random.Next(best.Length)];
            if (total > 0)
            {
                int ticket = random.Next(total);
                foreach (var entry in best)
                {
                    ticket -= entry.Weight;
                    if (ticket < 0) { selected = entry; break; }
                }
            }
            var target = (Marshal.PtrToStringUni(selected.Target) ?? "").TrimEnd('.');
            if (target.Length == 0) throw new IOException("Este domínio não oferece um servidor Minecraft ativo.");
            var destination = new Server { Name = requested.Name, Host = target, Port = selected.Port };
            return Preferences.ValidServer(destination) ? destination : requested;
        }
        finally { if (records != IntPtr.Zero) DnsFree(records, 1); }
    }
}
