param(
    [Parameter(Mandatory = $true)]
    [string] $Version,
    [Parameter(Mandatory = $true)]
    [string] $Package,
    [Parameter(Mandatory = $true)]
    [string] $Evidence,
    [Parameter(Mandatory = $true)]
    [string] $ReleaseNotes,
    # Publish as a pre-release; GitHub then doesn't mark it as Latest.
    [switch] $Prerelease
)

$ErrorActionPreference = 'Stop'
$repo = 'OneTrueHeir-Valentine/BerwickWorkshop'
$source = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$packagePath = (Resolve-Path -LiteralPath $Package -ErrorAction Stop).Path
$notesPath = (Resolve-Path -LiteralPath $ReleaseNotes -ErrorAction Stop).Path
$checker = Join-Path $PSScriptRoot 'check-release.ps1'

& $checker -Version $Version -Package $packagePath -Evidence $Evidence
if (-not $?) { throw 'Release verification failed.' }

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    throw 'GitHub CLI is required to publish a release.'
}
$tag = "v$Version"
$head = (& git -C $source rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not find the source commit.' }
$remote = (& gh repo view $repo --json nameWithOwner --jq '.nameWithOwner')
if ($LASTEXITCODE -ne 0 -or $remote.Trim() -ne $repo) {
    throw 'GitHub CLI could not verify the destination repository.'
}

$main = & gh api "repos/$repo/git/ref/heads/main" --jq '.object.sha'
if ($LASTEXITCODE -ne 0 -or $main.Trim() -ne $head) {
    throw 'The reviewed source commit is not the current main branch head.'
}

$remoteTags = & gh api "repos/$repo/git/matching-refs/tags/$tag" --jq '.[].ref'
if ($LASTEXITCODE -ne 0) {
    throw 'Could not check existing Git tags.'
}
if (@($remoteTags | Where-Object { $_ -eq "refs/tags/$tag" }).Count -gt 0) {
    throw "Tag $tag already exists. Nothing was changed."
}

$existing = & gh release list --repo $repo --json tagName --limit 100
if ($LASTEXITCODE -ne 0) { throw 'Could not query existing releases.' }
if (@($existing | ConvertFrom-Json | Where-Object { $_.tagName -eq $tag }).Count -gt 0) {
    throw "Release $tag already exists. Nothing was changed."
}

$createArgs = @($tag, $packagePath, '--repo', $repo, '--target', $head, '--title', "Berwick Workshop $Version", '--notes-file', $notesPath)
if ($Prerelease) { $createArgs += '--prerelease' }
& gh release create @createArgs
if ($LASTEXITCODE -ne 0) { throw 'GitHub did not publish the release.' }
$details = & gh release view $tag --repo $repo --json assets,isPrerelease | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or
    -not @($details.assets | Where-Object { $_.name -eq [IO.Path]::GetFileName($packagePath) }).Count) {
    throw 'The release is present, but the expected application archive could not be verified.'
}
if ([bool]$details.isPrerelease -ne [bool]$Prerelease) {
    throw 'The release is present, but its pre-release setting is not the one requested.'
}
$kind = if ($Prerelease) { 'pre-release' } else { 'release' }
Write-Host "Published $tag as a $kind from $head with the verified application archive."
