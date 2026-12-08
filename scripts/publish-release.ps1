#Requires -Version 7
[CmdletBinding()]
param([string]$Output = "artifacts/VCVH-Native-Windows")
$ErrorActionPreference = "Stop"
Set-Location (Resolve-Path (Join-Path $PSScriptRoot ".."))
$root = [IO.Path]::GetFullPath((Get-Location).Path)
$dest = [IO.Path]::GetFullPath((Join-Path $root $Output))
$allowed = [IO.Path]::GetFullPath((Join-Path $root "artifacts")) + [IO.Path]::DirectorySeparatorChar
if (!$dest.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase)) { throw "Output must be under artifacts/" }
if (Test-Path $dest) { throw "Output already exists. Use a fresh artifacts subdirectory." }
dotnet publish src/VCVH.Desktop/VCVH.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:NuGetAudit=true -p:NuGetAuditMode=all -o $dest
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item LICENSE,THIRD_PARTY_NOTICES.txt,DEPENDENCY_NOTICES.txt $dest -Force
foreach ($item in @("VCVH-Studio-Art.exe","database.db","classdata.tpk","LICENSE","THIRD_PARTY_NOTICES.txt","DEPENDENCY_NOTICES.txt","DirectML.dll","frames","locales","licenses/SAM_LICENSE.txt","locales/en-US.yaml","locales/es-MX.yaml")) {
    if (!(Test-Path (Join-Path $dest $item))) { throw "Missing distribution item: $item" }
}
$frames = @(Get-ChildItem (Join-Path $dest "frames") -File -Filter *.png)
if ($frames.Count -ne 34) { throw "Expected 34 frames, found $($frames.Count)" }
foreach ($sourceFrame in Get-ChildItem src/VCVH.Core/Resources/frames -Filter *.png -File) {
    $packaged = Join-Path $dest ("frames/" + $sourceFrame.Name)
    if (!(Test-Path $packaged) -or (Get-FileHash $sourceFrame.FullName).Hash -ne (Get-FileHash $packaged).Hash) {
        throw "Frame missing or changed: $($sourceFrame.Name)"
    }
}
if ((Get-FileHash database.db).Hash -ne (Get-FileHash (Join-Path $dest "database.db")).Hash) { throw "Catalog differs from source" }
if ((Get-FileHash src/VCVH.Core/Resources/classdata.tpk).Hash -ne (Get-FileHash (Join-Path $dest "classdata.tpk")).Hash) { throw "Class database differs from source" }
if (Get-ChildItem $dest -Recurse -File -Filter sixlabors.lic) { throw "Private build license must not be distributed" }
# Debug symbols and import libraries are build-only, never part of the portable ZIP.
Get-ChildItem $dest -Recurse -File | Where-Object Extension -in '.pdb','.lib' | Remove-Item
# Match the existing updater's allowlist; fail publication rather than ship
# unmanaged sidecar files or inadvertently bundle private build state.
$rootFiles = @('VCVH-Studio-Art.exe','DirectML.dll','classdata.tpk','database.db','LICENSE','THIRD_PARTY_NOTICES.txt','DEPENDENCY_NOTICES.txt')
foreach ($file in Get-ChildItem $dest -Recurse -Force -File) {
    $relative = $file.FullName.Substring($dest.Length+1).Replace('\','/')
    if ($relative -notin $rootFiles -and $relative -ne 'licenses/SAM_LICENSE.txt' -and
        $relative -notmatch '^frames/[A-Za-z0-9_.-]{1,96}\.png
Get-ChildItem $dest -Recurse -File | ForEach-Object { $_.FullName.Substring($dest.Length+1) }
Write-Host "Distribution ready: $dest"
 -and
        $relative -notmatch '^locales/[A-Za-z0-9_.-]{1,95}\.yaml
Get-ChildItem $dest -Recurse -File | ForEach-Object { $_.FullName.Substring($dest.Length+1) }
Write-Host "Distribution ready: $dest"
) {
        throw "Unexpected distribution file: $relative"
    }
}
foreach ($folder in Get-ChildItem $dest -Recurse -Force -Directory) {
    $relative=$folder.FullName.Substring($dest.Length+1).Replace('\','/')
    if ($relative -notin @('frames','locales','licenses')) {throw "Unexpected distribution directory: $relative"}
}
Get-ChildItem $dest -Recurse -File | ForEach-Object { $_.FullName.Substring($dest.Length+1) }
Write-Host "Distribution ready: $dest"
