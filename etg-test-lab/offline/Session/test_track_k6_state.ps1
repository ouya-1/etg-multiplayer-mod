#requires -Version 7.0
# #2546: compare the nine K6 partials to the Wave 1 baseline. Compile only the
# selected production slices with in-memory game, writer and Steam stand-ins.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $repo 'src')
. (Join-Path $PSScriptRoot '../../support/t3/Session/K6.ps1')
$options = $t3Options

# Before, after and exact moved declarators (source order, not line numbers).
$plan = [ordered]@{
    Lifecycle = 43,30,'coopPitRecoveries coopStrandedHideClears coopStrandedHideLogAt coopLastDodgeRolling coopDodgeEndRetryUntilFrame coopDodgeEndEdges coopGunHideGuardErrorLogged pendingCoopUiRestore coopLastLocalGhostState coopLastTrackedUiPlayer coopWipeStateReleases gameOverRequests gameOverRequestFailures settlementVisibleTrace'
    Identity = 28,20,'explicitParticipantId contentFingerprintReady contentFingerprintDetail contentFingerprintError contentHelloHeld contentDeferralLogTimer contentPrewarmTimer contentPrewarmRan contentPrewarmFailureLogged'
    Reconnect = 42,32,'clientRecoveryWrite writingClientJournal writingClientJournalBytes recoveryHandshakeRejectReason recoveryHandshakeRejectTimer recoveryInvalidEscrow recoveryCeaseSkipped recoveryCeaseFailures'
    ModSessionFloorBridge = 7,2,'floorFingerprintLogged floorFingerprintLastHash floorFingerprintLines floorFingerprintRoomCount floorFingerprintDungeonId nextFloorFingerprintCheck'
    ModNetworkHeartbeat = 51,45,'readyFilePath sendBufferBytes localPosePilot localPoseClipIndex'
    Session = 23,20,'relaySlots relayPackets relaySamples relayOrigins'
    DemonWallDeathTransport = 8,3,'demonWallDeathReplay demonWallDeathWorld demonWallDeathFloor demonWallDeathEpoch demonWallDeathSession demonWallDeathClock'
    MineFlayerTrailTransport = 5,3,'mineFlayerTrailReplay mineFlayerTrailClientResource mineFlayerTrailStreamErrors'
    SteamDirectory = 40,31,'directoryQuery directoryDataUpdate directoryPending directoryIncoming directoryMarkerAt directoryGeneration directoryDeadline directoryNextClick directoryJoinDeadline directoryFailureCount'
}
function Plugin($source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$unit $d" } }
    $plugins = @($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($plugins.Count -ne 1) { throw "$unit plugin count" }
    $plugins[0]
}
function Direct($node) {
    $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $node.Modifiers.Text -notcontains 'static' -and $node.Modifiers.Text -notcontains 'const'
}
function Fields($type) {
    foreach ($m in $type.Members) {
        if (!(Direct $m)) { continue }
        foreach ($v in $m.Declaration.Variables) {
            [pscustomobject]@{
                Name = $v.Identifier.ValueText
                Signature = "$($m.Modifiers) $($m.Declaration.Type) $v"
                Initialized = $null -ne $v.Initializer
                Source = $m.ToString()
            }
        }
    }
}
function Rest($type, $except) {
    foreach ($m in $type.Members) {
        if ($m -ne $except -and !(Direct $m)) { $m.ToString() }
    }
}
# The legacy census compares entire members, including unrelated P2 call sites.
# Reverse only the *pinned* migration hunks in memory after matching every new
# line and its context exactly. Never derive a delta from the working tree.
# This projection is for historical comparisons only; compile the live members.
function Get-PreMigrationView([string]$rootDir, [string]$path, [string]$live, [string]$from, [string]$to) {
    $patch = @(git --no-optional-locks -C $rootDir -c color.ui=false diff --no-ext-diff --no-textconv --unified=3 $from $to -- $path)
    if ($LASTEXITCODE -or !$patch.Count) { throw "Missing pinned migration: $path ($from..$to)" }
    $lines = [Collections.Generic.List[string]]::new([string[]]($live.Replace("`r",'') -split "`n"))
    for ($i = $patch.Count - 1; $i -ge 0; --$i) {
        if ($patch[$i] -cnotmatch '^@@ -[0-9]+(?:,([0-9]+))? \+([0-9]+)(?:,([0-9]+))? @@') { continue }
        $start = [int]$Matches[2] - 1
        $count = if ($Matches[3]) { [int]$Matches[3] } else { 1 }
        $old = [Collections.Generic.List[string]]::new()
        $now = [Collections.Generic.List[string]]::new()
        for ($j = $i + 1; $j -lt $patch.Count -and !$patch[$j].StartsWith('@@'); ++$j) {
            $line = $patch[$j]
            if ($line.StartsWith(' ') -or $line.StartsWith('-')) { $old.Add($line.Substring(1)) }
            if ($line.StartsWith(' ') -or $line.StartsWith('+')) { $now.Add($line.Substring(1)) }
        }
        if ($now.Count -ne $count -or $start -lt 0 -or $start + $count -gt $lines.Count -or
            ($now -join "`n") -cne ($lines.GetRange($start,$count) -join "`n")) { throw "$path differs from reviewed migration $to at line $($start+1)" }
        $lines.RemoveRange($start,$count); $lines.InsertRange($start,$old)
    }
    $lines -join "`n"
}
$pluginTypes = @{}
$projection = [Collections.Generic.List[string]]::new()
$before = $after = $liveAfter = $moved = $references = 0
foreach ($unit in $plan.Keys) {
    $area = if ($unit -in 'DemonWallDeathTransport','MineFlayerTrailTransport','SteamDirectory') { 'Networking' } else { 'Session' }
    $path = "src/$area/EtgMultiplayer$unit.cs"
    $lines = git --no-optional-locks -C $repo show --no-ext-diff --no-textconv "2a55d21a:$path"
    if ($LASTEXITCODE) { throw "Missing baseline for $unit" }
    $original = $lines -join [char]10
    $current = (Source $unit).Replace([string][char]13,'')
    $old = Plugin $original
    $live = $pluginTypes[$unit] = Plugin $current
    $physical = @{Lifecycle=21; Identity=17; Reconnect=23; ModSessionFloorBridge=2; ModNetworkHeartbeat=44;
        Session=16; DemonWallDeathTransport=3; MineFlayerTrailTransport=3; SteamDirectory=29}
    if (@(Fields $live).Count -ne $physical[$unit]) { throw "$unit P2 physical field count" }
    if ($unit -ceq 'SteamDirectory') {
        # W5: reverse only the new interval argument for the pinned P2 comparison; compile the live owner below.
        $call = 'steamDirectoryVisibility.TryBeginMembershipRefresh(scopeChanged, now, SteamMembershipRefreshSeconds)'
        if ([regex]::Matches($current, [regex]::Escape($call)).Count -ne 1) { throw 'SteamDirectory W5 interval call' }
        $current = $current.Replace($call, 'steamDirectoryVisibility.TryBeginMembershipRefresh(scopeChanged, now)')
    }
    if ($unit -ceq 'Session') {
        # The verified Session hub-port insertion shifted the pinned P2 hunks. Reverse its exact hunk first.
        $current = Get-PreMigrationView $repo $path $current '713d0802d' 'e57886507'
    }
    if ($unit -cnotin 'DemonWallDeathTransport','MineFlayerTrailTransport') {
        $current = Get-PreMigrationView $repo $path $current '380f8a1a' '57ca09e67'
    }
    $new = Plugin $current
    $liveCount = @(Fields $new).Count
    if ($liveCount -ne $plan[$unit][1]) { throw "$unit live field count" }
    if ($unit -ceq 'ModNetworkHeartbeat') {
        # C4: reverse just these sites for the historical K6 comparison. Compile live sites below.
        $core = Get-T3Member LocalPoseRefsCore LocalPoseRefsCore ''
        if ($core.Modifiers.ToString() -cne 'internal sealed' -or $core.Parent.Name.ToString() -cne 'EtgMultiplayer') { throw 'C4 core' }
        $decl = 'private readonly LocalPoseRefsCore localPoseRefs = new LocalPoseRefsCore();'
        $oldFetch = Get-K6LegacyFetch $old
        $reverse = $current.Replace($decl, (@(Fields $core).Source -join ([char]10 + '        ')))
        $reverse = $reverse.Replace('tk2dSpriteAnimator pa = localPoseRefs.ResolveAnimator(ps);', $oldFetch.TrimEnd())
        $reverse = $reverse.Replace('localPoseRefs.ClipChanged(current, clips) || modNetworkHeartbeatTailState.localPosePilot != pilotPose',
            'localPoseClip != current || modNetworkHeartbeatTailState.localPosePilot != pilotPose || localPoseClips != clips')
        $reverse = $reverse.Replace('localPoseRefs.RememberClip(current, clips);', "localPoseClip = current;" + [char]10 + '                                localPoseClips = clips;')
        $new = Plugin $reverse
    }
    $reverseGate = $current
    if ($unit -in 'Reconnect','Session') {
        # R3: reverse only the named transitions for historical equality; run the live projection below.
        $reverseGate = $current.Replace('private ClientRecoveryJournal availableClientJournal;', 'private ClientRecoveryJournal availableClientJournal, pendingClientJournal;').Replace('private bool clientRecoveryApplied, recoverySelectingCharacter;', 'private bool clientRecoveryRequired, clientRecoveryApplied, recoverySelectingCharacter;')
        $reverseGate = $reverseGate.Replace('private byte[] pendingRecoveryHandshakePacket;',('private ClientRecoveryHandshake clientRecoveryHandshake;' + [char]10 + '        private byte[] pendingRecoveryHandshakePacket;'))
        $reverseGate = $reverseGate.Replace('clientRecoveryGate.DiscardJournal();'+[char]10+'            availableClientJournal = null;', 'availableClientJournal = pendingClientJournal = null;')
        $reverseGate = $reverseGate -creplace 'clientRecoveryApplied = recoverySelectingCharacter = false;\n +clientRecoveryGate\.ClearRequirement\(\);','clientRecoveryRequired = clientRecoveryApplied = recoverySelectingCharacter = false;'
        $reverseGate = $reverseGate.Replace('clientRecoveryGate.StageJournal(availableClientJournal);','pendingClientJournal = availableClientJournal;').Replace('clientRecoveryGate.DiscardJournal();','pendingClientJournal = null;')
        $reverseGate = $reverseGate.Replace('clientRecoveryGate.InvalidateHandshake();','clientRecoveryHandshake = null;').Replace('clientRecoveryGate.BindValidatedHandshake(pending);','clientRecoveryHandshake = pending;')
        $reverseGate = $reverseGate.Replace('clientRecoveryGate.YieldToHostResume();',('clientRecoveryRequired = false;'+[char]10+'                pendingClientJournal = null;')).Replace('clientRecoveryGate.RequireJournalRecovery();','clientRecoveryRequired = true;')
        $new = Plugin $reverseGate
    }
    $kind = $unit + 'TailState'
    $key = $kind.Substring(0,1).ToLowerInvariant() + $kind.Substring(1)
    $classes = @($new.Members | Where-Object { $_.Identifier.ValueText -ceq $kind })
    if ($classes.Count -ne 1 -or $classes[0].Modifiers.ToString() -cne 'private sealed') { throw "$unit holder" }
    $box = $classes[0]
    $a = @(Fields $old)
    $b = @(Fields $new)
    $inner = @(Fields $box)
    $owner = @($b | Where-Object Name -ceq $key)
    if ($owner.Count -ne 1 -or $owner[0].Source -cne "private readonly $kind $key = new $kind();" -or
        @(Rest $box $null).Count -or ($inner.Name -join ' ') -cne $plan[$unit][2] -or
        $a.Count -ne $plan[$unit][0] -or $b.Count -ne $(if ($unit -ceq 'ModNetworkHeartbeat') { 48 } elseif ($unit -ceq 'Reconnect') {35} else { $liveCount })) { throw "$unit field set" }

    $expected = foreach ($f in $a) {
        if ($f.Name -cin $inner.Name) {
            if (!$f.Signature.StartsWith('private ')) { throw "$unit non-private move" }
            $f.Signature -creplace '^private ','internal '
        }
    }
    $retained = @($a | Where-Object { $_.Name -cnotin $inner.Name })
    $outer = @($b | Where-Object Name -cne $key)
    if (($expected -join ';') -cne ($inner.Signature -join ';') -or
        ($retained.Signature -join ';') -cne ($outer.Signature -join ';')) { throw "$unit type, modifiers, value or order" }
    $expanded = @(foreach ($f in $b) { if ($f.Name -ceq $key) { $inner } else { $f } })
    if ((($a | Where-Object Initialized).Name -join ',') -cne (($expanded | Where-Object Initialized).Name -join ',')) {
        throw "$unit initializer order"
    }

    # Compare all other members verbatim, including Harmony and static/const.
    # Count identifier tokens, NOT log text such as "(recoveryInvalidEscrow=...)".
    $prefix = $key + '.'
    $body = (Rest $new $box) -join [char]10
    if ($unit -ceq 'Session') {
        # Reverse exactly the four IdentityRosterCore sites for the historical comparison.
        $rosterSites = [ordered]@{
            '!identityRosterCore.MatchesMask(packet[6])' = 'packet[6] != identityRosterMask'
            'object lease = identityRosterCore.BeginLease();' = ('object lease = new object();' + [char]10 + '            identityRosterLease = lease;')
            'identityRosterCore.SetMask(packet[6]);' = 'identityRosterMask = packet[6];'
            '!identityRosterCore.IsCurrent(lease)' = '!object.ReferenceEquals(identityRosterLease, lease)'
        }
        foreach ($site in $rosterSites.Keys) {
            if ([regex]::Matches($body, [regex]::Escape($site)).Count -ne 1) { throw "Session roster site: $site" }
            $body = $body.Replace($site, $rosterSites[$site])
        }
        # M7: reverse only the three unwrapped Goop drop commands for the K6 comparison.
        foreach ($kindName in 'Chunk','Begin','End') {
            $call = "goopIngressCounters.NoteUnwrapped$($kindName)Drop();"
            if ([regex]::Matches($body, [regex]::Escape($call)).Count -ne 1) { throw "Session M7 site: $call" }
            $body = $body.Replace($call, "unwrappedGoop$($kindName)Drops++;")
        }
    }
    if ($body.Replace($prefix, '') -cne ((Rest $old $null) -join [char]10)) { throw "$unit changed logic" }
    $uses = 0
    foreach ($t in $old.DescendantTokens()) {
        if ($t.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -and
            $t.ValueText -cin $inner.Name -and $t.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { $uses++ }
    }
    if ([regex]::Matches($body, '\b' + [regex]::Escape($prefix) + '(' + ($inner.Name -join '|') + ')\b').Count -ne $uses) {
        throw "$unit unqualified reference"
    }
    if ($unit -eq 'Reconnect') {
        foreach ($bounds in $handshakeLayout) {
            $part = Get-SessionInterval $new $bounds.Start $bounds.Before
            if ($part -cne (Get-SessionInterval $old $bounds.Start $bounds.Before)) { throw 'R26A/R28A handshake interval' }
            $start = if ($bounds.Live -ceq 'pendingRecoveryHandshakePacket') { 'pendingRecoveryHandshakePeer' } else { $bounds.Live }
            $projection.Add((Get-SessionInterval $pluginTypes[$unit] $start $bounds.Before))
        }
    }
    # For legacy text projections the holder and reference MUST travel together.
    $liveBox = @($live.Members.Where({$_.Identifier.ValueText -ceq $kind}))
    $liveRef = @((Fields $live) | Where-Object Name -ceq $key)
    if ($liveBox.Count -ne 1 -or $liveRef.Count -ne 1 -or
        ($liveBox[0].DescendantTokens().Text -join ' ') -cne ($box.DescendantTokens().Text -join ' ') -or
        $liveRef[0].Source -cne $owner[0].Source) { throw "$unit live K6 holder" }
    $box = $liveBox[0]; $owner = $liveRef
    $window = if ($k6Windows.ContainsKey($unit)) {
        Get-SessionInterval $pluginTypes[$unit] $k6Windows[$unit][0] $k6Windows[$unit][1]
    } else { $box.ToString() + [char]10 + $owner[0].Source }
    if (!$window.Contains($box.ToString()) -or !$window.Contains($owner[0].Source)) { throw "$unit legacy slice" }
    $projection.Add($window)
    $liveAfter += $liveCount
    $before += $a.Count; $after += $b.Count; $moved += $inner.Count; $references += $uses
}
if ($before -ne 247 -or $after -ne 192 -or $liveAfter -ne 186 -or $moved -ne 64) { throw 'K6 direct instance count' }

# K6's shared extractor still names two former fields. Keep its unchanged
# selectors, binding just those inputs to the production P2 owners.
$legacyMembers = (Get-Command Members -CommandType Function).ScriptBlock
function Members($unit,$list) {
    foreach ($id in $list.Split(' ')) {
        if ($unit -ceq 'Reconnect' -and $id -ceq 'clientRecoveryApplied') {
            $core = Get-T3Member ClientRecoveryProgressCore ClientRecoveryProgressCore
            'private sealed class ClientRecoveryProgressCore {'
            foreach ($slot in 'clientRecoveryApplied','Applied','AcceptJournalRestore') { (Get-T3Node $core $slot).ToString() }
            '}'
            Get-T3Members ClientRecoveryProgressCore 'clientRecoveryProgress clientRecoveryApplied'
        } elseif ($unit -ceq 'SteamDirectory' -and $id -ceq 'directoryVisible') {
            Get-T3Members SteamDirectory 'directoryBusy steamDirectoryVisibility'
        } else { & $legacyMembers $unit $id }
    }
}
$probe = @(
    'using System.Collections.Generic; using System.Globalization; using System.Reflection; using PeerHandle = System.Int32;'
    Source PlayerPoseBatchWire
    Source LocalPoseRefsCore
    Source NetworkMenuJoinViewCore
    Source SteamRoomDirectoryVisibilityCore
    'class MainMenuFoyerController {} class dfButton {}'
    'namespace EtgMultiplayer {'
    Get-T3Members SteamDirectory 'SteamRoomVisibility' ''
    'class tk2dBaseSprite { public T GetComponent<T>() { return default(T); } }'
    'class tk2dSpriteAnimator {}'
    'class tk2dSpriteAnimationClip { public string name; }'
    'static class WireProtocol { public const byte Revision=255, MsgPlayerPoseBatch=10, ScopeFloor=2; public const uint Magic=0x4D475445; public const int CompatibilityRevision=410, MaxInnerPayload=1164; public static uint OriginKey(uint id) { return id; } }'
    'public class K6Probe {'
    $projection
    Get-K6Projection
    Get-T3Members Identity 'wireAdmission'
    'private sealed class WireSessionAdmissionIdentityCore {'
    $admission = Get-T3Member WireSessionAdmissionIdentityCore WireSessionAdmissionIdentityCore
    foreach ($slot in 'contentManifestRejections','protocolMismatchRejects','ContentManifestRejections','ProtocolMismatchRejects') {
        (Get-T3Node $admission $slot).ToString()
    }
    '}'
    Get-T3Members PlayerItemPoof 'PlayerItemPoofDisconnectedCountCore playerItemPoofDisconnects DiscardDisconnectedPlayerItemPoofs'
    Get-T3Members Menu 'networkMenuJoinView steamJoining'
@'
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    static class Time { public static float unscaledTime, realtimeSinceStartup; }
    class PlayerController {
        public bool IsGhost;
        public object inventory = new object(), carriedConsumables = new object(), healthHaver = new object();
    }
    class DungeonData { public List<int> rooms = new List<int> { 1 }; }
    class Dungeonator {
        public class RoomHandler {}
        public class Dungeon {
            public DungeonData data = new DungeonData();
            public int id = 7;
            public int GetInstanceID() { return id; }
        }
    }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance = true, IsBossIntro;
        public PlayerController PrimaryPlayer = new PlayerController();
        public bool IsPaused, IsLoadingLevel, IsFoyer;
        public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    }
    class GameUIRoot {
        public static bool HasInstance = true;
        public static GameUIRoot Instance = new GameUIRoot();
        public int shows;
        public bool IsCoreUIVisible() { return true; }
        public void ShowCoreUI(string id) { shows++; }
    }
    class Floor { public string scene; public int seed; }
    Floor currentFloorDescriptor = new Floor();
    bool personalPauseActive, tickSectionAllocEnabled, hostFloorLoading;
    object clientLoadingFloor;
    const int TickAllocSlotCheckpointLayoutHash = 0;
    int hashCalls, logs, prewarms;
    uint layout = 11;
    void LogBoth(string s) { logs++; }
    static class AccessTools { public static FieldInfo Field(Type type,string name) { return null; } }
    uint CheckpointLayoutHash() { hashCalls++; return layout; }
    long TickSectionBegin(out long start) { start=0; return 0; }
    void TickSectionEnd(int k, long t, long h) {}
    class CompatPickupWireMap {}
    uint LocalContentFingerprint() { prewarms++; return contentFingerprint; }
    int PoseClipIndexByName(tk2dSpriteAnimationClip[] clips,string name) {
        for (int i=0; i<clips.Length; i++) if (clips[i].name == name) return i;
        return -1;
    }
    void CheckLocal(K6Probe other) {
        Check(coopWipeVerdictSnapshot=="none" && lifecycleTailState.coopDodgeEndRetryUntilFrame==-1,"life sentinels");
        var gm=GameManager.Instance;
        gm.PrimaryPlayer.IsGhost=true; TickCoopUiRestore();
        gm.IsPaused=true; gm.PrimaryPlayer.IsGhost=false; TickCoopUiRestore();
        Check(lifecycleTailState.pendingCoopUiRestore && !other.lifecycleTailState.pendingCoopUiRestore,"deferred UI");
        gm.IsPaused=false; TickCoopUiRestore(); TickCoopUiRestore();
        Check(!lifecycleTailState.pendingCoopUiRestore && GameUIRoot.Instance.shows==1,"restore once");
        Check(identityTailState.contentFingerprintDetail=="not computed","fingerprint sentinel");
        Time.realtimeSinceStartup=2; NoteContentDeferral("client"); NoteContentDeferral("client");
        Check(logs==1 && other.identityTailState.contentDeferralLogTimer==0,"deferral throttle");
        TickContentPrewarm(); TickContentPrewarm();
        Time.realtimeSinceStartup+=ContentPrewarmRetrySeconds; TickContentPrewarm();
        Check(prewarms==2 && logs==2 && !other.identityTailState.contentPrewarmRan,"prewarm retry");
        identityTailState.contentFingerprintReady=true; Time.realtimeSinceStartup+=2; TickContentPrewarm();
        Check(prewarms==2,"ready prewarm stops");
        var state=modSessionFloorBridgeTailState;
        Check(state.floorFingerprintLogged==-1,"floor sentinel");
        LogFloorFingerprint(); LogFloorFingerprint();
        Check(state.floorFingerprintLines==1 && hashCalls==1,"floor throttle");
        Time.realtimeSinceStartup+=2; LogFloorFingerprint();
        Check(hashCalls==2 && state.floorFingerprintLines==1,"unchanged layout");
        layout++; gm.Dungeon.data.rooms.Add(2); LogFloorFingerprint();
        Check(state.floorFingerprintLines==2,"room change");
        gm.Dungeon.id++; LogFloorFingerprint();
        Check(state.floorFingerprintLines==1 && other.modSessionFloorBridgeTailState.floorFingerprintLogged==-1,"new dungeon");
        var clip=new tk2dSpriteAnimationClip { name="idle" };
        var clips=new[]{new tk2dSpriteAnimationClip { name="idle" },clip};
        Check(ClipIndex(clips,clip,false)==1 && ClipIndex(clips,clip,true)==0,"pilot mode invalidates index");
        Check(other.modNetworkHeartbeatTailState.localPoseClipIndex==-1 && ClipIndex(null,null,false)==-1,"clip reset/isolation");
    }

    const int MaxPeers=3, PlayerStatePacketSize=96, WorldEnvelopeSize=36;
    const uint Magic=WireProtocol.Magic;
    bool IsClient, hosting=true, sessionStarted=true, localSessionLeftNatively;
    int myFloor=1, hostFloorCounter=1, lastFollowedFloor=1, manualPeer=99;
    byte mySlot=1;
    Guid wireSessionId=Guid.NewGuid(), participantId=Guid.NewGuid(), host=Guid.NewGuid(), runId=Guid.NewGuid();
    uint sessionEpoch=1, localOriginBinding=123;
    class Peer {
        public int assignedSlot, handle;
        public uint originBinding, connectionGeneration;
        public Guid participantId;
        public float lastRx;
        public bool transportRecoveryPending, recoveryRequired, contentVerified=true, hasLifeOrbReleasePose;
        public Gate poseGate=new Gate();
    }
    Dictionary<int,Peer> peers=new Dictionary<int,Peer>(), remotePlayers=new Dictionary<int,Peer>();
    int[] poseRxBySlot=new int[4];
    int poseDropClientNotHost, envelopeOriginRejects, poseDropEnvelope, poseDropSlot, poseDropClientOwnSlot, poseDropClientIdentity;
    bool IsCompletePacket(byte[] data) { return data.Length==PlayerStatePacketSize; }
    bool RemoteIdentityAdmitted(int slot,uint binding,Peer p) { return binding==p.originBinding; }
    void ApplyRemotePose(byte[] data, Peer p, int source,uint binding) {}
    class Pool { public byte[] Rent(int size) { return new byte[size]; } public void Return(byte[] b) {} }
    Pool poseSendBuffer=new Pool();
    static class EnvelopeCodec {
        public static void WriteInto(byte[] b,byte[] a,byte scope,ushort floor,uint epoch,Guid id,uint binding) {
            Array.Copy(a,0,b,WorldEnvelopeSize,a.Length);
        }
        public static Guid ReadGuid(byte[] data,int pos) {
            byte[] b=new byte[16]; Array.Copy(data,pos,b,0,16); return new Guid(b);
        }
    }
    int sends;
    byte[] last;
    void SendTo(byte[] b,int peer) { sends++; last=b; }
    void TrySendWorldPacketToPeer(byte[] b,int target) {
        Check(ValidatePlayerPoseBatchPacket(b) && b[6]==2,"two-origin batch");
        for(int p=PlayerPoseBatchWire.Header; p<b.Length; p+=PlayerPoseBatchWire.Prefix+PlayerStatePacketSize) {
            int slot=b[p+PlayerPoseBatchWire.Prefix+5];
            Check(slot!=target && PlayerPoseBatchWire.Origin(b,p)==peers[slot].originBinding,"batch source and binding");
        }
        SendTo(b,target);
    }
    class WireSessionKey { public WireSessionKey(Guid id,uint epoch) {} }
    class Gate { public Gate Watermark { get { return this; } } public void Reset(string r,uint b,WireSessionKey s) {} }
    int poseNamespaceResets;
    List<int> coopSignals=new List<int>(), playerItemPoofSeen=new List<int>(), kickableKickAudioSeen=new List<int>(), playerItemPoofQueue=new List<int>();
    void ClearSuperhotClock() {} void ClearCompanionPetting() {} void ClearPlayerBurnBurst() {} void ClearPlayerCosmic() {}
    void ClearCompatPersistentVisuals() {} void ClearPlayerBattleStandard() {} void ClearPlayerRageFace() {} void ClearPlayerJetpack() {}
    void ClearGunLight() {} void ClearTalkingGun() {} void ClearBlackHolePresentation() {} void ClearInstantSingleVisual() {}
    void ClearCompatProjectileImpactVfx() {} void ResetCompatWorldPointVfxState(bool reset) {} void ResetRemotePoseSpatialState(Peer p) {}
    void CheckRelay(K6Probe other) {
        var s=sessionTailState;
        Check(s.relaySlots.Length==4 && s.relayPackets.Length==5 && s.relaySamples.Length==4 && s.relayOrigins.Length==4,"relay capacity");
        Check(s.relaySlots!=other.sessionTailState.relaySlots && s.relaySamples!=other.sessionTailState.relaySamples
            && s.relayOrigins!=other.sessionTailState.relayOrigins && s.relayPackets!=other.sessionTailState.relayPackets,"separate arrays");
        byte[] pose=new byte[PlayerStatePacketSize];
        Array.Copy(BitConverter.GetBytes(Magic),pose,4); pose[4]=1; pose[22]=1;
        RelayRemotePose(pose,0,1,1); RelayRemotePose(pose,MaxPeers+1,1,1); RelayRemotePose(pose,1,1,0);
        Check(!relayPending,"invalid slot or binding");
        for (int i=1;i<=MaxPeers;i++) {
            peers[i]=new Peer { assignedSlot=i, originBinding=(uint)(10+i) };
            RelayRemotePose(pose,i,i,peers[i].originBinding);
        }
        FlushRelayedPlayerPoseBatches(); FlushRelayedPlayerPoseBatches();
        Check(sends==3 && !relayPending && s.relaySlots[1].Binding==0 && other.sessionTailState.relaySlots[1]==null,"one fan-out");
        var slot=s.relaySlots[1];
        RelayRemotePose(pose,1,1,11); sessionEpoch++; ResetRemotePoseState("epoch"); FlushRelayedPlayerPoseBatches();
        Check(!relayPending && slot.Binding==0 && sends==3 && poseNamespaceResets==1,"no stale epoch send");
        RelayRemotePose(pose,1,1,11); FlushRelayedPlayerPoseBatches();
        Check(sends==5 && slot==s.relaySlots[1] && last.Length==WorldEnvelopeSize+PlayerStatePacketSize,"slot reuse and single fallback");
    }

    class RecoveryFileWriter {
        public class Write { public string Path; public Exception Error; public bool Done; }
        public byte[] buffer;
        public Write Enqueue(string path,int kind,byte[] data) {
            Check(kind==2,"journal write kind"); buffer=data; return new Write { Path=path };
        }
        public bool IsCompleted(Write w) { return w.Done; }
        public void Wait(Write w) { w.Done=true; }
    }
    RecoveryFileWriter recoveryFileWriter=new RecoveryFileWriter();
    class Currency { public long walletPersistAfterLocalChange; public int currency; }
    Currency currencyState=new Currency();
    class ClientRecoveryJournal {
        public Guid identity,host; public uint epoch; public bool ended;
        public Currency inventory=new Currency();
    }
    int acknowledged;
    void AcknowledgeDurablePickupGrants(ClientRecoveryJournal j) { acknowledged++; }
    void SetRecoveryError(string error) { recoveryError=error; }
    Guid ParticipantForSlot(int slot) { return host; }
    class CoopLife { public Guid identity; }
    Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
    class HostCheckpoint { public Guid id; public uint epoch,layout; }
    HostCheckpoint clientHostCheckpoint;
    Guid clientHostTransfer;
    K6Probe Instance;
    bool clientRecoveryCompletionActive, clientJournalRestoreActive, clientHostResumeRequired, clientHostResumeApplied, clientHostResumePrepared;
    bool ClientJournalRestoreCommitted(ClientRecoveryJournal j) { return j==availableClientJournal; }
    void CheckRecovery(K6Probe other) {
        IsClient=true; hosting=false; clientRecoveryPath="virtual";
        var r=reconnectTailState;
        Check(r.recoveryHandshakeRejectReason=="" && r.clientRecoveryWrite==null,"recovery sentinels");
        byte[] bytes={ 2,3 };
        var journal=new ClientRecoveryJournal { identity=participantId, epoch=sessionEpoch, host=host };
        r.writingClientJournal=journal; r.writingClientJournalBytes=bytes;
        var write=r.clientRecoveryWrite=recoveryFileWriter.Enqueue(clientRecoveryPath,2,bytes);
        Check(!CompleteClientRecoveryWrite(false) && r.clientRecoveryWrite==write && acknowledged==0,"pending");
        write.Error=new Exception("offline");
        Check(!CompleteClientRecoveryWrite(true) && failedClientRecoveryWrites[clientRecoveryPath]==bytes && clientRecoveryDirty,"retain failed bytes");
        Check(r.clientRecoveryWrite==null && r.writingClientJournal==null && r.writingClientJournalBytes==null && acknowledged==0,"no failed ack");
        Check(!CompleteClientRecoveryWrite(false) && other.CompleteClientRecoveryWrite(false),"failure isolated");
        RetryFailedClientRecoveryWrite(clientRecoveryPath);
        Check(recoveryFileWriter.buffer==bytes && failedClientRecoveryWrites.Count==0 && acknowledged==0 &&
            clientRecoveryReloadRequired && clientRecoveryWrites==1 && recoveryError=="","retry requests reload, not ack");
        r.writingClientJournal=journal; r.writingClientJournalBytes=bytes;
        r.clientRecoveryWrite=recoveryFileWriter.Enqueue(clientRecoveryPath,2,bytes);
        Check(CompleteClientRecoveryWrite(true) && CompleteClientRecoveryWrite(false) && acknowledged==1 &&
            availableClientJournal==journal && !clientRecoveryReloadRequired && lastClientJournalBytes==bytes,"single durable ack");
        Instance=this; coopLives[mySlot]=new CoopLife { identity=participantId };
        clientRecoveryGate.StageJournal(journal); clientRecoveryGate.RequireJournalRecovery(); clientRecoveryProgress.AcceptJournalRestore();
        peers[manualPeer]=remotePlayers[0]=new Peer { handle=manualPeer, participantId=host, originBinding=42 };
        SendClientRecoveryHandshake(); var first=last;
        Check(first.Length==124 && ClientRecoveryHandshakeMatches(first,manualPeer),"bound handshake");
        SendClientRecoveryHandshake();
        Check(ClientRecoveryHandshakeMatches(first,manualPeer) && !ClientRecoveryHandshakeMatches(last,1),"retry keeps nonce and source");
        sessionEpoch++;
        Check(!ClientRecoveryHandshakeMatches(first,manualPeer),"old epoch invalid");
        SendClientRecoveryHandshake();
        Check(ClientRecoveryHandshakeMatches(last,manualPeer) && !ClientRecoveryHandshakeMatches(first,manualPeer),"new epoch nonce");
        r.writingClientJournal=journal; r.writingClientJournalBytes=bytes;
        r.clientRecoveryWrite=recoveryFileWriter.Enqueue(clientRecoveryPath,2,bytes);
        Check(CompleteClientRecoveryWrite(true) && acknowledged==1,"stale journal completion cannot ack");
    }

    class AIActor {} class Projectile {} class NetworkProjectile {}
    class DemonWallDeathResources {} class MineFlayerTrailResources {}
    class View { public int count; public void Dispose() { count++; } }
    class DemonWallDeathVisual:View {} class MineFlayerTrailVisual:View {}
    class Replay {
        public int retired,cleared;
        public void Retire(uint id) { retired++; }
        public void Clear() { cleared++; }
        public bool Contains(uint id) { return true; }
    }
    class DemonWallDeathReplay:Replay {} class MineFlayerTrailReplay:Replay {}
    static class DemonWallDeathWire { public static bool Finite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); } }
    void CheckStreams(K6Probe other) {
        IsClient=true; hosting=false;
        var d=demonWallDeathTransportTailState;
        var m=mineFlayerTrailTransportTailState;
        Check(d.demonWallDeathReplay!=other.demonWallDeathTransportTailState.demonWallDeathReplay &&
            m.mineFlayerTrailReplay!=other.mineFlayerTrailTransportTailState.mineFlayerTrailReplay,"per-instance replay");
        Check(EnsureDemonWallDeathScope() && d.demonWallDeathEpoch==sessionEpoch,"bind scope");
        Time.unscaledTime=4; Check(AdvanceDemonWallDeathClock(),"advance");
        Time.unscaledTime=3; Check(!AdvanceDemonWallDeathClock(),"reject old clock");
        var view=new DemonWallDeathVisual();
        var stream=new DemonWallDeathStream { View=view, Resources=new DemonWallDeathResources(), Actor=new AIActor(), Drawn=1 };
        demonWallDeathStreams[1]=stream; demonWallDeathErrors=7;
        Check(EnsureDemonWallDeathScope() && view.count==0,"preserve same epoch");
        sessionEpoch++;
        Check(EnsureDemonWallDeathScope() && stream.Closed && stream.Actor==null && stream.Resources==null &&
            stream.Drawn==0 && view.count==1 && d.demonWallDeathReplay.retired==1,"retire once at epoch change");
        Check(d.demonWallDeathClock==0 && demonWallDeathErrors==0 && demonWallDeathStreams.Count==0,"scope cleanup");
        GameManager.Instance.IsLoadingLevel=true;
        Check(!EnsureDemonWallDeathScope() && d.demonWallDeathWorld==null && d.demonWallDeathSession==Guid.Empty &&
            d.demonWallDeathFloor==0 && d.demonWallDeathEpoch==0,"unload");
        GameManager.Instance.IsLoadingLevel=false;
        var a=new MineFlayerTrailVisual(); var b=new MineFlayerTrailVisual();
        mineFlayerTrailStreams[1]=new MineFlayerTrailStream { View=a };
        mineFlayerTrailStreams[2]=new MineFlayerTrailStream { View=b };
        mineFlayerTrailStreamRemovals.Add(2); m.mineFlayerTrailStreamErrors=3;
        m.mineFlayerTrailClientResource=new MineFlayerTrailResources();
        RetireMineFlayerTrail(1);
        Check(a.count==1 && b.count==0 && m.mineFlayerTrailReplay.retired==1,"single trail retirement");
        ClearMineFlayerTrailStreams(); ClearMineFlayerTrailStreams();
        Check(a.count==1 && b.count==1 && mineFlayerTrailStreams.Count==0 && mineFlayerTrailStreamRemovals.Count==0,"clear twice");
        Check(m.mineFlayerTrailClientResource==null && m.mineFlayerTrailStreamErrors==0 &&
            m.mineFlayerTrailReplay.cleared==2 && other.mineFlayerTrailTransportTailState.mineFlayerTrailReplay.cleared==0,"resource reset/isolation");
    }

    class CallResult<T> {
        public Action<T,bool> callback;
        public int cancels;
        public static CallResult<T> Create() { return new CallResult<T>(); }
        public void Set(int token,Action<T,bool> fn) { callback=fn; }
        public void Cancel() { cancels++; }
    }
    class Callback<T> {
        public bool unregistered;
        public static Callback<T> Create(Action<T> fn) { return new Callback<T>(); }
        public void Unregister() { unregistered=true; }
    }
    struct LobbyMatchList_t { public int m_nLobbiesMatching; }
    struct LobbyDataUpdate_t { public ulong m_ulSteamIDLobby; public int m_bSuccess; }
    struct CSteamID { public ulong m_SteamID; public CSteamID(ulong n) { m_SteamID=n; } }
    struct GameID { public int AppID() { return 1; } }
    struct FriendGameInfo_t { public GameID m_gameID; public CSteamID m_steamIDLobby; }
    enum EFriendFlags { k_EFriendFlagImmediate }
    enum ELobbyComparison { k_ELobbyComparisonEqual }
    enum ELobbyDistanceFilter { k_ELobbyDistanceFilterClose,k_ELobbyDistanceFilterWorldwide }
    static class SteamUtils { public static int GetAppID() { return 1; } }
    static class SteamFriends {
        public static int GetFriendCount(EFriendFlags f) { return 0; }
        public static CSteamID GetFriendByIndex(int i, EFriendFlags f) { return new CSteamID(1); }
        public static bool GetFriendGamePlayed(CSteamID id,out FriendGameInfo_t g) { g=new FriendGameInfo_t(); return false; }
    }
    static class SteamMatchmaking {
        public static int RequestLobbyList() { return 1; }
        public static CSteamID GetLobbyByIndex(int i) { return new CSteamID((ulong)(i+1)); }
        public static bool RequestLobbyData(CSteamID id) { return true; }
        public static void AddRequestLobbyListStringFilter(string key,string value,ELobbyComparison comparison) {}
        public static void AddRequestLobbyListFilterSlotsAvailable(int n) {}
        public static void AddRequestLobbyListResultCountFilter(int n) {}
        public static void AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter filter) {}
    }
    class SteamRoomListing {
        public bool Joinable=true;
        public static int Compare(SteamRoomListing a,SteamRoomListing b) { return 0; }
    }
    class SteamDirectoryLocations { public void BeginQuery(string path) {} }
    class Lobby { public bool SteamEntryAvailable=true; }
    Lobby steamLobby=new Lobby();
    class Clock { public void BeginAttempt(float now) {} }
    Clock joinClock=new Clock();
    enum NetworkMenuView { Connecting }
    void SetNetworkMenuView(NetworkMenuView v) {}
    string steamError;
    static class Mathf { public static float Min(float x,float y) { return Math.Min(x,y); } }
    void InstallSteamBridge() {}
    string SteamAvailabilityDetail() { return ""; }
    string SteamSocketsBridgeRoot() { return ""; }
    string MenuText(string en,string zh) { return en; }
    SteamRoomListing ReadDirectoryRoom(ulong id) { return new SteamRoomListing(); }
    bool BeginSteamJoinLobby(string id) { return true; }
    void CheckDirectory(K6Probe other) {
        var d=steamDirectoryTailState;
        var data=new LobbyMatchList_t { m_nLobbiesMatching=1 };
        Time.unscaledTime=10; RequestSteamDirectory(false);
        var old=d.directoryQuery.callback;
        RequestSteamDirectory(true);
        Check(d.directoryQuery.cancels==1 && directoryBusy && d.directoryGeneration==3,"forced restart");
        old(data,false); old(data,true);
        Check(directoryBusy && directoryRevision==0 && directoryError=="" && d.directoryIncoming.Count==0,"ignore stale callbacks");
        d.directoryQuery.callback(data,false);
        Check(!directoryBusy && directoryRevision==1 && directoryRooms.Count==1 && !directoryStale,"current callback");
        Check(other.steamDirectoryTailState.directoryIncoming.Count==0 && other.steamDirectoryTailState.directoryQuery==null,"directory isolation");
        RequestSteamDirectory(true); old=d.directoryQuery.callback;
        Time.unscaledTime=d.directoryDeadline; TickSteamDirectory();
        Check(!directoryBusy && directoryStale && directoryRooms.Count==1 && d.directoryFailureCount==1,"timeout keeps last results");
        old(data,false); RequestSteamDirectory(false);
        Check(directoryRevision==1 && !directoryBusy,"late completion ignored and retry throttled");
        Time.unscaledTime=d.directoryNextClick; RequestSteamDirectory(false);
        d.directoryQuery.callback(data,false);
        Check(directoryRevision==2 && !directoryStale && d.directoryFailureCount==0,"successful retry");
        JoinDirectoryRoom("23"); Time.unscaledTime=d.directoryJoinDeadline; TickSteamDirectory();
        OnDirectoryData(new LobbyDataUpdate_t { m_ulSteamIDLobby=23,m_bSuccess=1 });
        Check(directoryJoinTarget=="" && !steamJoining,"expired join callback");
        RequestSteamDirectory(true); old=d.directoryQuery.callback;
        var hook=d.directoryDataUpdate;
        d.directoryPending.Add(7); CancelSteamDirectory(); CancelSteamDirectory(); old(data,false);
        Check(!directoryBusy && directoryRevision==2 && d.directoryPending.Count==0 && hook.unregistered
            && d.directoryDataUpdate==null && d.directoryQuery==null,"cancel and late completion");
    }

    public static int Run() {
        var a=new K6Probe();
        var b=new K6Probe();
        a.CheckLocal(b); a.CheckRelay(b); a.CheckRecovery(b); a.CheckStreams(b); a.CheckDirectory(b);
        return checks;
    }
} }
'@
) -join [char]10
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5','/warn:0'
$checks = [EtgMultiplayer.K6Probe]::Run()
"PASS K6 direct=$before->$after preP2=$liveAfter physicalP2=158 delta=$($after-$before) holders=$($plan.Count) moved=$moved references=$references checks=$checks failures=0 C#5 offline; native=false"
