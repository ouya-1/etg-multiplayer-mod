#requires -Version 7.0
# Real producer + wire + recovery predicate; Unity, non-model eligibility and transport are fixtures.
param([switch]$Head)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'PlayerShotProductionFixture.ps1') -HeadProducer:$Head `
    -Protocol 'EtgMultiplayerProtocol.cs' -Recovery 'EtgMultiplayerReconnect.cs' `
    -NetworkUnits 'EtgMultiplayerProjectileWire.cs','PlayerShotShapeWire.cs','EtgMultiplayerCompatShotShellWire.cs'
$cs += @'
        internal sealed partial class Peer { public bool playerShotShell = true, associatedMeshes; }
        static class PlayerShotModel { public static bool Legacy, Diag; }
        static class Color { public static Color32 white; }
        readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>(PlayerShotLocalCapacity);
        bool recoveryRuntimeEnabled = true, clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, verboseLogs;
        float sinceLastRx;
        uint playerShotSequence;
        long playerShotFramesSent, playerShotEndsSent;
        void ShotDropLog(string label, string reason) { logs++; }
        void LogBoth(string text) { logs++; }
        Projectile ResolvePlayerShotPrefab(NetworkProjectile frame) { return null; }
        static bool PlayerShotHasBounceModifier(Projectile p) { return false; }
        bool PlayerShotModelEligible(NetworkProjectile n, Projectile p, Projectile q) { return false; }

        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException(message);
        }
        void CaptureLocalPlayerShot(Projectile p) {
            PlayerShotProductionContext context;
            if (!BeginPlayerShotCapture(p, out context)) return;
            try {
                uint id = playerShotLifecycleCounters.AllocateShotId();
                var e = productionPool.Reserve(PlayerShotKey(context.slot, id), true);
                var ticket = e.Ticket;
                try {
                    e.local.ownerLease = localPlayerShotOwner;
                    e.local.frame.id = id; e.local.frame.kind = 1;
                    e.local.frame.projectile = p;
                    ReadLocalPlayerShot(e.local);
                    Check(RegisterPlayerShotProduction(e, context), "publish");
                } finally {
                    productionPool.AbortReserved(ticket);
                    productionPool.Unpin(ticket);
                }
            } finally { shotCapture.Exit(); }
        }
        void Seed(int count) {
            Time.unscaledTime = 10f;
            for (int i = 0; i < count; i++) {
                if (i % 128 == 0) Time.unscaledTime += .051f;
                AddOne();
            }
            Check(localPlayerShots.Count == count, "capture");
        }
        void AddOne() {
            var p = new Projectile { Owner = GameManager.Instance.PrimaryPlayer };
            p.sprite.transform.position = new Vector3(playerShotLifecycleCounters.CurrentId + 1, 2, 3);
            CaptureLocalPlayerShot(p);
        }

        const int N = 1024, Warm = 5000;
        static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        readonly int[] last = new int[3*N], repeats = new int[3*N], lastTick = new int[3*N];
        readonly byte[] expanded = new byte[PlayerShotProductionBatchCapacity];
        readonly int[] worst = new int[3];
        int frame, tick, packets, rows, firstSlot, blocked, maxBirth, maxTicks;
        bool clearOnSend;
        uint previousSequence;
        SendResult TrySendTo(byte[] packet, PeerHandle target) {
            int slot = target.id - 100;
            if (++packets == 1) { firstSlot = slot; tick++; }
            Check(packets <= 12 && slot >= 1 && slot <= 3 && shotCapture.playerShotWindowScratch.Count <= 256, "budget/slot");
            if (clearOnSend) {
                TickPlayerShotProduction(0);
                ClearPlayerShotProduction();
                return SendResult.Sent;
            }
            if (slot == blocked) return SendResult.WouldBlock;
            WireEnvelope envelope; string reason;
            Check(EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out reason) && packet.Length <= 1200
                && envelope.OriginBindingId == localBinding && envelope.SessionEpoch == sessionEpoch
                && envelope.Floor == hostFloorCounter && envelope.WireSessionId == wireSessionId, "envelope");
            int length = envelope.InnerLength;
            if (ShotRecordLayout.IsPacked(packet, MsgPlayerShots)) {
                Check(ShotRecordLayout.IsComplete(packet, MsgPlayerShots), "packed shape");
                ShotRecordLayout.ExpandInto(packet, MsgPlayerShots, expanded);
                length = ShotRecordLayout.ExpandedLength(packet, MsgPlayerShots);
            } else Buffer.BlockCopy(packet, envelope.InnerOffset, expanded, 0, length);
            uint seq = BitConverter.ToUInt32(expanded, 8);
            Check(IsCompletePlayerShotPacket(expanded, false, 0, length) && expanded[5] == 0
                && seq > previousSequence && BitConverter.ToUInt32(expanded, 20) == SourceMillisNow(), "stale header");
            previousSequence = seq;
            rows += expanded[6];
            for (int i = 0; i < expanded[6]; i++) {
                int at = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                int id = BitConverter.ToInt32(expanded, at);
                Check(id >= 1 && id <= N && BitConverter.ToSingle(expanded, at + 12) == id, "payload");
                int index = (slot - 1) * N + id - 1;
                if (last[index] != 0) {
                    Check(last[index] < frame, "duplicate");
                    worst[slot-1] = Math.Max(worst[slot-1], frame - last[index]);
                    maxTicks = Math.Max(maxTicks, tick - lastTick[index]);
                    repeats[index]++;
                } else maxBirth = Math.Max(maxBirth, frame);
                last[index] = frame; lastTick[index] = tick;
            }
            return SendResult.Sent;
        }
        void Render(int fps) {
            Time.unscaledTime = (float)(11.0 + frame / (double)fps);
            ++frame;
            packets = rows = 0;
            TickPlayerShotProduction(1f / fps);
            Check(rows <= 240 && playerShotProductionSendFailures == 0 && logs == 0, "datagram/decoder failure");
        }
        static void Stress(int fps, int frames) {
            var host = Host();
            host.Seed(N);
            for (int i = 0; i < 128; i++) host.Render(fps);
            int ticksBefore = host.tick;
            long bytes = Allocated();
            for (int i = 0; i < frames; i++) host.Render(fps);
            bytes = Allocated() - bytes;
            int minRepeats = int.MaxValue;
            for (int i = 0; i < host.last.Length; i++) {
                int slot = i / N;
                minRepeats = Math.Min(minRepeats, host.repeats[i]);
                host.worst[slot] = Math.Max(host.worst[slot], host.frame - host.last[i]);
            }
            int worst = Math.Max(host.worst[0], Math.Max(host.worst[1], host.worst[2]));
            Console.WriteLine("HOST fps={0} frames={1} ticks={2} slots=3 ids=1024 minRepeats={3} firstMaxMs={4:F2} maxGapTicks={5} maxGapMs={6:F2}/{7:F2}/{8:F2} allocatedBytes={9}",
                fps, frames, host.tick - ticksBefore, minRepeats, (host.maxBirth-1)*1000.0/fps, host.maxTicks,
                host.worst[0]*1000.0/fps, host.worst[1]*1000.0/fps, host.worst[2]*1000.0/fps, bytes);
            Check(host.playerShotProduction.Count == N && minRepeats > 1 && bytes == 0, "coverage or GC");
            Check(host.tick - ticksBefore >= (long)frames * Math.Min(fps,20) / fps - 1, "lost cadence");
            Check(host.tick - ticksBefore <= (long)frames * Math.Min(fps,20) / fps + 1, "extra ticks");
            Check(host.maxTicks <= 13, "fan-out exceeds 13 ticks");
            int available = fps * 750 / 1000;
            if (available * 12 * 20 < host.last.Length) {
                Console.WriteLine("LIMIT fps={0}: {1} rows in 750ms < {2} required; deadline not achievable",
                    fps, available * 12 * 20, host.last.Length);
                Check(worst == 13, "did not reach capacity bound");
            } else Check(worst * 1000 < fps * 750 && (host.maxBirth-1) * 1000 < fps * 750, "lease missed");
        }
        static void Staggered() {
            // Never assume all 80 oldest candidates belong to the very same send time.
            var host = Host();
            for (int i = 0; i < 1024; i++) {
                if ((i % 6) == 0 && host.localPlayerShots.Count < N) {
                    Time.unscaledTime = (float)(11.0 + i / 60.0);
                    int add = Math.Min(37, N - host.localPlayerShots.Count);
                    for (int j = 0; j < add; j++) host.AddOne();
                }
                host.Render(60);
            }
            Check(host.localPlayerShots.Count == N, "ramp-up");
            for (int i = 0; i < host.last.Length; i++)
                Check(host.repeats[i] > 1 && host.frame - host.last[i] < 45, "staggered coverage/tail");
            int worst = Math.Max(host.worst[0], Math.Max(host.worst[1], host.worst[2]));
            Console.WriteLine("STAGGER burst=37 fps=60 maxGapTicks={0} maxGapMs={1:F2}", host.maxTicks, worst*1000.0/60);
            Check(worst < 45, "staggered lease missed");
        }
        static void RetryAndClear() {
            var host = Host(); host.Seed(1);
            host.Render(20);
            int prior = host.packets;
            host.TickPlayerShotProduction(1f);
            Check(prior == 3 && host.packets == prior, "same-clock refill");
            host.blocked = 3; host.Render(20);
            var entry = host.playerShotProductionHead;
            Check(entry.GetTarget(2).sentVersion < entry.version && entry.GetTarget(0).sentVersion == entry.version
                && host.playerShotProductionWouldBlock == 1, "would-block credit");
            host.blocked = 0; host.Render(20);
            Check(host.firstSlot == 3 && entry.GetTarget(2).sentVersion == entry.version, "last success priority");

            host = Host(); host.Seed(N); host.Render(20);
            var cursor = host.shotCapture.playerShotProductionCursor;
            host.TickPlayerShotProduction(1f);
            Check(host.shotCapture.playerShotProductionCursor == cursor && host.packets == 12, "crowded same-clock refill");
            var carried = host.playerShotProduction[PlayerShotKey(0, 81)];
            Check(!carried.GetTarget(0).birthSent, "first window");
            carried.local.frame.projectile.sprite.transform.position = new Vector3(81, 3, 3);
            host.Render(20);
            Check(carried.GetTarget(2).birthSent && carried.local.frame.position.y == 3
                && carried.sampleMillis == SourceMillisNow(), "no fresh cross-window delivery");
            host.clearOnSend = true;
            host.Render(20);
            Check(host.packets == 1 && host.playerShotProduction.Count == 0 && host.shotCapture.playerShotWindowScratch.Count == 0
                && host.productionPool.freeLocalShots.Count == N && host.productionPool.detachedEntries == 0, "reentrant clear");
            Console.WriteLine("PASS priority / WouldBlock / same clock / fresh continuation / reentrant clear");
        }
        static void Recovery() {
            var client = SeparateClient(true);
            client.sinceLastRx = 2f;
            client.Seed(2);
            var old = client.playerShotProductionContext;
            client.ForgetLocalPlayerShot(client.playerShotProductionHead.Local.frame.projectile);
            Check(old.replayEntries.Count == 1, "replay setup");
            client.sinceLastRx = 2.01f;
            client.TickPlayerShotProduction(0f);
            Check(client.playerShotProductionContext == null && old.replayEntries.Count == 0
                && client.playerShotProduction.Count == 0 && client.localPlayerShots.Count == 0
                && client.productionPool.freeLocalShots.Count == N && client.pendingPlayerShotEnds.Count == 0
                && client.pendingPlayerShotReplays.Count == 0, "stale recovery state");
            var physical = client.peers[client.manualPeer];
            var identity = client.remotePlayers[0];
            long total = 0;
            for (int reason = 0; reason < 7; reason++) {
                client.sinceLastRx = reason == 0 ? 2.01f : 0f;
                client.clientTransportReady = reason != 1;
                identity.identityAdmitted = reason != 2;
                physical.recoveryRequired = reason == 3;
                physical.transportRecoveryPending = reason == 4;
                client.localBinding = reason == 5 ? 0u : 11u;
                client.clientHostResumeRequired = reason == 6;
                long before = Allocated();
                for (int i = 0; i < Warm; i++) {
                    Time.unscaledTime += 1f/60f;
                    client.TickPlayerShotProduction(1f/60f);
                    Check(client.playerShotProductionContext == null, "blocked context");
                }
                long delta = Allocated() - before;
                if (reason == 0) Console.WriteLine("SILENCE frames={0} allocatedBytes={1}", Warm, delta);
                total += delta;
            }
            client.clientHostResumeRequired = false;
            Check(client.shotCapture.PreparePlayerShotProduction(new PlayerShotProductionPort(client)) && client.playerShotLifecycleCounters.CurrentId == 2
                && client.playerShotProductionContext != old && client.packets == 0 && client.logs == 0, "recovery resume");
            Console.WriteLine("RECOVERY states=7 frames={0} allocatedBytes={1}", 7 * Warm, total);
            Check(total == 0, "blocked allocation");
        }
        public static int Run() {
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 415
                && PlayerShotProductionScanBudget == 256 && PlayerShotSendBudget == 12, "protocol/budget");
            int failures = 0, checks = 0;
            foreach (int fps in new int[] {20, 60, 30, 45, 59, 120, 144, 19, 18, 17}) {
                checks++;
                try { Stress(fps, fps == 20 ? Warm : fps * 12); }
                catch (Exception e) { failures++; Console.WriteLine("FAIL fps=" + fps + ": " + e.Message); }
            }
            foreach (Action test in new Action[] { Staggered, RetryAndClear, Recovery }) {
                checks++;
                try { test(); } catch (Exception e) { failures++; Console.WriteLine("FAIL " + e); }
            }
            Console.WriteLine("R15C checks={0} failures={1} wire={2} compat={3} unity=false transport=fixture",
                checks, failures, WireProtocol.Revision, WireProtocol.CompatibilityRevision);
            return failures;
        }
    }
}
'@
Invoke-ShotFixture 'R15C'
