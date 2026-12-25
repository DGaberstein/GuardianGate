# Makes the release signing key once. The private key goes password-protected into the folder (default
# %USERPROFILE%\GuardianGate-signing, never inside the repository); the public key is written into
# service\UpdateKey.cs. Back up the key file and its password offline, then commit service\UpdateKey.cs.
param([string]$Folder = (Join-Path $env:USERPROFILE 'GuardianGate-signing'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    dotnet run --project (Join-Path $root 'tools\ReleaseSigner') -- new-key $Folder
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} finally { Pop-Location }
