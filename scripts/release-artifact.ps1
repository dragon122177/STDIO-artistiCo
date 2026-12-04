#Requires -Version 7
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet("Prepare","Reuse","Publish")][string]$Mode)
$ErrorActionPreference = "Stop"
Set-Location (Resolve-Path (Join-Path $PSScriptRoot ".."))
$root = (Get-Location).Path
$dir = Join-Path $env:RUNNER_TEMP "vcvh-verified-release"
$zipName = "VCVH-Studio-Art-win-x64.zip"
$zip = Join-Path $dir $zipName
$manifestPath = Join-Path $dir "provenance.json"
[xml]$project = Get-Content src/VCVH.Desktop/VCVH.Desktop.csproj
$version = [string]$project.Project.PropertyGroup.Version
$tree = (git rev-parse 'HEAD^{tree}').Trim()
if ($LASTEXITCODE -ne 0 -or $tree -notmatch '^[a-f0-9]{40}$') { throw "Cannot identify source tree" }
function Read-VerifiedPackage {
    param([string]$ExpectedRun)
    $manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.schema -ne 1 -or $manifest.repository -cne $env:GITHUB_REPOSITORY -or
        $manifest.tree -cne $tree -or $manifest.version -cne $version -or
        [string]$manifest.run -cne $ExpectedRun -or $manifest.sha256 -notmatch '^[A-Fa-f0-9]{64}$' -or
        !(Test-Path $zip -PathType Leaf) -or
        (Get-FileHash $zip -Algorithm SHA256).Hash -ne $manifest.sha256) {
        throw "Verified package identity mismatch"
    }
    return $manifest
}
function Api([string]$Route) {
    $raw = gh api $Route
    if ($LASTEXITCODE -ne 0) { throw "GitHub API request failed" }
    return (($raw -join "`n") | ConvertFrom-Json)
}
if ($Mode -eq "Prepare") {
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    Compress-Archive -Path artifacts/VCVH-Native-Windows/* -DestinationPath $zip -CompressionLevel Fastest
    @{
        schema=1; repository=$env:GITHUB_REPOSITORY; tree=$tree; version=$version
        run=$env:GITHUB_RUN_ID; sha256=(Get-FileHash $zip -Algorithm SHA256).Hash
    } | ConvertTo-Json | Set-Content $manifestPath -Encoding utf8
    exit 0
}
if ($Mode -eq "Reuse") {
    $reused=$false
    # Only reuse successful same-repository PR validation for an actual merge
    # commit. Squash/rebase/direct pushes and unavailable artifacts rebuild.
    try {
        if ($env:GITHUB_EVENT_NAME -ne "push" -or $env:GITHUB_REF -ne "refs/heads/main") { throw "Not a main push" }
        $parents = ((git show -s --format=%P HEAD).Trim() -split ' ')
        if ($LASTEXITCODE -ne 0 -or $parents.Count -ne 2) { throw "Not a two-parent merge" }
        $head=$parents[1]
        if ($head -notmatch '^[a-f0-9]{40}$') { throw "Invalid merge parent" }
        $runs=Api "repos/$env:GITHUB_REPOSITORY/actions/workflows/native-checks.yml/runs?event=pull_request&head_sha=$head&status=success&per_page=20"
        foreach ($run in $runs.workflow_runs) {
            if ($run.event -ne "pull_request" -or $run.conclusion -ne "success" -or $run.status -ne "completed" -or
                $run.head_sha -cne $head -or $run.head_repository.full_name -cne $env:GITHUB_REPOSITORY -or
                $run.path -ne ".github/workflows/native-checks.yml") { continue }
            $runId=[string]$run.id
            if ($runId -notmatch '^\d+$') { continue }
            try {
                $artifacts=Api "repos/$env:GITHUB_REPOSITORY/actions/runs/$runId/artifacts?per_page=100"
                $candidate=@($artifacts.artifacts | Where-Object { $_.name -eq "VCVH-Verified-Release" -and !$_.expired })
                if ($candidate.Count -ne 1) { continue }
                if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
                gh run download $runId --repo $env:GITHUB_REPOSITORY --name VCVH-Verified-Release --dir $dir
                if ($LASTEXITCODE -ne 0) { throw "Artifact download failed" }
                $null=Read-VerifiedPackage -ExpectedRun $runId
                $reused=$true
                "source_run=$runId" >> $env:GITHUB_OUTPUT
                Write-Host "Reuse approved PR run $runId; exact source tree and ZIP SHA256 match."
                break
            } catch { Write-Host "Candidate $runId unavailable or mismatched; full validation fallback." }
        }
    } catch { Write-Host "Reuse unavailable: $($_.Exception.Message)" }
    if (!$reused -and (Test-Path $dir)) { Remove-Item $dir -Recurse -Force }
    "reused=$($reused.ToString().ToLowerInvariant())" >> $env:GITHUB_OUTPUT
    exit 0
}
if ($env:GITHUB_REF -ne "refs/heads/main" -or $env:GITHUB_EVENT_NAME -eq "pull_request") { throw "Publishing restricted to main" }
$tag = "native-v$version"
gh release view $tag *> $null
if ($LASTEXITCODE -eq 0) { Write-Host "Existing release retained."; exit 0 }
$sourceRun = if ($env:VCVH_REUSED_RUN) { $env:VCVH_REUSED_RUN } else { $env:GITHUB_RUN_ID }
$manifest=Read-VerifiedPackage -ExpectedRun $sourceRun
gh release create $tag $zip --target $env:GITHUB_SHA --title "VCVH Studio Art $version" --notes "Native Windows validated package. Source tree: $tree. Validation run: $sourceRun. ZIP SHA256: $($manifest.sha256). Extract all resources together." --latest=false
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
