#requires -Version 7.0
param([switch]$DropInfoOnly)
# Compare declarations and executable members to the pre-I4 snapshot, then
# compile only the ten life-cycle containers and a real reset, in memory.
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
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
# Compare non-extracted members using the original I4 token-for-token gate.
# The four intentionally different bodies are projected only after checking their
# exact new adapters and executing both complete production source pairs.
function ConvertFrom-W705DropInfo([string]$binding) {
    $baseline='6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd:src/Gameplay/ItemsAndOther/UI/EtgMultiplayerDropInfoText.cs'
    $oldText=@(git -C $repo cat-file blob $baseline) -join [char]10
    if($LASTEXITCODE){throw "Missing W7-05 predecessor"}
    $marker='        // Toggle binding and drawing stay on the plugin.'
    if(([regex]::Matches($binding,[regex]::Escape($marker))).Count -ne 1){throw "Missing W7-05 binding boundary"}
    $prefix=$binding.Substring(0,$binding.IndexOf($marker,[StringComparison]::Ordinal))+"    }"+[char]10+"}"
    $idx=New-TestInputIndex -VirtualSource @(@{Path='pre.cs';Text=$oldText},@{Path='binding.cs';Text=$prefix})
    $pre,$live=foreach($tree in $idx.Compilation.SyntaxTrees){
        $tree.GetRoot().DescendantNodes().Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})
    }
    $factory='private static DropInfoTextDocument CreateDropInfoTextBuiltin(bool english){DropInfoTextDocument doc=new DropInfoTextDocument();doc.version=1;'
    $neutral='styleSeparator','ellipsis','qualityKeys','styleKeys','classKeys','currencyKeys'
    foreach($field in 'title','qualityLabel','styleLabel','styleSeparator','cycleHint','ellipsis','qualityKeys','qualityTexts','styleKeys','styleTexts','ownerPendingShare','ownerMineShared','ownerSharedAnyone','ownerTeammate','ownerMine','labels','classKeys','classTexts','currencyKeys','currencyTexts'){
        $method=$field.Substring(0,1).ToUpperInvariant()+$field.Substring(1)
        $arg=if($field -cnotin $neutral){'english'}else{''}
        $factory+="doc.$field=DropInfoText.$method($arg);"
    }
    $adapters=[ordered]@{
        DropInfoTextBuiltinChinese='private static DropInfoTextDocument DropInfoTextBuiltinChinese(){if(dropInfoTextBuiltin==null)dropInfoTextBuiltin=CreateDropInfoTextBuiltin(false);return dropInfoTextBuiltin;}'
        DropInfoTextBuiltinEnglish='private static DropInfoTextDocument DropInfoTextBuiltinEnglish(){if(dropInfoTextBuiltinEn==null)dropInfoTextBuiltinEn=CreateDropInfoTextBuiltin(true);return dropInfoTextBuiltinEn;}'
        CreateDropInfoTextBuiltin=$factory+'return doc;}'
        DropInfoTextOr='private static string DropInfoTextOr(string custom,string fallback){return DropInfoText.TextOr(custom,fallback);}'
        DropInfoTextLabel='private string DropInfoTextLabel(DropInfoLabel label){return DropInfoText.Label(DropInfoTextCurrent().labels,(int)label,DropInfoTextBuiltin().labels);}'
    }
    # Fail before projecting anything if live localized content or behavior differs.
    & (Join-Path $PSScriptRoot '../Gameplay/test_t3_p3_w7_05.ps1') | Out-Host
    $edits=@(foreach($name in $adapters.Keys){
        $method=@($live.Members | Where-Object {$_.Identifier.ValueText -ceq $name})
        if($method.Count -ne 1 -or ($method[0].ToString() -creplace '\s+','') -cne ($adapters[$name] -creplace '\s+','')){throw "Unexpected W7-05 adapter: $name"}
        $old=@($pre.Members | Where-Object {$_.Identifier.ValueText -ceq $name})
        if($name -ceq 'CreateDropInfoTextBuiltin' -and $old.Count -eq 0){$value=''}
        elseif($name -cne 'CreateDropInfoTextBuiltin' -and $old.Count -eq 1){$value=$old[0].ToString()}
        else{throw "Unexpected W7-05 baseline: $name"}
        [pscustomobject]@{Start=$method[0].Span.Start; Length=$method[0].Span.Length; Value=$value}
    })
    foreach($edit in $edits|Sort-Object Start -Descending){
        $prefix=$prefix.Remove($edit.Start,$edit.Length).Insert($edit.Start,$edit.Value)
    }
    $prefix
}
function Test-I4([switch]$Historical) {
if (!$Historical) { $sourceFiles = @(Get-EtgmSourceFile (Join-Path $repo 'src')) }
$probe=@'
using System;
using System.Collections.Generic;
using System.Reflection;
public sealed class I4Probe {
    class LocalDrop {} class PendingDrop {}
    class EtgMultiplayerHeartStorageWire { public const int StorageSingleSize=32, MaxSlots=4, MaxHalfHearts=20; }
    class SharedKeyBottleBook {} class EmptyBottleItem {} class SharedKeyOrder {} class Transform {}
    struct SharedKeyPacket {} struct SharedKeyPurchase {}
    class SharedKeyStock {} class Dungeon {} class SecretFloorInteractableController {} struct SharedKeyAvailability {}
    enum KeyCode { None } class GameUIRoot {} class dfLabel {} class dfSprite {}
    class GameManager { public enum LevelOverrideState { None } }
    class PlayerStatsWire { public const int StatIndexCount=8; }
    class VitalsEquipmentWire { public struct EncodedText {} }
    const int MaxPeers=3;
'@
if (!$Historical) {
    # Only construction and ownership of these collaborators are under test here.
    # Use their actual instance state/initializers; never execute engine scanning or network code.
    $probe='using EtgMultiplayer;'+[Environment]::NewLine+$probe
    $dep='namespace EtgMultiplayer {'
    foreach($pair in @(@('EtgMultiplayerCurrencyClaims.cs','CurrencyClaimCoordinator'),@('EtgMultiplayerPickupSources.cs','NativePickupSourceScanner'),@('EtgMultiplayerSharedPickupSpawnScopeCore.cs','SharedPickupSpawnScopeCore'))){
        $f=@($sourceFiles|Where-Object Name -ceq $pair[0]);if($f.Count -ne 1){throw "Missing dependency $($pair[0])"}
        $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($f[0].FullName)).GetRoot()
        $cl=@($t.DescendantNodes()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $pair[1]})
        if($cl.Count -ne 1){throw "Missing dependency owner $($pair[1])"}
        if($pair[1] -ceq 'SharedPickupSpawnScopeCore'){$dep+=$cl[0].ToString(); continue}
        $members=@($cl[0].Members|Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.Text -notcontains 'static' -and $_.Modifiers.Text -notcontains 'const') -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] -or $_.Identifier.ValueText -ceq 'PickupShareInputLatchCore'
        })
        $dep+='internal sealed class '+$pair[1]+' {'+[Environment]::NewLine+($members.ForEach({$_.ToString()}) -join [Environment]::NewLine)+[Environment]::NewLine+'}'
    }
    $dep+='}'
}
$total=0
for($i=0;$i -lt $names.Count;$i++){
    $name=$names[$i]
    if($DropInfoOnly -and $name -cne 'DropInfoText'){continue}
    $path="src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $box=$name+'LocalState'
    $prefix=$box.Substring(0,1).ToLowerInvariant()+$box.Substring(1)
    if (!$Historical) {
        # Locate the actual production owner, even when it moved to another domain/file.
        $hits=@($sourceFiles | Select-String -Pattern ('\bclass\s+'+[regex]::Escape($box)+'\b') | Select-Object -ExpandProperty Path -Unique)
        if ($hits.Count -ne 1) {throw "Expected one production owner of $box"}
        $unit=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($hits[0])).GetRoot()
        $state=@($unit.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $box})
        if($state.Count -ne 1){throw "Missing ownership container $box"}
        $owner=$state[0].Parent
        $ref=@(Fields $owner | Where-Object Name -ceq $prefix)
        if($ref.Count-ne 1 -or $ref[0].Field.Modifiers.Text -notcontains 'readonly'){throw "Missing readonly ownership for $box"}
        $probe+=[char]10+$state[0].ToString()+[char]10+$ref[0].Field.ToString()
        if($name -ceq 'ConsumablesHud'){
            $reset=@($owner.Members|Where-Object {$_.Identifier.ValueText -ceq 'ResetConsumablesHudSession'})
            if($reset.Count -ne 1){throw 'Missing HUD reset'}
            $probe+=[char]10+$reset[0].ToString()
        }
        $total++
        continue
    }
    $old=git -C $repo show "$base$([char]58)$path"
    if($LASTEXITCODE){throw "Missing baseline: $path"}
    if($Historical){
        $snapshot=git -C $repo show "ac2ac2143113a650751ae152c129841ad94aa7e5:$path"
        if($LASTEXITCODE){throw "Missing I4 snapshot: $path"}
        $current=$snapshot -join [char]10
    }
    else {
        $leaf=if($name -ceq 'DropInfoText'){'EtgMultiplayerDropInfoToggle.cs'}else{"EtgMultiplayer$name.cs"}
        $found = @($sourceFiles | Where-Object Name -ieq $leaf)
        if ($found.Count -ne 1) { throw "Expected one EtgMultiplayer$name.cs in src, found $($found.Count)" }
        $current=[IO.File]::ReadAllText((Get-TestInputPlainItem $found[0].FullName).FullName)
    }
    if(!$Historical -and $name -ceq 'DropInfoText'){
        . (Join-Path $PSScriptRoot '../Gameplay/helpers/DropInfoProjection.ps1') -HelpersOnly
        $current=ConvertFrom-W705DropInfo ((Get-W1009Parts $repo).Old)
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
if($DropInfoOnly){
    if($Historical -and ($total -ne 6 -or $inside.Count -ne 14)){throw 'I4 focused DropInfo field totals'}
    $probe+=@'
    public static void Check() {
        var a=new I4Probe(); var b=new I4Probe();
        if(a.dropInfoTextLocalState==null || b.dropInfoTextLocalState==null ||
           Object.ReferenceEquals(a.dropInfoTextLocalState,b.dropInfoTextLocalState)) throw new Exception("alias");
        a.dropInfoTextLocalState.dropInfoTextGeneration=5;
        if(b.dropInfoTextLocalState.dropInfoTextGeneration!=0) throw new Exception("generation alias");
    }
}
'@
    $type=if($Historical){'HistoricalI4DropInfoProbe'}else{'CurrentI4DropInfoProbe'}
    if(!$Historical){$probe += [Environment]::NewLine + $dep}; Add-Type -TypeDefinition ($probe.Replace('I4Probe',$type)) -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
    ($type -as [type])::Check()
    "PASS focused DropInfo ownership, isolated generation (historical=$Historical)"
    return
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
        // Mutate a real scalar in each holder on one instance; the other's corresponding
        // value must remain unchanged. This tests ownership, not a frozen layout total.
        foreach(var f in typeof(I4Probe).GetFields(BindingFlags.Instance|BindingFlags.NonPublic)) {
            object x=f.GetValue(a), y=f.GetValue(b); bool exercised=false;
            foreach(var child in f.FieldType.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)) {
                if(child.IsInitOnly || child.IsLiteral) continue;
                object prev=child.GetValue(x), witness=child.GetValue(y); object changed;
                if(child.FieldType==typeof(int)) changed=unchecked((int)prev+1);
                else if(child.FieldType==typeof(long)) changed=unchecked((long)prev+1L);
                else if(child.FieldType==typeof(uint)) changed=unchecked((uint)prev+1U);
                else if(child.FieldType==typeof(float)) changed=(float)prev+1f;
                else if(child.FieldType==typeof(bool)) changed=!(bool)prev;
                else continue;
                child.SetValue(x,changed);
                if(!Object.Equals(child.GetValue(y),witness)||!Object.Equals(child.GetValue(x),changed))
                    throw new Exception("mutation alias: "+f.Name+"."+child.Name);
                child.SetValue(x,prev); exercised=true; break;
            }
            if(!exercised) throw new Exception("missing ownership witness: "+f.Name);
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
    $probe += [Environment]::NewLine + $dep; Add-Type -TypeDefinition ($probe.Replace('I4Probe','I4P1Probe')) -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
    if($total -ne 10 -or [I4P1Probe]::Check() -lt 10){throw 'Current ownership/isolation contract failed'}
    'PASS current: 10 separately allocated containers, live defaults, independent references and production HUD reset'
    return
}
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
if([I4Probe]::Check() -ne 153 -or $total -ne 141){throw 'Totals'}
'PASS I4: 284 -> 141, 153 moved, 10 isolated boxes; defaults, HUD reset and member equivalence'
}
Test-I4 -Historical
Test-I4
