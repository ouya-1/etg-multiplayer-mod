#requires -Version 7.0
# Offline C# 5. Production shot admission/tick, lease, FF observer, and prediction phases.
# Sprite pool, physical overlap, eligibility and outbound effects are fixtures.
# A-only worktrees can isolate shot/phase tests with -ScopedOnly; by default the
# real Replicas.cs snapshot guard MUST also pass. No source substitutions for it.
param([switch]$Baseline, [switch]$ScopedOnly)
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
function Safe($path) {
    if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Unexpected link: $path"
    }
}
for ($d=$PSScriptRoot; $d; $d=Split-Path -Parent $d) { Safe $d }
Safe (Join-Path $root 'src')
function Read($name) {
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
if ($Baseline) {
    $env:GIT_NO_LAZY_FETCH = '1'
    $before = git --no-pager --no-optional-locks -c core.fsmonitor=false -C $root show --no-ext-diff --no-textconv (Resolve-EtgmGitSrc $root 'HEAD' 'EtgMultiplayerPlayerShots.cs')
    if ($LASTEXITCODE) { throw 'Missing HEAD PlayerShots' }
    $shots = $before -join [char]10
    Write-Host 'NEGATIVE CONTROL: HEAD PlayerShots'
}
$stub = Read 'etg-test-lab/offline/Gameplay/PlayerShotModelTests.cs'
$prior = Read 'etg-test-lab/offline/Gameplay/test_r31_b_playershots.ps1'
$net = (Read 'EtgMultiplayerProjectiles.cs') + [Environment]::NewLine +
    (Read 'EtgMultiplayerProjectileNativeCapture.cs')
$coalesce = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter 'EtgMultiplayerModSendCoalesce.cs')
if ($coalesce.Count -ne 1) { throw "Expected one EtgMultiplayerModSendCoalesce.cs, found $($coalesce.Count)" }
$mod = Read ([IO.Path]::GetRelativePath($root, $coalesce[0].FullName))
$wire = Read 'EtgMultiplayerProtocol.cs'
$ff = Read 'EtgMultiplayerChallengeFriendlyFire.cs'
$native = Read 'EtgMultiplayerProjectileReflectionNative.cs'
$replicas = Read 'EtgMultiplayerProjectileReflectionReplicas.cs'

# Source only, not execution of previous test scripts.
$cs = 'using System.Text; using System.Runtime.InteropServices;' + [char]10
$cs += Slice $stub 'using System;' 'internal static class CompatShotShell'
$cs += Slice $stub 'public enum ChannelId' 'private void ChallengeFriendlyFireVisualEnded('
$cs += Slice $stub 'private void ClearChallengeFriendlyFire(' 'private static bool ProjectileMatches('
$cs = $cs.Replace('public class Collection {','public class Collection { public int GetInstanceID() { return GetHashCode(); }')
$cs = $cs.Replace('public static Vector2 zero', 'public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); } public Vector2 normalized { get { return this / magnitude; } } public static Vector2 zero')
$cs = $cs.Replace('public static int Clamp(', 'public static float Clamp(float x,float lo,float hi) { return Math.Min(hi,Math.Max(lo,x)); } public static int Clamp(')
$cs = $cs.Replace('public uint id, sequence;','public uint id, sequence; public ClientReflectionPredictionState reflectionPrediction;')
$cs = $cs.Replace('private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { }',
    'private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { notes++; }')
$cs += Slice $net 'private static bool ProjectileMatches(' 'private void RegisterHostProjectile('
$cs += Slice $stub 'private static tk2dSprite CreateRocketSprite(' 'private tk2dSprite AcquireTeammateShotVisual('
$cs += Slice $stub 'private void ClearTeammateShotVisualPool(' 'private Projectile Capture('
$cs += (Slice $mod 'private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery' ';') + ';'
$cs += Slice $shots 'private const byte MsgPlayerShots' 'private void InstallPlayerShotHooks('
$cs += Slice $shots 'private static ulong PlayerShotKey(' 'private struct RemoteCasingTrigger'
$cs += $shots.Substring($shots.IndexOf('private void RelayPlayerShotPacket('))
$cs += Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey'
$cs += (Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}' + [char]10
$cs += Slice $ff 'namespace EtgMultiplayer' 'internal static class ChallengeFriendlyFireRules'
$cs += 'public partial class EtgMultiplayerPlugin {'
$cs += Slice $prior 'const int Warm = 8192;' 'SendResult TrySendTo('
$cs += Slice $prior 'static byte[] Pose(' 'static void Sparse('
$cs += Slice $ff 'private sealed class ChallengeFriendlyFireArmedShot' 'private static readonly FieldInfo ChallengeFriendlyFirePiercedField'
$cs += Slice $ff 'private readonly Dictionary<ulong, ChallengeFriendlyFireArmedShot>' 'public static void InstallRoomChallengeFriendlyFireHooks('
$cs += Slice $ff 'private ChallengeFriendlyFireArmedShot ChallengeFriendlyFireRemember(' 'private static byte ChallengeFriendlyFireProjectileFlags('
$tick = if ($ff.Contains('private bool ChallengeFriendlyFireVisualCurrent(')) { 'private bool ChallengeFriendlyFireVisualCurrent(' } else { 'private void TickChallengeFriendlyFire(' }
$cs += Slice $ff $tick 'private bool ChallengeFriendlyFireShotTouchesPlayer('
$cs += Slice $ff 'private void ChallengeFriendlyFireFinishShot(' 'private void ClearChallengeFriendlyFire('
$cs += Slice $net 'internal enum ClientReflectionPredictionPhase' 'private sealed partial class NetworkProjectile'
$cs += Slice $native 'private void BeginClientReflectionConvergence(' 'private void AbortClientReflectionPrediction('
$cs += Slice $native 'private bool TickClientReflectionPrediction(' 'if (now >= state.reflectionPrediction.TimeoutUnscaledTime)'
$cs += 'throw new InvalidOperationException("expected convergence"); }'
$cs += @'
    class PixelCollider {}
    class GameActorFireEffect {}
    class ChallengeRoomGroup {}
    readonly ChallengeRoomGroup room = new ChallengeRoomGroup();
    ChallengeRoomGroup ChallengeFriendlyFireGroup(int key, uint gen) { return key==7 && gen==1 ? room : null; }
    bool ChallengeFriendlyFireLocalPlayerEligible(PlayerController player, ChallengeRoomGroup group) { return true; }
    bool touching;
    int observations, claims, localHits, arms;
    bool ChallengeFriendlyFireShotTouchesPlayer(ChallengeFriendlyFireArmedShot a, PlayerShot shot, PlayerController player) {
        if (shot.visual==null) return false;
        observations++;
        return touching;
    }
    void ChallengeFriendlyFireSendArm(ChallengeFriendlyFireArmedShot a) { arms++; }
    void SendChallengeFriendlyFireRequest(ChallengeFriendlyFireArmedShot a, byte kind) {
        Require(kind==ChallengeFriendlyFireWire.Claim,"unexpected request"); claims++;
    }
    void ChallengeFriendlyFireAcceptResult(ChallengeFriendlyFireArmedShot a, byte kind, int slot, Vector2 x,Vector3 v,Vector2 c) {
        Require(kind==ChallengeFriendlyFireWire.Hit && slot==0,"host observation"); localHits++;
    }
    tk2dSprite recycled;
    tk2dSprite AcquireTeammateShotVisual(tk2dBaseSprite source, string name) {
        var sprite = recycled ?? CreateRocketSprite(source,name); recycled = null; return sprite;
    }
    void ReleaseTeammateShotVisual(PlayerShot shot) { if (shot.visual!=null) recycled = shot.visual; }
    ChallengeFriendlyFireArmedShot Arm(uint id) {
        return ChallengeFriendlyFireRemember(new ChallengeFriendlyFireWire.Event {
            OwnerSlot=1, Room=7, Generation=1, ShotId=id, Kind=ChallengeFriendlyFireWire.Arm, Damage=1,
            Source=new ChallengeFriendlyFireWire.ShotData { Template=38, Kind=1 }
        });
    }
    void Observe(bool contact) {
        touching=contact; Advance(.015625f); TickTeammateShots(.015625f); TickChallengeFriendlyFire(.015625f);
    }
    static void Resume(bool host) {
        var p=host ? Host() : Client(2); p.currentEnvelopeBinding=11;
        var key=PlayerShotKey(1,9);
        var first=Pose(9,uint.MaxValue);
        Require(p.HandlePlayerShots(first),"birth");
        var a=p.Arm(9);
        var lease=p.teammateShots[key].ownerLease;
        float born=p.teammateShots[key].firstSeen;
        p.Observe(false);
        Require(p.observations==1 && !a.ClaimSent,"initial observation");
        p.Expire();
        Require(!a.VisualEnded && !p.IsTeammateShotEnded(1,9) && p.endedTeammateShotsBySlot[1].silent.ContainsKey(9),"timeout ended observer");
        p.HandlePlayerShots(first);
        var changed=Pose(9,1); changed[PlayerShotHeaderSize+7]++;
        p.HandlePlayerShots(changed);
        p.currentEnvelopeBinding=12;
        Require(!p.HandlePlayerShots(Pose(9,1)),"stale owner");
        p.currentEnvelopeBinding=11;
        p.Observe(true);
        Require(p.observations==1 && !a.ClaimSent && p.shotStaleSequenceDrops==1 && p.shotDescriptionDrops==1,"invalid resume");
        Require(p.HandlePlayerShots(Pose(9,1)) && p.teammateShots[key].firstSeen==born &&
            p.teammateShots[key].ownerLease==lease && !p.endedTeammateShotsBySlot[1].silent.ContainsKey(9),"valid wrapped resume");
        p.Observe(true);
        Require(a.ClaimSent && p.observations==2 && p.claims==(host?0:1) && p.localHits==(host?1:0),"resumed claim");
        p.Expire();
        p.HandlePlayerShots(Pose(9,2)); p.Observe(true);
        Require(p.observations==2 && a.ClaimSent && p.notes==1 && p.latches==1 && p.casings==1,"duplicate claim or presentation");
        p.HandlePlayerShotEnds(Pose(9,3,1,true));
        Require(a.VisualEnded && p.teammateShots.Count==0 && p.IsTeammateShotEnded(1,9),"visible end lost");
    }
    static void HiddenEnd() {
        var p=Client(2); p.currentEnvelopeBinding=11;
        p.HandlePlayerShots(Pose(9,1)); p.Expire();
        var a=p.Arm(9); // ARM arrived while hidden: an end cannot depend on a visual.
        var end=Pose(9,2,1,true);
        PlayerShotProductionEntry.AdmittedRows rows;
        Require(p.HandlePlayerShotEnds(end,out rows) && rows.Test(0) && a.VisualEnded &&
            !p.endedTeammateShotsBySlot[1].silent.ContainsKey(9),"hidden end lost");
        Require(p.HandlePlayerShotEnds(end,out rows) && !rows.Test(0),"end retry admitted");
        p.HandlePlayerShots(Pose(9,3)); p.Observe(true);
        Require(p.teammateShots.Count==0 && p.teammateShotsEnded==1 && p.claims==0 && p.arms==0,"terminal resurrected");
    }
    static void Reclaim() {
        var p=Client(2); p.currentEnvelopeBinding=11;
        p.HandlePlayerShots(Pose(9,1,2)); p.Arm(9); p.Arm(10);
        Require(p.ReclaimTeammateShot(3),"donor");
        uint id=p.endedTeammateShotsBySlot[1].silent.ContainsKey(9) ? 9u : 10u;
        var key=PlayerShotKey(1,id);
        var a=p.challengeFriendlyFireArmed[key];
        Require(!a.VisualEnded && !p.teammateShots.ContainsKey(key),"eviction became terminal");
        p.HandlePlayerShots(Pose(id,2));
        a.VictimConsumed=true;
        p.challengeFriendlyFireArmed[PlayerShotKey(1,19-id)].ClaimSent=true;
        p.Observe(true);
        Require(!a.VisualEnded && p.teammateShots.Count==2 && p.notes==2 && p.claims==0,"consumption reset");
        p.Expire(); p.ChallengeFriendlyFireFinishShot(key); p.HandlePlayerShots(Pose(id,3));
        Require(p.IsTeammateShotEnded(1,id) && !p.challengeFriendlyFireArmed.ContainsKey(key) &&
            !p.teammateShots.ContainsKey(key),"stop resurrected");
    }
    static void WarmResume() {
        var p=Client(2); p.currentEnvelopeBinding=11;
        var data=Pose(9,1); var a=p.Arm(9);
        long bytes=0; int initial=0;
        const int prime=1152; // Includes a full turn of the 1,024-row silent FIFO.
        for (int i=0;i<Warm+prime;i++) {
            if (i==prime) { initial=p.observations; bytes=Alloc(); }
            ProjectileWire.WriteUInt32(data,8,(uint)i+1);
            ProjectileWire.WriteUInt32(data,20,SourceMillisNow());
            Require(p.HandlePlayerShots(data),"warm admission");
            p.Observe(false);
            p.Expire();
            p.TickChallengeFriendlyFire(.76f);
        }
        bytes=Alloc()-bytes;
        Console.WriteLine("WARM timeout/resume/FF n={0} observed={1} allocatedBytes={2}",Warm,p.observations-initial,bytes);
        Require(bytes==0 && p.observations==Warm+prime && !a.VisualEnded && p.notes==1 && p.casings==1,"lost observer or allocation");
    }
    static void WarmHiddenEnd() {
        var p=Client(2); p.currentEnvelopeBinding=11;
        var data=Pose(1,1); var end=Pose(1,2,1,true);
        const int prime=EndedShotsPerSlotCapacity+2;
        // ARM creation isn't part of receiving an end. Prebuild the observer records outside the measurement.
        for (uint id=1;id<=Warm+prime;id++) p.Arm(id);
        long bytes=0;
        for (uint id=1;id<=Warm+prime;id++) {
            if (id==prime+1) bytes=Alloc();
            ProjectileWire.WriteUInt32(data,8,id);
            ProjectileWire.WriteUInt32(data,20,SourceMillisNow());
            ProjectileWire.WriteUInt32(data,PlayerShotHeaderSize,id);
            ProjectileWire.WriteUInt32(end,8,id+1);
            ProjectileWire.WriteUInt32(end,20,SourceMillisNow());
            ProjectileWire.WriteUInt32(end,PlayerShotHeaderSize,id);
            Require(p.HandlePlayerShots(data),"warm birth");
            p.Expire();
            var armed=p.challengeFriendlyFireArmed[PlayerShotKey(1,id)];
            Require(!armed.VisualEnded && p.HandlePlayerShotEnds(end) && armed.VisualEnded,"hidden-to-end");
        }
        bytes=Alloc()-bytes;
        Console.WriteLine("WARM hidden/end n={0} allocatedBytes={1}",Warm,bytes);
        Require(bytes==0 && p.teammateShotsEnded==Warm+prime,"hidden end count or allocation");
    }
    bool IsPredictedTileBlocked(Vector2 value) { return false; }
    struct LeaseSample { public ulong Version; }
    struct SnapshotSample { public LeaseSample Lease; }
    bool pending;
    int aborted, grace;
    bool HasPendingClientReflectionFor(uint id, ulong expected) { return pending && id==9 && expected==1; }
    void AbortClientReflectionPrediction(NetworkProjectile state, string reason) {
        aborted++; state.reflectionPrediction=default(ClientReflectionPredictionState);
    }
    void TriggerClientReflectionRejectGrace() { grace++; }
    void SnapshotGuard(NetworkProjectile state, ulong version) {
        var snapshot=new SnapshotSample { Lease=new LeaseSample { Version=version } };
'@
# Execute the actual rejection branch. The result has already been accepted:
# no unconfirmed delivery remains; abort/grace sinks count calls only.
$afterLease = Slice $replicas 'LeaseSnapshotChanged(state, channel);' 'if (!IsProjectileSampleNewer(state.sequence, snapshot.WorldSequence))'
$cs += $afterLease.Substring('LeaseSnapshotChanged(state, channel);'.Length)
$cs += @'
    }
    static ClientReflectionPredictionState Prediction() {
        return new ClientReflectionPredictionState { Phase=ClientReflectionPredictionPhase.Flying,
            ExpectedLeaseVersion=1, PredictedPos=Vector2.one, HitstopEndUnscaledTime=Time.unscaledTime };
    }
    static void Phases() {
        var p=Client(2);
        var state=new NetworkProjectile { id=9, projectile=new Projectile() };
        var pred=Prediction();
        Require(pred.Predicting && pred.Active,"flying");
        pred.Phase=ClientReflectionPredictionPhase.Hitstop;
        Require(pred.Predicting && pred.Active,"hitstop");
        state.reflectionPrediction=pred;
        p.pending=true;
        p.SnapshotGuard(state,2);
        Require(p.aborted==0 && p.grace==0,"own pending grant");
        p.SnapshotGuard(state,3);
        Require(p.aborted==1 && p.grace==1 && !state.reflectionPrediction.Active,"superseding lease");
        long bytes=0;
        for (int i=0;i<Warm+128;i++) {
            if (i==128) bytes=Alloc();
            p.BeginClientReflectionConvergence(state,state.projectile,Prediction());
            Require(state.reflectionPrediction.Active && !state.reflectionPrediction.Predicting,"convergence classification");
            float offset=state.reflectionPrediction.VisualOffset.sqrMagnitude;
            Require(!p.TickClientReflectionPrediction(state,state.projectile,Time.unscaledTime,.01f) &&
                state.reflectionPrediction.VisualOffset.sqrMagnitude<offset,"visual decay stalled");
        }
        bytes=Alloc()-bytes;
        Console.WriteLine("WARM convergence n={0} allocatedBytes={1}",Warm,bytes);
        Require(bytes==0,"convergence allocation");
    }
    static bool MatchingSnapshot() {
        var p=Client(2);
        var state=new NetworkProjectile { id=9, projectile=new Projectile() };
        p.BeginClientReflectionConvergence(state,state.projectile,Prediction());
        p.SnapshotGuard(state,2);
        Console.WriteLine("SNAPSHOT v2 after result: abort={0} grace={1} phase={2}",p.aborted,p.grace,state.reflectionPrediction.Phase);
        return p.aborted==0 && p.grace==0 && state.reflectionPrediction.Phase==ClientReflectionPredictionPhase.Converging;
    }
    public static int Run(bool scopedOnly) {
        Require(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==403 && !SourceClock.Legacy,"wire/clock");
        Case("client silence and resume",delegate { Resume(false); });
        Case("host silence and resume",delegate { Resume(true); });
        Case("end while hidden",HiddenEnd);
        Case("capacity, consumed, stop",Reclaim);
        Case("observer turnover",WarmResume);
        Case("hidden end turnover",WarmHiddenEnd);
        Case("prediction vs visual decay",Phases);
        if (scopedOnly) Console.WriteLine("SKIP -ScopedOnly: matching snapshot guard in Replicas.cs (R33B)");
        else Case("result then snapshot",delegate { Require(MatchingSnapshot(),"matching snapshot rejected"); });
        Console.WriteLine("R33A checks={0} failures={1} wire={2} compat={3} scopedOnly={4} unity=false",checks,failures,
            ProtocolRevision,WireProtocol.CompatibilityRevision,scopedOnly);
        return failures;
    }
} }
'@
$files = foreach ($name in 'PlayerShotProduction','PlayerShotLease','ProjectileMotion','ProjectileWire','CompatShotShellWire','AllocA1Pilot','PacketSlice') {
    $file = Resolve-EtgmSrc $root "EtgMultiplayer$name.cs"
    Safe $file
    $file
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r33a-' + [guid]::NewGuid().ToString('N'))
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
    Safe $dll
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
    if ($plugin::Run([bool]$ScopedOnly)) { throw 'R33A failed' }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    Safe $root
    Safe $dir
    foreach ($item in @($source,$dll)) {
        if ([IO.File]::Exists($item)) { Safe $item; [IO.File]::Delete($item) }
    }
    [IO.Directory]::Delete($dir)
}
