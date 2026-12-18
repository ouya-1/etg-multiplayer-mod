#requires -Version 7.0
# I5: check the actual declarations and every method (including cleanup) against the
# frozen pre-move source. Compile only the boxes and selected reset paths in memory.
. (Join-Path $PSScriptRoot 'test_t3_p3_w7_09.ps1') -ProjectionOnly
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../src'))
$repo = Split-Path -Parent $PSScriptRoot
$cases = [ordered]@{
    ScarfMesh = 21,21; Outlines = 25,22; MinimapDockTooltip = 15,15
    BrowserUi = 26,8; Minimap = 12,10; FoyerBossRush = 14,10
    PlayerBurnBurst = 19,18; PlayerDownwellAfterImage = 16,10; PlayerCheese = 15,10
    PlayerItemPoof = 18,12; PlayerRageFace = 10,4; PlayerCardboard = 7,7
}
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function ParsePlugin([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "$errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.Text -ceq 'EtgMultiplayerPlugin'
    })
    if ($types.Count -ne 1) { throw "Plugin count: $($types.Count)" }
    $types[0]
}
function Fields($cls) {
    foreach ($field in $cls.Members) {
        if ($field -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
        if ($field.Modifiers.ToString() -match 'static|const') { continue }
        foreach ($var in $field.Declaration.Variables) {
            [pscustomobject]@{
                Name = $var.Identifier.Text
                Type = $field.Declaration.Type.ToString()
                Mods = $field.Modifiers.ToString()
                Init = [string]$var.Initializer
                Source = $field.ToString()
            }
        }
    }
}
function Signature($fields) {
    foreach ($f in $fields) { "$($f.Mods.Replace('internal','private')) $($f.Type) $($f.Name) $($f.Init)" }
}
function Behavior($cls, $skip, $prefix) {
    foreach ($member in $cls.Members) {
        if ($member -eq $skip) { continue }
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $member.Modifiers.ToString() -notmatch 'static|const') { continue }
        $member.ToString().Replace($prefix, '')
    }
}
# Replay only the reviewed owner-migration hunks backwards, in memory. Compare each
# live postimage before replacing it: neither the working copy nor a moving HEAD
# supplies expected code. All other live lines remain for the original differential.
function Project-PriorOwners([string]$root,[string]$file,[string]$source) {
    $path=[IO.Path]::GetRelativePath($root,$file).Replace('\','/')
    $delta=@(git --no-optional-locks -C $root diff --no-ext-diff --no-textconv --no-color --unified=0 380f8a1a 57ca09e67 -- $path)
    if ($LASTEXITCODE) {throw "Cannot inspect owner migration: $path"}
    $changes=@(); $h=$null
    foreach ($line in $delta) {
        if ($line -cmatch '^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@') {
            $n=if($Matches[2] -eq '0'){[int]$Matches[1]}else{[int]$Matches[1]-1}
            $h=@{At=$n; Before=[Collections.Generic.List[string]]::new(); After=[Collections.Generic.List[string]]::new()}
            $changes+=,$h
        } elseif($h -and $line.StartsWith('+')) {$h.After.Add($line.Substring(1))}
        elseif($h -and $line.StartsWith('-')) {$h.Before.Add($line.Substring(1))}
    }
    $lines=[Collections.Generic.List[string]]::new([string[]]($source.Replace([string][char]13,'').Split([char]10)))
    for($k=$changes.Count-1;$k -ge 0;$k--) {
        $h=$changes[$k]
        for($j=0;$j -lt $h.After.Count;$j++) {
            if($lines[$h.At+$j] -cne $h.After[$j]) {throw "Owner migration changed: ${path}:$($h.At+$j+1)"}
        }
        $lines.RemoveRange($h.At,$h.After.Count); $lines.InsertRange($h.At,$h.Before)
    }
    $lines -join [char]10
}
# Check the bodies of out-of-file owners too, not only the new call sites.
function Confirm-Core([string]$root,$files,[string]$leaf,[string]$type) {
    $f=@($files | Where-Object Name -ceq $leaf); if($f.Count -ne 1){throw "Missing $leaf"}
    $path=[IO.Path]::GetRelativePath($root,$f[0].FullName).Replace('\','/')
    $pin=@(git --no-optional-locks -C $root show "57ca09e67:$path"); if($LASTEXITCODE){throw "Missing pinned $path"}
    $code=@(($pin -join [char]10),([IO.File]::ReadAllText($f[0].FullName).Replace([string][char]13,'')))
    $nodes=@(foreach($s in $code) {
        $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s)
        $m=@($t.GetRoot().DescendantNodes() | Where-Object {$_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.Text -ceq $type})
        if($m.Count -ne 1){throw "Missing $type in $path"}; $m[0].ToString()
    })
    if($nodes[0] -cne $nodes[1]) {throw "Core implementation drift: $type"}
}
foreach($pair in @(
    @('EtgMultiplayerPlayerPresentation.cs','PlayerOutlineColdFrameMarkerCore'),
    @('EtgMultiplayerBossRoomViewLeaseCore.cs','BossRoomViewLeaseCore'),
    @('EtgMultiplayerGunSoulResetOwnershipCore.cs','GunSoulResetOwnershipCore'))) {
    Confirm-Core $repo $sourceFiles $pair[0] $pair[1]
}
$projection = @()
$totalBefore = $totalAfter = $totalMoved = 0
foreach ($name in $cases.Keys) {
    $relative = "src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $original = git -C $repo show "1b027e63:$relative"
    if ($LASTEXITCODE) { throw "Missing baseline for $name" }
    $old = ParsePlugin ($original -join "`n")
    $found = @($sourceFiles | Where-Object Name -ieq "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Expected one EtgMultiplayer$name.cs in src, found $($found.Count)" }
    $src=[IO.File]::ReadAllText($found[0].FullName)
    if ($name -ceq 'Outlines') { $src=Get-W709PriorOutlines $src }
    $live=ParsePlugin $src
    $priorOwners = $src
    if ($name -ceq 'BrowserUi') {
        # Only the reviewed namespace qualification is reversible. All identifiers,
        # arguments, bodies and their order still face the frozen I5 comparison.
        $metric = '\b(Lobby(?:TopActionY|ScreenScale|TextScale|Margin|Gap|Row|Action))\b'
        if ([regex]::IsMatch($src, '(?<!LobbyMetrics\.)' + $metric)) { throw 'BrowserUi metric not owned by LobbyMetrics' }
        $priorOwners = [regex]::Replace($src, '\bLobbyMetrics\.' + $metric, '$1')
    }
    $new=ParsePlugin (Project-PriorOwners $repo $found[0].FullName $priorOwners)
    if($name -ceq 'FoyerBossRush'){
        $core=$live.Members | Where-Object {$_.Identifier.Text -ceq 'FoyerRushPlatformCore'}
        $owner=$live.Members | Where-Object {$_.Kind() -eq 'FieldDeclaration' -and $_.Declaration.Type.ToString() -ceq 'FoyerRushPlatformCore'}
        $projection += $core.ToString(),$owner.ToString()
    }
    $boxName = $name + 'DisplayState'
    $classes = @($new.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq $boxName
    })
    if ($classes.Count -ne 1 -or $classes[0].Modifiers.ToString() -cne 'private sealed') { throw "$name box" }
    $box = $classes[0]
    $before = @(Fields $old)
    $after = @(Fields $new)
    $packed = @(Fields $box)
    $refs = @($after | Where-Object Type -ceq $boxName)
    if ($refs.Count -ne 1 -or $refs[0].Mods -cne 'private readonly' -or
        $refs[0].Init -cne "= new $boxName()") { throw "$name reference" }
    $field = $refs[0]
    $kept = @($after | Where-Object Name -cne $field.Name)
    if ($before.Count -ne $cases[$name][0] -or $packed.Count -ne $cases[$name][1] -or
        $after.Count -ne $before.Count - $packed.Count + 1) { throw "$name field count" }
    foreach ($m in $box.Members) {
        if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $m.Modifiers.ToString() -notin 'internal','internal readonly') { throw "$name non-state member" }
    }
    $expected = @($before | Where-Object { $_.Name -cin $packed.Name })
    if (@($expected | Where-Object Mods -notmatch '^private( readonly)?$').Count -or
        ((Signature $expected) -join '|') -cne ((Signature $packed) -join '|')) { throw "$name moved declarations" }
    $rest = @($before | Where-Object { $_.Name -cnotin $packed.Name })
    if (((Signature $rest) -join '|') -cne ((Signature $kept) -join '|')) { throw "$name retained declarations" }
    $flat = @(foreach ($f in $after) { if ($f.Name -ceq $field.Name) { $packed } else { $f } })
    $init = @($flat | Where-Object Init | ForEach-Object Name)
    $baselineInit = @($before | Where-Object Init | ForEach-Object Name)
    if (($init -join ',') -cne ($baselineInit -join ',')) { throw "$name initialization order" }
    $prefix = $field.Name + '.'
    if (((Behavior $old $null $prefix) -join '|') -cne ((Behavior $new $box $prefix) -join '|')) {
        throw "$name method, reset, nested type or static change"
    }
    foreach ($member in $new.Members) {
        if ($member -eq $box) { continue }
        foreach ($token in $member.DescendantTokens()) {
            if ($token.ValueText -cin $packed.Name -and
                $token.Parent.Parent.Expression.ToString() -cne $field.Name -and
                !$token.Parent.Parent.Expression.ToString().EndsWith('.' + $field.Name)) {
                throw "$name unqualified reference: $token"
            }
        }
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $member.Identifier.Text -in 'ClearBrowserPresentation','ClearMinimapDockTooltipCache',
                'ClearMinimapDockTooltipIcon','ResetFoyerRushEntry','ReleaseAllScarfMesh') {
            $m=@($live.Members|Where-Object {$_.Identifier.Text -ceq $member.Identifier.Text})
            if($m.Count -ne 1){throw "live method $($member.Identifier)"}
            $projection += $m[0].ToString()
        }
    }
    $projection += $box.ToString(),$field.Source
    $totalBefore += $before.Count; $totalAfter += $after.Count; $totalMoved += $packed.Count
    "$name $($before.Count) -> $($after.Count) moved=$($packed.Count)"
}

# No Unity execution: external types stand in for the native dependencies only.
$stub = @'
using System;
using System.Collections.Generic;
using System.Reflection;
public class Fixture {
    const int MaxPeers = 3, CheeseSuckPoolSize = 8;
    class ScarfMeshView {} struct IdleBroadcastCadence {} struct Vector3 {} class Material {}
    class ScarfMeshWire { public const int VertexCount = 20; }
    struct OutlineBinding {} class PlayerController {} struct Color {} class PassiveItem {}
    class DropInfoRow {} class DropInfoVisualModel {} class DropInfoVisualLayout {}
    class DropInfoHeaderBadgeRect {} class tk2dSpriteCollectionData {} class SettlementIcon {}
    class SteamRoomListing {} class dfLabel {} class dfTextureSprite {} class RoomHandler {}
    class ShortcutElevatorController {} struct PlayerVfxWindow {} struct PeerHandle {}
    class DownwellShadow {} class PlayerDownwellAfterImageWire { public struct Frame {} }
    class tk2dSpriteAnimation {} class tk2dSprite {} class tk2dSpriteAnimator {}
    class PoseBufferSlot { internal PoseBufferSlot(int size) {} }
    class PlayerCheeseWire { public const int StateSize = 64, HeaderSize = 12; }
    class CheeseSuckSlot {} class RageFaceSource {} class CardboardSource {} class CardboardView {}
    bool foyerRushFrozen;
    object foyerRushSelection; class SpeculativeRigidbody {}
    void DestroySettlementTexture(SettlementIcon icon) {}
    void ReleaseScarfMesh(int slot) { throw new Exception("unexpected view"); }
    public static void Run() {
        var a = new Fixture(); var b = new Fixture();
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        int boxes = 0, fields = 0;
        foreach (var f in typeof(Fixture).GetFields(flags)) {
            if (!f.IsInitOnly || f.FieldType.Name == "FoyerRushPlatformCore") continue;
            var x = f.GetValue(a); var y = f.GetValue(b);
            if (x == null || y == null || Object.ReferenceEquals(x,y)) throw new Exception(f.Name);
            boxes++;
            foreach (var part in x.GetType().GetFields(flags)) {
                fields++;
                if (part.IsInitOnly && (part.GetValue(x) == null ||
                    Object.ReferenceEquals(part.GetValue(x), part.GetValue(y)))) throw new Exception(part.Name);
            }
        }
        if (boxes != 12 || fields != 147) throw new Exception("projected field count");
        var tip = a.minimapDockTooltipDisplayState;
        if (tip.minimapDockTooltipSignature != -1 || tip.minimapDockTooltipHeaderWidth != -1f ||
            tip.minimapDockTooltipIconSpriteId != -1 || tip.minimapDockTooltipHeaderDisplayName != "" ||
            a.playerCheeseDisplayState.cheeseSuckSpawnFrame != -1 ||
            !a.foyerBossRushDisplayState.lastHostShortcutDirRight ||
            a.playerDownwellAfterImageDisplayState.downwellDue.Capacity != 8) throw new Exception("defaults");
        tip.minimapDockTooltipSignature = 8;
        tip.minimapDockTooltipHeaderBadges.Add(new DropInfoHeaderBadgeRect());
        tip.minimapDockTooltipIconResolved = true;
        if (b.minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadges.Count != 0) throw new Exception("isolation");
        a.ClearMinimapDockTooltipCache();
        if (tip.minimapDockTooltipHeaderBadges.Count != 0 || tip.minimapDockTooltipIconResolved ||
            tip.minimapDockTooltipSignature != -1) throw new Exception("tooltip reset");
        a.browserUiDisplayState.browserCells = new dfLabel[1,1];
        a.ClearBrowserPresentation();
        if (a.browserUiDisplayState.browserCells != null) throw new Exception("browser reset");
        a.foyerBossRushDisplayState.pendingFoyerShortcutDefinedIndex = 5;
        a.ResetFoyerRushEntry();
        if (a.foyerBossRushDisplayState.pendingFoyerShortcutDefinedIndex != -1) throw new Exception("foyer reset");
        a.scarfMeshDisplayState.scarfMeshSeen.Add(1,2);
        a.ReleaseAllScarfMesh();
        if (a.scarfMeshDisplayState.scarfMeshSeen.Count != 0) throw new Exception("scarf reset");
    }
'@
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    $stub + [Environment]::NewLine + ($projection -join [Environment]::NewLine) + '}', $parse)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($dll in 'System.Private.CoreLib','System.Runtime','System.Collections') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $PSHOME "$dll.dll"))
    }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'I5_' + [Guid]::NewGuid().ToString('N'), [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $refs, $options)
$stream = [IO.MemoryStream]::new()
try {
    $result = $comp.Emit($stream)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
    $asm = [Reflection.Assembly]::Load($stream.ToArray())
    $asm.GetType('Fixture').GetMethod('Run').Invoke($null,$null)
} finally { $stream.Dispose() }
"PASS I5 before=$totalBefore after=$totalAfter moved=$totalMoved net=$($totalBefore-$totalAfter) boxes=12 C#5 defaults/isolation/resets"
