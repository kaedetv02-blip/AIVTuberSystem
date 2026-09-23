$ErrorActionPreference = "Stop"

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
if (-not $uv) { throw "uv が見つかりません。winget install --source winget --id astral-sh.uv -e を実行してください。" }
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
