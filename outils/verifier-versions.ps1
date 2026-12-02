# Décision 021 : la publication ne part que des outils figés dans outils\versions-publication.
# Usage : verifier-versions.ps1 [-Sdk 10.0.404 -Node 24.1.0]  (sans argument : celles du poste, lues dans le dépôt).
param([string]$Sdk, [string]$Node)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$lignes = Get-Content "$root\outils\versions-publication"
function Valeur($cle) { ($lignes | Where-Object { $_ -match "^$cle=" } | Select-Object -First 1) -replace "^$cle=", '' -replace '\s', '' }
$bande = Valeur 'sdk'; $majeurNode = Valeur 'node'
if (-not $bande -or -not $majeurNode) { throw 'outils\versions-publication illisible : il faut une ligne sdk= et une ligne node=.' }

if (-not $Sdk) { Push-Location $root; try { $Sdk = (& dotnet --version 2>$null) } catch { $Sdk = '' } finally { Pop-Location } }
if (-not $Node) { try { $Node = (& node --version 2>$null) } catch { $Node = '' } }
$Node = "$Node".TrimStart('v')

# « 10.0.4xx » : tout SDK 10.0.400 à 10.0.499.
$motif = '^' + ([regex]::Escape($bande) -replace 'xx', '[0-9][0-9]') + '$'
$erreurs = @()
if ("$Sdk" -notmatch $motif) { $erreurs += "SDK .NET $(if ($Sdk) { $Sdk } else { 'absent' }), attendu $bande (outils\versions-publication). Installez un SDK $bande." }
if (("$Node" -split '\.')[0] -ne $majeurNode) { $erreurs += "Node $(if ($Node) { $Node } else { 'absent' }), attendu $majeurNode.x (outils\versions-publication). Installez Node $majeurNode." }
if ($erreurs) { throw ('Publication arrêtée : ' + ($erreurs -join ' ')) }
Write-Host "Outils de publication : SDK $Sdk (bande $bande), Node $Node (version $majeurNode)."
