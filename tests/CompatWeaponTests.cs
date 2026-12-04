using System;
using System.Collections.Generic;
using UnityEngine;

// Database calls are recorded; no native Gun, Unity coroutine, or transport is run.
public class PickupObject { public int PickupObjectId; }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class Gun : PickupObject {
    public Transform transform = new Transform(), barrelOffset;
    public tk2dBaseSprite sprite;
    public VFXPool muzzleFlashEffects, CriticalMuzzleFlashEffects, finalMuzzleFlashEffects;
    public bool preventRotation;
    public List<int> DuctTapeMergedGunIDs;
    public ProjectileVolleyData Volley, alternateVolley;
    public ProjectileVolleyData RawSourceVolley { get { return Volley; } }
    public ProjectileModule DefaultModule = new ProjectileModule();
    public ProjectileModule singleModule { get { return DefaultModule; } }
}
public class VFXPool {
    public int Spawns;
    public void SpawnAtPosition(Vector3 pos,float rot,Transform anchor,Vector2 first,Vector2 second,float height,bool keepReferences){Spawns++;}
    public void RemoveDespawnedVfx() { }
}
public class Projectile : Component {
    public string name; public tk2dBaseSprite sprite;
    public T GetComponentInChildren<T>(bool inactive) where T:class { return sprite as T; }
}
public class ProjectileModule {
    public enum ShootStyle { Normal, Charged, SemiAutomatic } public ShootStyle shootStyle;
    public class ChargeProjectile { public Projectile Projectile; public bool UsesOverrideMuzzleFlashVfxPool; public VFXPool OverrideMuzzleFlashVfxPool; }
    public List<Projectile> projectiles = new List<Projectile>(); public Projectile finalProjectile;
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>(); public ProjectileVolleyData finalVolley;
    public Projectile GetCurrentProjectile() { return projectiles[0]; }
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public static class PickupObjectDatabase {
    public static List<PickupObject> Objects; public static readonly List<int> Reads = new List<int>();
    public static PickupObject GetById(int id) { Reads.Add(id); return id >= 0 && id < Objects.Count ? Objects[id] : null; }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        const int PacketSize=24, Magic=0x47544d50, MaxPeers=3; const float PeerTimeout=10;
        const byte ProtocolRevision=255, MsgWeaponDescriptor=0x14;
        bool IsClient, hosting=true, sessionStarted=true; byte mySlot=1; int myFloor=1, hostFloorCounter=1;
        Guid wireSessionId=Guid.NewGuid(); uint sessionEpoch=1;
        CompatPickupWireMap pickupWireMap;
        class Peer { public int assignedSlot=1; public uint originBinding=3; public bool remoteGunGated, hasRemoteOverrideColor, hasRemoteFlatColor;
            public PeerHandle handle; public float lastRx; public ushort remoteGunId, remoteGunSprite, remoteGunAngle, remoteOperationId;
            public uint remoteMuzzleOverrideAddress; public byte remoteGunState, remotePhase, remoteOperationFlags;
            public Vector2 remoteGunOffset; public Color remoteOverrideColor, remoteFlatColor; }
        struct PeerHandle { public int id; }
        Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>(); Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        class NetworkProjectile { public byte kind,module,variant; public ushort template; public int owner; }
        class BeholsterTentacleController { public int GunId; public Projectile OverrideProjectile; }
        class AIActor { public BeholsterTentacleController[] tentacles; public T[] GetComponentsInChildren<T>(bool inactive){return tentacles as T[];} }
        class EnemyState { public AIActor actor; } const int BeholsterChildTentacles=6; const byte BeholsterOverrideProjectileKind=3;
        bool IsBeholsterChildActor(AIActor actor){return actor!=null;} AIActor ResolveEnemyTemplate(int id){return null;}
        class GunVisualResource { public tk2dSpriteCollectionData collection; }
        GunVisualResource ResolveGunVisual(ushort localId) {
            Gun g=PickupObjectDatabase.GetById(localId) as Gun; return g==null?null:new GunVisualResource { collection=g.sprite.Collection };
        }
        GunVisualResource ResolveGunVisualByHash(ushort h,ushort s) { return null; }
        GunVisualResource ResolveProvenFormGunVisual(ushort id,ushort h,ushort s) { return null; }
        uint LocalOriginBinding() {return 3;}
        void LogBoth(string message) { }
        static int EffectiveGunPickupId(Gun gun) { return gun.PickupObjectId; }
        void WriteDeathPresentation(byte[] pkt,PlayerController p) { } void IngestDeathPresentation(Peer peer,byte[] pkt) { }
        byte GunStateFlags(Gun g,PlayerController p,bool secondary=false) {return 0;} byte GunPhase(Gun g,PlayerController p,bool secondary=false) {return 0;}
        byte SlashPhase(byte ph,Gun g) {return ph;} byte UpdateOperation(byte ph,Gun g,ref ushort id,ref byte last,ref float at) {return 0;}
        uint gunVfxOverrideAddress; byte DrainGunVfxEvents(Gun g,byte phase) {return gunVfxOverrideAddress!=0u?(byte)(FlagFireCaptured|FlagFinalPool|FlagCriticalPool):(byte)0;}
        static bool GunVfxPoolConfigurationEqual(VFXPool a,VFXPool b){return ReferenceEquals(a,b);}
        void IngestRemoteGunOperation(Peer p) { } void DisposeRemoteSecondaryGunVisual(int slot,string reason) { }
        void StartRemoteReloadCasings(int slot,Peer p) { } void RemoteReloadLog(string msg) { }
        class RemoteGunVfxLease { } class GunVfxSpawnScope {public int slot;public VFXPool pool;}
        GunVfxSpawnScope gunVfxSpawnScope; Gun GunTemplateFor(Peer p){return PickupObjectDatabase.GetById(p.remoteGunId) as Gun;}
        Transform RemoteGunVfxMuzzleAnchor(RemoteGunVfxLease lease,Gun g,bool mirrored){return g.transform;}
        static bool GunVfxPoolUsable(VFXPool pool){return pool!=null;}
        // Static entry adapters allow exactly the same cases to run against PR05's original slices.
        uint Address(Gun g,VFXPool pool){uint addr;return TryGunVfxOverrideAddress(g,pool,out addr)?addr:0;}
        NetworkProjectile Describe(Gun g,Projectile live){return DescribeGunShot(g,live,0);}
        Projectile Resolve(NetworkProjectile frame){return ResolvePlayerShotPrefab(frame);}
        byte[] definition,relay; void SendWeaponDescriptor(){definition=BuildWeaponDescriptor();} void SendWorldPacket(byte[] p,PeerHandle to){relay=p;}
        static int checks,failures; static void Check(bool ok,string name){checks++;if(!ok){failures++;Console.WriteLine("FAIL "+name);}}
        static bool Same(byte[] a,byte[] b){if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
        static Gun MakeGun(int id,string name) {
            var atlas=new tk2dSpriteCollectionData{spriteCollectionName=name,spriteDefinitions=new tk2dSpriteDefinition[1]};
            var gun=new Gun{PickupObjectId=id,sprite=new GameObject(name).AddComponent<tk2dSprite>()};gun.sprite.Collection=atlas;
            var shot=new GameObject(name+" shot").AddComponent<Projectile>();shot.name=shot.gameObject.name;shot.sprite=gun.sprite;
            gun.DefaultModule.projectiles.Add(shot);return gun;
        }
        class End {
            public readonly EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(); public readonly List<PickupObject> slots=new List<PickupObject>();
            public readonly Gun a,b,lamp; public readonly Peer peer=new Peer{handle=new PeerHandle{id=1}};
            public End(int ai,int bi) {
                for(int i=0;i<=Math.Max(999,Math.Max(ai,bi));i++)slots.Add(null);
                slots[ai]=a=MakeGun(ai,"A");slots[bi]=b=MakeGun(bi,"B");slots[0]=lamp=MakeGun(0,"Lamp");
                foreach(int stock in new[]{1,2,3}) slots[stock]=MakeGun(stock,"stock");
                slots[73]=new PickupObject{PickupObjectId=73}; slots[999]=MakeGun(999,"unmapped decoy");
                var catalog=new CompatPickupCatalog();catalog.Register("test:a",ai);catalog.Register("test:b",bi);
                p.pickupWireMap=CompatPickupWireMap.Build(slots,catalog);
#if PR06
                p.pickupWireMap.BindShadowGuns(slots,new Gun[]{lamp,(Gun)slots[1],(Gun)slots[2],(Gun)slots[3]},catalog,new HashSet<int>{ai,bi});
#endif
                byte[] offer=new byte[16];var old=Pr05Map.Build(slots,catalog);CompatCatalogHello.Write(offer,0,old.CatalogStamp,old.LayoutStamp);
#if PR05
                Check(!CompatCatalogHello.Matches(offer,0,true,p.pickupWireMap.CatalogStamp,p.pickupWireMap.LayoutStamp),"PR05 cannot negotiate weapon semantics");
#else
                Check(!CompatCatalogHello.Matches(offer,0,p.pickupWireMap.CatalogStamp,p.pickupWireMap.LayoutStamp),"PR05 cannot negotiate weapon semantics");
#endif
                p.remotePlayers.Add(1,peer);p.peers.Add(peer.handle,peer);p.peers.Add(new PeerHandle{id=2},new Peer{assignedSlot=2});
            }
            public void Select(Gun primary,Gun secondary){PickupObjectDatabase.Objects=slots;var player=new GameObject("player").AddComponent<PlayerController>();
                player.CurrentGun=primary;player.CurrentSecondaryGun=secondary;GameManager.Instance=new GameManager{PrimaryPlayer=player};}
        }
        static void Pair(End sender,End receiver) {
            sender.Select(sender.a,sender.b);var p=sender.p;var dest=receiver.p;
            // Use the merged gun's nonzero charge index, not the held gun's ID.
            var pool=new VFXPool();sender.a.DuctTapeMergedGunIDs=new List<int>{sender.b.PickupObjectId};
            sender.b.DefaultModule.chargeProjectiles.Clear();sender.b.DefaultModule.chargeProjectiles.Add(null);
            sender.b.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile{UsesOverrideMuzzleFlashVfxPool=true,OverrideMuzzleFlashVfxPool=pool});
            uint address=p.Address(sender.a,pool);Check(address==(825u|(1u<<24)),"packed merged muzzle address");p.gunVfxOverrideAddress=address;
            var pose=new byte[WeaponFooterOffset+WeaponFooterSize];p.WriteWeaponFooter(pose);var def=p.definition;
            Check(BitConverter.ToUInt16(pose,WeaponFooterOffset+1)==824&&pose[WeaponSecondaryOffset]==1,"primary pose and secondary presence");
            Check(def!=null&&BitConverter.ToUInt16(def,10)==824&&BitConverter.ToUInt16(def,40)==825&&def[57]==1,"dual descriptor is wire not local");
            var live=sender.a.DefaultModule.projectiles[0];var shot=p.Describe(sender.a,live);
            Check(shot!=null&&shot.template==824&&shot.kind==1,"shot template created in wire space");
            receiver.Select(receiver.a,receiver.b);var otherDef=dest.BuildWeaponDescriptor();
            Check(BitConverter.ToUInt16(def,16)==BitConverter.ToUInt16(otherDef,16)&&BitConverter.ToUInt16(def,46)==BitConverter.ToUInt16(otherDef,46),"both content marks independent of local numbering");
            var original=(byte[])def.Clone();dest.HandleClientWeaponDescriptor(def,receiver.peer);dest.IngestWeaponFooter(receiver.peer,pose);
            RemoteWeaponDescriptor d;dest.remoteGunDescriptors.TryGetValue(1,out d);
            Check(receiver.peer.remoteGunId==receiver.a.PickupObjectId&&d!=null&&d.gunId==receiver.a.PickupObjectId&&d.secondaryGunId==receiver.b.PickupObjectId,"local peer and definition views");
            Check(Same(dest.relay,original)&&Same(def,original)&&d!=null&&Same(d.sample,original),"relay and retained identity remain wire");
            Check(dest.Resolve(shot)==receiver.a.DefaultModule.projectiles[0],"template resolves peer resource");
            uint packed=receiver.peer.remoteMuzzleOverrideAddress;var receivedPool=new VFXPool();
            receiver.b.DefaultModule.chargeProjectiles.Clear();receiver.b.DefaultModule.chargeProjectiles.Add(null);
            receiver.b.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile{UsesOverrideMuzzleFlashVfxPool=true,OverrideMuzzleFlashVfxPool=receivedPool});
            dest.ReplayRemoteGunFire(receiver.peer,new RemoteGunVfxLease(),1,90,false,receiver.peer.remoteOperationFlags);
            Check(packed==address&&receivedPool.Spawns==1,"muzzle replay selects peer merged gun and correct charge pool");
            var actor=new AIActor { tentacles=new BeholsterTentacleController[6] };int ix=0;
            foreach(int id in new[]{receiver.b.PickupObjectId,0,1,receiver.a.PickupObjectId,2,3}) {
                actor.tentacles[ix++]=new BeholsterTentacleController{GunId=id,OverrideProjectile=((Gun)receiver.slots[id]).DefaultModule.projectiles[0]};
            }
            var state=new NetworkProjectile{kind=3,template=824,variant=4};
            Check(dest.ResolveBeholsterProjectilePrefab(state,new EnemyState{actor=actor})==receiver.a.DefaultModule.projectiles[0],"Beholster variant order follows wire gun IDs");
        }
#if SHADOW_PULSE
        const int WorldEnvelopeSize=WireProtocol.EnvelopeSize;
        readonly PoseBufferSlot poseSendBuffer=new PoseBufferSlot(WorldEnvelopeSize+WeaponFooterOffset+WeaponFooterSize);
        byte[] relayedPose; void SendTo(byte[] bytes,PeerHandle target){relayedPose=(byte[])bytes.Clone();}
        static void PulsePair(End sender,End receiver) {
            var p=sender.p;var dest=receiver.p;var peer=receiver.peer;
            sender.Select(sender.a,sender.b); p.gunVfxOverrideAddress=0;
            p.primaryShot.Note(sender.a);p.secondaryShot.Note(sender.b);
            ushort first=0,off=0;
            for(int i=0;i<4;i++) {
                var pose=new byte[WeaponFooterOffset+WeaponFooterSize];p.WriteWeaponFooter(pose);
                p.RelayRemotePose(pose,2,new PeerHandle{id=1},5,1);
                var inner=new byte[pose.Length];Array.Copy(p.relayedPose,WorldEnvelopeSize,inner,0,inner.Length);
                receiver.Select(receiver.a,receiver.b);dest.IngestWeaponFooter(peer,inner);
                var secondary=dest.remoteSecondarySamples[1];if(i==0){first=peer.remoteOperationId;off=secondary.operationId;}
                Check(inner[5]==2 && peer.remoteGunId==receiver.a.PickupObjectId && secondary.present && first!=0 && off!=0
                    && peer.remoteOperationId==first && secondary.operationId==off && peer.remoteGunState==(i<3?128:0)
                    && secondary.state==peer.remoteGunState && peer.remotePhase==PhaseIdle && secondary.phase==PhaseIdle
                    && peer.remoteOperationFlags==0 && secondary.operationFlags==0,"both discharges survive host relay, no trigger or fabricated muzzle on copy "+i);
                sender.Select(sender.a,sender.b);
            }
        }
#endif
        static int Main(){var left=new End(825,824);var right=new End(941,940);Pair(left,right);Pair(right,left);
#if SHADOW_PULSE
            PulsePair(left,right);PulsePair(right,left);
#endif
            var p=left.p;var peer=left.peer;left.Select(left.lamp,null);var pose=new byte[WeaponFooterOffset+WeaponFooterSize];p.WriteWeaponFooter(pose);
            var lamp=p.Describe(left.lamp,left.lamp.DefaultModule.projectiles[0]);p.IngestWeaponFooter(peer,pose);
            Check(p.definition[7]==WeaponDescriptorKindGun&&BitConverter.ToUInt16(p.definition,10)==0&&peer.remoteGunId==0&&lamp!=null&&lamp.template==0&&p.Resolve(lamp)==left.lamp.DefaultModule.projectiles[0],"Lamp zero stays real");
            left.Select(null,left.b);p.WriteWeaponFooter(pose);p.IngestWeaponFooter(peer,pose);
            Check(p.definition[7]==WeaponDescriptorKindEmpty&&peer.remoteGunId==65535&&pose[WeaponSecondaryOffset]==0&&BitConverter.ToUInt16(p.definition,40)==65535,"empty both hands unchanged");
            left.Select(left.a,left.b);var valid=p.BuildWeaponDescriptor();
            ushort rev=30;foreach(ushort bad in new ushort[]{73,999,65534,65535}){
                var packet=(byte[])valid.Clone();ProjectileWire.WriteUInt16(packet,8,++rev);ProjectileWire.WriteUInt16(packet,40,bad);
                var prior=p.remoteGunDescriptors[1];p.relay=null;p.HandleClientWeaponDescriptor(packet,peer);
                Check(p.relay==null&&ReferenceEquals(prior,p.remoteGunDescriptors[1]),"invalid secondary not installed or relayed "+bad);
                ProjectileWire.WriteUInt16(packet,8,++rev);ProjectileWire.WriteUInt16(packet,10,bad);ProjectileWire.WriteUInt16(packet,40,825);
                ProjectileWire.WriteUInt16(pose,WeaponFooterOffset+1,bad);PickupObjectDatabase.Reads.Clear();p.IngestWeaponFooter(peer,pose);
                p.relay=null;p.HandleClientWeaponDescriptor(packet,peer);
                Check(peer.remoteGunId==65535&&p.relay==null&&ReferenceEquals(prior,p.remoteGunDescriptors[1]),"invalid primary not installed or relayed "+bad);
                Check(p.Resolve(new NetworkProjectile{kind=1,template=bad})==null&&PickupObjectDatabase.Reads.Count==0,"no DB access on invalid ID "+bad);
            }
#if !PR05
            Check(p.ToWireGunId(-1)==65535&&p.ToWireGunId(65535)==65535&&p.ToWireGunId(65536)==65535&&p.ToWireGunId(73)==65535,"no local wrap or non-gun encode");
            Check(p.FromWireGunId(65536+824)==65535,"wide int event ID must not truncate");
#endif
            Console.WriteLine("weapon checks="+checks+" failures="+failures);return failures==0?0:1;
        }
    }
}
