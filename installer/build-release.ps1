# Builds dist\GuardianGate-win-x64.zip : GuardianGate as one self-contained exe (no .NET needed on the child PC) plus the install scripts.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out  = Join-Path $root 'dist\release'
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
dotnet test (Join-Path $root 'service.Tests') --nologo
if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
dotnet publish (Join-Path $root 'service') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $out
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
Remove-Item "$out\*.pdb" -ErrorAction SilentlyContinue
Copy-Item (Join-Path $PSScriptRoot 'install.ps1'), (Join-Path $PSScriptRoot 'uninstall.ps1') $out
Copy-Item (Join-Path $PSScriptRoot 'TESTING.md') $out
Compress-Archive "$out\*" (Join-Path $root 'dist\GuardianGate-win-x64.zip') -Force
Write-Host "Done: dist\GuardianGate-win-x64.zip"
