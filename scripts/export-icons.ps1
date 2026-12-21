param(
    [string[]]$Item = @(),
    [switch]$Only3D,
    [switch]$OnlySvg,
    [switch]$Force,
    [int]$Size = 0,
    [ValidateSet('', 'cycles', 'eevee')]
    [string]$Engine = '',
    [int]$Samples = 0,
    [string]$BlenderPath = '',
    [string]$BrowserPath = '',
    [switch]$ContactSheet
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$exporter = Join-Path $PSScriptRoot 'icons\export_icons.py'

if (-not (Test-Path -LiteralPath $exporter)) {
    throw "Icon exporter script not found: $exporter"
}

$python = Get-Command python -ErrorAction SilentlyContinue
if (-not $python) {
    throw "Python 3 not found in PATH."
}

$pyArgs = @($exporter)
foreach ($it in $Item) {
    if (-not [string]::IsNullOrWhiteSpace($it)) {
        $pyArgs += @('--item', $it)
    }
}
if ($Only3D) { $pyArgs += '--only-3d' }
if ($OnlySvg) { $pyArgs += '--only-svg' }
if ($Force) { $pyArgs += '--force' }
if ($Size -gt 0) { $pyArgs += @('--size', "$Size") }
if (-not [string]::IsNullOrWhiteSpace($Engine)) { $pyArgs += @('--engine', $Engine) }
if ($Samples -gt 0) { $pyArgs += @('--samples', "$Samples") }
if (-not [string]::IsNullOrWhiteSpace($BlenderPath)) { $pyArgs += @('--blender', $BlenderPath) }
if (-not [string]::IsNullOrWhiteSpace($BrowserPath)) { $pyArgs += @('--browser', $BrowserPath) }
if ($ContactSheet) { $pyArgs += '--contact-sheet' }

& $python.Source @pyArgs
if ($LASTEXITCODE -ne 0) {
    throw "Icon export failed with exit code $LASTEXITCODE"
}
