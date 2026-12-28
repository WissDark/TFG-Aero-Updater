$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$build=[int]([regex]::Match((Get-Content Update.cs -Raw),'const int Build=(\d+)').Groups[1].Value)
$hash=(Get-FileHash TFG-Aero.exe).Hash
$key=[Security.Cryptography.CngKey]::Open("TFG-Aero-Release-3072")
$rsa=[Security.Cryptography.RSACng]::new($key)
try {
 $data=[Text.Encoding]::ASCII.GetBytes("TFG-Aero/$build/$hash")
 $signature=$rsa.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
 @{build=$build;sha256=$hash;signature=[Convert]::ToBase64String($signature)} | ConvertTo-Json | Set-Content updater.json -Encoding ascii
} finally {$rsa.Dispose();$key.Dispose()}
