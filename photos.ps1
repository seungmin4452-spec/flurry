# Manages the present photos on GitHub (the "photos" pre-release). Installed copies pick up changes
# within 5 minutes (and at start) — no build or release needed.
#   .\photos.ps1                     # list
#   .\photos.ps1 add a.jpg b.webp    # upload (replaces a photo with the same name)
#   .\photos.ps1 remove a.jpg        # delete
#   .\photos.ps1 sync                # make the release match the img\ folder exactly
# You can also drag photos onto the release page: https://github.com/seungmin4452-spec/flurry/releases/tag/photos
param([string]$Cmd = "list", [Parameter(ValueFromRemainingArguments)][string[]]$Files)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$tag = "photos"

# Must stay a pre-release: otherwise it becomes "latest" and breaks the app's update check.
gh release view $tag *> $null
if ($LASTEXITCODE) {
    gh release create $tag --prerelease --title "선물 사진" --notes "산타 선물 사진이에요. 여기에 올린 사진을 설치된 Flurry가 받아 가요. (프리릴리스로 둬야 해요)"
}

switch ($Cmd) {
    "list"   { gh release view $tag --json assets --jq '.assets[] | "\(.name)  (\(.size / 1024 | floor) KB)"' }
    "add"    { gh release upload $tag @Files --clobber }
    "remove" { foreach ($f in $Files) { gh release delete-asset $tag (Split-Path $f -Leaf) -y } }
    "sync"   {
        # The deposit QR (입금qr.*, any name with "qr") is built into the exe and always in the present; don't upload it.
        $imgs = @(Get-ChildItem img -File | Where-Object { $_.BaseName -notmatch "qr" })
        $local = @($imgs | ForEach-Object { $_.Name })
        $remote = @(gh release view $tag --json assets --jq '.assets[].name')
        foreach ($r in $remote) { if ($local -notcontains $r) { gh release delete-asset $tag $r -y } }
        $paths = @($imgs | ForEach-Object { $_.FullName })
        if ($paths.Count) { gh release upload $tag @paths --clobber }
    }
    default  { throw "list | add <files> | remove <names> | sync" }
}
