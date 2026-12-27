# Builds the pages of the new PC windows (the phone app's React code) into service\webui, which the program
# carries inside itself. Needs Node.js and "npm ci" in app\ once. Run by build-release.ps1 and the
# GitHub build; for a quick local test run it by hand, then build the program.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$app  = Join-Path $root 'app'
$out  = Join-Path $root 'service\webui'
if (-not (Test-Path (Join-Path $app 'node_modules\react'))) { Push-Location $app; npm ci --no-audit --no-fund; Pop-Location }
$esbuild = @((Join-Path $app 'node_modules\.bin\esbuild.cmd'), (Join-Path $app 'node_modules\@esbuild\win32-x64\esbuild.exe')) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $esbuild) { throw 'esbuild was not found in app\node_modules (run npm ci in app\)' }
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $out | Out-Null
& $esbuild (Join-Path $app 'src\main.jsx') --bundle --minify --jsx=automatic --format=iife --target=chrome110 `
    '--define:process.env.NODE_ENV=\"production\"' --loader:.svg=dataurl --loader:.png=dataurl "--outfile=$out\app.js" --log-level=error
if ($LASTEXITCODE -ne 0) { throw 'esbuild failed' }
Copy-Item (Join-Path $app 'public\icon.svg') $out
# The website's two fonts come with the program (app\public\fonts: Atkinson Hyperlegible Next and Mono, SIL Open
# Font License); nothing is loaded from another site. Without the font files the page uses the Windows fonts
# (Segoe UI, Cascadia Mono, Consolas).
$fonts = @(Get-ChildItem (Join-Path $app 'public\fonts\*.woff2') -ErrorAction SilentlyContinue)
$fontLink = ''
if ($fonts.Count -gt 0) {
    New-Item -ItemType Directory (Join-Path $out 'fonts') | Out-Null
    $fonts | Copy-Item -Destination (Join-Path $out 'fonts')
    Copy-Item (Join-Path $app 'public\fonts.css') $out
    $fontLink = '<link rel="stylesheet" href="fonts.css">'
}
# The settings window writes its page names in Doto, as the website does, only when the Doto file came with the
# program (class "doto", read by app\src\doto.js). Without it the page names stay drawn in dots.
$doto = Test-Path (Join-Path $app 'public\fonts\doto-latin.woff2')
$htmlTag = if ($doto) { '<html lang="en" class="doto">' } else { '<html lang="en">' }
@"
<!doctype html>
$htmlTag
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; connect-src 'self'">
<title>GuardianGate</title>
$fontLink<link rel="stylesheet" href="app.css">
</head>
<body class="pc">
<div id="root" style="display:contents"></div>
<script src="app.js"></script>
</body>
</html>
"@ | Set-Content -Encoding utf8 (Join-Path $out 'index.html')
Write-Host "Pages built: service\webui"
