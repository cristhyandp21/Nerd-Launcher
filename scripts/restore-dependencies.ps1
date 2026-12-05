[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$root = Split-Path -Parent $PSScriptRoot
$target = Join-Path $root 'dependencias\WebView2'
$uri = 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.2903.40/microsoft.web.webview2.1.0.2903.40.nupkg'
$hash = 'EF128016DD1E51C59178C827ED5B8AA3322C57AFA8675D930F8109505542AD74'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('nerd-sdk-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $archive = Join-Path $temp 'sdk.nupkg'
    Invoke-WebRequest -UseBasicParsing -Uri $uri -OutFile $archive -TimeoutSec 120
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $hash) { throw 'NuGet package SHA-256 mismatch.' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        $files = @{
            'lib/net462/Microsoft.Web.WebView2.Core.dll'='88A3B62F45225A811CDB85DF6DFD95C2BFF9A0E43E3B04F813B125EACA56CC9F'
            'runtimes/win-x64/native/WebView2Loader.dll'='462B36FD1BE6CA9F7563466A89E57C41EF4A4DEF3E0A84FA885D203AEA4A3AAF'
            'LICENSE.txt'='0AF8F1B807512AAE39C2AC1AA4D0CAE65CABECB6FD554B8439A5162A0D6ECA55'
            'NOTICE.txt'='106423785C5B7EBA0A8E61D1837F2132E9C828E20AD530F565D981C1DF60DD90'
        }
        foreach ($name in $files.Keys) {
            $entry = $zip.GetEntry($name)
            if (!$entry) { throw "Missing SDK file: $name" }
            $output = Join-Path $target ($name.Replace('/','\'))
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($output)) | Out-Null
            $staged = Join-Path $temp ([Guid]::NewGuid().ToString('N'))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$staged)
            if ((Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash -ne $files[$name]) { throw "SDK file hash mismatch: $name" }
            Copy-Item -LiteralPath $staged -Destination $output -Force
        }
    } finally { $zip.Dispose() }
    foreach($pair in @(@('LICENSE.txt','WebView2-LICENSE.txt'),@('NOTICE.txt','WebView2-NOTICE.txt'))){
        $expected=(Get-FileHash -LiteralPath (Join-Path $target $pair[0]) -Algorithm SHA256).Hash
        if((Get-FileHash -LiteralPath (Join-Path $root $pair[1]) -Algorithm SHA256).Hash -ne $expected){throw "Committed upstream notice differs: $($pair[1])"}
    }
    Write-Host 'Verified WebView2 SDK and upstream notices.'
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
