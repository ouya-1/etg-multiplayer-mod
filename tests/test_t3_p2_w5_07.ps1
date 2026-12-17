# Offline only: Roslyn ownership audit; execute real production code projected into an in-memory C#5 assembly.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path "$PSScriptRoot/../src").Path
$it = 'Gameplay/ItemsAndOther/Items'
$corePath = (Resolve-Path "$src/$it/EtgMultiplayerCloverGenerationReportCore.cs").Path
$cloverPath = (Resolve-Path "$src/$it/EtgMultiplayerClover.cs").Path
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$types = @{ cloverReportSequence='uint'; cloverReportTimer='float'; generationRemoteClover='bool' }
$pattern = '(?:cloverReportSequence|cloverReportTimer|generationRemoteClover|cloverGenerationReport|\\[uU])'
$fields = @{}; $getters = 0; $owners = 0; $reader = 0
function Require($ok, [string]$why) { if (!$ok) { throw $why } }
function Compact($node) { $node.ToString() -replace '\s','' }
function RootOf([string]$file) { [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),$opts).GetRoot() }
function MethodOf($root, [string]$name) {
    $ms = @($root.DescendantNodes() | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    Require ($ms.Count -eq 1) "Missing or ambiguous method: $name"
    $ms[0]
}
function Audit([string]$code, [string]$path) {
    # Every file is scanned; include possible Unicode-escaped C# identifiers.
    if ($code -cnotmatch $pattern) { return }
    $tree = [CSharpSyntaxTree]::ParseText($code,$opts)
    $root = $tree.GetRoot()
    foreach ($trivia in $root.DescendantTrivia()) {
        if ($trivia.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $trivia.ToString() -cmatch '(cloverReportSequence|cloverReportTimer|generationRemoteClover|\\[uU])') {
            throw "Uninspected conditional target in $path"
        }
    }
    foreach ($n in $root.DescendantNodes()) {
        if ($n -is [FieldDeclarationSyntax]) {
            foreach ($v in $n.Declaration.Variables) {
                $key = $v.Identifier.ValueText
                if ($key -ceq 'cloverGenerationReport') {
                    Require ($path -eq $cloverPath -and $n.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
                        $n.Modifiers.ToString() -ceq 'private readonly' -and $n.Declaration.Type.ToString() -ceq 'CloverGenerationReportCore' -and
                        (Compact $v.Initializer.Value) -ceq 'newCloverGenerationReportCore()') 'Owner must be private, readonly and per instance'
                    $script:owners++
                }
                if ($key -cnotin $types.Keys) { continue }
                Require ($path -eq $corePath -and $n.Parent.Identifier.ValueText -ceq 'CloverGenerationReportCore' -and
                    $n.Modifiers.ToString() -ceq 'private' -and $n.Declaration.Type.ToString() -ceq $types[$key] -and !$fields.ContainsKey($key)) "Unexpected field: $key in $path"
                $fields[$key] = 1
            }
        } elseif ($n -is [PropertyDeclarationSyntax] -and $n.Identifier.ValueText -cin $types.Keys) {
            Require ($path -eq $cloverPath -and $n.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
                $n.Identifier.ValueText -ceq 'generationRemoteClover' -and $n.Type.ToString() -ceq 'bool' -and
                (Compact $n.AccessorList) -ceq '{get{returncloverGenerationReport.RemoteForGeneration;}}') "Unexpected facade in $path"
            $script:getters++
        } elseif ($n -is [IdentifierNameSyntax] -and $n.Identifier.ValueText -ceq 'generationRemoteClover' -and
                  [IO.Path]::GetFileName($path) -ceq 'EtgMultiplayerGenerationAuthority.cs') { $script:reader++ }

        if ($n -is [AssignmentExpressionSyntax]) { $lhs = $n.Left }
        elseif ($n -is [ArgumentSyntax] -and $n.RefKindKeyword.ValueText -cin 'ref','out') { $lhs = $n.Expression }
        elseif (($n -is [PrefixUnaryExpressionSyntax] -or $n -is [PostfixUnaryExpressionSyntax]) -and
                $n.OperatorToken.ValueText -cin '++','--') { $lhs = $n.Operand }
        else { continue }
        while ($lhs -is [ParenthesizedExpressionSyntax]) { $lhs = $lhs.Expression }
        if ($lhs -is [MemberAccessExpressionSyntax]) { $lhs = $lhs.Name }
        if ($lhs -isnot [IdentifierNameSyntax] -or $lhs.Identifier.ValueText -cnotin $types.Keys) { continue }
        $scope = $n.Parent
        while ($scope -and $scope -isnot [TypeDeclarationSyntax]) { $scope = $scope.Parent }
        if ($path -ne $corePath -or $scope.Identifier.ValueText -cne 'CloverGenerationReportCore' -or $n -is [ArgumentSyntax]) {
            throw "Forbidden target write/escape: $($lhs.Identifier.ValueText) in $path"
        }
    }
}
$files = @(Get-ChildItem $src -Filter '*.cs' -File -Force -Recurse)
foreach ($f in $files) { Audit ([IO.File]::ReadAllText($f.FullName)) $f.FullName }
Require ($fields.Count -eq 3 -and $owners -eq 1 -and $getters -eq 1 -and $reader -eq 1) 'Missing storage, owner, facade or GenerationAuthority reader'
$neg = 0
foreach ($bad in 'p.cloverReportSequence = 3;', '++p.cloverReportSequence;', 'p.cloverReportTimer -= 1f;',
                  'p.generationRemoteClover ^= true;', 'Call(ref p.cloverReportTimer);', 'Call(out p.generationRemoteClover);') {
    try { Audit "class Intruder { void F(){ $bad } }" '<negative>' }
    catch { if ($_.Exception.Message -notlike 'Forbidden target write/escape:*') { throw }; $neg++; continue }
    throw "Undetected negative control: $bad"
}
$coreSource = [IO.File]::ReadAllText($corePath)
$core = (RootOf $corePath).Members[0].Members[0]
foreach ($member in $core.Members) {
    if ($member -is [FieldDeclarationSyntax] -and $member.Modifiers.ToString() -ceq 'private' -and $member.Declaration.Type.ToString() -cin 'uint','float','bool') { continue }
    if ($member -is [PropertyDeclarationSyntax] -and $member.Type.ToString() -ceq 'bool' -and $member.AccessorList.Accessors.Count -eq 1 -and $member.AccessorList.Accessors[0].Keyword.ValueText -ceq 'get') { continue }
    if ($member -is [MethodDeclarationSyntax] -and $member.ReturnType.ToString() -cin 'uint','bool','void' -and $member.ParameterList.ToString() -cnotmatch '\b(ref|out)\b') { continue }
    throw "Non-scalar or mutable core surface: $member"
}
$reset = MethodOf $core 'ResetSession'
Require ((Compact $reset.Body) -ceq '{cloverReportSequence=0;cloverReportTimer=0f;generationRemoteClover=false;}') 'Reset order: sequence, timer, generation snapshot'
$combat = MethodOf (RootOf "$src/Gameplay/Combat/EtgMultiplayerCombat.cs") 'ResetCombatSession'
Require ((Compact $combat.Body) -cmatch 'peer.spiceSequence=0;\}cloverGenerationReport\.ResetSession\(\);foreach\(Peerpeerinpeers\.Values\)\{peer.hasClover=') 'Combat-session reset integration/order changed'

# Execute the production packet/timer logic and the original generation admission/host snapshot block.
$clover = (RootOf $cloverPath).Members[0].Members[0]
$keep = 'CloverNative32','MsgCloverReport','CloverHoldingFlag','ChestFriendshipHoldingFlag','BankBagHoldingFlag',
        'RewardPassiveHoldingMask','cloverGenerationReport','generationRemoteClover','PublishCloverReport','TickClover','RemoteTeamHasClover'
$members = foreach ($m in $clover.Members) {
    $id = if ($m -is [FieldDeclarationSyntax]) { $m.Declaration.Variables[0].Identifier.ValueText } else { $m.Identifier.ValueText }
    if ($id -cin $keep) { $m.ToFullString() }
}
Require ($members.Count -eq $keep.Count) 'Incomplete clover projection'
$diag = MethodOf (RootOf "$src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerLayoutBarrier.cs") 'OpenGenerationDiag'
$hostBlock = @($diag.Body.Statements | Where-Object { $_ -is [IfStatementSyntax] -and ($_.ToString()).Contains('OpenGenerationSnapshot') })
Require ($hostBlock.Count -eq 1 -and (Compact $hostBlock[0].Condition) -ceq '!IsClient' -and
    (Compact $diag.Body.Statements[0]) -ceq 'if(!sessionStarted||currentFloorDescriptor==null)return;') 'Generation admission/role changed'
$projection = "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {" + ($members -join [Environment]::NewLine) +
    "private void Snapshot(){ " + $diag.Body.Statements[0].ToString() + $hostBlock[0].ToString() + '} } }'
$fixture = @'
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        class PlayerController { public List<PassiveItem> passiveItems = new List<PassiveItem>(); }
        class GameManager { public static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer = new PlayerController(); }
        class PassiveItem { public PlayerController Owner { get; set; } public static bool IsFlagSetForCharacter(PlayerController p, Type t) { return t == typeof(SevenLeafCloverItem); } }
        class SevenLeafCloverItem : PassiveItem {} class AmazingChestAheadItem : PassiveItem {} class BankBagItem : PassiveItem {}
        const uint Magic = 0x78563412u; const byte ProtocolRevision = 255; byte mySlot = 2;
        bool IsClient, sessionStarted = true, ready = true, failSend; readonly object manualPeer = new object();
        int sends; byte[] packetSent; bool LocalVitalsReady(){ return ready; }
        void SendWorldPacket(byte[] packet, object peer){ if(failSend) throw new InvalidOperationException(); packetSent = packet; sends++; }
        class Peer { public int assignedSlot; public float lastRx; public bool recoveryRequired, transportRecoveryPending, hasClover; }
        readonly Dictionary<int,Peer> peers = new Dictionary<int,Peer>(); const float PeerTimeout = 10f;
        class State { public int pickupId; } class RecoveryEquipment { public State state = new State(); }
        class Inventory { public List<RecoveryEquipment> passives = new List<RecoveryEquipment>(); }
        class CheckpointPlayer { public Inventory inventory = new Inventory(); }
        class Checkpoint { public Dictionary<int,CheckpointPlayer> players = new Dictionary<int,CheckpointPlayer>(); }
        class PickupObjectDatabase { public static object GetById(int id){ return id == 42 ? new SevenLeafCloverItem() : null; } }
        object currentFloorDescriptor = new object(); bool hostContinuationPending; Checkpoint continuingHostCheckpoint;
        static CheckpointPlayer CP(int id) { var p = new CheckpointPlayer(); var e = new RecoveryEquipment(); e.state.pickupId = id; p.inventory.passives.Add(e); return p; }
        static int checks;
        static void Check(bool ok, string name){ if(!ok) throw new Exception(name); checks++; }
        static FieldInfo Field(string name){ return typeof(CloverGenerationReportCore).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); }
        uint Seq(){ return (uint)Field("cloverReportSequence").GetValue(cloverGenerationReport); }
        float Timer(){ return (float)Field("cloverReportTimer").GetValue(cloverGenerationReport); }
        public static int Exercise(){
            var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
            Check(a.Seq()==0 && a.Timer()==0f && !a.generationRemoteClover && b.Seq()==0 && b.Timer()==0f && !b.generationRemoteClover,"defaults");
            a.TickClover(1f); Check(a.sends==0 && a.Timer()==0f,"host cannot report");
            a.IsClient = true; a.sessionStarted=false; a.TickClover(1f); Check(a.sends==0 && a.Timer()==0f,"inactive client");
            a.sessionStarted=true; a.ready=false; a.TickClover(0f); Check(a.Seq()==0 && a.Timer()==0f,"vitals not ready");
            a.ready=true; a.TickClover(0f);
            Check(a.sends==1 && a.Seq()==1 && a.Timer()==0.5f,"first report and rearm");
            Check(a.packetSent.Length==12 && BitConverter.ToUInt32(a.packetSent,0)==Magic && a.packetSent[4]==0x5C &&
                a.packetSent[5]==2 && a.packetSent[6]==1 && a.packetSent[7]==255 && BitConverter.ToUInt32(a.packetSent,8)==1,"wire");
            a.TickClover(0.25f); Check(a.sends==1 && a.Timer()==0.25f,"not due");
            a.TickClover(0.25f); Check(a.sends==2 && a.Seq()==2 && a.Timer()==0.5f,"exact boundary");
            Field("cloverReportSequence").SetValue(a.cloverGenerationReport,uint.MaxValue-1);
            a.PublishCloverReport(); Check(BitConverter.ToUInt32(a.packetSent,8)==uint.MaxValue,"max sequence");
            a.PublishCloverReport(); Check(BitConverter.ToUInt32(a.packetSent,8)==1,"wrap skips zero");
            a.failSend=true; bool threw=false; try { a.TickClover(0.75f); } catch (InvalidOperationException){ threw=true; }
            Check(threw && a.Seq()==2 && a.Timer()==-0.25f,"advance before send; no rearm on exception");
            a.failSend=false; a.TickClover(0f); Check(a.Seq()==3 && a.Timer()==0.5f,"retry when overdue");
            var p = new Peer { assignedSlot=1,hasClover=true }; a.peers.Add(1,p);
            a.Snapshot(); Check(!a.generationRemoteClover,"client cannot refresh snapshot");
            a.IsClient=false; a.Snapshot(); Check(a.generationRemoteClover,"live eligible remote");
            p.hasClover=false; Check(a.generationRemoteClover,"snapshot stays frozen");
            a.Snapshot(); Check(!a.generationRemoteClover,"new window replaces snapshot");
            p.hasClover=true; p.assignedSlot=0; a.Snapshot(); Check(!a.generationRemoteClover,"live host excluded");
            p.assignedSlot=1; p.lastRx=PeerTimeout; a.Snapshot(); Check(!a.generationRemoteClover,"timed-out peer");
            p.lastRx=0f; p.recoveryRequired=true; a.Snapshot(); Check(!a.generationRemoteClover,"recovery peer");
            p.recoveryRequired=false; p.transportRecoveryPending=true; a.Snapshot(); Check(!a.generationRemoteClover,"transport recovery");
            a.hostContinuationPending=true; a.Snapshot(); Check(!a.generationRemoteClover,"no checkpoint"); a.continuingHostCheckpoint=new Checkpoint();
            a.continuingHostCheckpoint.players.Add(0,CP(42)); a.continuingHostCheckpoint.players.Add(2,CP(3));
            a.Snapshot(); Check(!a.generationRemoteClover,"host checkpoint or wrong item");
            a.continuingHostCheckpoint.players.Add(3,CP(42)); a.hostContinuationPending=false; a.Snapshot(); Check(!a.generationRemoteClover,"not continuing");
            a.hostContinuationPending=true; a.Snapshot(); Check(a.generationRemoteClover,"continuing non-host passive");
            a.hostContinuationPending=false; a.sessionStarted=false; a.Snapshot(); Check(a.generationRemoteClover,"inactive keeps snapshot");
            a.sessionStarted=true; a.currentFloorDescriptor=null; a.Snapshot(); Check(a.generationRemoteClover,"missing floor keeps snapshot");
            Check(b.Seq()==0 && b.Timer()==0f && !b.generationRemoteClover,"two plugin owners isolated"); b.IsClient=true; b.TickClover(0f);
            a.cloverGenerationReport.ResetSession(); Check(a.Seq()==0 && a.Timer()==0f && !a.generationRemoteClover,"reset all");
            Check(b.Seq()==1 && b.Timer()==0.5f && !b.generationRemoteClover,"other session survived reset");
            return checks;
        }
    }
}
'@
$usings = 'using System; using System.Collections.Generic; using System.Reflection; using System.Runtime.InteropServices;'
Add-Type -TypeDefinition ($usings + [Environment]::NewLine + $coreSource + [Environment]::NewLine + $projection + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Exercise()
Write-Output "PASS T3-P2-W5-07 src=$($files.Count) privateFields=3 facadeGetters=$getters externalWrites=0 refOut=0 mutableEscapes=0 negatives=$neg/6 resetOrder=PASS GenerationAuthorityReaders=$reader CSharp5Checks=$count"
