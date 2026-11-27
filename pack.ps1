# Builds Flurry and makes the file to hand out: dist\FlurrySetup.exe.
# It is the app itself: run from anywhere but the install folder, it shows the installer
# (install per user without admin rights, or run without installing).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
& (Join-Path $root 'build.ps1')
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$setup = Join-Path $dist 'FlurrySetup.exe'
Copy-Item (Join-Path $root 'bin\Flurry.exe') $setup -Force
Write-Host "Installer: $setup"
