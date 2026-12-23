# GuardianGate installer. Run from an administrator PowerShell, inside the unzipped release folder.
#   .\install.ps1
$ErrorActionPreference = 'Stop'
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error 'Please run this in an administrator PowerShell (right-click, Run as administrator).'
}
$src = Join-Path $PSScriptRoot 'GuardianGate.exe'
if (-not (Test-Path $src)) { Write-Error "GuardianGate.exe not found next to install.ps1" }

$dest = Join-Path $env:ProgramFiles 'GuardianGate'
$exe  = Join-Path $dest 'GuardianGate.exe'

if (Get-Service GuardianGate -ErrorAction SilentlyContinue) {
    Stop-Service GuardianGate -Force -ErrorAction SilentlyContinue
    # The small window in each child's session runs from the same program file; close it too.
    Get-Process -Name GuardianGate -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    sc.exe delete GuardianGate | Out-Null
    Start-Sleep -Seconds 2
}
New-Item -ItemType Directory -Force $dest | Out-Null
Get-ChildItem $dest -Filter *.exe | Remove-Item -Force   # drop the program file of an older version
Copy-Item $src $exe -Force

New-Service -Name GuardianGate -BinaryPathName "`"$exe`"" -DisplayName 'GuardianGate' `
    -Description 'Parental control: daily time limit and bedtime for linked child accounts.' `
    -StartupType Automatic | Out-Null
# Restart automatically if it ever stops.
sc.exe failure GuardianGate reset= 86400 actions= restart/5000/restart/5000/restart/5000 | Out-Null
Start-Service GuardianGate

# Put a short "gg" command on the PATH for the admin.
$cmd = Join-Path $dest 'gg.cmd'
Set-Content $cmd "@echo off`r`n`"$exe`" %*"
$machinePath = [Environment]::GetEnvironmentVariable('Path','Machine')
if ($machinePath -notlike "*$dest*") { [Environment]::SetEnvironmentVariable('Path', "$machinePath;$dest", 'Machine') }

Write-Host ''
Write-Host 'GuardianGate is installed and running.' -ForegroundColor Green
Write-Host 'Next, open a NEW administrator PowerShell and run:'
Write-Host '  gg list-accounts'
Write-Host '  gg link --user <child account> --name "Name" --limit 120 --bedtime 21:00-07:00'
Write-Host '  gg status'
Write-Host '  gg check      (confirms Safe Mode protection, time zone lock and account types)'
