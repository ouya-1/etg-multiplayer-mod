#requires -Version 7.0
param([string]$SourceRoot=(Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference='Stop'
$src=Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
$out=Join-Path $env:TEMP ('etgm-compat-ground-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $out; "output=$out"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'); Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Get-GroundMembers([string]$file,[string[]]$names) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $file)))
    foreach($name in $names){
        $nodes=@($tree.GetRoot().DescendantNodes() | Where-Object { $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -ceq $name })
        if(!$nodes.Count){throw "Product member missing: $file $name"}
        $nodes | ForEach-Object {$_.ToString()}
    }
}
$members=@(Get-GroundMembers 'EtgMultiplayerPickupState.cs' @('PickupState','EncodePickupState','DecodePickupState'))
$members+=@(Get-GroundMembers 'EtgMultiplayerPickups.cs' @('BuildPickupMessage','ReadPickupMessage'))
$members+='private byte[] BuildForGroundTest(byte op,PickupState state,Guid owner){return BuildPickupMessage(op,17,state,new Vector2(2,3),owner,1);}'
$members+='private PickupState ReadForGroundTest(byte[] packet,out int id,out Vector2 pos){return ReadPickupMessage(packet,out id,out pos);}'
$projection=Join-Path $out 'Members.cs'; [IO.File]::WriteAllText($projection,('using System; using System.IO; using System.Text; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+($members -join "`n")+'} }'))
$sources=@('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs')|ForEach-Object {Join-Path $src $_}
$exe=Join-Path $out 'ground.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /codepage:65001 /target:exe "/out:$exe" @sources $projection (Join-Path $PSScriptRoot 'CompatGroundPickupTests.cs')
if($LASTEXITCODE){throw 'Ground fixture compilation failed; not a behavioral negative control'}
& $exe; exit $LASTEXITCODE
