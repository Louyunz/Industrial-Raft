<#
.SYNOPSIS
    Scans a directory tree for text/source files with more than N lines (default: 800).

.DESCRIPTION
    Recursively traverses the target directory with directory pruning (skipping VCS,
    build outputs, Unity generated folders, and binary assets), counts lines via
    streaming I/O, and lists matching files sorted by line count descending.

.EXAMPLE
    .\scripts\scan-large-files.ps1
    Scans the repository root for files with > 800 lines.

.EXAMPLE
    .\scripts\scan-large-files.ps1 -MinLines 500 -Extensions @('.cs', '.ps1')
    Scans only .cs and .ps1 files with > 500 lines.

.EXAMPLE
    .\scripts\scan-large-files.ps1 -ExcludeExtensions @()
    Includes 3D mesh/material text assets (.obj, .mtl) in the scan.

.EXAMPLE
    .\scripts\scan-large-files.ps1 -FailOnMatch
    Exits with code 1 if any file exceeds the line threshold (useful in CI).
#>
[CmdletBinding()]
param(
    [string]$RootPath = (Split-Path -Parent $PSScriptRoot),

    [ValidateRange(0, 10000000)]
    [int]$MinLines = 800,

    [string[]]$Extensions = @(),

    [string[]]$ExcludeExtensions = @('.obj', '.mtl'),

    [string[]]$ExcludeDirs = @(
        '.git', '.vs', '.vscode', '.idea',
        'bin', 'obj', 'build', 'builds', 'dist', 'out',
        'libs', 'node_modules', '__pycache__',
        'Library', 'Temp', 'Logs', 'UserSettings',
        'MemoryCaptures', 'Recordings'
    ),

    [double]$MaxFileSizeMB = 10,

    [switch]$FailOnMatch
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $RootPath -PathType Container)) {
    throw "Root directory not found: $RootPath"
}

$resolvedRoot = (Resolve-Path -LiteralPath $RootPath).Path.TrimEnd('\', '/')
$maxFileBytes = [long]($MaxFileSizeMB * 1MB)

# Case-insensitive lookup sets
$excludeDirSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
foreach ($dir in $ExcludeDirs) {
    if (-not [string]::IsNullOrWhiteSpace($dir)) {
        [void]$excludeDirSet.Add($dir)
    }
}

$extFilterSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
foreach ($ext in $Extensions) {
    if (-not [string]::IsNullOrWhiteSpace($ext)) {
        $normalized = if ($ext.StartsWith('.')) { $ext } else { ".$ext" }
        [void]$extFilterSet.Add($normalized)
    }
}

$excludeExtSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
foreach ($ext in $ExcludeExtensions) {
    if (-not [string]::IsNullOrWhiteSpace($ext)) {
        $normalized = if ($ext.StartsWith('.')) { $ext } else { ".$ext" }
        [void]$excludeExtSet.Add($normalized)
    }
}

$binaryExtSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
@(
    '.dll', '.exe', '.pdb', '.mdb', '.nupkg', '.snupkg', '.so', '.dylib', '.lib', '.a',
    '.png', '.jpg', '.jpeg', '.gif', '.bmp', '.ico', '.tif', '.tiff', '.webp', '.psd', '.tga', '.dds',
    '.wav', '.mp3', '.ogg', '.flac', '.aac', '.m4a', '.mp4', '.avi', '.mov', '.mkv', '.webm',
    '.blend', '.blend1', '.fbx', '.glb', '.gltf', '.asset', '.unitypackage',
    '.zip', '.7z', '.rar', '.tar', '.gz', '.bz2', '.xz', '.pdf', '.doc', '.docx', '.xls', '.xlsx',
    '.ttf', '.otf', '.woff', '.woff2', '.pyc', '.pyo', '.class', '.jar', '.db', '.sqlite', '.suo', '.bin'
) | ForEach-Object { [void]$binaryExtSet.Add($_) }

function Test-IsBinaryFile {
    param([string]$FilePath)

    $stream = $null
    try {
        $stream = [System.IO.File]::OpenRead($FilePath)
        $buffer = New-Object byte[] 8192
        $bytesRead = $stream.Read($buffer, 0, $buffer.Length)
        for ($i = 0; $i -lt $bytesRead; $i++) {
            if ($buffer[$i] -eq 0) {
                return $true
            }
        }
        return $false
    }
    finally {
        if ($null -ne $stream) {
            $stream.Dispose()
        }
    }
}

function Get-FileLineCount {
    param([string]$FilePath)

    $count = 0
    $reader = $null
    try {
        $reader = New-Object System.IO.StreamReader($FilePath)
        while ($null -ne $reader.ReadLine()) {
            $count++
        }
        return $count
    }
    finally {
        if ($null -ne $reader) {
            $reader.Dispose()
        }
    }
}

$results = New-Object System.Collections.Generic.List[object]
$dirQueue = New-Object 'System.Collections.Generic.Queue[string]'
$dirQueue.Enqueue($resolvedRoot)

$scannedFiles = 0
$skippedFiles = 0
$skippedDirs = 0

while ($dirQueue.Count -gt 0) {
    $currentDir = $dirQueue.Dequeue()

    try {
        foreach ($subDir in [System.IO.Directory]::EnumerateDirectories($currentDir)) {
            $dirName = [System.IO.Path]::GetFileName($subDir)
            if ($excludeDirSet.Contains($dirName)) {
                $skippedDirs++
                continue
            }
            $dirQueue.Enqueue($subDir)
        }
    }
    catch {
        Write-Warning "Failed to enumerate directories in '$currentDir': $($_.Exception.Message)"
        continue
    }

    try {
        foreach ($filePath in [System.IO.Directory]::EnumerateFiles($currentDir)) {
            $ext = [System.IO.Path]::GetExtension($filePath)

            if ($extFilterSet.Count -gt 0) {
                if (-not $extFilterSet.Contains($ext)) {
                    $skippedFiles++
                    continue
                }
            }
            elseif ($binaryExtSet.Contains($ext) -or $excludeExtSet.Contains($ext)) {
                $skippedFiles++
                continue
            }

            try {
                $info = New-Object System.IO.FileInfo($filePath)
                if ($info.Length -eq 0 -or $info.Length -gt $maxFileBytes) {
                    $skippedFiles++
                    continue
                }

                if (Test-IsBinaryFile -FilePath $filePath) {
                    $skippedFiles++
                    continue
                }

                $scannedFiles++
                $lineCount = Get-FileLineCount -FilePath $filePath
                if ($lineCount -gt $MinLines) {
                    $relativePath = $filePath.Substring($resolvedRoot.Length).TrimStart('\', '/')
                    $results.Add([PSCustomObject]@{
                        Lines        = $lineCount
                        SizeKB       = [Math]::Round($info.Length / 1KB, 1)
                        Extension    = if ($ext) { $ext } else { '(none)' }
                        RelativePath = $relativePath
                        FullPath     = $filePath
                    })
                }
            }
            catch {
                $skippedFiles++
                Write-Warning "Failed to read '$filePath': $($_.Exception.Message)"
            }
        }
    }
    catch {
        Write-Warning "Failed to enumerate files in '$currentDir': $($_.Exception.Message)"
    }
}

$sorted = $results | Sort-Object -Property Lines -Descending

Write-Host "Root       : $resolvedRoot"
Write-Host "Threshold  : > $MinLines lines"
Write-Host "Scanned    : $scannedFiles text files (skipped $skippedFiles files, $skippedDirs excluded dirs)"
Write-Host "Matched    : $($results.Count) file(s)"
Write-Host ""

if ($results.Count -gt 0) {
    $sorted | Format-Table -Property Lines, SizeKB, Extension, RelativePath -AutoSize
}
else {
    Write-Host "No files with more than $MinLines lines were found."
}

if ($FailOnMatch -and $results.Count -gt 0) {
    exit 1
}
