# Lance l'application compilée sans repasser par `dotnet run`.
# Usage : .\scripts\sentinel.ps1 info
#         .\scripts\sentinel.ps1 collect --interval 5
#         .\scripts\sentinel.ps1 report

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root "src\Sentinel.Cli\bin\Release\net10.0-windows\sentinel.dll"

if (-not (Test-Path $dll)) {
    throw "Application non compilée. Lancez : dotnet build -c Release"
}

& dotnet $dll @args
exit $LASTEXITCODE
