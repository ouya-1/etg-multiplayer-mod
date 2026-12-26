#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.EtgMultiplayerRatMazeBaselineCore'
$storage = 'ratMazeFrame','ratMazeAppliedSequence','ratMazeInputTimer'
$getters = 'StoredFrame','AppliedSequence'
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$core = Get-TestMember -Index $index -Id "T:$coreName"
$ownerName = 'EtgMultiplayer.RatMazeInputCore'
$qcore = Get-TestMember -Index $index -Id "T:$ownerName"
$holder = Get-TestMember -Index $index -Id "F:$pluginName.ratMazeBaseline"
$owner = Get-TestMember -Index $index -Id "F:$pluginName.ratMazeInputCore"
function Plugin-Members($idx) {
    $plugin = $idx.Compilation.GetTypeByMetadataName($pluginName)
    [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($plugin,[object[]]@())
}
$members = @(Plugin-Members $index)
$fields = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared })
# Instance ownership and the public read/command surface matter, not the file or historical field count.
foreach ($pair in @(@($core,$holder,$coreName), @($qcore,$owner,$ownerName))) {
    $state,$slot,$type = $pair
    if (($slot.Node.Modifiers.Text -join ' ') -cne 'private readonly' -or
        @($fields | Where-Object { $_.Type.ToString() -ceq $type }).Count -ne 1) { throw "Unowned/shared state: $type" }
    $symbol = $index.Compilation.GetTypeByMetadataName($type)
    $surface = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($symbol,[object[]]@())
    foreach ($m in $surface) {
        if ($m.IsImplicitlyDeclared -or $m.DeclaredAccessibility -eq 'Private') { continue }
        if ($m.Kind -eq 'Field' -or ($m.Kind -eq 'Property' -and ($m.SetMethod -or !$m.Type.IsValueType)) -or
            ($m.Kind -eq 'Method' -and !$m.ReturnsVoid -and !$m.ReturnType.IsValueType)) { throw "Mutable state escape: $m" }
        if ($m.Kind -eq 'Method') {
            foreach ($p in $m.Parameters) {
                if ($p.RefKind -ne 'None' -and !$p.Type.IsValueType) { throw "Mutable by-reference escape: $m" }
            }
        }
    }
}

# ValueText decodes Unicode escapes. Bind getter writes so unrelated AppliedSequence fields are ignored.
function Find-Sites($idx) {
    $c = $idx.Compilation
    foreach ($tree in $c.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'ratMazeFrame|ratMazeAppliedSequence|ratMazeInputTimer|StoredFrame|AppliedSequence|\\[uU]') { continue }
        $model = $c.GetSemanticModel($tree)
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $name = $token.ValueText
            if ($name -cnotin $storage -and $name -cnotin $getters) { continue }
            if ($tree.FilePath -eq $core.Path -and $core.Node.Span.Contains($token.Span)) { continue }
            if ($name -cin $storage) { "stale:$name"; continue }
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
            if (!$sym -or $sym.ContainingType.ToString() -ceq $coreName) { "$($name):$kind" }
        }
    }
}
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

# Reject even reads of private storage outside Core. Require all owner uses to be direct
# commands or read-only observations; no captured aliases, assignment, ref or out.
$legacy = 'ratMazeInputs','hostRatMazeInput','ratMazeDecision','ratMazeDriver','ratMazeNativeWarped'
$commands = @($qcore.Node.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Modifiers.Text -cnotcontains 'private'
} | ForEach-Object { $_.Identifier.ValueText })
function Find-InputViolations($idx) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'ratMaze(Input|Decision|Driver|NativeWarped)|hostRatMazeInput|\\[uU]') { continue }
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -eq $qcore.Path -and $qcore.Node.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -cin $legacy) { "stale:$($t.ValueText)"; continue }
            if ($t.ValueText -cne 'ratMazeInputCore') { continue }
            if ($tree.FilePath -eq $owner.Path -and $owner.Node.Span.Contains($t.Span)) { continue }
            $expr = $t.Parent
            if ($expr.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $expr.Parent.Name -eq $expr) { $expr = $expr.Parent }
            $call = $expr.Parent
            if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) {
                if ($call -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $call.Left -eq $expr) { 'owner-rebind' }
                else { 'owner-capture' }
                continue
            }
            $name = $call.Name.Identifier.ValueText
            if ($name -cin $commands -and $call.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { continue }
            if ($call.Name.ToString() -cnotin 'Driver','NativeWarped','Decision','HasDecision') { 'unknown'; continue }
            while ($call.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or
                $call.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) { $call = $call.Parent }
            $op = $call.Parent
            if (($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $call) -or
                $op.Kind().ToString() -match '(In|De)crementExpression') { "write:${name}:$($op.OperatorToken.Text)" }
            elseif ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out') {
                "write:${name}:$($op.RefKindKeyword.Text)"
            }
        }
    }
}
$neg = New-TestInputIndex -VirtualSource @(@{Path='BadQ1.cs';Text=@'
class Bad {
    int ratMazeDriver { get { return 1; } }
    void Test() {
        this.ratMaze\u0049nputs.Clear(); hostRatMazeInput = null;
        ratMazeDecision = null; ratMazeNativeWarped = true;
        var alias = ratMazeInputCore; ratMazeInputCore = alias;
        (++ratMazeInputCore.Driver).ToString(); ratMazeInputCore.NativeWarped = false;
        F(ref ratMazeInputCore.Driver, out ratMazeInputCore.Decision);
        ratMazeInputCore.Decision.Value.Frame.X += 1;
    }
}
'@})
$expectedInput = 'stale:ratMazeDriver','stale:ratMazeInputs','stale:hostRatMazeInput','stale:ratMazeDecision','stale:ratMazeNativeWarped',
    'owner-capture','owner-rebind','write:Driver:++','write:NativeWarped:=','write:Driver:ref','write:Decision:out','write:Decision:+='
$inputControls = @(Find-InputViolations $neg)
if (($inputControls -join ',') -cne ($expectedInput -join ',')) { throw "Wrong input controls: $inputControls" }
function Assert-InputOwnership($idx) {
    $violations = @(Find-InputViolations $idx)
    if ($violations.Count) { throw "Input ownership violation: $($violations -join ',')" }
}
# The same gate as production must reject a single nested compound write for its specific reason.
$mutant = New-TestInputIndex -VirtualSource @(@{Path='NestedWrite.cs';Text='class Bad { void F() { ratMazeInputCore.Decision.Value.Frame.X += 1; } }'})
$rejected = $null
try { Assert-InputOwnership $mutant } catch { $rejected = $_.Exception.Message }
if ($rejected -cne 'Input ownership violation: write:Decision:+=') { throw "Nested-write control not rejected as expected: $rejected" }
Assert-InputOwnership $index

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
# Missing-baseline and sequence-mismatch out values are checked through the production caller below.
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
        int publishedDriver;
        void BroadcastWorldPacket(byte[] b) {
            ++broadcasts; sent = b;
            publishedWithDecision = ratMazeInputCore.HasDecision;
            publishedDriver = ratMazeInputCore.Driver;
        }
        RatMazeFrame lastMove;
        void MoveRatMazePlayer(RatMazeFrame f,RoomHandler room) {
            if (IsClient) Check(ratMazeBaseline.AppliedSequence != f.Sequence, "marked before move");
            if (fail) throw new InvalidOperationException();
            lastMove = f;
            ++moves;
        }
        static void Check(bool ok,string why) { if (!ok) throw new Exception(why); ++checks; }
        void Receive(uint sequence,float x,bool active) {
            RatMazeFrame f = new RatMazeFrame { Sequence=sequence, Room=7, X=x, Active=active, Move=true };
            byte[] b = RatMazeWire.Write(f, Magic, ProtocolRevision);
            Check(b.Length == 40 && b[4] == 0x7D && b[24] == 5 && b[25] == 20, "state wire");
            HandleRatMazeState(b);
        }
        public static int RunInputSelection() {
            int before = checks;
            GameManager.Instance = new GameManager();
            RatMazeEntered.value = false;
            var p = Instance = new EtgMultiplayerPlugin();
            p.IsClient = false;
            var c = p.ratMazeInputCore;
            var ctrl = new ResourcefulRatMazeSystemController();
            var player = GameManager.Instance.PrimaryPlayer;
            var room = player.CurrentRoom;
            RatMazeRooms.value = new List<RoomHandler> { room };
            Check(c.Driver == -1 && !c.HasDecision && !c.NativeWarped, "defaults");
            var f = new RatMazeInputFrame { Slot=2, Sequence=7, X=6, FootOffsetX=3 };
            var b = new RatMazeFrame { Sequence=7, Step=1, Active=true, Entered=true };
            c.StoreRemote(f, room, new Vector2(7,8), 10f);
            c.SelectDriver(2);
            Time.unscaledTime = 11.5f;
            Check(!p.SelectRatMazeInput(ctrl) && c.HasDecision && c.Driver==2, "missing baseline keeps out");
            b.Sequence=6; p.ratMazeBaseline.StoreFrame(b);
            Check(!p.SelectRatMazeInput(ctrl) && c.Decision.Value.Frame.X==6 && c.Driver==2,"sequence mismatch");
            b.Sequence=7; p.ratMazeBaseline.StoreFrame(b);
            Check(p.SelectRatMazeInput(ctrl) && c.Driver==2,"inclusive");
            Time.unscaledTime = 11.501f;
            Check(!p.SelectRatMazeInput(ctrl) && c.HasDecision && c.Driver==2,"expired keeps entry");
            RatMazeOcclusionPostfix();
            Check(p.ratMazeTailState.ratMazeNativeOcclusion,"stale occlusion");
            var old=c.Decision.Value;
            f.X=9; c.StoreRemote(f,room,new Vector2(12,13),11f);
            Check(old.Frame.X==6 && RatMazeDecisionOrigin(new Vector2()).x==9 &&
                RatMazeDecisionCenter(player).x==12 && RatMazeDecisionRoom(player)==room,"live, snapshot");
            player.warpFails=true;
            try { RatMazeNativeWarp(player,new Vector2(),false,true); throw new Exception("warp"); }
            catch (InvalidOperationException) {}
            Check(!c.NativeWarped,"failed warp");
            player.warpFails=false;
            RatMazeNativeWarp(player,new Vector2(1,4),false,true);
            Check(c.NativeWarped && player.landing.x==4,"native warp");
            RatMazeUpdatePostfix(ctrl,true,1,0,0,true,true);
            Check(c.NativeWarped && !c.HasDecision && c.Driver==2 && p.broadcasts==0,"same progress");
            p.scene=false;
            Check(!p.SelectRatMazeInput(ctrl) && !c.NativeWarped && !c.HasDecision && c.Driver==2,"scene");
            p.scene=true;
            Check(p.SelectRatMazeInput(ctrl),"reselect");
            c.MarkNativeWarped();
            RatMazeUpdatePostfix(ctrl,true,2,0,0,true,true);
            Check(p.moves==0 && p.publishedWithDecision && !c.HasDecision && c.Driver==2,"warp suppresses move");
            f.Sequence=8; c.StoreRemote(f,room,new Vector2(),11f);
            Check(p.SelectRatMazeInput(ctrl) && !c.NativeWarped,"reset warped");
            RatMazeUpdatePostfix(ctrl,true,3,0,0,false,true);
            Check(p.moves==1 && p.broadcasts==2 && p.publishedWithDecision && p.publishedDriver==2 && !c.HasDecision && c.Driver==-1,"release after publish");
            f.Sequence=9; c.StoreRemote(f,room,new Vector2(),11f);
            f.Slot=1; c.StoreRemote(f,room,new Vector2(),11f);
            player.CurrentRoom=new RoomHandler();
            Check(p.SelectRatMazeInput(ctrl) && c.Driver==1,"ordered first-room scan");
            p.disconnected=1;
            Check(p.SelectRatMazeInput(ctrl) && c.Driver==2,"disconnect");
            p.downSlot=2;
            Check(!p.SelectRatMazeInput(ctrl) && c.Driver==-1 && !c.HasDecision,"down");
            RatMazeEntered.value=true;
            Check(p.SelectRatMazeInput(ctrl) && c.Driver==0,"entered host");
            c.StoreHost(room,new Vector2(7,9),f);
            Check(c.Decision.Value.Center.x==7 && !RemoteRatMazeDecision.HasValue,"host live");
            player.IsGhost=true;
            Check(!p.SelectRatMazeInput(ctrl) && c.Driver==0 && !c.HasDecision,"ghost incumbent");
            c.SelectDriver(2); c.MarkNativeWarped();
            p.ResetRatMazeRecoveryBaseline();
            Check(c.Driver==2 && c.NativeWarped && c.HasDecision && !p.ratMazeBaseline.StoredFrame.HasValue,"recovery");
            RatMazeInput? read;
            Check(c.TryReadRemote(2,b,11f,out read)==false && read.HasValue,"retained table");
            p.ClearRatMaze(); p.ClearRatMaze();
            Check(!c.TryReadRemote(2,b,11f,out read) && !read.HasValue && c.Driver==-1 &&
                !c.HasDecision && !c.NativeWarped && !p.ratMazeTailState.ratMazeNativeOcclusion,"full clear");
            c.SelectDriver(0);
            Check(c.Decision.Value.Center.x==7,"scratch survives");
            return checks-before;
        }
        public static int RunInputOwnership() {
            int before = checks;
            // Keep A current when constructing B so a singleton-backed holder is exercised.
            Instance = null;
            var a = Instance = new EtgMultiplayerPlugin();
            var b = new EtgMultiplayerPlugin();
            var ca = a.ratMazeInputCore;
            var cb = b.ratMazeInputCore;
            var roomA = new RoomHandler();
            var roomB = new RoomHandler();
            var inputA = new RatMazeInputFrame { Slot=1, Sequence=7, X=11 };
            var inputB = new RatMazeInputFrame { Slot=2, Sequence=9, X=22 };
            var frameA = new RatMazeFrame { Sequence=7 };
            var frameB = new RatMazeFrame { Sequence=9 };
            ca.StoreRemote(inputA,roomA,new Vector2(10,11),20f);
            ca.SelectDriver(inputA.Slot);
            ca.MarkNativeWarped();
            cb.StoreRemote(inputB,roomB,new Vector2(21,22),20f);
            cb.SelectDriver(inputB.Slot);
            cb.MarkNativeWarped();
            var decisionA = ca.Decision;
            var decisionB = cb.Decision;
            bool independentBeforeClear = ca.Driver==1 && cb.Driver==2 && ca.NativeWarped && cb.NativeWarped &&
                decisionA.HasValue && decisionA.Value.Frame.X==11 && decisionA.Value.Room==roomA &&
                decisionB.HasValue && decisionB.Value.Frame.X==22 && decisionB.Value.Room==roomB;

            a.ClearRatMaze();
            RatMazeInput? kept;
            Check(cb.TryReadRemote(2,frameB,20f,out kept) && kept.HasValue &&
                kept.Value.Frame.Slot==2 && kept.Value.Frame.Sequence==9 && kept.Value.Frame.X==22 &&
                kept.Value.Room==roomB && kept.Value.Center.x==21,"clearing Rat Maze A erased or changed B input cache");
            var afterB = cb.Decision;
            Check(cb.Driver==2 && cb.NativeWarped && afterB.HasValue && afterB.Value.Frame.Sequence==9 &&
                afterB.Value.Frame.X==22 && afterB.Value.Room==roomB && afterB.Value.Center.x==21,
                "clearing Rat Maze A changed B driver, decision or warp");
            RatMazeInput? removed;
            Check(!ca.TryReadRemote(1,frameA,20f,out removed) && !removed.HasValue &&
                ca.Driver==-1 && !ca.HasDecision && !ca.NativeWarped,"clearing Rat Maze A left its input state");
            Check(independentBeforeClear,"concurrent Rat Maze instances must hold different inputs and drivers");
            return checks-before;
        }
        public static int RunLocalOwnerIsolation() {
            int before = checks;
            var a = Instance = new EtgMultiplayerPlugin();
            var b = new EtgMultiplayerPlugin();
            a.ratMazeBaseline.MarkApplied(17);
            b.ratMazeBaseline.MarkApplied(29);
            Check(a.ratMazeBaseline.AppliedSequence==17 && b.ratMazeBaseline.AppliedSequence==29,
                "applied sequence crossed Rat Maze owners after B write");
            b.ResetRatMazeRecoveryBaseline();
            Check(a.ratMazeBaseline.AppliedSequence==17 && b.ratMazeBaseline.AppliedSequence==0,
                "resetting B changed A's applied sequence or did not clear B");

            var roomA = new RoomHandler();
            var roomB = new RoomHandler();
            a.ratMazeInputCore.StoreHost(roomA,new Vector2(1,2),new RatMazeInputFrame { Slot=0, X=11 });
            a.ratMazeInputCore.SelectDriver(0);
            b.ratMazeInputCore.StoreHost(roomB,new Vector2(3,4),new RatMazeInputFrame { Slot=0, X=22 });
            b.ratMazeInputCore.SelectDriver(0);
            var localA = a.ratMazeInputCore.Decision;
            var localB = b.ratMazeInputCore.Decision;
            Check(a.ratMazeInputCore.Driver==0 && localA.HasValue && localA.Value.Frame.X==11 &&
                localA.Value.Room==roomA,"B overwrote A's live local slot-0 decision");
            Check(b.ratMazeInputCore.Driver==0 && localB.HasValue && localB.Value.Frame.X==22 &&
                localB.Value.Room==roomB,"B did not retain its own local slot-0 decision");
            return checks-before;
        }
        static void CheckPendingExit() {
            var host = Instance = new EtgMultiplayerPlugin { IsClient = false };
            var client = new EtgMultiplayerPlugin { clientRecoveryRequired = true };
            var ctrl = new ResourcefulRatMazeSystemController();
            client.ratMazeTailState.ratMazeController = ctrl;
            var player = GameManager.Instance.PrimaryPlayer;
            player.position = player.UnitBottomLeft = new Vector2(2, 3);
            host.ratMazeInputCore.SelectDriver(0);
            RatMazeOcclusionPostfix();
            RatMazeUpdatePostfix(ctrl, true, 1, 1, 0, true, true);
            byte[] transition = host.sent;
            client.HandleRatMazeState(transition);
            Check(client.ratMazeBaseline.StoredFrame.Value.Occlusion && !client.ApplyRatMazeBaseline(),
                "exit waits for recovery");
            player.position = player.UnitBottomLeft = new Vector2(9, 3);
            host.TickRatMaze(0.75f);
            client.HandleRatMazeState(host.sent);
            client.clientRecoveryApplied = true;
            Check(client.ApplyRatMazeBaseline() && client.moves == 1 && client.lastMove.Occlusion && client.lastMove.X == 2,
                "heartbeat lost the pending exit or changed its landing");
            client.HandleRatMazeState(host.sent);
            Check(client.ApplyRatMazeBaseline() && client.moves == 1 && client.ratMazeBaseline.StoredFrame.Value.X == 9,
                "applied exit must allow position refresh without replay");

            client.ResetRatMazeRecoveryBaseline();
            client.HandleRatMazeState(transition);
            var refresh = host.ratMazeBaseline.StoredFrame.Value;
            refresh.Room = 8;
            client.HandleRatMazeState(RatMazeWire.Write(refresh, Magic, ProtocolRevision));
            Check(client.ratMazeBaseline.StoredFrame.Value.Room == 8 && !client.ratMazeBaseline.StoredFrame.Value.Occlusion,
                "exit leaked into a different room");
            client.HandleRatMazeState(transition);
            refresh.Room = 7;
            refresh.Move = false;
            client.HandleRatMazeState(RatMazeWire.Write(refresh, Magic, ProtocolRevision));
            Check(client.ApplyRatMazeBaseline() && client.moves == 1, "withdrawn move replayed");
            client.ResetRatMazeRecoveryBaseline();
            client.HandleRatMazeState(transition);
            client.Receive(2, 12, true);
            Check(client.ApplyRatMazeBaseline() && client.lastMove.X == 12 && !client.lastMove.Occlusion,
                "previous exit leaked into new progress");
        }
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
            CheckPendingExit();
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649'
$baselineChecks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
$inputChecks = [EtgMultiplayer.EtgMultiplayerPlugin]::RunInputSelection()
$ownershipChecks = [EtgMultiplayer.EtgMultiplayerPlugin]::RunInputOwnership()
$localOwnerChecks = [EtgMultiplayer.EtgMultiplayerPlugin]::RunLocalOwnerIsolation()
"PASS Rat Maze: sources=$($index.Sources.Count) controls baseline=$($controls.Count) input=$($inputControls.Count) violations=0; $rejected; runtime baseline=$baselineChecks input=$inputChecks ownership=$ownershipChecks localOwners=$localOwnerChecks C#5"
