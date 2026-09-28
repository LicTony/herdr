# find_herdr_versions.ps1
# Lists herdr.bat versions: the one beside this script first, then every other
# herdr.bat found under the search paths. Optionally updates outdated copies.
# Search paths: the first argument, else find_herdr_versions.conf, else the current directory.

param([string]$SearchPath)

$ErrorActionPreference = 'Stop'

$ScriptDir = $PSScriptRoot
$ConfFile = Join-Path $ScriptDir 'find_herdr_versions.conf'
$SourceFile = Join-Path $ScriptDir 'herdr.bat'
$Line = '=' * 79
$Separator = '-' * 79

function Get-HerdrVersion([string]$Path) {
    $match = Select-String -LiteralPath $Path -Pattern '^:: Version:\s*(\S+)' | Select-Object -First 1
    if ($match) { return $match.Matches[0].Groups[1].Value }
    return 'NOT_FOUND'
}

function Write-Row([string]$Version, [string]$Path) {
    Write-Host (' {0,-10} {1}' -f $Version, $Path)
}

function ConvertTo-Version([string]$Text) {
    $parsed = $null
    if ([version]::TryParse($Text, [ref]$parsed)) { return $parsed }
    return $null
}

# --- Resolve search paths ---
if ($SearchPath) {
    $searchPaths = @($SearchPath)
} elseif (Test-Path -LiteralPath $ConfFile) {
    $searchPaths = @(Get-Content -LiteralPath $ConfFile |
        ForEach-Object { $_.Trim() } |
        Where-Object { $_ -and -not $_.StartsWith('#') })
} else {
    $searchPaths = @('.')
}

Write-Host ''
Write-Host $Line
Write-Host ' VERSION    PATH'
Write-Host $Line

# --- Script directory ---
Write-Host ' Script directory:'
$sourceVersion = $null
if (Test-Path -LiteralPath $SourceFile) {
    $sourceText = Get-HerdrVersion $SourceFile
    $sourceVersion = ConvertTo-Version $sourceText
    Write-Row $sourceText $SourceFile
} else {
    Write-Row '[MISSING]' $SourceFile
}

# --- Other locations (script directory excluded, duplicates removed) ---
Write-Host $Separator
Write-Host ' Other locations:'
$scriptDirFull = [System.IO.Path]::GetFullPath($ScriptDir).TrimEnd('\')
$seen = @{}
$others = New-Object System.Collections.Generic.List[object]

foreach ($dir in $searchPaths) {
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) {
        Write-Row '[MISSING]' "Path does not exist: $dir"
        continue
    }
    $files = Get-ChildItem -LiteralPath $dir -Filter 'herdr.bat' -File -Recurse -ErrorAction SilentlyContinue
    foreach ($file in $files) {
        $key = $file.FullName.ToLowerInvariant()
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        if ($file.DirectoryName.TrimEnd('\') -ieq $scriptDirFull) { continue }

        $versionText = Get-HerdrVersion $file.FullName
        Write-Row $versionText $file.FullName
        $others.Add([pscustomobject]@{
            Path        = $file.FullName
            VersionText = $versionText
            Version     = ConvertTo-Version $versionText
        })
    }
}
if ($others.Count -eq 0) { Write-Host ' (none)' }

Write-Host $Line
Write-Host ''

# --- Offer to update outdated copies ---
if (-not $sourceVersion) {
    if ($others.Count -gt 0) { Write-Host ' Update skipped: no valid version in the script directory herdr.bat.' }
    exit 0
}

$outdated = @($others | Where-Object { $_.Version -and $_.Version -lt $sourceVersion })
$skipped = @($others | Where-Object { -not $_.Version -or $_.Version -gt $sourceVersion })

foreach ($item in $skipped) {
    $reason = if ($item.Version) { 'newer than source' } else { 'unknown version' }
    Write-Host (' Skipped ({0}): {1}' -f $reason, $item.Path)
}

if ($outdated.Count -eq 0) {
    Write-Host " All herdr.bat copies are up to date ($sourceVersion)."
    exit 0
}

$answer = Read-Host (' Update {0} outdated herdr.bat file(s) to version {1}? [y/N]' -f $outdated.Count, $sourceVersion)
if ($answer -notmatch '^(y|yes|s|si)$') {
    Write-Host ' No files were changed.'
    exit 0
}

$failed = 0
foreach ($item in $outdated) {
    try {
        Copy-Item -LiteralPath $SourceFile -Destination $item.Path -Force
        Write-Host (' Updated {0} -> {1}: {2}' -f $item.VersionText, $sourceVersion, $item.Path)
    } catch {
        $failed++
        Write-Host (' FAILED: {0} ({1})' -f $item.Path, $_.Exception.Message)
    }
}
if ($failed -gt 0) { exit 1 }
exit 0
