$ErrorActionPreference = "Stop"

# GPU light mode: set to $true when the GPU is overloaded while streaming.
# - MeanFlow 3 steps instead of 4 (about 25% less sampling work, slightly rougher voice)
# - Speaker reference capped at 12 s (cheaper attention on every step)
# - Decoder in bf16 (less VRAM; on GTX 10xx this is slower but uses less memory)
$GpuLightMode = $false

# 低VRAM環境でも合成ごとのCUDA再確保を避ける。毎回empty_cacheすると、通常4～5秒の
# デコードが数分まで伸び、Unity側の会話・LIVE画面が停止したように見えることがある。
$env:IRODORI_MAX_CONCURRENT_SYNTHESIS = "1"
$env:IRODORI_EMPTY_CACHE_INTERVAL = "10"
$env:IRODORI_SYNTHESIS_WAIT_TIMEOUT = "20"
# 音声デコーダーもCUDAへ置く。GTX 10xx（Pascal）はBF16をハードウェアで持たず、bf16にすると
# かえって遅くなるため FP32 にする（README の「codec は FP32」と同じ）。VRAM不足で落ちる場合だけ bf16 に戻す。
$env:IRODORI_MODEL_DEVICE = "cuda"
$env:IRODORI_CODEC_DEVICE = "cuda"
$env:IRODORI_CODEC_PRECISION = "fp32"
$env:IRODORI_MODEL_PRECISION = "fp32"

# Setup-IrodoriTTS.ps1 builds the MeanFlow (4-step) INT8 checkpoint, but the server
# default is the 40-step RF model (about 30x more sampling work per line).
# Use the MeanFlow checkpoint unless Server\.env chooses a checkpoint itself.
$envFile = Join-Path $PSScriptRoot "Server\.env"
$envChoosesCheckpoint = (Test-Path -LiteralPath $envFile) -and
    (Select-String -LiteralPath $envFile -Pattern '^\s*IRODORI_(HF_)?CHECKPOINT\s*=' -Quiet)
if (-not $envChoosesCheckpoint -and -not $env:IRODORI_CHECKPOINT) {
    $mfDir = Join-Path $PSScriptRoot "models\Irodori-TTS-v4.1-Small-MF"
    $mfCheckpoint = Join-Path $mfDir "int8-weight-only\model.safetensors"
    if (Test-Path -LiteralPath $mfCheckpoint) {
        $env:IRODORI_CHECKPOINT = $mfCheckpoint
    }
    else {
        $env:IRODORI_HF_CHECKPOINT = "Aratako/Irodori-TTS-v4.1-Small-MF"
    }
}

# Load the model and synthesize one line per voice before /health answers, so the
# first conversation line does not wait for model loading or cold voice references.
if ($GpuLightMode) {
    $env:IRODORI_DEFAULT_NUM_STEPS = "3"
    $env:IRODORI_DEFAULT_MAX_REF_SECONDS = "12"
    $env:IRODORI_CODEC_PRECISION = "bf16"
}

$env:IRODORI_PRELOAD = "true"
$env:IRODORI_WARMUP_VOICES = '["kuroe","ruru"]'

$serverDir = Join-Path $PSScriptRoot "Server"
$uv = Get-Command uv -ErrorAction SilentlyContinue
if (-not $uv) {
    $wingetUv = Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Links\uv.exe"
    if (Test-Path -LiteralPath $wingetUv) { $uv = Get-Item -LiteralPath $wingetUv }
}
if (-not $uv) {
    $uv = Get-ChildItem (Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Packages") -Recurse -Filter uv.exe -ErrorAction SilentlyContinue |
        Where-Object FullName -Like "*astral-sh.uv*" | Select-Object -First 1
}
if (-not $uv) { throw "uv was not found. Run: winget install --source winget --id astral-sh.uv -e" }
$uvPath = if ($uv.Source) { $uv.Source } else { $uv.FullName }

if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) {
    $ffmpeg = Get-ChildItem (Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Packages") -Recurse -Filter ffmpeg.exe -ErrorAction SilentlyContinue |
        Where-Object FullName -Like "*Gyan.FFmpeg*" | Select-Object -First 1
    if ($ffmpeg) { $env:PATH = $ffmpeg.DirectoryName + ";" + $env:PATH }
}

Push-Location $serverDir
try {
    & $uvPath run --no-sync python -m irodori_openai_tts --host 127.0.0.1 --port 8088
}
finally {
    Pop-Location
}
