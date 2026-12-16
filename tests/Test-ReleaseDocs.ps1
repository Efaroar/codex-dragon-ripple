[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$syncScript = Join-Path $root 'packaging/Sync-ReleaseDocs.ps1'
. (Join-Path $root 'packaging/PackageTools.ps1')

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Get-OutputState([string]$Directory) {
    foreach ($file in (Get-ChildItem -LiteralPath $Directory -File -Force | Sort-Object Name)) {
        '{0} {1} {2}' -f $file.Name, (Get-FileHash -LiteralPath $file.FullName).Hash, $file.LastWriteTimeUtc.Ticks
    }
}

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('ripple-docs-' + [Guid]::NewGuid().ToString('N'))
$readmePath = Join-Path $fixture 'README.md'
$quickStartPath = Join-Path $fixture 'QUICK-START.txt'
$null = New-Item -ItemType Directory -Path $fixture
try {
    foreach ($version in '7.20.4.0', '34.16.0.12') {
        & $syncScript -Version $version -DestinationDirectory $fixture | Out-Null
        $name = "CodexDragon-Ripple-$version-Windows-x64-full.zip"
        Assert-True ((Get-ReleaseArchiveName -Version $version) -ceq $name) 'Archive naming differs from the published convention'
        $readme = [IO.File]::ReadAllText($readmePath)
        $quickStart = [IO.File]::ReadAllText($quickStartPath)
        Assert-True ($readme.Contains("**$version**") -and $readme.Contains($name)) 'README version or download name mismatch'
        Assert-True (($quickStart -split '\r?\n', 2)[0].Contains("Codex $version ")) 'Quick start heading mismatch'
        Assert-True ($quickStart -cmatch ('(?m)^[ \t]*' + [regex]::Escape($name) + '[ \t]*\r?$')) 'Quick start download name mismatch'
        Assert-True ($quickStart.Contains("Get-FileHash -Algorithm SHA256 -LiteralPath '.\$name'")) 'Quick start checksum command mismatch'
        foreach ($document in $readme, $quickStart) {
            Assert-True ($document.Contains("https://github.com/Efaroar/codex-dragon-ripple/releases/tag/v$version")) 'Release link does not match the package version'
            Assert-True ($document -notmatch '\{\{[^}\r\n]+\}\}') 'Unexpanded template token'
            $names = [regex]::Matches($document, 'CodexDragon-Ripple-[0-9.]+-Windows-x64-full\.zip')
            foreach ($match in $names) { Assert-True ($match.Value -ceq $name) 'Stale archive name in generated text' }
            Assert-True ($document.Contains('Astra') -and $document.Contains('https://github.com/mytjxs/codex-startup-animation')) 'Avatar or upstream attribution missing'
            Assert-True ($document -match '\b46\s' -and $document -match '\b6\s') 'Media inventory missing'
        }
    }

    # A distinctive timestamp catches redundant rewrites even on coarse filesystems.
    $stamp = [DateTime]::new(2001, 1, 1, 0, 0, 0, [DateTimeKind]::Utc)
    foreach ($path in $readmePath, $quickStartPath) { [IO.File]::SetLastWriteTimeUtc($path, $stamp) }
    $before = @(Get-OutputState $fixture)
    & $syncScript -Version $version -DestinationDirectory $fixture | Out-Null
    Assert-True (-not (Compare-Object $before @(Get-OutputState $fixture))) 'No-op regeneration rewrote output'

    foreach ($bad in '34.16.12', '034.16.0.12', '34.16.0.12-extra') {
        $rejected = $false
        try { & $syncScript -Version $bad -DestinationDirectory $fixture | Out-Null }
        catch { $rejected = $true }
        Assert-True $rejected "Accepted malformed version $bad"
        Assert-True (-not (Compare-Object $before @(Get-OutputState $fixture))) 'Invalid input modified the output'
    }
    Write-Output 'PASS: release document generation, version changes, no-op regeneration and invalid input.'
} finally {
    foreach ($path in $readmePath, $quickStartPath) { [IO.File]::Delete($path) }
    [IO.Directory]::Delete($fixture)
}
