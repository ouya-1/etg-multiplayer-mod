#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.EtgMultiplayerRatMazeBaselineCore'
$storage = 'ratMazeFrame','ratMazeAppliedSequence','ratMazeInputTimer'
$getters = 'StoredFrame','AppliedSequence'
$path = 'src/Gameplay/Combat/EtgMultiplayerRatMaze'
$files = "$path.cs","$($path)Input.cs"
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$core = Get-TestMember -Index $index -Id "T:$coreName"
$holder = Get-TestMember -Index $index -Id "F:$pluginName.ratMazeBaseline"
if ($core.Path -ne (Join-Path $root "$($path)BaselineCore.cs") -or
    ($core.Node.Modifiers.Text -join ' ') -cne 'internal sealed' -or
    $holder.Path -ne (Join-Path $root $files[0]) -or
    ($holder.Node.Modifiers.Text -join ' ') -cne 'private readonly' -or
    $holder.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new EtgMultiplayerRatMazeBaselineCore()') {
    throw 'Expected standalone sealed core and private readonly initialized owner'
}
foreach ($name in $storage) {
    $field = Get-TestMember -Index $index -Id "F:$coreName.$name"
    if (($field.Node.Modifiers.Text -join ' ') -cne 'private') { throw "Shared or exposed $name" }
}
foreach ($name in $getters) {
    $prop = Get-TestMember -Index $index -Id "P:$coreName.$name"
    if (($prop.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw "Writable $name" }
}
function Plugin-Members($idx) {
    $plugin = $idx.Compilation.GetTypeByMetadataName($pluginName)
    [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($plugin,[object[]]@())
}
$members = @(Plugin-Members $index)
$fields = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared })
if (@($fields | Where-Object { $_.Type.ToString() -ceq $coreName }).Count -ne 1) { throw 'Duplicate owner' }

# Compute this track's delta independently of concurrent edits.
$old = foreach ($file in $files) {
    $lines = git --no-optional-locks -C $root show "fe19558d:$file"
    if ($LASTEXITCODE) { throw "Cannot read baseline $file" }
    @{Path=(Join-Path $root $file); Text=($lines -join [char]10)}
}
$before = New-TestInputIndex -VirtualSource $old
$oldFields = @(Plugin-Members $before | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared })
$newFields = @($fields | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -in $old.Path })
# Q1 replaced five fields with one. Verify the exact pre-Q1 layout for L2's delta.
$q1Old = foreach ($file in $files) {
    $lines = git --no-optional-locks -C $root show "ac2ac2143113a650751ae152c129841ad94aa7e5:$file"
    if ($LASTEXITCODE) { throw "Cannot read Q1 baseline $file" }
    @{Path=(Join-Path $root $file); Text=($lines -join [char]10)}
}
$l2 = New-TestInputIndex -VirtualSource $q1Old
$l2Fields = @(Plugin-Members $l2 | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared })
if ($oldFields.Count -ne 9 -or $l2Fields.Count -ne 7 -or $newFields.Count -ne 3) { throw 'L2/Q1 fields' }
if (($newFields.Name | Sort-Object) -join ',' -cne 'ratMazeBaseline,ratMazeInputCore,ratMazeTailState') { throw 'Q1 owners' }
foreach ($f in $oldFields) {
    if ($f.Name -cin $storage) { continue }
    $id = "F:$pluginName.$($f.Name)"
    if ((Get-TestMember -Index $before -Id $id).Source -cne (Get-TestMember -Index $l2 -Id $id).Source) { throw "Changed $id" }
    if ($f.Name -ceq 'ratMazeTailState' -and (Get-TestMember -Index $before -Id $id).Source -cne (Get-TestMember -Index $index -Id $id).Source) { throw "Changed $id" }
}
$tail = "T:$pluginName.RatMazeTailState"
if ((Get-TestMember -Index $before -Id $tail).Source -cne (Get-TestMember -Index $index -Id $tail).Source) { throw 'TailState changed' }

# ValueText decodes Unicode escapes. Bind getter writes so unrelated AppliedSequence fields are ignored.
function Find-Sites($idx, [switch]$Baseline) {
    $c = $idx.Compilation
    foreach ($tree in $c.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'ratMazeFrame|ratMazeAppliedSequence|ratMazeInputTimer|StoredFrame|AppliedSequence|\\[uU]') { continue }
        $model = $c.GetSemanticModel($tree)
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $name = $token.ValueText
            if ($name -cnotin $storage -and $name -cnotin $getters) { continue }
            if ($tree.FilePath -eq $core.Path -and $core.Node.Span.Contains($token.Span)) { continue }
            if (!$Baseline -and $name -cin $storage) { "stale:$name"; continue }
            $id = $token.Parent
            if ($id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            $lhs = $id
            if ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $lhs.Parent.Name -eq $lhs) { $lhs = $lhs.Parent }
            while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs = $lhs.Parent }
            $op = $lhs.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) {
                $kind = $op.OperatorToken.Text
            } elseif ($op.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression') {
                $kind = $op.OperatorToken.Text
            } elseif ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out') {
                $kind = $op.RefKindKeyword.Text
            } else { continue }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id)
            $sym = $info.Symbol
            if (!$sym -and $info.CandidateSymbols.Length -eq 1) { $sym = $info.CandidateSymbols[0] }
            if ($Baseline) {
                if ($sym.ContainingType.ToString() -cne $pluginName) { throw "Wrong baseline symbol $name" }
                $method = $model.GetEnclosingSymbol($token.SpanStart,[Threading.CancellationToken]::None)
                "$($method.Name):$($name):$kind"
            } elseif (!$sym -or $sym.ContainingType.ToString() -ceq $coreName) { "$($name):$kind" }
        }
    }
}
$sites = @(Find-Sites $before -Baseline)
$expected = 'RatMazeUpdatePostfix:ratMazeFrame:=','PublishRatMazeState:ratMazeFrame:=','PublishRatMazeState:ratMazeFrame:=',
    'HandleRatMazeState:ratMazeFrame:=','ResetRatMazeRecoveryBaseline:ratMazeAppliedSequence:=','ResetRatMazeRecoveryBaseline:ratMazeFrame:=',
    'ApplyRatMazeBaseline:ratMazeAppliedSequence:=','ClearRatMaze:ratMazeFrame:=','ClearRatMaze:ratMazeAppliedSequence:=',
    'ClearRatMaze:ratMazeInputTimer:=','SendRatMazeInput:ratMazeInputTimer:-=','SendRatMazeInput:ratMazeInputTimer:='
if (($sites -join ',') -cne ($expected -join ',')) { throw "Baseline sites: $sites" }
$probe = New-TestInputIndex -VirtualSource @(@{Path=$core.Path;Text=[IO.File]::ReadAllText($core.Path)},@{Path='Controls.cs';Text=@'
namespace EtgMultiplayer {
    struct RatMazeFrame {}
    class Other { public uint AppliedSequence; }
    class Bad {
        float ratMazeInputTimer;
        void Touch(ref uint a, out uint b) { b = a; }
        void Check(EtgMultiplayerRatMazeBaselineCore owner, Other other) {
            var alias = owner;
            ratMaze\u0046rame = null; alias.ratMazeAppliedSequence++;
            alias.StoredFrame = null; (alias.AppliedSequence) += 2;
            ++alias.AppliedSequence; alias.\u0041ppliedSequence--;
            Touch(ref alias.AppliedSequence, out alias.AppliedSequence);
            other.AppliedSequence = alias.AppliedSequence;
        }
    }
}
'@})
$controls = @(Find-Sites $probe)
if (($controls -join ',') -cne 'stale:ratMazeInputTimer,stale:ratMazeFrame,stale:ratMazeAppliedSequence,StoredFrame:=,AppliedSequence:+=,AppliedSequence:++,AppliedSequence:--,AppliedSequence:ref,AppliedSequence:out') { throw "Negative controls: $controls" }
$bad = @(Find-Sites $index)
if ($bad.Count) { throw "Stale references or external writes: $bad" }

# Actual command callers and both codecs; substitute game dependencies only.
function Slice($name) {
    $refs = @($members | Where-Object Name -CEQ $name | ForEach-Object DeclaringSyntaxReferences)
    if ($refs.Count -ne 1) { throw "Expected one $name" }
    $node = $refs[0].GetSyntax([Threading.CancellationToken]::None)
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) { $node = $node.Parent.Parent }
    $node.ToString()
}
$parts = foreach ($name in 'ratMazeBaseline','ratMazeTailState','RatMazeTailState','ratMazeInputCore',
    'RatMazeBaselineReady','FindRoomByKey','RatMazeUpdatePostfix',
    'PublishRatMazeState','HandleRatMazeState','ResetRatMazeRecoveryBaseline','ApplyRatMazeBaseline','ClearRatMaze',
    'TryRatMazeInput','SelectRatMazeInput','SendRatMazeInput','TickRatMaze','RemoteRatMazeDecision','RatMazeNativeWarp',
    'RatMazeOcclusionPostfix','RatMazeDecisionOrigin','RatMazeDecisionRoom','RatMazeDecisionCenter') { Slice $name }
if ((Slice SelectRatMazeInput) -cnotmatch 'SetDecisionFromSlot\(driver, selected.HasValue\)') { throw 'Driver decision lost out result' }
$wire = foreach ($name in 'RatMazeWire','RatMazeInputWire') {
    $text = [IO.File]::ReadAllText((Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Path)
    $text.Substring($text.IndexOf('namespace EtgMultiplayer'))
}
$code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Dungeonator;
using UnityEngine;
$($wire -join [char]10)
$([IO.File]::ReadAllText($core.Path))
namespace Dungeonator {
    public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, BOSS } }
    public class RoomHandler {
        public RoomHandler area { get { return this; } }
        public int basePosition = 7;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
    }
}
namespace UnityEngine {
    public struct Vector2 {
        public Vector2(float x, float y) { this.x=x; this.y=y; }
        public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
        public float x,y;
        public Vector2 XY() { return this; }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
    }
}
namespace EtgMultiplayer {
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.RatMazeInput').Source)
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.RatMazeInputCore').Source)
    public class EtgMultiplayerPlugin {
        $($parts -join [char]10)

        class JournalEntry {}
        class FloorDescriptor {}
        class ReferenceComparer<T> : EqualityComparer<T> where T : class {
            public override bool Equals(T a,T b) { return object.ReferenceEquals(a,b); }
            public override int GetHashCode(T t) { return t.GetHashCode(); }
        }
        public class ResourcefulRatMazeSystemController { public void Initialize() {} }
        public class PlayerController {
            public bool warpFails;
            public Vector2 landing;
            public void WarpToPointAndBringCoopPartner(Vector2 v, bool p, bool f) {
                if (warpFails) throw new InvalidOperationException();
                landing=v;
            }
            public PlayerController transform, specRigidbody, healthHaver;
            public PlayerController() { transform = specRigidbody = healthHaver = this; }
            public Vector2 UnitBottomLeft, CenterPosition, position;
            public Vector2 GetUnitCenter(int c) { return position; }
            public RoomHandler CurrentRoom = new RoomHandler();
            public bool IsGhost, IsDead, InExitCell;
        }
        class GameManager {
            public static GameManager Instance = new GameManager();
            public static bool HasInstance = true;
            public PlayerController PrimaryPlayer = new PlayerController();
            public GameManager Dungeon { get { return this; } }
            public GameManager data { get { return this; } }
            public List<RoomHandler> rooms = new List<RoomHandler>();
        }
        class Field {
            public void SetValue(object o,object v) { ++writes; }
            public object GetValue(object o) { return value; }
            public object value = false;
        }
        static Field RatMazeStep = new Field(), RatMazeLivingRoom = RatMazeStep, RatMazeErrors = RatMazeStep,
            RatMazeEntered = new Field(), RatMazeActive = RatMazeStep, RatMazeRooms = new Field();
        static class ColliderType { public const int HitBox = 0; }
        static class Time { public static float unscaledTime; }
        static EtgMultiplayerPlugin Instance;
        const byte ProtocolRevision = 255, mySlot = 1;
        const int MaxPeers = 3, manualPeer = 1;
        const uint Magic = 123;
        bool RatMazeFloor = true, IsClient = true, HasManualPeer = true, scene = true;
        bool ClientRecoveryBlocked, clientRecoveryRequired, clientRecoveryApplied, clientHostResumeRequired, clientHostResumeApplied, down, fail;
        bool EnvironmentSceneReady() { return scene; }
        bool IsCoopDown(int slot) { return down || slot == downSlot; }
        int disconnected = -1, downSlot = -1;
        bool CoopSlotConnected(int slot) { return slot != disconnected; }
        static int NetworkRoomKey(int k) { return k; }
        void RelocateDownedAnchorsTo(Vector2 v) {}
        int sends, moves, broadcasts;
        static int checks, writes;
        byte[] sent;
        void SendWorldPacket(byte[] b,int peer) { ++sends; sent = b; }
        bool publishedWithDecision;
        void BroadcastWorldPacket(byte[] b) { ++broadcasts; sent = b; publishedWithDecision = ratMazeInputCore.HasDecision; }
        void MoveRatMazePlayer(RatMazeFrame f,RoomHandler room) {
            if (IsClient) Check(ratMazeBaseline.AppliedSequence != f.Sequence, "marked before move");
            if (fail) throw new InvalidOperationException();
            ++moves;
        }
        static void Check(bool ok,string why) { if (!ok) throw new Exception(why); ++checks; }
        void Receive(uint sequence,float x,bool active) {
            RatMazeFrame f = new RatMazeFrame { Sequence=sequence, Room=7, X=x, Active=active, Move=true };
            byte[] b = RatMazeWire.Write(f, Magic, ProtocolRevision);
            Check(b.Length == 40 && b[4] == 0x7D && b[24] == 5 && b[25] == 20, "state wire");
            HandleRatMazeState(b);
        }
        // Q1 reuses these exact production slices and game doubles in its own process.
        public static int Run() {
            var host = Instance = new EtgMultiplayerPlugin();
            host.IsClient = false;
            var ctrl = new ResourcefulRatMazeSystemController();
            RatMazeUpdatePostfix(ctrl,true,1,0,0,false,true);
            RatMazeUpdatePostfix(ctrl,true,1,0,0,false,true);
            Check(host.ratMazeBaseline.StoredFrame.Value.Sequence == 1 && host.broadcasts == 1,"same progress");
            host.TickRatMaze(0.75f);
            Check(host.broadcasts == 2 && !host.ratMazeBaseline.StoredFrame.Value.Move,"stationary publish");
            RatMazeUpdatePostfix(ctrl,true,2,0,0,true,true);
            Check(host.ratMazeBaseline.StoredFrame.Value.Sequence == 2 && host.broadcasts == 3,"advance");
            host.ratMazeInputCore.StoreRemote(new RatMazeInputFrame { Slot=1, Sequence=2 }, null, new Vector2(), 1f);
            host.ratMazeInputCore.SelectDriver(1);
            Time.unscaledTime = 2.5f;
            Check(host.SelectRatMazeInput(ctrl) && host.ratMazeInputCore.Decision.Value.Frame.Slot == 1,"1.5 inclusive");
            Time.unscaledTime = 2.501f;
            Check(!host.SelectRatMazeInput(ctrl) && host.ratMazeInputCore.HasDecision && host.ratMazeInputCore.Driver == 1,"expired");
            var p = new EtgMultiplayerPlugin();
            var b = p.ratMazeBaseline;
            Check(!b.StoredFrame.HasValue && !p.RatMazeBaselineReady && b.AppliedSequence == 0,"isolated defaults");
            p.Receive(uint.MaxValue,1,true);
            p.Receive(1,2,true);
            p.Receive(uint.MaxValue,3,true);
            p.Receive(0x80000001U,4,true);
            Check(b.StoredFrame.Value.Sequence == 1 && b.StoredFrame.Value.X == 2,"wrap and half-range");
            p.Receive(1,5,true);
            Check(b.StoredFrame.Value.X == 5 && !p.ApplyRatMazeBaseline(),"same sequence refresh / no controller");
            p.ratMazeTailState.ratMazeController = ctrl;
            Check(!p.ApplyRatMazeBaseline() && b.AppliedSequence == 0 && writes == 0,"missing room");
            GameManager.Instance.rooms.Add(GameManager.Instance.PrimaryPlayer.CurrentRoom);
            p.scene = false;
            Check(!p.ApplyRatMazeBaseline(),"scene");
            p.scene = true; p.clientRecoveryRequired = true;
            Check(!p.ApplyRatMazeBaseline(),"recovery");
            p.clientRecoveryApplied = true; p.clientHostResumeRequired = true;
            Check(!p.ApplyRatMazeBaseline() && writes == 0,"resume");
            p.clientHostResumeApplied = true; p.fail = true;
            try { p.ApplyRatMazeBaseline(); throw new Exception("no move"); } catch (InvalidOperationException) {}
            Check(b.AppliedSequence == 0 && !p.RatMazeBaselineReady,"move failure");
            p.fail = false;
            Check(p.ApplyRatMazeBaseline() && p.RatMazeBaselineReady && p.moves == 1 && writes == 10,"apply");
            p.Receive(1,6,true);
            Check(p.ApplyRatMazeBaseline() && b.StoredFrame.Value.X == 6 && p.moves == 1 && writes == 10,"no duplicate apply");
            p.SendRatMazeInput(0f);
            RatMazeInputFrame input;
            Check(p.sends == 1 && p.sent.Length == 40 && p.sent[4] == 0x7D && p.sent[24] == 6 && p.sent[25] == 20 &&
                RatMazeInputWire.TryRead(p.sent,Magic,ProtocolRevision,out input) && input.Sequence == 1,"input wire");
            p.ClientRecoveryBlocked = true; p.SendRatMazeInput(1f); p.ClientRecoveryBlocked = false;
            p.down = true; p.SendRatMazeInput(1f); p.down = false;
            p.HasManualPeer = false; p.SendRatMazeInput(1f); p.HasManualPeer = true;
            p.Receive(1,7,false); p.SendRatMazeInput(1f);
            p.Receive(2,8,true); p.SendRatMazeInput(1f);
            Check(p.sends == 1 && p.ApplyRatMazeBaseline(),"gated timer");
            p.SendRatMazeInput(0.05f);
            Check(p.sends == 1,"positive timer");
            p.ResetRatMazeRecoveryBaseline();
            Check(!b.StoredFrame.HasValue && b.AppliedSequence == 0,"recovery clears frame and sequence");
            p.Receive(3,9,true);
            Check(p.ApplyRatMazeBaseline(),"reapply");
            p.SendRatMazeInput(0f);
            Check(p.sends == 1,"recovery keeps timer");
            p.SendRatMazeInput(0.05f);
            Check(p.sends == 2,"exact zero sends");
            p.ClearRatMaze();
            Check(!b.StoredFrame.HasValue && b.AppliedSequence == 0 && b.TickInput(0f),"full clear resets timer");
            Check(host.ratMazeBaseline.StoredFrame.Value.Sequence == 2 && host.ratMazeBaseline.TickInput(0f),"other owner unchanged");
            return checks;
        }
    }
}
"@
if ($MyInvocation.InvocationName -eq '.') { return }
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS L2: sources=$($index.Sources.Count) baselineSites=$($sites.Count) fields=9->7 externalWrites=0 staleNames=0 controls=$($controls.Count) runtimeChecks=$checks C#5"
