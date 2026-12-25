#requires -Version 7.0
# Strict C# 5. Real producer, model gates, wire, frame reader, receiver model and silence clock.
# Unity, template catalog, capture setup and lossless synchronous transport are fixtures.
param([switch]$R15Producer)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'PlayerShotProductionFixture.ps1') -Model `
    -Protocol 'EtgMultiplayerProtocol.cs' -Recovery 'EtgMultiplayerReconnect.cs' `
    -NetworkUnits 'EtgMultiplayerProjectileWire.cs','PlayerShotShapeWire.cs','EtgMultiplayerCompatShotShellWire.cs'
$r15 = Read 'etg-test-lab/offline/Gameplay/test_r15_c_playershotproducti.ps1'
if ($R15Producer) {
    $lines = git --no-optional-locks --no-lazy-fetch -C $root show --no-ext-diff --no-textconv 'c857d2bd:src/EtgMultiplayerPlayerShotProduction.cs'
    if ($LASTEXITCODE) { throw 'R15C source unavailable' }
    $start = 'if (!entry.ended && entry.modelLinear)'
    $stop = 'return (!entry.ended || now < entry.replayUntil)'
    $legacy = Slice (Member ($lines -join "`n") 'private static bool PlayerShotTargetDue(') $start $stop
    $current = Slice (Member $production 'private static bool PlayerShotTargetDue(') $start $stop
    $production = $production.Replace($current, $legacy.Replace('PlayerShotSendDecision.', 'Port.'))
    Write-Host 'NEGATIVE CONTROL: c857d2bd model delivery predicate'
}
$cs += Slice $shots 'private sealed class PlayerShotsState' 'private readonly PlayerShotLifecycleCountersCore'
$cs += Slice $shots 'private bool PlayerShotModelModuleCharged(' 'private void PlayerShotModelDiagLog('
$cs += Member $shots 'private Projectile ResolvePlayerShotPrefab('
$cs += Member $shots 'private static void ReadPlayerShotFrame('

# Reuse only C# setup text, never execute R15C or include its always-false model gate.
$cs += Slice $r15 'internal sealed partial class Peer {' 'Projectile ResolvePlayerShotPrefab('
$capture = Slice $r15 'static void Check(' 'const int N ='
$cs += $capture.Replace('CaptureLocalPlayerShot(p);','p.specRigidbody.Velocity = new Vector2(0, 2); CaptureLocalPlayerShot(p);').Replace(
    'e.local.frame.kind = 1;', 'e.local.frame.kind = 1; e.local.frame.template = 38;')
$cs += @'
        static readonly Gun catalog = new Gun { PickupObjectId = 38 };
        static Gun ResolveWireGun(ushort id) { return id == catalog.PickupObjectId ? catalog : null; }

        const int N = 1024, Warm = 5000;
        static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        readonly byte[] decoded = new byte[PlayerShotProductionBatchCapacity];
        readonly bool[] expired = new bool[3*N];
        readonly PlayerShot[] replicas = new PlayerShot[3*N];
        readonly int[] last = new int[3*N], worst = new int[3];
        int frame, packets, rows, maxBirth, overduePairs, firstSlot, blocked;
        uint previousSequence;
        long wireBytes, totalPackets;
        float y;

        SendResult TrySendTo(byte[] packet, PeerHandle target) {
            int slot = target.id - 100;
            if (++packets == 1) firstSlot = slot;
            Check(packets <= 12 && slot >= 1 && slot <= 3 && shotCapture.playerShotWindowScratch.Count <= 256, "budget/slot");
            if (slot == blocked) return SendResult.WouldBlock;
            WireEnvelope env; string reason;
            Check(EnvelopeCodec.TryRead(packet, packet.Length, out env, out reason) && packet.Length <= 1200
                && env.OriginBindingId == localBinding && env.SessionEpoch == sessionEpoch
                && env.Floor == hostFloorCounter && env.WireSessionId == wireSessionId, "envelope");
            int length = env.InnerLength;
            if (ShotRecordLayout.IsPacked(packet, MsgPlayerShots)) {
                Check(ShotRecordLayout.IsComplete(packet, MsgPlayerShots), "packed shape");
                ShotRecordLayout.ExpandInto(packet, MsgPlayerShots, decoded);
                length = ShotRecordLayout.ExpandedLength(packet, MsgPlayerShots);
            } else Buffer.BlockCopy(packet, env.InnerOffset, decoded, 0, length);
            uint seq = BitConverter.ToUInt32(decoded, 8), ms = BitConverter.ToUInt32(decoded, 20);
            Check(IsCompletePlayerShotPacket(decoded, false, 0, length) && decoded[5] == 0
                && seq > previousSequence && ms == SourceMillisNow(), "stale header");
            previousSequence = seq;
            totalPackets++; wireBytes += packet.Length; rows += decoded[6];
            for (int i = 0; i < decoded[6]; i++) {
                int at = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                int id = BitConverter.ToInt32(decoded, at);
                Check(id >= 1 && id <= N, "id");
                int index = (slot - 1) * N + id - 1;
                var shot = replicas[index];
                bool existing = last[index] != 0;
                if (existing) {
                    Check(frame > last[index], "duplicate delivery");
                    worst[slot-1] = Math.Max(worst[slot-1], frame - last[index]);
                } else maxBirth = Math.Max(maxBirth, frame - 1);
                last[index] = frame;
                float sample = SourceClock.ToSeconds(ms);
                ReadPlayerShotFrame(decoded, at, shot, seq, 0, Time.unscaledTime, ms, sample);
                UpdateTeammateShotModel(shot, existing, sample);
                Check(shot.frame.position.x == id && shot.frame.position.y == y && shot.frame.velocity.y == 2
                    && shot.frame.silence == 0 && shot.modelEligible && (!existing || shot.modelLinear), "stale/non-model");
            }
            return SendResult.Sent;
        }

        void Step(int fps) {
            Time.unscaledTime = (float)(11.0 + frame / (double)fps);
            Time.frameCount = ++frame;
            BraveTime.DeltaTime = 1f / fps;
            y = 2f + 2f * (Time.unscaledTime - 11f);
            foreach (var shot in localPlayerShots.Values) shot.frame.projectile.sprite.transform.position.y = y;
            packets = rows = firstSlot = 0;
            TickPlayerShotProduction(BraveTime.DeltaTime);
            Check(rows <= 240 && playerShotProductionSendFailures == 0 && logs == 0, "budget or decoder failure");
            for (int i = 0; i < replicas.Length; i++) {
                if (last[i] == 0) continue;
                var shot = replicas[i];
                // Observe first expiry per pair without deleting it, so we can measure the next actual gap.
                if (shot.frame.AdvanceSilence(BraveTime.DeltaTime, Time.frameCount) > 0.75f && !expired[i]) {
                    expired[i] = true;
                    overduePairs++;
                }
            }
        }
        static EtgMultiplayerPlugin Setup(int count) {
            var h = Host(); h.Seed(count);
            for (int i = 0; i < h.replicas.Length; i++)
                h.replicas[i] = new PlayerShot { frame = new NetworkProjectile() };
            return h;
        }
        static void Stress(int fps, int frames) {
            var h = Setup(N);
            for (int i = 0; i < 128; i++) h.Step(fps);
            long packetsBefore = h.totalPackets, bytesBefore = h.wireBytes, before = Allocated();
            for (int i = 0; i < frames; i++) h.Step(fps);
            long bytes = Allocated() - before;
            int minSamples = int.MaxValue;
            foreach (var e in h.playerShotProduction.Values) {
                Check(e.modelLinear && !e.modelPending && e.TargetCount == 3, "model admission");
                for (int i = 0; i < 3; i++) {
                    var target = e.GetTarget(i);
                    int index = (target.slot - 1) * N + (int)e.id - 1;
                    Check(target.birthSent && target.lastFrameSentAt == h.replicas[index].frame.lastPacket, "recipient credit");
                }
            }
            for (int i = 0; i < h.replicas.Length; i++) {
                Check(h.replicas[i].modelLinear, "receiver model coverage");
                minSamples = Math.Min(minSamples, h.replicas[i].modelSamples);
                h.worst[i/N] = Math.Max(h.worst[i/N], h.frame - h.last[i]);
            }
            Check(h.playerShotProduction.Count == N && h.playerShotModelCreated == N
                && h.playerShotModelDemotions == 0 && h.playerShotModelKeepalives > 0
                && h.playerShotModelCorrectionsPosition == 0 && minSamples > 2, "not steady linear");
            double ms = 1000.0 / fps;
            int max = Math.Max(h.worst[0], Math.Max(h.worst[1], h.worst[2]));
            Console.WriteLine("MODEL fps={0} ids=1024 slots=3 warm={1} minSamples={2} firstMs={3:F2} maxGapMs={4:F2}/{5:F2}/{6:F2} overduePairs={7} packets={8} wireBytes={9} allocatedBytes={10}",
                fps, frames, minSamples, h.maxBirth*ms, h.worst[0]*ms, h.worst[1]*ms, h.worst[2]*ms,
                h.overduePairs, h.totalPackets-packetsBefore, h.wireBytes-bytesBefore, bytes);
            Check(bytes == 0, "warm allocations");
            if (fps == 17) {
                // Only 12 whole frame intervals per 750 ms at 17 FPS: 12 * 240 < 3072 rows.
                Check(max == 13 && h.overduePairs > 0, "expected throughput limit");
                Console.WriteLine("LIMIT 17fps: 2880/3072 rows in 750ms; deadline infeasible");
            } else Check(h.overduePairs == 0 && max <= 13 && max*ms < 750 && h.maxBirth*ms < 750, "lease missed");
        }

        static void IndependentRetry() {
            var h = Setup(1);
            for (int i = 0; i < 20; i++) h.Step(20);
            var e = h.playerShotProductionHead;
            float prior = e.GetTarget(2).lastFrameSentAt;
            h.blocked = 3;
            for (int i = 0; i < 9 && h.playerShotProductionWouldBlock == 0; i++) h.Step(20);
            float shared = e.modelLastSentAt;
            Check(h.playerShotProductionWouldBlock == 1 && e.GetTarget(2).lastFrameSentAt == prior
                && shared > prior && e.GetTarget(0).lastFrameSentAt == shared, "false renewal");
            h.blocked = 0;
            for (int i = 0; i < 3 && e.GetTarget(2).lastFrameSentAt == prior; i++) h.Step(20);
            Check(h.packets == 1 && h.firstSlot == 3 && e.sendDecision == (byte)PlayerShotSendDecision.None
                && e.GetTarget(2).lastFrameSentAt > shared && e.GetTarget(0).lastFrameSentAt == shared
                && e.GetTarget(1).lastFrameSentAt == shared && h.overduePairs == 0, "retry starved");
            Console.WriteLine("PASS WouldBlock: no false renewal; independent retry with shared decision=None");
        }
        static void SilenceClock() {
            var replica = new NetworkProjectile();
            Check(replica.AdvanceSilence(.75f, 1) == .75f && replica.AdvanceSilence(.1f, 1) == .75f,
                "duplicate silence tick");
            Check(replica.AdvanceSilence(0f, 2) == .75f && replica.AdvanceSilence(.01f, 3) > .75f,
                "paused or overdue silence");
        }
        public static int Run() {
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 415
                && PlayerShotProductionScanBudget == 256 && PlayerShotSendBudget == 12 && Warm >= 5000, "contract");
            catalog.DefaultModule.projectiles.Add(new Projectile());
            int checks = 0, failures = 0;
            foreach (Action test in new Action[] { SilenceClock, delegate { Stress(20, Warm); }, IndependentRetry,
                    delegate { Stress(18, 360); }, delegate { Stress(17, 340); } }) {
                checks++;
                try { test(); } catch (Exception e) { failures++; Console.WriteLine("FAIL " + e.Message); }
            }
            Console.WriteLine("R18B checks={0} failures={1} wire={2} compat={3} unity=false transport=fixture",
                checks, failures, WireProtocol.Revision, WireProtocol.CompatibilityRevision);
            return failures;
        }
    }
}
'@
Invoke-ShotFixture 'R18B'
