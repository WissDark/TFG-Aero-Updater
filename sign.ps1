$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$rules=Get-Content aero.json -Raw|ConvertFrom-Json
$build=[int]([regex]::Match((Get-Content Update.cs -Raw),'const int Build=(\d+)').Groups[1].Value)
$files=@($rules.files|Where-Object {!$_.asset})
if(Test-Path updater.json){
 $prior=Get-Content updater.json -Raw|ConvertFrom-Json
 if($prior.build -gt $build -or ($prior.build -eq $build -and ($prior.mods -join ',') -ne (($files|ForEach-Object {$_.sha256}) -join ','))){
  throw 'Increase Build before changing the private bundle'
 }
}
$bundle=Join-Path (Split-Path $PSScriptRoot) "TFG-Aero-v$build.exe"
$stage="$bundle.$([guid]::NewGuid()).tmp"
try {
 Copy-Item TFGMPE.exe $stage
 $f=[IO.File]::Open($stage,[IO.FileMode]::Append)
 $writer=[IO.BinaryWriter]::new($f)
 try {
  $start=$f.Position
  foreach($entry in $files){
   $path=Join-Path ../local (Split-Path $entry.path -Leaf)
   if((Get-FileHash -LiteralPath $path).Hash -ne $entry.sha256){throw "Check local: $path"}
   $inputFile=[IO.File]::OpenRead((Resolve-Path $path))
   try{$writer.Write([int]$inputFile.Length);$inputFile.CopyTo($f)}finally{$inputFile.Dispose()}
  }
  $writer.Write([long]$start)
  $writer.Write([Text.Encoding]::ASCII.GetBytes('TFGAERO4'))
 } finally {$writer.Dispose()}
 Move-Item -LiteralPath $stage -Destination $bundle -Force
}finally{if(Test-Path -LiteralPath $stage){Remove-Item -LiteralPath $stage}}
$key=[Security.Cryptography.CngKey]::Open("TFG-Aero-Release-3072")
$rsa=[Security.Cryptography.RSACng]::new($key)
function New-TfgmpeSignature([string]$path){
 $hash=(Get-FileHash -LiteralPath $path).Hash
 $data=[Text.Encoding]::ASCII.GetBytes("TFG-Aero/$build/$hash")
 $signature=$rsa.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
 return @{build=$build;sha256=$hash;signature=[Convert]::ToBase64String($signature)}
}
try {
 $release=New-TfgmpeSignature 'TFGMPE.exe'
 Copy-Item $bundle (Join-Path (Split-Path $PSScriptRoot) "TFGMPE-v$build.exe") -Force
 $release.full=New-TfgmpeSignature $bundle
 $release.mods=@($files|ForEach-Object {$_.sha256})
 $release|ConvertTo-Json -Depth 4|Set-Content updater.json -Encoding ascii
}finally{$rsa.Dispose();$key.Dispose()}
