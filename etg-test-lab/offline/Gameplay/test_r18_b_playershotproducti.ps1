#requires -Version 7.0
# Strict C# 5. Real producer, model gates, wire, frame reader, receiver model and silence clock.
# Unity, template catalog, capture setup and lossless synchronous transport are fixtures.
param([switch]$R15Producer) # Optional negative control; the old producer should fail this test.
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
    if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link: $file" }
    [IO.File]::ReadAllText($path).Replace([string][char]13,'')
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
$net = Read 'EtgMultiplayerProjectiles.cs'
$wire = Read 'EtgMultiplayerProtocol.cs'
$stub = Read 'etg-test-lab/offline/Gameplay/PlayerShotProductionTests.cs'
$r15 = Read 'etg-test-lab/offline/Gameplay/test_r15_c_playershotproducti.ps1'
$producer = Read 'EtgMultiplayerPlayerShotProduction.cs'
if ($R15Producer) {
    $env:GIT_NO_LAZY_FETCH = '1'
    $lines = git --no-optional-locks -C $root show (Resolve-EtgmGitSrc $root 'c857d2bd' 'EtgMultiplayerPlayerShotProduction.cs')
    if ($LASTEXITCODE) { throw 'R15C source unavailable' }
    $producer = $lines -join [char]10
    Write-Host 'NEGATIVE CONTROL: c857d2bd producer'
}
if (!$s.Contains('shot.frame.AdvanceSilence(BraveTime.DeltaTime, Time.frameCount) > 0.75f')) { throw 'Review receiver deadline' }

$cs = 'using System.Text;' + [char]10 + (Slice $stub 'using System;' 'private SendResult TrySendTo(')
$cs = $cs.Replace('float unscaledTime =', 'float timeScale = 1f, unscaledTime =')
$cs = $cs.Replace('public class Projectile : Component' + [char]10 + '{',
    'public class Projectile : Component { public void GetComponents<T>(List<T> output) { output.Clear(); }')
$cs = $cs.Replace('public CoreDamageTypes damageTypes;', 'public CoreDamageTypes damageTypes;' +
    (Slice $net 'public float silence;' 'public bool relocateFrame;'))
$cs += Slice $stub 'private static Peer Member(' 'private static Projectile Shot('
$cs += Slice $s 'private const byte MsgPlayerShots' 'private void MarkTeammateShotEnded('
$cs += (Slice $mod 'private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery' ';') + ';' + [char]10
$cs += Slice $s 'private const float PlayerShotReplayWindow' 'private float playerShotModelDiagAt'
$cs += Slice $s 'private const float PlayerShotModelKeepaliveSeconds' 'private static class PlayerShotModel'
$cs += Slice $s 'private enum PlayerShotSendDecision' 'private void PlayerShotModelDiagLog('
$cs += Slice $s 'private static ulong PlayerShotKey(' 'private NetworkProjectile DescribeGunShot('
foreach ($method in @('private Projectile ResolvePlayerShotPrefab(', 'private static void ReadLocalPlayerShot(',
    'private byte[] BuildPlayerShotPacket(', 'private void ForgetLocalPlayerShot(', 'private static void ReadPlayerShotFrame(')) {
    $cs += Member $s $method
}
$cs += Slice $l 'private const int PlayerShotHeaderSize' 'private bool TryPlayerShotOwner('
$cs += Slice $l 'private bool PrepareLocalPlayerShotOwner(' 'private const int SourceClockTraceCapacity'

# Reuse only C# setup text, never execute R15C or include its always-false model gate.
$cs += Slice $r15 'private sealed partial class Peer {' 'sealed class PlayerShot {'
$cs += Member $s 'private sealed class PlayerShot'
$cs += Slice $r15 'readonly Dictionary<uint, float> pendingPlayerShotEnds' 'Projectile ResolvePlayerShotPrefab('
$capture = Slice $r15 'static void Check(' 'const int N ='
$cs += $capture.Replace('CaptureLocalPlayerShot(p);','p.specRigidbody.Velocity = new Vector2(0, 2); CaptureLocalPlayerShot(p);').Replace(
    'e.local.frame.kind = 1;', 'e.local.frame.kind = 1; e.local.frame.template = 38;')
$cs += @'
        sealed class ReplaySpriteMesh {}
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
            Check(packets <= 12 && slot >= 1 && slot <= 3 && playerShotWindowScratch.Count <= 256, "budget/slot");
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
            Check(h.packets == 1 && h.firstSlot == 3 && e.sendDecision == PlayerShotSendDecision.None
                && e.GetTarget(2).lastFrameSentAt > shared && e.GetTarget(0).lastFrameSentAt == shared
                && e.GetTarget(1).lastFrameSentAt == shared && h.overduePairs == 0, "retry starved");
            Console.WriteLine("PASS WouldBlock: no false renewal; independent retry with shared decision=None");
        }
        public static int Run() {
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 403
                && PlayerShotProductionScanBudget == 256 && PlayerShotSendBudget == 12 && Warm >= 5000, "contract");
            catalog.DefaultModule.projectiles.Add(new Projectile());
            int checks = 0, failures = 0;
            foreach (Action test in new Action[] { delegate { Stress(20, Warm); }, IndependentRetry,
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
$cs += [char]10 + (Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey')
$cs += (Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}' + [char]10
$cs += $producer.Substring($producer.IndexOf('namespace EtgMultiplayer'))

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r18b-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $dir 'Fixture.cs'
$dll = Join-Path $dir 'Fixture.dll'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
try {
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($source, $cs, [Text.UTF8Encoding]::new($true))
    & $csc /nologo /langversion:5 /utf8output /target:library /optimize+ '/nowarn:0649,0414,0169' "/out:$dll" $source (Resolve-EtgmSrc $root 'EtgMultiplayerProjectileWire.cs') (Resolve-EtgmSrc $root 'EtgMultiplayerProjectileMotion.cs')
    if ($LASTEXITCODE) { throw "csc exit $LASTEXITCODE" }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $type = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    $failures = $type::Run()
    if ($failures) { throw "R18B failures=$failures" }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    if ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'scratch replaced' }
    foreach ($item in @($source,$dll)) {
        if ([IO.File]::Exists($item)) { [IO.File]::Delete($item) }
    }
    [IO.Directory]::Delete($dir)
}
