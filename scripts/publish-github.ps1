# Publie le dépôt Sentinel sur GitHub.
# Prérequis : GitHub CLI installé et authentifié (gh auth login).
#
# Exemples :
#   .\scripts\publish-github.ps1
#   .\scripts\publish-github.ps1 -Name sentinel -Visibility private

param(
    [string]$Name = "sentinel",
    [ValidateSet("public", "private")]
    [string]$Visibility = "public",
    [string]$Description = "Diagnostic et prevention de la saturation / disparition du SSD sous Windows"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    throw "GitHub CLI introuvable. Installez-le (winget install GitHub.cli) ou ajoutez-le au PATH."
}

if (-not (Test-Path (Join-Path $root ".git"))) {
    throw "Ce dossier n'est pas un dépôt Git."
}

gh auth status *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Vous devez d'abord vous authentifier :" -ForegroundColor Yellow
    Write-Host "  gh auth login" -ForegroundColor Yellow
    exit 1
}

if (git remote get-url origin 2>$null) {
    throw "Un remote 'origin' existe déjà. Utilisez : git push -u origin main"
}

gh repo view $Name *> $null
if ($LASTEXITCODE -eq 0) {
    throw "Le dépôt '$Name' existe déjà. Choisissez un autre nom : -Name mon-depot"
}

Write-Host "Création du dépôt '$Name' ($Visibility) et envoi de la branche main ..."
gh repo create $Name "--$Visibility" --source . --remote origin --push --description $Description
if ($LASTEXITCODE -ne 0) {
    throw "Échec de la publication."
}

$login = gh api user --jq .login
Write-Host "Publié : https://github.com/$login/$Name" -ForegroundColor Green
