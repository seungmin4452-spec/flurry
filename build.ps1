# Builds bin\Flurry.exe with the C# compiler that ships with Windows (.NET Framework 4.8).
# No SDK or Visual Studio needed.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc (.NET Framework 4.x is required)." }

$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }

# App icon: generated once from tools\MakeIcon.cs.
$icon = Join-Path $root 'assets\Flurry.ico'
if (-not (Test-Path $icon)) {
    New-Item -ItemType Directory -Force (Split-Path $icon) | Out-Null
    $tool = Join-Path $env:TEMP 'FlurryMakeIcon.exe'
    & $csc /nologo /target:exe "/out:$tool" /r:System.Drawing.dll (Join-Path $root 'tools\MakeIcon.cs')
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    & $tool $icon
    Remove-Item $tool -ErrorAction SilentlyContinue
}

# Santa's present: the photos in img\ are embedded in the exe (WebP etc. converted to PNG first).
$wpf = Join-Path (Split-Path $csc) 'WPF'
$packer = Join-Path $env:TEMP 'FlurryPackImages.exe'
$stage = Join-Path $env:TEMP 'FlurryGiftImages'
& $csc /nologo /codepage:65001 /target:exe "/out:$packer" "/r:$(Join-Path $wpf 'PresentationCore.dll')" "/r:$(Join-Path $wpf 'WindowsBase.dll')" `
    /r:System.Xaml.dll (Join-Path $root 'tools\PackImages.cs')
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$staged = @(& $packer (Join-Path $root 'img') $stage)
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Remove-Item $packer -ErrorAction SilentlyContinue
$resources = @($staged | Where-Object { $_ } | ForEach-Object { "/resource:$_,Flurry.Gift.$(Split-Path $_ -Leaf)" })
Write-Host "Gift photos: $($resources.Count)"

& $csc /nologo /target:winexe /optimize+ /platform:x64 /codepage:65001 /warn:4 /unsafe `
    "/out:$(Join-Path $out 'Flurry.exe')" `
    $resources `
    "/win32manifest:$(Join-Path $root 'app.manifest')" `
    "/win32icon:$icon" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xaml.dll `
    "/r:$(Join-Path $wpf 'PresentationCore.dll')" "/r:$(Join-Path $wpf 'WindowsBase.dll')" `
    $sources
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Write-Host "Built: $(Join-Path $out 'Flurry.exe')"
