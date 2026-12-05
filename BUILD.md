# Build and verification

## Environment
- Windows x64, Windows PowerShell 5.1 and .NET Framework 4.8/4.8.1.
- The x64 .NET Framework C# compiler and WPF reference assemblies installed with Windows/.NET.
- Microsoft.Web.WebView2 SDK version 1.0.2903.40; the upstream package is pinned by SHA-256.
- For interactive portal features, the Microsoft Edge WebView2 Runtime is a separately installed system dependency.

From the repository root:

```powershell
powershell.exe -NoProfile -File .\scripts\restore-dependencies.ps1
powershell.exe -NoProfile -File .\build.ps1 -WebViewSdk (Resolve-Path .\dependencias\WebView2) -PackageDirectory (Join-Path $PWD 'bin')
```

The build verifies the SDK DLL hashes and compiles source and embedded resources with warnings treated as errors. The output EXE and ZIP are in bin. Use a clean output directory to avoid confusing an older package with a newly compiled one.

```powershell
$p = Start-Process -FilePath .\bin\Nerd-Launcher-0.31.0.exe -ArgumentList '--self-test' -WorkingDirectory .\bin -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Self-test failed: $($p.ExitCode)" }
```

Self-tests use simulated accounts and UI fixtures, do not launch a live Minecraft session, and do not publish a release. They exercise UI layout, popup behavior, tray, progress, package handling, and update extraction/rollback. A real Microsoft login, server connection and remote self-update require separate integration tests.

## CI
The Windows workflow checks out the reviewed commit, restores the pinned NuGet package directly from its official HTTPS endpoint, verifies hashes, compiles, runs self-tests, and uploads an unsigned build artifact. It does not publish releases or sign binaries. Actions are pinned by commit SHA. No build cache or untrusted executable input is used. The hosted Windows compiler/OS image can change, so byte-for-byte reproducibility is not claimed.

SignPath integration will be configured only after eligibility, credentials, project metadata and the artifact policy are approved. A signing request must originate from the hosted build and require manual approval.
