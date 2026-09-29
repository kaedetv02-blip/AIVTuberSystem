$ErrorActionPreference = "Stop"

# 低VRAM環境でも合成ごとのCUDA再確保を避ける。毎回empty_cacheすると、通常4～5秒の
# デコードが数分まで伸び、Unity側の会話・LIVE画面が停止したように見えることがある。
$env:IRODORI_MAX_CONCURRENT_SYNTHESIS = "1"
$env:IRODORI_EMPTY_CACHE_INTERVAL = "10"
$env:IRODORI_SYNTHESIS_WAIT_TIMEOUT = "20"
# 会話生成を再生時間以内に収めつつVRAM圧迫を抑えるため、音声デコーダーもCUDAへ置き、
# デコーダーだけbf16へ軽量化する。参照音声はサーバー側でキャッシュする。
$env:IRODORI_MODEL_DEVICE = "cuda"
$env:IRODORI_CODEC_DEVICE = "cuda"
$env:IRODORI_CODEC_PRECISION = "bf16"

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
