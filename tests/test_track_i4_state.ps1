#requires -Version 7.0
# Compare declarations and executable members to the pre-I4 snapshot, then
# compile only the ten life-cycle containers and a real reset, in memory.
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
. (Join-Path $repo 'tools/test_input_index.ps1')
$base='1b027e63a72b1bab89e6667cbef46b4bd95c7b20'
$names='Pickups','HeartStorage','Magnificence','SharedKeys','CoinAttract','PickupHighlight','DropInfoText','ConsumablesHud','Stats','Vitals'
$counts=65,32,38,20,12,22,19,15,36,25
$moved=26,19,16,10,10,13,14,15,21,9
function Fields($type) {
    foreach($field in $type.Members) {
        if ($field -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $field.Modifiers.Text -contains 'static' -or $field.Modifiers.Text -contains 'const') { continue }
        foreach($v in $field.Declaration.Variables) {
            [pscustomobject]@{Name=$v.Identifier.ValueText; Decl="$($field.Declaration.Type) $($v.DescendantTokens().Text -join ' ')"; Field=$field}
        }
    }
}
function Members($type,$box,$prefix) {
    foreach($m in $type.Members) {
        if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
           $m.Modifiers.Text -notcontains 'static' -and $m.Modifiers.Text -notcontains 'const'){continue}
        if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $m.Identifier.ValueText -ceq $box){continue}
        $m.ToString().Replace($prefix+'.','').Replace([string][char]13,'')
    }
}
# Reverse only Q2's declaration, scan reset and eight log reads for the I4/P1 gate.
function ConvertFrom-Q2Highlight([string]$source) {
    $lf=[char]10
    $source=$source.Replace([string][char]13,'')
    $owner='private readonly PickupHighlightScanCore pickupHighlightScanCore = new PickupHighlightScanCore();'
    $init="float reach = PickupHighlightRadius * PickupHighlightRadius;$lf            int hits = 0;"
    $expected="pickupHighlightScanCore.BeginScan();$lf            $init"
    $prior="pickupHighlightDebrisSeen = 0;$lf            pickupHighlightScans++;$lf            $init" +
        "$lf            pickupHighlightGroundSeen = pickupHighlightPedestalSeen = pickupHighlightShopSeen = 0;" +
        "$lf            pickupHighlightPedestalHits = pickupHighlightShopHits = pickupHighlightChildGunHits = 0;"
    $edits=[ordered]@{ $owner='private long pickupHighlightScans, pickupHighlightDebrisSeen;'; $expected=$prior }
    $keys=[ordered]@{ scans='Scans'; debris='DebrisSeen'; srcGround='GroundSeen'; srcPedestal='PedestalSeen';
        srcShop='ShopSeen'; hitPedestal='PedestalHits'; hitShop='ShopHits'; hitChildGun='ChildGunHits' }
    foreach($key in $keys.Keys){
        $prefix='+ " '+$key+'=" + pickupHighlight'
        $edits[$prefix+'ScanCore.'+$keys[$key]]=$prefix+$keys[$key]
    }
    foreach($from in $edits.Keys){
        if([regex]::Matches($source,[regex]::Escape($from)).Count -ne 1){throw "Unexpected Q2 projection site: $from"}
        $source=$source.Replace($from,$edits[$from])
    }
    return $source
}
function Test-I4([switch]$Historical) {
if (!$Historical) { $sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../src')) }
$probe=@'
using System;
using System.Collections.Generic;
using System.Reflection;
public sealed class I4Probe {
    class LocalDrop {} class PendingDrop {}
    class EtgMultiplayerHeartStorageWire { public const int StorageSingleSize=32, MaxSlots=4, MaxHalfHearts=20; }
    class SharedKeyBottleBook {} class EmptyBottleItem {} class SharedKeyOrder {} class Transform {}
    class SharedKeyStock {} class Dungeon {} class SecretFloorInteractableController {} struct SharedKeyAvailability {}
    enum KeyCode { None } class GameUIRoot {} class dfLabel {} class dfSprite {}
    class GameManager { public enum LevelOverrideState { None } }
    class PlayerStatsWire { public const int StatIndexCount=8; }
    class VitalsEquipmentWire { public struct EncodedText {} }
    const int MaxPeers=3;
'@
$total=0
for($i=0;$i -lt $names.Count;$i++){
    $name=$names[$i]
    $path="src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $box=$name+'LocalState'
    $prefix=$box.Substring(0,1).ToLowerInvariant()+$box.Substring(1)
    $old=git -C $repo show "$base$([char]58)$path"
    if($LASTEXITCODE){throw "Missing baseline: $path"}
    if($Historical){
        $snapshot=git -C $repo show "ac2ac2143113a650751ae152c129841ad94aa7e5:$path"
        if($LASTEXITCODE){throw "Missing I4 snapshot: $path"}
        $current=$snapshot -join [char]10
    }
    else {
        $found = @($sourceFiles | Where-Object Name -ieq "EtgMultiplayer$name.cs")
        if ($found.Count -ne 1) { throw "Expected one EtgMultiplayer$name.cs in src, found $($found.Count)" }
        $current=[IO.File]::ReadAllText((Get-TestInputPlainItem $found[0].FullName).FullName)
    }
    if(!$Historical -and $name -ceq 'PickupHighlight'){
        'Q2: reverse-projecting PickupHighlight for historical I4+P1 totals'
        $current=ConvertFrom-Q2Highlight $current
    }
    $extra=0
    if(!$Historical){$extra=[int](@{Stats=13;Magnificence=8;HeartStorage=7}[$name])}
    $sources=@(
        @{Path='old.cs';Text=($old -join [char]10)}
        @{Path='new.cs';Text=$current}
    )
    $idx=New-TestInputIndex -VirtualSource $sources
    $before,$after=foreach($tree in $idx.Compilation.SyntaxTrees){
        $tree.GetRoot().DescendantNodes().Where({
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
    }
    $state=$after.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $box})
    if($state.Count -ne 1 -or ($state[0].Modifiers.Text -join ' ') -cne 'private sealed'){throw "Bad box $name"}
    $oldFields=@(Fields $before)
    $newFields=@(Fields $after)
    $inside=@(Fields $state[0])
    $ref=@($newFields | Where-Object Name -CEQ $prefix)
    if($ref.Count -ne 1 -or $ref[0].Field.ToString() -cne "private readonly $box $prefix = new $box();"){throw "Bad reference $box"}
    if($oldFields.Count -ne $counts[$i] -or $inside.Count -ne ($moved[$i]+$extra) -or
        $newFields.Count -ne ($counts[$i]-$moved[$i]-$extra+1)){throw "Bad counts $name"}
    foreach($pair in @(@{Fields=$inside;Moved=$true},@{Fields=@($newFields|Where-Object Name -CNE $prefix);Moved=$false})){
        $expected=@($oldFields|Where-Object {($inside.Name -ccontains $_.Name) -eq $pair.Moved})
        if(($expected.Decl -join '|') -cne ($pair.Fields.Decl -join '|')){throw "Field type, order or initializer changed: $name"}
        for($k=0;$k -lt $expected.Count;$k++){
            $mods=$expected[$k].Field.Modifiers.Text -join ' '
            if($pair.Moved){
                if(!$mods.StartsWith('private')){throw "Non-private field $name"}
                $mods=$mods.Replace('private','public')
            }
            if($mods -cne ($pair.Fields[$k].Field.Modifiers.Text -join ' ')){throw "Modifiers changed $name"}
        }
    }
    if(((Members $before $box $prefix) -join '|') -cne ((Members $after $box $prefix) -join '|')){throw "Behavior changed $name"}
    $probe+=[char]10+$state[0].ToString()+[char]10+$ref[0].Field.ToString()
    if($name -eq 'ConsumablesHud'){
        $reset=$after.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ResetConsumablesHudSession'})
        $probe+=[char]10+$reset[0].ToString()
    }
    $total+=$newFields.Count
    "$name $($oldFields.Count) -> $($newFields.Count) moved=$($inside.Count)"
}
$probe+=@'
    public static int Check() {
        var a=new I4Probe(); var b=new I4Probe(); int fields=0;
        foreach (var f in typeof(I4Probe).GetFields(BindingFlags.Instance|BindingFlags.NonPublic)) {
            object x=f.GetValue(a), y=f.GetValue(b);
            if (x==null || y==null || Object.ReferenceEquals(x,y)) throw new Exception(f.Name);
            foreach (var child in f.FieldType.GetFields()) {
                fields++;
                object v=child.GetValue(x), w=child.GetValue(y);
                if (v!=null && !child.FieldType.IsValueType && child.FieldType!=typeof(string)
                    && Object.ReferenceEquals(v,w)) throw new Exception(child.Name);
            }
        }
        var h=a.consumablesHudLocalState;
        if (!h.consumablesHudCoinLabelVisible || !h.consumablesHudCoinSpriteVisible ||
            h.consumablesHudFoyerSince!=-1f || a.statsLocalState.statsFloor!=-1 ||
            a.heartStorageLocalState.heartMirrorWritten!=-1) throw new Exception("defaults");
        h.consumablesHudCached=true;
        h.consumablesHudActedFrames=7;
        h.consumablesHudCachedLabel=new dfLabel();
        b.consumablesHudLocalState.consumablesHudActedFrames=9;
        a.ResetConsumablesHudSession();
        if (h.consumablesHudCached || h.consumablesHudActedFrames!=0 || h.consumablesHudCachedLabel!=null ||
            b.consumablesHudLocalState.consumablesHudActedFrames!=9) throw new Exception("reset/isolation");
        return fields;
    }
}
'@
if(!$Historical){
    Add-Type -TypeDefinition ($probe.Replace('I4Probe','I4P1Probe')) -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
    if([I4P1Probe]::Check() -ne 181 -or $total -ne 113){throw 'Totals after P1'}
    'PASS I4+P1: 284 -> 113, 181 moved, 10 isolated boxes; defaults, HUD reset and member equivalence'
    return
}
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
if([I4Probe]::Check() -ne 153 -or $total -ne 141){throw 'Totals'}
'PASS I4: 284 -> 141, 153 moved, 10 isolated boxes; defaults, HUD reset and member equivalence'
}
Test-I4 -Historical
Test-I4
