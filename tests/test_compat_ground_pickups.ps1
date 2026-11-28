#requires -Version 7.0
param([string]$SourceRoot=(Split-Path -Parent $PSScriptRoot),[switch]$PreMapBaseline)
$ErrorActionPreference='Stop'
$src=Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
$out=Join-Path $env:TEMP ('etgm-compat-ground-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $out; "output=$out"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'); Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Get-GroundMembers([string]$file,[string[]]$names) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $file)))
    foreach($name in $names){
        $nodes=@($tree.GetRoot().DescendantNodes() | Where-Object { $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and ($_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -contains $name)) })
        if(!$nodes.Count){throw "Product member missing: $file $name"}
        $nodes | ForEach-Object {$_.ToString()}
    }
}
$members=@(Get-GroundMembers 'EtgMultiplayerPickupState.cs' @('PickupState','PassivePickedThisRun','ActivePickedThisRun','EquipmentKind','CapturePickupState','CapturePickupStateCore','EncodePickupState','DecodePickupState'))
if(!$PreMapBaseline){$members+=@(Get-GroundMembers 'EtgMultiplayerPickupState.cs' @('PickupStateEncodedSize','EncodePickupStateCore','DecodePickupStateCore'))}
$members+=@(Get-GroundMembers 'EtgMultiplayerRecoveryState.cs' @('RecoveryEquipment','CaptureRecoveryEquipment','WriteRecoveryEquipment','ReadRecoveryEquipment','RequireRecovery'))
$members+=@(Get-GroundMembers 'EtgMultiplayerPickups.cs' @('BuildPickupMessage','ReadPickupMessage'))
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
$exe=Join-Path $out 'ground.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /codepage:65001 /target:exe "/out:$exe" @sources $old $projection (Join-Path $PSScriptRoot 'CompatGroundPickupTests.cs')
if($LASTEXITCODE){throw 'Ground fixture compilation failed; not a behavioral negative control'}
& $exe; exit $LASTEXITCODE
