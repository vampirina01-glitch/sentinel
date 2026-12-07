#Requires -RunAsAdministrator

<#
    Publie le collecteur et l'installe comme service Windows.
    À exécuter dans une console PowerShell ouverte en administrateur.
#>

param(
    [string]$InstallDir = "C:\ProgramData\Sentinel\app",
    [string]$ServiceName = "SentinelCollector"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\Sentinel.Collector\Sentinel.Collector.csproj"

Write-Host "Publication du collecteur vers $InstallDir ..."
dotnet publish $project -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $InstallDir

$exe = Join-Path $InstallDir "Sentinel.Collector.exe"
if (-not (Test-Path $exe)) {
    throw "Échec de la publication : $exe introuvable."
}

# Libère le verrou de collecte : le service doit être le collecteur prioritaire.
Get-Process Sentinel.App -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1

$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Arrêt et suppression de l'ancien service ..."
    Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

Write-Host "Création du service $ServiceName ..."
New-Service -Name $ServiceName `
    -BinaryPathName "`"$exe`"" `
    -DisplayName "Sentinel Collector" `
    -Description "Collecte en lecture seule des preuves de saturation/décrochage disque." `
    -StartupType Automatic

Start-Service -Name $ServiceName
Write-Host "Service installé et démarré. Données : C:\ProgramData\Sentinel"
Write-Host "Vérification : Get-Service $ServiceName"
