#requires -Version 7
# #3037: actual snapshot router and original six plugin entry points, with in-memory transport/Unity.
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function TextOf([string]$path) { [IO.File]::ReadAllText((Join-Path $src $path)) }
function Parse([string]$source, [string]$name) {
    $tree = [CSharpSyntaxTree]::ParseText($source,$options,$name)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree
}
function Top([string]$file,[string]$name='EtgMultiplayerPlugin') {
    $result = @((Parse (TextOf $file) $file).GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($result.Count -ne 1) { throw "Expected one $name in $file" }
    $result[0]
}
function Pieces($types,[string]$names) {
    $seen = [Collections.Generic.HashSet[string]]::new()
    foreach ($name in $names.Split(' ')) {
        $hits = @(foreach ($type in @($types)) { $type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $name -cin @($_.Declaration.Variables.Identifier.ValueText)
        } })
        if ($hits.Count -ne 1) { throw "Expected one projected $name, got $($hits.Count)" }
        $member = $hits[0].ToString()
        if ($seen.Add($member)) { $member }
    }
}

$combat = 'Gameplay/Combat'
$weapons = 'Gameplay/ItemsAndOther/Weapons'
$flow = "$combat/EtgMultiplayerProjectileSnapshotRoute.cs"
$target = "$combat/EtgMultiplayerPlayerProjectileTargets.cs"
$domain = Top $flow 'ProjectileSnapshotRouter'
if ($domain.Modifiers.ToString() -cne 'internal static' -or $domain.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $domain.Parent.Members.Count -ne 1) { throw 'Expected a standalone static router, not a plugin partial' }
$owner = Top $target
$entryNames = 'BroadcastProjectileChunk BroadcastProjectilePacket ProjectileChunkScratch WriteProjectileRecord IsProjectileSampleNewer HandleProjectileSnapshot'
$entries = @(Pieces $owner $entryNames)
if (@($entries | Where-Object { $_ -cnotmatch '^private ' }).Count -or
    $owner.BaseList.Types.Type.ToString() -cne 'ProjectileSnapshotRouter.IRuntime') { throw 'Lost private entry or runtime binding' }
$adapters = @($owner.Members | Where-Object { $null -ne $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'ProjectileSnapshotRouter.IRuntime' } | ForEach-Object ToString)
$proto = 'Networking/EtgMultiplayerProtocol.cs'
$projectiles = Top "$combat/EtgMultiplayerProjectiles.cs"
$state = Top "$combat/EtgMultiplayerProjectilesState.cs" EtgMultiplayerProjectilesState
$replica = Top "$combat/EtgMultiplayerProjectileReplicaLifecycle.cs" ProjectileReplicaLifecycle
$replicaHost = Top 'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterCharge.cs'
$replicaPort = @($replicaHost.Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileLifecyclePort' })
if ($replicaPort.Count -ne 1) { throw 'Expected one ProjectileLifecyclePort' }
$receive = Top 'Networking/EtgMultiplayerModReceivePump.cs' DatagramReceiveFlow
$receiveHost = Top 'Networking/EtgMultiplayerChallengeRoomTransport.cs'
$trap = Top "$combat/EtgMultiplayerProjectileTrapBridge.cs"
$native = Top "$combat/EtgMultiplayerProjectileNativeCapture.cs"
$birth = Top "$combat/EtgMultiplayerEnemyProjectileSpeed.cs"
$birthHost = @($birth.Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileBirthHost' })
if ($birthHost.Count -ne 1) { throw 'Expected exactly one ProjectileBirthHost' }
$birthFlow = Top "$combat/EtgMultiplayerProjectileBirthRuntime.cs" 'ProjectileBirthGroupFlow'
# The same-wave lease extraction can relocate the private clock without changing this router's contract.
$clockOwner = @(Get-ChildItem -LiteralPath (Join-Path $src $weapons) -Filter '*.cs' -File |
    Select-String -Pattern '^\s*private sealed class PlayerShotSourceClockCore\b' -List)
if ($clockOwner.Count -ne 1) { throw "Expected one production player-shot clock, got $($clockOwner.Count)" }
$lease = Top "$weapons/$($clockOwner[0].Filename)"
$clock = @($lease.Members | Where-Object { $_.Identifier.ValueText -ceq 'PlayerShotSourceClockCore' })[0]
$records = @($projectiles.Members | Where-Object { $_.Identifier.ValueText -ceq 'NetworkProjectile' })
$stateMembers = 'captureLedger projectileChunks packedProjectileChunks remoteProjectiles pendingProjectiles preparedProjectiles removedProjectileIds lateCreateProjectileIds lateCreateProjectileOrder projectileSourceOffset projectileSnapshotsReceived replicaPresentationTime birthGroupLedger birthGroupTraceRows birthGroupTraceHead birthGroupTraceCount birthGroupSealsReceived clientProjectileStatePool replicaMetrics ProjectileReplicaMetricsCore RecordLateCreateExpiry projectileLateCreateExpired'
$recordMembers = 'id projectile owner kind flags template module variant position velocity damage damageTypes spriteId angle scale stoppingTrailLifetime sequence sourceMillis birthGroupKey receivedAt clockCalibration clock relocateFrame lastPacket silence clientSnapped clientPendingSampleTime clientHasPendingSample motion clientLoopClip loopAnimElapsed'
$projection = @(
    'using System; using System.Collections.Generic; using UnityEngine;'
    'using BirthHost = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileBirthHost;'
    'using Port = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileLifecyclePort;'
    'using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;'
    'namespace EtgMultiplayer {'
    'internal sealed class ParticipantIdentityFlow {'
    Pieces (Top 'Session/EtgMultiplayerIdentity.cs' ParticipantIdentityFlow) 'ProtocolRevision'
    '} internal sealed class DatagramReceiveFlow {'
    Pieces $receive 'SampleArrivalTime'
    '} internal sealed class ProjectileReplicaLifecycle {'
    Pieces $replica 'RentClientNetworkProjectile PruneLateCreateProjectiles AcceptLoopSnapshot'
    '}'
    'internal static class ProjectileBirthGroupFlow {'
    Pieces $birthFlow 'HandleBirthGroupSeal BirthGroupTraceRecord'
    '}'
    'public static class WireProtocol {'
    Pieces (Top $proto WireProtocol) 'Magic Revision EnvelopeSize CompatibilityRevision'
    '}'
    (Top $proto ShotRecordLayout).ToString()
    'internal sealed class EtgMultiplayerProjectilesState {'
    Pieces $state $stateMembers
    '}'
    "public partial class EtgMultiplayerPlugin $($owner.BaseList) {"
    $entries
    $adapters
    Pieces $projectiles 'projectilesState MsgProjectileSnapshot ProjectileHeaderSize ProjectileSourceOffset ProjectileRecordSize MaxProjectileSnapshotRecords TrapOwnerFamily birthGroupOff birthGroupTrace BirthGroupTraceCapacity'
    Pieces (Top 'Session/EtgMultiplayerSessionAuthorityAccess.cs') 'ProtocolRevision'
    Pieces (Top 'Runtime/EtgMultiplayerMod.cs') 'Magic PluginVersion'
    Pieces (Top 'World/EtgMultiplayerChallengeRoomEffects.cs') 'RoomChallengeProjectileKind'
    Pieces (Top 'Session/EtgMultiplayerModNetworkHeartbeat.cs') 'IsClient'
    Pieces $receiveHost 'receiveFlow SampleArrivalTime'
    Pieces (Top 'Diagnostics/EtgMultiplayerProfiler.cs') 'ProfileEntityRecords'
    Pieces $birth 'HandleBirthGroupSeal BirthGroupTraceRecord'
    'internal struct ProjectileBirthHost {'
    Pieces $birthHost 'Revision TraceEnabled Frame Now'
    '}'
    Pieces $replicaHost 'projectileReplicaLifecycle RentClientNetworkProjectile PruneLateCreateProjectiles AcceptLoopSnapshot'
    'internal struct ProjectileLifecyclePort {'
    Pieces $replicaPort[0] 'owner ProjectileLifecyclePort State CorpseProjectileKind TrapBulletHash MatchesCorpseSprite'
    '}'
    Pieces $trap 'IsTrapOwner TrapBulletHash'
    Pieces $native 'CorpseCollectionKey HasValidCorpseSpriteFrame MatchesCorpseSprite'
    Pieces $lease 'playerShotSourceClock'
    'private sealed class PlayerShotSourceClockCore {'
    Pieces $clock 'sourceClockAnomalies Anomalies NetGaps SourceStalls Relocations RecordAnomaly RecordGap RecordRelocation'
    '}'
    'internal sealed class NetworkProjectile {'
    (Pieces $records $recordMembers)
    # Count allocations of records without substituting any production receive/borrow logic.
    'internal static int constructions; public NetworkProjectile() { constructions++; }'
    '} } }'
) -join [Environment]::NewLine

$stubs = @'
using System;
namespace HarmonyLib { }
namespace UnityEngine {
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 one { get { return new Vector2(1,1); } }
    }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
    }
    public static class Mathf { public static float Repeat(float x,float n) { return (float)(x-Math.Floor(x/n)*n); } }
    public static class Time { public static float unscaledTime; public static int frameCount; }
}
public enum CoreDamageTypes : int { None = 0 }
public class tk2dSpriteAnimationClip {}
public class tk2dSpriteDefinition { public string name; public bool Valid; }
public class tk2dSpriteCollectionData {
    public string spriteCollectionGUID, spriteCollectionName, name; public tk2dSpriteDefinition[] spriteDefinitions;
    public tk2dSpriteCollectionData inst { get { return this; } }
}
public class tk2dBaseSprite { public tk2dSpriteCollectionData Collection; public int spriteId; }
public class Projectile { public tk2dBaseSprite sprite; public static int constructions; public Projectile() { constructions++; } }
public class AIBulletBank { public T GetComponent<T>() where T: class { return null; } }
public class ForgeHammerController {}
public class BossStatuesController { public AIBulletBank bulletBank; }

namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private bool HasManualPeer = true, profileEnabled = true, transportResult = true;
        private double currentDatagramQueueDelay;
        private sealed class Profile { public long profileEntityRecords; }
        private readonly Profile profilerState = new Profile();
        private byte[] sent; private int sends;
        private bool BroadcastWorldPacket(byte[] packet) { sends++; sent=packet; return transportResult; }
    }
}
'@

$fixture = @'
using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private static int checks, negatives;
        private static void Check(bool ok, string label) {
            if (!ok) throw new Exception(label);
            checks++;
        }
        private static void Negative(bool ok, string label) { Check(ok,label); negatives++; }
        private static bool Near(float a,float b) { return Math.Abs(a-b)<0.0001f; }
        private static bool EqualBytes(byte[] a,byte[] b) {
            if (a.Length!=b.Length) return false;
            for (int i=0;i<a.Length;i++) if (a[i]!=b[i]) return false;
            return true;
        }
        private static NetworkProjectile Shot(uint id) {
            return new NetworkProjectile { id=id, owner=0x1234, kind=2, flags=3, template=0x3344,
                module=0x56, variant=0x78, position=new Vector3(1.25f,-2.5f,8f), velocity=new Vector2(-3f,4.5f),
                damage=6.25f, damageTypes=(CoreDamageTypes)unchecked((int)0x80000002u), spriteId=0x1357, angle=-90f,
                scale=new Vector2(1.75f,0.5f), stoppingTrailLifetime=0.375f };
        }
        // Independent little-endian encoder. All fixture shots use -90 degrees (270 -> 49151).
        private static byte[] Raw(uint sequence,uint millis,bool birth,params NetworkProjectile[] list) {
            using (MemoryStream bytes=new MemoryStream())
            using (BinaryWriter w=new BinaryWriter(bytes)) {
                w.Write(0x4D475445u); w.Write((byte)0x30); w.Write((byte)255);
                w.Write((byte)list.Length); w.Write((byte)(birth?1:0)); w.Write(sequence); w.Write(millis);
                foreach (NetworkProjectile s in list) {
                    w.Write(s.id); w.Write((ushort)s.owner); w.Write(s.kind); w.Write(s.flags); w.Write(s.template);
                    w.Write(s.module); w.Write(s.variant); w.Write(s.position.x); w.Write(s.position.y);
                    w.Write(s.velocity.x); w.Write(s.velocity.y); w.Write(s.damage); w.Write((int)s.damageTypes);
                    w.Write(s.spriteId); w.Write((ushort)49151); w.Write(s.scale.x); w.Write(s.scale.y); w.Write(s.stoppingTrailLifetime);
                }
                return bytes.ToArray();
            }
        }

        private static void VerifyWire() {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(), other=new EtgMultiplayerPlugin();
            NetworkProjectile unused=Shot(99), a=Shot(0x11223344u), b=Shot(0x8899AA11u);
            List<NetworkProjectile> list=new List<NetworkProjectile>{unused,a,b};
            byte[] raw=p.ProjectileChunkScratch(1); raw[7]=1;
            p.BroadcastProjectileChunk(list,1,1,503u);
            Check(raw.Length==68 && object.ReferenceEquals(raw,p.sent) && EqualBytes(raw,Raw(1,503,false,a)), "0x30 single: every header and record byte");
            Check(a.sourceMillis==503 && unused.sourceMillis==0 && b.sourceMillis==0 && p.sends==1, "source sampled for exactly requested range");
            byte[] standalone=new byte[58]; standalone[2]=0xAA; standalone[55]=0xBB;
            p.WriteProjectileRecord(standalone,3,a);
            byte[] copied=new byte[52]; Buffer.BlockCopy(standalone,3,copied,0,52);
            byte[] record=new byte[52]; Buffer.BlockCopy(raw,16,record,0,52);
            Check(standalone[2]==0xAA && standalone[55]==0xBB && EqualBytes(copied,record), "birth encoder offset and width");
            p.BroadcastProjectileChunk(list,1,2,504);
            byte[] packed=p.sent, expanded=new byte[120];
            Check(packed.Length==74 && packed[6]==0x82 && BitConverter.ToUInt16(packed,68)==1 &&
                BitConverter.ToUInt32(packed,70)==b.id && ShotRecordLayout.IsCompleteAt(packed,0,packed.Length,0x30), "packed two, exact tag/mask/payload");
            ShotRecordLayout.ExpandIntoAt(packed,0,packed.Length,0x30,expanded);
            Check(EqualBytes(expanded,Raw(2,504,false,a,b)) && a.sourceMillis==504 && b.sourceMillis==504,"packed chunk expands to golden bytes");
            p.BroadcastProjectileChunk(list,1,2,505);
            Check(object.ReferenceEquals(packed,p.sent) && object.ReferenceEquals(packed,p.projectilesState.packedProjectileChunks[18]),"packed cache reused");
            Check(!object.ReferenceEquals(raw,other.ProjectileChunkScratch(1)) && other.projectilesState.captureLedger.Sequence==0,"per-session scratch and sequence");
            p.transportResult=false;
            Negative(!p.BroadcastProjectilePacket(raw) && object.ReferenceEquals(p.sent,raw) && p.sends==4,"failed send forwarded exactly once without extra sequence");
            b.owner++; b.kind++; b.template++; b.position=new Vector3(6,7,8); b.velocity=new Vector2(8,9); b.damage++;
            b.damageTypes=0; b.spriteId++; b.scale=new Vector2(4,5); b.stoppingTrailLifetime++;
            List<NetworkProjectile> max=new List<NetworkProjectile>(); for (int i=0;i<22;i++) max.Add(i%2==0?a:b);
            p.BroadcastProjectileChunk(max,0,22,506);
            Check(p.sent.Length==1160 && p.sent[6]==22 && object.ReferenceEquals(p.sent,p.ProjectileChunkScratch(22)) &&
                EqualBytes(p.sent,Raw(4,506,false,max.ToArray())), "all columns vary: uncompressed 22-row budget");
        }

        private static void VerifyAdmissionAndGroups() {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(); EtgMultiplayerProjectilesState s=p.projectilesState;
            Time.unscaledTime=20f; Time.frameCount=7;
            NetworkProjectile tomb=Shot(10), extra=Shot(11), next=Shot(12), last=Shot(13);
            NetworkProjectile spare=new NetworkProjectile(); spare.birthGroupKey=90; s.clientProjectileStatePool.Push(spare);
            byte[] ordinary=Raw(1,600,false,tomb), explicitBirth=Raw(2,600,true,tomb);
            List<byte[]> bad=new List<byte[]> { null, new byte[15], new byte[69], Raw(0,600,false), Raw(513,600,false), Raw(1,0,false), Raw(1,0,true,tomb) };
            for (int j=0;j<4;j++) {
                byte[] damaged=(byte[])ordinary.Clone(); damaged[new int[]{0,4,5,7}[j]]^=(byte)(j==3?2:1); bad.Add(damaged);
            }
            byte[] rawPacked=(byte[])ordinary.Clone(); rawPacked[6]|=0x80; bad.Add(rawPacked);
            foreach(byte[] packet in bad) {
                long prior=s.captureLedger.ShapeRejected; p.HandleProjectileSnapshot(packet);
                Negative(s.captureLedger.ShapeRejected==prior+1,"invalid frame shape");
            }
            Check(p.profilerState.profileEntityRecords==0 && !s.projectileSourceOffset.Has && s.birthGroupSealsReceived==0,"shape rejection before clock/profile/seal");
            s.removedProjectileIds.Add(tomb.id);
            int born=NetworkProjectile.constructions, bodies=Projectile.constructions;
            p.HandleProjectileSnapshot(ordinary);
            Negative(s.captureLedger.TombstoneSkips==1 && s.birthGroupLedger.OpenGroupCount==0 && s.pendingProjectiles.Count==0,"ordinary tombstone never opens a birth group");
            tomb.damage=float.NaN; p.HandleProjectileSnapshot(Raw(2,600,true,tomb)); tomb.damage=6.25f;
            Negative(s.captureLedger.TombstoneSkips==2 && s.birthGroupLedger.OpenGroupCount==0,"malformed explicit tombstone not accounted as member");
            p.HandleProjectileSnapshot(explicitBirth); p.HandleProjectileSnapshot(explicitBirth);
            Check(s.birthGroupLedger.GroupReceivedCount(600)==1 && !s.birthGroupLedger.IsPending(600,tomb.id) && s.birthGroupLedger.HeldInPendingCount==0,"explicit tombstone counted once and terminal");
            Negative(s.captureLedger.TombstoneSkips==4 && s.pendingProjectiles.Count==0 && s.remoteProjectiles.Count==0 &&
                s.preparedProjectiles.Count==0 && s.clientProjectileStatePool.Count==1 && NetworkProjectile.constructions==born && s.birthGroupTraceCount==0, "no resurrection, borrow or trace");
            int attempts=s.projectileSourceOffset.Attempts; long profiled=p.profilerState.profileEntityRecords, received=s.projectileSnapshotsReceived;
            p.HandleProjectileSnapshot(Raw(1,600,false));
            Check(s.birthGroupSealsReceived==1 && s.birthGroupLedger.GroupReceivedComplete(600) &&
                s.birthGroupLedger.DecideGroup(600,20f)==BirthGroupLedger.GroupDecision.CommitSameFrame,"seal completes already-failed member");
            Check(attempts==s.projectileSourceOffset.Attempts && profiled==p.profilerState.profileEntityRecords && received==s.projectileSnapshotsReceived,"seal bypasses source clock and record counters");
            p.HandleProjectileSnapshot(Raw(4,600,true,extra)); // Group is full. Fall through to ordinary pending exactly once.
            Negative(s.birthGroupLedger.LateGroupMembers==1 && s.birthGroupLedger.GroupReceivedCount(600)==1 &&
                object.ReferenceEquals(spare,s.pendingProjectiles[extra.id]) && spare.birthGroupKey==0 && s.birthGroupTraceCount==0 && s.clientProjectileStatePool.Count==0,"failed group claim clears stale key without extra record");
            p.HandleProjectileSnapshot(Raw(4,600,true,extra));
            Negative(NetworkProjectile.constructions==born && s.pendingProjectiles.Count==1 && s.birthGroupLedger.LateGroupMembers==1,"duplicate failed claim not retried");
            p.HandleProjectileSnapshot(Raw(5,601,true,next)); p.HandleProjectileSnapshot(Raw(6,601,true,last));
            Check(s.pendingProjectiles[next.id].birthGroupKey==601 && s.pendingProjectiles[last.id].birthGroupKey==601 &&
                s.birthGroupLedger.HeldInPendingCount==2 && s.birthGroupLedger.GroupReceivedCount(601)==2,"candidate then claim");
            Check(s.birthGroupTraceCount==2 && s.birthGroupTraceRows[0].id==next.id && s.birthGroupTraceRows[1].id==last.id &&
                s.birthGroupTraceRows[1].stage==BirthGroupTraceRow.StageReceive && s.birthGroupTraceRows[0].groupKey==601 && s.birthGroupTraceRows[0].frame==7,"trace only accepted members, in packet order");
            p.HandleProjectileSnapshot(Raw(2,601,false));
            p.HandleProjectileSnapshot(Raw(7,602,false,next));
            Check(s.pendingProjectiles[next.id].birthGroupKey==601 && s.birthGroupTraceCount==2 && s.birthGroupLedger.GroupReceivedComplete(601),"ordinary update keeps membership; no duplicate trace");
            Check(Projectile.constructions==bodies,"snapshot receiver never spawns a native projectile");
        }

        private static void VerifyMapsAndOrdering() {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(); EtgMultiplayerProjectilesState s=p.projectilesState;
            Time.unscaledTime=30f; NetworkProjectile a=Shot(41);
            p.HandleProjectileSnapshot(Raw(uint.MaxValue-1,1000,false,a));
            NetworkProjectile state=s.pendingProjectiles[a.id]; int made=NetworkProjectile.constructions;
            Check(state.projectile==null && s.pendingProjectiles.Count==1 && s.remoteProjectiles.Count==0 && s.preparedProjectiles.Count==0,"first sight pending only");
            Check(state.id==a.id && state.owner==a.owner && state.kind==a.kind && state.flags==a.flags &&
                state.template==a.template && state.module==a.module && state.variant==a.variant &&
                state.position.x==a.position.x && state.position.y==a.position.y && state.position.z==-1f &&
                state.velocity.x==a.velocity.x && state.velocity.y==a.velocity.y && state.damage==a.damage &&
                state.damageTypes==a.damageTypes && state.spriteId==a.spriteId && Near(state.angle,49151f*360f/65535f) &&
                state.scale.x==a.scale.x && state.scale.y==a.scale.y && state.stoppingTrailLifetime==a.stoppingTrailLifetime &&
                state.sequence==uint.MaxValue-1 && state.sourceMillis==1000,"independent golden input: every decoded record field");
            a.damage=9; p.HandleProjectileSnapshot(Raw(uint.MaxValue,1000,false,a));
            Check(object.ReferenceEquals(state,s.pendingProjectiles[a.id]) && state.damage==9 && state.sequence==uint.MaxValue,"pending update in place");
            state.projectile=new Projectile(); s.pendingProjectiles.Remove(a.id); s.preparedProjectiles.Add(a.id,state);
            a.damage=10; p.HandleProjectileSnapshot(Raw(0,1000,false,a));
            Check(state.sequence==0 && state.damage==10 && state.clientSnapped && state.clientHasPendingSample && Near(state.clientPendingSampleTime,30f) &&
                s.remoteProjectiles.Count==0 && s.pendingProjectiles.Count==0 && object.ReferenceEquals(s.preparedProjectiles[a.id],state),"wrap accepted; prepared stays out of both live maps");
            int count=state.motion.coalescedArrivals;
            a.damage=11; p.HandleProjectileSnapshot(Raw(0,1000,false,a)); p.HandleProjectileSnapshot(Raw(uint.MaxValue,1000,false,a));
            Negative(state.damage==10 && state.sequence==0 && state.motion.coalescedArrivals==count,"duplicate and out-of-order cannot overwrite prepared sample");
            Negative(!IsProjectileSampleNewer(0x80000000u,0) && !IsProjectileSampleNewer(9,9) && IsProjectileSampleNewer(0,uint.MaxValue),"signed half-range boundary");
            s.preparedProjectiles.Remove(a.id); s.remoteProjectiles.Add(a.id,state);
            p.HandleProjectileSnapshot(Raw(1,1000,false,a));
            Check(state.damage==11 && state.sequence==1 && object.ReferenceEquals(state,s.remoteProjectiles[a.id]) &&
                s.pendingProjectiles.Count==0 && s.preparedProjectiles.Count==0 && NetworkProjectile.constructions==made,"live update in place; no second record");
            EtgMultiplayerPlugin host=new EtgMultiplayerPlugin(); host.HasManualPeer=false;
            NetworkProjectile spare=new NetworkProjectile(); host.projectilesState.clientProjectileStatePool.Push(spare);
            host.HandleProjectileSnapshot(Raw(1,1000,false,a));
            Check(host.projectilesState.clientProjectileStatePool.Count==1 && !object.ReferenceEquals(spare,host.projectilesState.pendingProjectiles[a.id]),"non-client first sight avoids client pool");
        }

        private static void VerifyRecordAdmission() {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(); EtgMultiplayerProjectilesState s=p.projectilesState;
            Time.unscaledTime=40f;
            NetworkProjectile a=Shot(50); byte[] golden=Raw(1,1000,false,a);
            s.lateCreateProjectileIds.Add(50,41f); s.lateCreateProjectileOrder.Enqueue(50);
            int made=NetworkProjectile.constructions;
            foreach(int off in new int[] {12,16,20,24,28,40,44,48}) {
                byte[] bad=(byte[])golden.Clone(); Buffer.BlockCopy(BitConverter.GetBytes(float.NaN),0,bad,16+off,4);
                p.HandleProjectileSnapshot(bad); Negative(s.pendingProjectiles.Count==0,"invalid numeric component");
            }
            foreach(int off in new int[]{28,48}) {
                byte[] bad=(byte[])golden.Clone(); Buffer.BlockCopy(BitConverter.GetBytes(-1f),0,bad,16+off,4);
                p.HandleProjectileSnapshot(bad); Negative(s.pendingProjectiles.Count==0,"negative damage/trail");
            }
            Check(s.captureLedger.LateCreateAttempts==10 && s.lateCreateProjectileIds.ContainsKey(50) &&
                NetworkProjectile.constructions==made,"marker records attempts before validation without materialization");
            a.id=0; p.HandleProjectileSnapshot(Raw(2,1000,false,a));
            Negative(s.pendingProjectiles.Count==0,"zero entity");
            a.id=50; a.kind=4; p.HandleProjectileSnapshot(Raw(3,1000,false,a));
            Negative(s.pendingProjectiles.Count==0,"challenge without trap owner");
            a.owner=65535; a.kind=6; p.HandleProjectileSnapshot(Raw(4,1000,false,a));
            Negative(s.pendingProjectiles.Count==0,"unknown trap kind");
            a.kind=5; a.template=0; a.variant=0; a.module=0; p.HandleProjectileSnapshot(Raw(5,1000,false,a));
            Negative(s.pendingProjectiles.Count==0,"empty corpse descriptor");
            a.kind=4; p.HandleProjectileSnapshot(Raw(6,1000,false,a));
            Check(s.pendingProjectiles[50].kind==4 && s.lateCreateProjectileIds.ContainsKey(50),"challenge/trap accepted without consuming late-create marker");
            a.id=51; a.kind=5; a.template=1; p.HandleProjectileSnapshot(Raw(7,1000,false,a));
            NetworkProjectile corpse=s.pendingProjectiles[51];
            for(int i=0;i<5;i++) {
                NetworkProjectile changed=Shot(51); changed.kind=5; changed.owner=65535; changed.template=1; changed.module=0; changed.variant=0;
                if(i==0) changed.kind=2; if(i==1) changed.owner--; if(i==2) changed.template++; if(i==3) changed.module++; if(i==4) changed.variant++;
                p.HandleProjectileSnapshot(Raw((uint)(8+i),1000,false,changed));
                Negative(corpse.sequence==7 && corpse.kind==5 && corpse.owner==65535 && corpse.template==1 && corpse.module==0 && corpse.variant==0,"corpse descriptor cannot change in place");
            }
            Time.unscaledTime=41f; p.HandleProjectileSnapshot(Raw(13,2000,false,a));
            Check(corpse.sequence==13 && !s.lateCreateProjectileIds.ContainsKey(50) && s.projectileLateCreateExpired==1,"same corpse refreshes, expired marker pruned");
        }

        private static void VerifyClocks() {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(); EtgMultiplayerProjectilesState s=p.projectilesState;
            NetworkProjectile a=Shot(60); Time.unscaledTime=100f; p.currentDatagramQueueDelay=1.0; s.replicaPresentationTime=7f;
            p.HandleProjectileSnapshot(Raw(1,5000,false,a)); NetworkProjectile state=s.pendingProjectiles[60];
            Check(Near(state.receivedAt,100f) && Near(state.lastPacket,99f) && Near(state.motion.NewestTime,99f) &&
                Near(state.clock.DisplayTime,7f) && state.clockCalibration==0 && s.projectileSourceOffset.Attempts==1, "source sample, TTL, and presentation seed use distinct clocks");
            Time.unscaledTime=100.05f; p.HandleProjectileSnapshot(Raw(2,5000,false,a));
            Check(p.playerShotSourceClock.SourceStalls==1,"repeated source timestamp recorded as source stall");
            Time.unscaledTime=100.25f; p.HandleProjectileSnapshot(Raw(3,5200,false,a));
            Check(p.playerShotSourceClock.NetGaps==1 && Near(state.motion.NewestTime,99.2f) && Near(state.lastPacket,99.25f),"network gap and delayed source mapping");
            int made=NetworkProjectile.constructions;
            for(int i=0;i<2;i++) {
                Time.unscaledTime=100.30f+i*0.05f; p.HandleProjectileSnapshot(Raw((uint)(4+i),(uint)(14000+50*i),false,a));
                Negative(state.sequence==3 && s.projectileSnapshotsReceived==3 && p.playerShotSourceClock.Anomalies==i+1,"unconfirmed clock jump dropped before record");
            }
            Time.unscaledTime=100.40f; p.HandleProjectileSnapshot(Raw(6,14100,false,a));
            Check(s.projectileSourceOffset.Recalibrations==1 && state.clockCalibration==1 && state.sequence==6 &&
                state.motion.Count==1 && Near(state.clock.DisplayTime,Time.unscaledTime-ProjectileMotionHistory.Delay),"third consistent jump recalibrates and resets history");
            a.flags=0x80; Time.unscaledTime=100.45f; p.HandleProjectileSnapshot(Raw(7,14150,false,a));
            Check(state.relocateFrame && state.clock.relocateFrames==1 && p.playerShotSourceClock.Relocations==1 &&
                Near(state.clock.DisplayTime,Time.unscaledTime-ProjectileMotionHistory.Delay) && state.sequence==7 && NetworkProjectile.constructions==made,"relocation reanchors original record");
        }

        private static void RoundTrip(EtgMultiplayerPlugin host,EtgMultiplayerPlugin client,List<NetworkProjectile> list,byte[] expanded) {
            host.BroadcastProjectileChunk(list,0,1,1000); client.HandleProjectileSnapshot(host.sent);
            host.BroadcastProjectileChunk(list,0,2,1000);
            ShotRecordLayout.ExpandIntoAt(host.sent,0,host.sent.Length,0x30,expanded); client.HandleProjectileSnapshot(expanded);
        }
        private static long VerifyWarmPath() {
            EtgMultiplayerPlugin host=new EtgMultiplayerPlugin(), client=new EtgMultiplayerPlugin();
            List<NetworkProjectile> list=new List<NetworkProjectile>{ Shot(1), Shot(2) };
            byte[] expanded=new byte[120]; Time.unscaledTime=10;
            const int warm=4096, rounds=32768;
            for(int i=0;i<warm;i++) RoundTrip(host,client,list,expanded);
            EtgMultiplayerProjectilesState st=client.projectilesState;
            NetworkProjectile a=st.pendingProjectiles[1], b=st.pendingProjectiles[2]; int made=NetworkProjectile.constructions, bodies=Projectile.constructions;
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<rounds;i++) RoundTrip(host,client,list,expanded);
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Check(bytes==0,"warmed packed/unpacked encode, expand and accepted receive allocated: "+bytes);
            Check(st.projectileSnapshotsReceived==2*(warm+rounds) && a.sequence==2u*(warm+rounds) && b.sequence==a.sequence &&
                a.motion.coalescedArrivals==2*(warm+rounds)-1 && b.motion.coalescedArrivals==(warm+rounds)-1,"all measured records accepted, not dropped/no-op");
            Check(NetworkProjectile.constructions==made && Projectile.constructions==bodies && st.pendingProjectiles.Count==2 &&
                object.ReferenceEquals(a,st.pendingProjectiles[1]) && object.ReferenceEquals(b,st.pendingProjectiles[2]),"no added record or native spawn on update");
            return bytes;
        }
        public static string RunSnapshotChecks() {
            Check(WireProtocol.Revision==255 && ProtocolRevision==255 && WireProtocol.CompatibilityRevision==415 &&
                PluginVersion=="0.415.0" && Magic==WireProtocol.Magic && MsgProjectileSnapshot==BirthGroupPolicy.MessageTypeProjectile &&
                ProjectileSourceOffset==12 && ProjectileHeaderSize==16 && ProjectileRecordSize==52,"wire contract");
            Check(!SourceClock.Legacy && !birthGroupOff && birthGroupTrace,"test controls");
            VerifyWire(); VerifyAdmissionAndGroups(); VerifyMapsAndOrdering(); VerifyRecordAdmission(); VerifyClocks();
            long bytes=VerifyWarmPath();
            return "checks="+checks+" negative="+negatives+" warmed rounds=32768 records=98304 allocations="+bytes+" B";
        }
    }
}
'@

$trees = [Collections.Generic.List[SyntaxTree]]::new()
foreach ($file in @($flow,"$combat/EtgMultiplayerProjectileMotion.cs","$combat/EtgMultiplayerProjectileCaptureLedgerCore.cs",
        "$weapons/EtgMultiplayerBirthGroupPolicy.cs",'Networking/EtgMultiplayerProjectileWire.cs')) {
    $trees.Add((Parse (TextOf $file) $file))
}
$trees.Add((Parse $projection 'snapshot-projections.cs'))
$trees.Add((Parse $stubs 'offline-edges.cs'))
$trees.Add((Parse $fixture 'checks.cs'))
$refs = [MetadataReference[]]@(foreach ($file in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) | Sort-Object -Unique)) {
    [MetadataReference]::CreateFromFile($file)
})
$settings = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([OptimizationLevel]::Release)
$compile = [CSharpCompilation]::Create('W1802_'+[Guid]::NewGuid().ToString('N'),$trees,$refs,$settings)
$stream = [IO.MemoryStream]::new()
$envKeys = 'ETGM_SOURCE_CLOCK_LEGACY','ETGM_BIRTH_GROUP_OFF','ETGM_BIRTH_GROUP_TRACE'
$saved = @{}
foreach ($key in $envKeys) { $saved[$key]=[Environment]::GetEnvironmentVariable($key,'Process') }
try {
    $result = $compile.Emit($stream)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $env:ETGM_SOURCE_CLOCK_LEGACY = '0'; $env:ETGM_BIRTH_GROUP_OFF = '0'; $env:ETGM_BIRTH_GROUP_TRACE = '1'
    $dll = [Reflection.Assembly]::Load($stream.ToArray())
    $report = $dll.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunSnapshotChecks').Invoke($null,$null)
    "PASS W18-02 / #3037: C#5 in-memory; $report; wire 255 / compat 415; 0x30, 16+52n bytes before packing."
} finally {
    $stream.Dispose()
    foreach ($key in $envKeys) { [Environment]::SetEnvironmentVariable($key,$saved[$key],'Process') }
}
