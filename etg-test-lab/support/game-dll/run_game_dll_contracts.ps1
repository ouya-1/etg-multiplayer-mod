#requires -Version 7.0
[CmdletBinding()]param([string]$GameRoot)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$paths=@(
    'Presentation/test_past_scene_bursts.ps1'
    'Diagnostics/test_life_orb_release_temp.ps1'
    'Gameplay/test_beam_minor_collision.ps1'
    'Gameplay/test_plan_539_corpse_projectile.ps1'
    'Gameplay/test_cannonbalrog_smoke.ps1'
    'Gameplay/test_raiden_multitarget_beam_options.ps1'
    'Networking/test_t3_p3_w22_08.ps1'
    'Session/test_recovery_save_slot.ps1'
    'Session/test_super_rush_meta_session_return.ps1'
    'World/test_t3_p3_w22_05.ps1'
    'Gameplay/test_t3_p3_w21_05.ps1'
    'Gameplay/test_t3_p3_w22_04.ps1'
    'Gameplay/test_t3_p3_w22_10.ps1'
    'Gameplay/test_t3_p3_w22_11.ps1'
    'Gameplay/test_t3_p3_w22_12.ps1'
)
function Require-File([string]$file){if (!(Test-Path -LiteralPath $file -PathType Leaf)){throw "Missing input: $file"}}
function Assert-GateLocalPlainPath([string]$path){
 $absolute=[IO.Path]::GetFullPath($path)
 if($absolute.StartsWith('\\') -or $absolute.StartsWith('//') -or
    ($IsWindows -and [IO.DriveInfo]::new([IO.Path]::GetPathRoot($absolute)).DriveType -eq [IO.DriveType]::Network)){
   throw "Network gate path is not admitted: $path"
 }
 $ancestors=[Collections.Generic.List[string]]::new()
 for($item=$absolute;$item;$item=Split-Path -Parent $item){$ancestors.Add($item)}
 for($i=$ancestors.Count-1;$i -ge 0;$i--){
   $item=$ancestors[$i]
   try{$entry=Get-Item -LiteralPath $item -Force -ErrorAction Stop}
   catch [Management.Automation.ItemNotFoundException]{return}
   if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){
     throw "Linked gate path is not admitted: $item"
   }
 }
}
function Require-CorpseProjectileSource([string]$root,[string]$child){
 $relative='decompiled/KilledEnemiesBecomeProjectileModifier.cs'
 $source=[IO.Path]::GetFullPath((Join-Path $root $relative))
 Assert-GateLocalPlainPath $source
 Require-File $source
 # Older copies of the child can resolve a linked checkout themselves. Do not
 # launch those copies, even when a local input happens to exist at preflight.
 Assert-GateLocalPlainPath $child
 if([IO.File]::ReadAllText($child) -match '--git-common-dir'){
   throw 'The #539 child still permits a linked-main fallback and is not admitted.'
 }
}
function New-GateScratch {
 $parent=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
 Assert-GateLocalPlainPath $parent
 if(![IO.Directory]::Exists($parent)){throw "Missing local TEMP directory: $parent"}
 $path=[IO.Path]::GetFullPath((Join-Path $parent ('etgm-gate-env-'+[Guid]::NewGuid().ToString('N'))))
 $null=New-Item -Path $path -ItemType Directory -ErrorAction Stop
 [pscustomobject]@{path=$path;parent=$parent}
}
function Close-GateScratch($owned){
 if($null -eq $owned){return}
 try{
   $comparison=if($IsWindows){[StringComparison]::OrdinalIgnoreCase}else{[StringComparison]::Ordinal}
   if(![IO.Path]::IsPathFullyQualified($owned.path) -or
      ![string]::Equals($owned.path,[IO.Path]::GetFullPath($owned.path),$comparison) -or
      ![string]::Equals([IO.Path]::GetDirectoryName($owned.path),$owned.parent,$comparison) -or
      [IO.Path]::GetFileName($owned.path) -cnotmatch '^etgm-gate-env-[0-9a-f]{32}$'){throw 'Scratch path is not an owned direct TEMP child.'}
   Assert-GateLocalPlainPath $owned.path
   try{$item=Get-Item -LiteralPath $owned.path -Force -ErrorAction Stop}
   catch [Management.Automation.ItemNotFoundException]{return}
   if(!$item.PSIsContainer){throw 'Scratch path is no longer a directory.'}
   # PS 7.2/.NET 6 path-based directory creation does not return a held
   # directory identity. A plain path today proves neither creation identity
   # nor ownership of child files. Do not enumerate or remove by pathname.
   Write-Warning "Gate scratch retained: $($owned.path): no verified creation handle or child ownership." -WarningAction Continue
 }catch{Write-Warning "Gate scratch not removed: $($owned.path): $($_.Exception.Message)" -WarningAction Continue}
}
function Require-Rsp([string]$root){
 $rsp=Join-Path $repo 'build/product-compile.rsp'; Require-File $rsp
 $refs=@(foreach ($line in [IO.File]::ReadAllLines($rsp)){
   $raw=$line.Trim().Trim('"')
   if ($raw -match '^(?:-|/)r:(.+)$'){$matches[1].Trim('"')}
 })
 $publicized=Join-Path $repo 'build/publicized/Assembly-CSharp.dll'
 $installed=@((Join-Path $root 'EtG_Data/Managed'),(Join-Path $root 'BepInEx/core'))
 if ($publicized -notin $refs){throw "Missing checkout publicized reference in $rsp"}
 foreach ($ref in $refs){
   Require-File $ref
   if ($ref -eq $publicized){continue}
   if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($ref)) -notin $installed){
     throw "Response file references metadata outside explicit installation directories: $ref"
   }
 }
}
# Categories describe the prescribed evidence, not a certification of the installed ABI.
$categories=[ordered]@{
 'Presentation/test_past_scene_bursts.ps1'='installed-assembly'
 'Diagnostics/test_life_orb_release_temp.ps1'='external-input'
 'Gameplay/test_beam_minor_collision.ps1'='installed-assembly'
 'Gameplay/test_plan_539_corpse_projectile.ps1'='external-input'
 'Gameplay/test_cannonbalrog_smoke.ps1'='external-input'
 'Gameplay/test_raiden_multitarget_beam_options.ps1'='native-wrapper'
 'Networking/test_t3_p3_w22_08.ps1'='managed-projection'
 'Session/test_recovery_save_slot.ps1'='installed-assembly'
 'Session/test_super_rush_meta_session_return.ps1'='installed-assembly'
 'World/test_t3_p3_w22_05.ps1'='managed-projection'
 'Gameplay/test_t3_p3_w21_05.ps1'='managed-projection'
 'Gameplay/test_t3_p3_w22_04.ps1'='managed-projection'
 'Gameplay/test_t3_p3_w22_10.ps1'='managed-projection'
 'Gameplay/test_t3_p3_w22_11.ps1'='managed-projection'
 'Gameplay/test_t3_p3_w22_12.ps1'='managed-projection'
}
$rows=@(foreach ($rel in $paths){
 $status='BLOCKED';$detail='';$code=$null
 try {
   if (!$GameRoot -or !(Test-Path -LiteralPath $GameRoot -PathType Container)){throw 'Explicit existing -GameRoot is required.'}
   $g=(Resolve-Path -LiteralPath $GameRoot).Path
   $managed=Join-Path $g 'EtG_Data/Managed'; $core=Join-Path $g 'BepInEx/core'
   # File presence is a prerequisite only; it does not prove installed ABI compatibility.
   Require-File (Join-Path $managed 'Assembly-CSharp.dll')
   $file=Join-Path $PSScriptRoot $rel;Assert-GateLocalPlainPath $file;Require-File $file
   $argv=@(); $out=Join-Path ([IO.Path]::GetTempPath()) ('etgm-gate-'+[guid]::NewGuid().ToString('N'))
   switch -Wildcard ($rel) {
    '*test_t3_p3_*' {Require-Rsp $g;break}
    '*/test_beam_minor_collision.ps1' {
      foreach($n in '0Harmony','Mono.Cecil','MonoMod.RuntimeDetour','MonoMod.Utils'){Require-File (Join-Path $core ($n+'.dll'))}
      foreach($n in 'UnityEngine','UnityEngine.CoreModule'){Require-File (Join-Path $managed ($n+'.dll'))}
      $argv=@('-GameRoot',$g);break}
    '*/test_past_scene_bursts.ps1' {
      foreach($n in '0Harmony','Mono.Cecil','MonoMod.RuntimeDetour','MonoMod.Utils'){Require-File (Join-Path $core ($n+'.dll'))}
      $argv=@('-GameDirectory',$g,'-OutputDirectory',$out);break}
    '*/test_super_rush_meta_session_return.ps1' {Require-File (Join-Path $core 'Mono.Cecil.dll');$argv=@('-GameDirectory',$g,'-HarmonyDirectory',$core,'-Out',$out);break}
    '*/test_recovery_save_slot.ps1' {
      foreach($n in '0Harmony','Mono.Cecil','MonoMod.RuntimeDetour','MonoMod.Utils'){Require-File (Join-Path $core ($n+'.dll'))}
      foreach($n in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp'){Require-File (Join-Path $PSHOME ($n+'.dll'))}
      $argv=@('-Game',$g,'-RoslynDirectory',$PSHOME,'-Out',$out);break}
    '*/test_plan_539_corpse_projectile.ps1' {Require-CorpseProjectileSource $repo $file;break}
    '*/test_life_orb_release_temp.ps1' {throw 'Full mode requires an independently supplied LifeOrbGunModifier source; GameRoot alone is insufficient.'}
    '*/test_cannonbalrog_smoke.ps1' {throw 'Full fixture requires separate capture, real API, wire and transport inputs and a process/artifact identity fence; not admitted to this unattended gate.'}
    '*/test_raiden_multitarget_beam_options.ps1' {throw 'Current options test requires a repository build output and calls a native wrapper negative control; not admitted to the no-launch gate.'}
    default {throw "No safe binding for $rel"}
   }
   $owned=$null;$pushed=$false
   $oldTemp=$env:TEMP;$oldTmp=$env:TMP;$oldFlag=$env:ETGM_TEST_TEMP_OUTPUT
   try{
     $owned=New-GateScratch
     Push-Location -LiteralPath $repo
     $pushed=$true
     $env:TEMP=$owned.path;$env:TMP=$owned.path;$env:ETGM_TEST_TEMP_OUTPUT='1'
     for($j=0;$j -lt $argv.Count;$j++){if ($argv[$j] -ceq $out){$argv[$j]=Join-Path $owned.path 'output'}}
     $log=@(& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -NonInteractive -File $file @argv 2>&1)
     $code=$LASTEXITCODE
   }finally{
     $env:TEMP=$oldTemp;$env:TMP=$oldTmp;$env:ETGM_TEST_TEMP_OUTPUT=$oldFlag
     try{if($pushed){Pop-Location}}finally{Close-GateScratch $owned}
   }
   if($code -eq 0){
     if ($log -match '^\s*(SKIP(?:PED)?|BLOCKED|NOT[_ ]RUN)\b' -or !($log -match '(?i)\b(PASS(?:ED)?|checks? passed)\b')){$detail='Child exited 0 without unambiguous executed PASS evidence.'}else{$status='PASS'}
   }else{
     $detail=($log|Select-Object -Last 8|Out-String).Trim()
     if($log -match '(?i)cannot find path|could not find (?:file|a part of the path)|no such file|file not found|missing (?:fixture|file|input|assembly)|could not load file or assembly'){$status='BLOCKED'}else{$status='FAIL'}
   }
 }catch{$detail=$_.Exception.Message}
 [pscustomobject]@{path=$rel;status=$status;exitCode=$code;detail=$detail;category=$categories[$rel]}
})
$rows|ConvertTo-Json -Depth 4
if(@($rows|Where-Object status -eq 'FAIL').Count){exit 1}
if(@($rows|Where-Object status -ne 'PASS').Count){exit 2}
exit 0
