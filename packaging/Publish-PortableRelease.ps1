#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Tag,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{40}$')][string]$Commit,
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][ValidatePattern('^[A-F0-9]{64}$')][string]$ExpectedHash
)
. (Join-Path $PSScriptRoot 'PackageTools.ps1')
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot -Parent
$version = Get-RippleReleaseVersion $root
if ($Tag -cne "v$version") { throw "Tag must match v$version." }
$repo = $env:GITHUB_REPOSITORY
if ($repo -cne 'Efaroar/codex-dragon-ripple' -or $env:GITHUB_EVENT_NAME -cne 'push' -or $env:GITHUB_REF -cne "refs/tags/$Tag") {
    throw 'Only a version tag push to the release repository may publish.'
}
$api = "repos/$repo"
$name = Get-ReleaseArchiveName $version
$zip = Join-Path $Directory $name
$ExpectedHash = $ExpectedHash.ToUpperInvariant()
if ((Get-Sha256 $zip) -cne $ExpectedHash -or [IO.File]::ReadAllText("$zip.sha256").Trim() -cne "$ExpectedHash  $name") {
    throw 'The transferred ZIP or its checksum differs from the verified build.'
}
$files = @($zip, "$zip.sha256")
$digests = @{}
foreach ($path in $files) { $digests[[IO.Path]::GetFileName($path)] = 'sha256:' + (Get-Sha256 $path).ToLowerInvariant() }

function Assert-ReleaseTarget {
    $actual = gh api "$api/commits/refs/tags/$Tag" --jq .sha
    if ($actual -cne $Commit) { throw 'The remote tag no longer points to the built commit.' }
    $latest = gh api "$api/releases/latest" --jq .tag_name
    if ($latest -cnotmatch '^v([0-9]+(?:\.[0-9]+){3})$' -or [version]$version -le [version]$Matches[1]) {
        throw "Refusing to replace or downgrade the latest release ($latest)."
    }
}

function Assert-ReleaseAssets($Release) {
    foreach ($path in $files) {
        $file = Get-Item -LiteralPath $path
        $assets = @($Release.assets | Where-Object name -CEQ $file.Name)
        if ($assets.Count -ne 1 -or $assets[0].state -cne 'uploaded' -or
            $assets[0].size -ne $file.Length -or $assets[0].digest -cne $digests[$file.Name]) {
            throw "GitHub asset verification failed: $($file.Name)"
        }
    }
}

Assert-ReleaseTarget
# Include unpublished drafts. Never replace a manual draft or an existing release.
$ids = @(gh api "$api/releases?per_page=100" --paginate --jq ".[] | select(.tag_name == `"$Tag`") | .id")
if ($ids.Count -gt 1) { throw 'Ambiguous release history.' }
$marker = "<!-- ripple-build $Commit $ExpectedHash -->"
if (!$ids.Count) {
    $log = [IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md'))
    $section = [regex]::Match($log, '(?ms)^## ' + [regex]::Escape($version) + '(?:\s+—[^\r\n]*)?\r?\n(.*?)(?=^## |\z)')
    $changes = $section.Groups[1].Value.Trim()
    $notes = @"
$changes

### 换电脑使用

在 Windows 10/11 x64 上准备好 .NET Framework 4.8 或更高版本和微软商店的官方 Codex。打开一次确认可用，保存工作后从托盘完整退出。

从 Assets 下载 **$name**，完整解压到新的可写目录，双击最外层的 **Launch.exe**。包内有 4 个程序、Astra 头像、全部 46 项素材（含 6 段视频）和源码。GitHub 自动生成的 Source code 压缩包只含源码。

可用同名 .sha256 文件核对下载。ZIP 的 SHA-256 为 ``$ExpectedHash``。

原项目由 [mytjxs](https://github.com/mytjxs/codex-startup-animation) 开发，社区 R16 由 [HanwenZhang-George](https://github.com/HanwenZhang-George/codex-startup-animation) 维护和打包。龙娘涟漪由 Efaroar 维护，属于非官方个性化版本。来源及许可说明见 NOTICE.md、SOURCE-PROVENANCE.txt 和 FONT-LICENSE.txt。

$marker
"@
    $payload = @{ tag_name = $Tag; target_commitish = $Commit; name = "龙娘涟漪 $version · 完整便携版"; draft = $true; body = $notes.Trim() }
    $draft = $payload | ConvertTo-Json -Compress | gh api "$api/releases" --method POST --input - | ConvertFrom-Json
} else {
    $draft = gh api "$api/releases/$($ids[0])" | ConvertFrom-Json
}
if (!$draft.draft -or $draft.prerelease -or $draft.tag_name -cne $Tag -or
    !$draft.body.Contains($marker) -or @($draft.assets | Where-Object { !$digests.ContainsKey($_.name) }).Count) {
    throw 'Existing release or unrelated draft. No assets were replaced.'
}
# A retry with the same verified artifact can fill missing files, never overwrite them.
foreach ($path in $files) {
    $fileName = [IO.Path]::GetFileName($path)
    if (!@($draft.assets | Where-Object name -CEQ $fileName).Count) {
        gh release upload $Tag $path --repo $repo
    }
}
$endpoint = "$api/releases/$($draft.id)"
$ready = gh api $endpoint | ConvertFrom-Json
if (!$ready.draft -or $ready.prerelease -or $ready.tag_name -cne $Tag -or $ready.assets.Count -ne 2 -or
    $ready.target_commitish -cne $draft.target_commitish -or $ready.body -cne $draft.body) { throw 'Draft changed during upload.' }
Assert-ReleaseAssets $ready
Assert-ReleaseTarget
$published = gh api $endpoint --method PATCH -F draft=false -f make_latest=true | ConvertFrom-Json
if ($published.draft -or $published.prerelease -or $published.tag_name -cne $Tag) { throw 'Unexpected published release.' }
Assert-ReleaseAssets $published
Write-Host "Published $($published.html_url)"
