# Removes the GuardianGate service and program. Settings stay in C:\ProgramData\GuardianGate unless -RemoveData is given.
param([switch]$RemoveData)
$ErrorActionPreference = 'Stop'
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error 'Please run this in an administrator PowerShell.'
}
$dest = Join-Path $env:ProgramFiles 'GuardianGate'
$exe  = Join-Path $dest 'GuardianGate.exe'
if (Get-Service GuardianGate -ErrorAction SilentlyContinue) {
    Stop-Service GuardianGate -Force -ErrorAction SilentlyContinue
    # The small window in each child's session runs from the same program file; close it too.
    Get-Process -Name GuardianGate -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    sc.exe delete GuardianGate | Out-Null
}
# Give Windows back its defaults: no Safe Mode entry, standard users may change the time zone again.
if (Test-Path $exe) { & $exe restore-system }
else {
    'Minimal','Network' | ForEach-Object { Remove-Item "HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\$_\GuardianGate" -Recurse -ErrorAction SilentlyContinue }
    Write-Warning 'Program file missing: the time zone right for standard users was not restored. Restore it in secpol.msc (User Rights Assignment, Change the time zone).'
}
Start-Sleep -Seconds 2
if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
$machinePath = [Environment]::GetEnvironmentVariable('Path','Machine')
[Environment]::SetEnvironmentVariable('Path', (($machinePath -split ';' | Where-Object { $_ -and $_ -notlike "*\GuardianGate" }) -join ';'), 'Machine')
if ($RemoveData) { Remove-Item (Join-Path $env:ProgramData 'GuardianGate') -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host 'GuardianGate removed.' -ForegroundColor Green
