@echo off
cd /d "%~dp0"
echo Launching WeighDesktop...
start /wait bin\Release\net9.0-windows\WeighDesktop.exe
if errorlevel 1 (
    echo.
    echo Error: Failed to run application
    echo This is likely due to Windows Smart App Control blocking the app.
    echo.
    echo Solution:
    echo 1. Run: DISABLE_SMART_APP_CONTROL.bat
    echo 2. Set "Smart App Control" to OFF in Windows Settings
    echo 3. Restart your computer
    echo 4. Try again
    echo.
    pause
)
