<#
.SYNOPSIS
    Offline, read-only validator for a public Ultimate AI release (dist) layout.

.DESCRIPTION
    Validates that an explicit build directory contains the expected public dist
    file set, that relative script/stylesheet references in ui/index.html stay
    within the ui directory without symlink/reparse traversal, and that no
    model weights, real local configs, secrets files, or log files are present
    (checked by filename only, without reading their contents).

    Never executes package files and performs no network access.

.PARAMETER DistPath
    Path to the release/dist directory to validate.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$DistPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$errors = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

function Add-Error {
    param([string]$Message)
    $errors.Add($Message)
    Write-Output "[FAIL] $Message"
}

function Add-Warning {
    param([string]$Message)
    $warnings.Add($Message)
    Write-Output "[WARN] $Message"
}

function Test-IsReparsePoint {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) {
        return $false
    }
    $item = Get-Item -LiteralPath $Path -Force
    return [bool]($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint)
}

function Test-PathWithinRoot {
    param(
        [string]$CandidatePath,
        [string]$RootPath
    )
    $fullCandidate = [System.IO.Path]::GetFullPath($CandidatePath)
    $fullRoot = [System.IO.Path]::GetFullPath($RootPath)
    if (-not $fullRoot.EndsWith([System.IO.Path]::DirectorySeparatorChar.ToString())) {
        $fullRoot += [System.IO.Path]::DirectorySeparatorChar
    }
    return $fullCandidate.StartsWith($fullRoot, [System.StringComparison]::OrdinalIgnoreCase)
}

function Test-HasReparseAncestor {
    param(
        [string]$CandidatePath,
        [string]$RootPath
    )
    $fullRoot = [System.IO.Path]::GetFullPath($RootPath).TrimEnd('\', '/')
    $current = [System.IO.Path]::GetFullPath($CandidatePath)

    while ($true) {
        if (Test-Path -LiteralPath $current) {
            if (Test-IsReparsePoint -Path $current) {
                return $true
            }
        }
        if ($current.TrimEnd('\', '/').Equals($fullRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
            break
        }
        $parent = [System.IO.Path]::GetDirectoryName($current)
        if ([string]::IsNullOrEmpty($parent) -or $parent.Equals($current, [System.StringComparison]::OrdinalIgnoreCase)) {
            break
        }
        $current = $parent
    }
    return $false
}

function Get-RelativePathSafe {
    param(
        [string]$RootPath,
        [string]$TargetPath
    )
    $fullRoot = [System.IO.Path]::GetFullPath($RootPath).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    $fullTarget = [System.IO.Path]::GetFullPath($TargetPath)
    if ($fullTarget.StartsWith($fullRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        return $fullTarget.Substring($fullRoot.Length)
    }
    return $fullTarget
}

# 1. Validate explicit dist directory
if ([string]::IsNullOrWhiteSpace($DistPath)) {
    Add-Error 'DistPath must not be empty.'
    exit 1
}

try {
    $distRoot = [System.IO.Path]::GetFullPath($DistPath)
} catch {
    Add-Error "Invalid DistPath: $DistPath"
    exit 1
}

if (-not (Test-Path -LiteralPath $distRoot -PathType Container)) {
    Add-Error "Dist directory does not exist or is not a directory: $distRoot"
    exit 1
}

if (Test-IsReparsePoint -Path $distRoot) {
    Add-Error "Dist directory must not be a symlink or reparse point: $distRoot"
    exit 1
}

Write-Output "Validating release layout: $distRoot"

# 2. Validate required public dist file set
$requiredFiles = @(
    'Ultimate AI.exe',
    'Microsoft.Web.WebView2.Core.dll',
    'Microsoft.Web.WebView2.WinForms.dll',
    'WebView2Loader.dll',
    'Backup.ps1',
    'ImageStudio.Big.ps1',
    'backup.config.example.json',
    'wan.py',
    'wan.json',
    'ui/index.html'
)

foreach ($rel in $requiredFiles) {
    $candidate = Join-Path $distRoot ($rel -replace '/', [System.IO.Path]::DirectorySeparatorChar)
    if (-not (Test-PathWithinRoot -CandidatePath $candidate -RootPath $distRoot)) {
        Add-Error "Required file path escapes dist root: $rel"
        continue
    }
    if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
        Add-Error "Missing required file: $rel"
        continue
    }
    if (Test-HasReparseAncestor -CandidatePath $candidate -RootPath $distRoot) {
        Add-Error "Required file traverses a symlink or reparse point: $rel"
        continue
    }
}

# 3. Reject forbidden files by filename only (never read contents)
$allowedConfigFiles = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
[void]$allowedConfigFiles.Add('backup.config.example.json')
[void]$allowedConfigFiles.Add('wan.json')

$modelExtensions = @(
    '.safetensors', '.ckpt', '.pt', '.pth', '.bin', '.onnx',
    '.gguf', '.ggml', '.pb', '.h5', '.hdf5', '.pkl', '.pickle',
    '.tflite', '.mlmodel'
)

$secretExtensions = @(
    '.pem', '.key', '.pfx', '.p12', '.jks', '.keystore', '.kdbx'
)

$logExtensions = @(
    '.log', '.etl', '.evtx'
)

$entries = Get-ChildItem -LiteralPath $distRoot -Recurse -Force -ErrorAction Stop
foreach ($entry in $entries) {
    $relPath = Get-RelativePathSafe -RootPath $distRoot -TargetPath $entry.FullName
    if ($entry.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
        Add-Error "Forbidden symlink or reparse point in dist: $relPath"
        continue
    }
    if ($entry.PSIsContainer) {
        continue
    }

    $name = $entry.Name
    $nameLower = $name.ToLowerInvariant()
    $ext = $entry.Extension.ToLowerInvariant()

    if ($allowedConfigFiles.Contains($nameLower)) {
        continue
    }

    # Model weights
    if ($modelExtensions -contains $ext) {
        Add-Error "Forbidden model weight file in dist: $relPath"
        continue
    }

    # Log files
    if (($logExtensions -contains $ext) -or ($nameLower -like '*.log.*')) {
        Add-Error "Forbidden log file in dist: $relPath"
        continue
    }

    # Secrets files
    if (($secretExtensions -contains $ext) -or
        ($nameLower -eq '.env') -or
        (($nameLower -like '.env.*') -and ($nameLower -notmatch '\.(example|sample|template)$')) -or
        ($nameLower -match '^(id_rsa|id_ed25519|id_ecdsa|id_dsa)($|\.)') -or
        ($nameLower -match '(^|[._-])(secret|secrets|credential|credentials)([._-]|$)') -or
        ($nameLower -eq 'token.json') -or
        ($ext -eq '.token')) {
        Add-Error "Forbidden secrets file in dist: $relPath"
        continue
    }

    # Real local configs
    if (($nameLower -eq 'backup.config.json') -or
        ($nameLower -like '*.local.json') -or
        ($nameLower -like '*.local.config') -or
        ($nameLower -eq 'config.json') -or
        (($nameLower -like 'appsettings*.json') -and ($nameLower -notmatch '\.(example|sample|template)\.json$'))) {
        Add-Error "Forbidden local config file in dist: $relPath"
        continue
    }
}

# 4. Validate relative script src and stylesheet link href references in ui/index.html
$uiRoot = Join-Path $distRoot 'ui'
$indexPath = Join-Path $uiRoot 'index.html'

if ((Test-Path -LiteralPath $indexPath -PathType Leaf) -and
    -not (Test-HasReparseAncestor -CandidatePath $indexPath -RootPath $distRoot)) {
    $html = Get-Content -LiteralPath $indexPath -Raw -Encoding UTF8
    $references = New-Object System.Collections.Generic.List[object]

    $scriptPattern = '<script\b[^>]*\bsrc\s*=\s*(?:"([^"]*)"|''([^'']*)''|([^\s>]+))'
    foreach ($m in [System.Text.RegularExpressions.Regex]::Matches($html, $scriptPattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)) {
        $val = if ($m.Groups[1].Success) { $m.Groups[1].Value } elseif ($m.Groups[2].Success) { $m.Groups[2].Value } else { $m.Groups[3].Value }
        $references.Add([PSCustomObject]@{ Kind = 'script src'; Raw = $val })
    }

    $linkPattern = '<link\b[^>]*>'
    foreach ($lm in [System.Text.RegularExpressions.Regex]::Matches($html, $linkPattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)) {
        $tag = $lm.Value
        $relMatch = [System.Text.RegularExpressions.Regex]::Match($tag, '\brel\s*=\s*(?:"([^"]*)"|''([^'']*)''|([^\s>]+))', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if (-not $relMatch.Success) { continue }
        $relVal = if ($relMatch.Groups[1].Success) { $relMatch.Groups[1].Value } elseif ($relMatch.Groups[2].Success) { $relMatch.Groups[2].Value } else { $relMatch.Groups[3].Value }
        if ($relVal -notmatch '(?i)(^|\s)stylesheet(\s|$)') { continue }

        $hrefMatch = [System.Text.RegularExpressions.Regex]::Match($tag, '\bhref\s*=\s*(?:"([^"]*)"|''([^'']*)''|([^\s>]+))', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if (-not $hrefMatch.Success) { continue }
        $hrefVal = if ($hrefMatch.Groups[1].Success) { $hrefMatch.Groups[1].Value } elseif ($hrefMatch.Groups[2].Success) { $hrefMatch.Groups[2].Value } else { $hrefMatch.Groups[3].Value }
        $references.Add([PSCustomObject]@{ Kind = 'stylesheet href'; Raw = $hrefVal })
    }

    foreach ($ref in $references) {
        $raw = $ref.Raw.Trim()
        if ([string]::IsNullOrEmpty($raw)) {
            Add-Warning "Empty $($ref.Kind) reference in ui/index.html"
            continue
        }

        # Reject Windows drive-letter paths before checking URL schemes
        if ($raw -match '^[a-zA-Z]:[\\/]') {
            Add-Error "Unsafe absolute path in $($ref.Kind): $raw"
            continue
        }

        # Skip external and embedded URLs (http:, https:, //, data:, blob:, etc.)
        if ($raw -match '^(?://|[a-zA-Z][a-zA-Z0-9+.-]*:)') {
            Write-Output "[SKIP] External or embedded $($ref.Kind): $raw"
            continue
        }

        # Strip hash fragment and query string separately
        $withoutHash = ($raw -split '#', 2)[0]
        $pathPart = ($withoutHash -split '\?', 2)[0]

        if ([string]::IsNullOrEmpty($pathPart)) {
            continue
        }

        try {
            $decodedPath = [System.Uri]::UnescapeDataString($pathPart)
        } catch {
            Add-Error "Invalid URL encoding in $($ref.Kind): $raw"
            continue
        }

        # Reject absolute paths or UNC paths
        if ($decodedPath.StartsWith('/') -or $decodedPath.StartsWith('\')) {
            Add-Error "Unsafe rooted path in $($ref.Kind): $raw"
            continue
        }

        $localRel = $decodedPath -replace '/', [System.IO.Path]::DirectorySeparatorChar
        $resolved = Join-Path $uiRoot $localRel

        try {
            $fullResolved = [System.IO.Path]::GetFullPath($resolved)
        } catch {
            Add-Error "Invalid path in $($ref.Kind): $raw"
            continue
        }

        if (-not (Test-PathWithinRoot -CandidatePath $fullResolved -RootPath $uiRoot)) {
            Add-Error "Path escape in $($ref.Kind) (leaves ui/): $raw"
            continue
        }

        if (Test-HasReparseAncestor -CandidatePath $fullResolved -RootPath $distRoot) {
            Add-Error "Symlink or reparse traversal in $($ref.Kind): $raw"
            continue
        }

        if (-not (Test-Path -LiteralPath $fullResolved -PathType Leaf)) {
            Add-Error "Missing referenced file for $($ref.Kind): $raw"
            continue
        }
    }
}

Write-Output "Summary: $($errors.Count) error(s), $($warnings.Count) warning(s)."
if ($errors.Count -gt 0) {
    exit 1
}
exit 0
