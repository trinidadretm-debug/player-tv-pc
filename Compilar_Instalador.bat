@echo off
setlocal enabledelayedexpansion
title Compilador Maestro - Player TV PC e Instalador

echo ======================================================================
echo           PLAYER TV PC - COMPILACION Y CREACION DE INSTALADOR
echo ======================================================================
echo.

set "ROOT=%~dp0"
set "ROOT=%ROOT:~0,-1%"
set "DOTNET_CLI_HOME=%ROOT%\.dotnet_home"
set "NUGET_PACKAGES=%ROOT%\.nuget"

:: 1. Cerrar procesos previos
echo [1/5] Cerrando instancias activas de PlayerTvPC y Setup...
taskkill /F /IM PlayerTvPC.exe >nul 2>&1
taskkill /F /IM PlayerTvPC_Setup_v*.exe >nul 2>&1
timeout /t 1 /nobreak >nul

:: 2. Ejecutar proceso de compilación, empaquetado y firma digital
echo [2/3] Compilando, empaquetando y firmando digitalmente con Authenticode...
powershell -ExecutionPolicy Bypass -File "%ROOT%\Installer\build_installer.ps1"
if %ERRORLEVEL% NEQ 0 (
    echo.
    echo [ERROR] El proceso de compilacion y firma fallo.
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo ======================================================================
echo   [EXITO] Instalador compilado y verificado al 100%%
echo   Ubicacion: %ROOT%\Output_Installer\ (version en version.txt)
echo ======================================================================
echo.
pause
