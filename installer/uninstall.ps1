# Removes the GuardianGate service and program. Settings stay in C:\ProgramData\GuardianGate unless -RemoveData is given.
param([switch]$RemoveData)
$ErrorActionPreference = 'Stop'
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error 'Please run this in an administrator PowerShell.'
}
if (Get-Service GuardianGate -ErrorAction SilentlyContinue) {
    Stop-Service GuardianGate -Force -ErrorAction SilentlyContinue
    sc.exe delete GuardianGate | Out-Null
}
$dest = Join-Path $env:ProgramFiles 'GuardianGate'
Start-Sleep -Seconds 2
if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
$machinePath = [Environment]::GetEnvironmentVariable('Path','Machine')
[Environment]::SetEnvironmentVariable('Path', (($machinePath -split ';' | Where-Object { $_ -and $_ -notlike "*\GuardianGate" }) -join ';'), 'Machine')
if ($RemoveData) { Remove-Item (Join-Path $env:ProgramData 'GuardianGate') -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host 'GuardianGate removed.' -ForegroundColor Green
