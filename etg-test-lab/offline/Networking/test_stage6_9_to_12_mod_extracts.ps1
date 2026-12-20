#requires -Version 7.0
# #2471/#2472. Check the real partials, then run selected C# 5 members with memory-only endpoints.
$ErrorActionPreference = 'Stop'
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
. (Join-Path $PSScriptRoot '../Session/session_authority_projection.ps1')
. (Join-Path $PSScriptRoot '../../contracts/test_simple_packet_range.ps1') -ProjectionOnly
$authority = Get-SessionAuthorityProjection (Join-Path $src 'Session')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$offline = $options.WithPreprocessorSymbols([string[]]@('ETGM_DIFFICULTY_OFFLINE_TEST'))
function Read-Unit($name) { [IO.File]::ReadAllText((Resolve-B08Source "EtgMultiplayer$name.cs")) }
function Parse-Unit($name, $opt = $options) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Unit $name), $opt, $name)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $tree.GetRoot()
}

# Read the methods exercised below from their actual runtime owners.
$owners = @{ModSendCoalesce='SendCoalesceFlow'; ModProtocolIngress='ProtocolIngressRoutes'; ModReceivePump='DatagramReceiveFlow'; PacketValidation='PacketValidationDispatcher'; Identity='ParticipantIdentityFlow'; CheckpointTransfer='CheckpointTransferFlow'}
$unitsToCompile = 'Mod','ModSendCoalesce','ModProtocolIngress','ModSessionFloorBridge','ModEnemyLifecycle'
$units = @{}
foreach ($unit in ($unitsToCompile + @('ChallengeRoomTransport','NativeEnemyObstacles','ModNetworkHeartbeat','ModReceivePump','World','Session','Identity','PacketValidation','Floors','Combat','CheckpointTransfer'))) {
    $owner = if ($owners.ContainsKey($unit)) { $owners[$unit] } else { 'EtgMultiplayerPlugin' }
    $types = @((Parse-Unit $unit).Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' } |
        ForEach-Object Members | Where-Object { $_.Identifier.ValueText -ceq $owner })
    if (!$types.Count) { throw "Missing $owner in $unit" }
    if ($unit -cin $unitsToCompile -and $unit -cne 'Mod') {
        $modifiers = switch ($unit) { ModSendCoalesce { 'internal static' }; ModProtocolIngress { 'internal sealed' }; default { 'public partial' } }
        if ($types.Count -ne 1 -or $types[0].Modifiers.ToString() -cne $modifiers -or (Parse-Unit $unit $offline).Members.Count) {
            throw "Unexpected owner/offline guard: $unit"
        }
    }
    $units[$unit] = @($types | ForEach-Object Members)
}
$contracts = [ordered]@{
    ChallengeRoomTransport = 'SendTo'
    NativeEnemyObstacles = 'CurrentConsumableHost'
    ModSendCoalesce = 'TrySendTo RejectSendTo CompleteSendTo BroadcastPacket SubmitReadySends TryCoalesceWorldBroadcast TryCoalesceWorldSend FlushStateCoalescer CompleteCoalescedBatchItem ProcessTransportRecovery'
    ModProtocolIngress = 'HandleWorldPacket HandleStateCoalescedBatch DispatchStateCoalescedBatch TryDownProgressAndActors TryDownProjectilesAndEconomy TryDownBossEffects TryDownPlayerPresentation TryDownSceneAndRoom TryDownActionsAndCorpses TryDownEnemyAndChallenge TryDownRunAndEquipment'
    ModSessionFloorBridge = 'NativeBreachReturnSignal LoadNextLevelHook LoadNextLevelPostfix OnBeforeLoadNextLevel OnAfterLoadNextLevel CheckClientPlayerReadyForFloorLoad OnClientFloorNativeReady InitializeSeed DerivedSeed StartSession TickSession TickRecoveryBarrier TickNativeSessionExit TickNativeSessionExitTeardown ResetLocalSessionState'
    ModEnemyLifecycle = 'EnemyState EnemySample EnemyEnableHook EnemyErasePrefix OnEnemyEnabled HandleEnemySpawn MaterializeEnemySpawn HealthHaverFinalizeDeathPostfix CaptureFinalizedDeath HandleEnemyRemove AssembleHostDeath BroadcastEnemySnap SampleAndFilterEnemySnapshots BroadcastEnemySnapshotChunk ApplyEnemySpawnDefinitionPosition ApplyEnemySnapSample ApplyEnemyTerminal DrainDeathDescriptorResends DrainEnemyRemovalResends TickEnemySync TickEnemyGhosts ClearEnemies'
}
$members = @{}
foreach ($unit in $contracts.Keys) {
    foreach ($name in $contracts[$unit].Split(' ')) {
        $selected = @($units[$unit] | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($selected.Count -ne 1 -or $members.ContainsKey($name)) { throw "Missing or duplicate contract: $unit.$name" }
        $members[$name] = $selected[0]
    }
}
function Check-Order($name, [string[]]$steps) {
    # Discard comments and whitespace, not branches or call arguments.
    if (!$members[$name].Body) { throw "No method body: $name" }
    $text = ($members[$name].Body.DescendantTokens() | ForEach-Object Text) -join ''
    $at = 0
    foreach ($step in $steps) {
        $next = $text.IndexOf($step, $at, [StringComparison]::Ordinal)
        if ($next -lt 0) { throw "$name missing or out of order: $step" }
        $at = $next + $step.Length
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
Check-OwnerBody SessionFloorFollowStateCore AdoptHostSeed '{hostSeed=seed;}'
Check-OwnerBody LobbyReadinessCore EnterSession '{lobbyStage=0;lobbyAcks=0;lobbyReady=0;lobbySeconds=0;lobbyReadyPending=false;}'
Check-OwnerBody SessionAdmissionTransitionsCore BeginHostFloorLoad '{followingHostLoad=true;}'
Check-OwnerBody SessionAdmissionTransitionsCore EndHostFloorLoad '{followingHostLoad=false;}'
Check-Order SubmitReadySends 'batch.TrySendBatch','if(continueSkipped&&item.Result==SendResult.NotAttempted)','port.Send','CompleteSendTo','finally{Array.Clear'
Check-Order TryDownActionsAndCorpses 'if(type==WireProtocol.MsgBlankBossCap)','if(port.CurrentConsumableHost(from)&&data.Length==8+BlankBossCapWire.WireByteLength)','port.TryHandleBlankBossCapPacketFromHost(data,8,BlankBossCapWire.WireByteLength)'
Check-Order TryDownRunAndEquipment 'if(data.Length==SharedKeyWire.Size)','if(port.CurrentConsumableHost(from))port.TryHandleSharedKeyPacketFromHost','elseif(port.IsClient&&data.Length==DoorLockWire.StateSize)'
Check-Order DispatchStateCoalescedBatch 'TryValidatePacketShape','if(validated&&!valid)continue;','validated&&Port.CanBorrowEnvelopeInner(slice.Opcode)','Buffer.BlockCopy','if(!validated&&!Port.IsCompletePacket(sub))continue;','if(clientReceiving)port.DispatchClientWorldPacket(sub,source);elseport.HandleClientWorldPacket(sub,source);'
Check-Order StartSession 'sessionFloorFollow.AdoptHostSeed(baseSeed);','sessionAuthority.InstallEpoch(NextSessionEpoch(sessionEpoch,unchecked((uint)Environment.TickCount)));','EnsureWireSession','BeginRecoveryBarrier','TickRecoveryBarrier','ResetParticipantRun','ResetFloorDescriptors','LockOrGetFloorDifficulty','sessionAuthority.ResetHostFloorCounter();','ResetSharedKeysForNewRun();','ResetBlankBossCapForNewRun();','EnsureHostDeathHooks();','sessionAuthority.PublishSessionStart();','lobbyReadiness.EnterSession();','sessionAuthority.ResetLocalFloor();','ResetHeartStorageSession();','DerivedSeed(hostSeed,1)','InitializeForRunWithSeed(seed)'
Check-Order TickRecoveryBarrier 'RecoveryStage.Disposed','RecoveryNamespaceMatches','RecoveryStage.LoadingFloor','BeginStaging','BeginInstalling','TryPublish','RecoveryStage.CatchingUp','Evaluate'
Check-Order TickSession 'TickGenAuthorityBroadcast','TickExplicitFloor(dt);','sessionAdmission.BeginHostFloorLoad();','gm.LoadNextLevel();','finally{sessionAdmission.EndHostFloorLoad();}','InitializeSeed(sessionSeedCache)'
Check-Order TickNativeSessionExitTeardown 'gm.IsLoadingLevel','Dungeonator.Dungeon.IsGenerating','ReleaseRecoveryProtection','ResetLocalSessionState','SteamSessionTeardown'
Check-Order OnEnemyEnabled 'if(enemyReplicaAdmission.IsSpawningDummy)return;','DeferCompanionAdmission','if(IsClient)','if(firstExile)','TryGetEnemyStateByActor','EntityIdAllocator.TryAllocate(refnextEnemyId,outwireId)','st.wireId=wireId;','BindEnemyState(id,st);','BuildEnemyDefinition(id,st)'
Check-Order MaterializeEnemySpawn 'enemySpawnColliders[i].enabled=false;','st.wireId=(ushort)id;','st.history.Add(spawnPosition.x,spawnPosition.y','BindEnemyState(id,st);','ApplyEnemyTerminal(st,0L);'
Check-Order HealthHaverFinalizeDeathPostfix 'if(inst==null||!inst.hosting)return;','inst.CaptureFinalizedDeath(__instance)','inst.CaptureNpcTutorialKill(__instance)'
Check-Order CaptureFinalizedDeath 'if(health.persistsOnDeath)return;','if(erasedEntities.ContainsKey(id))return;','if(finalizedHostDeaths.ContainsKey(id))return;','CompanionAdmission.ActorIsCompanion(actor)','AssembleHostDeath','finalizedHostDeaths[id]=record;'
Check-Order HandleEnemyRemove 'ApplyEnemyTerminal(state,terminalStarted);','st.actor.transform.position=st.net;','RememberDeadEnemyGuid(id,spawnGuid);','pendingEnemySpawns.Remove(id);','BuryEnemyId(id);'
Check-Order DrainDeathDescriptorResends 'recentDeathDescriptors.RemoveAt(0);','DrainDeathStreamRedelivery(Time.unscaledTime);'
Check-Order TickEnemySync 'DrainDeathDescriptorResends','DrainEnemyRemovalResends','BroadcastEnemySnap','SelectCurrentEnemySnapInterval'
Check-Order BroadcastEnemySnap 'BroadcastWorldPacket(deathDatagram)','SampleAndFilterEnemySnapshots','BroadcastEnemySnapshotChunk','BroadcastWorldPacket(removalPacket)','removalResend.remaining=EnemyRemovalResendCount;'
Check-Order TickEnemyGhosts 'st.actor.transform.position=target;','body.CollideWithOthers=st.hittable;','body.Velocity=Vector2.zero;','body.ForceAlwaysUpdate=false;','if(collisionChanged||bodyStale)','body.Reinitialize()'
Check-Order ClearEnemies 'ClearEnemyStates','finalizedHostDeaths.Clear()','nextEnemyId=0;','ClearDeathDescriptorResends'

# Verify the reflection contract independently of file placement. Use the real byte[] guard,
# coalesce/snapshot arms and unknown-type default in the memory projection.
$index = New-PacketDomainIndex
$entries = Get-PacketEntryMembers $index
$whole = $entries.Whole.Node
$range = $entries.Slice.Node
if ($whole.Modifiers.ToString() -cne 'private static' -or $whole.ReturnType.ToString() -cne 'bool' -or
    $whole.ParameterList.ToString() -cne '(byte[] data)' -or $range.Modifiers.ToString() -cne 'private static' -or
    $range.ParameterList.ToString() -cne '(byte[] data, int offset, int length)') { throw 'Packet overloads' }
$packetCodes = 0x10,0x2C,0x7F
# Bind real constants from the candidate rather than copying opcode tables into this test.
function Bound-Policy($node) {
    $gm = [Microsoft.CodeAnalysis.Compilation].GetMethod('GetSemanticModel',[type[]]@([Microsoft.CodeAnalysis.SyntaxTree],[bool]))
    $model = $gm.Invoke($index.Compilation,[object[]]@($node.GetLocation().SourceTree,$false))
    $text = $node.ToString()
    foreach ($expr in @($node.Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and $_.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax])
    } | Sort-Object SpanStart -Descending)) {
        $v=[Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetConstantValue($model,$expr,[Threading.CancellationToken]::None)
        if ($v.HasValue -and $v.Value -is [byte]) { $off=$expr.SpanStart-$node.SpanStart;$text=$text.Remove($off,$expr.Span.Length).Insert($off,[string][int]$v.Value) }
    }
    $text
}
$routes = (Parse-Unit ModProtocolIngress).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'ProtocolIngressRoutes' }
$port = $units.NativeEnemyObstacles | Where-Object { $_.Identifier.ValueText -ceq 'ProtocolIngressPort' }
$aliases = $routes.Parent.Usings | Where-Object { [string]$_.Alias.Name -cin 'Port','WorldKeys','PlayerKeys','SessionKeys' } | ForEach-Object ToString
function Project($unit, $spec) {
    $names = $spec.Split(' ')
    $seen = @()
    foreach ($m in $units[$unit]) {
        $name = if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $m.Declaration.Variables[0].Identifier.ValueText
        } else { $m.Identifier.ValueText }
        if ($name -cin $names) { $seen += $name; $m.ToString() }
    }
    foreach ($name in $names) { if ($name -cnotin $seen) { throw "Missing $unit.$name" } }
}

# Project the real state actually exercised by the two native-load fixtures.
function ProjectCore($unit,$names) {
    $members = (Parse-Unit $unit).Members.Members.Members
    "private sealed class $unit {"
    foreach ($name in $names) {
        $node = @($members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($node.Count -ne 1) { throw "Missing $unit.$name" }; $node[0].ToString()
    }
    '}'
}

# Compile the five actual files under the offline define, not a copy of the epoch algorithm.
# Other runtime members are selected from the normal syntax trees above.
$code = @(
    'using System; using System.Collections.Generic; using System.Net; using System.Runtime.InteropServices; using System.Text;'
    foreach ($unit in $unitsToCompile) { Read-Unit $unit }
    foreach ($unit in 'ProjectileWire','Transport','TransportPolicy','StateCoalesce','IngressState','SampleHistory','MovingHazardWire','EnemyGunPoseWire','EnemySnapWire','EntityIds','SessionAdmissionTransitionsCore','EnemyReplicaAdmissionRuntimeCore') {
        (Parse-Unit $unit).Members | ForEach-Object ToString
    }
    $authority.Core
    'namespace EtgMultiplayer {'
    'using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer; using Time = EtgMultiplayer.EtgMultiplayerPlugin.Time;'
    (Parse-Unit Protocol).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'WireProtocol' } | ForEach-Object ToString
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.SteamReliability').Source
    'internal static class SteamTransportPolicy {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.SteamTransportPolicy.ReliableMode').Source
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.SteamTransportPolicy -Kind Method -Name ReliabilityFor).Source
    '}'
    'internal static class SendCoalesceFlow {'
    foreach ($decl in $units.ModSendCoalesce) { if ($decl.Identifier.ValueText -cnotin 'BroadcastPacket','TryCoalesceWorldBroadcast') { $decl.ToString() } }
    '} internal sealed class DatagramReceiveFlow {'
    Project ModReceivePump 'InnerTypeOf'
    '}'
    '} namespace EtgMultiplayer {'
    'using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer; using Time = EtgMultiplayer.EtgMultiplayerPlugin.Time;'
    $aliases
    'internal sealed class ProtocolIngressRoutes {'
    Project ModProtocolIngress 'ingressState UnpackScratch HandleWorldPacket HandleStateCoalescedBatch DispatchStateCoalescedBatch'
    # Keep family probes at the same boundary as the original isolated routing-order check.
    foreach ($fn in $routes.Members | Where-Object { $_.Identifier.ValueText -clike 'TryDown*' }) {
        $argsList=@($fn.ParameterList.Parameters | Select-Object -Skip 1 | ForEach-Object { $_.Identifier.ValueText })
        $fn.ToString().Replace($fn.Body.ToString(), ('{ return port.Probe('+($argsList -join ',')+'); }'))
    }
    '}'
    'public partial class EtgMultiplayerPlugin : SendCoalesceFlow.IPort {'
    foreach ($m in $units.ChallengeRoomTransport) {
        if ([string]$m.ExplicitInterfaceSpecifier.Name -ceq 'SendCoalesceFlow.IPort') {
            if ($m.Identifier.ValueText -cin 'RetireTransportPeer','RecoverClient','HoldOrDropHostSeat') {
                # Recovery callbacks are not expected in this in-memory transport scenario.
                $m.ToString().Replace($m.Body.ToString(), '{ throw new NotSupportedException(); }')
            } else { $m.ToString() }
        }
    }
    'internal struct ProtocolIngressPort {'
    foreach ($m in $port.Members) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) {
            $family=$m.Identifier.ValueText -creplace 'Port$',''
            $fn=$routes.Members | Where-Object { $_.Identifier.ValueText -ceq ('TryDown'+$family) }
            $pars=@($fn.ParameterList.Parameters | Select-Object -Skip 1)
            ('internal struct '+$m.Identifier.ValueText+' {')
            $m.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] -or 'owner' -cin $_.Declaration.Variables.Identifier.ValueText } | ForEach-Object ToString
            ('internal bool Probe('+(@($pars|ForEach-Object ToString) -join ',')+') { return owner.TryDown'+$family+'('+(@($pars|ForEach-Object {$_.Identifier.ValueText}) -join ',')+'); } }')
        } else { $m.ToString() }
    }
    '}'
    'internal static class ReceiveOpcode {'
    ($units.ChallengeRoomTransport | Where-Object { $_.Identifier.ValueText -ceq 'ReceiveOpcode' }).Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -cin 'MsgWorldEnvelope','WorldEnvelopeSize' } | ForEach-Object ToString
    '}'
    Project ModNetworkHeartbeat 'PeerSendable'
    Bound-Policy ((Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind Method -Name CanBorrowEnvelopeInner).Node)
    Project World 'WrapWorldPacket WrapWithScope IsWorldSessionEnvelopeReady CurrentWorldFloor'
    $authority.Members
    ProjectCore SessionFloorFollowStateCore @('localSessionLeftNatively','LeftNatively','SilenceNativeLeave')
    ProjectCore FloorArrivalHandoffCore @('nativeFloorLoadDepth','NativeLoadDepth','EnterNativeLoad')
    Project Session 'sessionAdmission followingHostLoad PeerTimeout'

    Project Mod 'PluginVersion Magic MsgHeartbeat MsgSlotAssign MsgLeaveSession MsgEnemySnap MsgFloorSync MsgSessionStart PacketSize BuildPacket WritePacketHeader MaxPeers Instance packetsOut sessionFloorFollow localSessionLeftNatively nativeSessionExitTeardownPending NativeLeaveSendCount EnemySnapFlagGunHidden EnemySnapFlagHandHidden EnemySnapFlagGone EnemySnapFlagInactive EnemySnapFlagEngaged'
    Project ChallengeRoomTransport 'InnerTypeOf'
    Project World 'MsgWorldEnvelope WorldEnvelopeSize envelopeRejects'
    Project Identity 'MsgHello ProtocolRevision'
    Project CheckpointTransfer 'MsgCheckpoint'
    Project Combat 'MsgRunStats'
    Project Floors 'MsgFloorDescriptor'
    Project ChallengeRoomTransport 'sendFlow sendAttempts sendWouldBlock sendDropped sendNotAttempted sendErrors sendNotConnected sendInvalidPackets sendUnknownOpcodes packetsOutDroppedNoTransport sendBulkPaused stateCoalescer SendTo TrySendTo RejectSendTo CompleteSendTo SubmitReadySends TryCoalesceWorldSend FlushStateCoalescer EnsureCoalesceDelegates SendCoalescedSliceTo CompleteCoalescedBatchItem CompleteCoalescedSliceSend'
    Project NativeEnemyObstacles 'hwpChunkEntered runStatsDispatchReached ingressRoutes coalescedUnpackScratch CurrentConsumableHost HandleWorldPacket HandleStateCoalescedBatch DispatchStateCoalescedBatch'
    Project ModSessionFloorBridge 'SeedFloorStride DerivedSeed NativeBreachReturnSignal LoadNextLevelHook LoadNextLevelPostfix InitializeSeed OnBeforeLoadNextLevel TickNativeSessionExit'
    Project ModEnemyLifecycle 'EnemyState EnemySample EnemyIdleRefreshInterval enemySnapBatchSeq enemyReplicaAdmission enemySnapshotBuffers snapChunksSent ResolveHostClipIndex SampleAndFilterEnemySnapshots PackEnemySnapshotChunkCount BroadcastEnemySnapshotChunk NextEnemySnapSeq IsEnemySampleNewer ApplyEnemySpawnDefinitionPosition ApplyEnemySnapSample ApplyEnemyTerminal ReplicaBodyResyncEpsilon PendingDeathResend pendingEnemyRemovals recentEnemyRemovals enemyRemovalResendsSent RecentEnemyRemovalSeconds EnemyRemovalResendInterval EnemyRemovalResendCount DrainEnemyRemovalResends ReplayRecentDeathDescriptors deathDescriptorRecoveryReplays'
@'
    static int checks;
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    internal static class Time { public static float unscaledTime; }
    internal class Peer {
        public PeerHandle handle;
        public bool transportRecoveryPending;
        public int assignedSlot = 1;
        public float lastTxAt, lastRx; public uint untoleratedDrops;
        public uint datagramsSentTo;
    }
    readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
    readonly PeerHandle first = new PeerHandle { id=1 }, second = new PeerHandle { id=2 };
    readonly List<string> trace = new List<string>();
    ITransport activeTransport;
    bool IsClient, HasManualPeer, TransportReady = true, profileEnabled;
    long nativeLeaveSendsBlocked;
    uint currentEnvelopeBinding=7;
    Guid wireSessionId = Guid.NewGuid();
    PeerHandle manualPeer;
    uint LocalOriginBinding() { return 7; }
    void LogBoth(string s) {}
    void NotePeerTrace(Peer p, byte t, byte c, bool tx) { trace.Add("tx"+p.handle.id); }
    void ProfileSend(int n) { trace.Add("n"+n); }
    void StampSessionOffer(byte[] packet) { throw new InvalidOperationException(); }
    sealed class MemoryTransport : ITransport, IPeerCongestionProbe, IReadySendBatch {
        public TransportState State { get { return TransportState.Connected; } }
        public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }
        public void Dispose() {}
        public void Close(PeerHandle h, DisconnectReason reason) { throw new NotSupportedException(); }
        public ReceiveResult Receive(out ReceivedPacket p) { throw new NotSupportedException(); }
        public bool IsPeerCongested(PeerHandle h) { return h.id==1; }
        public TransportSendPolicy last;
        public int singles, batches;
        public byte[] copy;
        public SendResult single=SendResult.Sent, a=SendResult.Sent, b=SendResult.Sent;
        public SendResult TrySend(PeerHandle h, TransportSendPolicy p, byte[] data, int off, int n) {
            last=p; singles++;
            copy=new byte[n]; Buffer.BlockCopy(data,off,copy,0,n);
            return single;
        }
        public void TrySendBatch(SteamSocketSend[] items, int n) {
            Check(n==2 && items[0].Peer.id==1 && items[1].Peer.id==2, "batch order");
            batches++; items[0].Result=a; items[1].Result=b;
        }
    }
    readonly MemoryTransport transport = new MemoryTransport();
    EtgMultiplayerPlugin() {
        SeedSessionAuthority(epoch:23);
        activeTransport=transport;
        manualPeer=first;
        peers[first]=new Peer { handle=first };
        peers[second]=new Peer { handle=second };
    }
    void Sending() {
        byte[] heartbeat=BuildPacket(MsgHeartbeat,0,Vector3.zero);
        byte[] bulk=BuildPacket(MsgCheckpoint,0,Vector3.zero);
        Check(SendTo(bulk,first)==SendResult.WouldBlock && transport.singles==0 && sendBulkPaused==1, "per-peer bulk backpressure");
        Check(SendTo(bulk,second)==SendResult.Sent && transport.last.Channel==ChannelId.Bulk && transport.last.Delivery==DeliveryKind.Reliable, "other peer");
        Check(SendTo(heartbeat,first)==SendResult.Sent && transport.last.Channel==ChannelId.Control &&
            transport.last.Delivery==DeliveryKind.UnreliableNoDelay && !TryCoalesceWorldSend(heartbeat,first), "control bypass");
        peers[first].transportRecoveryPending=true;
        Check(SendTo(heartbeat,first)==SendResult.NotConnected && transport.singles==2, "recovery blocks submission");
        peers[first].transportRecoveryPending=false;
        var batch = new SteamSocketSend[2];
        for (int i=0;i<2;i++) batch[i]=new SteamSocketSend {Peer=i==0?first:second,Buffer=heartbeat,Count=heartbeat.Length,Policy=transport.last};
        transport.a=SendResult.BufferConsumed; transport.b=SendResult.NotAttempted;
        trace.Clear();
        SubmitReadySends(transport,batch,2,true);
        Check(transport.singles==3 && sendNotAttempted==1 && packetsOut==4 && string.Join(",",trace)=="tx1,n24,tx2,n24", "retry skipped only; callback order");
        Check(batch[0].Buffer==null && batch[1].Buffer==null, "release batch references");
    }

    // Exercise the actual dispatcher and coalesced-slice loop. Stand in only for leaf routes.
    const byte MsgGoopChunk=0x4e;
    void EnsureWireSession() { if (wireSessionId==Guid.Empty) throw new InvalidOperationException("unexpected identity creation"); }
    readonly System.Diagnostics.Stopwatch profileClock=new System.Diagnostics.Stopwatch();
    bool RemoteIdentityAdmitted(int slot,uint binding,Peer p) { return slot==0 && binding==7 && p==peers[first]; }
    void ProfileCoalescedChild(byte t,long ticks) {}
    bool expectInvalidBatch, invalidBatchObserved;
    void ProfileInvalidPacket(byte t) { Check(expectInvalidBatch && t==StateFrameCoalesceWire.Message,"unexpected invalid batch"); invalidBatchObserved=true; }
    void AcceptFloorDescriptor(byte[] data) { trace.Add("floor"); }
    bool TryDownProgressAndActors(byte t,byte[] b,PeerHandle h) { trace.Add("1"); return t==MsgEnemySnap; }
    bool TryDownProjectilesAndEconomy(byte t,byte[] b,PeerHandle h) { trace.Add("2"); return false; }
    bool TryDownBossEffects(byte t,byte[] b) { trace.Add("3"); return false; }
    bool TryDownPlayerPresentation(byte t,byte[] b) { trace.Add("4"); return false; }
    bool TryDownSceneAndRoom(byte t,byte[] b,PeerHandle h) { trace.Add("5"); return false; }
    bool TryDownActionsAndCorpses(byte t,byte[] b,PeerHandle h) { trace.Add("6"); return false; }
    bool TryDownEnemyAndChallenge(byte t,byte[] b) { trace.Add("7"); return false; }
    bool TryDownRunAndEquipment(byte t,byte[] b,PeerHandle h) { trace.Add("8"); return false; }
    bool captureSlices;
    byte[] previousSlice, lastSlice;
    int delivered;
    static long borrowBytes;

    void DispatchClientWorldPacket(byte[] b,PeerHandle h) {
        if (!captureSlices) { trace.Add("down"+h.id+":"+BitConverter.ToUInt32(b,8)); return; }
        previousSlice=lastSlice; lastSlice=b; delivered++;
    }
    void CheckIngress(byte[] inner, int size) {
        var stateField=typeof(ProtocolIngressRoutes).GetField("ingressState",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        var ingressState=(EtgMultiplayerIngressState)stateField.GetValue(ingressRoutes);
        var slices=coalescedUnpackScratch;
        Check(ReferenceEquals(slices,ingressState.UnpackScratch) && slices.Length==64 &&
            ingressState.RealtimeBuffers.Length==1155, "shared unpack workspace and length slots");
        captureSlices=true;
        HandleStateCoalescedBatch(inner,first,true);
        byte[] cached=ingressState.RealtimeBuffers[size];
        Check(delivered==2 && cached!=null && previousSlice==cached && lastSlice==cached, "borrow same length");

        byte[] changed=(byte[])inner.Clone();
        int a=slices[0].Offset, b=slices[1].Offset;
        var record=new MovingHazardWire.Record { Id=1, Kind=MovingHazardWire.KindPathingTrap };
        byte[] h1=MovingHazardWire.Encode(2,WireProtocol.Revision,new[]{record}), h2=MovingHazardWire.Encode(3,WireProtocol.Revision,new[]{record});
        byte[] owned=new byte[8+4+h1.Length+h2.Length];
        StateFrameCoalesceWire.WriteHeader(owned,0,2);
        int at=8; foreach(byte[] h in new[]{h1,h2}) { owned[at]=(byte)h.Length; owned[at+1]=(byte)(h.Length>>8); Buffer.BlockCopy(h,0,owned,at+2,h.Length); at+=2+h.Length; }
        Check(IsCompletePacket(h1) && !CanBorrowEnvelopeInner(h1[4]) && CanBorrowEnvelopeInner(MsgEnemySnap), "production owned/borrow policies");
        HandleStateCoalescedBatch(owned,first,true);
        Check(delivered==4 && previousSlice!=lastSlice && previousSlice!=cached && lastSlice!=cached &&
            previousSlice[8]==2 && lastSlice[8]==3 && cached[8]==1 &&
            ingressState.RealtimeBuffers[size]==cached && ingressState.RealtimeBuffers[h1.Length]==null, "owned slices are isolated from each other and cache");

        changed[a+7]=0;     // Malformed known shape; the valid sibling must still be delivered.
        HandleStateCoalescedBatch(changed,first,true);
        Check(delivered==5 && lastSlice==cached && cached[7]==WireProtocol.Revision && cached[8]==1, "invalid known child not delivered");
        changed[b+4]=0x30;  // Permitted batch child outside the projected validation arms: reject on fallback.
        HandleStateCoalescedBatch(changed,first,true);
        Check(delivered==5 && cached[8]==1 && slices[1].Opcode==0x30, "unhandled child rejected before delivery");
        changed[a+7]=WireProtocol.Revision;
        changed[b+4]=0x00;  // Unknown to the protocol: do not deliver even the valid first child.
        expectInvalidBatch=true; invalidBatchObserved=false;
        HandleStateCoalescedBatch(changed,first,true);
        expectInvalidBatch=false;
        Check(invalidBatchObserved && delivered==5 && cached[8]==1, "unknown opcode rejects batch before delivery");

        // Measure only hot unpack + dispatch with a no-allocation leaf, not tracing or owned copies.
        for (int i=0;i<20000;i++) HandleStateCoalescedBatch(inner,first,true);
        delivered=0;
        long start=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<100000;i++) HandleStateCoalescedBatch(inner,first,true);
        borrowBytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(delivered==200000 && lastSlice==cached && previousSlice==cached && ingressState.RealtimeBuffers[size]==cached, "all hot slices delivered");
        Check(borrowBytes==0, "hot borrow allocated "+borrowBytes+" bytes");
        captureSlices=false;
    }
    void HandleClientWorldPacket(byte[] b,PeerHandle h) { trace.Add("up"+h.id+":"+BitConverter.ToUInt32(b,8)); }
    void Routing(byte[] snap) {
        Time.unscaledTime=4;
        transport.single=SendResult.WouldBlock;
        Check(SendTo(snap,first)==SendResult.WouldBlock && sendWouldBlock==1 && enemyReplicaAdmission.StateBackpressureAt==4, "state pressure clock");
        transport.single=SendResult.Sent;
        SeedSessionAuthority(hostFloor:5);
        Check(TryCoalesceWorldSend(snap,first) && TryCoalesceWorldSend(snap,first), "coalesce two snapshots");
        FlushStateCoalescer();
        byte[] packet=transport.copy;
        Check(packet.Length==36+8+2*(snap.Length+2) && BitConverter.ToUInt16(packet,WireProtocol.OffsetFloor)==5 &&
            BitConverter.ToUInt32(packet,WireProtocol.OffsetSessionEpoch)==23 && BitConverter.ToUInt32(packet,WireProtocol.OffsetOriginBinding)==7, "envelope");
        Check(stateCoalescer.CoalescedDatagramsSent==1 && transport.last.Channel==ChannelId.State &&
            transport.last.Delivery==DeliveryKind.UnreliableNoDelay, "coalesced delivery policy");
        byte[] inner=new byte[packet.Length-WorldEnvelopeSize];
        Buffer.BlockCopy(packet,WorldEnvelopeSize,inner,0,inner.Length);
        Check(IsCompletePacket(inner) && IsCompletePacket(snap), "real validator arms");
        Check(!IsCompletePacket(null) && !IsCompletePacket(new byte[0]), "whole-array guard");
        bool valid;
        foreach (byte[] sample in new[] { inner, snap }) {
            byte[] padded = new byte[sample.Length + 19];
            Buffer.BlockCopy(sample, 0, padded, 17, sample.Length);
            Check(IsCompletePacket(padded, 17, sample.Length), "real slice overload");
            CheckDomains(sample, padded, 17, true, true);
            byte[] header = new byte[8];
            Buffer.BlockCopy(sample, 0, header, 0, header.Length);
            Check(!IsCompletePacket(header) && !IsCompletePacket(padded, 17, header.Length)
                && TryValidatePacketShape(padded, 17, header.Length, header[4], out valid) && !valid,
                "known, malformed packet must be handled and rejected");
            CheckDomains(header, padded, 17, false, true);
        }
        byte[] unknown = (byte[])snap.Clone();
        unknown[4] = 0;
        Check(!IsCompletePacket(unknown) && !IsCompletePacket(unknown, 0, unknown.Length)
            && !TryValidatePacketShape(unknown, 0, unknown.Length, 0, out valid) && !valid
            && !ProjectedDomains(unknown, 0, unknown.Length, 0, PacketEntry.Whole, out valid) && !valid,
            "well-formed header, unknown opcode");
        trace.Clear(); HandleWorldPacket(inner,first); HandleStateCoalescedBatch(inner,second,false);
        Check(string.Join(",",trace)=="down1:1,down1:1,up2:1,up2:1", "split to correct side and source");
        CheckIngress(inner,snap.Length);
        trace.Clear(); HandleWorldPacket(snap,first);
        Check(string.Join("",trace)=="1", "first route consumes");
        trace.Clear(); HandleWorldPacket(BuildPacket(MsgSessionStart,0,Vector3.zero),first);
        HandleWorldPacket(BuildPacket(MsgFloorSync,0,Vector3.zero),first);
        Check(trace.Count==0, "legacy floor paths ignored");
        HandleWorldPacket(BuildPacket(MsgFloorDescriptor,0,Vector3.zero),first);
        Check(string.Join("",trace)=="floor", "floor descriptor priority");
        trace.Clear(); HandleWorldPacket(BuildPacket(MsgHeartbeat,0,Vector3.zero),first);
        Check(string.Join("",trace)=="12345678", "full downlink order");
        IsClient=true; SeedSessionAuthority(started:true); remotePlayers[0]=peers[first];
        Check(CurrentConsumableHost(first) && !CurrentConsumableHost(second), "bound host only");
        currentEnvelopeBinding=0; Check(!CurrentConsumableHost(first),"binding required");
        SeedSessionAuthority(floor:6);
        transport.a=SendResult.Dropped; transport.b=SendResult.BufferConsumed;
        TryCoalesceWorldSend(snap,first); TryCoalesceWorldSend(snap,second);
        trace.Clear(); FlushStateCoalescer();
        Check(transport.batches==1 && sendDropped==1 && stateCoalescer.SdkDrops==1 && stateCoalescer.LastFrameDroppedCount==1 &&
            peers[first].datagramsSentTo==1 && peers[second].datagramsSentTo==1 && packetsOut==2 && sendAttempts==4, "one failed completion, one consumed");
        Check(string.Join(",",trace)=="tx2,n"+(WorldEnvelopeSize+snap.Length), "only success advances traffic");
        TryCoalesceWorldSend(snap,first); sessionFloorFollow.SilenceNativeLeave(); FlushStateCoalescer();
        Check(stateCoalescer.PendingSubPacketsFor(first)==0 && sendAttempts==4,"leave clears without submission");
    }

    class GameManager {
        public static readonly GameManager Instance=new GameManager();
        public static bool IsReturningToBreach, IsReturningToFoyerWithPlayer, HasInstance=true;
        public int seed;
        public void InitializeForRunWithSeed(int s) { seed=s; }
    }
    class FloorDescriptor { public int seed; }
    bool coordinatedRestart, hostFloorLoading, checkpoint;
    readonly FloorArrivalHandoffCore floorArrival=new FloorArrivalHandoffCore();
    int nativeFloorLoadDepth { get { return floorArrival.NativeLoadDepth; } }
    FloorDescriptor clientLoadingFloor;
    bool FlushRecoveryWrites(bool force,bool synchronous) { trace.Add("flush"); return true; }
    void OpenGenerationDiag() {}
    FloorDescriptor DescribeNativeDestination(object level,bool next) { return new FloorDescriptor(); }
    bool TryBeginHostCheckpoint(FloorDescriptor dest,bool next,object arg) { trace.Add("checkpoint"); return checkpoint; }
    void BeginHostFloor(FloorDescriptor dest) { trace.Add("begin"); }
    void OnAfterLoadNextLevel() { trace.Add("after"); }
    void Session() {
        Check(NextSessionEpoch(0,0)==1 && NextSessionEpoch(500,100)==501 && NextSessionEpoch(500,500)==501,"restored epoch");
        Check(NextSessionEpoch(uint.MaxValue,0)==1 && NextSessionEpoch(0xfffffff0,7)==7 && NextSessionEpoch(1,0x80000001)==2,"epoch wrap and half range");
        Check(DerivedSeed(11,2)==15849 && DerivedSeed(int.MaxValue,1)==7918, "seed stride and sign");
        Instance=this; SeedSessionAuthority(host:true, started:true);
        bool state=false;
        GameManager.IsReturningToFoyerWithPlayer=true;
        Check(LoadNextLevelHook(ref state) && !state && string.Join("",trace)=="flush","native return passes through");
        GameManager.IsReturningToFoyerWithPlayer=false;
        trace.Clear(); checkpoint=true;
        Check(!LoadNextLevelHook(ref state) && !state && nativeFloorLoadDepth==0, "checkpoint takes ownership");
        checkpoint=false; trace.Clear();
        Check(LoadNextLevelHook(ref state) && state && nativeFloorLoadDepth==1,"host begins once");
        LoadNextLevelPostfix(state);
        Check(string.Join(",",trace)=="checkpoint,begin,after","host native phase order");
        SeedSessionAuthority(host:false); IsClient=true; state=false;
        Check(!LoadNextLevelHook(ref state),"client waits for host");
        sessionAdmission.BeginHostFloorLoad(); coordinatedRestart=true; clientLoadingFloor=new FloorDescriptor { seed=317 };
        Check(LoadNextLevelHook(ref state) && GameManager.Instance.seed==317, "follow authoritative seed");
        GameManager.IsReturningToBreach=true; HasManualPeer=true;
        TickNativeSessionExit(); TickNativeSessionExit();
        Check(transport.singles==3 && transport.copy[4]==MsgLeaveSession && nativeSessionExitTeardownPending &&
            localSessionLeftNatively && transport.last.Delivery==DeliveryKind.ReliableNoNagle, "leave sent before muting, once");
        Check(SendTo(transport.copy,first)==SendResult.NotConnected && nativeLeaveSendsBlocked==1 && transport.singles==3,"mute after leave");
        GameManager.IsReturningToBreach=false; Instance=null;
    }

    // Unity substitutes: the sampling, packing, sequence, terminal and resend methods above are production.
    struct Vector3 {
        public float x,y,z; public static Vector3 zero;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
    }
    struct Vector2 { public float x; public static Vector2 zero; }
    static class Mathf { public static float Round(float x) { return (float)Math.Round(x); }
        public static float Clamp(float n,float min,float max) { return Math.Min(max,Math.Max(min,n)); } }
    class GameObject { public bool activeInHierarchy=true; public T GetComponent<T>() { return default(T); } }
    class Transform { public Vector3 position; }
    class Renderer { public bool enabled=true; }
    class tk2dBaseSprite { public bool FlipX; public Renderer renderer=new Renderer(); public GameObject gameObject=new GameObject(); public int spriteId; public float HeightOffGround; }
    class tk2dSpriteAnimationClip {}
    class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
    class tk2dSpriteAnimator { public GameObject gameObject; public tk2dSpriteAnimationClip CurrentClip; public tk2dSpriteAnimation Library; public int CurrentFrame; public float ClipFps; }
    class AIBeamShooter {}
    class NetworkEnemyReplica { public bool engaged; }
    class SpeculativeRigidbody { public bool CollideWithOthers=true, CollideWithTileMap=true, enabled=true; public Vector2 Velocity=new Vector2 {x=2}; }
    class AIActor {
        public GameObject gameObject=new GameObject(), ShadowObject;
        public Transform transform=new Transform();
        public tk2dBaseSprite sprite=new tk2dBaseSprite();
        public bool IsGone, HasBeenEngaged=true;
        public float LocalTimeScale=1f;
        public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
        public T GetComponent<T>() { return default(T); }
        public T GetComponentInChildren<T>() { return default(T); }
    }
    float terminalToCollisionOffMs, terminalToCollisionOffMaxMs;
    void HideTerminalMuleShadow(EnemyState st) {}
    float SampleArrivalTime() { return Time.unscaledTime; }
    EnemyGunPose SampleAuthorityWeaponRenderBits(EnemyState st,AIActor actor,out bool gun,out bool hand) {
        gun=hand=true; return new EnemyGunPose();
    }
    bool SampleEnemyBeamHoldActive(EnemyState st) { return false; }
    byte[] captured;
    bool accepted;
    bool BroadcastWorldPacket(byte[] p) { captured=p; return accepted; }
    byte[] Sampling() {
        int next=0; ushort id;
        Check(EntityIdAllocator.TryAllocate(ref next,out id) && id==0,"zero is a live id");
        next=65535;
        Check(EntityIdAllocator.TryAllocate(ref next,out id) && id==65535 && next==65536,"last id");
        ushort unused;
        Check(!EntityIdAllocator.TryAllocate(ref next,out unused) && next==65536,"no id reuse");
        var state=new EnemyState { actor=new AIActor(), replica=new NetworkEnemyReplica(), wireId=id };
        var alive=new List<KeyValuePair<int,EnemyState>> { new KeyValuePair<int,EnemyState>(id,state) };
        var changed=new List<KeyValuePair<int,EnemyState>>();
        state.actor.transform.position=new Vector3(1.25f,-3.75f,2f);
        Time.unscaledTime=1; SampleAndFilterEnemySnapshots(alive,changed);
        Check(changed.Count==1 && state.hostSnapQuantX==20 && state.hostSnapQuantY==-60 && state.hostSnapFlags==134, "sixteenths and body flags");
        changed.Clear(); SampleAndFilterEnemySnapshots(alive,changed);
        Check(changed.Count==1 && !state.hostSnapMoved, "last movement settles");
        changed.Clear(); SampleAndFilterEnemySnapshots(alive,changed);
        Check(changed.Count==0, "suppress unchanged pose");
        Time.unscaledTime+=.41f; SampleAndFilterEnemySnapshots(alive,changed);
        Check(changed.Count==1, "idle refresh");
        enemySnapBatchSeq=uint.MaxValue;
        BroadcastEnemySnapshotChunk(changed,0,1);
        Check(captured.Length==22 && captured[7]==255 && BitConverter.ToUInt16(captured,12)==id && BitConverter.ToInt16(captured,14)==20 &&
            BitConverter.ToInt16(captured,16)==-60 && state.sampleSeq==1 && BitConverter.ToUInt32(captured,8)==1, "snapshot layout and wrap");
        while (alive.Count<116) alive.Add(alive[0]);
        Check(PackEnemySnapshotChunkCount(alive,0)==115 && PackEnemySnapshotChunkCount(alive,115)==1,"1164-byte inner budget");
        ApplyEnemySpawnDefinitionPosition(state,new Vector3(2,3,4),8);
        var sample=new EnemySample { seq=7, x=8, y=9, hittable=true, engaged=true };
        Check(ApplyEnemySnapSample(state,sample,2) && state.net.z==4 && state.positionSeq==8,"newer spawn coordinates win");
        sample.seq=9;
        Check(ApplyEnemySnapSample(state,sample,3) && state.prev.z==4 && state.net.x==8 && state.net.y==9 && state.net.z==9,"pose advances x,y,y");
        Check(!ApplyEnemySnapSample(state,sample,4) && state.lastPacket==3 && state.history.Count==2, "dedupe sample");
        ApplyEnemyTerminal(state,0); ApplyEnemyTerminal(state,0);
        var body=state.actor.specRigidbody;
        Check(!body.enabled && !body.CollideWithOthers && !body.CollideWithTileMap && body.Velocity.x==0 && ReplicaBodyResyncEpsilon==1f/32f, "terminal physics");
        sample.seq++;
        Check(ApplyEnemySnapSample(state,sample,5) && !state.hittable && !state.replica.engaged && state.gone,"late sample does not revive");
        return captured;
    }
    void Resends() {
        Time.unscaledTime=20;
        byte[] token=new byte[0]; // opaque queue item, never transmitted
        pendingEnemyRemovals.Add(new PendingDeathResend { packet=token, at=20, remaining=EnemyRemovalResendCount });
        DrainEnemyRemovalResends();
        Check(ReferenceEquals(captured,token) && pendingEnemyRemovals[0].remaining==6 && pendingEnemyRemovals[0].at==20.5f,"failed send retains budget");
        accepted=true; DrainEnemyRemovalResends();
        Check(enemyRemovalResendsSent==0,"retry waits");
        for(int i=0;i<6;i++) { Time.unscaledTime+=.5f; DrainEnemyRemovalResends(); }
        Time.unscaledTime+=.5f; DrainEnemyRemovalResends();
        Check(enemyRemovalResendsSent==6 && pendingEnemyRemovals.Count==0,"bounded resend");
        recentEnemyRemovals.Add(new PendingDeathResend { packet=token,at=Time.unscaledTime });
        ReplayRecentDeathDescriptors(); DrainEnemyRemovalResends();
        Check(enemyRemovalResendsSent==7 && deathDescriptorRecoveryReplays==1,"one recovery replay");
        Time.unscaledTime+=11; DrainEnemyRemovalResends();
        Check(recentEnemyRemovals.Count==0 && pendingEnemyRemovals.Count==0, "expiry");
    }
    public static string Verify() {
        Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410 && PluginVersion=="0.410.0","compatibility");
        new EtgMultiplayerPlugin().Sending();
        byte[] snap=new EtgMultiplayerPlugin().Sampling();
        new EtgMultiplayerPlugin().Routing(snap);
        new EtgMultiplayerPlugin().Session();
        new EtgMultiplayerPlugin().Resends();
        return "STAGE6_9_TO_12 PASS checks="+checks+" failures=0 wire=255/410/0.410.0 C#5 offline; native=false; warmBatches=20000 hotBatches=100000 deliveries=200000 borrowBytes="+borrowBytes;
    }
} }
'@
) -join [Environment]::NewLine
# Join the current packet dispatcher's independently owned types to the Stage 6 harness.
# Both projections intentionally share the same plugin and the same wire definitions.
$packetSource = Complete-B08StageUnit 'namespace EtgMultiplayer { class Stage6Fixture {} }' Stage6Fixture $packetCodes @()
$stageRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code).GetRoot()
$stageTypes = @($stageRoot.Members.Members | Where-Object Identifier)
$stageFields = @($stageTypes | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } |
    ForEach-Object Members | ForEach-Object { $_.Declaration.Variables.Identifier.ValueText } | Where-Object { $_ })
# The shared dispatcher projects only the keys of selected validation arms. Add actual
# key declarations used by the outer routing method to those very same alias targets.
foreach ($entry in @(@('WorldPacketAccess','MsgGoopChunk','MsgFloorDescriptor'),@('PlayerPacketAccess','MsgRunStats'),@('SessionPacketAccess','MsgSessionStart','MsgFloorSync'))) {
    $nodes=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($packetSource).GetRoot().DescendantNodes()
    $keyType=@($nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $entry[0] })
    if ($keyType.Count -ne 1) { throw "Missing packet keys $($entry[0])" }
    $kt=$keyType[0];$original=(Get-TestMember -Index $index -Id ('T:EtgMultiplayer.EtgMultiplayerPlugin.'+$entry[0])).Node
    foreach ($key in $entry[1..($entry.Count-1)]) {
        if ($key -cnotin @($kt.Members | ForEach-Object { $_.Declaration.Variables.Identifier.ValueText })) {
            $field=@($original.Members|Where-Object {$key -cin $_.Declaration.Variables.Identifier.ValueText})
            if ($field.Count -ne 1) { throw "Missing packet key $key" }
            $packetSource=$packetSource.Insert($kt.OpenBraceToken.Span.End,$field[0].ToString())
        }
    }
}
$packetRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($packetSource).GetRoot()
$omit = foreach ($type in $packetRoot.Members.Members) {
    if ($type.Identifier.ValueText -ceq 'EtgMultiplayerPlugin') {
        foreach ($member in $type.Members) {
            if ($member.Identifier.ValueText -ceq 'Legacy' -or
                @($member.Declaration.Variables.Identifier.ValueText | Where-Object { $_ -cin $stageFields }).Count) { $member }
        }
    } elseif ($type.Identifier.ValueText -cin $stageTypes.Identifier.ValueText) { $type }
}
foreach ($node in $omit | Sort-Object SpanStart -Descending) { $packetSource = $packetSource.Remove($node.SpanStart, $node.Span.Length) }
$code += [Environment]::NewLine + $packetSource
Add-Type -ErrorAction Continue -ErrorVariable compilerErrors -TypeDefinition $code -CompilerOptions '/langversion:5','/define:ETGM_DIFFICULTY_OFFLINE_TEST','/warn:0'
if ($compilerErrors) { throw ($compilerErrors -join [Environment]::NewLine) }
[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
