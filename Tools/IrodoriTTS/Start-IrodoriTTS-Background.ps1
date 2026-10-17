$ErrorActionPreference = "Stop"

$healthUrl = "http://127.0.0.1:8088/health"
$runtimeDir = Join-Path $PSScriptRoot "runtime"
$pidFile = Join-Path $runtimeDir "irodori-tts.pid"
$stdoutLog = Join-Path $runtimeDir "irodori-tts.log"
$stderrLog = Join-Path $runtimeDir "irodori-tts-error.log"
$startScript = Join-Path $PSScriptRoot "Start-IrodoriTTS.ps1"

try {
    Invoke-RestMethod -Uri $healthUrl -TimeoutSec 2 | Out-Null
    Write-Host "Irodori-TTS is already running."
    exit 0
}
catch {
    # Create a resident process only when the server is not already running.
}

# A server that is still loading the model (or busy synthesizing) may not answer
# /health yet. Starting a second one would load the model again and fight over the GPU.
if (Test-Path -LiteralPath $pidFile) {
    $existingPid = (Get-Content -LiteralPath $pidFile -ErrorAction SilentlyContinue | Select-Object -First 1)
    if ($existingPid -and (Get-Process -Id ([int]$existingPid) -ErrorAction SilentlyContinue)) {
        Write-Host "Irodori-TTS is already starting (PID: $existingPid)."
        exit 0
    }
}

New-Item -ItemType Directory -Path $runtimeDir -Force | Out-Null
$powershellPath = (Get-Process -Id $PID).Path
$process = Start-Process -FilePath $powershellPath `
    -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $startScript) `
    -WorkingDirectory $PSScriptRoot `
    -WindowStyle Hidden `
    -RedirectStandardOutput $stdoutLog `
    -RedirectStandardError $stderrLog `
    -PassThru

Set-Content -LiteralPath $pidFile -Value $process.Id -Encoding ascii
Write-Host "Started Irodori-TTS in the background (PID: $($process.Id))."

# Model preload + voice warmup happen before /health answers.
$deadline = [DateTime]::UtcNow.AddMinutes(5)
do {
    if ($process.HasExited) {
        $errorTail = if (Test-Path -LiteralPath $stderrLog) { Get-Content -LiteralPath $stderrLog -Tail 30 } else { @() }
        throw "Irodori-TTS failed to start.`n$($errorTail -join [Environment]::NewLine)"
    }
    try {
        Invoke-RestMethod -Uri $healthUrl -TimeoutSec 2 | Out-Null
        Write-Host "Irodori-TTS is ready: $healthUrl"
        exit 0
    }
    catch {
        Start-Sleep -Milliseconds 500
    }
} while ([DateTime]::UtcNow -lt $deadline)

throw "Irodori-TTS did not become ready within five minutes. Log: $stderrLog"
