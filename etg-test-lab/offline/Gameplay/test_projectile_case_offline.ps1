#requires -Version 7
[CmdletBinding()]param([string]$Case,[string]$Out,[switch]$List)
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$catalog=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../probes/projectile-cases.json') | ConvertFrom-Json
if($catalog.schema -ne 1 -or @($catalog.cases.id|Select-Object -Unique).Count -ne $catalog.cases.Count){throw 'Invalid projectile case catalog.'}
if($List){$catalog.cases|Select-Object id,offlineCase;return}
$entries=if($Case){@($catalog.cases|Where-Object id -CEQ $Case)}else{@($catalog.cases|Where-Object offlineCase)}
if(!@($entries).Count -or @($entries|Where-Object {!$_.offlineCase}).Count){throw 'Unknown or native-only case.'}
$temp=([IO.Path]::GetFullPath([IO.Path]::GetTempPath())).TrimEnd('\','/')
if(!$Out){$Out=Join-Path $temp ('etgm-projectile-'+[guid]::NewGuid().ToString('N'))}
$Out=[IO.Path]::GetFullPath($Out)
if([IO.Path]::GetDirectoryName($Out) -ine $temp -or (Test-Path -LiteralPath $Out) -or $Out.StartsWith($project.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Use a new direct TEMP child outside the repository.'}
for($p=[IO.DirectoryInfo]::new($temp);$p;$p=$p.Parent){if($p.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse ancestor in TEMP.'}}
$null=New-Item -ItemType Directory -Path $Out -ErrorAction Stop
$src=Join-Path $Out 'src';$null=New-Item -ItemType Directory -Path $src
$null=New-Item -ItemType Directory -Path (Join-Path $Out 'build')
$opt=@('EtgMultiplayerProjectileMotion.cs','EtgMultiplayerProjectileWire.cs')
foreach($leaf in @('EtgMultiplayerProjectiles.cs','EtgMultiplayerProjectileDescriptorWire.cs','EtgMultiplayerBirthGroupPolicy.cs')+$opt){
 $hit=@(Get-ChildItem -LiteralPath (Join-Path $project 'src') -File -Recurse -Filter $leaf)
 if(!$hit.Count -and $leaf -in $opt){continue}
 if($hit.Count -ne 1){throw "Missing or ambiguous production source: $leaf"}
 Copy-Item -LiteralPath $hit[0].FullName -Destination (Join-Path $src $leaf)
}
$i=0;foreach($entry in $entries){
 $child=Join-Path $Out ("build/case-"+(++$i))
 & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot 'test_projectile_motion.ps1') -Case $entry.offlineCase -Out $child -SourceRoot $Out -ParserDirectory $PSHOME
 if($LASTEXITCODE -ne 0){throw "Offline motion failed: $LASTEXITCODE"}
 $result=Get-Content -Raw -LiteralPath (Join-Path $child 'result.json')|ConvertFrom-Json
 if($result.status -cne 'PASS_OFFLINE' -or $result.checks -ne 1){throw "Independent motion case failed: $($entry.id)"}
}
