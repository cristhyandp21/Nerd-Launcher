[CmdletBinding()]
param(
    [string]$Output = (Join-Path $PSScriptRoot 'bin\Nerd-Launcher-0.33.5.exe'),
    [string]$WebViewSdk = (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.web.webview2\1.0.2903.40'),
    [string]$PackageDirectory = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory), [switch]$CompileOnly, [string]$AuthorizedDirectory
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'Instale o .NET Framework 4.8 para Windows x64.'
}
$outputFile = [IO.Path]::GetFullPath($Output)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($outputFile)) | Out-Null
$options = @('/nologo', '/optimize+', '/warn:4', '/warnaserror+', '/target:winexe', '/platform:x64', '/codepage:65001', "/out:$outputFile")
$core = Join-Path $WebViewSdk 'lib\net462\Microsoft.Web.WebView2.Core.dll'
$loader = Join-Path $WebViewSdk 'runtimes\win-x64\native\WebView2Loader.dll'
if (!(Test-Path -LiteralPath $core)) {
    $ide = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2022\BuildTools\Common7\IDE'
    $core = Join-Path $ide 'PrivateAssemblies\Microsoft.Web.WebView2.Core.dll'
    $loader = Join-Path $ide 'CommonExtensions\Microsoft\Markdown\runtimes\win-x64\native\WebView2Loader.dll'
}
if (!(Test-Path -LiteralPath $core) -or !(Test-Path -LiteralPath $loader) -or
    [Reflection.AssemblyName]::GetAssemblyName($core).Version.ToString() -ne '1.0.2903.40' -or
    [Diagnostics.FileVersionInfo]::GetVersionInfo($loader).ProductVersion -ne '1.0.2903.40') {
    throw 'Indique em -WebViewSdk o pacote Microsoft.Web.WebView2 1.0.2903.40 com o loader x64.'
}
if ((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne '88A3B62F45225A811CDB85DF6DFD95C2BFF9A0E43E3B04F813B125EACA56CC9F' -or
    (Get-FileHash -LiteralPath $loader -Algorithm SHA256).Hash -ne '462B36FD1BE6CA9F7563466A89E57C41EF4A4DEF3E0A84FA885D203AEA4A3AAF') {
    throw 'WebView2 SDK SHA-256 mismatch.'
}
$options += "/reference:$core"
foreach ($wpf in 'PresentationCore','WindowsBase') {
    $assembly = Join-Path $env:WINDIR ("Microsoft.NET\Framework64\v4.0.30319\WPF\" + $wpf + '.dll')
    if (!(Test-Path -LiteralPath $assembly)) { throw "Dependência WPF ausente: $wpf" }
    $options += "/reference:$assembly"
}
$options += "/resource:$core,portal.core.dll"
$options += "/resource:$loader,portal.loader.dll"
$options += "/resource:$(Join-Path $PSScriptRoot 'WebView2-notices.txt'),WebView2-notices.txt"
$options += "/resource:$(Join-Path $PSScriptRoot 'WebView2-LICENSE.txt'),WebView2-LICENSE.txt"
$options += "/resource:$(Join-Path $PSScriptRoot 'WebView2-NOTICE.txt'),WebView2-NOTICE.txt"
foreach ($reference in 'System.Drawing','System.Windows.Forms','System.Web.Extensions','System.IO.Compression','System.Security','System.Web','System.Xaml','System.Xml') {
    $options += "/reference:$reference.dll"
}
$options += "/win32icon:$(Join-Path $PSScriptRoot 'rabbit.ico')"
$options += "/resource:$(Join-Path $PSScriptRoot 'rabbit.ico'),nerd.ico"
$options += "/resource:$(Join-Path $PSScriptRoot 'portal-snapshot.json'),portal-snapshot.json"
$options += "/resource:$(Join-Path $PSScriptRoot 'PRIVACY.md'),privacy-policy.md"
foreach ($asset in 'vanilla-grass.png', 'Rn_Team_Animada.gif', 'auth-logo.gif', 'auth-logo-still.png', 'wordmark.png', 'rabbit.png', 'city.jpg', 'farm.jpg', 'castle.jpg', 'sky.jpg', 'sidebar.jpg') {
    $options += "/resource:$(Join-Path $PSScriptRoot $asset),$asset"
}
if ($AuthorizedDirectory) {
    foreach ($id in '1232977/9543622','1721405/9100896') {
        foreach ($ext in 'bin','manifest','sig') {
            $file=Join-Path $AuthorizedDirectory ($id+'.'+$ext)
            if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing authorized resource: $id.$ext" }
            $options += "/resource:$file,authorized.$($id.Replace('/','.')).$ext"
        }
    }
}
foreach ($source in 'AssemblyInfo', 'Dashboard', 'Interaction', 'Pages', 'Product', 'Vanilla', 'Versions', 'GameFiles', 'Runtime', 'Modrinth', 'NetworkPages', 'PortalCatalog', 'PortalReader', 'PortalSdk','PortalImages', 'InstanceServers', 'MinecraftDns', 'MicrosoftAuth','AuthReturnPage','InstanceActivation','PackIcons','InstancePackArt','LauncherSplash','ModernScroll','SpotlightCarousel','NerdProgress','Popup','PopupTheme','PopupInputs','ModernInputs','PlayerHead','NetworkStatusTile','SearchBar','SkinService','SkinPreview','SkinManager','QuickSearch','PopularShortcuts','HomeServers','Tray','LauncherUpdates','LauncherUninstall','Privacy','LoaderProfiles','ForgeLoaders','PackInstaller','ModManager','ModManagerPage','PackRepair','PackManager','PackMigration','PackBackup','PackRestore','PackBackupPage','OfficialPackManifest','OfficialPackPage','CurseForgeCatalog','CurseForgePage','CurseForgeInstall','CurseForgeDependencies','CurseForgeTests','CurseForgePack','CurseForgeSources','CurseForgeExternal','CurseForgeManual','OfficialCurseForge','OfficialPackIntegrationTests','ExplorePlay','VisualPacks','VisualPacksPage','StyledSelect','StableRendering','StyledSelectTests','NavigationHistory','ServerCards','MultiAccounts','MultiAccountsPage','TrustedCache','UpdateSignature','SignedUpdateInstaller','LauncherImport','LauncherImportPage') {
    $options += Join-Path $PSScriptRoot ($source + '.cs')
}
& $compiler @options
if ($LASTEXITCODE -ne 0) { throw "O compilador retornou $LASTEXITCODE." }
Get-Item -LiteralPath $outputFile | Select-Object Name, Length
if ($CompileOnly) { return }; $package = & (Join-Path $PSScriptRoot 'package.ps1') -Executable $outputFile -DestinationDirectory $PackageDirectory
Write-Host ("ZIP: {0}" -f $package.FullName)
