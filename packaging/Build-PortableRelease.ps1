# Run in Windows PowerShell 5.1 on a clean checkout. Omitting Tag is a build-only rehearsal.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$WorkDirectory,
    [string]$Tag,
    [string]$MediaArchive
)
. (Join-Path $PSScriptRoot 'PackageTools.ps1')
Assert-SupportedPlatform
$root = Split-Path $PSScriptRoot -Parent
$version = Get-RippleReleaseVersion $root
if ($PSBoundParameters.ContainsKey('Tag') -and $Tag -cne "v$version") {
    throw "Expected v$version from RuntimeMetadata.cs, got $Tag."
}
$name = Get-ReleaseArchiveName $version
$work = Assert-RegularPath $WorkDirectory
if (Test-Path -LiteralPath $work) { throw 'Use a new staging directory.' }
$media = Join-Path $work 'media'
$unpacked = Join-Path $work 'unpacked'
$zip = Join-Path $work "dist/$name"
$null = [IO.Directory]::CreateDirectory($media)

# This published archive supplies media only. Never run or copy its programs or scripts.
$seed = 'https://github.com/Efaroar/codex-dragon-ripple/releases/download/v34.16.0.12/CodexDragon-Ripple-34.16.0.12-Windows-x64-full.zip'
$seedHash = '4C306C7C3FA4616FF997F3409D10228C42B9054629CC1D4C7BBEB1E9C481A00C'
if (!$MediaArchive) {
    $MediaArchive = Join-Path $work 'seed.zip'
    curl.exe -q --fail --silent --show-error --location --proto '=https' --proto-redir '=https' --retry 3 --connect-timeout 20 --max-time 600 --output $MediaArchive $seed
    if ($LASTEXITCODE -ne 0) { throw 'Failed to download pinned media archive.' }
}
if ((Get-Sha256 $MediaArchive) -cne $seedHash) { throw 'Media archive SHA-256 mismatch.' }
$inventory = (Get-Content -LiteralPath "$root/media-manifest.json" -Encoding UTF8 -Raw | ConvertFrom-Json).files
if ($inventory.Count -ne 46 -or @($inventory.path -match '\.mp4$').Count -ne 6) { throw 'Unexpected media inventory.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($MediaArchive)
try {
    foreach ($file in $inventory) {
        if ($file.path -cnotmatch '^(assets|output)/.*\.(png|mp4|ttf|txt|xml)$') { throw "Invalid media path: $($file.path)" }
        $target = Join-SafePath $media $file.path
        $entries = @($archive.Entries | Where-Object { $_.FullName.Replace('\','/') -ceq $file.path })
        if ($entries.Count -ne 1 -or $entries[0].Length -ne $file.bytes) { throw "Missing or invalid media: $($file.path)" }
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], $target)
    }
} finally { $archive.Dispose() }

# Build.ps1 checks the pinned length and SHA-256 of every extracted asset before compilation.
& "$root/tests/Test-ReleaseDocs.ps1" | Out-Host
& "$root/Build.ps1" -MediaRoot $media -OutputDirectory ([IO.Path]::ChangeExtension($zip, $null)) | Out-Host
$hash = Get-Sha256 $zip
if ([IO.File]::ReadAllText("$zip.sha256").Trim() -cne "$hash  $name") { throw 'Invalid checksum file.' }
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $unpacked)
# Build.ps1 reflection-loads the originals. Inspect the extracted copies in a fresh AppDomain.
& "$PSHOME/powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$root/tests/Test-PublicPackage.ps1" -ReleaseRoot $unpacked | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Extracted package failed verification.' }
$manifest = Read-PackageManifest $unpacked
$files = @(Get-ChildItem -LiteralPath $unpacked -File -Recurse -Force)
if ($files.Count -ne ($manifest.files.Count + 1) -or
    ($manifest.files.path -match '(^|/)(\.git|logs?|backups?|profiles?|\.env|wallpaper-host-(config|session)\.json)(/|$)|\.(bak|log|dmp|db|lnk|pdb|zip)$')) {
    throw 'Unexpected local files in the release.'
}
$packagedMedia = @($manifest.files.path -cmatch '^(assets|output)/')
if (Compare-Object $inventory.path $packagedMedia -CaseSensitive) { throw 'Incorrect packaged media set.' }
foreach ($file in $inventory) {
    if ((Get-Sha256 (Join-Path $unpacked $file.path)) -cne $file.sha256) { throw "Packaged media differs: $($file.path)" }
}
foreach ($file in 'renderer.js','NOTICE.md','SOURCE-PROVENANCE.txt','FONT-LICENSE.txt','launcher.config.xml') {
    if ((Get-Sha256 "$root/$file") -cne (Get-Sha256 "$unpacked/$file")) { throw "Source differs: $file" }
}
foreach ($file in 'source/README.md','source/QUICK-START.txt','QUICK-START.txt') {
    $guide = [IO.File]::ReadAllText("$unpacked/$file")
    if (!$guide.Contains($name) -or !$guide.Contains("/releases/tag/v$version")) { throw "Stale guide: $file" }
}
$icon = "$root/build-inputs/astra-avatar.ico"
if ((Get-Sha256 $icon) -cne (Get-Sha256 "$unpacked/astra-avatar.ico")) { throw 'Astra icon differs.' }
# Each RT_ICON resource contains the corresponding ICO image, without its directory entry.
$ico = [IO.File]::ReadAllBytes($icon)
$count = [BitConverter]::ToUInt16($ico,4)
if (!$count) { throw 'Empty Astra icon.' }
$latin1 = [Text.Encoding]::GetEncoding(28591)
foreach ($file in 'Launch.exe','Start-Codex-Dragon.exe','WallpaperControls.exe','WallpaperHost.exe') {
    $exe = Join-Path $unpacked $file
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -cne $version) { throw "Version mismatch: $file" }
    $binary = $latin1.GetString([IO.File]::ReadAllBytes($exe))
    for ($i = 0; $i -lt $count; $i++) {
        $size = [BitConverter]::ToInt32($ico,14 + 16*$i)
        $offset = [BitConverter]::ToInt32($ico,18 + 16*$i)
        if ($size -lt 1 -or !$binary.Contains($latin1.GetString($ico,$offset,$size))) { throw "Astra image $i missing from $file" }
    }
}
Write-Host "PASS: $name, 46 assets including 6 MP4s, 4 executables with $count Astra images each, SHA-256 $hash"
[pscustomobject]@{ Name = $name; Hash = $hash; Version = $version }
