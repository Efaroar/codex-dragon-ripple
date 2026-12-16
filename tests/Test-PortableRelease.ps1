#requires -Version 7.4
# No GitHub calls or real tags. The fake gh implements just the release operations under test.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. "$root/packaging/PackageTools.ps1"
$version = Get-RippleReleaseVersion $root
$tag = "v$version"
$name = Get-ReleaseArchiveName $version
$commit = 'a' * 40
$temp = [IO.Directory]::CreateTempSubdirectory('ripple-publish-').FullName
$archive = Join-Path $temp $name
$oldRepo = $env:GITHUB_REPOSITORY
$oldEvent = $env:GITHUB_EVENT_NAME
$oldRef = $env:GITHUB_REF
$env:GITHUB_REPOSITORY = 'Efaroar/codex-dragon-ripple'
$env:GITHUB_EVENT_NAME = 'push'
$env:GITHUB_REF = "refs/tags/$tag"

function gh {
    $state.calls++
    $cmd = $args -join ' '
    if ($cmd -like "api */commits/refs/tags/$tag --jq .sha") {
        if ($state.moved -and $state.uploads) { return ('b' * 40) }
        return $commit
    }
    if ($cmd -like 'api */releases/latest --jq .tag_name') { return $state.latest }
    if ($cmd -like 'api */releases?per_page=100 --paginate*') {
        if ($state.draft) { return '42' }
        return
    }
    if ($cmd -like 'api */releases --method POST --input -') {
        $state.draft = ($input | ConvertFrom-Json -AsHashtable)
        $state.draft.id = 42
        $state.draft.prerelease = $false
        $state.draft.assets = @()
        $state.draft.html_url = 'https://example.invalid/rehearsal'
        if (!$state.draft.draft -or !$state.draft.body.Contains($name)) { throw 'Expected a named package in a draft' }
    } elseif ($cmd -like "release upload $tag *") {
        if ($args -contains '--clobber') { throw 'Must not replace existing assets' }
        $file = Get-Item -LiteralPath $args[3]
        if ($state.interrupt -and $file.Name.EndsWith('.sha256')) { throw 'Simulated interrupted upload' }
        $state.uploads++
        $digest = 'sha256:' + (Get-Sha256 $file.FullName).ToLowerInvariant()
        if ($state.corrupt) { $digest = 'sha256:bad' }
        $state.draft.assets += @{name=$file.Name; size=$file.Length; digest=$digest; state='uploaded'}
        return
    } elseif ($cmd -like 'api */releases/42 --method PATCH -F draft=false -f make_latest=true') {
        $state.published++
        $state.draft.draft = $false
    } elseif ($cmd -notlike 'api */releases/42') { throw "Unexpected gh invocation $cmd" }
    $state.draft | ConvertTo-Json -Depth 5 -Compress
}

function New-TestReleaseState {
    @{ latest='v0.0.0.0'; draft=$null; moved=$false; interrupt=$false; corrupt=$false; uploads=0; published=0; calls=0 }
}
function Test-BlockedPublication([string]$Message) {
    try { & "$root/packaging/Publish-PortableRelease.ps1" @options }
    catch {
        if (!$_.Exception.Message.Contains($Message) -or $state.published -ne 0) { throw }
        return
    }
    throw "Expected release rejection: $Message"
}

try {
    Write-Utf8 $archive 'mock portable package'
    $hash = Get-Sha256 $archive
    Write-Utf8 "$archive.sha256" "$hash  $name"
    $options = @{ Tag=$tag; Commit=$commit; Directory=$temp; ExpectedHash=$hash }
    $state = New-TestReleaseState
    $options.Tag = 'v1.2.3-beta'
    Test-BlockedPublication 'Tag must match'
    $options.Tag = $tag
    $env:GITHUB_EVENT_NAME = 'workflow_dispatch'
    Test-BlockedPublication 'Only a version tag push'
    $env:GITHUB_EVENT_NAME = 'push'
    Write-Utf8 "$archive.sha256" "$hash  wrong.zip"
    Test-BlockedPublication 'checksum differs'
    Write-Utf8 "$archive.sha256" "$hash  $name"
    if ($state.calls -ne 0) { throw 'Invalid inputs must fail locally' }

    $state.latest = $tag
    Test-BlockedPublication 'replace or downgrade'
    $state.latest = 'v65535.0.0.0'
    Test-BlockedPublication 'replace or downgrade'
    if ($state.draft) { throw 'Duplicate or older versions must not create a draft' }
    $state = New-TestReleaseState
    $state.corrupt = $true
    Test-BlockedPublication 'asset verification failed'
    $state.draft.body = 'manually revised draft'
    Test-BlockedPublication 'unrelated draft'
    $state = New-TestReleaseState
    $state.moved = $true
    Test-BlockedPublication 'no longer points'
    $state = New-TestReleaseState
    $state.interrupt = $true
    Test-BlockedPublication 'interrupted upload'
    if (!$state.draft.draft -or $state.uploads -ne 1) { throw 'Expected one asset in an unpublished draft' }
    $state.interrupt = $false
    & "$root/packaging/Publish-PortableRelease.ps1" @options
    if ($state.uploads -ne 2 -or $state.published -ne 1 -or $state.draft.draft) { throw 'Retry did not publish exactly once' }
    Write-Host 'PASS: tag, event, checksum, duplicate, downgrade, corrupted upload, manual draft, moved tag and upload retry.'
} finally {
    $env:GITHUB_REPOSITORY = $oldRepo
    $env:GITHUB_EVENT_NAME = $oldEvent
    $env:GITHUB_REF = $oldRef
    [IO.File]::Delete($archive)
    [IO.File]::Delete("$archive.sha256")
    [IO.Directory]::Delete($temp)
}
