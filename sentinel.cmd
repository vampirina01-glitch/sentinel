@echo off
setlocal
set "ROOT=%~dp0.."
set "DLL=%ROOT%\src\Sentinel.Cli\bin\Release\net10.0-windows\sentinel.dll"
if not exist "%DLL%" (
  echo Application non compilee. Lancez : dotnet build -c Release
  exit /b 1
)
dotnet "%DLL%" %*
exit /b %ERRORLEVEL%
