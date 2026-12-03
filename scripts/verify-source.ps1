#Requires -Version 7
$ErrorActionPreference = "Stop"
Set-Location (Resolve-Path (Join-Path $PSScriptRoot ".."))
$frames = @(Get-ChildItem src/VCVH.Core/Resources/frames -Filter *.png -File)
if ($frames.Count -ne 34) { throw "Expected 34 source frames; found $($frames.Count)" }
foreach ($f in $frames) {
    $bytes = [IO.File]::ReadAllBytes($f.FullName)
    if ($bytes.Length -lt 8 -or [BitConverter]::ToString($bytes,0,8) -ne '89-50-4E-47-0D-0A-1A-0A') { throw "Invalid PNG: $($f.Name)" }
}
foreach ($f in @("database.db","src/VCVH.Core/Resources/classdata.tpk","LICENSE","THIRD_PARTY_NOTICES.txt","DEPENDENCY_NOTICES.txt")) {
    if (!(Test-Path $f -PathType Leaf)) { throw "Required file missing: $f" }
}
Write-Host "Source resources verified: 34 PNG frames, catalog, class database and notices."
