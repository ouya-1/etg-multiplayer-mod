$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\cannonbalrog-smoke-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerCannonbalrogSmokeResources.cs',
    'src\EtgMultiplayerCannonbalrogSmokeSampler.cs', 'src\EtgMultiplayerCannonbalrogSmokeCodec.cs',
    'src\EtgMultiplayerCannonbalrogSmokeVisual.cs', 'src\EtgMultiplayerCannonbalrogSmokeCapture.cs',
    'tests\CannonbalrogSmokeTests.cs', 'tests\CannonbalrogSmokeCodecTests.cs',
    'tests\CannonbalrogSmokeVisualTests.cs', 'tests\CannonbalrogSmokeCaptureTests.cs',
    'tests\CannonbalrogSmokeCaptureRealApi.cs', 'src\EtgMultiplayerMod.cs',
    'src\EtgMultiplayerCannonbalrogSmokeWire.cs', 'src\EtgMultiplayerCannonbalrogSmokeReplay.cs',
    'tests\CannonbalrogSmokeWireTests.cs', 'src\EtgMultiplayerProtocol.cs', 'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerCannonbalrogSmokeSender.cs', 'src\EtgMultiplayerTransport.cs',
    'tests\CannonbalrogSmokeSenderTests.cs', 'src\EtgMultiplayerCannonbalrogSmokeTransport.cs',
    'tests\CannonbalrogSmokeTransportTests.cs', 'src\EtgMultiplayerWorld.cs',
    'src\EtgMultiplayerTransportPolicy.cs', 'src\EtgMultiplayerCannonbalrogSmokeHost.cs',
    'tests\CannonbalrogSmokeHostTests.cs', 'src\EtgMultiplayerWorkScheduler.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$scriptSnapshot = Join-Path $out (Split-Path -Leaf $PSCommandPath)
Copy-Item -LiteralPath $PSCommandPath -Destination $scriptSnapshot
$manifest = @($inputs) + @([pscustomobject]@{
    source=$PSCommandPath; snapshot=$scriptSnapshot; sha256=(Get-FileHash -LiteralPath $scriptSnapshot).Hash
})
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function Invoke-Case([string]$Name, [string[]]$Sources) {
    $exe = Join-Path $out ($Name + '.exe')
    & $compiler -nologo -langversion:5 "-out:$exe" @Sources 2>&1 |
        Tee-Object -FilePath (Join-Path $out ($Name + '-compile.log')) | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Case compile failed: $Name" }
    $text = (& $exe 2>&1 | Out-String)
    $code = $LASTEXITCODE
    $text | Set-Content -LiteralPath (Join-Path $out ($Name + '.log')) -Encoding utf8
    $matches = [regex]::Matches($text, '(?m)^Cannonbalrog smoke: (\d+) checks, (\d+) failures\.\s*$')
    if ($matches.Count -ne 1) { throw "Case did not complete: $Name`n$text" }
    [pscustomobject]@{ name=$Name; exit=$code; checks=[int]$matches[0].Groups[1].Value;
        failures=[int]$matches[0].Groups[2].Value; text=$text }
}
$caseIndices = @(0..8) + @(11..20) + @(23..25)
$caseSources = @($inputs[$caseIndices].snapshot)
$baseline = Invoke-Case 'baseline' $caseSources
if ($baseline.exit -ne 0 -or $baseline.failures -ne 0 -or $baseline.checks -le 0) {
    throw "Baseline failed: $($baseline.text)"
}
$baseline.text | Write-Host
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
    'UnityEngine.ParticleSystemModule.dll')
$apiInputs = foreach ($name in $references) {
    $path = Join-Path $managed $name
    [pscustomobject]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
}
$apiInputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'api-inputs.json') -Encoding utf8
& $compiler -noconfig -nologo -nostdlib+ -langversion:5 -target:library `
    "-out:$(Join-Path $out 'real-engine-api.dll')" @($apiInputs | ForEach-Object { '-r:' + $_.source }) `
    @($inputs[0..4].snapshot) @($inputs[@(9,11,12,14,15,16,17,19,23,25)].snapshot) 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'real-engine-api.log') | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Cannonbalrog smoke real API compile failed' }
$integrationChecks = 0
$mod = Get-Content -LiteralPath $inputs[10].snapshot -Raw
foreach ($pattern in @(
    'TickDragunIntroCaptures\(\);\s*TickDragunIntroStreams\(\);\s*TickCannonbalrogSmokeCaptures\(\);\s*TickCannonbalrogSmokeStreams\(\);\s*TickCannonbalrogSmokeSender\(\);',
    'ClearDragunIntroCaptures\(\);\s*ClearDragunIntroStreams\(\);\s*ClearCannonbalrogSmokeCaptures\(\);\s*ClearCannonbalrogSmokeStreams\(\);\s*ClearCannonbalrogSmokeSender\(\);',
    'else if \(type == CannonbalrogSmokeWire.Message\) \{ if \(IsClient\) HandleCannonbalrogSmoke\(data\); \}',
    'case CannonbalrogSmokeWire.Message:\s*return CannonbalrogSmokeWire.Validate\(data, ProtocolRevision\);'
)) {
    if ([regex]::Matches($mod, $pattern).Count -ne 1) { throw "Smoke lifecycle integration absent: $pattern" }
    $integrationChecks++
}
$world = Get-Content -LiteralPath $inputs[21].snapshot -Raw
$policy = Get-Content -LiteralPath $inputs[22].snapshot -Raw
if ([regex]::Matches($world, '\|\| type == CannonbalrogSmokeWire.Message').Count -ne 1) {
    throw 'Smoke world envelope registration absent'
}
if ([regex]::Matches($policy, 'Row\(0xBD, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited\)').Count -ne 1) {
    throw 'Smoke bounded replaceable state policy absent'
}
$integrationChecks += 2
$mutants = @(
    @('sender-metric-queued',16,'QueuedFrames++;',';','sender queue metrics count only owned encodings'),
    @('sender-metric-encoded',16,'QueuedEncodedBytes += prepared.EncodedBytes;',';',
        'sender queue metrics count only owned encodings'),
    @('sender-metric-bytes',16,'AcceptedBytes += flight.Packet.Length;',';',
        'sender byte receipts not remote completion metrics'),
    @('sender-metric-complete',16,'AdapterCompletedFlights++;',';',
        'sender adapter completion counts whole flights'),
    @('sender-metric-clear',16,'QueuedFrames = QueuedEncodedBytes = AcceptedBytes = AdapterCompletedFlights = 0;',
        ';','sender diagnostic counters cleared'),
    @('sample-metric-count',4,'capture.samples++;',';','smoke diagnostics retain actual sampled peaks'),
    @('sample-metric-peak',4,'Math.Max(capture.peakRoom, capture.frame.Systems[2].Count)',
        'capture.frame.Systems[2].Count','smoke diagnostics retain actual sampled peaks'),
    @('host-diagnostic-interval',23,'now - cannonbalrogSmokeHostDiagAt < 10f','false',
        'smoke host diagnostic throttled'),
    @('host-diagnostic-cap',23,'if (reported++ == 8) break;',';',
        'smoke diagnostic owner cap'),
    @('host-diagnostic-reset',23,'cannonbalrogSmokeHostDiagAt = 0;',';',
        'smoke diagnostic clock reset'),
    @('client-metric-complete',19,'cannonbalrogSmokeCompleted++;',';',
        'smoke client counts complete and applied once'),
    @('client-metric-applied',19,'cannonbalrogSmokeApplied++;',';',
        'smoke client counts complete and applied once'),
    @('client-metric-clear',19,'cannonbalrogSmokeCompleted = cannonbalrogSmokeApplied = 0;',';',
        'smoke client diagnostics cleared'),
    @('client-diagnostic-interval',19,'Time.unscaledTime - cannonbalrogSmokeClientDiagAt >= 10f','true',
        'smoke client diagnostic throttled'),
    @('client-diagnostic-reset',19,'cannonbalrogSmokeClientDiagAt = 0;',';',
        'smoke client diagnostic clock reset'),
    @('host-send-priority',23,'pass == 1 && cannonbalrogSmokeSender.HasPending','false',
        'host sustained captures cannot starve queued sends'),
    @('host-end-priority',23,'capture.frame.Ended != (pass == 0)','capture.frame.Ended != (pass == 1)',
        'host terminal preempts pending particles'),
    @('host-double-pump',23,'if (!pumped) PumpCannonbalrogSmokeSender(now);','PumpCannonbalrogSmokeSender(now);',
        'host existing flight before replacement with one pump'),
    @('sender-pending-flight',16,'peers[peer].IsValid && (owner.Flights[peer] != null',
        'peers[peer].IsValid && (false','sender reports blocked work'),
    @('sender-pending-latest',16,'owner.Latest != null && owner.Used[peer] != owner.Sequence',
        'false','host existing flight before replacement with one pump'),
    @('sender-pending-used',16,'owner.Latest != null && owner.Used[peer] != owner.Sequence',
        'owner.Latest != null','sender delivered latest is not pending'),
    @('sender-pending-peer',16,'peers[peer].IsValid && (owner.Flights[peer] != null',
        'true && (owner.Flights[peer] != null','sender absent peers not pending'),
    @('host-role-ready', 23, '!CanCaptureCannonbalrogSmoke() ||', 'false ||', 'host invalidation 0'),
    @('host-loading', 23, 'gm.IsLoadingLevel ||', 'false ||', 'host invalidation 5'),
    @('host-dungeon', 23, 'gm.Dungeon == null', 'false', 'host invalidation 8'),
    @('host-epoch-admission', 23, 'sessionEpoch == 0', 'false', 'host invalidation 6'),
    @('host-session-admission', 23, 'wireSessionId == Guid.Empty', 'false', 'host invalidation 7'),
    @('host-invalid-clear-capture', 23, 'if (cannonbalrogSmokeHostBound) ClearCannonbalrogSmokeCaptures();',
        ';', 'host invalidation 0'),
    @('host-clock-finite', 23, '!CannonbalrogSmokeWire.Finite(now)', 'false', 'host invalid clock 0'),
    @('host-clock-backwards', 23, 'now < cannonbalrogSmokeHostClock', 'false', 'host invalid clock 4'),
    @('host-scope-world', 23, '!object.ReferenceEquals(cannonbalrogSmokeWorld, gm.Dungeon)',
        'false', 'host changed scope 0'),
    @('host-scope-floor', 23, 'cannonbalrogSmokeFloor != hostFloorCounter', 'false', 'host changed scope 1'),
    @('host-scope-epoch', 23, 'cannonbalrogSmokeEpoch != sessionEpoch', 'false', 'host changed scope 2'),
    @('host-scope-session', 23, 'cannonbalrogSmokeSession != wireSessionId', 'false', 'host changed scope 3'),
    @('host-bind', 23, 'cannonbalrogSmokeHostBound = true;', ';', 'host changed scope 0'),
    @('host-pump-once', 23, 'if (cannonbalrogSmokePumped && cannonbalrogSmokePumpFrame == workGovernor.FrameId) return;',
        ';', 'host one pump per governor frame'),
    @('host-peer-slot-low', 23, 'pair.Value.assignedSlot > 0', 'true', 'host peer admission 0'),
    @('host-peer-slot-high', 23, 'pair.Value.assignedSlot <= CannonbalrogSmokeSender.MaxPeers',
        'true', 'host peer admission 1'),
    @('host-peer-timeout', 23, 'pair.Value.lastRx < PeerTimeout', 'true', 'host peer admission 2'),
    @('host-capture-floor', 23, 'capture.floor != hostFloorCounter', 'false', 'host excludes old floor capture'),
    @('host-encode-reservation', 23, 'if (!ReserveCannonbalrogSmokeWork(out estimate, out start)) break;',
        'estimate = start = 0;', 'host budget defers encoding'),
    @('host-datagram-reservation', 23, 'if (!ReserveCannonbalrogSmokeWork(out estimate, out start)) return SendResult.WouldBlock;',
        'estimate = start = 0;', 'host each datagram obeys measured budget'),
    @('host-encode', 23, 'cannonbalrogSmokeSender.Queue(capture.frame, now, capture.sampledAt)',
        'false', 'host captured wire roundtrip'),
    @('host-adapter-receipt', 23, 'return TrySendWorldPacketToPeer(packet, peer);',
        'TrySendWorldPacketToPeer(packet, peer); return SendResult.Sent;', 'host uses adapter receipt'),
    @('host-pump', 23, 'CannonbalrogSmokeSender.MaxDatagramsPerPump,', '0,', 'host captured wire roundtrip'),
    @('host-reserve-units', 23, 'start = Time.realtimeSinceStartup * 1000.0;',
        'start = Time.realtimeSinceStartup;', 'host reservation includes open outer phase'),
    @('host-settle-units', 23, 'Time.realtimeSinceStartup * 1000.0 - start',
        'Time.realtimeSinceStartup - start', 'host exception settles measured work'),
    @('host-phase-units', 23, 'workGovernor.Enter(FrameWorkGovernor.PhaseMesh, Time.realtimeSinceStartup * 1000.0);',
        'workGovernor.Enter(FrameWorkGovernor.PhaseMesh, Time.realtimeSinceStartup * 1000.0 + 10);',
        'host exception settles measured work'),
    @('host-clear-sender', 23, 'cannonbalrogSmokeSender.Clear();', ';', 'host invalidation 0'),
    @('host-clear-world', 23, 'cannonbalrogSmokeWorld = null;', ';', 'host invalidation 0'),
    @('capture-sample-timestamp', 4, 'capture.sampledAt = Time.unscaledTime;',
        'capture.sampledAt = 0;', 'host captured wire roundtrip'),
    @('sender-original-sample-time', 16, 'Queued = capturedAt', 'Queued = now',
        'sender retains sample origin deadline'),
    @('sender-capture-time-finite', 16, '!CannonbalrogSmokeWire.Finite(capturedAt)', 'false',
        'sender rejects invalid capture time NaN'),
    @('sender-capture-time-future', 16, 'capturedAt > now', 'false',
        'sender rejects invalid capture time 2'),
    @('sender-capture-time-old', 16, 'now - capturedAt >= SendSeconds', 'false',
        'sender rejects invalid capture time 0.8'),
    @('client-packet-role', 19, '!IsClient || !sessionStarted || !CanCreateEnemyDummies()',
        '!sessionStarted || !CanCreateEnemyDummies()', 'transport early admission 0'),
    @('client-packet-session', 19, '!IsClient || !sessionStarted || !CanCreateEnemyDummies()',
        '!IsClient || !CanCreateEnemyDummies()', 'transport early admission 1'),
    @('client-packet-ready', 19, '!IsClient || !sessionStarted || !CanCreateEnemyDummies()',
        '!IsClient || !sessionStarted', 'transport early admission 2'),
    @('client-packet-header', 19, 'if (!CannonbalrogSmokeWire.TryHeader(data, ProtocolRevision, out header)) return;',
        'CannonbalrogSmokeWire.TryHeader(data, ProtocolRevision, out header);', 'transport malformed no allocation'),
    @('client-owner-cap', 19, 'cannonbalrogSmokeStreams.Count >= CannonbalrogSmokeReplay.MaxTracked',
        'false', 'transport bounded closed owners'),
    @('client-world', 19, '!object.ReferenceEquals(stream.World, gm.Dungeon)',
        'false', 'transport binds world before partial assembly'),
    @('client-floor', 19, 'stream.Floor != myFloor', 'false', 'transport binds floor before partial assembly'),
    @('client-tombstone', 19, 'IsEnemyTombstoned(id)', 'false', 'transport admission 6'),
    @('client-actor-floor', 19, 'state.floor != myFloor', 'false', 'transport admission 8'),
    @('client-actor-guid', 19, 'state.actor.EnemyGuid != CannonbalrogSmokeResources.Guid',
        'false', 'transport admission 7'),
    @('client-bound-actor', 19, '!object.ReferenceEquals(stream.Actor, state.actor)',
        'false', 'transport bound identity closes 1'),
    @('client-bound-room', 19, '!object.ReferenceEquals(stream.Room, gm.PrimaryPlayer.CurrentRoom)',
        'false', 'transport bound identity closes 3'),
    @('client-bound-position', 19, '!CannonbalrogSmokeReplicaInRoom(state, stream.Room)',
        'false', 'transport bound identity closes 4'),
    @('client-tick-life', 19, 'if (!CannonbalrogSmokeStreamAlive(pair.Key, stream, gm)) continue;',
        'if (gm == null || stream.Closed) continue;', 'transport bound identity closes 1'),
    @('client-clock-finite', 19, '!CannonbalrogSmokeWire.Finite(now)', 'false', 'transport invalid clock 0'),
    @('client-clock-monotonic', 19, 'now < cannonbalrogSmokeClientClock', 'false', 'transport invalid clock 4'),
    @('client-tick-role', 19, 'if (!IsClient || !sessionStarted)', 'if (!sessionStarted)',
        'transport invalidation 0'),
    @('client-tick-session', 19, 'if (!IsClient || !sessionStarted)', 'if (!IsClient)',
        'transport invalidation 1'),
    @('client-ready-hide', 19, '!ready || !cannonbalrogSmokeReplay.TryGet',
        '!cannonbalrogSmokeReplay.TryGet', 'transport transient readiness hides only'),
    @('client-stale-expire', 19, 'cannonbalrogSmokeReplay.Expire(Time.unscaledTime);',
        ';', 'transport stale releases visual not owner'),
    @('client-initial-room', 19, '!CannonbalrogSmokeReplicaInRoom(state, gm.PrimaryPlayer.CurrentRoom)',
        'false', 'transport never displays other room'),
    @('client-binding', 19, 'stream.Bound = true;', 'stream.Bound = false;',
        'transport bound identity closes 1'),
    @('client-once', 19, 'if (stream.Drawn == frame.Sequence) continue;', ';',
        'transport once per completed sequence'),
    @('client-missing-template', 19, 'if (template == null) continue;', ';',
        'transport awaits missing template'),
    @('client-view-apply', 19, 'if (!stream.View.Apply(frame))', 'if (false)',
        'transport uses pure visual with all systems'),
    @('client-close-replay', 19, 'cannonbalrogSmokeReplay.Retire(id);', ';',
        'transport binds world before partial assembly'),
    @('client-close-flag', 19, 'stream.Closed = true;', 'stream.Closed = false;',
        'transport end cannot resurrect'),
    @('client-close-actor-release', 19, 'stream.Actor = null;', ';',
        'transport end cannot resurrect'),
    @('client-close-world-release', 19, 'stream.World = null;', ';',
        'transport end cannot resurrect'),
    @('client-close-room-release', 19, 'stream.Room = null;', ';',
        'transport end cannot resurrect'),
    @('client-dispose', 19, 'if (stream.View != null) stream.View.Dispose();', ';',
        'transport stale releases visual not owner'),
    @('client-hidden-sequence', 19, 'stream.Drawn = 0;', ';',
        'transport readiness resumes fresh frame'),
    @('client-clear-streams', 19, 'cannonbalrogSmokeStreams.Clear();', ';',
        'transport clear releases replay and streams'),
    @('client-clear-replay', 19, 'cannonbalrogSmokeReplay.Clear();', ';',
        'transport clear releases replay and streams'),
    @('client-clear-clock', 19, 'cannonbalrogSmokeClientClock = 0;', ';',
        'transport clear resets clock and sequence'),
    @('client-clear-errors', 19, 'cannonbalrogSmokeStreamErrors = 0;', ';',
        'transport clear resets errors'),
    @('client-error-log-limit', 19, '++cannonbalrogSmokeStreamErrors <= 8',
        '++cannonbalrogSmokeStreamErrors <= 9', 'transport failed resources close and bounded log'),
    @('client-net-position', 19, 'Mathf.FloorToInt(state.net.x), Mathf.FloorToInt(state.net.y)',
        '0, 0', 'transport uses authoritative room coordinates'),
    @('sender-duplicate', 16, 'unchecked((int)(frame.Sequence - owner.Sequence)) <= 0',
        'unchecked((int)(frame.Sequence - owner.Sequence)) < 0', 'sender duplicate sequence'),
    @('sender-closed', 16, 'owner.Closed || unchecked', 'false || unchecked', 'sender terminal preempts and closes'),
    @('sender-owner-cap', 16, 'owner == null && owners.Count >= MaxOwners', 'false', 'sender owner bound'),
    @('sender-memory-cap', 16, 'bytes > MaxBytes - CannonbalrogSmokeCodec.MaxEncodedSize - BlobOverhead',
        'false', 'sender shared retained memory bound'),
    @('sender-blob-refcount', 16, 'if (blob.References++ == 0)', 'if (true)', 'sender expiry releases all blobs'),
    @('sender-flight-release', 16, 'Release(flight.Blob);', ';', 'sender expiry releases all blobs'),
    @('sender-flight-packet-release', 16, 'if (flight.Packet != null) bytes -= flight.Packet.Length;',
        ';', 'sender removed peer cached packet released'),
    @('sender-no-peers', 16, 'if (!anyPeer) return false;', ';', 'sender no peers no encode'),
    @('sender-duplicate-peers', 16, 'if (current[i].Equals(current[j])) return false;',
        ';', 'sender invalid peers atomic'),
    @('sender-invalid-peer', 16, 'if (!current[i].IsValid) return false;', ';', 'sender invalid peers atomic'),
    @('sender-clear-peer-flight', 16, 'DropFlight(owner, slot);', ';', 'sender new incarnation restarts whole frame'),
    @('sender-clear-peer-used', 16, 'owner.Used[slot] = 0;', ';', 'sender new incarnation restarts whole frame'),
    @('sender-expire-flight', 16, 'now - flight.Blob.Queued < SendSeconds', 'true',
        'sender fixed enqueue deadline'),
    @('sender-expire-latest', 16, 'now - owner.Latest.Queued >= SendSeconds', 'false',
        'sender expiry releases all blobs'),
    @('sender-expiry-closure', 16, 'owner.Latest = null;', 'owner.Latest = null; owner.Closed = false;',
        'sender closed survives expiry'),
    @('sender-terminal-preempt', 16, 'if (frame.Ended)', 'if (false)', 'sender terminal preempts and closes'),
    @('sender-pinned-frame', 16, 'Release(owner.Latest);',
        'for (int peer = 0; peer < MaxPeers; peer++) DropFlight(owner, peer); Release(owner.Latest);',
        'sender finishes pinned frame before latest'),
    @('sender-datagram-limit', 16, 'Math.Min(datagramBudget, MaxDatagramsPerPump)', 'datagramBudget',
        'sender datagram pump bound'),
    @('sender-byte-budget', 16, 'byteBudget -= flight.Packet.Length;', ';', 'sender inner byte pump bound'),
    @('sender-backpressure-spin', 16, '|| blocked[peer]', '|| false', 'sender backpressure no spin or advance'),
    @('sender-retry-cache', 16, 'if (flight.Packet == null)', 'if (true)', 'sender retry owns same datagram'),
    @('sender-revision', 16, 'flight.Revision != revision', 'false', 'sender revision change cannot mix frame'),
    @('sender-delivery-receipt', 16, 'result == SendResult.Sent', 'result == SendResult.Sent || result == SendResult.BufferConsumed',
        'sender nonreceipt abort BufferConsumed'),
    @('sender-notconnected', 16, 'result == SendResult.NotConnected', 'false', 'sender notconnected preserves retry'),
    @('sender-wouldblock', 16, 'result == SendResult.WouldBlock', 'false', 'sender retry owns same datagram'),
    @('sender-infinite-clock', 16, '!CannonbalrogSmokeWire.Finite(now)', 'float.IsNaN(now)', 'sender invalid clock 1'),
    @('sender-backwards-clock', 16, 'now < clock', 'now < 0', 'sender invalid clock 4'),
    @('sender-sequence-memory', 16, 'owner.Sequence = frame.Sequence;', 'owner.Sequence = 0;',
        'sender duplicate sequence'),
    @('sender-repeat-completed', 16, 'candidate.Used[peer] != candidate.Sequence', 'true',
        'sender completed frame not resent'),
    @('sender-used-on-start', 16, 'candidate.Used[peer] = candidate.Sequence;', ';',
        'sender nonreceipt abort Dropped'),
    @('sender-clear-count', 16, 'owners.Clear();', ';', 'sender clear releases counters buffers peers'),
    @('sender-clear-clock', 16, 'cursor = 0; clock = 0;', 'cursor = 0;', 'sender clear and wrap'),
    @('sender-clear-counters', 16, 'AcceptedDatagrams = AbortedFlights = ExpiredBlobs = BudgetRejects = 0;',
        ';', 'sender clear releases counters buffers peers'),
    @('guid', 0, 'actor.EnemyGuid != Guid', 'false', 'exact guid'),
    @('ambiguity', 0, 'if (found != null) throw new InvalidOperationException("Cannonbalrog smoke child ambiguous");',
        'if (found != null) continue;', 'ambiguous main'),
    @('hierarchy', 0, 'main.childCount != 1', 'false', 'unexpected main subtree'),
    @('controller-owner', 0, 'controller.ParentAnimator == actor.aiAnimator', 'true', 'controller owner'),
    @('controller-rotation', 0, 'controller.RotationChild == rotation', 'true', 'controller rotation'),
    @('capacity', 0, 'system.main.maxParticles != Capacity(kind)', 'false', 'resource capacity change'),
    @('world', 0, 'system.main.simulationSpace != ParticleSystemSimulationSpace.World', 'false', 'resource world space'),
    @('unsafe-component', 0, 'throw new InvalidOperationException("Cannonbalrog smoke component not represented");', 'continue;', 'rotation component safety'),
    @('unrepresented-system', 0, 'if (all.Length != SystemCount)', 'if (false)', 'unrepresented native system'),
    @('atomic-publication', 1, 'for (int kind = 0; kind < CannonbalrogSmokeResources.SystemCount; kind++)',
        'pending = current; for (int kind = 0; kind < CannonbalrogSmokeResources.SystemCount; kind++)', 'atomic whole-sample publication'),
    @('position', 1, 'Position = source.position', 'Position = frame.Position', 'native particle world position'),
    @('current-size', 1, 'source.GetCurrentSize(system)', 'source.startSize', 'evaluated particle size and color'),
    @('current-color', 1, 'source.GetCurrentColor(system)', 'source.startColor', 'evaluated particle size and color'),
    @('seed', 1, 'Seed = source.randomSeed', 'Seed = 1', 'particle rotation lifetime and raw seed'),
    @('visible', 1, 'system.gameObject.activeInHierarchy && renderer.enabled', 'true', 'hidden systems empty without read'),
    @('partial', 1, '(frame.Visible && frame.Count != system.particleCount)', 'false', 'partial getparticles rejected'),
    @('invalid-pose', 1, '!Finite(frame.Position) || !Finite(frame.Euler) || !Finite(frame.Scale)', 'false', 'invalid pose'),
    @('invalid-particle', 1, '!Finite(value.Position)', 'false', 'invalid particle field 0'),
    @('negative-size', 1, 'value.Size < 0f', 'false', 'invalid particle field 3'),
    @('invalid-lifetime', 1, 'value.RemainingLifetime > value.StartLifetime', 'false', 'invalid particle field 9'),
    @('codec-seed', 2, 'Seed = Get32(data, offset + 32)', 'Seed = 1', 'codec full capacity bit exact'),
    @('codec-color', 2, 'data[offset + 31])', '(byte)255)', 'codec full capacity bit exact'),
    @('codec-rotation', 2, 'Rotation = GetFloat(data, offset + 16)', 'Rotation = 0', 'codec full capacity bit exact'),
    @('codec-reserved', 2, 'encoded[5] != 0 || encoded[6] != 0 || encoded[7] != 0', 'false', 'codec invalid header 2'),
    @('codec-encoded-length', 2, 'storedLength != encoded.Length - HeaderSize', 'storedLength > encoded.Length - HeaderSize', 'codec trailing bytes'),
    @('codec-excess', 2, 'decompressor.ReadByte() != -1', 'false', 'codec excess decompression'),
    @('codec-sequence', 2, 'Get32(body, 0) == 0', 'false', 'codec invalid body 0'),
    @('codec-hidden', 2, '(body[header] == 0 && count != 0)', 'false', 'codec invalid body 6'),
    @('codec-pose', 2, '!Finite(GetVector(body, header + 4))', 'false', 'codec invalid body 11'),
    @('codec-particle-finite', 2, 'Finite(value.Position) && Finite(value.Size)', 'Finite(value.Size)', 'codec nonfinite particle 0 0'),
    @('codec-particle-lifetime', 2, 'value.RemainingLifetime <= value.StartLifetime', 'true', 'codec particle domain 3'),
    @('codec-buffer-swap', 2, 'pending = old;', 'pending = current;', 'codec reusable double buffers'),
    @('codec-encode-hidden', 2, '(!system.Visible && system.Count != 0)', 'false', 'codec encode hidden particles'),
    @('visual-controller', 3, 'UnityEngine.Object.DestroyImmediate(behaviour);', ';', 'visual strips native controllers'),
    @('visual-duplicate-trail', 3, 'while (instance.transform.childCount != 0)', 'if (false)', 'visual each system represented once'),
    @('visual-emission', 3, 'emission.enabled = false', 'emission.enabled = true', 'visual no autonomous emission or motion 0'),
    @('visual-color', 3, 'color.enabled = false', 'color.enabled = true', 'visual no double size color rotation evaluation 0'),
    @('visual-size', 3, 'size.enabled = false', 'size.enabled = true', 'visual no double size color rotation evaluation 0'),
    @('visual-rotation', 3, 'rotation.enabled = false', 'rotation.enabled = true', 'visual no double size color rotation evaluation 0'),
    @('visual-trigger', 3, 'triggers.enabled = false', 'triggers.enabled = true', 'visual no native simulation 0'),
    @('visual-uv', 3, 'system.Stop(false);', 'var uv = system.textureSheetAnimation; uv.enabled = false; system.Stop(false);',
        'visual keeps authored uv configuration 0'),
    @('visual-clock', 3, 'system.Pause(false);', 'system.Play(false);', 'visual buffer reuse without simulation'),
    @('visual-position', 3, 'position = value.Position', 'position = snapshot.Position', 'visual full capacity exact upload 0'),
    @('visual-seed', 3, 'randomSeed = value.Seed', 'randomSeed = 1', 'visual full capacity exact upload 0'),
    @('visual-lifetime', 3, 'remainingLifetime = value.RemainingLifetime', 'remainingLifetime = value.StartLifetime',
        'visual full capacity exact upload 0'),
    @('visual-pose', 3, 'system.transform.rotation = Quaternion.Euler(snapshot.Euler);', ';', 'visual full world pose 0'),
    @('visual-visibility', 3, 'renderers[kind].enabled = snapshot.Visible;', 'renderers[kind].enabled = true;',
        'visual shrinking hidden and empty systems'),
    @('visual-sequence', 3, '(sequence != 0 && unchecked((int)(frame.Sequence - sequence)) <= 0)', 'false',
        'visual duplicate does not upload'),
    @('visual-owner', 3, 'frame.EnemyId != enemy', 'false', 'visual wrong owner'),
    @('visual-validation', 3, '!CannonbalrogSmokeCodec.ValidFrame(frame, out length)', 'false',
        'visual whole frame validation before upload'),
    @('visual-end', 3, 'disposed || ended || frame == null', 'disposed || frame == null', 'visual cannot resurrect ended owner'),
    @('visual-hide', 3, 'systems[kind].Clear(false);', 'systems[kind].Pause(false);', 'visual hide clears all'),
    @('visual-failure-cleanup', 3, 'catch { Dispose(); throw; }', 'catch { throw; }', 'visual partial construction cleanup'),
    @('capture-client', 4, '!IsClient && hosting', 'hosting', 'capture session admission 0'),
    @('capture-host', 4, '!IsClient && hosting', '!IsClient', 'capture session admission 1'),
    @('capture-session', 4, '&& sessionStarted', '', 'capture session admission 2'),
    @('capture-ready', 4, '&& CanCreateEnemyDummies()', '', 'capture session admission 3'),
    @('capture-floor', 4, 'state.floor != hostFloorCounter', 'false', 'capture owner admission 4'),
    @('capture-tombstone', 4, '|| IsEnemyTombstoned(id)', '', 'capture owner admission 5'),
    @('capture-guid', 4, 'actor.EnemyGuid == CannonbalrogSmokeResources.Guid', 'true', 'capture owner admission 6'),
    @('capture-companion', 4, 'actor.CompanionOwner == null', 'true', 'capture owner admission 7'),
    @('capture-gone', 4, '&& !actor.IsGone', '', 'capture owner admission 8'),
    @('capture-dead', 4, '(actor.healthHaver == null || !actor.healthHaver.IsDead)', 'true', 'capture owner admission 9'),
    @('capture-id-min', 4, 'id < 0 ||', '', 'capture owner id bounds 0'),
    @('capture-id-max', 4, 'id > ushort.MaxValue ||', '', 'capture owner id bounds 1'),
    @('capture-single-routine', 4, '|| cannonbalrogSmokeRoutine != null', '', 'capture single coroutine'),
    @('capture-frame-boundary', 4, 'yield return endOfFrame;', 'if (false) yield return endOfFrame; yield return null;',
        'capture waits until end of frame'),
    @('capture-early-sample', 4, 'yield return endOfFrame;',
        'SampleCannonbalrogSmokeCaptures(); yield return endOfFrame;', 'capture waits until end of frame'),
    @('capture-cadence', 4, 'if (now < sampleAt) continue;', ';', 'capture bounded sample cadence'),
    @('capture-clock', 4, 'if (float.IsNaN(now) || float.IsInfinity(now)) continue;', ';',
        'capture invalid clock does not sample'),
    @('capture-infinite-clock', 4, '|| float.IsInfinity(now)', '', 'capture infinite clock does not sample'),
    @('capture-world-change', 4, 'capture.floor != hostFloorCounter', 'false',
        'capture world changes despite reenrollment'),
    @('capture-reference', 4, '|| !object.ReferenceEquals(state.actor, capture.actor)', '',
        'capture actor replacement closes old slot'),
    @('capture-capacity', 4, 'cannonbalrogSmokeCaptures.Count >= 32', 'cannonbalrogSmokeCaptures.Count > 32',
        'capture closed capacity and bounded errors'),
    @('capture-errors', 4, '++cannonbalrogSmokeCaptureErrors <= 8', '++cannonbalrogSmokeCaptureErrors <= 9',
        'capture closed capacity and bounded errors'),
    @('capture-sequence-wrap', 4, 'if (capture.sequence == 0) capture.sequence = 1;', ';',
        'capture nonzero sequence wrap'),
    @('capture-frame-reuse', 4, 'if (capture.frame == null)', 'if (true)',
        'capture frame and buffer reuse'),
    @('capture-release', 4, 'capture.sampler = null;', ';', 'capture tombstone ends and releases'),
    @('capture-release-actor', 4, 'capture.actor = null;', ';', 'capture tombstone ends and releases'),
    @('capture-end-once', 4, 'if (capture.closed) continue;', ';', 'capture end once no resurrection'),
    @('capture-stop', 4, 'if (routine != null) StopCoroutine(routine);', ';',
        'capture clear stops owned coroutine'),
    @('capture-generation', 4, 'cannonbalrogSmokeGeneration = new object();', 'cannonbalrogSmokeGeneration = null;',
        'capture old continuation cannot sample'),
    @('capture-finally', 4, 'if (object.ReferenceEquals(generation, cannonbalrogSmokeGeneration))', 'if (true)',
        'capture old finally cannot erase new coroutine'),
    @('wire-magic', 11, 'Get32(data, 0) != WireProtocol.Magic', 'false', 'smoke wire malformed header 0'),
    @('wire-message', 11, 'data[4] != Message', 'false', 'smoke wire malformed header 1'),
    @('wire-revision', 11, 'data[5] != revision', 'false', 'smoke wire malformed header 2'),
    @('wire-flags', 11, 'data[6] > 1', 'false', 'smoke wire malformed header 3'),
    @('wire-reserved7', 11, 'data[7] != 0', 'false', 'smoke wire malformed header 4'),
    @('wire-reserved18', 11, 'data[18] != 0', 'false', 'smoke wire malformed header 5'),
    @('wire-reserved19', 11, 'data[19] != 0', 'false', 'smoke wire malformed header 6'),
    @('wire-sequence', 11, 'sequence == 0', 'false', 'smoke wire malformed header 7'),
    @('wire-canonical-count', 11, 'chunks != (length + ChunkBytes - 1) / ChunkBytes', 'false',
        'smoke wire malformed header 13'),
    @('wire-datagram-length', 11, 'data.Length != HeaderSize + Math.Min(ChunkBytes, (int)length - chunk * ChunkBytes)',
        'false', 'smoke wire excess datagram bytes'),
    @('wire-end-length', 11, 'data[6] == 1 && length > CannonbalrogSmokeCodec.HeaderSize + CannonbalrogSmokeCodec.PrefixSize',
        'false', 'smoke wire malformed header 14'),
    @('wire-copy-offset', 11, 'Buffer.BlockCopy(Bytes, offset, data, HeaderSize, count);',
        'Buffer.BlockCopy(Bytes, 0, data, HeaderSize, count);', 'smoke wire lossless full body'),
    @('wire-identity', 11, 'Put16(data, 12, Header.EnemyId);', 'Put16(data, 12, 0);',
        'smoke replay reverse full exact'),
    @('wire-sequence-bits', 11, 'Put32(data, 8, Header.Sequence);', 'Put32(data, 8, Header.Sequence & 0xffff);',
        'smoke replay reverse full exact'),
    @('wire-shared-length', 11, 'a.Length == b.Length', 'true', 'smoke replay conflicting length'),
    @('replay-shared-digest', 12, '!CannonbalrogSmokeWire.DigestEquals(pending.Digest, data, 24)', 'false',
        'smoke replay conflicting digest'),
    @('replay-digest', 12, 'CannonbalrogSmokeWire.DigestEquals(digest, expected, offset)', 'true',
        'smoke replay corrupt body or identity 0'),
    @('replay-body-owner', 12, 'decoded.EnemyId == header.EnemyId', 'true',
        'smoke replay corrupt body or identity 3'),
    @('replay-body-sequence', 12, 'decoded.Sequence == header.Sequence', 'true',
        'smoke replay corrupt body or identity 4'),
    @('replay-body-end', 12, 'decoded.Ended == header.Ended', 'true',
        'smoke replay body end binding'),
    @('replay-old-sequence', 12, 'unchecked((int)(header.Sequence - entry.Latest)) <= 0', 'false',
        'smoke replay superseded incomplete cannot replace newer'),
    @('replay-half-range', 12, 'unchecked((int)(header.Sequence - entry.Latest)) <= 0',
        'unchecked((int)(header.Sequence - entry.Latest)) < 0 && header.Sequence - entry.Latest != 0x80000000U',
        'smoke replay half range rejected'),
    @('replay-wrap', 12, 'unchecked((int)(header.Sequence - entry.Latest)) <= 0',
        'header.Sequence <= entry.Latest', 'smoke replay sequence wrap and reset clock'),
    @('replay-duplicate-part', 12, '|| pending.Seen[header.Chunk]', '',
        'smoke replay duplicate pending no allocation'),
    @('replay-complete-count', 12, '++pending.Received != header.Chunks', '++pending.Received < header.Chunks - 1',
        'smoke replay reverse full exact'),
    @('replay-copy-offset', 12, 'header.Chunk * CannonbalrogSmokeWire.ChunkBytes', '0',
        'smoke replay reverse full exact'),
    @('replay-pending-expiry', 12, 'now - entry.Pending.Started >= PendingSeconds', 'false',
        'smoke replay fixed expiry releases keeps ordering'),
    @('replay-visible-expiry', 12, 'now - entry.Received >= StaleSeconds', 'false',
        'smoke replay schedules newer deadline'),
    @('replay-renew-pending', 12, 'Pending pending = entry.Pending;',
        'Pending pending = entry.Pending; if (pending != null) pending.Started = now;',
        'smoke replay fixed expiry releases keeps ordering'),
    @('replay-finite-clock', 12, '!CannonbalrogSmokeWire.Finite(now)', 'false',
        'smoke replay rejects invalid clock NaN'),
    @('replay-monotonic-clock', 12, 'now < clock', 'false',
        'smoke replay rejects invalid clock 1.3'),
    @('replay-schedule', 12, 'if (at < nextExpiry) nextExpiry = at;', ';',
        'smoke replay fixed expiry releases keeps ordering'),
    @('replay-clear-clock', 12, 'clock = 0f;', ';', 'smoke replay sequence wrap and reset clock'),
    @('replay-closed', 12, 'if (entry.Closed) return false;', ';', 'smoke replay retirement before packets'),
    @('replay-pending-limit', 12, 'pendingCount >= MaxPending', 'false', 'smoke replay pending capacity'),
    @('replay-owner-limit', 12, 'entries.Count >= MaxTracked', 'false',
        'smoke replay tracked capacity includes closed'),
    @('replay-byte-limit', 12, 'MaxFrameBytes > MaxBytes - bytes', 'false',
        'smoke replay memory includes decoded publications'),
    @('replay-pending-byte-limit', 12, 'charge > MaxBytes - bytes', 'false',
        'smoke replay pending budget before allocation'),
    @('replay-pending-charge', 12, 'bytes += charge;', ';',
        'smoke replay pending and published charged'),
    @('replay-published-charge', 12, 'bytes += frameCharge;', ';',
        'smoke replay full publication charged'),
    @('replay-particle-charge', 12, 'charge += value.Count * CannonbalrogSmokeCodec.ParticleSize;', ';',
        'smoke replay full publication charged'),
    @('replay-particle-copy', 12, 'Array.Copy(value.Particles, copy.Particles, value.Count);', ';',
        'smoke replay reverse full exact'),
    @('replay-owned-publication', 12, 'complete = Copy(decoded, out frameCharge);',
        'complete = decoded; frameCharge = MaxFrameBytes;',
        'smoke replay published arrays independent of decoder'),
    @('replay-pose', 12, 'Position = value.Position', 'Position = new UnityEngine.Vector3()',
        'smoke replay reverse full exact'),
    @('replay-clear-bytes', 12, 'bytes = DecoderBytes; pendingCount = 0;', 'pendingCount = 0;',
        'smoke replay clear accounting')
)
$results = foreach ($mutant in $mutants) {
    $index = [int]$mutant[1]
    $text = Get-Content -LiteralPath $inputs[$index].snapshot -Raw
    if (!$text.Contains($mutant[2])) { throw "Mutation target absent: $($mutant[0])" }
    $path = Join-Path $out ($mutant[0] + '.cs')
    $text = $text.Replace($mutant[2], $mutant[3])
    if ($mutant[0] -eq 'unrepresented-system') {
        $guard = 'if (candidate != systems[0] && candidate != systems[1] && candidate != systems[2])'
        if (!$text.Contains($guard)) { throw 'Redundant system membership guard absent' }
        $text = $text.Replace($guard, 'if (false)')
    }
    if ($mutant[0] -eq 'sender-infinite-clock') {
        $guard = '!CannonbalrogSmokeWire.Finite(capturedAt)'
        if (!$text.Contains($guard)) { throw 'Redundant captured clock guard absent' }
        $text = $text.Replace($guard, 'float.IsNaN(capturedAt)')
    }
    $text | Set-Content -LiteralPath $path -Encoding utf8
    $sources = @($caseSources)
    $sources[[array]::IndexOf($caseIndices, $index)] = $path
    $result = Invoke-Case $mutant[0] $sources
    if ($result.exit -ne 1 -or $result.checks -ne $baseline.checks -or
        $result.failures -le 0 -or $result.text.Contains('UNEXPECTED') -or
        !$result.text.Contains('FAIL ' + $mutant[4])) {
        throw "Mutation not caught completely: $($mutant[0])`n$($result.text)"
    }
    Write-Host "MUTATION-CAUGHT $($mutant[0])"
    $result | Select-Object name, exit, checks, failures
}
foreach ($input in $manifest) {
    if ((Get-FileHash -LiteralPath $input.source).Hash -ne $input.sha256 -or
        (Get-FileHash -LiteralPath $input.snapshot).Hash -ne $input.sha256) {
        throw "Smoke source changed during verification: $($input.source)"
    }
}
foreach ($input in $apiInputs) {
    if ((Get-FileHash -LiteralPath $input.source).Hash -ne $input.sha256) {
        throw "Smoke API assembly changed during verification: $($input.source)"
    }
}
[pscustomobject]@{ status='PASS'; checks=$baseline.checks; mutants=@($results);
    integrationChecks=$integrationChecks;
    realApiCompile=$true; nativeUnityExecution=$false; productBuilt=$false;
    formalPluginDeployed=$false } | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
"CANNONBALROG-SMOKE-EVIDENCE $out"
