#requires -Version 7.0
param([string]$SourceRoot=(Split-Path -Parent $PSScriptRoot),[switch]$PreMapBaseline)
$ErrorActionPreference='Stop'
$src=Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run=New-OfflineFixture '' 'etgm-compat-ground-'
$out=$run.Scratch
try {
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'); Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Get-GroundMembers([string]$file,[string[]]$names,[string]$revision) {
    $text=if($revision){
        $lines=git -C $SourceRoot show "${revision}:src/$file"
        if($LASTEXITCODE){throw "Missing $revision $file"}; $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $src $file)) }
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    foreach($name in $names){
        $nodes=@($tree.GetRoot().DescendantNodes() | Where-Object { $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and ($_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -contains $name)) })
        if(!$nodes.Count){throw "Product member missing: $file $name"}
        $nodes | ForEach-Object {$_.ToString()}
    }
}
$members=@(Get-GroundMembers 'EtgMultiplayerPickupState.cs' @('PickupState','PassivePickedThisRun','ActivePickedThisRun','EquipmentKind','CapturePickupState','CapturePickupStateCore','EncodePickupState','DecodePickupState'))
if(!$PreMapBaseline){$members+=@(Get-GroundMembers 'EtgMultiplayerPickupState.cs' @('PickupStateEncodedSize','EncodePickupStateCore','DecodePickupStateCore'))}
if(Select-String -LiteralPath (Join-Path $src 'EtgMultiplayerPickupState.cs') -Pattern 'static bool TryMetronomeGun\(' -Quiet){
    $members+=@(Get-GroundMembers 'EtgMultiplayerPickupState.cs' @('TryMetronomeGun','TryMetronomeLayout'))
}
# Read actual PR05 bytes rather than guessing the old encoding by stripping newer flags.
$pr05='6c650e7e'
$oldWriter=@(Get-GroundMembers 'EtgMultiplayerPickupState.cs' @('PickupStateEncodedSize','EncodePickupStateCore') $pr05)
$oldWriter+=@(Get-GroundMembers 'EtgMultiplayerPickups.cs' @('BuildPickupMessage') $pr05)
$members+='private static class Pr05 { '+(($oldWriter -join "`n").Replace('Instance.pickupWireMap','Instance.pr05Map').Replace('CompatPickupWireMap','Pr05PickupWireMap'))+' internal static byte[] Drop(PickupState s,Guid owner){return BuildPickupMessage(MsgPickupDrop,17,s,new Vector2(2,3),owner,1);} }'
$members+=@(Get-GroundMembers 'EtgMultiplayerRecoveryState.cs' @('RecoveryEquipment','CaptureRecoveryEquipment','WriteRecoveryEquipment','ReadRecoveryEquipment','RequireRecovery'))
$members+=@(Get-GroundMembers 'EtgMultiplayerPickups.cs' @('BuildPickupMessage','ReadPickupMessage','EquipmentDropAllowedPrefix'))
$members+='private byte[] BuildForGroundTest(byte op,PickupState state,Guid owner){return BuildPickupMessage(op,17,state,new Vector2(2,3),owner,1);}'
$members+='private PickupState ReadForGroundTest(byte[] packet,out int id,out Vector2 pos){return ReadPickupMessage(packet,out id,out pos);}'
$stubs=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EquipmentStatePrimitiveTests.cs'))).GetRoot()
$types=@($stubs.DescendantNodes()|Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Parent.Name.ToString() -ceq 'EtgMultiplayer' -and $_.Identifier.ValueText -cne 'EtgMultiplayerPlugin' }|ForEach-Object {$_.ToString()})
$math=@($stubs.DescendantNodes()|Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'Mathf' })
$projection=Join-Path $out 'Members.cs'; [IO.File]::WriteAllText($projection,('using System; using System.IO; using System.Reflection; using System.Text; using System.Collections.Generic; using UnityEngine; namespace UnityEngine {'+$math[0].ToString()+'} namespace EtgMultiplayer {'+($types -join "`n")+' public partial class EtgMultiplayerPlugin {'+($members -join "`n")+'} }'))
$sources=@('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs')|ForEach-Object {Join-Path $src $_}
if (Test-Path -LiteralPath (Join-Path $src 'EtgMultiplayerRecoveryPickupRefs.cs')) {
    $sources += @('EtgMultiplayerRecoveryPickupRefs.cs','EtgMultiplayerRecoveryPickupState.cs','EtgMultiplayerCompatEquipmentRefs.cs') | ForEach-Object {Join-Path $src $_}
}
$oldMap = & git -C $SourceRoot show '8e05b9e2de4007ff595f0e04eb180fcee3c1f55b:src/EtgMultiplayerCompatWireMap.cs'
if($LASTEXITCODE){throw 'Cannot load the pre-ground-map catalog'}
$old=Join-Path $out 'PreGroundWireMap.cs'; [IO.File]::WriteAllText($old,(($oldMap -join "`n").Replace('CompatPickupWireMap','PreGroundWireMap')))
$untaggedMap = & git -C $SourceRoot show '75d55d77c9ef23a710e101b1b8a4c3ec534bd1ab:src/EtgMultiplayerCompatWireMap.cs'
if($LASTEXITCODE){throw 'Cannot load the external-ID catalog before the directory trailer'}
$withoutStamp=Join-Path $out 'PreStampWireMap.cs'; [IO.File]::WriteAllText($withoutStamp,(($untaggedMap -join "`n").Replace('CompatPickupWireMap','PreStampWireMap')))
$sources+= $withoutStamp
$pr05Map = git -C $SourceRoot show "${pr05}:src/EtgMultiplayerCompatWireMap.cs"
if($LASTEXITCODE){throw 'Cannot load the PR05 directory used by saved ground packets'}
$prior=Join-Path $out 'Pr05PickupWireMap.cs'; [IO.File]::WriteAllText($prior,(($pr05Map -join "`n").Replace('CompatPickupWireMap','Pr05PickupWireMap'))); $sources+=$prior
$exe=Join-Path $out 'ground.exe'
$inputs=@('/nologo','/langversion:5','/codepage:65001','/target:exe',"/out:$exe") + $sources + @($old,$projection,(Join-Path $PSScriptRoot 'CompatGroundPickupTests.cs'))
$compile=Invoke-OfflineFixtureProcess $run "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" $inputs 'compile-ground'
if($compile.ExitCode){throw "Ground fixture compilation failed; not a behavioral negative control:`n$($compile.Text)"}
$test=Invoke-OfflineFixtureProcess $run $exe @() 'exercise-ground'
$test.Text
} finally { Remove-OfflineFixtureScratch $run }
exit $test.ExitCode
