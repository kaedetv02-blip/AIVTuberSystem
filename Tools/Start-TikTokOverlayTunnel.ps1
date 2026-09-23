param(
    [ValidateRange(1, 65535)]
    [int]$Port = 8081
)

$ErrorActionPreference = 'Stop'
$nodeCommand = Get-Command node.exe -ErrorAction Stop
$serverScript = Join-Path $PSScriptRoot 'serve-tiktok-overlay.js'
$cloudflaredPath = Join-Path $PSScriptRoot 'cloudflared.exe'

if (-not (Test-Path -LiteralPath $serverScript)) {
    throw "Overlay server script was not found: $serverScript"
}

if (-not (Test-Path -LiteralPath $cloudflaredPath)) {
    throw "cloudflared.exe was not found: $cloudflaredPath"
}

$startedOverlayServer = $false
$existingListener = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue

if (-not $existingListener) {
    Write-Host "Starting local overlay server at http://127.0.0.1:$Port/..."
    $serverProcess = Start-Process -FilePath $nodeCommand.Source `
        -ArgumentList @($serverScript, '--port', $Port) `
        -WindowStyle Hidden `
        -PassThru
    $startedOverlayServer = $true

    Start-Sleep -Milliseconds 600
    $health = Invoke-WebRequest -UseBasicParsing "http://127.0.0.1:$Port/healthz" -TimeoutSec 5
    if ($health.StatusCode -ne 200) {
        throw "The local overlay server did not pass its health check."
    }
}

try {
    Write-Host ""
    Write-Host "========================================================================"
    Write-Host "TikTok LIVE Studio Overlay URL Guide"
    Write-Host "========================================================================"
    Write-Host "Option 1 (Recommended - Local URL for TikTok LIVE Studio):"
    Write-Host "  -> http://127.0.0.1:$Port/"
    Write-Host "  -> http://192.168.1.14:$Port/"
    Write-Host ""
    Write-Host "Option 2 (Public Cloudflare Tunnel URL):"
    Write-Host "  -> Copy the https://*.trycloudflare.com URL shown below"
    Write-Host "  (Wait 15-30 seconds for DNS propagation after the URL appears)"
    Write-Host "========================================================================"
    Write-Host "Keep this window open while streaming."
    Write-Host ""
    & $cloudflaredPath --no-autoupdate tunnel --url "http://127.0.0.1:$Port"
}
finally {
    if ($startedOverlayServer -and $null -ne $serverProcess -and -not $serverProcess.HasExited) {
        Stop-Process -Id $serverProcess.Id -Force
    }
}
