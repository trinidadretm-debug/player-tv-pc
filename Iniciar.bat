@echo off
setlocal
echo ========================================================
echo   Player TV PC - Cerrando instancias anteriores...
echo ========================================================
taskkill /F /IM PlayerTvPC.exe >nul 2>&1
taskkill /F /IM PlayerTvPC_Setup_v*.exe >nul 2>&1

echo Compilando aplicacion con ultimas actualizaciones...
cd /d "%~dp0"
set "DOTNET_CLI_HOME=%~dp0.dotnet_home"
set "NUGET_PACKAGES=%~dp0.nuget"
dotnet build PlayerTvPC.csproj -c Debug

if %ERRORLEVEL% NEQ 0 (
    echo.
    echo ========================================================
    echo   ERROR: La compilacion no pudo completarse.
    echo   Asegurate de que PlayerTvPC.exe este completamente cerrado.
    echo ========================================================
    pause
    exit /b 1
)

echo.
echo Actualizando carpeta de instalacion local...
set "TARGET=%LOCALAPPDATA%\Programs\PlayerTvPC"
if exist "%TARGET%" (
    copy /Y "%~dp0bin\Debug\net10.0-windows\PlayerTvPC.*" "%TARGET%\" >nul 2>&1
)

echo.
echo ========================================================
echo   Iniciando Player TV PC...
echo ========================================================
if exist "%~dp0bin\Debug\net10.0-windows\PlayerTvPC.exe" (
    cd /d "%~dp0bin\Debug\net10.0-windows"
    start "" PlayerTvPC.exe
) else (
    cd /d "%~dp0bin\Release\net10.0-windows"
    start "" PlayerTvPC.exe
)
