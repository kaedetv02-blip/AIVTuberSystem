@echo off
setlocal EnableExtensions
chcp 65001 >nul
set "PYTHONDONTWRITEBYTECODE=1"

set "BRIDGE_DIR=%~dp0"
set "PYTHON_EXE=%BRIDGE_DIR%.venv\Scripts\python.exe"
set "PYTHON310_EXE=%LocalAppData%\Programs\Python\Python310\python.exe"

cd /d "%BRIDGE_DIR%"

if not exist "config.json" (
    copy /y "config.example.json" "config.json" >nul
    echo [AIVTuber] config.json was created.
    echo Set unique_id and shared_secret in: %BRIDGE_DIR%config.json
    exit /b 1
)

if not exist "%PYTHON_EXE%" (
    echo [AIVTuber] Creating Python virtual environment...
    if exist "%PYTHON310_EXE%" (
        "%PYTHON310_EXE%" -m venv ".venv"
    ) else (
        py -3.10 -m venv ".venv"
    )
    if errorlevel 1 (
        echo [AIVTuber] Python 3.10 was not found.
        exit /b 1
    )
)

"%PYTHON_EXE%" -c "import truststore" >nul 2>&1
if errorlevel 1 (
    echo [AIVTuber] Installing Windows certificate support...
    "%PYTHON_EXE%" -m pip install --disable-pip-version-check --trusted-host pypi.org --trusted-host files.pythonhosted.org truststore
    if errorlevel 1 exit /b 1
)

echo [AIVTuber] Checking TikTokLive dependencies...
"%PYTHON_EXE%" -m pip install --use-feature=truststore --disable-pip-version-check -r "requirements.txt"
if errorlevel 1 exit /b 1

echo [AIVTuber] Starting TikTok LIVE bridge...
"%PYTHON_EXE%" "tiktok_live_bridge.py" --config "config.json"
set "EXIT_CODE=%ERRORLEVEL%"
echo [AIVTuber] Bridge stopped. Exit code: %EXIT_CODE%
exit /b %EXIT_CODE%
