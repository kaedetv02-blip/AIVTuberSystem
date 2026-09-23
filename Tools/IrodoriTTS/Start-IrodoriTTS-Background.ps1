$ErrorActionPreference = "Stop"

$healthUrl = "http://127.0.0.1:8088/health"
$runtimeDir = Join-Path $PSScriptRoot "runtime"
$pidFile = Join-Path $runtimeDir "irodori-tts.pid"
$stdoutLog = Join-Path $runtimeDir "irodori-tts.log"
$stderrLog = Join-Path $runtimeDir "irodori-tts-error.log"
$startScript = Join-Path $PSScriptRoot "Start-IrodoriTTS.ps1"

try {
    Invoke-RestMethod -Uri $healthUrl -TimeoutSec 2 | Out-Null
    Write-Host "Irodori-TTS はすでに起動しています。"
    exit 0
}
catch {
    # 起動していない場合だけ新しい常駐プロセスを作る。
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
Write-Host "Irodori-TTS をバックグラウンド起動しました (PID: $($process.Id))。"

$deadline = [DateTime]::UtcNow.AddMinutes(2)
do {
    if ($process.HasExited) {
        $errorTail = if (Test-Path -LiteralPath $stderrLog) { Get-Content -LiteralPath $stderrLog -Tail 30 } else { @() }
        throw "Irodori-TTS の起動に失敗しました。`n$($errorTail -join [Environment]::NewLine)"
    }
    try {
        Invoke-RestMethod -Uri $healthUrl -TimeoutSec 2 | Out-Null
        Write-Host "Irodori-TTS の準備が完了しました: $healthUrl"
        exit 0
    }
    catch {
        Start-Sleep -Milliseconds 500
    }
} while ([DateTime]::UtcNow -lt $deadline)

throw "Irodori-TTS の起動が2分以内に完了しませんでした。ログ: $stderrLog"
