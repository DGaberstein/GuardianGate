# Builds the pages of the new PC windows (the phone app's React code) into service\webui, which the program
# carries inside itself. Needs Node.js and "npm install" in app\ once. Run by build-release.ps1 and the
# GitHub build; for a quick local test run it by hand, then build the program.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$app  = Join-Path $root 'app'
$out  = Join-Path $root 'service\webui'
if (-not (Test-Path (Join-Path $app 'node_modules\react'))) { Push-Location $app; npm install --no-audit --no-fund; Pop-Location }
$esbuild = @((Join-Path $app 'node_modules\.bin\esbuild.cmd'), (Join-Path $app 'node_modules\@esbuild\win32-x64\esbuild.exe')) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $esbuild) { throw 'esbuild was not found in app\node_modules (run npm install in app\)' }
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $out | Out-Null
& $esbuild (Join-Path $app 'src\main.jsx') --bundle --minify --jsx=automatic --format=iife --target=chrome110 `
    '--define:process.env.NODE_ENV=\"production\"' --loader:.svg=dataurl --loader:.png=dataurl "--outfile=$out\app.js" --log-level=error
if ($LASTEXITCODE -ne 0) { throw 'esbuild failed' }
Copy-Item (Join-Path $app 'public\icon.svg') $out
@"
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src https://fonts.gstatic.com; img-src 'self' data:; connect-src 'self'">
<title>GuardianGate</title>
<link href="https://fonts.googleapis.com/css2?family=Doto:wght@700;900&family=Inter:wght@400;500;600;700&family=JetBrains+Mono:wght@500;700&display=swap" rel="stylesheet">
<link rel="stylesheet" href="app.css">
</head>
<body class="pc">
<div id="root" style="display:contents"></div>
<script src="app.js"></script>
</body>
</html>
"@ | Set-Content -Encoding utf8 (Join-Path $out 'index.html')
Write-Host "Pages built: service\webui"
