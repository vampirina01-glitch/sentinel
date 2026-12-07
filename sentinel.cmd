@echo off
setlocal
set "ROOT=%~dp0"

rem Préfère l'exécutable autonome (aucun runtime .NET requis).
if exist "%ROOT%dist\SentinelCli\sentinel.exe" (
  "%ROOT%dist\SentinelCli\sentinel.exe" %*
  exit /b %ERRORLEVEL%
)

rem Repli : exécution via le SDK si présent.
set "DLL=%ROOT%src\Sentinel.Cli\bin\Release\net10.0-windows\sentinel.dll"
if exist "%DLL%" (
  dotnet "%DLL%" %*
  exit /b %ERRORLEVEL%
)

echo Application non compilee.
echo Lancez depuis la racine du depot :
echo   dotnet publish src/Sentinel.Cli -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist/SentinelCli
exit /b 1
