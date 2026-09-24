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
if (-not $uv) { throw "uv was not found. Run: winget install --source winget --id astral-sh.uv -e" }
$uvPath = if ($uv.Source) { $uv.Source } else { $uv.FullName }
if (-not (Test-Path -LiteralPath (Join-Path $serverDir "pyproject.toml"))) {
    throw "Irodori-TTS-Server was not found: $serverDir"
}

Push-Location $serverDir
try {
    & $uvPath --system-certs sync --extra cu128
    if ($LASTEXITCODE -ne 0) { throw "Failed to install Irodori-TTS dependencies." }
    # Current cu128 wheels dropped Pascal (sm_61). GTX 10-series needs the last
    # compatible CUDA 12.6 PyTorch/TorchAO combination.
    & $uvPath --system-certs pip install --python .venv\Scripts\python.exe --force-reinstall `
        torch==2.7.1+cu126 torchaudio==2.7.1+cu126 --index-url https://download.pytorch.org/whl/cu126
    if ($LASTEXITCODE -ne 0) { throw "Failed to install the Pascal-compatible PyTorch build." }
    # Irodori's serialized INT8 checkpoint requires the TorchAO 0.16
    # safetensors format. Its Python-only quantization API works with this setup.
    & $uvPath --system-certs pip install --python .venv\Scripts\python.exe --force-reinstall --no-deps torchao==0.16.0
    if ($LASTEXITCODE -ne 0) { throw "Failed to install TorchAO 0.16." }
    & $uvPath --system-certs pip install --python .venv\Scripts\python.exe pip-system-certs
    if ($LASTEXITCODE -ne 0) { throw "Failed to install Windows certificate integration." }
    & $uvPath run --no-sync python -c "import torch; assert torch.cuda.is_available(), 'CUDA GPU was not detected by PyTorch'; print(torch.cuda.get_device_name(0)); print(torch.__version__)"
    if ($LASTEXITCODE -ne 0) { throw "CUDA verification failed." }

    $modelDir = Join-Path $PSScriptRoot "models\Irodori-TTS-v4.1-Small-MF"
    $sourceCheckpoint = Join-Path $modelDir "model.safetensors"
    $quantizedCheckpoint = Join-Path $modelDir "int8-weight-only\model.safetensors"
    if (-not (Test-Path -LiteralPath $quantizedCheckpoint)) {
        & $uvPath run --no-sync hf download Aratako/Irodori-TTS-v4.1-Small-MF `
            --local-dir $modelDir --include "model.safetensors" --include "tokenizer/*"
        if ($LASTEXITCODE -ne 0) { throw "Failed to download the MeanFlow model." }

        $quantizerDir = Join-Path $env:TEMP "Irodori-TTS-quantize"
        if (-not (Test-Path -LiteralPath (Join-Path $quantizerDir "quantize_checkpoint.py"))) {
            & git clone --depth 1 https://github.com/Aratako/Irodori-TTS.git $quantizerDir
            if ($LASTEXITCODE -ne 0) { throw "Failed to download the quantization tool." }
        }
        & $uvPath run --no-sync python (Join-Path $quantizerDir "quantize_checkpoint.py") `
            $sourceCheckpoint --quantization int8-weight-only --device cpu `
            --output $quantizedCheckpoint
        if ($LASTEXITCODE -ne 0) { throw "Failed to quantize the MeanFlow model to INT8." }
    }
}
finally {
    Pop-Location
}
