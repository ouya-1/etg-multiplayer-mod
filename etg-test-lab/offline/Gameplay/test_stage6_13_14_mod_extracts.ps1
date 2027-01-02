#requires -Version 7.0
# #2473. Roslyn C# 5 source checks and memory-only projections. No game, real window or input device.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$offline = $options.WithPreprocessorSymbols([string[]]@('ETGM_DIFFICULTY_OFFLINE_TEST'))
. (Join-Path (Split-Path $src -Parent) 'tools/test_input_index.ps1')
$script:fixtureSources=@(Get-EtgmSourceFile $src)
function FixtureSource([string]$leaf) {
    $hits=@($script:fixtureSources|Where-Object Name -ceq $leaf)
    if($hits.Count -ne 1){throw "Expected one source: $leaf; found $($hits.Count)"}
    $hits[0].FullName
}
function Parse-Unit($unit, $opt = $options) {
    $path = FixtureSource "EtgMultiplayer$unit.cs"
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $opt, $path)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $tree.GetRoot()
}

function Types($root, $name) {
    $root.Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' } |
        ForEach-Object Members | Where-Object { $_.Identifier.ValueText -ceq $name }
}
function Pick($types, [string]$names) {
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        $hits = @($types | ForEach-Object Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                 $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($hits.Count -ne 1) { throw "Expected one $($types.Identifier.ValueText).$name; found $($hits.Count)" }
        $hits[0]
    }
}
function UnitFor($pattern) {
    $hits = @($script:fixtureSources | Select-String -Pattern $pattern -List)
    if ($hits.Count -ne 1) { throw "Expected one source declaring $pattern; found $($hits.Count)" }
    [IO.Path]::GetFileNameWithoutExtension($hits[0].Path).Substring('EtgMultiplayer'.Length)
}
$flowUnit = UnitFor '\bclass\s+ReplicaPlaybackFlow\b'
$portUnit = UnitFor '\bstruct\s+ReplicaEnemyPort\b'
$flowSource = Parse-Unit $flowUnit
$flow = @(Types $flowSource ReplicaPlaybackFlow)
if ($flow.Count -ne 1 -or (Parse-Unit $flowUnit $offline).Members.Count) {
    throw 'ReplicaPlaybackFlow must be present in production and excluded in difficulty-offline builds'
}
$bridge = @(Types (Parse-Unit $portUnit) EtgMultiplayerPlugin)
$offlineBridge = @(Types (Parse-Unit $portUnit $offline) EtgMultiplayerPlugin)
$routes = 'ResolveBlobShadowBuilder BuildReplicaBlobShadow RestoreReplicaNativeVisuals ApplyEnemyChildVisibility ApplyEnemyVisibility InterpEntity InterpEntityHistory MeasureReplicaPresentation ApplyEnemyBodyFrame IsReplicaLoopSectionStartValid TrackHostEnemyChild TickEnemyChildAnim HandleEnemyChildAnim ApplyPendingEnemyChildAnim TickPendingEnemyChildAnim ResetEnemyChildAnimState'
$boundary = @(Pick $bridge ("replicaPlaybackFlow ReplicaEnemyPort ReplicaCandidateEnumerator PendingEnemyChildAnim " + $routes))
foreach ($member in $boundary) {
    $name = if ($member.Identifier.ValueText) { $member.Identifier.ValueText } else { $member.Declaration.Variables[0].Identifier.ValueText }
    if ($offlineBridge.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name }) {
        throw "Replica member leaked into offline build: $name"
    }
}
foreach ($entry in ($routes.Split(' '))) {
    $null = Pick $flow $entry
    $route = Pick $bridge $entry
    $calls = @($route.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] })
    if ($calls.Count -ne 1 -or $calls[0].Expression.Name.Identifier.ValueText -cne $entry -or
        $calls[0].Expression.Expression.ToString() -cnotin 'replicaPlaybackFlow','global::EtgMultiplayer.ReplicaPlaybackFlow') {
        throw "Missing playback forwarding: $entry"
    }
}
$flowAliases = @($flowSource.Usings | Where-Object Alias)
"PASS playback guard: production owner and routes present; difficulty-offline owner/boundary absent"
$port = Pick $bridge ReplicaEnemyPort
$plugin = @(Types (Parse-Unit Mod) EtgMultiplayerPlugin)
$lifecycle = @(Types (Parse-Unit ModEnemyLifecycle) EtgMultiplayerPlugin)
$protocolHost = @(Types (Parse-Unit SessionAuthorityAccess) EtgMultiplayerPlugin)
$identity = Types (Parse-Unit Identity) ParticipantIdentityFlow
$protocol = Types (Parse-Unit Protocol) WireProtocol

function Run-PlaybackProbe([string]$code, [string]$entry) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $options)
    $refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($ref in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) | Sort-Object -Unique)) {
        $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($ref))
    }
    $settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).
        WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
    $c = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("StagePlayback_$entry", [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $refs, $settings)
    $buffer = [IO.MemoryStream]::new()
    try {
        $out = $c.Emit($buffer)
        if (!$out.Success) { throw (($out.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
        $a = [Reflection.Assembly]::Load($buffer.ToArray())
        $a.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true).GetMethod($entry, [Reflection.BindingFlags]'Public,NonPublic,Static').Invoke($null, $null)
    } finally { $buffer.Dispose() }
}
& pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot '../Session/test_replica_root_playback_recovery.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Replica root recovery failed' }


$childMethods = 'TrackHostEnemyChild TickEnemyChildAnim HandleEnemyChildAnim ApplyPendingEnemyChildAnim TickPendingEnemyChildAnim ResetEnemyChildAnimState DescribeEnemyChildAnim'
$state = Pick $lifecycle EnemyState
$childState = @($state.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Declaration.Variables[0].Identifier.ValueText -cmatch '^(actor$|floor$|guid$|hostChildAnim|childAnim)'
})
$childPort = @($port.Members | Where-Object {
    $_.Identifier.ValueText -cmatch '^(actor$|floor$|guid$|hostChildAnim|childAnim)'
})
$childCode = @(
    'using System; using System.Text; using System.Net; using System.Runtime.InteropServices; using System.Collections.Generic; using UnityEngine; using EtgMultiplayer;'
    'namespace EtgMultiplayer {'
    $flowAliases | ForEach-Object ToString
    'internal sealed class ReplicaPlaybackFlow {'
    Pick $flow ($childMethods + ' ReplicaTimingState replicaTimingState EnemyChildAnimHeartbeatFrames EnemyChildAnimPendingSeconds EnemyChildAnimPendingMax EnemyChildAnimLogCap EnemyChildAnimLogSeconds enemyChildAnimSentRecords enemyChildAnimStaleSeq enemyChildAnimMissingActor enemyChildAnimRejected EnemyChildAnimNowUtcMs GetEnemyChildAnimRecord BindEnemyChildAnimState FlushEnemyChildAnimBatch CommitEnemyChildAnimHost DeferEnemyChildAnim ApplyEnemyChildAnimRecord LogEnemyChildAnimClient IsReplicaLoopSectionStartValid InterpEntity InterpEntityHistory')
    'internal int QueuedForTest { get { return replicaTimingState.enemyChildAnimQueued; } } } }'
    foreach ($unit in 'EnemyChildAnimWire','ProjectileWire','SampleHistory') {
        (Parse-Unit $unit).Members | ForEach-Object ToString
    }
    'namespace EtgMultiplayer {'
    $protocol.ToString()
    'internal sealed class ParticipantIdentityFlow {'
    Pick $identity ProtocolRevision
    '} public partial class EtgMultiplayerPlugin {'
    Pick $plugin 'PluginVersion enemyChildAnimBatch hostEnemyChildAnimCandidates enemyChildAnimScratchRecord enemyChildAnimPending enemyChildAnimScratch enemyChildAnimLogAt'
    Pick $protocolHost ProtocolRevision
    Pick $lifecycle 'enemyStates IsEnemySampleNewer'
    Pick $bridge ($childMethods + ' replicaPlaybackFlow PendingEnemyChildAnim ReplicaCandidateEnumerator ReplicaCandidates ReplicaCandidateCount ReplicaRegisterCandidate ReplicaFindEnemy ReplicaClearCandidates ReplicaIsClient ReplicaHosting ReplicaSessionStarted ReplicaHostFloor ReplicaProtocolRevision ReplicaSequenceIsNewer ReplicaLog ReplicaTrackAlternateChild ReplicaBroadcast ReplicaEnemyChildAnimBatch ReplicaEnemyChildAnimScratchRecord ReplicaEnemyChildAnimPending ReplicaEnemyChildAnimScratch ReplicaEnemyChildAnimLogAt InterpEntity InterpEntityHistory')
    'internal struct ReplicaEnemyPort {'
    Pick $port 'Value ReplicaEnemyPort Identity IsMissing'
    $childPort
    '} private sealed class EnemyState {'
    $childState
    '}'
@'
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    void LogBoth(string s) {}
    bool IsClient,hosting,sessionStarted;
    int myFloor=3,hostFloorCounter=2;
    byte[] packet;
    bool accept;
    bool BroadcastWorldPacket(byte[] bytes) { packet=bytes; return accept; }
    void TrackHostEnemyChildAnimator(ushort id,string guid) { throw new Exception("unexpected fallback"); }
    void Children() {
        hosting=true;
        Time.unscaledTime=0; Time.frameCount=1;
        var src=new EnemyState {guid=EnemyChildAnimWire.SnakeGuyGuid,actor=new AIActor(),floor=2};
        Transform child=src.actor.transform.child;
        child.localPosition=new Vector3(1.5f,-2,3); child.localEulerAngles=new Vector3(0,0,350);
        child.anim.CurrentClip=child.anim.Library.clips[0]; child.anim.CurrentFrame=7;
        enemyStates[0]=src; TrackHostEnemyChild(0,src);
        TickEnemyChildAnim(); Check(packet==null, "before session");
        sessionStarted=true; TickEnemyChildAnim();
        Check(packet!=null && !src.childAnimPrimed && src.childAnimSeq==0, "failed send does not commit");
        accept=true; TickEnemyChildAnim();
        Check(src.childAnimPrimed && src.childAnimSeq==1 && DescribeEnemyChildAnim().StartsWith("echild[tx=1:"), "retry commits once");
        byte[] first=packet;
        Check(first.Length==40 && first[4]==0xc4 && first[5]==1 && first[6]==255, "8+32 child wire");
        Time.frameCount=30; TickEnemyChildAnim(); Check(src.childAnimSeq==1, "unchanged");
        Time.frameCount=31; TickEnemyChildAnim(); Check(src.childAnimSeq==2, "30 frame heartbeat");
        child.anim.CurrentFrame=9; child.anim.sprite.enabled=false; TickEnemyChildAnim();
        Check(src.childAnimSeq==3, "frame/visibility change");
        var client=new EtgMultiplayerPlugin {IsClient=true};
        client.HandleEnemyChildAnim(packet); client.HandleEnemyChildAnim(first);
        Check(client.enemyChildAnimPending.Count==1 && client.enemyChildAnimPending[0].seq==3, "retain newest before spawn");
        var dst=new EnemyState {guid=src.guid,actor=new AIActor()};
        client.enemyStates[0]=dst;
        client.ApplyPendingEnemyChildAnim(0,dst.actor);
        var view=dst.actor.transform.child;
        Check(view.anim.CurrentFrame==9 && !view.anim.sprite.enabled && view.anim.seeks==1 && view.anim.plays==1 &&
            dst.childAnimSeq==3 && client.enemyChildAnimPending.Count==0, "deferred child frame");
        Check(view.localPosition.x==1.5f && view.localPosition.y==-2 && view.localRotation.z==-10, "child transform");
        client.HandleEnemyChildAnim(packet); client.HandleEnemyChildAnim(first);
        Check(client.DescribeEnemyChildAnim().Contains(":stale2:") && view.anim.seeks==1, "reject duplicate and stale");
        client.HandleEnemyChildAnim(new byte[7]); Check(client.DescribeEnemyChildAnim().Contains(":rej1:"), "reject short packet");
        client.enemyStates.Clear(); client.HandleEnemyChildAnim(first);
        Time.unscaledTime=6; client.TickPendingEnemyChildAnim(.5f);
        Check(client.enemyChildAnimPending.Count==0, "expiry");
        client.HandleEnemyChildAnim(packet);
        client.ResetEnemyChildAnimState(); ResetEnemyChildAnimState();
        Check(client.enemyChildAnimPending.Count==0 && client.enemyChildAnimLogAt.Count==0 &&
            hostEnemyChildAnimCandidates.Count==0 && replicaPlaybackFlow.QueuedForTest==0, "floor cleanup");
    }
    void Interpolation() {
        var a=new Vector3(0,0,0); var b=new Vector3(2,4,6);
        Time.unscaledTime=.375f;
        Check(InterpEntityHistory(null,a,b,0,.25f).x==1, "fallback interpolation");
        var history=new PositionSampleHistory();
        history.Add(1,0,0,1); history.Add(3,2,.25f,2);
        Vector3 t=InterpEntityHistory(history,a,b,0,.25f);
        Check(t.x==4 && t.y==3 && t.z==6, "history uses sample times and network depth");
        Time.unscaledTime=10;
        Check(InterpEntity(a,b,0,.25f).x==4 && InterpEntityHistory(history,a,b,0,.25f).x==5, "extrapolation cap");
    }
    static void Playback() {
        Check(WireProtocol.Revision==255, "protocol");
        new EtgMultiplayerPlugin().Interpolation();
        new EtgMultiplayerPlugin().Children();
        Console.WriteLine("PASS Stage6 playback interpolation, 0xC4 host/client and protocol: checks="+checks);
    }
} }
namespace UnityEngine {
    static class Mathf {
        public static int Clamp(int value,int min,int max){return Math.Max(min,Math.Min(max,value));}
        public static float Min(float a,float b){return Math.Min(a,b);}
    }
    static class Time { public static int frameCount; public static float unscaledTime; }
    struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 operator +(Vector3 a,Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
        public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
        public static Vector3 operator *(Vector3 a,float b) { return new Vector3(a.x*b,a.y*b,a.z*b); }
        public static Vector3 operator /(Vector3 a,float b) { return a*(1f/b); }
        public static Vector3 LerpUnclamped(Vector3 a,Vector3 b,float f) { return a+(b-a)*f; }
    }
    struct Quaternion { public static Vector3 Euler(float x,float y,float z) { return new Vector3(x,y,z); } }
    class Transform {
        public string name;
        public Transform child;
        public tk2dSpriteAnimator anim=new tk2dSpriteAnimator();
        public Vector3 localScale=new Vector3(1,1,1),localPosition,localEulerAngles,localRotation;
        public bool IsChildOf(Transform parent) { return parent.child==this; }
        public Transform Find(string path) { return child!=null && child.name==path ? child : null; }
        public T GetComponent<T>() where T:class { return (anim as T) ?? (anim.sprite as T); }
    }
}
    class AIActor {
        public Transform transform=new Transform {child=new Transform {name="vfx"}};
        public T[] GetComponentsInChildren<T>(bool all) { return new T[0]; }
    }
    class AIAnimator { public tk2dSpriteAnimator spriteAnimator; }
    class tk2dBaseSprite {
        public tk2dBaseSprite renderer,gameObject;
        public bool enabled=true,activeInHierarchy=true;
        public tk2dBaseSprite() { renderer=gameObject=this; }
    }
    class tk2dSpriteAnimationClip { public enum WrapMode { Loop, LoopSection, Once, PingPong, RandomFrame, RandomLoop, Single } public string name="attack_vfx"; public int[] frames=new int[19]; public WrapMode wrapMode; public int loopStart; }
    class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips={new tk2dSpriteAnimationClip()}; }
    class tk2dSpriteAnimator {
        public tk2dSpriteAnimation Library=new tk2dSpriteAnimation();
        public tk2dSpriteAnimationClip CurrentClip;
        public tk2dBaseSprite sprite=new tk2dBaseSprite();
        public int CurrentFrame,plays,seeks;
        public void Play(tk2dSpriteAnimationClip c) { CurrentClip=c; plays++; }
        public void SetFrame(int frame,bool events) { if(events) throw new Exception("events"); CurrentFrame=frame; seeks++; }
    }
'@
) -join [Environment]::NewLine
Run-PlaybackProbe $childCode Playback

$uiUnit = UnitFor '\bclass\s+NetworkPresentationUi\b'
$uiHostUnit = UnitFor '\bstruct\s+NetworkUiHost\b'
$ui = Types (Parse-Unit $uiUnit) NetworkPresentationUi
$uiBridge = @(Types (Parse-Unit $uiHostUnit) EtgMultiplayerPlugin)
$uiRoutes = 'NetworkUiHost networkPresentationUi TickFlipMonitor PeerFloorMismatchSeconds TickGhosts MakeGhost MakeFallbackGhost DriveGhostAnimation ApplyRemoteOverrideColor ApplyRemoteCostume ClearGhosts EnforceWindowArrangement SyncNetworkPanelInputLock ReleaseNetworkPanelInputLock TryConsumeNetworkPanelEscape CommitRebindKey DrawPanel'
if (Types (Parse-Unit $uiUnit $offline) NetworkPresentationUi) { throw 'NetworkPresentationUi leaked into the difficulty-offline build' }
$offlineUiBridge = @(Types (Parse-Unit $uiHostUnit $offline) EtgMultiplayerPlugin)
foreach ($name in ($uiRoutes.Split(' ') + 'TryGetBraveInput')) {
    if ($offlineUiBridge.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name }) {
        throw "Network UI member leaked into the difficulty-offline build: $name"
    }
}
'PASS network UI guard: production owner and ports selected; difficulty-offline owner/boundary absent'

$uiHost = Pick $uiBridge NetworkUiHost
$native = Pick $ui NativeWindow
$present = Types (Parse-Unit PlayerPresentation) PlayerPresentationRuntime
$presentPort = Pick (Types (Parse-Unit GhostExploration) EtgMultiplayerPlugin) PlayerPresentationPort
$floorBridge = Types (Parse-Unit ModSessionFloorBridge) EtgMultiplayerPlugin

function Check-Order($types, $name, [string[]]$steps) {
    $method = Pick $types $name
    $body = ($method.Body.DescendantTokens() | ForEach-Object Text) -join ''
    $offset = 0
    foreach ($step in $steps) {
        $next = $body.IndexOf($step, $offset, [StringComparison]::Ordinal)
        if ($next -lt 0) { throw "$name missing or reordered: $step" }
        $offset = $next + $step.Length
    }
}
function Check-OwnerBody($unit, $name, $tokens) {
    $nodes = @((Parse-Unit $unit).DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($nodes.Count -ne 1) { throw "Missing or ambiguous writer: $unit.$name" }
    $node = $nodes[0]
    if ((($node.Body.DescendantTokens() | ForEach-Object Text) -join '') -cne $tokens) {
        throw "Unexpected writer: $unit.$name"
    }
}
Check-OwnerBody WireSessionAdmissionIdentityCore Leave '{wireSessionId=Guid.Empty;}'
Check-OwnerBody RunIdentityHelloStateCore LeaveRun '{activeGameplayRun=Guid.Empty;}'
Check-OwnerBody SessionFloorFollowStateCore CancelPendingLoads '{pendingStartSeen=false;followLoadTimer=startLoadTimer=-1f;}'
Check-Order $lifecycle MaterializeEnemySpawn 'BindEnemyState(id,st);','ApplyEnemyTerminal(st,0L);','ApplyPendingEnemyHealth','ApplyPendingEnemyChildAnim(id,st.actor);','ApplyPendingEnemyChildAnimation','ApplyPendingEnemyPoseAfterSpawn','ApplyEnemyVisibility','if(!st.clientTerminal)ConfigureEnemyHitCollider(st);','RestoreReplicaNativeVisuals','ApplyEnemyVisibility'
Check-Order $lifecycle TickEnemySync 'BroadcastEnemySnap();','TickEnemyChildAnim();','TickEnemyChildAnimation();','TickPendingEnemyChildAnim(dt);','DrainPendingEnemySpawns();','TickEnemyGhosts(dt);','TickEnemyDeathPresentations();'
Check-Order $lifecycle TickEnemyGhosts 'ApplyEnemyPresence(st);','st.actor.transform.position=target;','body.Reinitialize();','spr.FlipX=st.flip;','ApplyEnemyBodyFrame(kv.Key,st,spr);','ApplyEnemyVisibility(st);','MeasureReplicaPresentation(spr,st);','TickReplicaBodyParts();','RemoveEnemyState'
Check-Order $lifecycle HandleEnemyRemove 'ApplyEnemyTerminal(state,terminalStarted);','st.actor.transform.position=st.net;','RememberDeadEnemyGuid','BuryEnemyId'
Check-Order $lifecycle ClearEnemies 'DropAllReplicaBodyParts();','ClearEnemyStates();','finalizedHostDeaths.Clear();','ClearEnemyChildPoseState();','ResetEnemyHealthState();','ResetEnemyChildAnimState();','ResetEnemyChildAnimationState();'
Check-Order $floorBridge ResetLocalSessionState 'peerFloorMismatchSince.Clear();','RetireSessionRecovery();','ResetCombatSession();','ClearEnemies();','ResetFloorDescriptors();','ClearPeerState();','ClearManualPeer();','wireAdmission.Leave();','ResetIdentityAnnouncements();','sessionAuthority.LeaveSessionFlags();','runIdentityHello.LeaveRun();','ResetHeartStorageSession();','RefreshBossFlagProgressRun();','sessionAuthority.ClearFloors();','sessionFloorFollow.CancelPendingLoads();','sessionAuthority.ReleaseSlot();','connectionState.SetSinceLastRx(999f);'
Check-Order $uiBridge TickGhosts 'networkPresentationUi.TickGhosts(newNetworkUiHost(this),dt);'
Check-Order $ui TickGhosts 'ReleasePresentation(p.assignedSlot);','DestroyShadowPeer','DrawSmoothing.Clear','UnityEngine.Object.Destroy(go);','MakeGhost(host,p);','p.playoutHistory.Sample','if(!played)','InterpEntityHistory','go.transform.position=target;','DriveGhostAnimation','UpdateRemoteGunVisual','TickShadowPlayer','TickPresentation(dt);','TickMinimapMarkers(dt);','TickGhostCorpses();','ghosts.Remove(dead[i]);','ReleasePresentation(orphanSlot);','PruneRemoteGunVisuals();'
Check-Order $present TickPresentation 'mismatchNow<EtgMultiplayerPlugin.PlayerPresentationPort.FloorGraceSeconds','SetPresentationReason(state,PresLink,!alive,poseRevision);','hiddenFor<HideGraceSeconds'
Check-Order $uiBridge ClearGhosts 'networkPresentationUi.ClearGhosts(newNetworkUiHost(this));'
Check-Order $ui ClearGhosts 'DrawSmoothing.ClearAll();','ClearShadowPlayers();','ClearGhostShots();','ReleasePresentation(PeerSlotForKey(host,kv.Key));','UnityEngine.Object.Destroy(kv.Value);','ghosts.Clear();','ghostCostumes.Clear();','DisposeAllRemoteGunVisuals','ReleaseMinimapMarkers();','ClearGhostCorpses();','peerFloorMismatchSince.Clear();','ReleaseAllScarfMesh();','ClearPlayerCheeseGhosts();','ClearPlayerCardboardGhosts();'
Check-Order $plugin TickFrameInput 'EnforceWindowArrangement();','ToggleNetworkUi();','TryConsumeNetworkPanelEscape();','SyncNetworkPanelInputLock();'
Check-Order $plugin OnGUI 'DrawSystemClock();','if(panelOpen)','GUISkinskin=GUI.skin;','GUI.skin=UiTheme.PanelSkin();','try{','GUI.Window(WindowId,win,','finally{GUI.skin=skin;}','versionBadgeTailState.DrawVersionBadge(this);'
Check-Order $plugin OnDestroy 'Application.logMessageReceived-=CaptureNativeFloorError;','ReleaseNetworkPanelInputLock();','SteamSessionTeardown','DisposeFoyerLobbyUi();','ClearNativeNetworkMenu();','domainRoutes.Cleanup(EtgCleanupReason.Destroy);','DrawSmoothing.ClearAll();','sessionUdp.Close();'
Check-Order $uiBridge DrawPanel 'networkPresentationUi.DrawPanel(newNetworkUiHost(this),id);'
Check-Order $ui DrawPanel 'GUILayout.BeginScrollView','LeaveNetworkSession("panel-stop",true);','GUILayout.EndScrollView();','GUILayout.EndVertical();','GUI.DragWindow();'
'PASS network UI order: ghost lifecycle, visibility, window/input, GUI and teardown'

function Gate($types, $method, $names) {
    $locals = (Pick $types $method).Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $_.Declaration.Variables[0].Identifier.ValueText -cin $names
    }
    if (($locals.Declaration.Variables.Identifier.ValueText -join ' ') -cne ($names -join ' ')) { throw "Gate: $method" }
    $locals | ForEach-Object ToString
}

$code = @(
    'using System; using System.Collections.Generic; using System.Text; using System.Net;'
    foreach ($unit in 'LobbyPanelInputSessionCore','CoopRecoveryInteractionCore') {
        (Parse-Unit $unit).Members | ForEach-Object ToString
    }
    'namespace EtgMultiplayer {'
    $protocol
    'internal sealed class NetworkPresentationUi {'
    Pick $ui 'pendingKick CancelMemberKick'
    'internal int KickSlot { get { return pendingKick.Slot; } set { pendingKick.Slot = value; } }'
    Pick $ui 'GhostFloorMismatchGraceSeconds GhostDestroyGraceSeconds PeerFloorMismatchSeconds IWindow window SWP_NOSIZE EnsureResolution TryPlace EnforceWindowArrangement TryConsumeNetworkPanelEscape SyncInput ReleaseInput'
    $ui.Members | Where-Object { $_.Identifier.ValueText -cin 'NetworkPresentationUi','TryGetBraveInput' }
    'internal bool BodyAlive(EtgMultiplayerPlugin.NetworkUiHost host, EtgMultiplayerPlugin.Peer p) {'
    Gate $ui TickGhosts 'fresh','sameFloor','mismatch','alive'
    'return alive; } internal sealed class NativeWindow : IWindow {'
    Pick $native 'EnumWindowsProc windowLookupProc windowLookupClassBuf windowLookupUnity windowLookupResult windowLookupHiddenFallback Find WindowLookup Visible Place'
@'
    class Process {
        public int Id=7;
        public IntPtr MainWindowHandle=(IntPtr)99;
        public static Process GetCurrentProcess() { return new Process(); }
    }
    int[] handles;
    void EnumWindows(EnumWindowsProc callback, IntPtr pid) {
        foreach (int h in handles) if(!callback((IntPtr)h,pid)) break;
    }
    void GetWindowThreadProcessId(IntPtr h,out uint owner) { owner=(int)h==1 ? 8u : 7u; }
    int GetClassName(IntPtr h,StringBuilder b,int n) { b.Append((int)h==4 ? "UnityWndClass":"other"); return b.Length; }
    int GetWindowTextLength(IntPtr h) { return (int)h==5 ? 0 : 1; }
    bool IsWindowVisible(IntPtr h) { return (int)h!=2; }
    public void EnsureResolution(int width, int height) { throw new Exception("unexpected fake lookup resolution"); }
    bool placed;
    bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags) {
        placed=handle==(IntPtr)4 && after==(IntPtr)1 && x==9 && y==7 && width==0 && height==0 && flags==0x11;
        return placed;
    }
    internal void Selection() {
        handles=new[]{1,2,3,4}; EtgMultiplayerPlugin.Check((int)Find()==4,"prefer Unity");
        new NetworkPresentationUi(this).TryPlace((IntPtr)1,9,7);
        EtgMultiplayerPlugin.Check(placed,"selected handle and placement arguments reach SetWindowPos");
        var callback=windowLookupProc; var buffer=windowLookupClassBuf;
        handles=new[]{1,5,2,3}; EtgMultiplayerPlugin.Check((int)Find()==3,"visible, same owner, titled");
        handles=new[]{1,2}; EtgMultiplayerPlugin.Check((int)Find()==2,"hidden fallback");
        handles=new[]{1,5}; EtgMultiplayerPlugin.Check((int)Find()==99,"no stale handle");
        EtgMultiplayerPlugin.Check(ReferenceEquals(callback,windowLookupProc) && ReferenceEquals(buffer,windowLookupClassBuf) &&
            ReferenceEquals(callback.Target,this),"cached per-instance callback and buffer");
        var other=new NativeWindow { handles=new[]{4} }; other.Find();
        EtgMultiplayerPlugin.Check(!ReferenceEquals(callback,other.windowLookupProc) &&
            !ReferenceEquals(buffer,other.windowLookupClassBuf),"distinct lookup instances");
    }
    } }
    public partial class EtgMultiplayerPlugin {
    internal struct KickTarget { internal int Slot; }
'@
    Pick $plugin 'PluginVersion EnemyOutageHoldSlack EnemyOutageRecoveryGrace ReplicaHeldByOutage RemotePoseFresh peerFloorMismatchSince panelOpen NetworkPanelInputSource panelInputLockedPlayer lobbyPanelInput WindowForceSeconds HWND_BOTTOM'
    Pick (Types (Parse-Unit Session) EtgMultiplayerPlugin) PeerTimeout
    Pick (Types (Parse-Unit RecoveryCompletion) EtgMultiplayerPlugin) coopRecoveryInteraction
    Pick (Types (Parse-Unit KeyOptions) EtgMultiplayerPlugin) nativeRebindTarget
    Pick $uiBridge 'networkPresentationUi GhostFloorMismatchGraceSeconds PeerFloorMismatchSeconds SyncNetworkPanelInputLock ReleaseNetworkPanelInputLock TryConsumeNetworkPanelEscape EnforceWindowArrangement'
    'internal struct NetworkUiHost {'
    Pick $uiHost 'owner NetworkUiHost peerFloorMismatchSince RemotePoseFresh IsClient myFloor hostFloorCounter lobbyPanelInput panelOpen nativeRebindTarget coopRecoveryInteraction SyncNetworkPanelInputLock LogBoth Log wantWindow wantWindowPosition WindowForceSeconds windowPlacedLogged windowPlaceFailLogged winH winW winX winY HWND_BOTTOM'
    '} internal struct PlayerPresentationPort {'
    Pick $presentPort 'owner PlayerPresentationPort CurrentFloor PoseFresh FloorMismatchSeconds FloorGraceSeconds'
    '}'
    'bool LinkVisible(Peer peer) { var port = new PlayerPresentationPort(this);'
    Gate $present TickPresentation 'sameFloorNow','mismatchNow','alive'
    'return alive; }'
@'
    static int checks;
    internal static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    void LogBoth(string s) {}
    BepInEx.Logging.ManualLogSource Log=new BepInEx.Logging.ManualLogSource();
    internal class Peer { public int assignedSlot, floor; public bool hasPos=true,hasIdentity=true; public float lastPacketTime; }
    bool IsClient;
    int myFloor=3,hostFloorCounter=2;
    float sinceLastRx,lastDownlinkGap,lastDownlinkGapEndedAt;
    bool BodyAlive(Peer p) { return networkPresentationUi.BodyAlive(new NetworkUiHost(this),p); }
    void Poses() {
        Peer p=new Peer {assignedSlot=1,floor=3};
        Time.unscaledTime=0; Check(BodyAlive(p) && LinkVisible(p), "mismatch starts");
        Time.unscaledTime=.399f; Check(BodyAlive(p) && LinkVisible(p), "brief mismatch");
        Time.unscaledTime=.4f; Check(BodyAlive(p) && !LinkVisible(p), "hide reason, not retirement");
        Time.unscaledTime=2.499f; Check(BodyAlive(p) && !LinkVisible(p), "preserve body");
        Time.unscaledTime=2.5f; Check(!BodyAlive(p) && !LinkVisible(p), "retire body");
        IsClient=true;
        Check(BodyAlive(p) && LinkVisible(p) && peerFloorMismatchSince.Count==0, "same floor clears timer");
        Time.unscaledTime=4; sinceLastRx=4;
        Check(BodyAlive(p), "shared outage holds pose");
        sinceLastRx=8; Check(!BodyAlive(p), "peer timeout ends hold");
    }
    internal static string trace;
    void Panel() {
        trace=""; coopRecoveryInteraction.OpenNetworkPanel();
        networkPresentationUi.KickSlot=2;
        var gm=GameManager.Instance;
        gm.PrimaryPlayer=new PlayerController();
        SyncNetworkPanelInputLock(); SyncNetworkPanelInputLock();
        Check(trace=="+0", "lock once");
        gm.PrimaryPlayer=new PlayerController { PlayerIDX=1 };
        SyncNetworkPanelInputLock();
        Check(trace=="+0F-0+1", "flush and release old player before acquiring new");
        gm.IsLoadingLevel=true; SyncNetworkPanelInputLock();
        Check(trace=="+0F-0+1-1" && panelInputLockedPlayer==null, "release without an input instance");
        gm.IsLoadingLevel=false; gm.PrimaryPlayer=new PlayerController(); SyncNetworkPanelInputLock();
        nativeRebindTarget=0;
        Check(!TryConsumeNetworkPanelEscape() && panelOpen, "rebind owns escape");
        nativeRebindTarget=-1;
        Input.Pressed=false;
        Check(!TryConsumeNetworkPanelEscape() && panelOpen, "no escape input");
        Check(networkPresentationUi.KickSlot==2, "open panel retains kick confirmation");
        Input.Pressed=true;
        Check(TryConsumeNetworkPanelEscape() && !panelOpen && panelInputLockedPlayer==null, "escape releases");
        Check(networkPresentationUi.KickSlot==0, "escape cancels kick confirmation");
        Check(TryConsumeNetworkPanelEscape(), "consume same-frame repeat");
        Time.frameCount++; ReleaseNetworkPanelInputLock();
        Check(!TryConsumeNetworkPanelEscape() && trace=="+0F-0+1-1+0F-0", "no repeated release");
    }
    bool wantWindow,wantWindowPosition,windowPlacedLogged,windowPlaceFailLogged;
    int winH,winW,winX,winY;
    sealed class FakeWindow : NetworkPresentationUi.IWindow {
        public string events="";
        public IntPtr handle;
        public bool visible;
        public int width,height,x,y;
        public IntPtr after;
        public uint flags;
        public void EnsureResolution(int w,int h) { events+="R"; width=w; height=h; }
        public IntPtr Find() { events+="F"; return handle; }
        public bool Visible(IntPtr h) { Check(h==handle,"visibility uses selected window"); events+="V"; return visible; }
        public void Place(IntPtr h,IntPtr a,int px,int py,uint f) { Check(h==handle,"placement uses selected window"); events+="P"; after=a; x=px; y=py; flags=f; }
    }
    void WindowPlacement() {
        var fake=new FakeWindow();
        var ui=new NetworkPresentationUi(fake);
        winW=960; winH=540; winX=9; winY=7;
        var host=new NetworkUiHost(this);
        Time.frameCount=16;
        ui.EnforceWindowArrangement(host);
        Check(fake.events=="", "disabled window arrangement");
        wantWindow=wantWindowPosition=true;
        Time.frameCount=15;
        ui.EnforceWindowArrangement(host);
        Check(fake.events=="R" && fake.width==960 && fake.height==540, "resolution before placement cadence");
        fake.events=""; Time.frameCount=16;
        ui.EnforceWindowArrangement(host);
        Check(fake.events=="RF" && windowPlaceFailLogged && !windowPlacedLogged, "no handle never placed");
        fake.events=""; fake.handle=(IntPtr)2;
        ui.EnforceWindowArrangement(host);
        Check(fake.events=="RFVP" && windowPlacedLogged && fake.after==(IntPtr)1 &&
            fake.x==9 && fake.y==7 && fake.flags==0x51, "hidden window placed behind without activation");
        fake.events=""; fake.visible=true;
        ui.EnforceWindowArrangement(host);
        Check(fake.events=="RFVP" && fake.flags==0x11, "visible window does not request show");
    }
    public static string Verify() {
        Check(WireProtocol.Revision==255,"protocol");
        new EtgMultiplayerPlugin().Poses();
        new EtgMultiplayerPlugin().Panel();
        new NetworkPresentationUi.NativeWindow().Selection();
        new EtgMultiplayerPlugin().WindowPlacement();
        return "STAGE6_13_14 PASS checks="+checks+" failures=0 wire=255 C#5 offline; native=false";
    }
    }
    static class Time { public static int frameCount; public static float unscaledTime,realtimeSinceStartup; }
    class PlayerController {
        public int PlayerIDX;
        public void SetInputOverride(string key) { if(key!="etgm_network_panel") throw new Exception(key); EtgMultiplayerPlugin.trace+="+"+PlayerIDX; }
        public void ClearInputOverride(string key) { if(key!="etgm_network_panel") throw new Exception(key); EtgMultiplayerPlugin.trace+="-"+PlayerIDX; }
    }
    class GameManager {
        public static GameManager Instance=new GameManager();
        public static bool HasInstance=true;
        public bool IsLoadingLevel;
        public PlayerController PrimaryPlayer;
    }
    class BraveInput {
        public static BraveInput PlayerlessInstance=new BraveInput();
        public BraveInput ActiveActions,CancelAction;
        public bool WasPressed;
        public static bool HasInstanceForPlayer(int id) { return id==0; }
        public static BraveInput GetInstanceForPlayer(int id) { if(id!=0) throw new Exception("missing input"); return PlayerlessInstance; }
        public void Flush() { EtgMultiplayerPlugin.trace+="F"; }
    }
    enum KeyCode { Escape }
    static class Input {
        public static bool Pressed=true;
        public static bool GetKeyDown(KeyCode key) { return key==KeyCode.Escape && Pressed; }
    }
}
namespace BepInEx.Logging { internal class ManualLogSource { public void LogWarning(string value) {} } }
'@
) -join [Environment]::NewLine
Run-PlaybackProbe $code Verify
