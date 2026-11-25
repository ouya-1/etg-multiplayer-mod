#requires -Version 7.0
param([Parameter(Mandatory)][string]$SourceDirectory,[Parameter(Mandatory)][string]$OutputDirectory,
 [string]$GameDirectory='C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
 [ValidateSet('none','missing-input-hook','missing-stop-retry','missing-queued-gate')][string]$NegativeControl='none',[switch]$CompileOnly)
$ErrorActionPreference='Stop';. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$source=(Resolve-Path -LiteralPath $SourceDirectory).Path;$core=Join-Path $GameDirectory 'BepInEx/core';$run=New-OfflineFixture $OutputDirectory 'etgm-r13-pet-'
$result=[ordered]@{issue=251;status='INCOMPLETE';source=$source;compileExit=$null;behavior='NOT_RUN';nativeIl='NOT_RUN';nativeExecution=$false;negativeControl=$NegativeControl;window='NOT_USED';scope='Whole current CompanionPetting/PetWire/ProjectileWire execute against CLR boundary stubs. Actual request, owner start, host relay, client receive, retry and stop methods execute through a queued transport substitute. Unity presentation methods and Harmony are stubs; input eligibility is a separate passive IL/source review, not actual native input. Native Assembly-CSharp is read only by Cecil, never executed. No game/network/pixels acceptance.'}
$failure=$null
try {
 $pettingPath=Join-Path $source 'EtgMultiplayerCompanionPetting.cs';$petting=[IO.File]::ReadAllText($pettingPath)
 if($NegativeControl -eq 'missing-input-hook'){$anchor='if (Equals(instruction.operand, enemies))';if(([regex]::Matches($petting,[regex]::Escape($anchor))).Count -ne 1){throw 'Input transpiler mutation anchor mismatch'};$petting=$petting.Replace($anchor,'if (false)')}
 if($NegativeControl -eq 'missing-stop-retry'){$anchor='SendCompanionPet(local.Frame);';$matches=[regex]::Matches($petting,[regex]::Escape($anchor));if($matches.Count -ne 2){throw 'Stop retry mutation anchor mismatch'};$position=$matches[1].Index;$petting=$petting.Remove($position,$anchor.Length)}
 if($NegativeControl -eq 'missing-queued-gate'){$anchor=' || (bool)CompanionPetQueuedAnimation.GetValue(local.Player)';if(-not $petting.Contains($anchor)){throw 'Queued gate mutation anchor mismatch'};$petting=$petting.Replace($anchor,'')}
 $product=Join-Path $run.Scratch 'EtgMultiplayerCompanionPetting.cs';[IO.File]::WriteAllText($product,$petting)
 $files=@($product,(Join-Path $source 'EtgMultiplayerCompanionPetWire.cs'),(Join-Path $source 'EtgMultiplayerProjectileWire.cs'),(Join-Path $PSScriptRoot 'CompanionPettingStubs.cs'),(Join-Path $PSScriptRoot 'CompanionPettingTests.cs'))
 $framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319';$csc=Join-Path $framework 'csc.exe';$exe=Join-Path $run.Scratch 'CompanionPettingFixture.exe'
 $args=@('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5','-main:CompanionPettingEntry',('-out:'+$exe),('-r:'+ (Join-Path $core 'Mono.Cecil.dll')),('-r:'+ (Join-Path $framework 'System.dll')),('-r:'+ (Join-Path $framework 'System.Core.dll')))+$files
 $compile=Invoke-OfflineFixtureProcess $run $csc $args 'compile';$result.compileExit=$compile.ExitCode;if($compile.ExitCode -ne 0){$compile.Text|Write-Output;throw 'Petting fixture compile failed'};$result.status='COMPILED_ONLY'
 if(-not $CompileOnly){$il=Invoke-OfflineFixtureProcess $run $exe @($core,'il',(Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll')) 'native-il';$result.nativeIl=if($il.ExitCode -eq 0 -and $il.Text.Contains('NATIVE_IL_COMPLETE')){'MATCH_STATIC_ONLY'}else{'FAILED'};if($result.nativeIl -eq 'FAILED'){$il.Text|Write-Output;throw 'Passive native IL review failed'}
  $behavior=Invoke-OfflineFixtureProcess $run $exe @($core,'behavior',$NegativeControl) 'behavior';$result.behaviorExit=$behavior.ExitCode;$behavior.Text|Write-Output
  if(-not $behavior.Text.Contains('COMPANION_PETTING_COMPLETE')){throw 'Behavior fixture incomplete'}
  if($NegativeControl -eq 'none'){if($behavior.ExitCode -ne 0){throw 'Behavior fixture failed'};$result.behavior='PASS_OFFLINE_ONLY';$result.status='PASS_OFFLINE_ONLY'}
  else{$expected=switch($NegativeControl){'missing-input-hook'{'FAIL actual input transpiler replaces AllEnemies read'}'missing-stop-retry'{'FAIL pending Stop is retried'}'missing-queued-gate'{'FAIL delayed start rejected after queued'}};if($behavior.ExitCode -ne 1 -or -not (($behavior.Text -split '\r?\n') -contains $expected)){throw 'Negative control did not hit targeted assertion'};$result.behavior='EXPECTED_FAILURE';$result.status='NEGATIVE_CONTROL_REFUTED';$result.expectedFailure=$expected}
 }
}catch{$failure=$_;$result.status='FAILED';$result.error=$_.Exception.Message}
finally{try{Remove-OfflineFixtureScratch $run;$result.cleanup='SCRATCH_REMOVED_LOGS_RETAINED'}catch{$result.cleanup='BLOCKED';$result.cleanupReason=$_.Exception.Message};$result|ConvertTo-Json -Depth 6|Set-Content (Join-Path $run.Output 'result.json') -Encoding utf8NoBOM;Write-Output ('PETTING_RESULT '+(Join-Path $run.Output 'result.json'))}
if($failure){throw $failure}
