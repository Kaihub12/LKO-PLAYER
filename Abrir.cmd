@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if exist "Desktop.App.exe" (
    start "" "%~dp0Desktop.App.exe"
    exit /b
)
if not exist "src\Desktop.App\Desktop.App.csproj" (
    echo Extraia todo o pacote antes de abrir.
    goto falha
)
call :sdk
if not errorlevel 1 goto executar
echo Para compilar o LKO Player, instale o SDK .NET 10 x64.
where winget >nul 2>&1 || goto manual
choice /C SN /M "Instalar o SDK .NET 10 da Microsoft pelo WinGet agora?"
if errorlevel 2 exit /b 1
if not errorlevel 1 exit /b 1
winget install --id Microsoft.DotNet.SDK.10 --exact --source winget --architecture x64
set "PATH=%ProgramFiles%\dotnet;%PATH%"
call :sdk
if errorlevel 1 goto manual

:executar
dotnet run --project "src\Desktop.App"
if errorlevel 1 goto falha
exit /b 0

:sdk
dotnet --version 2>nul | findstr /R /B "1[0-9]\. [2-9][0-9]\." >nul
exit /b %errorlevel%

:manual
echo Instale o SDK x64 em https://dotnet.microsoft.com/download/dotnet/10.0
echo Depois reabra Abrir.cmd.
:falha
pause
exit /b 1
