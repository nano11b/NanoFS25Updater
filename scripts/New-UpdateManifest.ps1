[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][uri]$InstallerUrl,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][ValidateSet('stable','beta')][string]$Channel,
    [Parameter(Mandatory)][string]$NotesFile,
    [Parameter(Mandatory)][string]$PrivateKeyPem,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required for RSA PEM support.' }
if (!$InstallerUrl.IsAbsoluteUri -or $InstallerUrl.Scheme -ne 'https' -or $InstallerUrl.UserInfo -or $InstallerUrl.Fragment) {
    throw 'Use the HTTPS URL for the signed release installer.'
}
$rsa = [Security.Cryptography.RSA]::Create()
try {
    $rsa.ImportFromPem([IO.File]::ReadAllText((Resolve-Path -LiteralPath $PrivateKeyPem).Path))
    if ($rsa.KeySize -lt 3072) { throw 'Use an RSA key of at least 3072 bits.' }
    $payload = [ordered]@{
        product = 'NanoFS25Updater'
        version = $Version
        channel = $Channel
        notes = Get-Content -LiteralPath $NotesFile -Raw
        installer = $InstallerUrl.AbsoluteUri
        sha256 = (Get-FileHash -LiteralPath $Installer -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    $bytes = [Text.Encoding]::UTF8.GetBytes(($payload | ConvertTo-Json -Compress))
    $signature = $rsa.SignData($bytes, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pss)
    [ordered]@{ payload = [Convert]::ToBase64String($bytes); signature = [Convert]::ToBase64String($signature) } |
        ConvertTo-Json | Set-Content -LiteralPath $Output -Encoding utf8NoBOM
} finally { $rsa.Dispose() }

