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

# EV-19, décision 022 : l'exe portable Windows, un seul fichier, après les mêmes contrôles (021). Runtime embarqué
# (--self-contained), sans compression ni extraction sur le disque. Le runtime Windows vient de nuget.org, seule source
# ouverte ici, pour ses trois seuls paquets, signature exigée (outils\nuget-portable.config).
# PathMap : aucun chemin de la machine de construction n'est inscrit dans les bibliothèques de l'exe.
# --packages : un dossier de paquets à lui, que seule cette restauration remplit, signature exigée. Le cache commun
# (%USERPROFILE%\.nuget\packages) n'est pas revérifié pour un paquet déjà présent : il ne sert pas ici.
$portable = "$root\livraison\portable"
if (Test-Path $portable) { Remove-Item $portable -Recurse -Force }
dotnet publish "$root\backend\src\AeTool.Api" -c Release -r win-x64 --self-contained `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false -p:EnableSingleFileAnalyzer=false `
  -p:ModePortable=true -p:DebugType=none "-p:PathMap=$root=ae-tool" "-p:RestoreConfigFile=$root\outils\nuget-portable.config" `
  --packages "$root\.paquets-portable" -o $portable
if ($LASTEXITCODE) { throw "dotnet publish de l'exe portable a échoué" }
# Rien d'autre que l'exe : une bibliothèque native laissée à côté reviendrait à Colbert avant tout choix (point 2).
$autres = Get-ChildItem $portable -Force | Where-Object { $_.Name -ne 'AeTool.Api.exe' }
if ($autres) { throw "La publication portable a laissé d'autres fichiers que l'exe : $($autres.Name -join ', ')" }
$exe = "ae-tool-$version-win-x64.exe"
Copy-Item "$portable\AeTool.Api.exe" "$root\livraison\$exe" -Force
$hash = (Get-FileHash "$root\livraison\$exe" -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path "$root\livraison\$exe.sha256" -Value "$hash  $exe" -Encoding ascii
$runtime = dotnet msbuild "$root\backend\src\AeTool.Api" -getProperty:BundledNETCoreAppPackageVersion -p:RuntimeIdentifier=win-x64 -p:SelfContained=true
Write-Host "Exe portable prêt : $root\livraison\$exe ($((Get-Item "$root\livraison\$exe").Length) octets, runtime .NET $runtime embarqué)"
Write-Host "SHA-256 : $hash"
