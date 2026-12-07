@echo off
setlocal
set "ROOT=%~dp0"
set "EXE=%ROOT%dist\SentinelApp\Sentinel.App.exe"

if not exist "%EXE%" (
  echo Publication de l'interface Sentinel ^(premiere fois^)...
  dotnet publish "%ROOT%src\Sentinel.App\Sentinel.App.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "%ROOT%dist\SentinelApp"
)

if not exist "%EXE%" (
  echo Echec de la publication. Verifiez que le SDK .NET 10 est installe.
  pause
  exit /b 1
)

start "" "%EXE%"
exit /b 0
