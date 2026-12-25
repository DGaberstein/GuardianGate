# Builds the release: dist\GuardianGate-Setup.exe (the one file a parent runs) and dist\GuardianGate-win-x64.zip.
# The program is self-contained: the PC it is installed on needs no .NET.
param([switch]$SkipTests) # the build on GitHub runs the tests as their own step
$ErrorActionPreference = 'Stop'
# The tests target .NET 8; with only a newer .NET installed, let them run on it.
if (-not $env:DOTNET_ROLL_FORWARD) { $env:DOTNET_ROLL_FORWARD = 'Major' }
$root = Split-Path $PSScriptRoot -Parent
$out  = Join-Path $root 'dist\release'
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
if (-not $SkipTests) {
    dotnet test (Join-Path $root 'service.Tests') --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
}
# The pages of the PC windows (service\webui) go inside the program; without them it falls back to the old windows.
& (Join-Path $PSScriptRoot 'build-webui.ps1')
if (-not (Test-Path (Join-Path $root 'service\webui\app.js'))) { throw 'The window pages were not built' }
dotnet publish (Join-Path $root 'service') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $out
# Compression halves the file (about 156 MB to 69 MB) and adds about 70 ms to each start.
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
Remove-Item "$out\*.pdb" -ErrorAction SilentlyContinue
Move-Item "$out\GuardianGate.exe" "$out\GuardianGate-Setup.exe" -Force
Copy-Item (Join-Path $PSScriptRoot 'TESTING.md') $out
Copy-Item "$out\GuardianGate-Setup.exe" (Join-Path $root 'dist\GuardianGate-Setup.exe') -Force
# The checksum the automatic update compares the download with.
$hash = (Get-FileHash (Join-Path $root 'dist\GuardianGate-Setup.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content (Join-Path $root 'dist\GuardianGate-Setup.exe.sha256') "$hash  GuardianGate-Setup.exe" -NoNewline
Compress-Archive "$out\*" (Join-Path $root 'dist\GuardianGate-win-x64.zip') -Force
Write-Host "Done: dist\GuardianGate-Setup.exe and dist\GuardianGate-win-x64.zip"