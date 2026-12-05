[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Executable,
    [string]$DestinationDirectory = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
)

$ErrorActionPreference = 'Stop'
$source = Get-Item -LiteralPath $Executable
if ($source -isnot [IO.FileInfo] -or $source.Extension -ine '.exe' -or $source.Length -eq 0) {
    throw 'Escolha um executável válido para empacotar.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$sourceHash = (Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash

function Test-LauncherArchive([string]$Path, [IO.FileInfo]$File, [string]$ExpectedHash) {
    $zip = $null
    try {
        $zip = [IO.Compression.ZipFile]::OpenRead($Path)
        if ($zip.Entries.Count -ne 1) { return $false }
        $entry = $zip.Entries[0]
        if ($entry.FullName -cne $File.Name -or $entry.Length -ne $File.Length) { return $false }
        $stream = $entry.Open()
        try { return (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -eq $ExpectedHash }
        finally { $stream.Dispose() }
    }
    catch [IO.InvalidDataException] { return $false }
    finally { if ($null -ne $zip) { $zip.Dispose() } }
}

function Publish-LauncherPackage([IO.DirectoryInfo]$Folder, [IO.FileInfo]$File, [string]$Hash, [IO.FileInfo]$VerifiedZip) {
    $baseName = $File.BaseName
    $primary = Join-Path $Folder.FullName ($baseName + '.zip')
    if ([IO.File]::Exists($primary) -and (Test-LauncherArchive $primary $File $Hash)) {
        return (Get-Item -LiteralPath $primary)
    }

    $staging = Join-Path $Folder.FullName ('.nerd-' + [Guid]::NewGuid().ToString('N') + '.zip')
    try {
        if ($null -eq $VerifiedZip) {
            Compress-Archive -LiteralPath $File.FullName -DestinationPath $staging -CompressionLevel Optimal
        } else {
            [IO.File]::Copy($VerifiedZip.FullName, $staging, $false)
        }
        if (!(Test-LauncherArchive $staging $File $Hash)) { throw 'Falha ao verificar o executável dentro do ZIP.' }

        # Keep a different build (or an unrelated file) that already uses this name.
        for ($number = 1; ; $number++) {
            $name = if ($number -eq 1) { $baseName + '.zip' } else { "$baseName-$number.zip" }
            $destination = Join-Path $Folder.FullName $name
            if ([IO.Directory]::Exists($destination)) { continue }
            try {
                [IO.File]::Move($staging, $destination)
                break
            }
            catch [IO.IOException] {
                if (![IO.File]::Exists($destination)) { throw }
                if (Test-LauncherArchive $destination $File $Hash) { break }
            }
        }
        return (Get-Item -LiteralPath $destination)
    }
    finally {
        if ([IO.File]::Exists($staging)) { [IO.File]::Delete($staging) }
    }
}

$local = Publish-LauncherPackage $source.Directory $source $sourceHash $null
if ([string]::IsNullOrWhiteSpace($DestinationDirectory)) {
    Write-Warning "Área de Trabalho indisponível. O ZIP está em $($local.FullName)."
    return $local
}
try {
    $target = [IO.DirectoryInfo]::new([IO.Path]::GetFullPath($DestinationDirectory))
    if ($target.FullName -ieq $source.Directory.FullName) { return $local }
    if (!$target.Exists) { $target.Create() }
    return (Publish-LauncherPackage $target $source $sourceHash $local)
}
catch {
    Write-Warning "Não foi possível gravar o ZIP em $DestinationDirectory. O ZIP verificado está em $($local.FullName). $($_.Exception.Message)"
    return $local
}
