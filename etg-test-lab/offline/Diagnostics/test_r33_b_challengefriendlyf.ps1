#requires -Version 7.0
# Offline C# 5. Read prior C# fixture literals as text only; no other scripts are invoked.
param([switch]$Baseline)
function UnitPath($name) {
    $found = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -File -Recurse -Filter "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Missing/ambiguous: $name" }
    $found[0].FullName
}
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($p = Get-Item -LiteralPath $path -Force; $p; $p = [IO.Directory]::GetParent($p.FullName)) {
        if ($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Link: $path" }
    }
}
function Read($file) {
    $path = Join-Path $root $file
    Plain $path
    [IO.File]::ReadAllText($path).Replace([string][char]13,'')
}
$cache = @{}
function Source($name) {
    if ($name -eq "Projectiles") { return (& (Join-Path $PSScriptRoot "../../../tools/extract_product_members.ps1") -Source (Join-Path $PSScriptRoot "../../../src") -Domain Projectiles) }
    if (!$cache.ContainsKey($name)) {
        $file = [IO.Path]::GetRelativePath($root,(UnitPath $name)).Replace("\","/")
        if ($Baseline -and $name -in 'ChallengeFriendlyFire','ProjectileReflectionReplicas') {
            $env:GIT_NO_LAZY_FETCH = '1'
            $before = git --no-pager --no-optional-locks --no-lazy-fetch -c protocol.allow=never -c core.fsmonitor=false -C $root show --no-ext-diff --no-textconv "HEAD:$file"
            if ($LASTEXITCODE) { throw "HEAD: $file" }
            $cache[$name] = $before -join [char]10
        } else { $cache[$name] = Read $file }
    }
    $cache[$name]
}
function Part($text,$start,$end) {
    $i = $text.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing: $start" }
    $j = $text.IndexOf($end,$i+$start.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing: $end" }
    $text.Substring($i,$j-$i)
}
function Unit($name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $name))
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Parse: $name" }
    $tree.GetRoot().Members[0]
}
function Pick($name,[string[]]$members) {
    $plugin = (Unit $name).Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($id in $members) {
        $match = @($plugin.Members | Where-Object {
            $_.Identifier.ValueText -ceq $id -or $_.Declaration.Variables.Identifier.ValueText -ccontains $id
        })
        if (!$match.Count) { throw "Missing: $name.$id" }
        foreach ($item in $match) { $item.ToString() }
    }
}
function Compile($name,$source,[string[]]$units=@()) {
    $cs = Join-Path $scratch "$name.cs"
    $dll = Join-Path $scratch "$name.dll"
    $extra = foreach ($unit in $units) {
        $path = if ($unit -like 'src/*') { Join-Path $root $unit } else { UnitPath $unit }
        Plain $path
        $path
    }
    [IO.File]::WriteAllText($cs,($source -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
    Plain $cs
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    & "$framework/csc.exe" /nologo /noconfig /langversion:5 /target:library /optimize+ /utf8output /nowarn:0649,0414,0169,0162,0219,0660,0661 "/r:$framework/System.dll" "/r:$framework/System.Core.dll" "/out:$dll" $cs @extra
    if ($LASTEXITCODE) { throw "C# 5 $name compile exit $LASTEXITCODE" }
    Plain $dll
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
    $script:failed += $plugin::Run33()
}

function Friendly {
    $stub = Read 'etg-test-lab/offline/Gameplay/PlayerShotModelTests.cs'
    $r31 = Read 'etg-test-lab/offline/Gameplay/test_r31_b_playershots.ps1'
    $shots = Source PlayerShots
    $ff = Source ChallengeFriendlyFire
    $wire = Source Protocol
    # Real shot receiver/lease, timeout, pool, Arm, contact and claim paths.
    $head = (Part $stub 'using System;' 'internal static class CompatShotShell') +
        (Part $stub 'public enum ChannelId' 'private static bool ProjectileMatches(')
    $head = $head.Replace('private sealed class Peer','internal sealed class Peer').Replace('private sealed class NetworkProjectile','internal sealed class NetworkProjectile')
    $head = $head -replace '(?m)^ +private void (ChallengeFriendlyFireVisualEnded|TickChallengeFriendlyFire|ClearChallengeFriendlyFire)\(.*$',''
    $head = $head.Replace('public PeerHandle handle;', 'public PeerHandle handle, marker77Handle; public Guid marker77Wire; public uint marker77Generation, marker77Binding; public bool associatedMeshes;')
    # Reuse the offline Unity geometry types consumed by the real frame sampler.
    $render = Read 'etg-test-lab/offline/Gameplay/PlayerShotProductionTests.cs'
    $head = $head.Replace('public class Renderer { public bool enabled = true; }',
        (Part $render 'public class Renderer : Component' '    public class Collection'))
    $head = $head.Replace('public T[] GetComponentsInChildren<T>(bool inactive)',
        'public void GetComponentsInChildren<T>(bool inactive,List<T> result) where T:class { result.Clear(); } public T[] GetComponentsInChildren<T>(bool inactive)')
    $head = $head.Replace('public class Collection {','public class Collection { public int GetInstanceID() { return GetHashCode(); }')
    $head = $head.Replace('public struct Vector2' + [char]10 + '    {',@'
    public struct Vector2 {
        public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
        public static Vector2 Max(Vector2 a,Vector2 b) { return new Vector2(Math.Max(a.x,b.x),Math.Max(a.y,b.y)); }
        public static Vector2 Min(Vector2 a,Vector2 b) { return new Vector2(Math.Min(a.x,b.x),Math.Min(a.y,b.y)); }
'@)
    $head = $head.Replace('public Collection Collection;', 'public Collection Collection; public Vector2 WorldCenter;')
    $head = $head.Replace('public class SpeculativeRigidbody {',@'
public class GameActorFireEffect {}
public class PixelCollider {
    public static bool touch;
    public static int probes;
    public bool Enabled=true;
    public Vector2 UnitBottomLeft,UnitTopRight,UnitCenter;
    public tk2dSprite Sprite;
    public int CollisionLayer,CollisionLayerCollidableOverride,CollisionLayerIgnoreOverride,IsTrigger,ColliderGenerationMode,
        BagleUseFirstFrameOnly,SpecifyBagelFrame,BagelColliderNumber,ManualOffsetX,ManualOffsetY,ManualWidth,ManualHeight,
        ManualDiameter,ManualLeftX,ManualLeftY,ManualRightX,ManualRightY;
    public void Regenerate(Transform t,bool a,bool b) {}
    public bool CanCollideWith(PixelCollider c) { return true; }
    public bool Overlaps(PixelCollider c) { probes++; return touch; }
}
public class SpeculativeRigidbody {
    public PixelCollider HitboxPixelCollider=new PixelCollider();
    public List<PixelCollider> PixelColliders=new List<PixelCollider> {new PixelCollider()};
'@)
    $head = $head.Replace('public static float Abs(float x)', @'
        public static float InverseLerp(float start, float end, float value) {
            return start==end ? 0f : Math.Max(0f, Math.Min(1f, (value-start)/(end-start)));
        }
        public static float LerpAngle(float start, float end, float fraction) {
            float delta=(end-start)%360f;
            if(delta<0) delta+=360f;
            if(delta>180f) delta-=360f;
            return start+delta*Math.Max(0f, Math.Min(1f, fraction));
        }
        public static float Abs(float x)
'@)
    $head = $head.Replace('return beam && typeof(T)', 'foreach(var component in fixtureComponents) if(component is T) return component as T; return beam && typeof(T)')
    $head = $head.Replace('public class Projectile : Component',@'
public class RobotechProjectile : Projectile {}
public class SpawnProjModifier : Component { public bool spawnProjecitlesOnDieInAir = false; }
public class ProjectileData {
    public float range,damping;
    public bool UsesCustomAccelerationCurve;
    public Curve AccelerationCurve;
    public class Curve { public float Evaluate(float t){throw new InvalidOperationException("Unexpected curve");} }
}
public class Projectile : Component
'@)
    $head = $head.Replace('public bool SkipDistanceElapsedCheck,',@'
    public ProjectileData baseData;
    public bool ManualControl,IsBulletScript,shouldRotate;
    public object PreMoveModifiers,ModifyVelocity;
    public enum ProjectileDestroyMode { Destroy }
    public ProjectileDestroyMode DestroyMode;
    public bool ImmuneToBlanks,ForcePlayerBlankable,SkipDistanceElapsedCheck,
'@)
    $head = $head.Replace('public Gun CurrentGun;',@'
    public Gun CurrentGun;
    public int CurrentRoom=12;
    public bool IsEthereal,IsVulnerable=true;
    public PlayerController healthHaver { get {return this;} }
    public PlayerController spriteAnimator;
    public bool QueryInvulnerabilityFrame() {return false;}
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
'@)
    $code = @(
        'using System.Text; using System.Runtime.InteropServices;'
        $head
        Pick ProjectileNativeCapture @('ProjectileMatches','RestoreProjectileRange')
        Pick Projectiles 'ReplicaRangeOverride'
        Pick World 'NegotiatedMarker77Source'
        Pick PlayerMeshes @('RemoteTrailScope','remoteTrailScopes','TrailFallbackSuppressed')
        Part (Source CompatBeamRelay) 'internal sealed class RemoteTrailBindingBook' 'internal static class CompatBeamMeshCodec'
        'uint localOriginBinding { get { return LocalOriginBinding(); } }'
        Pick CompatShadowGuns 'firedShotSources'
        'uint ProjectileAudioReservedWire(Projectile p) { return 0; }'
        'void ProjectileAudioBirth(Projectile p,uint shot) {}'
        'EtgMultiplayerPlugin projectilesState { get { return this; } }'
        'readonly Dictionary<Projectile,ReplicaRangeOverride> replicaRangeOverrides=new Dictionary<Projectile,ReplicaRangeOverride>();'
        Part $stub 'private static tk2dSprite CreateRocketSprite(' 'private SendResult TrySendTo('
        Part $stub 'private void LogBoth(' 'private static EtgMultiplayerPlugin SeparateClient('
        (Part (Source ModSendCoalesce) 'internal readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery' ';') + ';'
        # Current receive/production declarations live on their separate plugin hosts.
        Pick BigShotgun @('PlayerShotLeasePort','ShotLeasePort','PlayerShotHeaderSize','PlayerShotSourceOffset',
            'PlayerShotOwnerLease','playerShotOwners','playerShotLifetime','playerShotSourceClock','localPlayerShotOwner','PlayerShotSourceClockCore',
            'IsCompletePlayerShotPacket','PlayerShotPeer','PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent','TryPlayerShotOwner',
            'RetirePlayerShotOwner','WritePlayerShotHeader','BuildPlayerShotEndsPacket','PlayerShotRenderCurrent',
            'PrepareLocalPlayerShotOwner','SourceMillisNow','BuildPlayerShotHeader','SourceClockTraceCapacity',
            'sourceClockDiagnostics','SourceClockTraceRecord','SourceClockCountMode','DestroyPlayerShotVisual')
        $productionHost = @((Unit Weapons).Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
        if ($productionHost.Count -ne 1) { throw 'Expected actual player-shot production host' }
        $begin = @($productionHost[0].Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'PlayerShotProductionCapacity' })
        $finish = @($productionHost[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'TickPlayerShotProduction' })
        if ($begin.Count -ne 1 -or $finish.Count -ne 1 -or $begin[0].SpanStart -ge $finish[0].SpanStart) {
            throw 'Missing actual production adapter range'
        }
        $productionHost[0].Members | Where-Object { $_.SpanStart -ge $begin[0].SpanStart -and $_.Span.End -le $finish[0].Span.End } |
            ForEach-Object { $_.ToString() }
        Part $shots 'private const byte MsgPlayerShots' 'private void InstallPlayerShotHooks('
        Part $shots 'private static ulong PlayerShotKey(' 'private struct RemoteCasingTrigger'
        (Part $shots 'private void RelayPlayerShotPacket(' 'public static IEnumerable<CodeInstruction> ObserveInitializedDerivedShot(') + '}}'
        Part $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey'
        (Part $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}'
        Part $ff 'namespace EtgMultiplayer' 'private static readonly FieldInfo ChallengeFriendlyFirePiercedField'
        Part $ff 'private readonly Dictionary<ulong, ChallengeFriendlyFireArmedShot>' 'public static void InstallRoomChallengeFriendlyFireHooks('
        Part $ff 'public static void ChallengeFriendlyFireBlankPrefix(' 'public static void ChallengeFriendlyFireBlankPostfix('
        Part $ff 'private ChallengeRoomGroup ChallengeFriendlyFireGroup(' 'private static byte ChallengeFriendlyFireProjectileFlags('
        Part $ff 'private void SendChallengeFriendlyFireRequest(' 'private void ChallengeFriendlyFireAcceptResult('
        Part $ff 'private void ChallengeFriendlyFireApplyResult(' 'ChallengeFriendlyFireHitResult hit;'
        'throw new InvalidOperationException("Unexpected damage"); }'
        Part $ff 'private void ChallengeFriendlyFireFinishShot(' 'private void ClearChallengeFriendlyFire('
        Part $r31 'const int Warm = 8192;' 'SendResult TrySendTo('
        Part $r31 'static byte[] Pose(' 'static void Sparse('
@'
        class ChallengeParticipant { public int Slot; }
        class ChallengeRoomGroup {
            public uint Generation=6; public bool ForceStopped,LocalActive=true; public int Room=12;
            public readonly List<ChallengeParticipant> Participants=new List<ChallengeParticipant>{new ChallengeParticipant{Slot=1}};
        }
        readonly Dictionary<int,ChallengeRoomGroup> challengeRoomGroups=new Dictionary<int,ChallengeRoomGroup>();
        bool IsLivingLocalRoomOccupant(PlayerController p){return true;}
        void ClearChallengeFriendlyFire(){challengeFriendlyFireArmed.Clear();challengeFriendlyFireResults.Clear();}
        void ChallengeFriendlyFireStopLocalShot(int slot,uint id){throw new Exception("Unexpected local stop");}
        int localArm, hostHits;
        void ChallengeFriendlyFireSendArm(ChallengeFriendlyFireArmedShot a){localArm++;}
        void ChallengeFriendlyFireAcceptResult(ChallengeFriendlyFireArmedShot a,byte k,int slot,
            Vector2 c=default(Vector2),Vector3 p=default(Vector3),Vector2 h=default(Vector2)){hostHits++;}
        bool BroadcastWorldPacket(byte[] b){return true;}
        SendResult TrySendTo(byte[] data, PeerHandle target){throw new Exception("Unexpected relay");}
        void SendWorldPacket(byte[] packet,PeerHandle target){
            ChallengeFriendlyFireWire.Event e;
            Require(ChallengeFriendlyFireWire.TryRead(packet,out e),"malformed send");
            if(e.Kind==ChallengeFriendlyFireWire.Claim) sends++;
        }

        static readonly ulong Key=PlayerShotKey(1,8);
        static ChallengeFriendlyFireWire.Event Arm() {
            return new ChallengeFriendlyFireWire.Event{OwnerSlot=1,ShotId=8,Room=12,Generation=6,
                HitIndex=3,Kind=ChallengeFriendlyFireWire.Arm,Damage=4,
                Source=new ChallengeFriendlyFireWire.ShotData{Kind=1,Template=38}};
        }
        void SendArm(ChallengeFriendlyFireWire.Event value) {
            var packet=ChallengeFriendlyFireWire.Build(Magic,ProtocolRevision,value);
            if(IsClient) HandleChallengeFriendlyFirePacket(packet);
            else HandleClientChallengeFriendlyFirePacket(packet,remotePlayers[1]);
        }
        void Show(uint seq) {
            Require(HandlePlayerShots(Pose(8,seq)) && teammateShots.ContainsKey(Key),"pose admission");
            Advance(.01f); TickTeammateShots(.01f);
            Require(teammateShots[Key].visual!=null,"draw");
        }
        static EtgMultiplayerPlugin Start(bool host=false,bool armFirst=false,uint seq=9) {
            var p=host?Host():Client(2);
            Instance=p; p.currentEnvelopeBinding=11;
            p.challengeRoomGroups[12]=new ChallengeRoomGroup();
            PixelCollider.touch=false; PixelCollider.probes=0;
            if(armFirst) p.SendArm(Arm());
            p.Show(seq);
            if(!armFirst) p.SendArm(Arm());
            p.TickChallengeFriendlyFire(0);
            Require(PixelCollider.probes==1,"initial contact check");
            return p;
        }
        static void Resume(bool host,bool armFirst) {
            var p=Start(host,armFirst,uint.MaxValue);
            var armed=p.challengeFriendlyFireArmed[Key];
            var colliders=armed.ContactColliders;
            p.Expire(); PixelCollider.touch=true;
            p.TickChallengeFriendlyFire(0);
            Require(PixelCollider.probes==1 && !armed.ClaimSent,"contact during silence");
            if(armFirst) p.SendArm(Arm());
            var bad=Pose(8,1); bad[PlayerShotHeaderSize+7]=1;
            Require(p.HandlePlayerShots(Pose(8,uint.MaxValue)) && p.HandlePlayerShots(Pose(8,uint.MaxValue-1))
                && p.HandlePlayerShots(bad) && p.teammateShots.Count==0,"duplicate/stale/descriptor");
            p.Show(1);
            p.TickChallengeFriendlyFire(0); p.TickChallengeFriendlyFire(0);
            Require(armed==p.challengeFriendlyFireArmed[Key] && !armed.VisualEnded && armed.ClaimSent
                && PixelCollider.probes==2 && (host?p.hostHits:p.sends)==1,"recovered contact exactly once");
            Require(armed.ContactColliders==colliders && colliders[0].Sprite==p.teammateShots[Key].visual,"rebind sprite");
            p.Expire(); p.SendArm(Arm()); p.Show(2); p.TickChallengeFriendlyFire(0);
            Require(PixelCollider.probes==2 && armed.ClaimSent && p.challengeFriendlyFireRequests.Count==(host?0:1),
                "same Arm does not reopen a claim");
            if(!host) {
                var claimed=p.challengeFriendlyFireRequests[0];
                var later=Arm(); later.HitIndex++;
                p.Expire(); p.SendArm(later); p.Show(3); p.TickChallengeFriendlyFire(0);
                Require(armed.HitIndex==4 && armed.ClaimSent && PixelCollider.probes==2
                    && p.challengeFriendlyFireRequests.Count==1 && p.challengeFriendlyFireRequests[0]==claimed,
                    "new Arm duplicated an unacknowledged claim");
            }
        }
        static void Settlement() {
            var p=Start(true); var a=p.challengeFriendlyFireArmed[Key];
            a.HitPending=true; a.ClaimedVictims=4; a.BlankSent=true;
            a.PendingVictims.Enqueue(new ChallengeFriendlyFireWire.Event{VictimSlot=2});
            var result=p.challengeFriendlyFireResults[Key]=new ChallengeFriendlyFireShotResult();
            result.Hits[2]=new ChallengeFriendlyFireHitResult{ImpactPlayed=true};
            p.Expire(); p.SendArm(Arm()); p.Show(10);
            PixelCollider.touch=true; p.TickChallengeFriendlyFire(0);
            Require(a.HitPending && a.HitIndex==3 && a.BlankSent && a.ClaimedVictims==5 && p.hostHits==0
                && a.PendingVictims.Count==2 && a.PendingVictims.Peek().VictimSlot==2
                && result==p.challengeFriendlyFireResults[Key] && result.Hits[2].ImpactPlayed,"settlement lost");
            var next=Arm(); next.HitIndex++; next.Flags=ChallengeFriendlyFireWire.Survive; p.SendArm(next);
            Require(a.HitIndex==4 && a.PendingVictims.Count==1 && p.hostHits==1,"normal settlement did not advance");
            a.HitPending=true; // The earlier survivor's result is in flight; local is still queued.
            p.Expire(); p.SendArm(next); p.Show(11); p.TickChallengeFriendlyFire(0);
            Require(a.PendingVictims.Count==1 && a.PendingVictims.Peek().VictimSlot==0
                && a.HitPending && p.hostHits==1,"queued local victim duplicated after resume");
            var c=Start(); var b=c.challengeFriendlyFireArmed[Key]; b.VictimConsumed=true;
            c.Expire(); c.SendArm(next); c.Show(10); PixelCollider.touch=true; c.TickChallengeFriendlyFire(0);
            Require(b.VictimConsumed && c.sends==0 && PixelCollider.probes==1,"consumed victim rearmed");
        }
        static void Mismatches() {
            var p=Start(); var a=p.challengeFriendlyFireArmed[Key]; a.HitPending=true; p.Expire();
            for(int i=0;i<7;i++) {
                var e=Arm(); e.HitIndex++; e.Damage=99;
                switch(i) {
                    case 0:e.Source.Template++;break; case 1:e.Source.Kind++;break;
                    case 2:e.Source.Module++;break; case 3:e.Source.Variant++;break;
                    case 4:e.Room++;break; case 5:e.Generation++;break; default:e.HitIndex=2;break;
                }
                Require(p.ChallengeFriendlyFireRemember(e)==null && a.HitPending && a.Damage==4 && a.HitIndex==3,"foreign Arm");
            }
            p.Show(10); PixelCollider.touch=true;
            var group=p.challengeRoomGroups[12]; group.Room++;
            p.TickChallengeFriendlyFire(0);
            Require(!a.ClaimSent && p.sends==0,"wrong room");
            group.Room--; group.Generation++;
            p.TickChallengeFriendlyFire(0);
            Require(p.sends==0 && !p.challengeFriendlyFireArmed.ContainsKey(Key),"old generation");
        }
        static void Rebind(bool delayedArm) {
            var p=Client(2); Instance=p;
            p.currentEnvelopeBinding=11; p.challengeRoomGroups[12]=new ChallengeRoomGroup();
            p.Show(9); if(!delayedArm) p.SendArm(Arm());
            p.Expire(); if(delayedArm) p.SendArm(Arm());
            p.remotePlayers[1].originBinding=p.currentEnvelopeBinding=24;
            var v=Pose(8,10); ProjectileWire.WriteUInt32(v,16,24);
            Require(p.HandlePlayerShots(v),"new owner");
            Advance(.01f); p.TickTeammateShots(0); p.SendArm(Arm());
            PixelCollider.touch=true; p.TickChallengeFriendlyFire(0);
            ChallengeFriendlyFireBlankPrefix(Vector2.zero,1,true);
            Require(p.sends==0 && p.challengeFriendlyFireBlankCapture.Count==0,"old owner crossed binding");
        }
        static void History() {
            var p=Start(); p.Expire();
            for(int i=0;i<TeammateShotCapacity;i+=20)
                Require(p.HandlePlayerShots(Pose((uint)i+100,(uint)i+10,Math.Min(20,TeammateShotCapacity-i))),"fill");
            p.Expire();
            Require(!p.endedTeammateShotsBySlot[1].silent.ContainsKey(8),"history turnover");
            p.Show(2000); p.SendArm(Arm()); PixelCollider.touch=true;
            p.TickChallengeFriendlyFire(0);
            Require(p.sends==0 && PixelCollider.probes==1,"new admission borrowed old Arm");
        }
        static void Ends() {
            var p=Start(); var a=p.challengeFriendlyFireArmed[Key];
            Require(p.HandlePlayerShotEnds(Pose(8,10,1,true)) && a.VisualEnded,"missing real end");
            p.SendArm(Arm()); Require(a.VisualEnded && p.HandlePlayerShots(Pose(8,11)) && !p.teammateShots.ContainsKey(Key),"arm revived end");
            var c=Start(); c.Expire();
            Require(c.HandlePlayerShotEnds(Pose(8,10,1,true)) && c.HandlePlayerShots(Pose(8,11))
                && !c.teammateShots.ContainsKey(Key),"hidden end recovered");
            c.TickChallengeFriendlyFire(0);
            Require(c.challengeFriendlyFireArmed[Key].VisualEnded,"missing hidden terminal latch");
            var s=Start(); s.Expire(); var stop=Arm(); stop.Kind=ChallengeFriendlyFireWire.Stop; stop.Damage=0;
            s.SendArm(stop); s.SendArm(Arm());
            Require(s.challengeFriendlyFireResults[Key].Stopped && !s.challengeFriendlyFireArmed.ContainsKey(Key),"stop revived");
            var local=Arm(); local.OwnerSlot=2; var owner=s.ChallengeFriendlyFireRemember(local);
            owner.SourceProjectile=new Projectile(); s.ChallengeFriendlyFireVisualEnded(PlayerShotKey(2,8));
            Require(owner.VisualEnded && s.localArm==1 && owner.SourceProjectile==null,"owner final arm");
        }
        static void NoCallback() {
            var p=Start();
            Require(p.HandlePlayerShots(Pose(9,10)) && p.ReclaimTeammateShot(3)
                && !p.teammateShots.ContainsKey(Key),"reclaim");
            p.Show(11); PixelCollider.touch=true; p.TickChallengeFriendlyFire(0);
            Require(p.sends==1,"reclaimed visual should resume without an end callback");
            var t=Start(); t.Expire(); var v=Pose(8,10); v[PlayerShotHeaderSize+9]|=PlayerShotTerminalReplay;
            Require(t.HandlePlayerShots(v),"terminal pose");
            Advance(.01f);t.TickTeammateShots(0);PixelCollider.touch=true;t.TickChallengeFriendlyFire(0);
            Require(t.sends==0 && PixelCollider.probes==1,"terminal pose contact");
        }
        static void Homing(bool rotate) {
            var prefab=gun.DefaultModule.projectiles[0];
            prefab.shouldRotate=rotate;
            prefab.fixtureComponents=new Component[]{new HomingModifier()};
            var plugin=Start();
            var shot=plugin.teammateShots[Key];
            Require(shot.smoothHomingAngle==rotate,"prefab rotation permission");
            float midpoint=Time.unscaledTime-ProjectileMotionHistory.Delay;
            shot.motion=new ProjectileMotionHistory();
            shot.clock.Reset();
            shot.previousAngleTime=midpoint-.05f;
            shot.motion.Add(0,0,0,shot.previousAngleTime,1);
            shot.motion.Add(0,0,0,midpoint+.05f,2);
            shot.previousAngle=350f; shot.frame.angle=10f;
            plugin.TickTeammateShots(.01f);
            Require(Math.Abs(shot.visual.transform.rotation.angle-(rotate?360f:10f))<.001f,"short arc across zero");
            shot.frame.flags|=PlayerShotTerminalReplay;
            plugin.TickTeammateShots(.01f);
            Require(shot.visual.transform.rotation.angle==10f,"terminal angle not interpolated");
            plugin.Expire();
            prefab.fixtureComponents=new Component[0];
            plugin.Show(10);
            Require(!plugin.teammateShots[Key].smoothHomingAngle,"homing leaked after loss and reacquire");
        }
        static void WarmResume() {
            var p=Start(); var v=Pose(8,10); var e=Arm();
            var sprite=p.teammateShots[Key].visual;
            // Fixed engine-side sprite. The actual pooled receive/expire loop
            // exercises the hot path without a new Unity object or claim per pass.
            gun.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Charged;
            long bytes=0; int start=0;
            for(int i=0;i<Warm+2048;i++) {
                if(i==2048){start=PixelCollider.probes;bytes=Alloc();}
                p.Expire();
                ProjectileWire.WriteUInt32(v,8,(uint)(10+i)); ProjectileWire.WriteUInt32(v,20,SourceMillisNow());
                Require(p.HandlePlayerShots(v),"warm resume");
                p.teammateShots[Key].visual=sprite;
                Require(p.ChallengeFriendlyFireRemember(e)!=null,"warm Arm");
                p.TickChallengeFriendlyFire(0);
            }
            bytes=Alloc()-bytes;
            Console.WriteLine("R33B expiry/resume/arm/contact iterations={0} probes={1} allocatedBytes={2}",Warm,PixelCollider.probes-start,bytes);
            Require(PixelCollider.probes-start==Warm && bytes==0,"warm coverage/allocation");
        }
        public static int Run33() {
            Require(ProtocolRevision==255,"wire");
            Case("timeout, wrap, client claim, no re-Arm",delegate{Resume(false,false);});
            Case("Arm first, repeated Arm, host contact",delegate{Resume(true,true);});
            Case("claims, consumed victim and pending settlement",Settlement);
            Case("identity, room, generation and hit index",Mismatches);
            Case("owner rebind",delegate{Rebind(false);});
            Case("first Arm while hidden then owner rebind",delegate{Rebind(true);});
            Case("expired silence history",History);
            Case("real end, hidden end, stop, local final Arm",Ends);
            Case("capacity hide, terminal replay",NoCallback);
            Case("homing wrap, terminal, loss",delegate{Homing(true);});
            Case("rotation disabled",delegate{Homing(false);});
            Case("pooled recovery GC",WarmResume);
            Console.WriteLine("R33B friendly cases={0} failures={1}",checks,failures);
            return failures;
        }
    }
}
'@
    )
    Compile Friendly $code @('PacketSlice','src/Networking/PlayerShotShapeWire.cs','PlayerShotLease','PlayerShotProduction','ProjectileMotion','PlayerShotLifecycleCountersCore','SourceClockDiagnosticsCore','ProjectileWire','CompatShotShellWire','TeamEntryWire','AllocA1Pilot')
}

function Reflection {
    $r28 = Part (Read 'etg-test-lab/offline/Session/test_r28_a_reconnect.ps1') 'function Reflections-Probe' 'Run-CS Reflections $code'
    $head = Part (Read 'etg-test-lab/offline/Gameplay/test_plan_2130_reflection_watermark.ps1') 'using System;' '        bool SendProjectileReflectionResult('
    $head = $head -replace '(?m)^ +(?:class NativeReflectionCallerScope|class ClientReflectionPending|bool HasPendingClientReflectionFor|void AbortClientReflectionPrediction|void TriggerClientReflectionRejectGrace|Projectile ReflectionProjectileOf|void ApplyProjectileVisual).*$', ''
    $callerClass = (Unit ProjectileReflectionCallers).Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'ReflectionCallerStackCore' }
    $callerMembers = @($callerClass.Members | Where-Object {
        $_.Identifier.ValueText -cin 'Current','Clear','RestoreAfterReplay' -or
            $_.Declaration.Variables.Identifier.ValueText -ccontains 'nativeReflectionCaller'
    })
    if ($callerMembers.Count -ne 4) { throw 'Missing reflection caller replay projection' }
    # The shared literal owns only fixture boundaries. The peer and scope are
    # declarations of the product host, not a rewritten fixture peer.
    $head = $head.Replace('public partial class EtgMultiplayerPlugin {','public partial class EtgMultiplayerPlugin : ReflectionTransportFlow.IPort<EtgMultiplayerPlugin.ReflectionTransportPeer> {')
    $transport = @((Unit ProjectileReflectionTransport).Members | Where-Object { $_.Identifier.ValueText -ceq 'ReflectionTransportFlow' })
    if ($transport.Count -ne 1) { throw 'Expected the actual reflection transport flow' }
    $dispatchLoop = @(($transport[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'Tick' }).DescendantNodes() |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.WhileStatementSyntax] -and $_.Condition.ToString().Contains('Peek(port, peer.handle, out inbound)') })
    if ($dispatchLoop.Count -ne 1) { throw 'Expected the actual reflection dispatch loop' }

    $head = $head.Replace('public void UpdateCollisionMask(){}','public bool IsReflectedBySword; public void UpdateCollisionMask(){}')
    $head = $head.Replace('public bool enabled=true;', 'public bool enabled=true; public void Reinitialize(){}')
    $head = $head.Replace('public static float unscaledTime;', 'public static float unscaledTime,unscaledDeltaTime=0.016f;')
    $head = $head.Replace('a=new ProjectileReflectionActor();return actor==null;', 'a=actor==null?new ProjectileReflectionActor():new ProjectileReflectionActor(ProjectileReflectionActorKind.Player,0,reflectionTransportPeers[1].delivery.Route.Local);return true;')
    $head = $head.Replace('static class Mathf {',@'
    static class Mathf {
        public static float Clamp(float x,float a,float b){return Math.Max(a,Math.Min(b,x));}
        public static float Exp(float x){return (float)Math.Exp(x);}
        public static float Min(float a,float b){return Math.Min(a,b);}
        public static float Sin(float x){return (float)Math.Sin(x);}
        public static float Cos(float x){return (float)Math.Cos(x);}
'@)
    $head = $head.Replace('public struct Vector2 {',@'
    public struct Vector2 {
        public float sqrMagnitude { get {return x*x+y*y;} }
        public Vector2 normalized {get{return this*(float)(1/Math.Sqrt(sqrMagnitude));}}
        public static implicit operator Vector2(Vector3 a){return new Vector2(a.x,a.y);}
        public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static Vector2 operator *(Vector2 a,float b){return new Vector2(a.x*b,a.y*b);}
'@)
    # Only the engine's granted native body is simulated. Use real convergence and reject grace.
    $engine = Part $r28 '    class PlayerController {' "'@"
    $engine = $engine -replace '(?m)^ +void BeginClientReflectionConvergence.*$',''
    $engine = $engine.Replace('public bool IsDead;', 'public bool IsDead,IsVulnerable=true; public int calls; public void TriggerInvulnerabilityPeriod(float dt){calls++;}')
    $motion = (Unit ProjectileMotion).Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileMotionHistory' }
    # The full new-lease codec creates DTOs. Also isolate the exact changed decision for warm GC.
    $flow = @((Unit ProjectileReflectionReplicas).Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileReflectionReplicaFlow' })
    $apply = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration((Pick ProjectileReflectionCallers ApplyProjectileReflectionSnapshot))
    $adapter = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration((Pick ProjectileReflectionCallers ReflectionReplicaAdapter))
    $adopt = @($adapter.Members | Where-Object { $_.Identifier.ValueText -ceq 'Adopt' })
    if ($flow.Count -ne 1 -or $adapter.Identifier.ValueText -cne 'ReflectionReplicaAdapter' -or $adopt.Count -ne 1 -or
        !$apply.Body.ToString().Contains('ProjectileReflectionReplicaFlow.Apply(new ReflectionReplicaAdapter(this)')) {
        throw 'Expected the actual reflection replica flow and its plugin adapter'
    }
    $gate = @($adopt[0].Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq 'ProjectileReflectionReplicaFlow.SupersedesPrediction(this, state, snapshot)' -and
        $_.Statement.ToString().Contains('owner.AbortClientReflectionPrediction(state, "snapshot-superseded");') -and
        $_.Statement.ToString().Contains('owner.TriggerClientReflectionRejectGrace();')
    })
    if ($gate.Count -ne 1) { throw 'Missing exact real snapshot decision' }
    $hotDecision = 'internal void Decision(NetworkProjectile state, ProjectileReflectionReplicaState snapshot) {' + $gate[0].ToString() + '}'
    $code = @(
        'using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile; using PendingReflectionLeaseQuery = EtgMultiplayer.EtgMultiplayerPlugin.PendingReflectionLeaseQuery;'
        $head.Replace('/*MOTION*/',$motion.ToString())
        $callerClass.ToString()
        Pick ProjectileReflectionCallers @('NativeReflectionCallerScope','NativeReflectionDeferredCall',
            'reflectionCallerStack','nativeReflectionCaller','NativeReflectionCallerCurrent',
            'reflectionSnapshotsApplied','reflectionReplicaComponentsRestored','ProjectileReflectionReplicasState','projectileReflectionReplicasState',
            'reflectionPublications','reflectionSnapshotSources','NoteReflectionSnapshot','RetireReflectionSnapshot',
            'PublishProjectileReflectionSnapshots','ApplyPendingProjectileReflectionSnapshots','HandleProjectileReflectionSnapshot',
            'ApplyProjectileReflectionComponents','LeaseSnapshotChanged','LeaseReplicaMaterialized')
        $apply.ToString()
        $adapter.ToString().Insert($adapter.CloseBraceToken.SpanStart-$adapter.SpanStart,$hotDecision)
        Pick ProjectileReflectionNative @('NativeReflectionInvocation','NativeReflectionMetrics','nativeReflectionMetrics','NativeReflectionSnapshot','NativeReflectionCall','NativeReflectionQuarantine',
            'HostProjectileReflection','AdoptedReflectionResult','HostReflectionCurrent','HostReflectionObjectCurrent',
            'EnsureHostProjectileReflection','RetireHostProjectileReflection','ClearHostProjectileReflections',
            'SuspendNativeReflection','ResumeNativeReflection','NativeReflectionQuarantined','FindNativeReflectionQuarantine',
            'QuarantineNativeReflection','QuarantineUnsettledNativeReflection','StopNativeReflectionObject',
            'ReflectionHash','ReflectionReferenceHash','ReflectionFloatHash','CaptureNativeReflection',
            'CaptureNativeReflectionFrame','SetProjectileBlackBullet','ApplyReflectionObservation',
            'ReproduceGrantedClientReflection','FinishProjectileReflection','FindAdoptedReflectionResult',
            'HandleProjectileReflectionApplied','ReleaseLeaseLifetime','CaptureLeaseBirth','InvalidateLeaseBirth',
            'MarkLeaseTopologyDirty','RememberClientReflectionProjection','RememberedClientReflectionProjection',
            'ForgetClientReflectionBirth','NativeReflectionSpawn','ProjectileReflectionSpawnPrefix',
            'ProjectileReflectionSpawnObserveFinalizer','ProjectileReflectionSpawnFinalizer',
            'ClientReflectionPending','clientReflectionPending','clientReflectionResultTrace','clientReflectionReplaying','clientReflectionReplayInProgress','ForwardClientReflectionRequest','ReflectionLeasePeer',
            'HandleProjectileReflectionRequest','ReflectionProjectileOf','TrySendHostReflectionAborted',
            'TrySendPendingProjectileReflectionGrant','SendProjectileReflectionGrant','RetryHostProjectileReflectionGrants',
            'HandleProjectileReflectionGrant','ApplyGrantedClientReflection','RestoreGrantedClientReflection',
            'CaptureGrantedClientReflection','ForgetClientReflectionReport','PruneClientReflectionReports',
            'AbortClientReflectionPrediction','HasPendingClientReflectionFor','TickClientReflectionPrediction',
            'SendProjectileReflectionResult','RememberClientReflectionResultTrace','HandleProjectileReflectionResult',
            'HandleInboundProjectileReflectionClient','HandleInboundProjectileReflectionAuthority','HandleProjectileReflectionReleased',
            'BeginClientReflectionConvergence','TriggerClientReflectionRejectGrace')
        Pick Projectiles @('RemoteProjectileCollision','RemoteProjectileExplosion','ClientReflectionPredictionPhase','ClientReflectionPredictionState','NetworkProjectile',
            'RemoteProjectileExpirySeconds')
        (Pick BeholsterCharge NetworkProjectile).Replace('UnityEngine.Vector2','Vector2')
        Pick PlayerProjectileTargets IsProjectileSampleNewer
        $visualOwner = @((Unit ProjectileReplicaLifecycle).Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileReplicaLifecycle' })
        if ($visualOwner.Count -ne 1) { throw 'Expected the real projectile visual owner' }
        $collision = @($visualOwner[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'ApplyProjectilePlayerCollision' })
        if ($collision.Count -ne 1) { throw 'Expected the real projectile collision projection' }
        $collision[0].ToString().Replace('Port port, ','').Replace('port.','')
        Pick PlayerChainLightningDamage @('ReflectionTransportPeer','ReflectionTransportScope','ReflectionTransportDue','ReflectionTransportTickBudget','reflectionTransportClock',
            'ArbitrateProjectileReflectionRequest','QueueProjectileReflectionMessage')
        Pick ProjectileTrapBridge @('PendingReflectionLeaseQuery','reflectionLeaseQueries','reflectionLeasePrefetch',
            'tier0LeaseFlush','TierZeroProjectileLeaseFlushCore','ReflectionLeases','LeaseDiscoveryClient','LeaseDiscoveryLifetime',
            'LeaseRemoteProjectiles','TryGetLeaseProjectileId','LeasePeerCurrent','IsManualLeasePeer','LeaseQueriesFor',
            'ReadLeaseObjectIdentity','ReadHostProjectileReflectionLease','ReleaseLeaseChannel','ReleaseLeaseLifetime',
            'MarkLeaseTopologyDirty','CaptureLeaseBirth','InvalidateLeaseBirth','LeaseReplicaMaterialized','LeaseSnapshotChanged',
            'ReflectionLeaseObjectCurrent','TryGetProjectileReflectionLease','HandleProjectileReflectionLeaseLookup')
        Pick PlayerChainLightningDamage ReleaseLeaseChannel
@'
    ReflectionTransportScope fixtureReflectionScope=new ReflectionTransportScope();
    Dictionary<int,ReflectionTransportPeer> ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Peers { get { return reflectionTransportPeers; } }
    ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Scope { get { return fixtureReflectionScope; } set { fixtureReflectionScope=(ReflectionTransportScope)value; } }
    ulong ReflectionTransportFlow.IPort<ReflectionTransportPeer>.NextClient { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
    ulong ReflectionTransportFlow.IPort<ReflectionTransportPeer>.NextHost { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Client { get { return IsClient; } }
    int ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ManualPeer { get { return manualPeer; } }
    uint ReflectionTransportFlow.IPort<ReflectionTransportPeer>.EnvelopeBinding { get { return LocalOriginBinding(); } }
    float ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Now { get { return Time.unscaledTime; } }
    int ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Frame { get { throw new NotSupportedException(); } }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ScopeCurrent(ReflectionTransportFlow.ScopeState scope) {
        return scope!=null && ReferenceEquals(scope,fixtureReflectionScope);
    }
    ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CaptureScope() { throw new NotSupportedException(); }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.IdentityCurrent(ReflectionTransportPeer peer) {
        ReflectionTransportPeer current;
        return reflectionTransportPeers.TryGetValue(peer.handle,out current) && ReferenceEquals(current,peer)
            && peer.delivery!=null && peer.delivery.Route.WireSession==wireSessionId && peer.delivery.Route.Floor==myFloor;
    }
    ReflectionTransportPeer ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CapturePeer(int handle) { throw new NotSupportedException(); }
    byte[] offlineAccept;
    bool receivingOfflineOffer;
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Send(ReflectionTransportPeer peer,byte[] packet){
        if(!receivingOfflineOffer || offlineAccept!=null) throw new NotSupportedException();
        offlineAccept=packet;
        return true;
    }
    void EstablishFixtureLink(EtgMultiplayerPlugin client, ReflectionTransportPeer hostPeer,
        ReflectionTransportPeer clientPeer, ProjectileReflectionDeliveryRoute route) {
        hostPeer.handle=clientPeer.handle=1;
        hostPeer.scope=fixtureReflectionScope;
        clientPeer.scope=client.fixtureReflectionScope;
        clientPeer.scope.session=route.WireSession;
        clientPeer.scope.floor=route.Floor;
        clientPeer.scope.slot=route.Remote.Slot;
        clientPeer.scope.binding=route.Remote.ConnectionGeneration;
        clientPeer.identityBinding=route.Local.ConnectionGeneration;
        hostPeer.binding=route.Remote.ConnectionGeneration;
        hostPeer.slot=route.Remote.Slot;
        clientPeer.slot=route.Local.Slot;
        hostPeer.clientGeneration=clientPeer.clientGeneration=1;
        hostPeer.hostGeneration=clientPeer.hostGeneration=1;
        hostPeer.challenge=clientPeer.challenge=route.Stream;
        if(hostPeer.ready || clientPeer.ready) throw new Exception("unaccepted link started ready");
        client.receivingOfflineOffer=true;
        try {
            ReflectionTransportFlow.Receive(client,ProjectileReflectionTransportWire.EncodeOffer(
                ProjectileReflectionTransportWire.Offer,1,route.Stream,1,route),1);
        } finally { client.receivingOfflineOffer=false; }
        if(!clientPeer.ready || hostPeer.ready || client.offlineAccept==null)
            throw new Exception("real Offer must admit only the client and produce Accept");
        ReflectionTransportFlow.Receive(this,client.offlineAccept,1);
        client.offlineAccept=null;
        if(!hostPeer.ready || !hostPeer.delivery.Route.Same(clientPeer.delivery.Route.Reverse()))
            throw new Exception("real Accept must admit the host on the same route");
    }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Release(ReflectionTransportPeer peer,ProjectileReflectionMessageDelivery channel){ ReleaseLeaseChannel(peer,channel); }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Retired(){throw new NotSupportedException();}
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Rejected(){throw new NotSupportedException();}
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.HasConsumer { get { return true; } }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ApplyPending(ReflectionTransportPeer peer){ApplyPendingProjectileReflectionSnapshots(peer);}
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Dispatch(ReflectionTransportPeer peer,ProjectileReflectionMessage m){
        return m.Kind==ProjectileReflectionMessageKind.Snapshot
            ? HandleProjectileReflectionSnapshot(peer,m.Snapshot) : HandleInboundProjectileReflection(peer,m);
    }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.RetryAndPublish(ReflectionTransportPeer peer,float now,ProjectileReflectionMessageDelivery channel){throw new NotSupportedException();}
'@
        (Part (Source ProjectileReplicaLifecycle) 'internal void ApplyProjectileVisual(' 'port.ApplyMeduziProjectileVisual(state.id, projectile);').
            Replace('internal void ApplyProjectileVisual(Port port,','private void ApplyProjectileVisual(').
            Replace('ApplyProjectilePlayerCollision(port, ','ApplyProjectilePlayerCollision(').Replace('port.','')
        '}'
        $engine
        'var port = (ReflectionTransportFlow.IPort<ReflectionTransportPeer>)this; ReflectionTransportFlow.Inbound<ReflectionTransportPeer> inbound;'
        $dispatchLoop[0].ToString().Replace('Peek(port', 'ReflectionTransportFlow.Peek(port').
            Replace('Consume(port','ReflectionTransportFlow.Consume(port').Replace('grantDispatch','reflectionTransportGrantDispatch')
        'return budget.consumed; }'
        Part $r28 '    static int checks,failures;' '    void Run(){'
        'void Decision(NetworkProjectile state,ProjectileReflectionReplicaState snapshot){new ReflectionReplicaAdapter(this).Decision(state,snapshot);}'
@'
    void Warm(NetworkProjectile state,ReflectionTransportPeer peer) {
        var snapshot=state.reflection;
        var alloc=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        long bytes=0;
        for(int i=0;i<8192+512;i++){
            if(i==512)bytes=alloc();
            Decision(state,snapshot);
            if(!HandleProjectileReflectionSnapshot(peer,snapshot))throw new Exception("duplicate");
            TickClientReflectionPrediction(state,state.projectile,Time.unscaledTime,0f);
            ApplyProjectileVisual(state);
        }
        bytes=alloc()-bytes;
        Console.WriteLine("R33B decision/duplicate/convergence iterations=8192 allocatedBytes="+bytes);
        Check(bytes==0 && state.reflectionPrediction.Phase==ClientReflectionPredictionPhase.Converging
            && clientReflectionPending.Count==1 && reflectionSnapshotsApplied==1,"guard GC or state");
    }
    void CheckPending(ProjectileReflectionDeliveryRoute route,ProjectileReflectionRequest request,
        ProjectileReflectionReplicaState first,ProjectileReflectionReplicaState second) {
        var p=new Projectile();
        var s=remoteProjectiles[9]=new NetworkProjectile{id=9,projectile=p};
        remoteProjectileIds[p]=9;
        s.reflectionPrediction.Phase=ClientReflectionPredictionPhase.Hitstop;
        s.reflectionPrediction.ExpectedLeaseVersion=request.ExpectedLease.Version;
        clientReflectionPending.Add(new ClientReflectionPending{projectile=p,id=9,request=request});
        Check(ApplyProjectileReflectionSnapshot(first,route) && s.reflectionPrediction.Predicting
            && clientReflectionPending.Count==1 && nativeReflectionMetrics.clientReflectionPostRejectGraceUntil==0,"own +1 grant");
        s.reflectionPrediction.Phase=ClientReflectionPredictionPhase.Flying;
        Check(ApplyProjectileReflectionSnapshot(second,route) && !s.reflectionPrediction.Active
            && clientReflectionPending.Count==0 && nativeReflectionMetrics.clientReflectionPostRejectGraceUntil>Time.unscaledTime,
            "true +2 supersession aborts and grants grace");
        s.reflectionPrediction.Phase=ClientReflectionPredictionPhase.Hitstop;
        Check(ApplyProjectileReflectionSnapshot(first,route) && s.reflectionPrediction.Predicting
            && s.reflection==second,"stale snapshot ignored");
        s.reflection=null; s.reflectionPrediction.ExpectedLeaseVersion=request.ExpectedLease.Version;
        Check(ApplyProjectileReflectionSnapshot(first,route) && !s.reflectionPrediction.Active,
            "no matching pending +1 abort");
    }
'@
        Part $r28 '    void Run(){' '        var hp=reflectionTransportPeers[1]='
@'
        var hp=reflectionTransportPeers[1]=new ReflectionTransportPeer { delivery=new ProjectileReflectionMessageDelivery(route) };
        var cp=c.reflectionTransportPeers[1]=new ReflectionTransportPeer { delivery=new ProjectileReflectionMessageDelivery(route.Reverse()) };
        EstablishFixtureLink(c,hp,cp,route);
        var e=Create(9);
        var s=c.Ask(e);
        var original=c.clientReflectionPending[0].request;
        ProjectileReflectionReplicaState first=null;
        for(int round=1;round<=2;round++) {
            if(round==2) {
                var scope=c.reflectionCallerStack.BeginCaller(c,true);
                scope.immediate=true;scope.deferred=new NativeReflectionDeferredCall{scope=scope};
                try { Check(c.ForwardClientReflectionRequest(s.projectile,new GameActor(),false,1,1,1,0),"second forward"); }
                finally { c.reflectionCallerStack.EndCaller(scope); }
            }
            var request=c.clientReflectionPending[0].request;
            Check(request.DeliverySequence==(ulong)round && request.ExpectedLease.Version==(ulong)round,
                "delivery ordinal / lease "+round);
            Deliver(cp,hp);
            Check(Drain(hp)==1 && e.authority.Phase==ProjectileReflectionPhase.AwaitingApplication
                && nativeReflectionMetrics.hostReflectionGrantsSent==round,"host accepts delivery "+round);
            if(nativeReflectionMetrics.hostReflectionGrantsSent!=round) return;
            s.reflectionPrediction=new ClientReflectionPredictionState{Phase=ClientReflectionPredictionPhase.Flying,
                ExpectedLeaseVersion=(ulong)round,PredictedPos=new Vector2(1,0),HitstopEndUnscaledTime=Time.unscaledTime};
            Deliver(hp,cp);
            Check(c.Drain(cp)==1 && c.executes==round && c.nativeReflectionMetrics.clientReflectionReported==round
                && s.reflectionPrediction.Phase==ClientReflectionPredictionPhase.Converging
                && s.reflectionPrediction.ExpectedLeaseVersion==0 && s.reflectionPrediction.VisualOffset.sqrMagnitude>.0025f,
                "grant execution enters convergence");
            Deliver(cp,hp);
            Check(Drain(hp)==1 && e.endpoint.CanSimulate && e.authority.Phase==ProjectileReflectionPhase.Stable
                && nativeReflectionMetrics.hostReflectionResultsSent==round,"adopt and send Result");
            Deliver(hp,cp);
            Check(c.Drain(cp)==1 && c.nativeReflectionMetrics.clientReflectionConfirmed==round && c.clientReflectionPending.Count==1
                && c.clientReflectionPending[0].confirmed && c.clientReflectionPending[0].nextRequest==(ulong)round,
                "Result before Snapshot retains ordinal");
            var tracker=c.clientReflectionPending[0];
            PublishProjectileReflectionSnapshots(hp.delivery,new Dictionary<uint,ulong>());
            Deliver(hp,cp);
            Check(c.Drain(cp)==1 && c.reflectionSnapshotsApplied==round && s.reflectionLease.Lease.Version==(ulong)round+1
                && s.reflectionPrediction.Phase==ClientReflectionPredictionPhase.Converging
                && s.projectile.collidesWithPlayer && c.nativeReflectionMetrics.clientReflectionPostRejectGraceUntil==0
                && GameManager.Instance.PrimaryPlayer.healthHaver.calls==0,"successful snapshot must not reject");
            Check(c.clientReflectionPending.Count==1 && c.clientReflectionPending[0]==tracker,"tracker survived");
            if(round==1){first=s.reflection;c.Warm(s,cp);}
        }
        var control=new EtgMultiplayerPlugin{IsClient=true,hosting=false,wireSessionId=wireSessionId};
        control.CheckPending(cp.delivery.Route,original,first,s.reflection);
    }
    public static int Run33(){
        new EtgMultiplayerPlugin().Run();
        Console.WriteLine("R33B reflection checks="+checks+" failures="+failures);
        return failures;
    }
} }
'@
        $router = @((Unit ProjectileSnapshotRoute).Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileSnapshotRouter' })
        $newer = @($router.Members | Where-Object { $_.Identifier.ValueText -ceq 'IsNewer' })
        if ($router.Count -ne 1 -or $newer.Count -ne 1) { throw 'Expected exact projectile sequence order owner' }
        'namespace EtgMultiplayer { internal static class ProjectileSnapshotRouter {'
        $newer[0].ToString()
        '} internal static class ReflectionTransportFlow {'
        $transportNames = @('ScopeState','TickBudget','IPort','PeerState','Inbound','Current','Due','Queue','Peek','Consume','Arbitrate',
            'DropChannel','ClosePeer','Clear','EnsureScope','GetPeer','SendOffer','Receive')
        foreach ($name in $transportNames) {
            $part = @($transport[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
            if ($part.Count -ne 1) { throw "Expected real ReflectionTransportFlow.$name" }
            $part[0].ToString()
        }
        '} }'
        foreach ($u in 'Protocol','ReliableStream','ProjectileReflectionTransportWire','ProjectileReflectionHandoff','ProjectileReflectionDelivery',
            'ProjectileReflectionMessages','ProjectileReflectionObservation','ProjectileReflectionState',
            'ProjectileReflectionReplicaState','ProjectileReflectionReplicas','ProjectileReflectionAgunim',
            'ProjectileReflectionLeaseDiscovery') {
                $unit = Unit $u
                if ($u -ceq 'ProjectileReflectionLeaseDiscovery') {
                    $aliases = @($unit.Parent.Usings | Where-Object Alias | ForEach-Object ToString)
                    $unit.ToString().Insert($unit.OpenBraceToken.Span.End - $unit.Span.Start,
                        [Environment]::NewLine + ($aliases -join [Environment]::NewLine))
                } else { $unit.ToString() }
            }
    )
    Compile Reflection $code
}

Plain $PSCommandPath
$scratch = Join-Path $env:TEMP ('.r33b-'+[guid]::NewGuid().ToString('N'))
$beforeTemp,$beforeTmp = $env:TEMP,$env:TMP
$created = (New-Item -ItemType Directory -Path $scratch).CreationTimeUtc
$failed = 0
try {
    Plain $scratch
    $env:TEMP = $env:TMP = $scratch
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    if ($Baseline) { Write-Host 'NEGATIVE CONTROL: both owned sources at HEAD' }
    Friendly
    Reflection
    if ($failed) { throw "R33B failures=$failed" }
    Write-Output 'R33B PASS failures=0 warm=8192 allocatedBytes=0 wire=255 nativeUnityExecution=false network=false'
} finally {
    $env:TEMP,$env:TMP = $beforeTemp,$beforeTmp
    Plain $scratch
    if ((Get-Item -LiteralPath $scratch).CreationTimeUtc -ne $created) { throw 'Scratch changed' }
    foreach ($file in Get-ChildItem -LiteralPath $scratch -Force) {
        if ($file.Name -notmatch '^(Friendly|Reflection)\.(cs|dll)$') {throw "Unexpected file: $file"}
        Plain $file.FullName
        [IO.File]::Delete($file.FullName)
    }
    [IO.Directory]::Delete($scratch,$false)
}
