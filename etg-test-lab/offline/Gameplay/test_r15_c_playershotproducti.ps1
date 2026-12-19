#requires -Version 7.0
# Real producer + wire + recovery predicate; Unity, non-model eligibility and transport are fixtures.
param([switch]$Head)
$ErrorActionPreference = 'Stop'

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

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Read([string]$file) {
    $path = if ([IO.Path]::GetDirectoryName($file)) { Join-Path $root $file } else { Resolve-EtgmSrc $root $file }
    [IO.File]::ReadAllText($path).Replace([string][char]13, '')
}
function Slice($source, $start, $stop) {
    $a = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $source.IndexOf($stop, $a + $start.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $stop" }
    $source.Substring($a, $b - $a)
}
function Member($source, $start) {
    (Slice $source $start ([char]10 + '        }')) + [char]10 + '        }' + [char]10
}
$s = Read 'EtgMultiplayerPlayerShots.cs'
$mod = Read 'EtgMultiplayerMod.cs'
$l = Read 'EtgMultiplayerPlayerShotLease.cs'
$r = Read 'EtgMultiplayerReconnect.cs'
$wire = Read 'EtgMultiplayerProtocol.cs'
$stub = Read 'etg-test-lab/offline/Gameplay/PlayerShotProductionTests.cs'
$clock = Read 'EtgMultiplayerProjectileMotion.cs'
$production = Read 'EtgMultiplayerPlayerShotProduction.cs'
if ($Head) {
    $lines = git --no-optional-locks -C $root show (Resolve-EtgmGitSrc $root 'HEAD' 'EtgMultiplayerPlayerShotProduction.cs')
    if ($LASTEXITCODE) { throw 'HEAD unavailable' }
    $production = $lines -join [char]10
}
if (!$s.Contains('AdvanceSilence(BraveTime.DeltaTime, Time.frameCount) > 0.75f')) { throw 'Review receiver timeout' }
$cs = 'using System.Text;' + [char]10 + (Slice $stub 'using System;' 'private SendResult TrySendTo(')
$cs = $cs.Replace('ClientRecoveryBlocked, clientTransportReady', 'clientTransportReady')
$cs = $cs.Replace('float unscaledTime =', 'float timeScale = 1f, unscaledTime =')
$cs += Slice $stub 'private static Peer Member(' 'private static Projectile Shot('
$cs += Member $r 'private bool ClientRecoveryBlocked'
$cs += Slice $s 'private const byte MsgPlayerShots' 'private void MarkTeammateShotEnded('
$cs += (Slice $mod 'private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery' ';') + ';' + [char]10
$cs += Slice $s 'private const float PlayerShotReplayWindow' 'private float playerShotModelDiagAt'
$cs += Slice $s 'private const float PlayerShotModelKeepaliveSeconds' 'private static class PlayerShotModel'
$cs += Slice $s 'private enum PlayerShotSendDecision' 'private static readonly Dictionary<Type, System.Reflection.FieldInfo> playerShotOverrideMotionFields'
foreach ($m in @('private static ulong PlayerShotKey(', 'private static tk2dBaseSprite PlayerShotSprite(',
    'private static void ReadLocalPlayerShot(', 'private byte[] BuildPlayerShotPacket(', 'private void ForgetLocalPlayerShot(',
    'private static float PlayerShotNonModelInterval(')) { $cs += Member $s $m }
$cs += Slice $l 'private const int PlayerShotHeaderSize' 'private bool TryPlayerShotOwner('
$cs += Slice $l 'private bool PrepareLocalPlayerShotOwner(' 'private const int SourceClockTraceCapacity'
$cs += @'
        private sealed partial class Peer { public bool playerShotShell = true; }
        static class PlayerShotModel { public static bool Legacy, Diag; }
        static class AllocA1Pilot { public const int PlayerShotWireBit = 16; public static bool Legacy(int _) { return false; } }
        static class CompatShotShell {
            public const byte Kind = 5, ChargedArt = 32;
            public static byte ArtKind(byte kind, ushort template, byte flags) { return 1; }
        }
        static class Color { public static Color32 white; }
        sealed class PlayerShot {
            public NetworkProjectile frame;
            public PlayerShotOwnerLease ownerLease;
            public ulong productionLease;
            public Color32 color;
            public bool shell;
            public float height, replayUntil;
        }
        readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>(PlayerShotLocalCapacity);
        bool recoveryRuntimeEnabled = true, clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, verboseLogs;
        float playerShotTimer, sinceLastRx;
        uint nextPlayerShotId, playerShotSequence;
        long playerShotFramesSent, playerShotEndsSent;
        static void ResetTeammateShot(PlayerShot shot, PlayerShotOwnerLease owner, int clock, bool local) {
            shot.productionLease = 0; shot.ownerLease = owner; shot.frame.projectile = null; shot.frame.flags = 0;
        }
        void ShotDropLog(string label, string reason) { logs++; }
        void LogBoth(string text) { logs++; }
        Projectile ResolvePlayerShotPrefab(NetworkProjectile frame) { return null; }
        bool PlayerShotHasBounceModifier(Projectile p) { return false; }
        bool PlayerShotModelEligible(NetworkProjectile n, Projectile p, Projectile q) { return false; }

        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException(message);
        }
        void CaptureLocalPlayerShot(Projectile p) {
            PlayerShotProductionContext context;
            if (!BeginPlayerShotCapture(p, out context)) return;
            try {
                uint id = ++nextPlayerShotId;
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
            } finally { playerShotCaptureActive = false; }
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
            p.sprite.transform.position = new Vector3(nextPlayerShotId + 1, 2, 3);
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
            Check(packets <= 12 && slot >= 1 && slot <= 3 && playerShotWindowScratch.Count <= 256, "budget/slot");
            if (clearOnSend) {
                TickPlayerShotProduction(0);
                ClearPlayerShotProduction();
                return SendResult.Sent;
            }
            if (slot == blocked) return SendResult.WouldBlock;
            WireEnvelope envelope; string reason;
            Check(EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out reason)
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
            var cursor = host.playerShotProductionCursor;
            host.TickPlayerShotProduction(1f);
            Check(host.playerShotProductionCursor == cursor && host.packets == 12, "crowded same-clock refill");
            var carried = host.playerShotProduction[PlayerShotKey(0, 81)];
            Check(!carried.GetTarget(0).birthSent, "first window");
            carried.local.frame.projectile.sprite.transform.position = new Vector3(81, 3, 3);
            host.Render(20);
            Check(carried.GetTarget(2).birthSent && carried.local.frame.position.y == 3
                && carried.sampleMillis == SourceMillisNow(), "no fresh cross-window delivery");
            host.clearOnSend = true;
            host.Render(20);
            Check(host.packets == 1 && host.playerShotProduction.Count == 0 && host.playerShotWindowScratch.Count == 0
                && host.productionPool.freeLocalShots.Count == N && host.productionPool.detachedEntries == 0, "reentrant clear");
            Console.WriteLine("PASS priority / WouldBlock / same clock / fresh continuation / reentrant clear");
        }
        static void Recovery() {
            var client = SeparateClient(true);
            client.sinceLastRx = 2f;
            client.Seed(2);
            var old = client.playerShotProductionContext;
            client.ForgetLocalPlayerShot(client.playerShotProductionHead.local.frame.projectile);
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
            Check(client.PreparePlayerShotProduction() && client.nextPlayerShotId == 2
                && client.playerShotProductionContext != old && client.packets == 0 && client.logs == 0, "recovery resume");
            Console.WriteLine("RECOVERY states=7 frames={0} allocatedBytes={1}", 7 * Warm, total);
            Check(total == 0, "blocked allocation");
        }
        public static int Run() {
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 403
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
    static class SourceClock {
'@
$cs += [char]10 + (Member $clock 'internal static uint ToMillis(') + (Member $clock 'internal static float ToSeconds(')
$cs += '}}' + [char]10
$cs += Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey'
$cs += (Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}' + [char]10
$cs += $production.Substring($production.IndexOf('namespace EtgMultiplayer'))

# Compile the exact C# 5 source with Framework csc; run the assembly in PowerShell 7 for the per-thread counter.
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r15c-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $dir 'Fixture.cs'
$dll = Join-Path $dir 'Fixture.dll'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
try {
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($source, $cs, [Text.UTF8Encoding]::new($true))
    & $csc /nologo /langversion:5 /utf8output /target:library /optimize+ '/nowarn:0649,0414,0169' "/out:$dll" $source (Resolve-EtgmSrc $root 'EtgMultiplayerProjectileWire.cs')
    if ($LASTEXITCODE) { throw "csc exit $LASTEXITCODE" }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $type = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    $failures = $type::Run()
    if ($failures) { throw "R15C failures=$failures" }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    if ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'scratch replaced' }
    foreach ($item in @($source, $dll)) {
        if ([IO.File]::Exists($item)) { [IO.File]::Delete($item) }
    }
    [IO.Directory]::Delete($dir)
}
