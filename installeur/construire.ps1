# Construit l'installeur de PlagniDeck, avec .NET à l'intérieur, et le signe. Ne publie rien.
#   .\installeur\construire.ps1            -> dist\installeur\PlagniDeck-Setup-<version>.exe et installer.json
#   .\installeur\construire.ps1 -Essai     -> dist\installeur\KeyBrad-essai.exe : même parcours, sans droits ni claviers
#   .\installeur\construire.ps1 -CreerCle  -> crée la clé de signature, une seule fois
# La clé secrète vit hors du dépôt. Perdue, les copies déjà installées refuseraient toute nouvelle version : en garder une copie.
param([switch]$Essai, [switch]$CreerCle, [string]$Version, [string]$Cle = "$HOME\.keybrad\signature.pem")
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot
$source = "$racine\src\KeyBrad.Core\MiseAJour.cs"

if ($CreerCle) {
    if (Test-Path $Cle) { throw "Une clé existe déjà : $Cle. La remplacer couperait les mises à jour des copies installées." }
    $c = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
    $null = New-Item -ItemType Directory -Force (Split-Path $Cle)
    $null = New-Item -ItemType File $Cle
    # Lisible par ce compte seulement, avant d'y écrire quoi que ce soit.
    icacls $Cle /inheritance:r /grant:r "${env:USERNAME}:F" | Out-Null
    if ($LASTEXITCODE) { throw "Le fichier de clé n'a pas pu être protégé." }
    [IO.File]::WriteAllText($Cle, $c.ExportPkcs8PrivateKeyPem())
    "Clé créée : $Cle"
    "Moitié publique, à mettre dans MiseAJour.cs : $([Convert]::ToBase64String($c.ExportSubjectPublicKeyInfo()))"
    return
}

if (-not $Version) { $Version = ([xml](Get-Content "$racine\Directory.Build.props")).Project.PropertyGroup.Version }
if (-not (Test-Path $Cle)) { throw "Clé de signature introuvable : $Cle" }
$ecdsa = [Security.Cryptography.ECDsa]::Create()
$ecdsa.ImportFromPem([IO.File]::ReadAllText($Cle))
$publique = [Convert]::ToBase64String($ecdsa.ExportSubjectPublicKeyInfo())
if (-not (Get-Content $source -Raw).Contains($publique)) { throw "Cette clé n'est pas celle que KeyBrad connaît : ses mises à jour seraient refusées." }

$autonome = "$racine\dist\autonome"
$sortie = "$racine\dist\installeur"
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 est introuvable (https://jrsoftware.org/isdl.php)." }

if (Test-Path $autonome) { Remove-Item $autonome -Recurse -Force }
dotnet publish "$racine\src\KeyBrad.App" -c Release -r win-x64 --self-contained true -o $autonome -v q -nologo `
    -p:DebugType=none -p:SatelliteResourceLanguages=fr "-p:Version=$Version" "-p:BaseOutputPath=$racine\bin-essai\"
if ($LASTEXITCODE) { throw "La publication a échoué." }
foreach ($f in 'KeyBrad.exe', 'KeyBrad.Pilote.exe', 'KeyBrad.Extension.exe', 'coreclr.dll', 'wpfgfx_cor3.dll', 'Rendre le clavier a Windows.cmd', 'RETOUR-EN-ARRIERE.md', 'LICENSE.txt', 'THIRD-PARTY.md') {
    if (-not (Test-Path "$autonome\$f")) { throw "Il manque $f dans la version autonome." }
}

$options = @("/Q", "/DVersion=$Version", "/DSource=$autonome", "/DSortie=$sortie")
if ($Essai) { $options += "/DEssai" }
& $iscc @options "$PSScriptRoot\keybrad.iss"
if ($LASTEXITCODE) { throw "Inno Setup a échoué." }
$nom = if ($Essai) { "KeyBrad-essai.exe" } else { "PlagniDeck-Setup-$Version.exe" }

# Signature de tout le fichier, collée à sa fin : KeyBrad la vérifie avant d'ouvrir une mise à jour.
$octets = [IO.File]::ReadAllBytes("$sortie\$nom")
$signature = $ecdsa.SignData($octets, [Security.Cryptography.HashAlgorithmName]::SHA256)
$flux = [IO.File]::Open("$sortie\$nom", 'Append')
$flux.Write($signature); $flux.Write([Text.Encoding]::ASCII.GetBytes('KBSIGN01')); $flux.Dispose()

$f = Get-Item "$sortie\$nom"
$empreinte = (Get-FileHash $f).Hash.ToLower()
if (-not $Essai) {
    [ordered]@{ version = $Version; file = $nom; size = $f.Length; sha256 = $empreinte } | ConvertTo-Json | Set-Content "$sortie\installer.json"
}
"{0}  {1:N0} Mo  SHA256 {2}" -f $f.FullName, ($f.Length / 1MB), $empreinte
