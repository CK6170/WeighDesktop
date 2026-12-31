@echo off
echo.
echo ====================================================
echo   Disabling Windows Smart App Control
echo ====================================================
echo.
echo This will allow you to run the WeighDesktop app.
echo.
echo Instructions:
echo 1. This window will open Windows Settings
echo 2. Navigate to: Privacy & security
echo 3. Scroll down to "App and browser control"
echo 4. Click "App Control Settings"
echo 5. Set "Smart App Control" to "OFF"
echo 6. Restart your computer
echo.
pause
echo Opening Settings...
start ms-settings:privacy-appsecurity
echo.
echo Once you disable Smart App Control and restart,
echo you can run the app by double-clicking:
echo.
echo   WeighDesktop.exe
echo.
pause
