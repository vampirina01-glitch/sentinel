# Lance la CLI Sentinel sans repasser par `dotnet run`.
# Usage : .\scripts\sentinel.ps1 info
#         .\scripts\sentinel.ps1 collect --interval 5
#         .\scripts\sentinel.ps1 report

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "dist\SentinelCli\sentinel.exe"
$dll = Join-Path $root "src\Sentinel.Cli\bin\Release\net10.0-windows\sentinel.dll"

if (Test-Path $exe) {
    & $exe @args
    exit $LASTEXITCODE
}

if (Test-Path $dll) {
    & dotnet $dll @args
    exit $LASTEXITCODE
}

throw "Application non compilée. Publiez-la : dotnet publish src/Sentinel.Cli -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist/SentinelCli"
