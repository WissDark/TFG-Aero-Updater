$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$cs=Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$(dotnet --version)\Roslyn\bincore\csc.dll"
$refs='mscorlib','System','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions','System.IO.Compression','System.IO.Compression.FileSystem','System.Net.Http','System.Xml' | ForEach-Object {"/r:$env:windir\Microsoft.NET\Framework64\v4.0.30319\$_.dll"}
dotnet $cs /noconfig /nostdlib /langversion:latest /target:winexe /out:TFG-Aero.exe /resource:ports.zip,ports.zip /resource:PackPort.java,PackPort.java /resource:baseline.json,baseline.json /resource:aero.json,bundle.json /optimize+ /utf8output $refs *.cs
if($LASTEXITCODE){throw 'Build failed'}
