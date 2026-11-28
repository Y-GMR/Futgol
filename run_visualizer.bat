@echo off
setlocal
cd /d "%~dp0"

set "PROJ=src\Futgol.Visualizer\Futgol.Visualizer.csproj"
set "EXE=src\Futgol.Visualizer\bin\Release\net9.0\Futgol.Visualizer.exe"

echo Launching Futgol 2D Visualizer (building Release if needed)...
dotnet build "%PROJ%" -c Release --nologo -v quiet
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
    echo.
    echo [ERROR] Build failed with code %RC%. Press any key to exit.
    pause >nul
    exit /b %RC%
)

"%EXE%" %*
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
    echo.
    echo [ERROR] Visualizer exited with code %RC%. Press any key to exit.
    pause >nul
    exit /b %RC%
)
endlocal
