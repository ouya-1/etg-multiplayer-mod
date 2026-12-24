#requires -Version 7
# Framework csc /langversion:5. Real VFX codecs, consumers, origin admission,
# relay envelopes, black-hole presentation and authority. No Unity or sockets.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($item = Get-Item -LiteralPath $path -Force; $item; ) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $path" }
        if ($item.PSIsContainer) { $item = $item.Parent } else { $item = $item.Directory }
    }
}
Plain $PSCommandPath
. (Join-Path $PSScriptRoot '../Session/test_reconnect_wait.ps1') -B09Projection
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $root 'src')
function Unit($name) {
    $path = $byLeaf.get_Item("$name.cs")
    Plain $path
    $path
}
function Slice($s,$from,$until) {
    $i = $s.IndexOf($from,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $from" }
    $j = $s.IndexOf($until,$i+$from.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $until" }
    $s.Substring($i,$j-$i)
}
$cache = @{}
function Source($name) {
    if (!$cache.ContainsKey($name)) { $cache[$name] = [IO.File]::ReadAllText((Unit "EtgMultiplayer$name")) }
    $cache[$name]
}
function Member($name,$sig) {
    $m = [regex]::Matches((Source $name),'(?ms)^        '+[regex]::Escape($sig)+'.*?^        \}\r?$')
    if ($m.Count -ne 1) { throw "Missing or ambiguous $name $sig" }
    $m[0].Value
}

# Read only test doubles, packet constructors and the allocation meter; never
# invoke the old script (its End-before-ready expectation predates R15B).
$fixture = Join-Path $PSScriptRoot '../Networking/test_r13_a_blackholepresentat.ps1'
Plain $fixture
$a = [IO.File]::ReadAllText($fixture)
$stubs = Slice $a 'using System;' '__PEER__'
$stubs = $stubs.Replace('public class Component {','public class Component : Object {')
$stubs = $stubs.Replace('public class GameObject {',@'
public class MonoBehaviour:Component {}
public struct Color32 { public byte r,g,b,a; public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;} }
public class Renderer { public int sortingOrder; }
public struct Quaternion {
    public static Quaternion identity;
    public static Quaternion Euler(float x,float y,float z){return identity;}
}
public class GameObject:Object {
    public string name; public Component[] parts; public static int scans;
    public void SetActive(bool v){activeSelf=v;}
    public void SetLayerRecursively(int layer){}
    public T[] GetComponentsInChildren<T>(bool includeInactive){scans++;return parts==null?new T[0]:(T[])(object)parts;}
    public T[] GetComponentsInChildren<T>(){throw new Exception("spawn stub should return null");}
'@).Replace('GameObject(string name=""){}','GameObject(string name=""){this.name=name;}')
$stubs = $stubs.Replace('public class Object {','public class Object { public static GameObject Instantiate(GameObject p){return new GameObject();} public static void Destroy(object o,float t){}')
$stubs = $stubs.Replace('public struct Vector2 {',@'
public struct Vector2 {
    public float ToAngle(){return 0;}
    public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x && a.y==b.y;}
    public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);}
'@)
$stubs = $stubs.Replace('public struct Vector3 {',@'
public struct Vector3 {
    public Vector3(float a,float b,float c){x=a;y=b;z=c;}
    public Vector3 QuantizeFloor(float n){return this;}
    public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);}
'@)
$stubs = $stubs.Replace('public class Transform {',@'
public class Transform {
    public Vector3 localPosition,localScale,localEulerAngles; public Transform parent;
    public GameObject gameObject; public Transform Find(string s){return null;}
    public void SetParent(Transform p,bool world){parent=p;}
'@)
$stubs = $stubs.Replace('public class tk2dBaseSprite {',@'
public class tk2dBaseSprite:Component {
    public bool FlipX,FlipY; public Color32 color; public float HeightOffGround; public Renderer renderer;
    public void AttachRenderer(tk2dBaseSprite sprite){}
    public void PlaceAtPositionByAnchor(Vector3 p,Anchor a){}
'@)
$stubs = $stubs.Replace('public class SpeculativeRigidbody:Component','public class SpeculativeRigidbody:MonoBehaviour')
$stubs = $stubs.Replace('public enum CoreDamageTypes {}','public enum CoreDamageTypes {Ice=1}')
$stubs = $stubs.Replace('public class Projectile {','public class Projectile:MonoBehaviour {')
$stubs = $stubs.Replace('public class PlayerController {}',@'
public class GameActor:MonoBehaviour {public void PlayEffectOnActor(){}}
public class PlayerController:GameActor {public List<PassiveItem> passiveItems;public List<PlayerItem> activeItems;}
public class PickupObject:MonoBehaviour {public int PickupObjectId; public ExplosionData data;}
public class PassiveItem:PickupObject {}
public class PlayerItem:PickupObject {}
public class LootEngine {}
public class Exploder {}
public class ScreenShakeSettings {public float magnitude,time;}
public class ExplosionData {
    public GameObject effect; public bool useDefaultExplosion,isFreezeExplosion,playDefaultSFX,rotateEffectToNormal,doScreenShake;
    public float damageRadius; public ScreenShakeSettings ss;
}
public class ExplosionDebrisLauncher {public void Launch(){} public void Launch(Vector2 normal){}}
public class LayerMask {public static int NameToLayer(string name){return 0;}}
public class ResourceCache {public static object Acquire(string name){throw new Exception("unexpected load");}}
public class PickupObjectDatabase {
    public static int reads; public static bool HasInstance=true;
    public static PickupObjectDatabase Instance=new PickupObjectDatabase();
    public readonly List<PickupObject> rows=new List<PickupObject>();
    public List<PickupObject> Objects {get{reads++;return rows;}}
}
public class Shared {public ExplosionData DefaultExplosionData=new ExplosionData{effect=new GameObject("fallback")};}
public class Dungeon {public Shared sharedSettingsPrefab=new Shared();}
'@)
$stubs = $stubs.Replace('public class GameManager {','public class GameManager { public static bool HasInstance=true; public Dungeon Dungeon=new Dungeon();')
$stubs = $stubs.Replace('public static class SpawnManager {',@'
public static class SpawnManager {
    public static GameObject last; public static int calls;
    public static GameObject SpawnVFX(GameObject g,Vector3 p,Quaternion q){last=g;calls++;return null;}
    public static GameObject SpawnVFX(GameObject g,bool ignoresPools){last=g;calls++;return null;}
'@)

$w = Source World
$id = Source IdentityAnnouncements
$context = Slice $a 'const int PacketSize=' 'class AdrenalineRoomState'
$context = $context.Replace('sessionEpoch=4,currentEnvelopeBinding;', 'sessionEpoch=4;').Replace('applyingEffectAttributionSlot,','')
$context = $context.Replace('static Mod Instance;', 'internal static Mod Instance;')
$context = $context.Replace('class Peer {','internal class Peer { public bool transportRecoveryPending,contentVerified,hasIdentity;').Replace('class SuperhotSample', 'internal class SuperhotSample')
$code = @(
    $stubs
    Get-B09Wire403
    Slice (Source Protocol) 'public static class WireProtocol' 'public sealed class RemotePoseGate'
    Slice (Source Transport) 'public struct PeerHandle : IEquatable<PeerHandle>' '// 计划 §5.4'
    Slice (Source Transport) 'public enum SendResult' '// 一次接收尝试'
    # Attached VFX uses the impact rules' EventWindow, not the impact codec or Unity hooks.
    Slice (Source CompatProjectileImpactVfx) 'internal static class CompatProjectileImpactVfxKind' 'internal static class CompatProjectileImpactVfxWire'
@'
public static partial class CompatApi {
    internal static List<object> VisualAssets=new List<object>();
    internal static bool TryResolveVisualAsset<T>(string key,out T obj){obj=default(T);return false;}
    internal static bool TryResolveVisualAssetDigest<T>(ulong digest,out T obj){obj=default(T);return false;}
    internal static bool TryGetVisualAssetKey(Object obj,out string key){key=null;return false;}
}
class CompatPickupWireMap {
    internal const int FirstExternal=824;
    internal int ToWirePickupId(int i){return i;}
}
public partial class EtgMultiplayerPlugin {
    sealed class PoseBufferSlot {
        byte[] b; public PoseBufferSlot(int n){b=new byte[n];}
        public byte[] Rent(int n){return b!=null&&b.Length==n?b:new byte[n];}
        public void Return(byte[] a){}
    }
    const byte MsgBossFlagProgress=0xE9,MsgBossFlagProgressAck=0xEA;
    const int CharacterRelaySize=25;
    readonly PoseBufferSlot bossProgressReceive=new PoseBufferSlot(20),
        bossCharacterReceive=new PoseBufferSlot(CharacterRelaySize),
        bossAckReceive=new PoseBufferSlot(12);
    class Source {public PlayerController player;}
    static Source activePlayerExplosionSource,pendingPlayerExplosionSource;
    static List<object> shadowEffectFrames=new List<object>();
    static int shadowActionDepth,shadowEffectDepth;
    static object nativeExplosionScope;
    static bool IsShadowPlayer(GameActor a){return false;}
    static bool IsShadowProjectile(Projectile p){return false;}
    static bool ExplosionVisualPrefabSafe(GameObject g,int depth){return true;}
    bool HasManualPeer=true;
    readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
    uint localOriginBinding=8,lastRosterEpoch=4;
    CompatPickupWireMap pickupWireMap;
    Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
    tk2dBaseSprite body=new tk2dBaseSprite();
    tk2dBaseSprite BodySpriteFor(int key,GameObject ghost){return body;}
    void LogBoth(string s){}
    bool LocalVitalsReady(){return true;}
    bool BroadcastWorldPacket(byte[] p){throw new Exception("host binding substituted for sender");}
    SendResult TrySendWorldPacketToPeer(byte[] p,PeerHandle h){throw new Exception();}
    int sent; uint sentBinding; byte sentType;
    SendResult SendTo(byte[] packet,PeerHandle target) {
        WireEnvelope envelope;string error;
        if(!EnvelopeCodec.TryRead(packet,packet.Length,out envelope,out error)
            || target.id!=13 || envelope.Floor!=hostFloorCounter || envelope.WireSessionId!=wireSessionId
            || envelope.SessionEpoch!=sessionEpoch)throw new Exception("bad forwarding "+error);
        sent++;sentBinding=envelope.OriginBindingId;sentType=packet[envelope.InnerOffset+4];return SendResult.Sent;
    }
    void DispatchClientWorldPacket(byte[] data,PeerHandle source) {
        byte type=data[4];
        if(type==MsgBlackHoleState || type==MsgBlackHoleEnd)ReceiveBlackHole(data);
        else if(type==CompatExploderVfxWire.Message)HandleCompatExploderVfx(data);
        else if(type==CompatAttachedVfxWire.Message)HandleCompatAttachedVfx(data);
        else if(type==CompatWorldPointVfxWire.Message)HandleCompatWorldPointVfx(data);
        else if(type==MsgCompatPersistentVisual)ReceiveCompatPersistentVisual(data);
        else throw new Exception("bad dispatch");
    }
'@
    $context
    Slice (Source Combat) 'private readonly EtgMultiplayerEffectAttributionState effectAttributionState' 'private void ResetEffectAttributionScope('
    $projectileOwner = [regex]::Matches((Source Projectiles),'(?m)^        private readonly EtgMultiplayerProjectilesState projectilesState = new EtgMultiplayerProjectilesState\(\);')
    if ($projectileOwner.Count -ne 1) { throw 'Expected one projectile state owner' }
    $projectileOwner[0].Value
    'internal sealed class EtgMultiplayerProjectilesState {'
    Slice (Source ProjectilesState) 'internal readonly Dictionary<Projectile, uint> remoteProjectileIds' 'internal readonly Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile> pendingProjectiles'
    '}'
    'class FlippableCover {}'
    Slice $a 'Dictionary<PeerHandle,Peer> peers=' 'void ClearSlotVitalsEquipment('
    Slice $a 'class Ready {' 'void DispatchClientWorldPacket('
    Slice $a 'uint wireSenderBinding;' 'readonly string[] hitSourceBySlot'
    Slice $a 'static int checks;' 'void Receive(byte[] data,PeerHandle source)'
    Slice $a 'static byte[] Hole(' 'void Holes(bool client)'
    'void SendWorldPacket(byte[] b,PeerHandle h){throw new Exception();}'
    'internal static class PacketInput {'
    Member PacketInput 'internal static byte[] CopyOwned('
    '}'
    Member BigShotgun 'private Peer PlayerShotPeer('
    Member BigShotgun 'private bool PlayerShotPeerOnFloor('
    Member Blanks 'private Peer FindPeerBySlot('
    Member PlayerShots 'private static ulong PlayerShotKey('
    # Rebind to the actual announcement cursor, state and authority port.
    $types = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source IdentityAnnouncements)).GetRoot().Members[0].Members
    $cursor = @($types | Where-Object { $_.Identifier.ValueText -ceq 'IdentityAnnouncementCursor' })
    $admission = @($types | Where-Object { $_.Identifier.ValueText -ceq 'IdentityAnnouncementAdmission' })
    if ($cursor.Count -ne 1 -or $admission.Count -ne 1) { throw 'Identity announcement type missing or ambiguous' }
    $cursor[0].ToString()
    'internal static class IdentityAnnouncementAdmission {'
    foreach ($n in 'State','IdentityAnnouncementSequenceCore','ContextCurrent','Current','Admitted') {
        $member = @($admission[0].Members | Where-Object { $_.Identifier.ValueText -ceq $n })
        if ($member.Count -ne 1) { throw "Missing announcement admission member: $n" }
        $member[0].ToString().Replace('Access live', 'IdentityAnnouncementAccess live')
    }
    '}'
    $hostType = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source SessionAuthorityAccess)).
        GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    $access = @($hostType[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'IdentityAnnouncementAccess' })
    if ($hostType.Count -ne 1 -or $access.Count -ne 1) { throw 'Missing actual announcement host/port' }
    'internal struct IdentityAnnouncementAccess {'
    foreach ($n in 'owner','IdentityAnnouncementAccess','State','Wire','Epoch','Client','Hosting','LocalSlot',
        'LocalBinding','Host','Peers','Players','Announcements','RosterEpoch') {
        $member = @($access[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n
        })
        if ($member.Count -ne 1) { throw "Missing announcement port member: $n" }
        $member[0].ToString()
    }
    '}'
    foreach ($n in 'identityAdmission','identityAnnouncements','identityRosterCore','RemoteIdentityAdmitted') {
        $member = @($hostType[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n
        })
        if ($member.Count -ne 1) { throw "Missing announcement host member: $n" }
        $member[0].ToString()
    }
    Member World 'private bool IsWorldSessionEnvelopeReady('
    Member World 'private ushort CurrentWorldFloor('
    Member World 'private bool TryWrapWorldPacketInto('
    Member World 'private bool AdmitWorldEnvelope('
    Member World 'private void DeliverWorldInner('
    Member World 'private void DispatchWorldEnvelope('
    [IO.File]::ReadAllText("$PSScriptRoot/../Networking/fixtures/WorldUnrelatedDelivery.cs.inc")
    Member World 'private void RelayWrappedPoseForOrigin('
    Member World 'private SendResult SendWrappedPoseForOrigin('
    Slice (Source Blanks) 'private readonly WorldReplayOriginContextCore' '// ---- diagnostics'
    (Select-String -LiteralPath (Unit 'EtgMultiplayerBlanks') -Pattern '^        private uint currentEnvelopeBinding ' -CaseSensitive).Line
    'static class DoorLockWire {' + ([regex]::Match((Source DoorLockWire), 'public const byte MsgDoorLockRequest\s*=\s*0xA0;').Value) + '}'
    'static class SharedKeyWire {' + ([regex]::Match((Source SharedKeysCore), 'public const int Size\s*=\s*104;').Value) + '}'
    Slice $w 'private readonly uint[] compatVisualBindings' 'private void HandleClientWorldPacket('
    Member World 'private bool TryGetClientWorldSender('
    Get-B09WorldUplink $w @('packet[4] == CompatAttachedVfxWire.Message','packet[4] == CompatWorldPointVfxWire.Message',
        'packet[4] == CompatExploderVfxWire.Message','packet[4] == MsgCompatPersistentVisual','packet[4] == MsgBlackHoleState || packet[4] == MsgBlackHoleEnd')
@'
    readonly PeerHandle uplink=new PeerHandle{id=12};
    Peer link;
    void Setup(bool client) {
        rosterAnnouncements.AcceptRoster(); Instance=this; IsClient=client; hosting=!client; mySlot=(byte)(client?3:0);
        link=new Peer{assignedSlot=1,originBinding=70,handle=uplink,loadedFloor=1};
        if(client){
            peers[manualPeer]=new Peer{handle=manualPeer};
            Admit(0,10); Admit(1,70);
        } else {
            peers[uplink]=link;
            var other=new Peer{assignedSlot=2,originBinding=71,handle=new PeerHandle{id=13}};
            peers[other.handle]=other;
            remotePlayers[1]=new Peer{assignedSlot=1,originBinding=70};
        }
        ghosts[1]=new GameObject(); ghosts[0]=new GameObject();
        InstallCompatAttachedVfxHooks(new Harmony());
    }
    Peer Admit(byte slot,uint binding) {
        var p=new Peer{assignedSlot=slot,originBinding=binding,floor=myFloor,hasIdentity=true};
        remotePlayers[slot]=p;
        byte mask=(byte)(1<<slot);
        for(int i=0;i<=MaxPeers;i++) if(identityRosterCore.Contains(i)) mask|=(byte)(1<<i);
        identityRosterCore.SetMask(mask);
        identityAnnouncements[slot]=new IdentityAnnouncementCursor{slot=slot,binding=binding,participant=p.participantId,
            wire=wireSessionId,epoch=sessionEpoch,client=true,localSlot=mySlot,host=manualPeer,localBinding=localOriginBinding,
            source=peers[manualPeer],player=p};
        return p;
    }
    void Receive(byte[] wrapped,PeerHandle source) {
        WireEnvelope e; string error;
        if(!EnvelopeCodec.TryRead(wrapped,wrapped.Length,out e,out error))throw new Exception("envelope "+error);
        DispatchWorldEnvelope(wrapped,source,e,null,0);
    }
    void Deliver(byte[] packet,uint binding){Receive(Wrap(packet,binding),IsClient?manualPeer:uplink);}
    const string Key="test:star";
    static CompatPersistentVisualRecord Record(byte slot,uint id){
        return new CompatPersistentVisualRecord{Slot=slot,InstanceId=id,ScaleX=1,ScaleY=1,ScaleZ=1,AssetKey=Key};
    }
    static byte[] Packet(byte op,byte slot,uint seq,uint id) {
        if(op==0x3B) return CompatAttachedVfxWire.Build(slot,new[]{new CompatAttachedVfxWire.Record{
            sourceWireItemId=900,effectKey=Key,eventSeq=seq}},0,1,ProtocolRevision);
        if(op==0x3F) return CompatWorldPointVfxWire.Build(slot,new[]{new CompatWorldPointVfxWire.Record{
            stableKey=CompatWorldPointVfxWire.DefaultItemPoofKey,eventSeq=seq}},0,1,ProtocolRevision);
        if(op==0x3D) return CompatExploderVfxWire.Encode(new CompatExploderVfxWire.Frame{
            OwnerSlot=slot,Sequence=seq,EffectHash=id},ProtocolRevision);
        var r=Record(slot,id);
        return CompatPersistentVisualWire.EncodeAttach(ref r,seq,ProtocolRevision);
    }
    bool Active(byte slot,uint id) {
        CompatPersistentVisualRecord r;
        return compatPersistentVisualController!=null && compatPersistentVisualController.TryGetActive(slot,id,out r);
    }
    void Visuals(bool client,byte op) {
        Setup(client);
        bool persistent=op==0x3E;
        int before=SpawnManager.calls;
        var first=Packet(op,1,1,1); var high=Packet(op,1,500,2);
        Deliver(first,70); Deliver(high,70);
        Check((persistent?Active(1,2):SpawnManager.calls==before+2) && sent==(client?0:2),"first namespace");
        if(client) Admit(1,72); else link.originBinding=72;
        link.lastRx=9;
        var stale=Packet(op,1,900,3);
        Deliver(stale,70); Deliver(stale,0); Deliver(stale,10);
        Deliver(Packet(op,2,1,4),72);
        if(client) {
            Receive(Wrap(stale,72),uplink);
            remotePlayers[1].hasIdentity=false;
            Deliver(stale,72); remotePlayers[1].hasIdentity=true;
        }
        Check(!Active(1,3) && (persistent || SpawnManager.calls==before+2)
            && sent==(client?0:2) && link.lastRx==9,"old, zero, host substitution, wrong slot/source or unadmitted");
        Deliver(first,72); Deliver(first,72); Deliver(stale,70);
        Check((persistent?Active(1,1)&&!Active(1,2):SpawnManager.calls==before+3),"same slot, restarted sequence, duplicate");
        Check(client?sent==0:sent==3 && sentBinding==72 && sentType==op && link.lastRx==0,"original relay envelope, no echo");
        if(!client && op==0x3B)Check(compatAttachedVfxRelay.ForwardedCount==3,"attached forward accounting");
        if(persistent) {
            var detach=CompatPersistentVisualWire.EncodeDetach(1,1,2,ProtocolRevision);
            Deliver(detach,70);Check(Active(1,1),"stale detach");
            Deliver(detach,72);Check(!Active(1,1),"fresh detach");
            var snapshot=CompatPersistentVisualWire.EncodeSnapshot(new[]{Record(0,80),Record(1,81),Record(3,82)},30,ProtocolRevision);
            Deliver(snapshot,72);
            Check(!Active(1,81) && !Active(0,80),"sender snapshot rejected");
            if(client) {
                Deliver(snapshot,11); Check(!Active(1,81),"wrong host");
                Deliver(snapshot,10); Check(Active(0,80) && Active(1,81) && !Active(3,82),"host snapshot, mixed entries");
                Deliver(Packet(op,0,1,92),10); Check(Active(0,92),"host delta");
                var empty=CompatPersistentVisualWire.EncodeSnapshot(null,31,ProtocolRevision);
                Deliver(empty,72);
                Check(Active(1,81),"foreign empty snapshot cannot clear");
                Deliver(empty,10);
                Check(!Active(1,81) && !Active(0,80) && Active(0,92),"legacy empty snapshot preserves observed delta");
                // A host page carries explicit cuts: host delta 1 and peer detach 2.
                Deliver(CompatPersistentVisualWire.EncodeSnapshot(new[]{Record(1,81)},32,ProtocolRevision),10);
                var pages=new byte[1][];
                Check(CompatPersistentVisualWire.EncodePages(new List<CompatPersistentVisualRecord>(),0,
                    new uint[]{1,2,0,0},33,ProtocolRevision,pages,new uint[]{10,72,0,0})==1,"one empty host page");
                Deliver(pages[0],72);
                Check(Active(1,81) && Active(0,92),"foreign empty page cannot clear");
                Deliver(pages[0],10);
                Check(!Active(1,81) && !Active(0,92),"genuine empty host snapshot");
            }
        } else if(client) {
            Deliver(Packet(op,0,1,1),10);Check(SpawnManager.calls==before+4,"host event");
            if(op==0x3D){
                Deliver(Packet(op,255,1,1),72); Check(SpawnManager.calls==before+4,"world not peer");
                Deliver(Packet(op,255,1,1),10); Check(SpawnManager.calls==before+5,"host world event");
            }
        }
        // Real inner handlers and synchronous relay. Include successful registered
        // effects/default poof, misses, persistent Detach and stale input, not
        // snapshot/attach key materialization or allocations inside Unity.
        // Deltas are ordered per instance. Detach the ID probed by the stale attach below.
        var warm=persistent?CompatPersistentVisualWire.EncodeDetach(1,47,1,ProtocolRevision):first;
        int baseCalls=SpawnManager.calls, baseSent=sent;
        Measure((client?"client ":"host ")+op.ToString("X2"),delegate(int i) {
            ProjectileWire.WriteUInt32(warm,op==0x3B?12:8,(uint)(1000+i));
            worldReplayOrigin.AdmitWorldEnvelope(70);
            if(client)DispatchClientWorldPacket(stale,manualPeer);else HandleClientWorldPacket(stale,uplink);
            worldReplayOrigin.AdmitWorldEnvelope(72);
            if(client)DispatchClientWorldPacket(warm,manualPeer);else HandleClientWorldPacket(warm,uplink);
        });
        Check(sent-baseSent==(client?0:N+256) && SpawnManager.calls-baseCalls==(persistent?0:N+256),"warm events actually replay");
        if(persistent) {
            Deliver(Packet(op,1,999,47),72); Check(!Active(1,47),"warm detaches advanced watermark");
            Deliver(Packet(op,1,998,48),72); Check(Active(1,48),"independent older instance remains admissible");
        }
    }
    void Index() {
        Setup(false);
        var db=PickupObjectDatabase.Instance;
        var custom=new GameObject("foreign"); var fallback=GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData.effect;
        for(int i=0;i<4;i++){
            var p=new GameObject().AddComponent<PickupObject>(); p.gameObject.parts=new Component[]{p};
            p.data=new ExplosionData{effect=i==3?custom:new GameObject("other")};
            db.rows.Add(p);
        }
        var hash=CompatExploderVfxWire.HashEffectName(custom.name);
        int reads=PickupObjectDatabase.reads, scans=GameObject.scans;
        var client=new Mod(); client.Setup(true);
        client.Deliver(Packet(0x3D,1,1,hash),70);
        Check(SpawnManager.last==fallback && PickupObjectDatabase.reads==reads && GameObject.scans==scans,"cold client fallback");
        Instance=this;
        Deliver(Packet(0x3D,1,1,hash),70);
        Check(sent==1 && SpawnManager.last==fallback && PickupObjectDatabase.reads==reads && GameObject.scans==scans,
            "cold miss forwards and defaults, no DB or recursive scan");
        TickCompatWorldPointVfx(); Check(GameObject.scans==scans,"shared settings alone");
        for(int i=1;i<=4;i++){
            TickCompatWorldPointVfx(); Check(GameObject.scans==scans+i,"one root per tick");
            reads=PickupObjectDatabase.reads;
            Deliver(Packet(0x3D,1,(uint)i+1,hash),70);
            Check(SpawnManager.last==(i<4?fallback:custom) && PickupObjectDatabase.reads==reads && sent==i+1,"prewarm then cache");
        }
        var packet=Packet(0x3D,1,6,hash);
        int prior=sent;
        Measure("exploder ready tick + cache hit / miss",delegate(int i) {
            TickCompatWorldPointVfx();
            ProjectileWire.WriteUInt32(packet,8,(uint)(100+i));
            ProjectileWire.WriteUInt32(packet,40,(i&1)==0?hash:222u);
            HandleClientWorldPacket(packet,uplink);
            if(SpawnManager.last!=((i&1)==0?custom:fallback))throw new Exception("lookup");
        });
        Check(GameObject.scans==scans+4 && PickupObjectDatabase.reads==reads && sent-prior==N+256,"no rescan or DB reads");
    }
    void BlackHoles() {
        Setup(true); InstallBlackHoleAuthorityHooks(new Harmony());
        var bodies=PhysicsEngine.Instance.AllRigidbodies;
        bodies.Add(new GameObject().AddComponent<SpeculativeRigidbody>());
        remotePlayers.Remove(1);
        int calls=BlackHoleDoer.calls;
        byte[] end=Hole(42,3,true), start=Hole(42,2);
        Receive(Wrap(end,72),uplink); Deliver(end,0);
        Check(pendingBlackHoleEnds.Count==0,"wrong transport and zero");
        Deliver(end,72);Deliver(end,72);
        Check(pendingBlackHoleEnds.Count==1 && !blackHoleTerminals[1].Closed(72,42),"bounded distinct End, not yet admitted");
        remotePlayers[1]=new Peer{assignedSlot=1}; TickBlackHolePresentation();
        Check(pendingBlackHoleEnds.Count==1,"roster without identity");
        Admit(2,72); TickBlackHolePresentation();
        Check(pendingBlackHoleEnds.Count==1 && !blackHoleTerminals[2].Closed(72,42),"different slot cannot claim End");
        remotePlayers.Remove(2);
        var owner=Admit(1,72);
        Deliver(start,72); TickBlackHolePresentation();TickBlackHoleAuthority();
        Check(blackHoleTerminals[1].Closed(72,42) && blackHoleActive.Count==0 && Pixelator.Instance.passes==0
            && BlackHoleDoer.calls==calls && blackHoleNativeFields.Count==0,"End -> identity -> pose -> stale CoreActive");
        // A later binding can overtake identity replacement/slot cleanup.
        Deliver(Hole(43,2,true),74); ClearBlackHolePresentationSlot(1); remotePlayers.Remove(1);
        owner=Admit(1,74); owner.floor=0;TickBlackHolePresentation();
        owner.floor=1;Deliver(Hole(43,1),74);
        Check(blackHoleTerminals[1].Closed(74,43) && blackHoleActive.Count==0,"replacement promoted before pose");
        remotePlayers.Remove(1);
        Deliver(Hole(44,2,true),73); owner=Admit(1,74); Deliver(Hole(44,1),74);
        TickBlackHolePresentation();TickBlackHoleAuthority();
        Check(blackHoleActive.Count==1 && BlackHoleDoer.calls==calls+1,"foreign End cannot poison current");
        remotePlayers.Remove(1); Deliver(Hole(44,0,true),74); remotePlayers[1]=owner; TickBlackHolePresentation();
        Check(blackHoleActive.Count==1,"older End cannot kill newer live view");
        remotePlayers.Remove(1);Deliver(Hole(44,2,true),74); remotePlayers[1]=owner;
        TickBlackHolePresentation();TickBlackHoleAuthority();
        Check(blackHoleActive.Count==0 && BlackHoleDoer.calls==calls+1 && Pixelator.Instance.passes==0,"deferred live End retires before physics");
        for(int i=0;i<3;i++){
            remotePlayers.Remove(1);
            uint id=(uint)(50+i); Deliver(Hole(id,2,true),74);
            if(i==0)myFloor++;else if(i==1)sessionEpoch++;else wireSessionId=Guid.NewGuid();
            owner=Admit(1,74); Deliver(Hole(id,1),74);
            Check(blackHoleActive.Count==1 && pendingBlackHoleEnds.Count==0,"floor, epoch and wire isolation");
            Deliver(Hole(id,2,true),74);
        }
        remotePlayers.Remove(1);
        for(uint i=0;i<100;i++) Deliver(Hole(100+i,2,true),74);
        Check(pendingBlackHoleEnds.Count==PendingBlackHoleLimit,"bounded unresolved Ends");
        owner=Admit(1,74); Deliver(Hole(199,1),74); TickBlackHolePresentation();
        Check(blackHoleActive.Count==0 && pendingBlackHoleEnds.Count==0,"newest retained");
        remotePlayers.Remove(1);Deliver(end,74);ClearBlackHolePresentation();
        Check(pendingBlackHoleEnds.Count==0,"session cleanup");
        owner=Admit(1,74);calls=BlackHoleDoer.calls;
        Measure("End before identity + late CoreActive + ticks",delegate(int i){
            ProjectileWire.WriteUInt32(start,8,(uint)(1000+i));ProjectileWire.WriteUInt32(end,8,(uint)(1000+i));
            owner.originBinding=0;ReceiveBlackHole(end);
            owner.originBinding=74;ReceiveBlackHole(start);
            TickBlackHolePresentation(); TickBlackHoleAuthority();
        });
        Check(blackHoleTerminals[1].Closed(74,1000+N+255) && blackHoleActive.Count==0 &&
            BlackHoleDoer.calls==calls && Pixelator.Instance.passes==0 && blackHoleNativeFields.Count==0,"all warm Ends closed");
        bodies.Clear();
    }
    public static int Main(){
        try {
            Check(Wire403.Revision==255 && Wire403.CompatibilityRevision==403 && ProtocolRevision==255 && WireProtocol.CompatibilityRevision==414,"version");
            var star=new GameObject("star");
            Check(CompatApi.RegisterAttachedVfx(Key,star) && CompatApi.RegisterPersistentVisualAsset(Key,star)
                && CompatApi.RegisterWorldPointVfx(CompatWorldPointVfxWire.DefaultItemPoofKey,star),"assets");
            new Mod().Index();
            foreach(byte op in new byte[]{0x3B,0x3F,0x3D,0x3E}){
                new Mod().Visuals(false,op);new Mod().Visuals(true,op);
            }
            new Mod().BlackHoles();
            Console.WriteLine("R17B checks={0} failures=0 allocatedBytes=0 wire=255 compat=414 nativeUnityExecution=false network=false",checks);
            return 0;
        } catch(Exception e){Console.Error.WriteLine("R17B failures=1 "+e);return 1;}
    }
}}
'@
) -join [Environment]::NewLine

$units = foreach ($name in 'EtgMultiplayerIdentityRosterCore','EtgMultiplayerRosterAnnouncementLedgerCore','EtgMultiplayerEffectAttributionState','EtgMultiplayerCompatAttachedVfx',
    'EtgMultiplayerCompatWorldPointVfx','EtgMultiplayerCompatExploderVfx','EtgMultiplayerCompatPersistentVisual',
    'EtgMultiplayerCompatPersistentVisualUnity','EtgMultiplayerBlackHolePresentation','EtgMultiplayerBlackHoleAuthority',
    'BlackHolePresentationWire','BlackHolePresentationVisual','EtgMultiplayerProjectileWire','EtgMultiplayerPacketSlice') { Unit $name }
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r17b-'+[guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'World.cs'
$exe = Join-Path $dir 'World.exe'
$bridge = Join-Path $dir 'AttachedVfxBridge.cs'
# The co-located scarf transport is independent of every attached-VFX case.
$bridgeText = Slice (Source CompatAttachedVfxBridge) 'using System;' '        // CacheCensus walks the declared fields of this exact per-plugin box.'
$bridgeText += [Environment]::NewLine + '}}'
$temp,$tmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $dir
try {
    Plain $dir
    $env:TEMP=$env:TMP=$dir
    [IO.File]::WriteAllText($cs,$code)
    [IO.File]::WriteAllText($bridge,$bridgeText)
    & "$fw/csc.exe" /nologo /noconfig /utf8output /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169,0162,0660,0661 "/r:$fw/System.dll" "/r:$fw/System.Core.dll" "/out:$exe" $cs $bridge @units
    if ($LASTEXITCODE) { throw "R17B C# 5 compile failed: $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE) { throw "R17B probe failed: $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP=$temp,$tmp
    Plain $dir
    foreach ($file in $cs,$exe,$bridge) {
        if (Test-Path -LiteralPath $file) { Plain $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($dir,$false)
}
