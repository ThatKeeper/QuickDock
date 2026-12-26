# Genera artifacts\QuickDock-Setup-<version>.exe. Requiere el SDK de .NET 10 e Inno Setup 6.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"; if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Falta Inno Setup 6: https://jrsoftware.org/isinfo.php' }
if (Test-Path "$root\artifacts\publish") { Remove-Item "$root\artifacts\publish" -Recurse -Force }
& $dotnet publish "$root\src\QuickDock.App" -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o "$root\artifacts\publish" --nologo
if ($LASTEXITCODE) { throw 'Falló la publicación' }
& $iscc /Q "$PSScriptRoot\QuickDock.iss"
if ($LASTEXITCODE) { throw 'Falló el instalador' }
Get-Item "$root\artifacts\QuickDock-Setup-*.exe"
