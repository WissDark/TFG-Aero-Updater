param([string]$Repository, [switch]$CheckOnly, [switch]$CheckRemote)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if (!$Repository -and (Test-Path repository.txt)) {$Repository=(Get-Content repository.txt -Raw).Trim()}
$rules=Get-Content aero.json -Raw -Encoding UTF8 | ConvertFrom-Json
$list=@('aero.json','baseline.json','README.md','SKILL.md','Sync.cs','Window.cs','Official.cs','Tests.cs','build.ps1','publish.ps1','TFG-Aero.exe','TFGMPE.exe')
$list+=@('Update.cs','ModStore.cs','PortBuild.cs','PackPort.java','ports.zip','make-ports.py','radio-lyrics.py','sign.ps1','updater.json')
$release=Get-Content updater.json -Raw | ConvertFrom-Json
if($release.sha256 -ne (Get-FileHash TFGMPE.exe).Hash -or $release.sha256 -ne (Get-FileHash TFG-Aero.exe).Hash){throw 'EXE does not match signed release'}
if((Get-Item TFG-Aero.exe).Length -gt 2MB){throw "Never publish the private package"}
if(($release.mods -join ",") -ne (($rules.files|Where-Object {!$_.asset}|ForEach-Object {$_.sha256}) -join ",")){throw "Rebuild and sign a new version for private JAR changes"}
foreach($item in $rules.files){
 if(!$item.asset){continue}
 if($item.asset -notmatch '^[a-zA-Z0-9_.+-]+$' -or $item.asset -notmatch '^((?:decklight|radiofiles|ivgtcargo)-[\d.-]+\.jar|[\w.-]+\.toml)$'){throw "Review asset manually: $($item.asset)"}
 if((Get-FileHash -LiteralPath $item.asset).Hash -ne $item.sha256){throw "Checksum: $($item.asset)"}
 $list+=$item.asset
}
foreach($f in $list){if(!(Test-Path -LiteralPath $f -PathType Leaf)){throw "Missing: $f"}}
$list
if($CheckRemote){
 if($Repository -notmatch '^[a-zA-Z0-9-]+/TFG-Modern-Pivandark-Edition$'){throw 'Check repository.txt'}
 $url="https://github.com/$Repository.git"
 $ref=git ls-remote --exit-code $url refs/heads/main
 if($LASTEXITCODE -or !$ref){throw 'Cannot read GitHub main'}
 $head=($ref -split '\s+')[0]
 $tree=Invoke-RestMethod -Uri "https://api.github.com/repos/$Repository/git/trees/$head" -Headers @{'User-Agent'='TFGMPE-Check'}
 if($tree.truncated){throw 'Incomplete GitHub tree'}
 $different=@()
 foreach($name in ($list + 'repository.txt' | Sort-Object -Unique)){
   $blob=git hash-object --no-filters -- $name
   if($LASTEXITCODE){throw "Cannot hash $name"}
   $remote=@($tree.tree | Where-Object { $_.path -ceq $name -and $_.type -eq 'blob' })
   if($remote.Count -ne 1 -or $remote[0].sha -ne $blob){$different+=$name}
 }
 if($different.Count){throw "GitHub main $head differs: $($different -join ', ')"}
 Write-Host "Verified $($rules.revision) https://github.com/$Repository/commit/$head"
 return
}
if($CheckOnly){return}
if($Repository -notmatch '^[a-zA-Z0-9-]+/[a-zA-Z0-9_-]+$'){throw 'Use -Repository OWNER/TFG-Modern-Pivandark-Edition'}
function Invoke-Verified([string]$program,[string[]]$arguments){
 & $program @arguments
 if($LASTEXITCODE){throw "$program failed"}
}
$owner=gh api user --jq .login
if(!$owner -or $owner -ne $Repository.Split('/')[0]){throw 'Sign in to GitHub CLI as the repository owner'}
$dest=Join-Path $env:TEMP ('TFG-Publish-'+[guid]::NewGuid().ToString('N'))
$origin="https://github.com/$Repository.git"
$view=gh repo view $Repository --json visibility 2>$null
if($LASTEXITCODE -ne 0){
 Invoke-Verified gh @('repo','create',$Repository,'--public','--description','TFG-Modern-Pivandark-Edition updater')
 Invoke-Verified git @('init','-b','main',$dest)
 Invoke-Verified git @('-C',$dest,'remote','add','origin',$origin)
}else{
 if(($view|ConvertFrom-Json).visibility -ne 'PUBLIC'){throw 'Expected public repository'}
 Invoke-Verified git @('clone','--branch','main',$origin,$dest)
 if(!(Test-Path "$dest/aero.json")){throw 'Not a TFGMPE repository'}
 $prev=Get-Content "$dest/aero.json" -Raw | ConvertFrom-Json
 if($prev.revision -ne $rules.revision -and (Read-Host "Remote $($prev.revision) -> $($rules.revision). Type YES to publish") -ne 'YES'){throw 'Stopped'}
}
$Repository | Set-Content repository.txt -Encoding ascii
$list+='repository.txt'
foreach($f in $list){Copy-Item -LiteralPath $f -Destination (Join-Path $dest $f) -Force}
Invoke-Verified git (@('-C',$dest,'add','--')+$list)
Invoke-Verified git @('-C',$dest,'-c',"user.name=$owner",'-c',"user.email=$owner@users.noreply.github.com",'commit','-m',"TFGMPE $($rules.revision)")
Invoke-Verified git @('-C',$dest,'push','-u','origin','main')
Write-Host "https://github.com/$Repository"
