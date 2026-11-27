# Installs the freshly built bin\Flurry.exe for the current user (same as running the
# installer with /S): %LOCALAPPDATA%\Programs\Flurry, start at sign-in, Start-menu shortcut,
# an entry in Settings > Apps, and starts it.
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'bin\Flurry.exe'
if (-not (Test-Path $exe)) { throw "bin\Flurry.exe not found (run .\build.ps1 first)" }
$p = Start-Process $exe -ArgumentList '/S' -PassThru
$p.WaitForExit()
Write-Host "Flurry installed: $env:LOCALAPPDATA\Programs\Flurry\Flurry.exe"
