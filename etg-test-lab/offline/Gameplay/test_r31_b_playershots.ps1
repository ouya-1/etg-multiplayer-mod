#requires -Version 7.0
# Offline: production shot, lease, relay/packing, clock and name matcher.
# Fixture boundaries: Unity, local catalog, gun event counters, synchronous transport.
param([switch]$Baseline)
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
function Safe([string]$path) {
    if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Link: $path"
    }
}
foreach ($path in @($root,$PSScriptRoot,(Join-Path $root 'src'))) { Safe $path }
function Read([string]$name) {
    $path = if ([IO.Path]::GetDirectoryName($name)) { Join-Path $root $name } else { Resolve-EtgmSrc $root $name }
    Safe $path
    [IO.File]::ReadAllText($path).Replace([string][char]13,'')
}
function Slice($s,$a,$b) {
    $i = $s.IndexOf($a,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $a" }
    $j = $s.IndexOf($b,$i+$a.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $b" }
    $s.Substring($i,$j-$i)
}
$shots = Read 'EtgMultiplayerPlayerShots.cs'
$coalesce = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter 'EtgMultiplayerModSendCoalesce.cs')
if ($coalesce.Count -ne 1) { throw "Expected one EtgMultiplayerModSendCoalesce.cs, found $($coalesce.Count)" }
$mod = Read ([IO.Path]::GetRelativePath($root, $coalesce[0].FullName))
if ($Baseline) {
    $env:GIT_NO_LAZY_FETCH = '1'
    $before = git --no-pager --no-optional-locks -c core.fsmonitor=false -C $root show --no-ext-diff --no-textconv (Resolve-EtgmGitSrc $root 'HEAD' 'EtgMultiplayerPlayerShots.cs')
    if ($LASTEXITCODE) { throw "Cannot read HEAD" }
    $shots = $before -join [char]10
    Write-Host 'NEGATIVE CONTROL: HEAD'
}
$stub = Read 'etg-test-lab/offline/Gameplay/PlayerShotModelTests.cs'
$net = Read 'EtgMultiplayerProjectileNativeCapture.cs'
$wire = Read 'EtgMultiplayerProtocol.cs'
$cs = 'using System.Text;' + [char]10 + (Slice $stub 'using System;' 'internal static class CompatShotShell')
$cs = $cs.Replace('public class Collection {','public class Collection { public int GetInstanceID() { return GetHashCode(); }')
$cs += Slice $stub 'public enum ChannelId' 'private static bool ProjectileMatches('
$cs += Slice $net 'private static bool ProjectileMatches(' 'private void RegisterHostProjectile('
$cs += Slice $stub 'private static tk2dSprite CreateRocketSprite(' 'private SendResult TrySendTo('
$cs += Slice $stub 'private void LogBoth(' 'private Projectile Capture('
$cs = $cs.Replace('private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { }',
    'private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { notes++; }')
$cs += Slice $shots 'private const byte MsgPlayerShots' 'private void InstallPlayerShotHooks('
$cs += (Slice $mod 'private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery' ';') + ';' + [char]10
$cs += Slice $shots 'private static ulong PlayerShotKey(' 'private struct RemoteCasingTrigger'
$cs += $shots.Substring($shots.IndexOf('private void RelayPlayerShotPacket('))
$cs += Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey'
$cs += (Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}' + [char]10
$cs += @'
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        const int Warm = 8192;
        static readonly Func<long> Alloc = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        struct RemoteCasingTrigger {}
        int latches, notes, casings, sends, toTwo, toThree;
        void LatchRemoteGunShot(PlayerShot shot) { latches++; }
        void SpawnRemoteFireCasing(PlayerShot shot) { casings++; }
        void TrackCoopPastDuelShadowProjectile(Projectile p) {}
        tk2dSprite AcquireNeutralTeammateShotVisual(string name) { return new tk2dSprite { name = name }; }
        SendResult TrySendTo(byte[] packet, PeerHandle target) {
            WireEnvelope e; string reason;
            Require(EnvelopeCodec.TryRead(packet, packet.Length, out e, out reason)
                && e.OriginBindingId == 11 && e.Floor == 4 && e.SessionEpoch == sessionEpoch
                && packet[e.InnerOffset+5] == 1 && (packet[e.InnerOffset+6] & 127) == 20
                && (target.id == 102 || target.id == 103), "incorrect relay identity/rows");
            if (target.id == 102) toTwo++; else toThree++;
            sends++;
            return SendResult.Sent;
        }
        static byte[] Pose(uint id, uint seq, int n = 1, bool end = false) {
            int stride = end ? 4 : PlayerShotRecordSize;
            var data = new byte[PlayerShotHeaderSize + stride*n];
            WritePlayerShotHeader(data, end ? MsgPlayerShotEnds : MsgPlayerShots, n,
                new PlayerShotOwnerLease {slot=1, floor=4, binding=11}, seq, SourceMillisNow());
            for (int i=0; i<n; i++) {
                int o = PlayerShotHeaderSize + i*stride;
                ProjectileWire.WriteUInt32(data, o, id+(uint)i);
                if (end) continue;
                ProjectileWire.WriteUInt16(data, o+4, 38);
                data[o+8] = data[o+9] = 1;
                ProjectileWire.WriteSingle(data, o+36, 1);
                ProjectileWire.WriteSingle(data, o+40, 1);
            }
            return data;
        }
        static void Advance(float dt) {
            Time.frameCount++; Time.unscaledTime += dt;
            Time.unscaledDeltaTime = BraveTime.DeltaTime = dt;
        }
        void Expire() {
            Advance(.76f);
            TickTeammateShots(.76f);
            Require(teammateShots.Count == 0, "expired visual retained");
        }
        static void Sparse() {
            var p = Host();
            var m = gun.DefaultModule;
            m.shootStyle = ProjectileModule.ShootStyle.Charged;
            var level = Shot(1); level.name = "charge";
            m.chargeProjectiles.Add(null);
            m.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile {Projectile=level});
            var live = Shot(2); live.name = "charge(Clone)003";
            var a = p.DescribePlayerShot(live);
            Require(a != null && a.kind == 2 && a.variant == 1 && p.ResolvePlayerShotPrefab(a) == level, "charge slot");
            Require(GunShotProjectileAt(m,2,0) == null, "sparse resolver");
            m.projectiles = null;
            m.finalProjectile = Shot(3); m.finalProjectile.name = live.name = "reload";
            var b = p.DescribePlayerShot(live);
            Require(b.kind == 1 && b.variant == 0 && p.ResolvePlayerShotPrefab(b) == m.finalProjectile, "final round");
            m.finalVolley = new ProjectileVolleyData();
            var nested = new ProjectileModule();
            var alt = Shot(3); alt.name = live.name = "last";
            nested.projectiles.Add(alt); m.finalVolley.projectiles.Add(nested);
            Require(p.DescribePlayerShot(live).module == 1, "final volley");
            live.beam = true; p.CaptureLocalPlayerShot(live);
            Require(p.playerShotBeamSkipped == 1 && p.localPlayerShots.Count == 0, "beam double-captured");
        }
        static void Names() {
            var p = Client(2);
            var q = Shot(0); q.PossibleSourceGun = null;
            string[] names = new string[Warm];
            for (int i=0; i<Warm; i++) names[i] = "round(Clone)" + (i+1).ToString("000");
            q.name = names[0]; var first = p.DescribePlayerShot(q);
            Require(first != null && first.variant == 0, "first lookup");
            for (int i=0; i<128; i++) p.DescribePlayerShot(q);
            int db = 0, same = 0;
            PickupObjectDatabase.onGet = delegate {db++;};
            long bytes = Alloc();
            for (int i=0; i<Warm; i++) {
                q.name = names[i];
                if (p.DescribePlayerShot(q) == first) same++;
            }
            bytes = Alloc()-bytes;
            Console.WriteLine("LOOKUP n={0} db={1} same={2} allocatedBytes={3}",Warm,db,same,bytes);
            Require(db == 0 && same == Warm && bytes == 0, "pool suffix churn");
            var other = Shot(0); other.name = "round2"; gun.DefaultModule.projectiles.Add(other);
            q.name = "round2(Clone)001";
            Require(p.DescribePlayerShot(q).variant == 1, "distinct source sharing sprite");
            foreach (string name in new string[] {"round(Clone)000","round(Clone)01","round(Clone)001x","Round(Clone)123","round123"}) {
                q.name = name; Require(p.DescribePlayerShot(q) != first, "bad suffix or case folded");
            }
            q.sprite.Collection = new Collection(); q.name = "missing(Clone)001";
            Require(p.DescribePlayerShot(q) == null, "expected miss");
            db=0; q.name = "missing(Clone)12222";
            Require(p.DescribePlayerShot(q) == null && db == 0, "negative cache churn");
            Advance(8.1f); p.DescribePlayerShot(q); Require(db > 0, "negative TTL");
        }
        static void TimeoutOrder() {
            var p = Client(2); p.currentEnvelopeBinding = 11;
            var key = PlayerShotKey(1,9);
            var birth = Pose(9,uint.MaxValue);
            Require(p.HandlePlayerShots(birth), "birth");
            var first = p.teammateShots[key].firstSeen;
            p.Expire();
            p.HandlePlayerShots(birth); p.HandlePlayerShots(Pose(9,uint.MaxValue-1));
            Require(p.teammateShots.Count == 0 && p.shotStaleSequenceDrops == 2, "stale resurrection");
            for (int i=4; i<=8; i++) {
                var bad = Pose(9,1); bad[PlayerShotHeaderSize+i]++;
                p.HandlePlayerShots(bad);
            }
            Require(p.teammateShots.Count == 0 && p.shotDescriptionDrops == 5, "identity drift");
            p.HandlePlayerShots(Pose(9,1));
            Require(p.teammateShots[key].frame.sequence == 1 && p.teammateShots[key].firstSeen == first
                && p.notes == 1 && p.casings == 1 && p.latches == 1, "wrap resume replayed trigger");
            p.Expire(); p.HandlePlayerShotEnds(Pose(9,2,1,true)); p.HandlePlayerShots(Pose(9,3));
            Require(p.teammateShots.Count == 0 && p.IsTeammateShotEnded(1,9), "end must dominate timeout");
        }
        static void HostOrder() {
            var h = Host(); var src = h.remotePlayers[1]; h.currentEnvelopeBinding = 11;
            var v = Pose(7,42); v[5]=3;
            h.RelayPlayerShotPacket(v,src.handle,false);
            Require(v[5] == 1 && h.playerShotProduction.Count == 1, "host source slot");
            h.Expire(); h.TickPlayerShotProduction(.76f);
            Require(h.playerShotProduction.Count == 0, "expired relay");
            h.RelayPlayerShotPacket(Pose(7,41,2),src.handle,false);
            Require(h.teammateShots.Count == 1 && h.playerShotProduction.Count == 1
                && h.playerShotProduction.ContainsKey(PlayerShotKey(1,8)), "stale relay or lost unrelated row");
            var bad = Pose(7,43); bad[PlayerShotHeaderSize+7]++;
            h.RelayPlayerShotPacket(bad,src.handle,false);
            Require(h.playerShotProduction.Count == 1, "changed identity relayed");
            h.RelayPlayerShotPacket(Pose(7,43),src.handle,false);
            Require(h.playerShotProduction.Count == 2 && h.casings == 2, "valid recovery");
        }
        static void Reuse() {
            var p = Client(2); p.currentEnvelopeBinding=11;
            p.HandlePlayerShots(Pose(8,90)); p.Expire();
            p.remotePlayers[1].originBinding = p.currentEnvelopeBinding = 31;
            var v = Pose(8,1); ProjectileWire.WriteUInt32(v,16,31);
            Require(p.HandlePlayerShots(v) && p.notes == 2 && !p.HandlePlayerShots(Pose(8,99)), "origin reset");
            p.Expire(); p.ClearPlayerShotState(true); p.myFloor++;
            Require(!p.HandlePlayerShots(v), "old floor");
            ProjectileWire.WriteUInt32(v,12,5);
            Require(p.HandlePlayerShots(v) && p.notes == 3, "floor reset");
            var duplicate = Pose(1,2,2); ProjectileWire.WriteUInt32(duplicate,16,31);
            ProjectileWire.WriteUInt32(duplicate,12,5);
            ProjectileWire.WriteUInt32(duplicate,PlayerShotHeaderSize+PlayerShotRecordSize,1);
            Require(!p.HandlePlayerShots(duplicate) && p.teammateShots.Count == 1, "duplicate must reject whole batch");
        }
        static void History() {
            var p = Client(2); p.currentEnvelopeBinding=11;
            gun.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Charged;
            var v = Pose(1,1);
            p.HandlePlayerShots(v); p.Expire();
            v = Pose(1,2); p.HandlePlayerShots(v); p.Expire();
            // The FIFO entry for sequence 1 ages out, but sequence 2 must remain.
            for (int i=0; i<1023; i+=20)
                Require(p.HandlePlayerShots(Pose((uint)i+2,(uint)i+3,Math.Min(20,1023-i))), "fill history");
            Require(p.teammateShots.Count == 1023, "crowded receive");
            p.Expire();
            p.HandlePlayerShots(v);
            Require(p.teammateShots.Count == 0, "old eviction erased newer timeout");
            int notes = p.notes;
            long bytes = 0;
            for (int i=0; i<Warm+128; i++) {
                if (i==128) bytes=Alloc();
                ProjectileWire.WriteUInt32(v,8,(uint)i+1100);
                ProjectileWire.WriteUInt32(v,20,SourceMillisNow());
                Require(p.HandlePlayerShots(v) && p.teammateShots.Count == 1, "resume");
                p.Expire();
                Require(p.HandlePlayerShots(v) && p.teammateShots.Count == 0, "duplicate after timeout");
            }
            bytes = Alloc()-bytes;
            Console.WriteLine("TIMEOUT n={0} allocatedBytes={1}",Warm,bytes);
            Require(p.notes == notes && bytes == 0, "duplicate trigger or timeout allocation");
        }
        static void Terminal() {
            var p = Client(2); p.currentEnvelopeBinding=11;
            gun.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Charged;
            p.HandlePlayerShots(Pose(1,1,2)); Advance(.05f);
            var v = Pose(1,2,2);
            int o = PlayerShotHeaderSize;
            v[o+9] |= PlayerShotTerminalReplay;
            ProjectileWire.WriteSingle(v,o+12,1f);
            ProjectileWire.WriteSingle(v,o+PlayerShotRecordSize+12,1f);
            Require(p.HandlePlayerShots(v), "terminal admission");
            var end = p.teammateShots[PlayerShotKey(1,1)]; var live = p.teammateShots[PlayerShotKey(1,2)];
            foreach (var s in new PlayerShot[] {end,live}) {
                s.trailResolved=true; s.trailZonePrefab = new GameObject(); s.trailSpawnPeriod = .01f;
            }
            int steps = 0;
            for (int i=0; i<6; i++) {
                Advance(.05f); p.TickTeammateShots(.05f);
                if (end.trailFrame == Time.frameCount) steps++;
            }
            Console.WriteLine("TERMINAL x={0:F2} trailSteps={1} liveX={2:F2}",end.visual.transform.position.x,
                steps,live.visual.transform.position.x);
            Require(end.visual.transform.position.x == 1 && end.trailFrame == -1 && live.visual.transform.position.x > 1
                && live.trailFrame == Time.frameCount && p.teammateTrailZonesFailed == 6, "terminal overshoot/trail");
        }
        static void WarmTick(bool host) {
            var p = host ? Host() : Client(2); p.currentEnvelopeBinding=11;
            var v = Pose(1,1,20);
            long bytes = 0;
            for (int i=0; i<Warm+128; i++) {
                if (i==128) { p.sends=p.toTwo=p.toThree=0; bytes=Alloc(); }
                Advance(.0625f);
                ProjectileWire.WriteUInt32(v,8,(uint)(i+1));
                ProjectileWire.WriteUInt32(v,20,SourceMillisNow());
                if (host) { p.RelayPlayerShotPacket(v,p.remotePlayers[1].handle,false); p.TickPlayerShotProduction(.0625f); }
                else Require(p.HandlePlayerShots(v), "receiver");
                p.TickTeammateShots(.0625f);
            }
            bytes = Alloc()-bytes;
            Console.WriteLine("WARM host={0} n={1} rows=20 sends={2} allocatedBytes={3}",host,Warm,p.sends,bytes);
            Require(bytes == 0 && p.notes == 20 && p.teammateShots.Count == 20
                && p.teammateShots[PlayerShotKey(1,20)].frame.sequence == Warm+128
                && p.playerShotProductionSendFailures == 0 && (!host || p.toTwo == Warm && p.toThree == Warm),
                "warm delivery or allocation");
        }
        public static int Run() {
            Require(ProtocolRevision == 255 && WireProtocol.CompatibilityRevision == 403 && PlayerShotRecordSize == 52
                && PlayerShotHeaderSize == 24 && !SourceClock.Legacy && !PlayerShotModel.Legacy, "contract");
            Case("sparse charge / final / beam",Sparse);
            Case("pooled names",Names);
            Case("timeout / wrap / resume / end",TimeoutOrder);
            Case("host mixed rows",HostOrder);
            Case("rebind / floor / duplicate",Reuse);
            Case("bounded timeout history",History);
            Case("terminal vs live",Terminal);
            Case("receive / render", delegate { WarmTick(false); });
            Case("host / fan-out", delegate { WarmTick(true); });
            Console.WriteLine("R31B checks={0} failures={1} wire={2} compat={3} unity=false transport=fixture",
                checks,failures,ProtocolRevision,WireProtocol.CompatibilityRevision);
            return failures;
        }
    }
}
'@
$files = foreach ($name in 'PlayerShotProduction','PlayerShotLease','ProjectileMotion','ProjectileWire','CompatShotShellWire','AllocA1Pilot') {
    $file = Resolve-EtgmSrc $root "EtgMultiplayer$name.cs"
    Safe $file
    $file
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r31b-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $dir 'Fixture.cs'
$dll = Join-Path $dir 'Fixture.dll'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
try {
    Safe $dir
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($source,$cs,[Text.UTF8Encoding]::new($true))
    & $csc /nologo /langversion:5 /utf8output /target:library /optimize+ '/nowarn:0649,0414,0169' "/out:$dll" $source @files
    if ($LASTEXITCODE) { throw "csc exit $LASTEXITCODE" }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
    if ($plugin::Run()) { throw 'R31B failed' }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    Safe $dir
    foreach ($item in @($source,$dll)) {
        if ([IO.File]::Exists($item)) { Safe $item; [IO.File]::Delete($item) }
    }
    [IO.Directory]::Delete($dir)
}
