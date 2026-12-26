# Signs a release: writes GuardianGate-Setup.exe.sig next to the setup file, for the version in
# service\GuardianGate.Service.csproj. Upload the .sig file to the draft release, then publish it.
param(
    [string]$Exe = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist\GuardianGate-Setup.exe'),
    [string]$Key = (Join-Path $env:USERPROFILE 'GuardianGate-signing\guardiangate-signing.pem')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$version = ([xml](Get-Content (Join-Path $root 'service\GuardianGate.Service.csproj'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No <Version> in service\GuardianGate.Service.csproj' }
# A setup built while UpdateKey.cs was empty refuses every later update once installed: never sign one.
if ((Get-Content (Join-Path $root 'service\UpdateKey.cs') -Raw) -notmatch 'PublicKey\s*=\s*"[^"\s]+"') {
    throw 'service\UpdateKey.cs has no public key. Run installer\new-signing-key.ps1, commit the file, then tag and build the release again.'
}
Write-Host 'Only sign a setup that was built after service\UpdateKey.cs got the public key (the tag build checks this).'
Write-Host "sha256 of $Exe :" (Get-FileHash $Exe -Algorithm SHA256).Hash.ToLowerInvariant()
Push-Location $root
try {
    dotnet run --project (Join-Path $root 'tools\ReleaseSigner') -- sign $Exe $version $Key
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} finally { Pop-Location }
