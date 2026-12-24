#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Sign')]
param(
    [Parameter(Mandatory, ParameterSetName='Create')][switch] $CreateKey,
    [Parameter(Mandatory, ParameterSetName='Sign')][ValidatePattern('^\d+\.\d+\.\d+$')][string] $Version
)
$ErrorActionPreference = 'Stop'
$keyName = 'Sonora.Release.renatsopos-ui.v1'
if ($CreateKey) {
    if ([Security.Cryptography.CngKey]::Exists($keyName)) { throw 'Signing key already exists' }
    $key = [Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::ECDsaP256, $keyName)
} else {
    $key = [Security.Cryptography.CngKey]::Open($keyName)
}
try {
    $signer = [Security.Cryptography.ECDsaCng]::new($key)
    try {
        $public = [Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo())
        if ($CreateKey) { Write-Output $public; return }
        $root = Split-Path $PSScriptRoot -Parent
        $code = [IO.File]::ReadAllText((Join-Path $root 'UI.WPF/Updates/ReleaseClient.cs'))
        if (!$code.Contains('PublicKey = "' + $public + '"')) { throw 'Unexpected release signing key' }
        $name = "Sonora-Setup-$Version-x64.exe"
        $path = Join-Path $root "artifacts/$name"
        # Inno Setup pads the version resource strings with spaces.
        $info = (Get-Item -LiteralPath $path).VersionInfo
        if ($info.ProductName.TrimEnd() -ne 'Sonora' -or $info.ProductVersion.TrimEnd() -ne $Version -or
            $info.FileVersion.TrimEnd() -ne "$Version.0") { throw 'Incorrect setup version' }
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        $message = [Text.Encoding]::UTF8.GetBytes("$hash  $name")
        $sig = $signer.SignData($message,[Security.Cryptography.HashAlgorithmName]::SHA256)
        if (!$signer.VerifyData($message,$sig,[Security.Cryptography.HashAlgorithmName]::SHA256)) { throw 'Signature verification failed' }
        [IO.File]::WriteAllBytes("$path.sig",$sig)
        Write-Output "Signed $name"
    } finally { $signer.Dispose() }
} finally { $key.Dispose() }
