using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

internal static class UpdateSignature
{
    // Public parameters only. Enrollment requires a reviewed source change;
    // never read a replacement public key from GitHub or the update ZIP.
    private const string ProductionModulus="x6draDeC1oObZ+WgaUW+orDv35NXQukjEyozmUFPToD1ekPI2v6AGFPMsAtBkH5N6npLowm9b1bjJwzMn5/T1Id+XCbal6V1LHW4Z+fLh0CdaLjao6kNYs4EkkIzN89gFHmWWcs0Md62peNqnrpzqGzGU89iDVWvfkc5WXk1mYr4Dx9mYgEt1sh/vFKPc+NXfVM8Tuy65Up6a75Y9zn4BzSpQMrG7g5mRPgLPwIXUduL4+nbdCb+4i8vRl2ep7CSF38wFQBaDfMLclJzzmdlr7qLcE/2G/LyJ07TYBq0NmlDkHRadItKxxxNmN8OMfyVZjFHCwaiMeGasLWMf+RIQZCLdi/MJ8YXpGBLZKrIf8axWsuYODXCruXSxs0J5s3UIg4mx+IzfA1VUcgF/LTgSFWFWm4t5A2im0ZBNoBKU/A34kd2hzRpruJKevT3TwtkXJ2flZGZtajpQ07WDqVUGmebn2FlyN6jTyyIPn7W+D5qJvHGG30z+8uexD3nRO0sjfeFjVujhDy3rAG+DqK9ii0H3r9xsY4U2rm7R6gQCws6rS5k1+ZlczB4qy1TrNwIGbNtN1VGzWkauJ9ONQ5BugRH4nVSNC4Sd7dxTdT/Qu/Cq1c/yTeOZuwg5nX5e2hCY3AuKBjdcb7FW4LWWuHI0+KTnUbkys9Qa0vNIRqizLk=";
    private const string ProductionExponent="AQAB";
        internal const string CertificateSha256="a3680ad554f49632d8a96c1b127be5e185c0a2709ce02f1bb76f8383f8c11716";
    internal static bool Enrolled {get{return ProductionModulus.Length!=0;}}
    // Enabled after official key proof, user-confirmed backup recovery and isolated installer validation.
    internal static bool InstallationEnabled {get{return Enrolled;}}
    internal static byte[] Manifest(string version,string zipHash,long zipSize,string exeHash,long exeSize){
        if(!Regex.IsMatch(version??"",@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")||
            !Regex.IsMatch(zipHash??"",@"\A[a-f0-9]{64}\z")||!Regex.IsMatch(exeHash??"",@"\A[a-f0-9]{64}\z")||
            zipSize<=0||zipSize>100L*1024*1024||exeSize<=0||exeSize>100L*1024*1024)
            throw new InvalidDataException("Manifesto de atualização inválido.");
        return new UTF8Encoding(false,true).GetBytes("RNTeam.NerdLauncher.Update.v1\ncristhyandp21/Nerd-Launcher\n"+version+"\n"+
            "Nerd-Launcher-"+version+".zip\n"+zipHash+"\n"+zipSize.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\n"+
            "Nerd-Launcher-"+version+".exe\n"+exeHash+"\n"+exeSize.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\n");
    }
    private static bool Verify(RSAParameters key,byte[] manifest,byte[] signature){
        if(key.Modulus==null||key.Modulus.Length<384||key.Modulus.Length>512||signature==null||signature.Length!=key.Modulus.Length)return false;
        using(var rsa=new RSACryptoServiceProvider(new CspParameters{ProviderType=24})){
            rsa.PersistKeyInCsp=false;rsa.ImportParameters(key);
            return rsa.VerifyData(manifest,CryptoConfig.MapNameToOID("SHA256"),signature);
        }
    }
    internal static bool VerifyProduction(byte[] manifest,byte[] signature){
        if(!Enrolled)return false;
        return Verify(new RSAParameters{Modulus=Convert.FromBase64String(ProductionModulus),Exponent=Convert.FromBase64String(ProductionExponent)},manifest,signature);
    }
    internal sealed class Signed
    {
        internal string Version, ZipHash, ExeHash;
        internal long ZipSize, ExeSize;
    }
    internal static Signed ParseManifest(byte[] bytes){
        if(bytes==null||bytes.Length>4096)throw new InvalidDataException("Manifesto de assinatura inválido.");
        string text=new UTF8Encoding(false,true).GetString(bytes);
        var lines=text.Split('\n');
        long zipSize,exeSize;
        if(lines.Length!=10||lines[0]!="RNTeam.NerdLauncher.Update.v1"||lines[1]!="cristhyandp21/Nerd-Launcher"||
            !long.TryParse(lines[5],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out zipSize)||
            !long.TryParse(lines[8],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out exeSize))
            throw new InvalidDataException("Manifesto de assinatura inválido.");
        var canonical=Manifest(lines[2],lines[4],zipSize,lines[7],exeSize);
        if(!System.Linq.Enumerable.SequenceEqual(bytes,canonical))throw new InvalidDataException("Manifesto não canônico.");
        return new Signed{Version=lines[2],ZipHash=lines[4],ZipSize=zipSize,ExeHash=lines[7],ExeSize=exeSize};
    }
    internal static Signed Authenticate(byte[] manifest,byte[] signature){
        if(!VerifyProduction(manifest,signature))throw new IOException("Assinatura do editor ausente ou inválida.");
        return ParseManifest(manifest);
    }

    internal static void Test(){
        using(var signer=new RSACryptoServiceProvider(3072,new CspParameters{ProviderType=24})){
            signer.PersistKeyInCsp=false;
            var key=signer.ExportParameters(false);
            var manifest=Manifest("99.0.0",new string('a',64),123,new string('b',64),456);
            var parsed=ParseManifest(manifest);if(parsed.Version!="99.0.0"||parsed.ZipSize!=123||parsed.ExeSize!=456)throw new IOException("Manifesto inválido.");var sig=signer.SignData(manifest,CryptoConfig.MapNameToOID("SHA256"));
            if(!Verify(key,manifest,sig))throw new IOException("Assinatura válida rejeitada.");
            var changed=Manifest("99.0.1",new string('a',64),123,new string('b',64),456);
            if(Verify(key,changed,sig))throw new IOException("Versão adulterada aceita.");
            changed=Manifest("99.0.0",new string('c',64),123,new string('b',64),456);
            if(Verify(key,changed,sig))throw new IOException("Hash ZIP adulterado aceito.");
            changed=Manifest("99.0.0",new string('a',64),123,new string('c',64),456);
            if(Verify(key,changed,sig))throw new IOException("Hash EXE adulterado aceito.");
            changed=Manifest("99.0.0",new string('a',64),124,new string('b',64),456);
            if(Verify(key,changed,sig))throw new IOException("Tamanho adulterado aceito.");
            using(var other=new RSACryptoServiceProvider(3072,new CspParameters{ProviderType=24})){
                other.PersistKeyInCsp=false;
                if(Verify(other.ExportParameters(false),manifest,sig))throw new IOException("Chave não autorizada aceita.");
            }
                        if(!Enrolled||Convert.FromBase64String(ProductionModulus).Length!=512)throw new IOException("Chave oficial RSA 4096 ausente.");
            using(var foreign=new RSACryptoServiceProvider(4096,new CspParameters{ProviderType=24})){
                foreign.PersistKeyInCsp=false;
                var foreignSignature=foreign.SignData(manifest,CryptoConfig.MapNameToOID("SHA256"));
                if(VerifyProduction(manifest,foreignSignature))throw new IOException("Chave não autorizada RSA 4096 aceita.");
            }
            if(!InstallationEnabled)throw new IOException("Instalação assinada não habilitada.");
        }
    }
}
