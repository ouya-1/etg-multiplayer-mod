#requires -Version 7.0
# I5: check the actual declarations and every method (including cleanup) against the
# frozen pre-move source. Compile only the boxes and selected reset paths in memory.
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
$projection = @()
$totalBefore = $totalAfter = $totalMoved = 0
foreach ($name in $cases.Keys) {
    $relative = "src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $original = git -C $repo show "1b027e63:$relative"
    if ($LASTEXITCODE) { throw "Missing baseline for $name" }
    $old = ParsePlugin ($original -join "`n")
    $found = @($sourceFiles | Where-Object Name -ieq "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Expected one EtgMultiplayer$name.cs in src, found $($found.Count)" }
    $new = ParsePlugin ([IO.File]::ReadAllText($found[0].FullName).Replace("`r`n","`n"))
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
            $projection += $member.ToString()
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
    object foyerRushSelection, foyerRushElevator, foyerRushFloor;
    void DestroySettlementTexture(SettlementIcon icon) {}
    void ReleaseScarfMesh(int slot) { throw new Exception("unexpected view"); }
    public static void Run() {
        var a = new Fixture(); var b = new Fixture();
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        int boxes = 0, fields = 0;
        foreach (var f in typeof(Fixture).GetFields(flags)) {
            if (!f.IsInitOnly) continue;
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
