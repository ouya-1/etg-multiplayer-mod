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
function Require-CorpseProjectileSource([string]$root){
 $relative='decompiled/KilledEnemiesBecomeProjectileModifier.cs'
 $source=Join-Path $root $relative
 # The child uses this same checked-out file, or its linked-main checkout fallback.
 if (!(Test-Path -LiteralPath $source -PathType Leaf)){
   $git=Get-Command git -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
   if ($git){
     $common=@(& $git.Source --no-optional-locks --no-lazy-fetch -c protocol.allow=never -C $root rev-parse --path-format=absolute --git-common-dir 2>$null)
     if ($LASTEXITCODE -eq 0 -and $common.Count -eq 1 -and [IO.Path]::IsPathFullyQualified($common[0])){
       $source=Join-Path (Split-Path -Parent $common[0]) $relative
     }
   }
 }
 if (!(Test-Path -LiteralPath $source -PathType Leaf)){
   throw "Missing input: $relative (worktree or linked main checkout)."
 }
 $item=Get-Item -LiteralPath $source
 if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
     ($item.Directory.Attributes -band [IO.FileAttributes]::ReparsePoint)){
   throw "Linked input is not admitted: $relative"
 }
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
$rows=@(foreach ($rel in $paths){
 $status='BLOCKED';$detail='';$code=$null
 try {
   if (!$GameRoot -or !(Test-Path -LiteralPath $GameRoot -PathType Container)){throw 'Explicit existing -GameRoot is required.'}
   $g=(Resolve-Path -LiteralPath $GameRoot).Path
   $managed=Join-Path $g 'EtG_Data/Managed'; $core=Join-Path $g 'BepInEx/core'
   Require-File (Join-Path $managed 'Assembly-CSharp.dll')
   $file=Join-Path $PSScriptRoot $rel;Require-File $file
   $argv=@(); $out=Join-Path ([IO.Path]::GetTempPath()) ('etgm-gate-'+[guid]::NewGuid().ToString('N'))
   switch -Wildcard ($rel) {
    '*test_t3_p3_*' {Require-Rsp $g;break}
    '*/test_beam_minor_collision.ps1' {
      foreach($n in '0Harmony','Mono.Cecil','MonoMod.RuntimeDetour','MonoMod.Utils'){Require-File (Join-Path $core ($n+'.dll'))}
      foreach($n in 'UnityEngine','UnityEngine.CoreModule'){Require-File (Join-Path $managed ($n+'.dll'))}
      $argv=@('-GameRoot',$g,'-OutputDirectory',$out);break}
    '*/test_past_scene_bursts.ps1' {
      foreach($n in '0Harmony','Mono.Cecil','MonoMod.RuntimeDetour','MonoMod.Utils'){Require-File (Join-Path $core ($n+'.dll'))}
      $argv=@('-GameDirectory',$g,'-OutputDirectory',$out);break}
    '*/test_super_rush_meta_session_return.ps1' {Require-File (Join-Path $core 'Mono.Cecil.dll');$argv=@('-GameDirectory',$g,'-HarmonyDirectory',$core,'-Out',$out);break}
    '*/test_recovery_save_slot.ps1' {
      foreach($n in '0Harmony','Mono.Cecil','MonoMod.RuntimeDetour','MonoMod.Utils'){Require-File (Join-Path $core ($n+'.dll'))}
      foreach($n in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp'){Require-File (Join-Path $PSHOME ($n+'.dll'))}
      $argv=@('-Game',$g,'-RoslynDirectory',$PSHOME,'-Out',$out);break}
    '*/test_plan_539_corpse_projectile.ps1' {Require-CorpseProjectileSource $repo;break}
    '*/test_life_orb_release_temp.ps1' {throw 'Full mode requires an independently supplied LifeOrbGunModifier source; GameRoot alone is insufficient.'}
    '*/test_cannonbalrog_smoke.ps1' {throw 'Full fixture requires separate capture, real API, wire and transport inputs and a process/artifact identity fence; not admitted to this unattended gate.'}
    '*/test_raiden_multitarget_beam_options.ps1' {throw 'Current options test requires a repository build output and calls a native wrapper negative control; not admitted to the no-launch gate.'}
    default {throw "No safe binding for $rel"}
   }
   Push-Location -LiteralPath $repo
   $oldTemp=$env:TEMP;$oldTmp=$env:TMP;$oldFlag=$env:ETGM_TEST_TEMP_OUTPUT
   $fresh=Join-Path ([IO.Path]::GetTempPath()) ('etgm-gate-env-'+[guid]::NewGuid().ToString('N'))
   try{[IO.Directory]::CreateDirectory($fresh)|Out-Null;$env:TEMP=$fresh;$env:TMP=$fresh;$env:ETGM_TEST_TEMP_OUTPUT='1'
   for($j=0;$j -lt $argv.Count;$j++){if ($argv[$j] -ceq $out){$argv[$j]=Join-Path $fresh 'output'}}
   $log=@(& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -NonInteractive -File $file @argv 2>&1);$code=$LASTEXITCODE}finally{$env:TEMP=$oldTemp;$env:TMP=$oldTmp;$env:ETGM_TEST_TEMP_OUTPUT=$oldFlag;Pop-Location}
   if($code -eq 0){
     if ($log -match '^\s*(SKIP(?:PED)?|BLOCKED|NOT[_ ]RUN)\b' -or !($log -match '(?i)\b(PASS(?:ED)?|checks? passed)\b')){$detail='Child exited 0 without unambiguous executed PASS evidence.'}else{$status='PASS'}
   }else{
     $detail=($log|Select-Object -Last 8|Out-String).Trim()
     if($log -match '(?i)cannot find path|could not find (?:file|a part of the path)|no such file|file not found|missing (?:fixture|file|input|assembly)|could not load file or assembly'){$status='BLOCKED'}else{$status='FAIL'}
   }
 }catch{$detail=$_.Exception.Message}
 [pscustomobject]@{path=$rel;status=$status;exitCode=$code;detail=$detail}
})
$rows|ConvertTo-Json -Depth 4
if(@($rows|Where-Object status -eq 'FAIL').Count){exit 1}
if(@($rows|Where-Object status -ne 'PASS').Count){exit 2}
exit 0
