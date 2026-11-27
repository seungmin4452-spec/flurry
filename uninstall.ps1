# Removes the installed Flurry (same as Settings > Apps > Flurry > Uninstall, without prompts).
# Settings in %APPDATA%\Flurry are kept; pass -RemoveSettings to delete them too.
param([switch]$RemoveSettings)
$exe = Join-Path $env:LOCALAPPDATA 'Programs\Flurry\Flurry.exe'
if (Test-Path $exe) {
    $p = Start-Process $exe -ArgumentList '/uninstall', '/S' -PassThru
    $p.WaitForExit()
    Start-Sleep -Seconds 3 # the uninstaller finishes from a copy in %TEMP%
}
if ($RemoveSettings) { Remove-Item (Join-Path $env:APPDATA 'Flurry') -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host 'Flurry removed.'
