[CmdletBinding(DefaultParameterSetName='Public')]
param(
    [string]$CertificateThumbprint = '62C04A96B50866CC6C51951769955007BBED6543',
    [Parameter(Mandatory=$true,ParameterSetName='Public')][switch]$PublicKeyOnly,
    [Parameter(Mandatory=$true,ParameterSetName='Sign')]
    [Parameter(Mandatory=$true,ParameterSetName='Verify')][string]$Package,
    [Parameter(Mandatory=$true,ParameterSetName='Sign')][string]$ExpectedZipSha256,
    [Parameter(Mandatory=$true,ParameterSetName='Verify')][switch]$VerifyOnly,
    [Parameter(ParameterSetName='Verify')][string]$PublicCertificate
)
$ErrorActionPreference='Stop'
$expectedCert='A3680AD554F49632D8A96C1B127BE5E185C0A2709CE02F1BB76F8383F8C11716'
if($CertificateThumbprint -ne '62C04A96B50866CC6C51951769955007BBED6543'){throw 'Unexpected signing certificate. Key rotation requires reviewed source changes.'}
$cert=if($PublicCertificate){[Security.Cryptography.X509Certificates.X509Certificate2]::new((Get-Item -LiteralPath $PublicCertificate).FullName)}else{Get-Item -LiteralPath ("Cert:\CurrentUser\My\"+$CertificateThumbprint)}
$pub=$null;$rsa=$null
try{
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$finger=[BitConverter]::ToString($sha.ComputeHash($cert.RawData)).Replace('-','')}finally{$sha.Dispose()}
    if($finger -ne $expectedCert -or $cert.Thumbprint -ne $CertificateThumbprint){throw 'Certificate fingerprint mismatch.'}
    $pub=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($cert)
    if(!$pub -or $pub.KeySize -ne 4096){throw 'Pinned RSA 4096 public key required.'}
    if($PublicKeyOnly){
        $parameters=$pub.ExportParameters($false)
        [pscustomobject]@{CertificateSha256=$finger;Modulus=[Convert]::ToBase64String($parameters.Modulus);Exponent=[Convert]::ToBase64String($parameters.Exponent)}
        return
    }
    if(!$VerifyOnly -and $ExpectedZipSha256 -notmatch '\A[0-9a-fA-F]{64}\z'){throw 'Supply an independently reviewed ZIP SHA-256.'}
    $file=Get-Item -LiteralPath $Package
    if($file.Name -notmatch '\ANerd-Launcher-((?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4}))\.zip\z'){throw 'Unexpected package filename.'}
    $version=$Matches[1]
    if($file.Length -lt 1 -or $file.Length -gt 100MB){throw 'Unexpected package size.'}
    $prefix=Join-Path $file.DirectoryName ("Nerd-Launcher-"+$version)
    $manifestPath=$prefix+'.update-manifest.txt';$signaturePath=$prefix+'.update-signature.bin'
    if(!$VerifyOnly -and ((Test-Path -LiteralPath $manifestPath) -or (Test-Path -LiteralPath $signaturePath))){throw 'Output already exists; no overwrite.'}
    Add-Type -AssemblyName System.IO.Compression
    $stream=[IO.File]::Open($file.FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try{
        $zipHash=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash.ToLowerInvariant()
        if(!$VerifyOnly -and $zipHash -ne $ExpectedZipSha256.ToLowerInvariant()){throw 'Reviewed ZIP hash mismatch.'}
        $stream.Position=0
        $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read,$true)
        try{
            $name="Nerd-Launcher-$version.exe"
            if($zip.Entries.Count -ne 1 -or $zip.Entries[0].FullName -ne $name){throw 'Package must contain exactly the expected EXE.'}
            $entry=$zip.Entries[0];$exeSize=$entry.Length
            if($exeSize -lt 1 -or $exeSize -gt 100MB){throw 'Unexpected EXE size.'}
            $input=$entry.Open()
            try{$exeHash=(Get-FileHash -InputStream $input -Algorithm SHA256).Hash.ToLowerInvariant()}finally{$input.Dispose()}
        }finally{$zip.Dispose()}
        $manifest=[Text.UTF8Encoding]::new($false).GetBytes((@('RNTeam.NerdLauncher.Update.v1','cristhyandp21/Nerd-Launcher',$version,$file.Name,$zipHash,$stream.Length.ToString([Globalization.CultureInfo]::InvariantCulture),$name,$exeHash,$exeSize.ToString([Globalization.CultureInfo]::InvariantCulture),'') -join [char]10))
        if($VerifyOnly){
            if((Get-Item -LiteralPath $manifestPath).Length -ne $manifest.Length -or (Get-Item -LiteralPath $signaturePath).Length -ne 512){throw 'Sidecar size mismatch.'}
            $provided=[IO.File]::ReadAllBytes($manifestPath)
            if([Convert]::ToBase64String($provided) -cne [Convert]::ToBase64String($manifest)){throw 'Manifest differs from actual ZIP contents.'}
            $signature=[IO.File]::ReadAllBytes($signaturePath)
            if(!$pub.VerifyData($manifest,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){throw 'Signature verification failed.'}
            [pscustomobject]@{Verified=$true;Version=$version;ZipSHA256=$zipHash;ExeSHA256=$exeHash;CertificateSHA256=$finger}
            return
        }
        if(!$cert.HasPrivateKey){throw 'Signing requires the private key in the authorized Windows user store.'}
        if((Get-Date) -lt $cert.NotBefore -or (Get-Date) -gt $cert.NotAfter){throw 'Signing certificate outside validity period.'}
        $rsa=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
        if(!$rsa -or $rsa.KeySize -ne 4096){throw 'RSA 4096 signing key required.'}
        $signature=$rsa.SignData($manifest,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
        if(!$pub.VerifyData($manifest,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){throw 'Signature verification failed.'}
        $out=[IO.File]::Open($manifestPath,[IO.FileMode]::CreateNew);try{$out.Write($manifest,0,$manifest.Length)}finally{$out.Dispose()}
        $out=[IO.File]::Open($signaturePath,[IO.FileMode]::CreateNew);try{$out.Write($signature,0,$signature.Length)}finally{$out.Dispose()}
        [pscustomobject]@{Signed=$true;Version=$version;ZipSHA256=$zipHash;ExeSHA256=$exeHash;Manifest=$manifestPath;Signature=$signaturePath}
    }finally{$stream.Dispose()}
}finally{if($rsa){$rsa.Dispose()};if($pub){$pub.Dispose()};$cert.Dispose()}
