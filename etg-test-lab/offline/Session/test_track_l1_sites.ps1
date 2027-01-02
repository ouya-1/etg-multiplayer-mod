#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.EtgMultiplayerHostDungeonLayoutStampCore'
$storage = 'hostDungeonLayoutFloor','hostDungeonLayoutEpoch','hostDungeonLayoutSeed'
$getters = 'Floor','Epoch','Seed'

# Match C# identifiers rather than source spelling; only writes bound to the stamp count.
function Get-StampSites($idx) {
    $core = Get-TestMember -Index $idx -Id "T:$coreName"
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        $text = $tree.ToString()
        if ($text -cnotmatch 'hostDungeonLayout|Floor|Epoch|Seed|\\[uU]') { continue }
        $node = $tree.GetRoot()
        $model = $null
        if ($text -cmatch '\\[uU]') {
            $tokens = foreach ($t in $node.DescendantTokens()) {
                if ($t.ValueText -cin $storage -or $t.ValueText -cin $getters) { $t }
            }
        } else {
            $tokens = foreach ($m in [regex]::Matches($text,'\b(?:hostDungeonLayout)?(?:Floor|Epoch|Seed)\b')) {
                $node.FindToken($m.Index,$false)
            }
        }
        foreach ($t in $tokens) {
            $name = $t.ValueText
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($name -cnotin $storage -and $name -cnotin $getters) { continue }
            $inside = $tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($t.Span)
            if (!$inside -and $name -cin $storage) { "stale:$name"; continue }
            $id = $t.Parent
            if ($id.Kind().ToString() -ne 'IdentifierName') { continue }
            $lhs = $id
            if ($id.Parent.Kind().ToString() -eq 'SimpleMemberAccessExpression' -and $id.Parent.Name -eq $id) { $lhs = $id.Parent }
            while ($lhs.Parent.Kind().ToString() -eq 'ParenthesizedExpression') { $lhs = $lhs.Parent }
            $op = $lhs.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) {
                $kind = $op.OperatorToken.Text
            } elseif ($op.Kind().ToString() -in 'PreIncrementExpression','PreDecrementExpression','PostIncrementExpression','PostDecrementExpression') {
                $kind = $op.OperatorToken.Text
            } elseif ($op.Kind().ToString() -eq 'Argument' -and $op.RefKindKeyword.Text -in 'ref','out') {
                $kind = $op.RefKindKeyword.Text
            } else { continue }
            if (!$model) { $model = $idx.Compilation.GetSemanticModel($tree) }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id)
            $sym = $info.Symbol
            if (!$sym -and $info.CandidateSymbols.Length -eq 1) { $sym = $info.CandidateSymbols[0] }
            if (!$sym -or $sym.ContainingType.ToString() -cne $coreName) { continue }
            if (!$inside) { "external:$kind"; continue }
            $method = $model.GetEnclosingSymbol($id.SpanStart,[Threading.CancellationToken]::None)
            "$($method.Name):$name$kind$($op.Right)"
        }
    }
}

$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$currentPaths = @($index.Sources.Keys)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$core = Get-TestMember -Index $index -Id "T:$coreName"
$holder = Get-TestMember -Index $index -Id "F:$plugin.hostLayoutStamp"
if ($core.Path -cne (Resolve-CurrentSource 'EtgMultiplayerHostDungeonLayoutStampCore.cs') -or
    ($core.Node.Modifiers.Text -join ' ') -cne 'internal sealed' -or
    ($holder.Source -replace '\s','') -cne 'privatereadonlyEtgMultiplayerHostDungeonLayoutStampCorehostLayoutStamp=newEtgMultiplayerHostDungeonLayoutStampCore();') { throw 'Invalid stamp or holder' }
$type = $index.Compilation.GetTypeByMetadataName($plugin)
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($type,[object[]]@())
$fields = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared })
if (@($fields | Where-Object { $_.Type.ToString() -ceq $coreName }).Count -ne 1) { throw 'Expected single owner' }
$d = Resolve-CurrentSource 'EtgMultiplayerDungeonLayout.cs'
$g = Resolve-CurrentSource 'EtgMultiplayerGenerationAuthority.cs'
$df = @($fields | Where-Object { $_.DeclaringSyntaxReferences.SyntaxTree.FilePath -ceq $d })
$gf = @($fields | Where-Object { $_.DeclaringSyntaxReferences.SyntaxTree.FilePath -ceq $g })
if (($df.Name -join ',') -cne 'hostLayoutSnapshot,hostLayoutStamp,dungeonLayoutsCaptured,dungeonLayoutsReplayed' -or
    $gf.Name -cnotcontains 'generationAssemblyWindow' -or $gf.Count -ne 21 -or $gf.Name -cnotcontains 'generationAuthorityTailState' -or
    $gf.Name -cnotcontains 'generationWait') { throw 'Layout or authority fields changed' }
$wait = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerGenerationWaitCore'
$initializers = foreach ($name in $storage) {
    $field = Get-TestMember -Index $index -Id "F:$coreName.$name"
    if (($field.Node.Modifiers.Text -join '') -cne 'private') { throw "Not private instance storage: $name" }
    if ($field.Node.Declaration.Variables[0].Initializer) { $field.Source }
}
if (($initializers -join '') -cne 'private int hostDungeonLayoutFloor = -1;') { throw 'Initial stamp' }
foreach ($name in $getters) {
    $prop = Get-TestMember -Index $index -Id "P:$coreName.$name"
    if (($prop.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw "Invalid getter: $name" }
}
$expected = 'Capture:hostDungeonLayoutFloor=generation','Capture:hostDungeonLayoutEpoch=epoch','Capture:hostDungeonLayoutSeed=seed',
            'Reset:hostDungeonLayoutFloor=-1','Reset:hostDungeonLayoutEpoch=0u','Reset:hostDungeonLayoutSeed=0'
$probe = New-TestInputIndex -VirtualSource @(@{Path='Stamp.cs';Text=[IO.File]::ReadAllText($core.Path)},@{Path='Probe.cs';Text=@'
using Stamp = EtgMultiplayer.EtgMultiplayerHostDungeonLayoutStampCore;
class Probe {
    class Other { public int Floor; }
    void Mutate(ref int f, out uint e) { e = 1; }
    void Test(Stamp stamp, Other other) {
        var alias = stamp;
        alias.hostDungeonLayout\u0053eed = 1;
        alias.\u0046loor = 1; (alias.Epoch) += 2; ++alias.Seed; alias.Floor--;
        Mutate(ref alias.Floor, out alias.Epoch);
        other.Floor = alias.Floor;
    }
}
'@})
$controls = @(Get-StampSites $probe)
$negative = 'stale:hostDungeonLayoutSeed','external:=','external:+=','external:++','external:--','external:ref','external:out'
if (($controls -join ',') -cne (($expected + $negative) -join ',')) { throw "Negative controls: $controls" }
$sites = @(Get-StampSites $index)
if (($sites -join ',') -cne ($expected -join ',')) { throw "Unexpected stamp writes or stale storage: $sites" }

function Method($name) {
    $refs = @($members | Where-Object Name -CEQ $name | ForEach-Object DeclaringSyntaxReferences)
    if ($refs.Count -ne 1) { throw "Expected one $name" }
    $refs[0].GetSyntax([Threading.CancellationToken]::None).ToString()
}
$record = Method RecordDungeonLayout
$clear = Method ClearGenAuthority
$publish = Method CaptureHostGenAuthoritySnapshot
if (!($record -replace '\s','').Contains('hostLayoutSnapshot.VerifyAndCapture(snapshot,check,floor,flow);hostLayoutStamp.Capture(floor.generation,floor.epoch,floor.seed);dungeonLayoutsCaptured++;') -or
    !($clear -replace '\s','').Contains('hostLayoutSnapshot.Clear();hostLayoutStamp.Reset();') -or
    !($publish -replace '\s','').Contains('if(!hostLayoutSnapshot.HasSnapshot||hostLayoutStamp.Floor!=floor||hostLayoutStamp.Epoch!=sessionEpoch||currentFloorDescriptor==null||hostLayoutStamp.Seed!=currentFloorDescriptor.seed)')) { throw 'Stamp operation order' }
$equal = Get-TestMember -Index $index -TypeName EtgMultiplayer.DungeonLayoutCodec -Kind Method -Name EqualBytes

# Use the real plugin methods, including the coroutine, byte comparison, publication codec and clear.
# Stub only the game objects, layout serialization and logging; no game files or output assemblies.
$declarations = foreach ($field in $df + $gf) {
    if ($field.Name -in 'cfgBoundedGenAuthority','dungeonLayoutsReplayed') { continue }
    (Get-TestMember -Index $index -Id "F:$plugin.$($field.Name)").Source
}
$code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.IO;
using System.Reflection;
using EtgMultiplayer.Dungeonator;
$([IO.File]::ReadAllText($core.Path))
$([IO.File]::ReadAllText($wait.Path))
namespace EtgMultiplayer {
    namespace Dungeonator {
        public class RoomHandler { public bool remoteAward; }
        public class Dungeon {
            public GameManager.LevelOverrideState LevelOverrideType;
            public object data = new object();
            public int BossMasteryTokenItemId = 467;
            public bool HasGivenMasteryToken;
            public GlobalDungeonData tileIndices = new GlobalDungeonData();
        }
    }
    public class GlobalDungeonData {
        public enum ValidTilesets { MINEGEON, CATACOMBGEON }
        public ValidTilesets tilesetId = ValidTilesets.CATACOMBGEON;
    }
    class PlayerController { public int MasteryTokensCollectedThisRun { get; set; } }
    public class GameManager {
        public enum LevelOverrideState { Normal, FOYER }
        public static bool HasInstance = true;
        public Dungeon Dungeon = new Dungeon();
        internal PlayerController PrimaryPlayer = new PlayerController();
        public static GameManager Instance = new GameManager();
        public Dungeonator.Dungeon BestGenerationDungeonPrefab = new Dungeonator.Dungeon();
    }
    class AccessTools {
        public static FieldInfo Field(Type t, string name) { return t.GetField(name); }
    }
    class FloorDescriptor {
        public int generation = 4, seed = -11;
        public uint epoch = 8u;
        public string scene = "Keep";
    }
    class DungeonData {
        public List<int> rooms = new List<int>();
        public byte[] bytes = new byte[] { 1, 2, 255 };
    }
    class DungeonFlow { public string name = "flow"; }
    class LoopDungeonGenerator {
        public int m_lastAssignedSeed = -11;
        public DungeonFlow m_assignedFlow = new DungeonFlow();
        public DungeonData DeferredGeneratedData = new DungeonData();
    }
    class DungeonLayoutCodec {
        public static bool ValidatePayload(byte[] data, uint epoch, int floor, int seed, string scene, out string failure) {
            failure = null;
            return data != null;
        }
        public static bool corrupt;
        public static int encodes;
        public static byte[] Encode(DungeonData data, uint epoch, int floor, int seed, string scene, string flow) {
            encodes++;
            return data.bytes;
        }
        public static DungeonData Decode(byte[] payload, uint epoch, int floor, int seed, string scene, bool replay) {
            DungeonData data = new DungeonData();
            data.bytes = (byte[])payload.Clone();
            if (corrupt) data.bytes[0]++;
            return data;
        }
        $($equal.Source)
    }
    public class EtgMultiplayerPlugin {
        $(($declarations -join [Environment]::NewLine))
        $((Get-TestMember -Index $index -Id "T:$plugin.GenerationAuthorityTailState").Source)
        $((Get-TestMember -Index $index -Id "T:$plugin.GenerationAssemblyWindowCore").Source)
        $((Get-TestMember -Index $index -Id "T:$plugin.HostDungeonLayoutSnapshotCore").Source)
        $((Get-TestMember -Index $index -Id "T:$plugin.GenerationSpiceStageCore").Source)
        $((Get-TestMember -Index $index -Id "F:$plugin.generationSpice").Source)
        $((Get-TestMember -Index $index -Id "F:$plugin.DungeonLayoutKey").Source)
        $((Get-TestMember -Index $index -Id "F:$plugin.GenerationSpiceKey").Source)
        $(Method OwnsDungeonLayout)
        $record
        $clear
        $publish
        $(Method ComputeGenAuthSha256)
        $(Method EncodeGenAuthoritySnapshot)
        $(Method DecodeGenAuthoritySnapshot)
        $(Method ApplyHostGenAuthoritySnapshot)
        $(Method OpenGenerationDiag)
        $(Method BossMasteryPerPlayerPostfix)
        $(Method HollowGenerationMastery)
        $(foreach ($n in 'GenerationMasteryKey','generationMastery','teamMasteryThisRun','genDiagSeen','genDiagOpen','genDiagOrder','genDiagSeqHash','genDiagCalls','genDiagFlow','genDiagFloor','genDiagOpenedAt','genDiagInputs') {
            (Get-TestMember -Index $index -Id "F:$plugin.$n").Source
        })
        static EtgMultiplayerPlugin Instance;
        bool IsClient, hosting = true, hostContinuationPending;
        int localLayoutFloor = -1;
        uint localLayoutHash;
        class Time { internal static float unscaledTime; }
        class CheckpointPlayer { internal Inventory inventory; }
        class Inventory { internal List<RecoveryEquipment> passives; }
        class RecoveryEquipment { internal RecoveryEquipment state; internal int pickupId; }
        class SevenLeafCloverItem {}
        class PickupObjectDatabase { internal static object GetById(int id) { return null; } }
        class Checkpoint { internal Dictionary<int, CheckpointPlayer> players; internal bool teamMastery; }
        Checkpoint continuingHostCheckpoint, checkpointGenerationContext;
        class Clover { internal void OpenGenerationSnapshot(bool held) {} internal void IncludeCheckpointClover() {} }
        Clover cloverGenerationReport = new Clover();
        bool RemoteTeamHasClover() { return false; }
        int SpiceLootCount(PlayerController p, bool secondary) { return 2; }
        string DescribeGenerationInputs() { return ""; }
        void ArmTimedOutFloorGate(FloorDescriptor floor, string reason) {}
        void ArmTimedOutFloorGate(uint epoch, int floor, string reason) {}
        class Restart { public bool requested; public void RequestFoyerRestart() { requested = true; } }
        Restart restartFlags = new Restart();
        void HandleBossMasteryCleared(RoomHandler room, Dungeon dungeon) {
            if (room.remoteAward) dungeon.HasGivenMasteryToken = true;
        }
        bool sessionStarted = true;
        uint sessionEpoch = 8u;
        public EtgMultiplayerPlugin() { generationSpice.CaptureHost(2); }
        FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
        LoopDungeonGenerator generator = new LoopDungeonGenerator();
        string lastLog;
        void LogBoth(string line) { lastLog = line; }
        static int checks;
        static void Check(bool ok, string label) {
            if (!ok) throw new Exception(label);
            checks++;
        }
        void Stamp(int floor, uint epoch, int seed, int count) {
            Check(hostLayoutStamp.Floor == floor && hostLayoutStamp.Epoch == epoch && hostLayoutStamp.Seed == seed
                && dungeonLayoutsCaptured == count && dungeonLayoutsReplayed == 0, "Unexpected stamp or counters");
        }
        void Assemble(int floor = 4) {
            generationAssemblyWindow.FreezeHostReads(new Dictionary<string,string> { { "saved", "frozen" } }, floor);
        }
        void Reject(int floor, string stage) {
            byte[] prior = hostGenAuthorityBytes;
            lastLog = null;
            CaptureHostGenAuthoritySnapshot(floor, null, null);
            Check(hostGenAuthorityBytes == prior && lastLog != null && lastLog.StartsWith(stage + " missing"), stage);
        }
        void Publish() {
            CaptureHostGenAuthoritySnapshot(4, new Dictionary<string,string> { { "saved", "late" } }, null);
            Dictionary<string,string> decoded = new Dictionary<string,string>();
            Dictionary<string,string> retained = new Dictionary<string,string>();
            generationAssemblyWindow.CopyHostReadsTo(retained);
            Check(hostGenAuthorityBytes != null && hostGenAuthorityEpoch == sessionEpoch && hostGenAuthorityFloor == 4
                && DecodeGenAuthoritySnapshot(Encoding.UTF8.GetString(hostGenAuthorityBytes), decoded) == 3
                && decoded["DL:1"] == Convert.ToBase64String(generator.DeferredGeneratedData.bytes) && decoded["saved"] == "frozen"
                && decoded["P:Spice"] == "2" && generationAssemblyWindow.HostReadCount == 1 && !retained.ContainsKey("DL:1") && retained["saved"] == "frozen", "Publication");
        }
        IEnumerator Start() {
            IEnumerator it = RecordDungeonLayout(generator, new int[] { 42 }).GetEnumerator();
            Check(it.MoveNext() && (int)it.Current == 42, "Original coroutine");
            return it;
        }
        void Exercise() {
            const string missing = "DUNGEON-LAYOUT";
            Stamp(-1, 0, 0, 0);
            Assemble();
            IEnumerator it = Start();
            currentFloorDescriptor = new FloorDescriptor();
            Check(!it.MoveNext() && !hostLayoutSnapshot.HasSnapshot, "Stale descriptor");
            Reject(4, missing);
            it = Start();
            sessionStarted = false;
            Check(!it.MoveNext() && DungeonLayoutCodec.encodes == 0, "Lost authority");
            sessionStarted = true;
            Reject(4, missing);
            DungeonLayoutCodec.corrupt = true;
            bool failed = false;
            try { Start().MoveNext(); } catch (InvalidDataException) { failed = true; }
            Check(failed && !hostLayoutSnapshot.HasSnapshot, "Roundtrip rejection");
            Stamp(-1, 0, 0, 0);
            Reject(4, missing);

            DungeonLayoutCodec.corrupt = false;
            Check(!Start().MoveNext() && hostLayoutSnapshot.HasSnapshot &&
                hostLayoutSnapshot.EncodeForPublication() == Convert.ToBase64String(generator.DeferredGeneratedData.bytes), "Capture");
            Stamp(4, 8, -11, 1);
            byte[] saved = Convert.FromBase64String(hostLayoutSnapshot.EncodeForPublication());
            byte original = generator.DeferredGeneratedData.bytes[0]; generator.DeferredGeneratedData.bytes[0] ^= 1;
            Check(hostLayoutSnapshot.EncodeForPublication() == Convert.ToBase64String(saved), "Verified snapshot does not alias generator buffer");
            generator.DeferredGeneratedData.bytes[0] = original;
            hostLayoutSnapshot.Clear();
            Reject(4, missing);
            hostLayoutSnapshot.VerifyAndCapture(saved, DungeonLayoutCodec.Decode(saved,8,4,-11,"Keep",false), currentFloorDescriptor, "flow");
            Assemble(5);
            Reject(5, missing);
            Assemble();
            sessionEpoch++;
            Reject(4, missing);
            sessionEpoch--;
            currentFloorDescriptor = null;
            Reject(4, missing);
            currentFloorDescriptor = new FloorDescriptor();
            currentFloorDescriptor.seed++;
            Reject(4, missing);
            currentFloorDescriptor.seed--;
            generationAssemblyWindow.Reset();
            Reject(4, "GENAUTH");
            Assemble(3);
            Reject(4, "GENAUTH");
            Assemble();
            Publish();

            sessionEpoch = currentFloorDescriptor.epoch = 9;
            currentFloorDescriptor.seed = generator.m_lastAssignedSeed = 13;
            generator.DeferredGeneratedData.bytes = new byte[] { 4, 5 };
            Reject(4, missing);
            Check(!Start().MoveNext(), "Same floor replacement");
            Stamp(4, 9, 13, 2);
            Publish();
            EtgMultiplayerPlugin other = new EtgMultiplayerPlugin();
            other.Stamp(-1, 0, 0, 0);
            Check(!other.Start().MoveNext(), "Second instance");
            Stamp(4, 9, 13, 2);
            for (int i = 0; i < 2; i++) {
                Check(generationWait.BeginIfChanged(4, 12f), "New wait after clear");
                ClearGenAuthority();
                Check(generationWait.Elapsed(13f) == 13f, "Wait start reset");
                Stamp(-1, 0, 0, 2);
                Check(!hostLayoutSnapshot.HasSnapshot && hostGenAuthorityBytes == null && !generationAssemblyWindow.HasHostReadsFor(4)
                    && typeof(GenerationAssemblyWindowCore).GetField("hostAssemblyReads",BindingFlags.Instance | BindingFlags.NonPublic).GetValue(generationAssemblyWindow) == null, "Clear");
                Reject(4, missing);
                other.Stamp(4, 8, -11, 1);
            }
        }
        void MasteryCases() {
            GameManager gm = GameManager.Instance;
            var player = gm.PrimaryPlayer;
            Instance = this;
            BossMasteryPerPlayerPostfix(new RoomHandler());
            OpenGenerationDiag();
            Check(HollowGenerationMastery(player) == 0, "no award");
            BossMasteryPerPlayerPostfix(new RoomHandler { remoteAward = true });
            Check(HollowGenerationMastery(player) == 0, "late award does not change floor input");
            gm.Dungeon = new Dungeon();
            OpenGenerationDiag();
            Check(HollowGenerationMastery(player) == 1 && player.MasteryTokensCollectedThisRun == 0,
                "remote-only generation survives floor and roster loss without host credit");
            generationAssemblyWindow.FreezeHostReads(genDiagSeen, 4);
            Check(!Start().MoveNext(), "layout capture for guest replay");
            CaptureHostGenAuthoritySnapshot(4, null, null);
            string encoded = Encoding.UTF8.GetString(hostGenAuthorityBytes);
            var guest = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            Instance = guest;
            guest.ApplyHostGenAuthoritySnapshot(4, 8, encoded);
            guest.OpenGenerationDiag();
            Check(HollowGenerationMastery(player) == 1 && !guest.restartFlags.requested, "fresh guest on rejoin");
            player.MasteryTokensCollectedThisRun = 3;
            gm.BestGenerationDungeonPrefab.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.MINEGEON;
            Check(HollowGenerationMastery(player) == 3, "other tileset");
            gm.BestGenerationDungeonPrefab.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.CATACOMBGEON;
            var snapshot = new Dictionary<string,string>();
            DecodeGenAuthoritySnapshot(encoded, snapshot);
            snapshot[GenerationMasteryKey] = "0";
            guest.ApplyHostGenAuthoritySnapshot(4, 8, EncodeGenAuthoritySnapshot(snapshot));
            Check(HollowGenerationMastery(player) == 0 && player.MasteryTokensCollectedThisRun == 3,
                "authoritative false overrides previous true and personal credit");
            snapshot.Remove(GenerationMasteryKey);
            guest.ApplyHostGenAuthoritySnapshot(4, 8, EncodeGenAuthoritySnapshot(snapshot));
            Check(guest.restartFlags.requested, "missing input rejected");
            guest.sessionStarted = false;
            Check(HollowGenerationMastery(player) == 3, "offline uses native count");
            Instance = new EtgMultiplayerPlugin();
            gm.Dungeon.HasGivenMasteryToken = true;
            BossMasteryPerPlayerPostfix(new RoomHandler());
            Instance.OpenGenerationDiag();
            Check(HollowGenerationMastery(player) == 1, "native award");
            Instance.checkpointGenerationContext = new Checkpoint { teamMastery = false };
            Instance.OpenGenerationDiag();
            Check(HollowGenerationMastery(player) == 0, "saved layout takes precedence on restore");
            Instance.checkpointGenerationContext = null;
            Instance.OpenGenerationDiag();
            Check(HollowGenerationMastery(player) == 1, "next floor uses the restored run's team award");
            Instance.ClearGenAuthority();
            Check(HollowGenerationMastery(player) == 0, "session reset discards the previous floor input");
            Instance.OpenGenerationDiag();
            Check(HollowGenerationMastery(player) == 0 && genDiagSeen[GenerationMasteryKey] == "0"
                && player.MasteryTokensCollectedThisRun == 3, "new run publishes zero even before native player reset");
        }
        public static int Run() {
            new EtgMultiplayerPlugin().Exercise();
            new EtgMultiplayerPlugin().MasteryCases();
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS L1: sources=$($index.Sources.Count) layout=6->4 authority=25->24(L1),21(P2) initializers=1 runtimeWrites=$($sites.Count) externalWrites=0 staleNames=0 controls=$($negative.Count) checks=$checks C#5"
