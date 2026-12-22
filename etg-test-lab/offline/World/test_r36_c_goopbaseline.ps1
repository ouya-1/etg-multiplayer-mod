#requires -Version 7.0
param([switch]$Before)
# Offline C#5. Exercise the actual installer/report and cue/status paths. The two
# earlier fixtures supply only C# data/manager stubs, never executable PowerShell.
$ErrorActionPreference='Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

function Resolve-EtgmGitSrc([string]$Root, [string]$Revision, [string]$FileName) {
    $hits = @(git --no-pager --no-optional-locks --no-lazy-fetch -c core.quotePath=false -C $Root ls-tree -r --name-only --end-of-options $Revision -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $FileName })
    if ($LASTEXITCODE -or $hits.Count -ne 1) { throw "Expected one $FileName under src at $Revision, found $($hits.Count)" }
    "${Revision}:$($hits[0])"
}

$root=(Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($p=[IO.Path]::GetFullPath($path); $p; $p=[IO.Path]::GetDirectoryName($p)) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) {throw "Reparse: $p"}
    }
}
Plain $PSCommandPath
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
# This historical fixture uses the same transitive selectors, but capture is now a namespace-level owner.
$originalGoopUnitMembers = (Get-Command Get-H2GoopUnitMembers -CommandType Function).ScriptBlock
function Get-H2GoopUnitMembers($Index, [string]$Unit, [switch]$NamespaceTypes) {
    & $originalGoopUnitMembers $Index $Unit -NamespaceTypes:($NamespaceTypes -or $Unit -ceq 'GoopCaptureReplayCore')
}
$byLeaf=Get-H2UnitIndex (Join-Path $root 'src')
function Read($path) {Plain $path; [IO.File]::ReadAllText($path)}
function Span($text,$start,$end) {
    $i=$text.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) {throw "Missing: $start"}
    $j=$text.IndexOf($end,$i+$start.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) {throw "Missing: $end"}
    $text.Substring($i,$j-$i)
}
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
# These four control units predate EnemyStatusWire. Keep them independent of HEAD and the candidate.
$r36BeforeRevision='f7635034cbe9bf74cade512ebcd88f7ddbe3059a'
function Unit($name) {
    $relative="EtgMultiplayer$name.cs"
    $src = if ($Before -and $name -cin 'GoopBaseline','GoopNativeAdapter','ShooterContactCue','EnemyStatus') {
        $env:GIT_NO_LAZY_FETCH='1'
        $lines=git --no-optional-locks -c core.fsmonitor=false --no-pager -C $root show --no-textconv --no-ext-diff (Resolve-EtgmGitSrc $root $r36BeforeRevision $relative)
        if ($LASTEXITCODE) {throw "git show: $r36BeforeRevision / $relative"}
        $lines -join [Environment]::NewLine
    } elseif ($name -eq 'Goop') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Goop
    } else { Read (Resolve-EtgmSrc $root $relative) }
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($src,$opt)
    foreach ($d in $tree.GetDiagnostics()) {if ($d.Severity -eq 'Error') {throw "$name syntax: $d"}}
    $tree.GetRoot().Members[0].Members
}
$wanted=@'
GoopTickClock PendingGoopOp RequestGoopReplay RequestGoopBaseline PublishGoopBaselineCut
SanitizeGoopFadePeriod IsFiniteGoopCell SetFriendlyGoopCell TrackFriendlyGoopCellRemove
GoopAgeCountdown GoopBaselineClaimDeadline GoopBaselineElapsed GoopDecodeCountdown
GoopBaselineChunk GoopWireCellToNative GoopDefinitionByIndexForClaim GoopManagerForClaim
GoopNativeCell GoopNativeCells GoopNativeRestoreBatch GoopNativeChunkKey GoopNativeWrite
GoopNativeCellState GoopNativeCellExists GoopNativeRemoveCell GoopNativeCollectCells MarkGoopCellDirty
GoopInstallQueued EnqueueGoopInstall CompactGoopInstallQueue DropSupersededGoopInstall
GoopBaselineResetCommit GoopBaselineReleaseClaim GoopBaselineBeginCommit GoopBaselineCommitStep
GoopBaselineCompleteCommit GoopBaselineManifestSweepStep GoopBaselineManifestSweepNextManager
GoopBaselineDrainStep GoopBaselineSweepStep GoopBaselineSweepComplete GoopBaselineCoverStep
GoopBaselineReportStep GoopBaselineBudgetMath GoopBaselineInstallation ResetGoopBaselineInstallLedger
MarkGoopBaselineVerified AbandonGoopBaselineAssembly QueueOrSendGoopBaselineRefusal
FlushPendingGoopBaselineRefusal ClearPendingGoopBaselineRefusal
ObserveShooterContact TriggerLocalPredictedEnemyFlash ReceiveEnemyFlashSequence
ValidEnemyStatusPacket ValidEnemyStatusPacketSlice HandleEnemyStatus DeferEnemyStatus ApplyPendingEnemyStatus PendingEnemyStatus
EnemyFlashState EnemyFlashSurface TickEnemyFlash DropEnemyFlash
'@ -split '\s+'
$types=foreach ($name in 'Goop','GoopBaseline','GoopNativeAdapter','GoopFriendly','ShooterContactCue','EnemyStatus','GoopState') {Unit $name}
$nodes=($types | Where-Object {$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}).Members
# The historical fixture names the same fields directly. Project the current
# holder declarations and accesses onto that layout, retaining initializers.
$stateTypes = @($types | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerGoopState' }) +
              @($nodes | Where-Object { $_.Identifier.ValueText -ceq 'EnemyStatusState' })
if ($stateTypes.Count -ne 2) { throw 'Missing or ambiguous P3/Goop state holders' }
$requestOwner = Unit GoopBaselineRequestCore
$members=foreach ($n in $nodes) {
    if ($n.Identifier.ValueText -cin $wanted) {$n.ToString() -creplace '\b(goopState|enemyStatusState)\.',''}
    if ($n.Identifier.ValueText -ceq 'GoopTransformTiming') {
        'struct GoopTransformTiming {'
        ($n.Members | Where-Object {$_.Identifier.ValueText -ceq 'Burn'}).ToString()
        '}'
    }
}
$members += @($requestOwner.Members | ForEach-Object { $_.ToString() })
$members += @($stateTypes[0].Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] } | ForEach-Object { $_.ToString() })
# Select only the real flow and value-port members reached by this fixture.
function Project-WorldGoopFlow($flowUnit,$flowName,$portUnit,$portName,$uses) {
    $flow = @(Unit $flowUnit | Where-Object { $_.Identifier.ValueText -ceq $flowName })
    $port = @(Unit $portUnit | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } |
        ForEach-Object Members | Where-Object { $_.Identifier.ValueText -ceq $portName })
    if ($flow.Count -ne 1 -or $port.Count -ne 1) { throw "Missing exact $flowName / $portName owner" }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($hit in [regex]::Matches(($uses -join ' '),"\b$flowName\.(\w+)")) { $null=$names.Add($hit.Groups[1].Value) }
    $used = [Collections.Generic.HashSet[int]]::new()
    do {
        $before = $used.Count
        foreach ($node in $flow[0].Members) {
            if ($node.Identifier.ValueText -and $names.Contains($node.Identifier.ValueText) -and $used.Add($node.SpanStart)) {
                foreach ($token in $node.DescendantTokens()) { $null=$names.Add($token.ValueText) }
            }
        }
    } while ($used.Count -gt $before)
    if (!$used.Count) { throw "No projected production members of $flowName" }
    $body = ($flow[0].Members | Where-Object { $used.Contains($_.SpanStart) }) -join [Environment]::NewLine
    $portUse = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($hit in [regex]::Matches($body,'\b(?:Port|port)\.(\w+)')) { $null=$portUse.Add($hit.Groups[1].Value) }
    $portBody = @($port[0].Members | Where-Object {
        ($_.Identifier.ValueText -and ($_.Identifier.ValueText -ceq $portName -or $portUse.Contains($_.Identifier.ValueText))) -or
            ($_.Declaration -and (
                ($_.Declaration.Type.ToString() -ceq 'EtgMultiplayerPlugin' -and $_.Modifiers.Text -ccontains 'readonly') -or
                @($_.Declaration.Variables | Where-Object { $portUse.Contains($_.Identifier.ValueText) }).Count))
    }) -join [Environment]::NewLine
    $portBody = $portBody.Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin').Replace('UnityEngine.','')
    $body = $body.Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin').Replace('Port port',"$portName port").Replace('Port.',"$portName.")
    "private struct $portName { $portBody }"
    "private static class $flowName { $body }"
}
$members += @(Project-WorldGoopFlow GoopRecovery GoopRecoveryFlow GoopReplayApply GoopRecoveryPort $members)
$members += 'private EtgMultiplayerPlugin goopState { get { return this; } }'
# Report also observes the applied prefix after the real receipt decision.
$members += @(Get-H2GoopCores $byLeaf (($members -join [Environment]::NewLine) + ' Capture.AppliedGoopOpPrefix'))
$ids=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($tok in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens(($members -join [Environment]::NewLine))) {
    $null=$ids.Add($tok.ValueText)
}
$null=$ids.Add('MsgEnemyStatus')
$fields=foreach ($n in @($nodes) + @($stateTypes.Members)) {
    if ($n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {continue}
    foreach ($v in $n.Declaration.Variables) {
        $id=$v.Identifier.ValueText
        if ($id -cnotin 'goopState','goopFloodPool','IndependentDamageFlashersField' -and $ids.Contains($id)) {
            $n.ToString() -creplace '^(internal|public) ', 'private ' -creplace '\bEtgMultiplayerPlugin\.', ''
            break
        }
    }
}
$wire=Resolve-EtgmSrc $root 'EtgMultiplayerGoopWire.cs'
Plain $wire
$r29=Read (Join-Path $PSScriptRoot 'test_r29_a_goopnativeadapter.ps1')
$r34=Read (Join-Path $PSScriptRoot 'test_r34_a_goop.ps1')
$code=@(
    'using System; using System.Collections.Generic; namespace EtgMultiplayer {'
    'static class WireProtocol {'
    $proto=Unit Protocol | Where-Object {$_.Identifier.ValueText -ceq 'WireProtocol'}
    foreach ($f in $proto.Members) {
        if ($f.Declaration.Variables.Identifier.ValueText -cin 'Revision','CompatibilityRevision','DatagramBudget','EnvelopeSize','Magic') {$f.ToString()}
    }
    '}'
    if (!$Before) { (Unit EnemyStatusWire | Where-Object {$_.Identifier.ValueText -ceq 'EnemyStatusWire'}).ToString() }
    (Unit PacketSlice | Where-Object {$_.Identifier.ValueText -ceq 'PacketSlice'}).ToString()
    Span $r29 'static class Time {' 'class GameManager {'
    Span $r29 'public struct Vector2 {' '    public void RemoveGoopedPosition('
    Span $r34 '    public bool rejectAdd, rejectRemove, throwAfterAdd;' 'class FrameWorkGovernor {'
    ($types | Where-Object {$_.Identifier.ValueText -ceq 'ShooterContactCue'}).ToString()
@'
class GameManager {
    public static readonly GameManager Instance=new GameManager();
    public bool IsLoadingLevel;
    public readonly object PrimaryPlayer=new object();
}
class Projectile {public object Owner=GameManager.Instance.PrimaryPlayer;}
class NetworkEnemyReplica {public int wireId=7;}
class Component {
    public NetworkEnemyReplica replica;
    public T GetComponentInParent<T>() where T:class {return replica as T;}
}
class PixelCollider {}
class SpeculativeRigidbody:Component {
    public AIActor aiActor;
    public List<PixelCollider> PixelColliders=new List<PixelCollider>();
}
class CollisionData {
    public SpeculativeRigidbody OtherRigidbody;
    public PixelCollider OtherPixelCollider;
    public Vector2 Contact;
}
class tk2dBaseSprite {}
class Renderer {}
class ScopedPresentationTint {public void Paint(object owner,Color c){}}
struct Color {
    public static Color white;
    public Color(float r,float g,float b,float a){}
    public static Color Lerp(Color a,Color b,float t){return a;}
}
class HealthHaver {
    public List<tk2dBaseSprite> bodySprites=new List<tk2dBaseSprite>();
    public Dictionary<PixelCollider,tk2dBaseSprite> parts=new Dictionary<PixelCollider,tk2dBaseSprite>();
}
class AIActor:Component {
    public Color CurrentOverrideColor;
    public bool OverrideColorOverridden;
    public tk2dBaseSprite sprite=new tk2dBaseSprite();
    public HealthHaver healthHaver=new HealthHaver();
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
}
class EnemyState {public NetworkEnemyReplica replica; public int floor=1; public AIActor actor;}
class EtgMultiplayerPlugin {
'@
    $fields
    $members
@'
    static EtgMultiplayerPlugin Instance;
    readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    static readonly System.Reflection.FieldInfo IndependentDamageFlashersField=typeof(HealthHaver).GetField("parts");
    bool PlayerShotTrackedByWorld(Projectile p){return false;}
    void ApplyEnemyStatusToActor(int id,AIActor actor,byte flags,Color tint,byte eliteKind){}
    static tk2dBaseSprite shown;
    static void AddEnemyFlashSprite(AIActor a,EnemyFlashState f,tk2dBaseSprite s,bool registered){shown=s;}
    static void RestoreEnemyFlash(AIActor a,EnemyFlashState f){shown=null;}
    const byte ProtocolRevision=WireProtocol.Revision;
    static class BaselineTransferTracker {public const int MaxEndProbes=5;}
    readonly Dictionary<IntVector2,int> Causality=new Dictionary<IntVector2,int>(); // This fixture exercises only Clear().
    struct GoopTransformWrite {public struct Owners {}}
    struct Flood {public int active;}
    Flood goopFloodPool;
    void ResetGoopFloods(){}
    void ClearGoopChunkInboundQueue(){}
    void GoopBaselineLogInstallSamples(){}
    void LogBoth(string s){}
    GoopDefinition GoopDefinitionByIndex(ushort index){return goopDefinitions[index];}
    bool IsClient=true,hosting,sessionStarted=true,HasManualPeer=true;
    int myFloor=1,mySlot=1;
    uint sessionEpoch=1;
    PeerHandle manualPeer;
    byte[] sent,refusal;
    bool IsWorldSessionEnvelopeReady(){return true;}
    enum SendResult {WouldBlock,Sent,BufferConsumed}
    SendResult TrySendWorldPacketToPeer(byte[] p,PeerHandle h){
        if(GoopWire.ReadInt32(p,12)==GoopWire.BaselineRefusedCells)refusal=p;else sent=p;
        return SendResult.Sent;
    }
    void SendWorldPacket(byte[] p,PeerHandle h){sent=p;}
    static int checks,failures;
    static void Check(bool ok,string name){
        checks++;
        if(!ok){failures++;Console.WriteLine("FAIL "+name);}
    }
    static bool Near(float x,float y){return Math.Abs(x-y)<.00001f;}
    readonly DeadlyDeadlyGoopManager m=new DeadlyDeadlyGoopManager();
    static readonly IntVector2 X=new IntVector2(0,0),Y=new IntVector2(0,1);
    const uint Hash=90123;
    // One verified snapshot, aged 25 host ticks from pin to send. Deliberately
    // unrelated local real and scaled origins. Each drain processes 16 cells.
    void Prepare(int count,ushort life=75,ushort freeze=0,ushort charge=0,float origin=0){
        DeadlyDeadlyGoopManager.allGoopPositionMap.Clear();
        Time.frameCount=17;
        Time.realtimeSinceStartup=Time.unscaledTime=80;
        BraveTime.ScaledTimeSinceStartup=clientGoopBaselineSampleAt=origin;
        goopDefinitions.Add(m.goopDefinition);
        clientGoopBaselineId=23;clientGoopBaselineOpCut=577;
        clientGoopBaselineSnapshotTick=100;clientGoopBaselineBeginTick=125;
        var chunks=new List<GoopBaselineChunk>();
        byte flags=(byte)((freeze>0?GoopCellFlags.Frozen:0)|(charge>0?GoopCellFlags.Electrified:0)
            |(life==65535?GoopCellFlags.Eternal:0));
        for(int from=0;from<count;from+=256){
            var part=new List<GoopCellRecord>();
            for(int i=from;i<Math.Min(from+256,count);i++)part.Add(new GoopCellRecord{
                remainingLife=life,stateFlags=flags,freezeTimer=freeze,electrifiedTime=charge,sourceId=41});
            chunks.Add(new GoopBaselineChunk{chunkX=from/256,partCount=1,partCells=new[]{part}});
        }
        GoopBaselineBeginCommit(Hash,chunks,count);
        goopBaselineInstallTickStarted=Time.realtimeSinceStartup;
        for(int i=0;i<4 && !GoopBaselineCommitStep();i++){}
        GoopBaselineCompleteCommit();
        GoopBaselineManifestSweepStep();
        Check(goopBaselineInstallStage==GoopBaselineStageDrain && GoopInstallQueued==count,"commit -> drain");
    }
    void Sweep(){
        for(int i=0;i<100 && goopBaselineInstallStage==GoopBaselineStageDrain;i++)GoopBaselineDrainStep();
        for(int i=0;i<8 && goopBaselineInstallStage==GoopBaselineStageSweep;i++)GoopBaselineSweepStep();
        Check(goopBaselineInstallStage==GoopBaselineStageCover,"drain -> sweep -> cover");
    }
    void Report(string name,int count,bool applied){
        Check(goopBaselineInstallStage==GoopBaselineStageReport && sent==null && refusal==null,name+" report stage");
        GoopBaselineReportStep();
        uint id,hash;ushort floor;int cells;GoopWireError error;
        Check(GoopWire.ValidateBaselineApplied(applied?sent:refusal,ProtocolRevision,out id,out floor,out cells,out hash,out error)
            && id==23 && hash==Hash && floor==1 && cells==(applied?count:-1)
            && (applied?refusal==null:sent==null),name+" wire receipt");
        Check(clientGoopBaselineVerifiedIds.Contains(23)==applied && Capture.AppliedGoopOpPrefix==(applied?577UL:0UL)
            && goopBaselineClaimRefused!=applied && goopBaselineRequested!=applied
            && goopBaselineClaim==null && clientGoopBaselineId==0 && !goopNativeInstalling && !applyingNetworkGoop,
            name+" publish only on Applied");
    }
    void Loss(string name,float wall,float game,int lost,bool expired,ushort life=75,
              ushort freeze=0,ushort charge=0,float duration=1f,float origin=0f){
        Prepare(32,life,freeze,charge,origin);
        GoopBaselineDrainStep();
        Check(Near(goopBaselineClaim[m][X],origin+duration),name+" first deadline");
        for(int i=0;i<lost;i++)m.RemoveGoopedPosition(new IntVector2(i,0));
        Time.realtimeSinceStartup+=wall;Time.unscaledTime+=wall;Time.frameCount++;
        BraveTime.ScaledTimeSinceStartup+=game;
        Sweep();
        Check(Near(goopBaselineClaimFirstWriteAt,origin) && Near(goopBaselineClaimLastWriteAt,origin+game)
            && Near(goopBaselineClaim[m][Y],origin+Math.Max(duration,game)),name+" second deadline");
        if(life==75 && freeze==0 && charge==0)
            Check(Near(m.m_goopedCells[Y].remainingLifespan,Math.Max(0,1-game)),name+" second native life");
        GoopBaselineCoverStep();
        Check(goopBaselineClaimCovered==32-lost && goopBaselineClaimAcceptedExpired==(expired?lost:0)
            && goopBaselineClaimAcceptedRemoved==(expired?0:lost),name+" expiry vs removal");
        Report(name,32,expired || lost<=8);
    }
    void Large(int lost){
        // The 2% allowance is 20. Cross both the drain and coverage budgets.
        Prepare(1025);
        for(int i=0;i<8;i++)GoopBaselineDrainStep();
        for(int i=0;i<lost;i++)m.RemoveGoopedPosition(new IntVector2(i%16,i/16));
        Time.realtimeSinceStartup+=1;Time.unscaledTime+=1;Time.frameCount++;
        BraveTime.ScaledTimeSinceStartup=.25f;
        Sweep();GoopBaselineCoverStep();
        Check(goopBaselineCoverReads==1024 && goopBaselineInstallStage==GoopBaselineStageCover
            && goopBaselineClaimAcceptedRemoved==lost && goopBaselineClaimAcceptedExpired==0,
            "first coverage slice "+lost);
        // The final cell expires between coverage ticks, not at the first read.
        Time.realtimeSinceStartup+=1;Time.unscaledTime+=1;Time.frameCount++;
        BraveTime.ScaledTimeSinceStartup=1;
        m.RemoveGoopedPosition(goopBaselineCoverCells[goopBaselineCoverCellIndex]);
        GoopBaselineCoverStep();
        Check(goopBaselineClaimAcceptedExpired==1 && goopBaselineClaimAcceptedRemoved==lost,
            "resumed coverage "+lost);
        Report("1025 cells, removed "+lost,1025,lost==20);
    }
    void RefusedAdd(){
        Prepare(16);m.rejectAdd=true;GoopBaselineDrainStep();
        m.rejectAdd=false;m.AddGoopedPosition(X,1,true,0,-1);
        BraveTime.ScaledTimeSinceStartup+=5;Time.realtimeSinceStartup+=5;
        Sweep();GoopBaselineCoverStep();
        Check(goopBaselineClaim[m][X]<0 && goopBaselineClaimUnexplained==1
            && clientGoopBaselineInstallDropped==1 && goopBaselineClaimAcceptedExpired==0,"unwritten despite later occupancy");
        Report("refused add",16,false);
    }
    static void Terrain(){
        new EtgMultiplayerPlugin().Loss("quarter speed",1,.25f,9,false);
        new EtgMultiplayerPlugin().Loss("at cap",1,.25f,8,false,75,0,0,1,13.5f);
        new EtgMultiplayerPlugin().Loss("pause",30,0,9,false);
        new EtgMultiplayerPlugin().Loss("outside margin",2,.79f,9,false);
        new EtgMultiplayerPlugin().Loss("at margin",2,.8f,9,true);
        new EtgMultiplayerPlugin().Loss("fast game",.5f,1,9,true);
        new EtgMultiplayerPlugin().Loss("normal",1,1,9,true);
        new EtgMultiplayerPlugin().Loss("eternal",100,12,9,false,65535,0,0,float.MaxValue);
        new EtgMultiplayerPlugin().Loss("charge longer",3,2,9,false,50,75,100,2.5f);
        new EtgMultiplayerPlugin().Loss("freeze longer",4,3,9,false,50,150,100,3.5f);
        new EtgMultiplayerPlugin().Loss("fade done",4,3.5f,9,true,50,150,100,3.5f);
        new EtgMultiplayerPlugin().Loss("long life",6,3,9,false,250,0,100,4.5f);
        new EtgMultiplayerPlugin().Loss("permanent charge",6,3,9,false,50,0,65535,float.MaxValue);
        new EtgMultiplayerPlugin().Large(20);
        new EtgMultiplayerPlugin().Large(21);
        new EtgMultiplayerPlugin().RefusedAdd();
    }

    readonly AIActor actor=new AIActor();
    readonly Projectile shot=new Projectile();
    readonly CollisionData contact=new CollisionData();
    readonly byte[] frame=new byte[8+EnemyStatusRecordSize];
    void SetUpActor(){
        Instance=this;
        actor.replica=new NetworkEnemyReplica();
        actor.specRigidbody.aiActor=actor;
        for(int i=0;i<2;i++){
            var hit=new PixelCollider();var sprite=new tk2dBaseSprite();
            actor.specRigidbody.PixelColliders.Add(hit);
            actor.healthHaver.bodySprites.Add(sprite);
            actor.healthHaver.parts.Add(hit,sprite);
        }
        enemyStates[7]=new EnemyState{actor=actor,replica=actor.replica};
        contact.OtherRigidbody=actor.specRigidbody;
        contact.OtherPixelCollider=actor.specRigidbody.PixelColliders[0];
        contact.Contact=new Vector2(5,9);
        for(int i=0;i<4;i++)frame[i]=(byte)(WireProtocol.Magic>>(8*i));
        frame[4]=MsgEnemyStatus;frame[6]=1;frame[7]=ProtocolRevision;frame[8]=7;
    }
    void Status(int seq,byte flash,int part){
        frame[15]=flash;
        for(int i=0;i<4;i++){frame[16+i]=(byte)(seq>>(8*i));frame[20+i]=(byte)(part>>(8*i));}
        if(!STATUS_FRAME_VALIDATION)throw new InvalidOperationException("status packet");
        HandleEnemyStatus(frame);
    }
    void Visuals(){
        SetUpActor();
        Time.unscaledTime=10;
        Status(1,254,1);
        Check(enemyFlashByEntity.Count==0,"late first sample only seeds");
        ObserveShooterContact(shot,contact);
        Vector2 point;
        Check(shooterContactCue.TryGetPoint(10.1f,out point) && point.x==5 && point.y==9
            && !shooterContactCue.TryGetPoint(10.13f,out point),"HUD mark lifetime");
        Check(enemyStatusFlashStarted==0 && enemyFlashByEntity.Count==0,"immune contact is not damage");
        Time.unscaledTime+=.1f;
        Status(2,255,1);TickEnemyFlash(.02f);
        Check(shown==actor.healthHaver.bodySprites[1] && enemyStatusFlashStarted==1,"other player's different part");
        ObserveShooterContact(shot,contact);
        Check(!enemyFlashByEntity[7].firstFrame && enemyFlashByEntity[7].hitCollider==1,"contact cannot replace current part");
        Status(3,0,0);TickEnemyFlash(.02f);
        Check(shown==actor.healthHaver.bodySprites[0] && enemyStatusFlashStarted==2,"same part, wrap");
        Status(3,1,1);Status(2,255,1);Status(4,0,1);
        Check(enemyStatusFlashStarted==2 && enemyFlashByEntity[7].hitCollider==0,"stale, duplicate, unchanged");
        ObserveShooterContact(shot,contact);
        Status(5,1,-1);TickEnemyFlash(.02f);
        Check(!enemyFlashByEntity[7].independent && enemyStatusFlashStarted==3,"whole body after local contact");
        ObserveShooterContact(shot,contact);
        enemyStates[7].actor=null;Status(6,2,1);
        enemyStates[7].actor=actor;ApplyPendingEnemyStatus(7,actor);TickEnemyFlash(.02f);
        Check(shown==actor.healthHaver.bodySprites[1] && enemyStatusFlashStarted==4
            && enemyStatusDeferredApplied==1,"deferred authoritative part");
        DropEnemyFlash(7,actor);Status(7,12,1);
        Check(enemyFlashByEntity.Count==0 && enemyStatusFlashStarted==4,"replaced entity seeds again");
        shooterContactCue.Clear();enemyStates[7].floor++;
        ObserveShooterContact(shot,contact);
        Check(!shooterContactCue.TryGetPoint(Time.unscaledTime,out point),"stale floor ignored");
    }

    // Prewarm the manager and native maps, coverage cursor and sampled logs,
    // packet, replica and sprite stubs. Measure active, not no-op, branches.
    const int N=8192;
    long WarmDrain(){
        Prepare(16);
        long bytes=0;
        for(int pass=0;pass<2;pass++){
            int good=0;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<N;i++){
                goopBaselineInstallHead=0;
                BraveTime.ScaledTimeSinceStartup=(i&1)*.25f;
                GoopBaselineDrainStep();
                if(goopBaselineClaim[m][X]==1 && m.m_goopedCells[X].remainingLifespan==1-(i&1)*.25f)good++;
            }
            bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(good==N && clientGoopBaselineInstallWritten==(pass+1)*N*16,"warm writes active");
        }
        return bytes;
    }
    long WarmCover(){
        Prepare(1025);Sweep();m.RemoveGoopedPosition(X);
        long bytes=0;
        for(int pass=0;pass<2;pass++){
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<N;i++){
                goopBaselineCoverCellIndex=0;
                BraveTime.ScaledTimeSinceStartup=(i&1)==0 ? .25f : 1f;
                GoopBaselineCoverStep();
            }
            bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(goopBaselineClaimAcceptedRemoved==(pass+1)*N/2 && goopBaselineClaimAcceptedExpired==(pass+1)*N/2
                && goopBaselineClaimCovered==(pass+1)*N*1023,"warm coverage active");
        }
        return bytes;
    }
    long WarmFlash(){
        SetUpActor();Status(1,0,0);
        long bytes=0;
        for(int pass=0;pass<2;pass++){
            int good=0;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<N;i++){
                Time.unscaledTime+=.01f;
                ObserveShooterContact(shot,contact);
                Status(pass*N+i+2,(byte)(i+1),i&1);
                TickEnemyFlash(.02f);
                Vector2 point;
                if(shown==actor.healthHaver.bodySprites[i&1] && shooterContactCue.TryGetPoint(Time.unscaledTime,out point))good++;
            }
            bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(good==N && enemyStatusFlashStarted==(pass+1)*N,"warm contact and status active");
        }
        return bytes;
    }
    static int Main(){
        goopNativeAdapterReady=true;
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==411 && EnemyStatusRecordSize==17,"wire");
        Terrain();
        int terrain=failures;
        new EtgMultiplayerPlugin().Visuals();
        Console.WriteLine("terrainFailures={0} flashFailures={1}",terrain,failures-terrain);
        if(failures==0){
            long drain=new EtgMultiplayerPlugin().WarmDrain();
            long cover=new EtgMultiplayerPlugin().WarmCover();
            long flash=new EtgMultiplayerPlugin().WarmFlash();
            Console.WriteLine("warm={0} drainBytes={1} coverSliceBytes={2} contactStatusTickBytes={3}",N,drain,cover,flash);
            Check(drain==0 && cover==0 && flash==0,"warm allocations");
        }
        Console.WriteLine("R36C checks={0} failures={1} wire={2} compat={3} unity=false network=false",
            checks,failures,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
}
}
'@
) -join [Environment]::NewLine
$validation=if($Before){'ValidEnemyStatusPacket(frame)'}else{'EnemyStatusWire.Validate(new PacketSlice(frame))'}
$code=$code.Replace('STATUS_FRAME_VALIDATION',$validation)
if (!$Before) {
    $code=$code.Replace('clientGoopBaselineInstallWritten','installation.Written').Replace('clientGoopBaselineInstallDropped','installation.Dropped').
        Replace('goopBaselineClaimCovered','installation.Covered').Replace('goopBaselineClaimAcceptedRemoved','installation.Removed').
        Replace('goopBaselineClaimAcceptedExpired','installation.Expired')
}
Invoke-H2Fixture R36C $code @($wire,$byLeaf.get_Item('EtgMultiplayerGoopReplayTimingRules.cs'),$byLeaf.get_Item('EtgMultiplayerGoopBaselineReceiptCore.cs'))
