[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Version,
    [string]$DestinationDirectory=(Split-Path -Parent $PSScriptRoot)
)
. (Join-Path $PSScriptRoot 'PackageTools.ps1')
$archiveName=Get-ReleaseArchiveName -Version $Version
$destination=(Get-Item -LiteralPath $DestinationDirectory -ErrorAction Stop).FullName
$documents=[ordered]@{}
foreach ($name in 'README.md','QUICK-START.txt') {
    $template=[IO.File]::ReadAllText((Join-Path $PSScriptRoot "templates/$name.in"))
    if (-not $template.Contains('{{RELEASE_VERSION}}') -or -not $template.Contains('{{RELEASE_ZIP}}')) {
        throw "Missing release placeholder in $name.in"
    }
    $content=$template.Replace('{{RELEASE_VERSION}}',$Version).Replace('{{RELEASE_ZIP}}',$archiveName)
    if ($content -match '\{\{[A-Z_]+\}\}') { throw "Unknown placeholder in $name.in" }
    $documents[(Join-Path $destination $name)]=$content
}
foreach ($path in $documents.Keys) {
    if (-not [IO.File]::Exists($path) -or [IO.File]::ReadAllText($path) -cne $documents[$path]) {
        Write-Utf8 $path $documents[$path]
    }
}
