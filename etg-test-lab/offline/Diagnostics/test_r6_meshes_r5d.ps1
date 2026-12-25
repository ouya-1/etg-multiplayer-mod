#requires -Version 7.0
# R5D: run the production mesh timer, both lease sweeps, registry, relay and codec offline.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$src = Join-Path $root 'src'
function CheckPath($path) {
    $item = Get-Item -Force -LiteralPath $path
    if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unexpected link: $path" }
}
function ReadSource($path) { CheckPath $path; [IO.File]::ReadAllText($path) }
function Slice($s, $from, $until) {
    $a = $s.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing start: $from" }
    $b = $s.IndexOf($until, $a + $from.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing end: $until" }
    $s.Substring($a, $b-$a)
}
foreach ($p in $root,$PSScriptRoot,$src) { CheckPath $p }
$relay = Join-Path $src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatBeamRelay.cs'
$packet = Join-Path $src 'Networking/EtgMultiplayerPacketSlice.cs'
CheckPath $relay
CheckPath $packet
$proto = ReadSource (Join-Path $src 'Networking/EtgMultiplayerProtocol.cs')
if ($proto -notmatch 'public const byte Revision\s*=\s*255;' -or
    $proto -notmatch 'public const int CompatibilityRevision\s*=\s*415;') { throw 'Expected wire 255 / compat 415' }
$m = (ReadSource (Join-Path $src 'Presentation/EtgMultiplayerPlayerMeshes.cs')).Replace("`r",'')
$mod = ReadSource (Join-Path $src 'Runtime/EtgMultiplayerMod.cs')
if (!$mod.Contains('float dt = Time.unscaledDeltaTime;') -or !$mod.Contains('TickPlayerMeshes(dt);')) {
    throw 'Recheck the Update mesh clock'
}
$r4 = ReadSource (Join-Path $PSScriptRoot '../Networking/test_r4_beams_relay_lease.ps1')
$shots = ReadSource (Join-Path $src 'Gameplay/Combat/EtgMultiplayerPlayerShots.cs')
$f = ReadSource (Join-Path $PSScriptRoot '../Networking/CompatBeamRelayTests.cs')
$r2 = ReadSource (Join-Path $PSScriptRoot '../Gameplay/test_r2_beams_mh_sync_stress.ps1')
# Reuse the fixture's Unity objects, adding the nonallocating mesh reads used by the sender.
$unity = Slice $f 'using System;' 'namespace EtgMultiplayer'
$unity = $unity.Replace('public class Mesh : Object', 'public enum MeshTopology { Triangles = 0, Lines = 3 } public class Mesh : Object')
$unity = $unity.Replace('public void MarkDynamic()', @'
    public MeshTopology topology = MeshTopology.Triangles;
    public MeshTopology GetTopology(int submesh) {
        if (submesh != 0 || subMeshCount != 1) throw new ArgumentOutOfRangeException("submesh");
        return topology;
    }
    public void GetVertices(List<Vector3> v) { v.Clear(); foreach(Vector3 p in vertices) v.Add(p); }
    public void GetUVs(int channel, List<Vector2> v) { v.Clear(); foreach(Vector2 p in uv) v.Add(p); }
    public void GetColors(List<Color32> c) { c.Clear(); foreach(Color32 p in colors32) c.Add(p); }
    public void MarkDynamic()
'@)
$shadow = ReadSource (Join-Path $src 'Presentation/EtgMultiplayerShadowPlayer.cs')
$weapons = ReadSource (Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeapons.cs')
$world = ReadSource (Join-Path $src 'World/EtgMultiplayerWorld.cs')
$recovery = Join-Path $src 'World/EtgMultiplayerEnemyReplicaRecoveryCore.cs'
CheckPath $recovery
function ExactDeclaration([string]$source,[string]$pattern) {
    $matches = [regex]::Matches($source,$pattern)
    if ($matches.Count -ne 1) { throw "Expected one production declaration: $pattern" }
    $matches[0].Value
}
$paths = @(
    $impact=ReadSource (Join-Path $src 'Presentation/EtgMultiplayerBeamImpact.cs')
    Slice $impact 'private struct ImpactReceipt' 'private void BindImpactRenderer'
    Slice $shadow 'private static ulong PrimaryBeamKey' 'private void UpdatePrimaryBeamMesh'
    'class Operations { public ushort PrimaryId,SecondaryId; public Operations operationReplay {get{return this;}} } readonly Operations weaponsState=new Operations();'
    'class BraveTime { public static float DeltaTime=.016f; } class RaidenCurve {public void Advance(Mesh mesh,float dt){throw new Exception("unexpected curve");}} readonly Dictionary<Mesh,RaidenCurve> raidenCurves=new Dictionary<Mesh,RaidenCurve>(); void CaptureDawnColumns(PlayerController player){}'
    ExactDeclaration $weapons '(?m)^        internal const ushort NoRemoteGun = [^;]+;'
    ExactDeclaration $world '(?m)^        private readonly EnemyReplicaRecoveryCore enemyReplicaRecovery = [^;]+;'
    ExactDeclaration $shadow '(?m)^        private static readonly List<BeamController> shadowDeadBeamsScratch\s*=\s*[^;]+;'
    ExactDeclaration $shadow '(?m)^        private readonly Dictionary<ulong, HashSet<uint>> primaryBeamMeshes\s*=\s*[^;]+;'
    ExactDeclaration $shadow '(?ms)^        private struct HiddenShadowPrimaryBeam\s*\{.*?^        \}'
    ExactDeclaration $shadow '(?m)^        private static readonly Dictionary<BeamController, HiddenShadowPrimaryBeam> hiddenShadowPrimaryBeams\s*=\s*[^;]+;'
    ExactDeclaration $shadow '(?ms)^        private void ReleasePrimaryBeamMesh\(ref ulong group, uint meshId\)\s*\{.*?^        \}'
    ExactDeclaration $shadow '(?ms)^        private static void RestoreShadowPrimaryBeam\(BeamController beam\)\s*\{.*?^        \}'
    Slice $m 'private const byte MsgPlayerMesh' 'private static void EnsureMeshShaderProps'
    Slice $m 'private byte[] RentPacketBuffer' 'private void InstallPlayerMeshHooks'
    Slice $m 'private static tk2dBaseSprite ResolveBeamMainSprite' 'public static void LocalBeamStarted'
    Slice $m '[System.Runtime.InteropServices.StructLayout' 'private tk2dTiledSprite ResolveDefaultChainLightningVfxSprite'
    Slice $m 'private tk2dBaseSprite ResolvePlayerMeshSprite' 'private void DiscoverLocalPlayerMeshes()'
    Slice $m 'private static bool SameTrailBinding' 'private void CaptureRegisteredPlayerTrail'
    Slice $m 'private void CaptureLocalPlayerMeshInternal' 'private int ResolveLocalBeamGunId('
    Slice $m 'private static readonly FieldInfo StraightReflection' 'private static bool SpriteDefMatchesFrameUv'
    Slice $m 'private void OnGenericBeamDirty' 'private void ApplyPlayerMeshVisual'
    Slice $m 'private void RelayPlayerMeshPacket' 'private void ForgetDestroyedPlayerShot'
    Slice $m 'private void ForgetReusedPlayerMeshes' 'internal struct RemoteSecondarySample'
    Slice $shots 'private static ulong PlayerShotKey' 'private static tk2dBaseSprite PlayerShotSprite'
    (Slice $f 'private sealed class NetworkProjectile' 'private bool GhostWantsShip()').Replace('public int assignedSlot;', 'public int assignedSlot; public bool associatedMeshes;')
    Slice $f 'private static byte[] MakeRawGenericBeamPacket' 'private static int totalChecks'
    (Slice $r2 'private static void Require(' 'private void SendWorldPacket(').Replace('private enum PeerHandle', 'internal enum PeerHandle')
    Slice $r2 'private struct TransportSendPolicy' 'private int batches;'
) -join [Environment]::NewLine
# Reuse the R4 Unity boundary and relay probes as C# text, never invoke the other script.
$body = Slice $r4 'namespace EtgMultiplayer {' '    void CheckRelay()'
$body = $body.Replace('public TimeSpan Elapsed { get { return TimeSpan.Zero; } }', @'
    public int maxInspections = int.MaxValue;
    int checks;
    public TimeSpan Elapsed { get { return ++checks >= maxInspections ? TimeSpan.FromTicks(10000) : TimeSpan.Zero; } }
'@).Replace('public void Reset() {}','public void Reset() { checks=0; }')
$body = $body.Replace('class RemoteDispersalParticleEmitter {','class RemoteDispersalParticleEmitter { public void Clear() {}')
$teamEntry = ReadSource (Join-Path $src 'Networking/EtgMultiplayerTeamEntryWire.cs')
$body += 'static class TeamEntryWire { ' + (ExactDeclaration $teamEntry '(?m)^        internal static readonly bool AssociationTransportReady = [^;]+;') + ' }'
$body += @'
    bool TrailScopeCurrent(PlayerTrailSource trail) { throw new InvalidOperationException("unexpected registered trail in beam-only cadence fixture"); }
    readonly List<int> forcedMeshRelayBeams=new List<int>(), firedShotSources=new List<int>();
    int invalidations;
    void PerfP2ForgetTrailSprites(Projectile p) { invalidations++; }
    EtgMultiplayerPlugin receiver;
    readonly int[] last=new int[129];
    int frame, maxGap, compact, generic;
    void SendWorldPacket(byte[] b, PeerHandle to) {
        Require(b[4]==MsgPlayerMesh,"unexpected end");
        if(receiver==null) {
            if(b[20]==4 && b.Length==80) compact++;
            else if(b[20]==3 && b.Length==120) generic++;
            else throw new Exception("unexpected encoding");
            return;
        }
        uint id=BitConverter.ToUInt32(b,8);
        Require(id>0 && id<last.Length && last[id]!=frame,"duplicate or changing ID");
        maxGap=Math.Max(maxGap,frame-last[id]);
        last[id]=frame;
        PlayerShotOwnerLease lease;
        Require(receiver.HandlePlayerMesh(b,out lease) && lease!=null,"frame not committed");
    }

    Projectile Populate(int bodies,int children) {
        Time.unscaledTime=0;
        IsClient=true;
        PlayerController user=GameManager.Instance.PrimaryPlayer=new PlayerController();
        Projectile p=null;
        for(int i=0;i<bodies;i++) {
            p=new Projectile { Owner=user, sprite=null };
            p.beam=new BasicBeamController { Owner=user, projectile=p, boneType=BasicBeamController.BeamBoneType.Curved };
            tk2dBaseSprite[] parts=new tk2dBaseSprite[1+children];
            for(int j=0;j<parts.Length;j++) {
                parts[j]=new tk2dTiledSprite();
                parts[j].renderer.sharedMaterial=parts[j].Collection.spriteDefinitions[0].material;
            }
            p.SetChildSprites(parts);
            RegisterLocalBeamImmediate(p.beam,false);
            TrackedLocalBeam beam=localBeamRegistry[p.beam];
            beam.resolvedOnce=true;
            beam.bodySprite=parts[0];
            if((i&1)!=0) beam.cachedDesc=new NetworkProjectile { kind=1, template=7 };
        }
        DiscoverLocalPlayerMeshesFromRegistry(false);
        Require(localPlayerMeshes.Count==bodies*(children+1),"registration count");
        return p;
    }

    void CheckCadence(int bodies,int children,int limit) {
        Populate(bodies,children);
        receiver=new EtgMultiplayerPlugin();
        meshBudgetStopwatch.maxInspections=limit;
        int count=localPlayerMeshes.Count;
        const float dt=1f/17f;
        for(frame=1;frame<=1020;frame++) {
            Time.unscaledTime=frame*dt;
            receiver.TickPlayerMeshes(dt); // Sweep before delivery, even on non-send frames.
            if(frame>22) Require(receiver.teammateMeshes.Count==count/2
                && receiver.genericBeamReceiver.ActiveCount==count/2,"lost active visual");
            foreach(LocalPlayerMesh m in localPlayerMeshes.Values)
                m.sprite.gameObject.transform.position=new Vector3(frame,0,0);
            uint sequence=playerMeshSequence;
            TickPlayerMeshes(dt);
            if(sequence==playerMeshSequence) continue;
            Require(playerMeshSequence==sequence+1 && meshTickBytes<=MeshSendBytesPerTick
                && meshFramesStartedThisTick<=limit,"send budget");
            if(limit==int.MaxValue) {
                Require(meshFramesStartedThisTick>bodies,"no children admitted");
                foreach(LocalPlayerMesh m in localPlayerMeshes.Values)
                    if(!m.isSubSprite) Require(last[m.frame.shot.id]==frame,"primary starved");
            }
        }
        Require(playerMeshSequence>=499 && playerMeshSequence<=501,"120 ms drift at 17 FPS");
        Require(maxGap*dt<Math.Min(PersistentBeamMeshStaleSeconds,CompatBeamMeshWire.ActiveStaleSeconds),"late refresh");
        Console.WriteLine("PASS "+bodies+" bodies x "+children+" changing children, 17 FPS"
            +(limit==int.MaxValue ? "" : ", CPU limit "+limit)+": "+count+" live, "+playerMeshSequence
            +" ticks/60 s, max gap "+Math.Round(maxGap*1000.0/17)+" ms");
        uint before=playerMeshSequence;
        TickPlayerMeshes(5f);
        for(int i=0;i<5;i++) TickPlayerMeshes(.001f);
        Require(playerMeshSequence<=before+2 && playerMeshTimer>0f,"unbounded catch-up");
    }

    void CheckCapacity() {
        peers[PeerHandle.Source]=new Peer { assignedSlot=2, handle=PeerHandle.Source };
        peers[PeerHandle.Recipient]=new Peer { assignedSlot=3, handle=PeerHandle.Recipient };
        for(uint i=1;i<=255;i++) {
            Relay(Fragment(1,i,1,0),true);
            Relay(Fragment(1,i,1,72),true);
        }
        Require(teammateMeshes.Count==255,"prefill");
        Relay(Fragment(1,256,1,0),true); Relay(Fragment(2,257,1,72),true);
        Require(teammateMeshes.Count==255 && pendingPlayerMeshes.Count==2,"partial reserved slot");
        Relay(Fragment(1,256,1,72),true); Relay(Fragment(2,257,1,0),false);
        Require(teammateMeshes.Count==256 && playerMeshFramesReceived==256
            && !teammateMeshes.ContainsKey(PlayerShotKey(2,257)) && pendingPlayerMeshes.Count==0
            && pendingPlayerMeshBytes==0 && supersededPlayerMeshBytes==0,"overflow or leaked frame");
        Relay(Fragment(1,1,2,0),true); Relay(Fragment(1,1,2,72),true);
        Require(teammateMeshes.Count==256 && teammateMeshes[PlayerShotKey(2,1)].frame.shot.sequence==2,"update at cap");
        Console.WriteLine("PASS 255 active + 2 interleaved frames: 256 active, second completion withheld, 0 pending bytes");
    }

    sealed class Borrow : Projectile {
        public int probes;
        public override int GetHashCode() { probes++; return base.GetHashCode(); }
    }
    void CheckBorrow(Func<long> bytes) {
        Projectile owner=Populate(8,15);
        Borrow other=new Borrow();
        perfP2Patched=true;
        ForgetReusedPlayerMeshes(other);
        int probes=other.probes;
        long before=bytes();
        for(int i=0;i<8192;i++) ForgetReusedPlayerMeshes(other);
        long delta=bytes()-before;
        Require(other.probes-probes==8192 && invalidations==8193 && scratchMeshSnapshot.Count==0
            && localPlayerMeshes.Count==128 && delta==0,"unrelated borrow scanned or allocated: "+delta);
        ForgetLocalPlayerMesh(localBeamRegistry[owner.beam].bodySprite.filter);
        Require(localPlayerMeshes.First(owner)!=null,"lost child membership");
        ForgetReusedPlayerMeshes(owner);
        Require(localPlayerMeshes.First(owner)==null && localPlayerMeshes.Count==112 && pendingPlayerMeshEnds.Count==16,
            "owner invalidation");
        DiscoverLocalPlayerMeshesFromRegistry(false);
        Require(localPlayerMeshes.First(owner)!=null && localPlayerMeshes.Count==128,"re-registration");
        ClearPlayerMeshState();
        Require(localPlayerMeshes.First(owner)==null && localPlayerMeshes.Count==0,"stale owner after clear");
        Console.WriteLine("PASS 8192 unrelated borrows with 128 meshes: 1 lookup each, no snapshot, "+delta+" B; unregister/reuse/clear");
    }

    void CheckStraight(Func<long> bytes) {
        Projectile owner=Populate(1,0);
        BasicBeamController beam=(BasicBeamController)owner.beam;
        beam.boneType=BasicBeamController.BeamBoneType.Straight;
        MeshFilter filter=localBeamRegistry[beam].bodySprite.filter;
        for(int i=0;i<4;i++) {
            int x=i&1,y=i>>1;
            filter.sharedMesh.vertices[i]=new Vector3(x,y,0);
            filter.sharedMesh.uv[i]=new Vector2(x,y);
        }
        for(frame=1;frame<=64;frame++) StepStraight(filter);
        Require(compact==64,"not exercising compact sends");
        long before=bytes();
        for(;frame<=8256;frame++) StepStraight(filter);
        long delta=bytes()-before;
        Require(delta==0 && compact==8256,"warm straight allocation: "+delta);
        beam.usesChargeDelay=true;
        StepStraight(filter);
        beam.usesChargeDelay=false;
        frame++;
        StepStraight(filter);
        Require(generic==1 && compact==8257,"stale usesChargeDelay");
        Console.WriteLine("PASS 8192 warm straight generic sends: "+delta+" B; live usesChargeDelay fallback");
    }
    void StepStraight(MeshFilter filter) {
        Time.unscaledTime=frame*.08f;
        filter.transform.position=new Vector3(frame,0,0);
        TickPlayerMeshes(.08f);
    }
    static int Main() {
        try {
            var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            Require(method!=null,"allocation counter required");
            Func<long> bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
            bytes();
            new EtgMultiplayerPlugin().CheckCadence(8,15,int.MaxValue);
            new EtgMultiplayerPlugin().CheckCadence(4,20,int.MaxValue);
            new EtgMultiplayerPlugin().CheckCadence(8,15,16);
            new EtgMultiplayerPlugin().CheckCapacity();
            new EtgMultiplayerPlugin().CheckBorrow(bytes);
            new EtgMultiplayerPlugin().CheckStraight(bytes);
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
}
'@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $env:TEMP ('mesh-r6-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $out 'BeamR6.cs'
$exe = Join-Path $out 'BeamR6.exe'
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
$null = New-Item -ItemType Directory -Path $out
try {
    CheckPath $out
    $env:TEMP = $env:TMP = $out
    [IO.File]::WriteAllText($source, $unity + $body.Replace('/*PATHS*/',$paths))
    & $csc /nologo /noconfig /langversion:5 /optimize+ /nowarn:0649,0169,0414 /define:R2_STRESS /r:System.dll /r:System.Core.dll "/out:$exe" $source $packet $relay $recovery (Join-Path $src 'Networking/EtgMultiplayerCompatShotShellWire.cs')
    if ($LASTEXITCODE -ne 0) { throw 'R6 compilation failed' }
    CheckPath $exe
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'R6 regression failed' }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    CheckPath $out
    foreach ($file in $source,$exe) {
        if (Test-Path -LiteralPath $file) { CheckPath $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($out,$false)
}
