#requires -Version 7
# Offline C# 5 projection. Nothing is written to the worktree or sent to a peer.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../../src'))
$fieldName = 'challengeWorldEventSequence'
$coreFile = Join-Path $src 'Networking/EtgMultiplayerChallengeRoomEventSequenceCore.cs'
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Need($ok, [string]$message) { if (!$ok) { throw $message } }
function Parse([string]$s) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $options).GetRoot() }
function OneClass($tree, [string]$name) {
    $hits = @($tree.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    Need ($hits.Count -eq 1) "Expected one class $name; found $($hits.Count)"
    $hits[0]
}
function ReadClass([string]$file, [string]$name) { OneClass (Parse ([IO.File]::ReadAllText((Join-Path $src $file)))) $name }
function Member($type, [string]$name) {
    $hits = @($type.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    Need ($hits.Count -eq 1) "$($type.Identifier): expected one member $name; found $($hits.Count)"
    $hits[0]
}
# There are no readers of the old field. Reject an identifier anywhere outside the one
# permitted type, which catches simple/compound assignments, ++/-- and ref/out alike.
function Violations($tree, $allowed) {
    foreach ($t in $tree.DescendantTokens()) {
        if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -or $t.ValueText -cne $fieldName) { continue }
        if ($null -eq $allowed -or !$allowed.Span.Contains($t.Span)) {
            "outside core at line $($t.GetLocation().GetLineSpan().StartLinePosition.Line + 1): $($t.Parent)"
            continue
        }
        for ($n=$t.Parent; $null -ne $n -and $n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]; $n=$n.Parent) {
            if (($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $n.RefKindKeyword.Text -cin 'ref','out') -or
                $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.RefExpressionSyntax]) { "by-reference escape: $n"; break }
        }
    }
}
$coreText = [IO.File]::ReadAllText($coreFile)
$coreTree = Parse $coreText
$core = OneClass $coreTree 'ChallengeRoomEventSequenceCore'
Need (!$coreTree.ContainsDiagnostics -and $core.Modifiers.Text -ccontains 'sealed') 'Expected a valid sealed counter owner'
$fields = @($core.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
Need ($fields.Count -eq 1 -and $fields[0].Declaration.Variables.Count -eq 1 -and
    $fields[0].Declaration.Variables[0].Identifier.ValueText -ceq $fieldName -and $fields[0].Declaration.Type.ToString() -ceq 'uint' -and
    ($fields[0].Modifiers.Text -join ' ') -ceq 'private') 'Expected one private instance uint'
foreach ($m in $core.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
    Need ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $m.ReturnType.ToString() -cin 'uint','void' -and
        $m.ParameterList.Parameters.Count -eq 0 -and $m.Modifiers.Text -cnotcontains 'static') "Unexpected setter, reference or mutable API: $m"
}

$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
foreach ($f in $files) {
    $raw = [IO.File]::ReadAllText($f.FullName)
    # A matching token must contain the literal spelling, a Unicode escape, or a format character.
    if (!$raw.Contains($fieldName) -and $raw -cnotmatch '\\[uU]|\p{Cf}') { continue }
    $tree = Parse $raw
    $allowed = if ($f.FullName -eq $coreFile) { OneClass $tree 'ChallengeRoomEventSequenceCore' }
    $bad = @(Violations $tree $allowed)
    Need (!$bad.Count) "$($f.FullName): $bad"
    # Also check source in inactive conditional branches, independently of this machine's defines.
    foreach ($trivia in $tree.DescendantTrivia()) {
        if ($trivia.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia) { continue }
        $tokens = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($trivia.ToString())
        foreach ($t in $tokens) {
            Need ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -or
                $t.ValueText -cne $fieldName) "$($f.FullName): counter in inactive branch"
        }
    }
}

$negatives = 'p.challengeWorldEventSequence = 9u;', 'p.challengeWorldEventSequence += 3u;',
    '++p.challengeWorldEventSequence;', 'p.challengeWorldEventSequence--;',
    'Use(ref p.challengeWorldEventSequence);', 'Use(out p.challengeWorldEventSequence);',
    'p.chall\u0065ngeWorldEventSequence = 7u;'
foreach ($s in $negatives) {
    $bad = @(Violations (Parse "class Outside { void Test() { $s } }") $null)
    Need ($bad.Count -eq 1) "Negative control not rejected: $s"
}
$leakingTree = Parse 'class Counter { private uint challengeWorldEventSequence; void Borrow() { Use(ref challengeWorldEventSequence); } }'
Need (@(Violations $leakingTree (OneClass $leakingTree 'Counter')).Count -eq 1) 'In-owner by-ref negative escaped'
$negativeCount = $negatives.Count + 1

$transport = ReadClass 'Networking/EtgMultiplayerChallengeRoomTransport.cs' 'EtgMultiplayerPlugin'
$world = ReadClass 'World/EtgMultiplayerChallengeRooms.cs' 'EtgMultiplayerPlugin'
$wire = ReadClass 'Networking/EtgMultiplayerChallengeRoomWire.cs' 'ChallengeRoomWire'
$rooms = ReadClass 'World/EtgMultiplayerRooms.cs' 'EtgMultiplayerPlugin'
$protocol = ReadClass 'Networking/EtgMultiplayerProtocol.cs' 'WireProtocol'
$magic = (Member $protocol 'Magic').ToString()
$wireSource = (@(foreach ($name in 'Message','StoneWave','NativeBytes','Write16','Write32','WriteEvent') {
    (Member $wire $name).ToString()
}) -join [Environment]::NewLine)
$ownerField = Member $transport 'challengeRoomEventSequence'
Need ($ownerField.Declaration.Type.ToString() -ceq 'ChallengeRoomEventSequenceCore' -and
    $ownerField.Modifiers.Text -ccontains 'private' -and $ownerField.Modifiers.Text -ccontains 'readonly' -and
    $ownerField.Modifiers.Text -cnotcontains 'static') 'Expected one per-instance readonly owner'
$hook = (Member $transport 'RoomChallengeStoneWavePostfix').ToString()
$lookup = (Member $world 'ChallengeGroupFor').ToString()
$clear = (Member $world 'ClearNetworkChallengeRooms').ToString()
$roomKey = (Member $rooms 'NetworkRoomKey').ToString()

# Real owner, postfix, binding lookup, room key, event encoder and full clear. Only the
# surrounding Unity/plugin services are stand-ins; the clear observers read the actual uint.
$harness = @"
namespace EtgMultiplayer {
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
internal static class WireProtocol { $magic }
internal static class ChallengeRoomWire { $wireSource }
public sealed class WaveSequenceProbe2754 {
    $ownerField
    $hook
    $lookup
    $clear
    $roomKey

    public class ChallengeModifier {}
    public sealed class FloorShockwaveChallengeModifier : ChallengeModifier {}
    public struct Vector2 { public float x, y; }
    struct IntVector2 { public int x, y; }
    sealed class Area { internal IntVector2 basePosition; }
    sealed class Room { internal Area area = new Area(); }
    sealed class ChallengeRoomGroup { internal Room Room = new Room(); internal uint Generation; }
    sealed class ChallengeBinding { internal ChallengeRoomGroup Group; internal ushort CatalogId; }
    sealed class Dungeon {}
    sealed class GameManager {
        internal static bool HasInstance { get { return false; } }
        internal static GameManager Instance { get { throw new InvalidOperationException(); } }
        internal Dungeon Dungeon { get { return null; } }
    }
    sealed class Cache { internal float challengeProfileTimer; internal Dungeon challengeSnapshotDungeon; internal bool challengeSnapshotWasActive; }
    sealed class Waves : Dictionary<int,uint> {
        internal Action OnClear;
        public new void Clear() { if (OnClear != null) OnClear(); base.Clear(); }
    }
    sealed class Clock {
        internal Action OnClear;
        internal void ClearOwnerEvents() { if (OnClear != null) OnClear(); }
        internal void RequestSnapshot() {}
    }
    static WaveSequenceProbe2754 Instance;
    bool IsClient, sessionStarted = false;
    readonly Dictionary<ChallengeModifier,ChallengeBinding> challengeModifierBindings = new Dictionary<ChallengeModifier,ChallengeBinding>();
    readonly Dictionary<int,ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int,ChallengeRoomGroup>();
    readonly List<int> challengeOwnerProfiles = new List<int>(), challengeBossRooms = new List<int>();
    readonly Cache challengeRoomCache = new Cache();
    readonly Waves challengeWaveSequences = new Waves();
    readonly Clock challengeClock = new Clock();
    readonly List<byte[]> sent = new List<byte[]>();
    static readonly FieldInfo counter = typeof(ChallengeRoomEventSequenceCore).GetField("challengeWorldEventSequence", BindingFlags.NonPublic | BindingFlags.Instance);
    uint Sequence { get { return (uint)counter.GetValue(challengeRoomEventSequence); } }
    static int checks;
    static void Check(bool ok, string label) { checks++; if (!ok) throw new InvalidOperationException(label); }
    void ClearNetworkAdrenaline() {}
    void StopRoomChallengeGroup(ChallengeRoomGroup group, bool notify) {}
    void ClearAllCircleBurstChallenge() {}
    void ClearChallengeFriendlyFire() {}
    void BroadcastWorldPacket(byte[] packet) {
        Check(Sequence == BitConverter.ToUInt32(packet,16), "sequence must already be committed at broadcast");
        sent.Add(packet);
    }
    void ExpectPacket(int index, uint seq) {
        byte[] p = sent[index];
        Check(p.Length == 32 && BitConverter.ToUInt32(p,0) == 0x4D475445u && p[4] == 0xEC && p[5] == 4, "StoneWave header or length");
        Check(BitConverter.ToUInt16(p,6) == 0xABCD && BitConverter.ToInt32(p,8) == ((-3 << 16) | 9), "catalog or bound room");
        Check(BitConverter.ToUInt32(p,12) == 0xC2345678u && BitConverter.ToUInt32(p,16) == seq, "generation or sequence");
        Check(BitConverter.ToSingle(p,20) == -4.5f && BitConverter.ToSingle(p,24) == 17.25f && BitConverter.ToInt32(p,28) == 0, "coordinates or reserved tail");
    }
    public static int Run() {
        var a = new WaveSequenceProbe2754(); var b = new WaveSequenceProbe2754();
        var wave = new FloorShockwaveChallengeModifier(); var other = new FloorShockwaveChallengeModifier();
        var group = new ChallengeRoomGroup { Generation = 0xC2345678u };
        group.Room.area.basePosition = new IntVector2 { x = -3, y = 9 };
        var binding = new ChallengeBinding { Group = group, CatalogId = 0xABCD };
        var point = new Vector2 { x = -4.5f, y = 17.25f };
        Check(a.Sequence == 0 && b.Sequence == 0 && !ReferenceEquals(a.challengeRoomEventSequence,b.challengeRoomEventSequence), "defaults & isolation");
        Instance = null; RoomChallengeStoneWavePostfix(wave,point);
        Instance = a; a.challengeModifierBindings.Add(wave,binding);
        RoomChallengeStoneWavePostfix(other,point);
        a.challengeModifierBindings.Add(other,new ChallengeBinding()); RoomChallengeStoneWavePostfix(other,point);
        a.IsClient=true; RoomChallengeStoneWavePostfix(wave,point); a.IsClient=false;
        Check(a.Sequence == 0 && a.sent.Count == 0, "unmatched group or client consumed a number");
        var room = group.Room; group.Room = null;
        try { RoomChallengeStoneWavePostfix(wave,point); throw new InvalidOperationException("expected room argument failure"); }
        catch (NullReferenceException) {} finally { group.Room = room; }
        Check(a.Sequence == 0 && a.sent.Count == 0, "must not advance before earlier encoder arguments are evaluated");
        RoomChallengeStoneWavePostfix(wave,point); RoomChallengeStoneWavePostfix(wave,point);
        Check(a.Sequence == 2 && a.sent.Count == 2 && b.Sequence == 0, "host advances once per event only");
        a.ExpectPacket(0,1); a.ExpectPacket(1,2);
        Instance = b; b.challengeModifierBindings.Add(wave,binding); RoomChallengeStoneWavePostfix(wave,point);
        Check(b.Sequence == 1 && a.Sequence == 2, "interleaved plugin instances"); b.ExpectPacket(0,1);
        var order = new List<string>(); a.challengeWaveSequences.Add(77,12u);
        a.challengeWaveSequences.OnClear = delegate {
            Check(a.Sequence == 2 && a.challengeWaveSequences.Count == 1, "wave map must clear before sequence reset"); order.Add("waves");
        };
        a.challengeClock.OnClear = delegate {
            Check(a.Sequence == 0 && a.challengeWaveSequences.Count == 0, "owner events must clear after sequence reset"); order.Add("owners");
        };
        a.ClearNetworkChallengeRooms();
        Check(String.Join(",",order) == "waves,owners" && b.Sequence == 1, "single ordered clear and isolation");
        a.challengeWaveSequences.OnClear = null; a.challengeClock.OnClear = null; a.ClearNetworkChallengeRooms();
        Instance = a; RoomChallengeStoneWavePostfix(wave,point); a.ExpectPacket(2,1);
        counter.SetValue(a.challengeRoomEventSequence,UInt32.MaxValue-1);
        RoomChallengeStoneWavePostfix(wave,point); a.ExpectPacket(3,UInt32.MaxValue);
        RoomChallengeStoneWavePostfix(wave,point); a.ExpectPacket(4,0);
        RoomChallengeStoneWavePostfix(wave,point); a.ExpectPacket(5,1);
        Check(a.sent.Count == 6 && a.Sequence == 1 && b.Sequence == 1 && b.sent.Count == 1, "natural uint wrap; zero not skipped");
        return checks;
    }
}}
"@
Add-Type -TypeDefinition ($coreText + [Environment]::NewLine + $harness) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.WaveSequenceProbe2754]::Run()
"PASS T3-P2-W11-06 #2754: src=$($files.Count) privateUint=1 externalWrites=0 refOut=0 mutableEscapes=0 negative=$negativeCount runtime=$count StoneWave=0xEC/4 bytes=32 seqOffset=16 (C#5 in memory; no game)"
