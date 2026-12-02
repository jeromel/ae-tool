# Prépare le dossier à déposer sur un serveur : API compilée en Release, interface comprise.
# Le résultat (livraison\ae-tool et livraison\ae-tool-<version>.zip) ne contient aucune donnée.
# Prérequis sur le serveur : le runtime ASP.NET Core de la version majeure du SDK utilisé ici (le « Hosting Bundle » pour IIS). Voir docs\installation.md.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

# Décision 021 : outils figés (outils\versions-publication), vérifiés avant toute chose.
& "$root\outils\verifier-versions.ps1"

& "$root\build.ps1"

# Failles connues de tous les paquets npm, construction comprise : une faille élevée ou critique, ou un registre
# injoignable, arrête la livraison (exigence ET-23, décision 021).
Push-Location "$root\frontend"
npm audit --audit-level=high
$audit = $LASTEXITCODE
Pop-Location
if ($audit) { throw "npm audit signale une faille élevée ou critique dans un paquet (construction comprise), ou le registre npm est injoignable" }

$sortie = "$root\livraison\ae-tool"
if (Test-Path $sortie) { Remove-Item $sortie -Recurse -Force }
dotnet publish "$root\backend\src\AeTool.Api" -c Release -o $sortie
if ($LASTEXITCODE) { throw "dotnet publish a échoué" }

$version = [regex]::Match((Get-Content "$root\backend\Directory.Build.props" -Raw), '<Version>([^<]+)</Version>').Groups[1].Value
$archive = "$root\livraison\ae-tool-$version.zip"
if (Test-Path $archive) { Remove-Item $archive -Force }
Compress-Archive -Path "$sortie\*" -DestinationPath $archive
Write-Host "Livraison prête : $archive"
