param(
    [ValidateRange(1, 65535)]
    [int]$Port = 8081
)

$ErrorActionPreference = 'Stop'
$nodeCommand = Get-Command node.exe -ErrorAction Stop
$serverScript = Join-Path $PSScriptRoot 'serve-tiktok-overlay.js'

if (-not (Test-Path -LiteralPath $serverScript)) {
    throw "Overlay server script was not found: $serverScript"
}

Write-Host "Starting TikTok overlay server at http://127.0.0.1:$Port/"
& $nodeCommand.Source $serverScript --port $Port
