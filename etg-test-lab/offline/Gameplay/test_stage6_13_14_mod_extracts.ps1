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
        Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410 && PluginVersion=="0.410.0", "protocol");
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

$domains = [ordered]@{
    Mod = 'Awake Update LateUpdate OnGUI OnApplicationQuit OnDestroy TickFrameActors TickFrameInput RemotePoseFresh IsCompletePacket GameActorBlobShadowBuilder enemyChildAnimBatch peerFloorMismatchSince ghostCostumes RemoteOverrideColorId'
    ModPresentationUi = 'TickFlipMonitor PeerFloorMismatchSeconds TickGhosts GhostCostume MakeGhost MakeFallbackGhost DriveGhostAnimation ApplyRemoteOverrideColor ApplyRemoteCostume ClearGhosts EnumWindowsProc FindOwnWindowHandle WindowLookup EnforceWindowArrangement SyncNetworkPanelInputLock TryGetBraveInput ReleaseNetworkPanelInputLock TryConsumeNetworkPanelEscape CommitRebindKey DrawPanel'
}
$members = [hashtable]::new([StringComparer]::Ordinal)
$owner = [hashtable]::new([StringComparer]::Ordinal)
foreach ($unit in (@($domains.Keys) + @('ModEnemyLifecycle','ModSessionFloorBridge','PlayerPresentation','Identity','Session','CoopRecoveryInteractionCore'))) {
    $types = @((Parse-Unit $unit).Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' } |
        ForEach-Object Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    $extract = $unit -ceq 'ModPresentationUi'
    if ($extract -and ($types.Count -ne 1 -or $types[0].Modifiers.ToString() -cne 'public partial' -or
        (Parse-Unit $unit $offline).Members.Count)) { throw "Wrong partial or offline guard: $unit" }
    foreach ($m in ($types | ForEach-Object Members)) {
        $name = $m.Identifier.ValueText
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $name = $m.Declaration.Variables[0].Identifier.ValueText
            # C# does not specify initialization order between partials.
            if ($extract -and $m.Modifiers.ToString() -notmatch '\bconst\b' -and
                ($m.Declaration.Variables | Where-Object Initializer)) {
                throw "Moved field initializer: $name"
            }
        }
        if (!$name) { continue }
        if ($owner[$name] -and $owner[$name] -cne $unit) { throw "Split member: $name" }
        $owner[$name] = $unit
        $members[$name] += @($m)
    }
}
foreach ($unit in $domains.Keys) {
    foreach ($name in $domains[$unit].Split(' ')) {
        $expected = if ($name -ceq 'TryGetBraveInput') { 2 } else { 1 }
        if ($owner[$name] -cne $unit -or $members[$name].Count -ne $expected) { throw "Expected $unit.$name x$expected" }
    }
}

# Ignore comments and whitespace, but retain guards, arguments and branch order.
function Check-Order($name, [string[]]$steps) {
    $method = $members[$name]
    if ($method.Count -ne 1 -or !$method[0].Body) { throw "Expected one method: $name" }
    $body = ($method[0].Body.DescendantTokens() | ForEach-Object Text) -join ''
    $offset = 0
    foreach ($step in $steps) {
        $next = $body.IndexOf($step, $offset, [StringComparison]::Ordinal)
        if ($next -lt 0) { throw "$name missing or reordered: $step" }
        $offset = $next + $step.Length
    }
}
# Expand the state-writing calls in the order checks. A call to an empty or
# conditional replacement is not equivalent to the original direct write.
function Check-OwnerBody($unit,$name,$tokens) {
    $nodes = @((Parse-Unit $unit).DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($nodes.Count -ne 1 -or (($nodes[0].Body.DescendantTokens() | ForEach-Object Text) -join '') -cne $tokens) {
        throw "Unexpected writer: $unit.$name"
    }
}
Check-OwnerBody WireSessionAdmissionIdentityCore Leave '{wireSessionId=Guid.Empty;}'
Check-OwnerBody RunIdentityHelloStateCore LeaveRun '{activeGameplayRun=Guid.Empty;}'
Check-OwnerBody SessionFloorFollowStateCore CancelPendingLoads '{pendingStartSeen=false;followLoadTimer=startLoadTimer=-1f;}'
Check-Order MaterializeEnemySpawn 'BindEnemyState(id,st);','ApplyEnemyTerminal(st,0L);','ApplyPendingEnemyHealth','ApplyPendingEnemyChildAnim(id,st.actor);','ApplyPendingEnemyChildAnimation','ApplyPendingEnemyPoseAfterSpawn','ApplyEnemyVisibility','if(!st.clientTerminal)ConfigureEnemyHitCollider(st);','RestoreReplicaNativeVisuals','ApplyEnemyVisibility'
Check-Order TickEnemySync 'BroadcastEnemySnap();','TickEnemyChildAnim();','TickEnemyChildAnimation();','TickPendingEnemyChildAnim(dt);','DrainPendingEnemySpawns();','TickEnemyGhosts(dt);','TickEnemyDeathPresentations();'
Check-Order TickEnemyGhosts 'ApplyEnemyPresence(st);','st.actor.transform.position=target;','body.Reinitialize();','spr.FlipX=st.flip;','ApplyEnemyBodyFrame(kv.Key,st,spr);','ApplyEnemyVisibility(st);','MeasureReplicaPresentation(spr,st);','TickReplicaBodyParts();','RemoveEnemyState'
Check-Order HandleEnemyRemove 'ApplyEnemyTerminal(state,terminalStarted);','st.actor.transform.position=st.net;','RememberDeadEnemyGuid','BuryEnemyId'
Check-Order ClearEnemies 'DropAllReplicaBodyParts();','ClearEnemyStates();','finalizedHostDeaths.Clear();','ClearEnemyChildPoseState();','ResetEnemyHealthState();','ResetEnemyChildAnimState();','ResetEnemyChildAnimationState();'
Check-Order ResetLocalSessionState 'peerFloorMismatchSince.Clear();','RetireSessionRecovery();','ResetCombatSession();','ClearEnemies();','ResetFloorDescriptors();','ClearPeerState();','ClearManualPeer();','wireAdmission.Leave();','ResetIdentityAnnouncements();','sessionAuthority.LeaveSessionFlags();','runIdentityHello.LeaveRun();','ResetHeartStorageSession();','RefreshBossFlagProgressRun();','sessionAuthority.ClearFloors();','sessionFloorFollow.CancelPendingLoads();','sessionAuthority.ReleaseSlot();','connectionState.SetSinceLastRx(999f);'
Check-Order TickGhosts 'ReleasePresentation(p.assignedSlot);','DestroyShadowPeer','DrawSmoothing.Clear','UnityEngine.Object.Destroy(go);','MakeGhost(p);','p.playoutHistory.Sample','if(!played)','InterpEntityHistory','go.transform.position=target;','DriveGhostAnimation','UpdateRemoteGunVisual','TickShadowPlayer','TickPresentation(dt);','TickMinimapMarkers(dt);','TickGhostCorpses();','ghosts.Remove(dead[i]);','ReleasePresentation(orphanSlot);','PruneRemoteGunVisuals();'
Check-Order TickPresentation 'mismatchNow<GhostFloorMismatchGraceSeconds','SetPresentationReason(state,PresLink,!alive,poseRevision);','hiddenFor<HideGraceSeconds'
Check-Order ClearGhosts 'DrawSmoothing.ClearAll();','ClearShadowPlayers();','ClearGhostShots();','ReleasePresentation(PeerSlotForKey(kv.Key));','UnityEngine.Object.Destroy(kv.Value);','ghosts.Clear();','ghostCostumes.Clear();','DisposeAllRemoteGunVisuals','ReleaseMinimapMarkers();','ClearGhostCorpses();','peerFloorMismatchSince.Clear();','ReleaseAllScarfMesh();','ClearPlayerCheeseGhosts();','ClearPlayerCardboardGhosts();'
Check-Order TickFrameInput 'EnforceWindowArrangement();','ToggleNetworkUi();','TryConsumeNetworkPanelEscape();','SyncNetworkPanelInputLock();'
Check-Order EnforceWindowArrangement 'if(!wantWindow)return;','FindOwnWindowHandle();','SWP_NOSIZE|SWP_NOACTIVATE','SetWindowPos(hwnd,HWND_BOTTOM,winX,winY,0,0,flags);'
Check-Order OnGUI 'DrawSystemClock();','if(panelOpen)','GUISkinskin=GUI.skin;','GUI.skin=UiTheme.PanelSkin();','try{','GUI.Window(WindowId,win,DrawPanel,','finally{GUI.skin=skin;}','versionBadgeTailState.DrawVersionBadge(this);'
Check-Order OnDestroy 'Application.logMessageReceived-=CaptureNativeFloorError;','ReleaseNetworkPanelInputLock();','SteamSessionTeardown','DisposeFoyerLobbyUi();','ClearNativeNetworkMenu();','ClearGhosts();','ClearEnemies();','ClearShadowPlayers();'
Check-Order DrawPanel 'GUILayout.BeginScrollView','LeaveNetworkSession("panel-stop",true);','GUILayout.EndScrollView();','GUILayout.EndVertical();','GUI.DragWindow();'

function Project($names) {
    foreach ($name in $names.Split(' ')) {
        if (!$members[$name]) { throw "Missing member: $name" }
        $members[$name] | ForEach-Object ToString
    }
}
# Exercise the actual local declarations on both sides of the floor-mismatch gate.
function Gate($method, $names) {
    $locals = $members[$method][0].Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $_.Declaration.Variables[0].Identifier.ValueText -cin $names
    }
    if (($locals.Declaration.Variables.Identifier.ValueText -join ' ') -cne ($names -join ' ')) { throw "Gate: $method" }
    $locals | ForEach-Object ToString
}

$code = @(
    'using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text; using System.Net;'
    foreach ($unit in 'SampleHistory','LobbyPanelInputSessionCore') {
        (Parse-Unit $unit).Members | ForEach-Object ToString
    }
    'namespace EtgMultiplayer {'
    (Parse-Unit Protocol).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'WireProtocol' } | ForEach-Object ToString
    'public partial class EtgMultiplayerPlugin {'
    Project 'PluginVersion ProtocolRevision EnemyOutageHoldSlack EnemyOutageRecoveryGrace PeerTimeout ReplicaHeldByOutage RemotePoseFresh'
    Project 'GhostFloorMismatchGraceSeconds GhostDestroyGraceSeconds peerFloorMismatchSince PeerFloorMismatchSeconds'
    'bool BodyAlive(Peer p) {'
    Gate TickGhosts 'fresh','sameFloor','mismatch','alive'
    'return alive; } bool LinkVisible(Peer peer) {'
    Gate TickPresentation 'sameFloorNow','mismatchNow','alive'
    'return alive; }'
    Project 'panelOpen coopRecoveryInteraction CoopRecoveryInteractionCore lobbyPanelInput NetworkPanelInputSource panelInputLockedPlayer TryGetBraveInput SyncNetworkPanelInputLock ReleaseNetworkPanelInputLock TryConsumeNetworkPanelEscape'
    Project 'EnumWindowsProc windowLookupProc windowLookupClassBuf windowLookupUnity windowLookupResult windowLookupHiddenFallback FindOwnWindowHandle WindowLookup'
@'
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    void LogBoth(string s) {}
    static class Time { public static int frameCount; public static float unscaledTime; }
    class Peer { public int assignedSlot, floor; public bool hasPos=true,hasIdentity=true; public float lastPacketTime; }
    bool IsClient,hosting,sessionStarted;
    int myFloor=3,hostFloorCounter=2;
    float sinceLastRx,lastDownlinkGap,lastDownlinkGapEndedAt;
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
    static string trace;
    class PlayerController {
        public int PlayerIDX;
        public void SetInputOverride(string key) { trace+="+"+PlayerIDX; }
        public void ClearInputOverride(string key) { if(key!="etgm_network_panel") throw new Exception(key); trace+="-"+PlayerIDX; }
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
        public void Flush() { trace+="F"; }
    }
    enum KeyCode { Escape }
    static class Input { public static bool GetKeyDown(KeyCode key) { return true; } }
    int nativeRebindTarget;
    void Panel() {
        trace=""; coopRecoveryInteraction.OpenNetworkPanel();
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
        Check(!TryConsumeNetworkPanelEscape() && panelOpen, "rebind owns escape");
        nativeRebindTarget=-1;
        Check(TryConsumeNetworkPanelEscape() && !panelOpen && panelInputLockedPlayer==null, "escape releases");
        Check(TryConsumeNetworkPanelEscape(), "consume same-frame repeat");
        Time.frameCount++; ReleaseNetworkPanelInputLock();
        Check(!TryConsumeNetworkPanelEscape() && trace=="+0F-0+1-1+0F-0", "no repeated release");
    }

    // Keep the real lookup callback but substitute all native APIs and Process.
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
    int GetClassName(IntPtr h,System.Text.StringBuilder b,int n) { b.Append((int)h==4 ? "UnityWndClass":"other"); return b.Length; }
    int GetWindowTextLength(IntPtr h) { return 1; }
    bool IsWindowVisible(IntPtr h) { return (int)h!=2; }
    void Windows() {
        handles=new[]{1,2,3,4}; Check((int)FindOwnWindowHandle()==4, "prefer Unity");
        var callback=windowLookupProc; var buffer=windowLookupClassBuf;
        handles=new[]{1,2,3}; Check((int)FindOwnWindowHandle()==3, "visible, same owner");
        handles=new[]{1,2}; Check((int)FindOwnWindowHandle()==2, "hidden fallback");
        handles=new[]{1}; Check((int)FindOwnWindowHandle()==99, "no stale handle");
        Check(ReferenceEquals(callback,windowLookupProc) && ReferenceEquals(buffer,windowLookupClassBuf) &&
            ReferenceEquals(callback.Target,this), "cached per-instance callback and buffer");
    }
    public static string Verify() {
        Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410 && PluginVersion=="0.410.0","protocol");
        new EtgMultiplayerPlugin().Poses();
        new EtgMultiplayerPlugin().Panel();
        new EtgMultiplayerPlugin().Windows();
        return "STAGE6_13_14 PASS checks="+checks+" failures=0 wire=255/410/0.410.0 C#5 offline; native=false";
    }
} }
'@
) -join [Environment]::NewLine
Run-PlaybackProbe $code Verify
