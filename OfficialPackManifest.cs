using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Globalization;

internal static class OfficialPackManifest
{
    // Distinct signature domain; no unsigned fallback or remotely supplied key.
    internal sealed class Entry {
        internal string Server,Project,Release,Hash;
        internal long Size;
    }
    private const string Header="RNTeam.NerdLauncher.OfficialPack.v1";
    private static bool Id(string value){return Regex.IsMatch(value??"",@"\A[A-Za-z0-9]{8}\z");}
    internal static byte[] Encode(Entry e){
        if(e==null||!Regex.IsMatch(e.Server??"",@"\A[a-z0-9][a-z0-9-]{0,63}\z")||!Id(e.Project)||!Id(e.Release)||!Regex.IsMatch(e.Hash??"",@"\A[a-f0-9]{128}\z")||e.Size<=0||e.Size>1024L*1024*1024)throw new InvalidDataException("Manifesto oficial inválido.");
        return new UTF8Encoding(false,true).GetBytes(Header+"\n"+e.Server+"\n"+e.Project+"\n"+e.Release+"\n"+e.Hash+"\n"+e.Size.ToString(CultureInfo.InvariantCulture)+"\n");
    }
    internal static Entry Parse(byte[] bytes){
        if(bytes==null||bytes.Length==0||bytes.Length>2048)throw new InvalidDataException("Manifesto oficial excede limite.");
        var lines=new UTF8Encoding(false,true).GetString(bytes).Split('\n');long size;
        if(lines.Length!=7||lines[0]!=Header||!long.TryParse(lines[5],NumberStyles.None,CultureInfo.InvariantCulture,out size))throw new InvalidDataException("Formato de manifesto inválido.");
        var entry=new Entry{Server=lines[1],Project=lines[2],Release=lines[3],Hash=lines[4],Size=size};
        if(!bytes.SequenceEqual(Encode(entry)))throw new InvalidDataException("Manifesto não canônico.");
        return entry;
    }
    internal static Entry Authenticate(byte[] bytes,byte[] signature,string expectedServer){
        if(bytes==null||bytes.Length>2048||signature==null||signature.Length!=512||!UpdateSignature.VerifyProduction(bytes,signature))throw new IOException("Assinatura oficial inválida.");
        var entry=Parse(bytes);
        if(!string.Equals(entry.Server,expectedServer,StringComparison.Ordinal))throw new IOException("Manifesto pertence a outro servidor.");
        return entry;
    }
    internal static void Match(Entry entry,string project,PackRelease release){
        if(entry==null||release==null||entry.Project!=project||entry.Release!=release.Id||entry.Hash!=release.Hash||entry.Size!=release.Size)throw new IOException("Release diverge do manifesto oficial.");
    }
    internal static void Test(){
        var entry=new Entry{Server="potatomaster2",Project="abcdefgh",Release="12345678",Hash=new string('a',128),Size=12345};
        var bytes=Encode(entry);var parsed=Parse(bytes);
        var release=new PackRelease{Id=entry.Release,Hash=entry.Hash,Size=entry.Size};
        Match(parsed,entry.Project,release);
        bool rejected=false;release.Size++;try{Match(parsed,entry.Project,release);}catch(IOException){rejected=true;}if(!rejected)throw new IOException("Invalid pack size accepted.");
        rejected=false;try{Authenticate(bytes,new byte[512],entry.Server);}catch(IOException){rejected=true;}if(!rejected)throw new IOException("Unsigned pack accepted.");
        rejected=false;try{Parse(bytes.Concat(new byte[]{10}).ToArray());}catch(InvalidDataException){rejected=true;}if(!rejected)throw new IOException("Noncanonical manifest accepted.");
        rejected=false;try{Parse(UpdateSignature.Manifest("99.0.0",new string('a',64),1,new string('b',64),1));}catch(InvalidDataException){rejected=true;}if(!rejected)throw new IOException("Update domain accepted as pack.");
    }
}
