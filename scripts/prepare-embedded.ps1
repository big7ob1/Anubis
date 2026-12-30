# Downloads the unmodified upstream binaries that Anubis bundles:
#   - gnirehtet (Rust, win64)  : gnirehtet.exe + gnirehtet.apk
#   - Android platform-tools   : adb.exe + AdbWinApi.dll + AdbWinUsbApi.dll
# Usage:  pwsh ./scripts/prepare-embedded.ps1
$ErrorActionPreference = "Stop"

$root     = Split-Path -Parent $PSScriptRoot
$dest     = Join-Path $root "src/Anubis/Assets/Embedded/win-x64"
$cache    = Join-Path $root "tools-cache"
New-Item -ItemType Directory -Force -Path $dest, $cache | Out-Null

$gnirehtetVer  = "v2.5.1"
$gnirehtetUrl  = "https://github.com/Genymobile/gnirehtet/releases/download/$gnirehtetVer/gnirehtet-rust-win64-$gnirehtetVer.zip"
$platformTools = "https://dl.google.com/android/repository/platform-tools-latest-windows.zip"

function Get-File($url, $out) {
    if (-not (Test-Path $out)) {
        Write-Host "Downloading $url"
        Invoke-WebRequest -Uri $url -OutFile $out -UseBasicParsing
    }
}

# Copies a file found anywhere inside an extracted archive (the upstream zips
# wrap their files in a versioned sub-folder, e.g. gnirehtet-rust-win64/).
function Copy-FromArchive($dir, $fileName, $target) {
    $src = Get-ChildItem -Path $dir -Recurse -File -Filter $fileName | Select-Object -First 1
    if (-not $src) {
        throw "Archive in '$dir' did not contain '$fileName'. Contents: $((Get-ChildItem -Path $dir -Recurse -File | Select-Object -ExpandProperty FullName) -join ', ')"
    }
    Write-Host "  $fileName <- $($src.FullName)"
    Copy-Item -LiteralPath $src.FullName -Destination $target -Force
}

$ghZip = Join-Path $cache "gnirehtet-rust-win64-$gnirehtetVer.zip"
Get-File $gnirehtetUrl $ghZip
$ghDir = Join-Path $cache "gnirehtet"
if (Test-Path $ghDir) { Remove-Item -Recurse -Force $ghDir }
Expand-Archive -Path $ghZip -DestinationPath $ghDir -Force
Copy-FromArchive $ghDir "gnirehtet.exe" $dest
Copy-FromArchive $ghDir "gnirehtet.apk" $dest

$ptZip = Join-Path $cache "platform-tools.zip"
Get-File $platformTools $ptZip
$ptDir = Join-Path $cache "platform-tools"
if (Test-Path $ptDir) { Remove-Item -Recurse -Force $ptDir }
Expand-Archive -Path $ptZip -DestinationPath $ptDir -Force
foreach ($f in "adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll") {
    Copy-FromArchive $ptDir $f $dest
}

Write-Host "Embedded tools ready in $dest"
Get-ChildItem $dest | Select-Object Name, Length | Format-Table -AutoSize
