# Publishes a new version to GitHub Releases. Installed copies pick it up through the auto-update.
#   1. Raise Version in src\Installer.cs (e.g. 1.1.0 -> 1.2.0)
#   2. .\release.ps1 "what changed"
param([string]$Notes = "")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$m = Select-String -Path src\Installer.cs -Pattern 'Version = "([0-9.]+)"'
$ver = $m.Matches[0].Groups[1].Value
$tag = "v$ver"
if (git tag --list $tag) { throw "$tag is already released. Raise Version in src\Installer.cs first." }
.\pack.ps1
git add -A
git commit -m "Flurry $ver" 2>$null
git tag $tag
git push origin HEAD --tags
if ($Notes -eq "") { $Notes = "Flurry $ver" }
gh release create $tag dist\FlurrySetup.exe --title "Flurry $ver" --notes $Notes
Write-Host "Released $tag"
