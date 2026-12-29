@echo off
chcp 65001 >nul
if "%~1"=="" (
    "%~dp0ConverterioCLI\bin\Release\net10.0-windows\ConverterioCLI.exe" help
    echo.
    cmd /k
) else (
    "%~dp0ConverterioCLI\bin\Release\net10.0-windows\ConverterioCLI.exe" %*
)
