# W21-04: compile the complete production reset/owner and world/recovery callers in memory.
# Unity, Harmony installation, coroutine scheduling and transport are instrumented doubles.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME ($lib + '.dll')))
}
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Source([string]$file) { [IO.File]::ReadAllText((Join-Path $root $file)) }
function Tree([string]$s,[string]$name) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$parse,$name) }
function SelectMember($members,[string]$name) {
    $items = @($members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        } else { $_.Identifier.ValueText -ceq $name }
    })
    if ($items.Count -ne 1) { throw "Expected exactly one production member: $name ($($items.Count))" }
    $items[0].ToFullString()
}
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$combat = 'src/Gameplay/Combat/EtgMultiplayerGunSoul'
foreach ($file in @(($combat + 'ResetOwnershipCore.cs'), ($combat + 'Reset.cs'), ($combat + 'World.cs'),
    ($combat + 'WorldRecovery.cs'), ($combat + 'WorldReplayProgressCore.cs'), 'src/Networking/EtgMultiplayerGunSoulResetWire.cs',
    'src/Networking/EtgMultiplayerPacketSlice.cs','src/Networking/EtgMultiplayerDrillRoomWire.cs')) {
    $tree = Tree (Source $file) $file
    $trees.Add($tree)
    if ($file -ceq ($combat + 'Reset.cs') -or $file -ceq ($combat + 'ResetOwnershipCore.cs')) {
        $actual = @($tree.GetRoot().Usings | ForEach-Object { $_.ToString() }) -join ' '
        $expected = if ($file -ceq ($combat + 'Reset.cs')) {
            'using System; using System.Runtime.InteropServices; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using Dungeonator; using HarmonyLib; using UnityEngine;'
        } else { 'using System; using System.Collections; using System.Collections.Generic; using Dungeonator; using HarmonyLib; using UnityEngine;' }
        if ($actual -cne $expected) { throw "Lexical host imports changed: $file" }
    }
}
$protocol = (Tree (Source 'src/Networking/EtgMultiplayerProtocol.cs') 'Protocol').GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'WireProtocol' }
$constants = @('Magic','Revision','CompatibilityRevision' | ForEach-Object { SelectMember $protocol.Members $_ }) -join [Environment]::NewLine
$broadcast = (Tree (Source 'src/World/EtgMultiplayerWorld.cs') 'World').GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'BroadcastWorldPacket' -and $null -eq $_.ExplicitInterfaceSpecifier }
if (@($broadcast).Count -ne 1) { throw 'Missing real world packet buffer caller' }
$trees.Add((Tree ('namespace EtgMultiplayer { public static class WireProtocol {' + $constants +
    '} public partial class EtgMultiplayerPlugin {' + $broadcast.ToFullString() + '} }') 'WireAndBroadcast.cs'))
$native = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using UnityEngine;

namespace HarmonyLib {
    public static class AccessTools {
        private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        public static FieldInfo Field(Type t,string name){return t.GetField(name,Flags);}
        public static MethodInfo Method(Type t,string name){return t.GetMethod(name,Flags);}
        public static MethodInfo Method(Type t,string name,Type[] args){return t.GetMethod(name,Flags,null,args,null);}
        public static MethodInfo EnumeratorMoveNext(MethodInfo original){MoveNextSource=original;return original;}
        public static MethodInfo MoveNextSource;
        public static MethodInfo PropertyGetter(Type t,string name){return t.GetProperty(name,Flags).GetGetMethod(true);}
    }
    public sealed class HarmonyMethod {
        public MethodInfo Method;
        public HarmonyMethod(Type t,string n){Method=AccessTools.Method(t,n);if(Method==null)throw new MissingMethodException(n);}
    }
    public sealed class Harmony {
        public readonly List<string> Records=new List<string>();
        public void Patch(MethodInfo original,HarmonyMethod prefix=null,HarmonyMethod postfix=null,HarmonyMethod transpiler=null) {
            HarmonyMethod h=prefix??postfix??transpiler;
            if(original==null||h.Method.DeclaringType!=typeof(EtgMultiplayer.EtgMultiplayerPlugin)) throw new Exception("Unbound install target");
            Records.Add(original.DeclaringType.Name+"."+original.Name+":"+(prefix!=null?"prefix":postfix!=null?"postfix":"transpiler")+":"+h.Method.Name);
        }
    }
    public class CodeInstruction {
        public object operand; public OpCode opcode;public List<Label> labels=new List<Label>();
        public CodeInstruction(OpCode c,object o=null){opcode=c;operand=o;}
        public CodeInstruction(CodeInstruction i){operand=i.operand;opcode=i.opcode;labels.AddRange(i.labels);}
        public bool LoadsField(FieldInfo f){return object.Equals(f,operand);}
        public bool Calls(MethodInfo m){return object.Equals(m,operand);}
    }
}
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public class Object { public static void Destroy(Object obj){} }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public RoomHandler GetAbsoluteRoom(){return GameManager.Instance.Dungeon.data.Entrance;}
    }
    public class Transform {public Vector3 position; public Transform parent;}
    public class GameObject : Object {
        public bool activeSelf=true;
        public Transform transform=new Transform();
        public void SetActive(bool b){activeSelf=b;}
        public T GetComponent<T>() where T:class {return null;}
        public T[] GetInterfacesInChildren<T>(){return new T[0];}
    }
}
public struct IntVector2 {
    public int x,y; public IntVector2(int x,int y){this.x=x;this.y=y;}
    public static bool operator ==(IntVector2 a,IntVector2 b){return a.x==b.x&&a.y==b.y;}
    public static bool operator !=(IntVector2 a,IntVector2 b){return !(a==b);}
    public override bool Equals(object o){return o is IntVector2 && this==(IntVector2)o;}
    public override int GetHashCode(){return x^(y<<8);}
}
public class AIActor {}
public class SpeculativeRigidbody {public void Reinitialize(){}}
public interface IPlayerInteractable {}
public interface IEventTriggerable {}
public class RoomEventTriggerArea {public List<IEventTriggerable> events=new List<IEventTriggerable>();public void AddGameObject(GameObject value){}}
public class PrototypeDungeonRoom {public enum RoomCategory {NORMAL,BOSS}}
public class PrototypeRoomObjectLayer {public List<PrototypePlacedObjectData> placedObjects=new List<PrototypePlacedObjectData>();}
public class RuntimePrototypeRoomData {
    public List<PrototypeRoomObjectLayer> additionalObjectLayers=new List<PrototypeRoomObjectLayer>();
    public List<PrototypePlacedObjectData> placedObjects=new List<PrototypePlacedObjectData>();public List<object> paths=new List<object>();
}
public class PrototypePlacedObjectData {
    public DungeonPlaceable placeableContents; public DungeonPlaceableBehaviour nonenemyBehaviour;
    public int[] linkedTriggerAreaIDs; public int assignedPathIDx=-1,assignedPathStartNode;
}
public class PathMover {public object Path;public int PathStartNode;public RoomHandler RoomHandler;}
public class DungeonPlaceableBehaviour : GameObject {
    public GameObject InstantiateObjectOnlyActors(RoomHandler r,IntVector2 p,bool defer=false){return new GameObject();}
    public GameObject InstantiateObject(RoomHandler r,IntVector2 p,bool defer=false){return new GameObject();}
}
public class DungeonPlaceable {
    public class Tier {public GameObject GetOrLoadPlaceableObject;}
    public List<Tier> variantTiers=new List<Tier>();
    public GameObject InstantiateObject(RoomHandler r,IntVector2 p,out int variant,int seed,bool actors,bool defer){
        variant=0;return new GameObject();
    }
}
public static class DungeonPlaceableUtility {
    public static GameObject InstantiateDungeonPlaceableOnlyActors(GameObject item,RoomHandler r,IntVector2 p,bool d){return new GameObject();}
}
namespace Dungeonator {
    public class RoomHandler {
        public enum VisibilityStatus{VISIBLE,OBSCURED}
        public VisibilityStatus visibility; public Transform hierarchyParent=new Transform();
        public bool m_hasGivenReward; public List<AIActor> activeEnemies=new List<AIActor>();
        public Dictionary<int,RoomEventTriggerArea> eventTriggerMap=new Dictionary<int,RoomEventTriggerArea>();
        public List<PrototypeRoomObjectLayer> remainingReinforcementLayers=new List<PrototypeRoomObjectLayer>();
        public class Area {public IntVector2 basePosition;public RuntimePrototypeRoomData runtimePrototypeData=new RuntimePrototypeRoomData();
            public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;}
        public Area area=new Area(); public static List<IPlayerInteractable> unassignedInteractableObjects=new List<IPlayerInteractable>();
        public int resets, authored; public void HandleFields(PrototypePlacedObjectData placed,GameObject go){}
        public void RegisterInteractable(IPlayerInteractable i){} public void DeregisterInteractable(IPlayerInteractable i){}
        public IntVector2 GetCenteredVisibleClearSpot(int w,int h){return new IntVector2(2,3);}
        public void ResetPredefinedRoomLikeDarkSouls(){
            resets++; if(EtgMultiplayer.EtgMultiplayerPlugin.GunSoulRoomShouldReset(this)
                && !EtgMultiplayer.EtgMultiplayerPlugin.GunSoulReplayPlacement(this)) authored++;
        }
    }
    public class DungeonData {
        public RoomHandler Entrance=new RoomHandler();
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 p){return Entrance;}
        public object this[IntVector2 p]{get{return CheckInBoundsAndValid(p.x,p.y)?Entrance:null;}}
        public bool CheckInBoundsAndValid(int x,int y){return x>=0 && x<20 && y>=0 && y<20;}
    }
    public class Dungeon {
        public DungeonData data=new DungeonData();public int starts,disposed;public void DarkSoulsReset(){}
        public IEnumerator HandleDarkSoulsReset_CR(PlayerController player,bool flag,int curse) {
            starts++;
            try {
                RoomHandler room=EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetTarget(data);
                EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetCell(room,1,1);
                EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetRooms(room);
                EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetFade(Pixelator.Instance,0.4f,true,0.6f);
                yield return null;
            } finally {disposed++;}
        }
    }
}
public class HealthHaver {
    public float Armor {get;set;} public float CursedMaximum;
    public float GetCurrentHealth(){return 1;}public float GetMaxHealth(){return 2;}
}
public enum PlayerInputState {AllInput,NoInput}
public class PlayerController {
    public HealthHaver healthHaver=new HealthHaver(); public Transform transform=new Transform();public RoomHandler CurrentRoom;
    public bool IsFalling,IsDarkSoulsHollow,IsOnFire;
    public float CurrentFireMeterValue,CurrentPoisonMeterValue,CurrentCurseMeterValue,CurrentDrainMeterValue;
    public PlayerInputState CurrentInputState {get;set;}
    public void DropPileOfSouls(){}public void HandleDarkSoulsHollowTransition(){}public void TriggerDarkSoulsReset(){}
    public int GetInstanceID(){return 17;}public void Reinitialize(){}public void ForceChangeRoom(RoomHandler r){}
    public void DoInitialFallSpawn(float delay){}public void StartCoroutine(IEnumerator e){}
}
public class ExtraLifeItem {public static GameObject LastActivatedBonfire;public void Update(){}}
public static class AkSoundEngine {public static void PostEvent(string name,GameObject go){}}
public class GameManager {
    public static bool HasInstance=true; public static GameManager Instance;
    public Dungeon Dungeon=new Dungeon(); public PlayerController PrimaryPlayer=new PlayerController(); public GameObject gameObject=new GameObject();
    public bool PreventPausing,IsLoadingLevel,paused; public int pauses,unpauses;
    public void PauseRaw(bool value){pauses++;paused=value;}public void ForceUnpause(){unpauses++;paused=false;}
    public class Camera {public void ForceToPlayerPosition(PlayerController p){}}
    public Camera MainCameraController=new Camera();
}
public class Pixelator {
    public static Pixelator Instance{get;set;}public int fades;public float duration,hold;
    public void FadeToBlack(float d,bool reverse,float h=0){fades++;duration=d;hold=h;}
}
'@
$hostFixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;
namespace EtgMultiplayer {
    public struct PeerHandle {public int Id;}
    internal static class EnvelopeCodec {internal static void ReturnAfterSend(byte[] packet){}}
    public partial class EtgMultiplayerPlugin {
        public static EtgMultiplayerPlugin Instance;
        internal const int MaxPeers=3;
        private const uint Magic=WireProtocol.Magic;private const byte ProtocolRevision=WireProtocol.Revision;
        private readonly GameManager scene=new GameManager();private readonly Pixelator screen=new Pixelator();
        private readonly List<byte[]> broadcasts=new List<byte[]>(), sent=new List<byte[]>();
        private readonly List<string> events=new List<string>();
        private bool IsClient,sessionStarted=true,clientRecoveryRequired,clientHostResumeRequired,localDowned=true,allowRestore=true;
        private bool currentFloorDescriptor=true,coopSavedPreventDamage; private uint sessionEpoch=4,currentEnvelopeBinding=20;
        private uint drillRoomAppliedSequence,drillRoomSentSequence;
        private int myFloor=1,hostFloorCounter=1,coopProtectedPlayerId;
        private byte mySlot;
        private Guid participantId;
        private PlayerController cookieRevivingPlayer,coopProtectedPlayer;
        private readonly PeerHandle manualPeer=new PeerHandle {Id=21};
        internal sealed class Peer {
            public Guid admissionAttempt,participantId;public int drillRoomAcknowledgedCursor;public uint originBinding,drillRoomReplayCut;
            public PeerHandle handle;public bool recoveryRequired,hostResumeRequired,drillRecovery;
        }
        private readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
        private readonly bool[] connected=new bool[]{true,true,false,false}, down=new bool[]{true,true,false,false};
        private sealed class Life {public int deaths=3;}
        private Life GetCoopLife(int n){return new Life();}
        private readonly List<DrillRoomEvent> drillRoomHistory=new List<DrillRoomEvent>();
        private sealed class DrillTransitionContext {}
        private readonly Dictionary<int,DrillTransitionContext> drillClientRooms=new Dictionary<int,DrillTransitionContext>();
        private static bool? StopClientDrillLoop(DrillTransitionContext c,GameManager g,bool? stop=null){return stop;}
        private bool CoopSlotConnected(int slot){return connected[slot];}
        private Peer FindPeerBySlot(int n){Peer p;return peers.TryGetValue(n,out p)?p:null;}
        private bool DrillRoomRecoveryActive(Peer p){return p.drillRecovery;}
        private bool IsCoopDown(int slot){return down[slot];}
        private Guid ParticipantForSlot(int slot){return slot==0?participantId:peers[slot].participantId;}
        private void BeginDrillRoomReplay(Peer p){events.Add("drill-replay");}
        private void BeginDrillRoomRecovery(Peer p){events.Add("drill-recover");}
        private sealed class PlayerVitals {public int deaths=3,sequence;public byte flags;public float health,maximum,armor;}
        private readonly PlayerVitals localVitals=new PlayerVitals();
        private readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        private sealed class Adapter {
            public bool GunSoulWaiting;
            public bool TryBeginGunSoulWait(){if(GunSoulWaiting)return false;GunSoulWaiting=true;return true;}
            public void ClearGunSoulWait(){GunSoulWaiting=false;}public void InheritCoopProtection(bool b){}
            public void RequestPersistence(){}public void ClearIdentity(){}public void ClearLocalWait(){}
            public void RevokeEligibility(){}public void RequestImmediateReport(){}public void RecordNoSessionDrop(){}
        }
        private readonly Adapter localRecoveryVitals=new Adapter(),clientRecoveryProgress=new Adapter(),coopProtection=new Adapter(),
            teamCloneWaitSlot=new Adapter(),heroSacrificeFlow=new Adapter(),enemyReplicaRecovery=new Adapter();
        private bool IsWorldSessionEnvelopeReady(){return sessionStarted;}
        private bool TryCoalesceWorldBroadcast(byte[] packet){return false;}
        private byte[] WrapWorldPacket(byte[] packet,bool b){return packet;}
        private void BroadcastPacket(byte[] wrapped){broadcasts.Add(wrapped);}
        private void SendWorldPacket(byte[] packet,PeerHandle peer){sent.Add(packet);}
        private static bool NativeFloorReady(bool descriptor){return descriptor;}
        private void ResetMapTeleportPending(){events.Add("map");}
        private void RecoverCoopPitFall(PlayerController p){events.Add("pit");}
        private void RestoreCoopStatusLayer(PlayerController p){events.Add("status");}
        private void ClearGunSoulRecoveryRevival(){gunSoulRecoveryRevival=null;events.Add("clear-revival");}
        private sealed class GunSoulRecoveryRevival {public bool failed;public IEnumerator landing;}
        private GunSoulRecoveryRevival gunSoulRecoveryRevival;
        private GunSoulRecoveryRevival BeginGunSoulRecoveryRevival(PlayerController p,DungeonData data,int deaths,int floor,uint epoch,uint seq) {
            events.Add("revival:"+seq);return gunSoulRecoveryRevival=new GunSoulRecoveryRevival();
        }
        private void ContinueGunSoulNativeReset(PlayerController p,GunSoulRecoveryRevival journal,bool selectedReset) {
            if(!selectedReset)throw new Exception("not selected reset");events.Add("native-player");
        }
        private class GunSoulRecoveryNativeIterator : IEnumerator {
            private readonly IEnumerator e;
            public GunSoulRecoveryNativeIterator(EtgMultiplayerPlugin p,GunSoulRecoveryRevival r,IEnumerator native){e=native;}
            public bool MoveNext(){return e.MoveNext();}public object Current{get{return e.Current;}}public void Reset(){e.Reset();}
        }
        private class GunSoulRecovery {
            public bool waiting,hollow,bonfirePending;public int pendingCursedMaximum;public float cursedMaximum;
            public uint personalSequence,bonfireSequence;public IntVector2 pendingBonfireRoom;
        }
        private bool PrepareGunSoulRecoveryRevival(GunSoulRecovery r,int d,int f,uint seq,Vector3 p,out uint applied){applied=seq;return allowRestore;}
        private void BeginLocalRecovery(){events.Add("local-recovery");}
        private void RestoreCoopPlayer(bool b){localDowned=!allowRestore;events.Add("restore-player");}
        private bool CommitCoopRevival(int slot,int deaths,int rescuer,int floor){events.Add("commit:"+slot+":"+deaths);return true;}
        private void ApplyCoopDowningNative(PlayerController p,Action validate){events.Add("down");}
        private void BroadcastCoopLife(){events.Add("life");}
        private void SetLocalDowned(bool b){localDowned=b;}private void ReleaseGhostCorpse(int slot){}
        private void ReleaseRecoveryProtection(){events.Add("release");}private void MarkClientRecoveryDirty(){}
        private void ProtectForRecovery(){events.Add("protect");}
        private sealed class EnemyState {public AIActor actor;}
        private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        private readonly HashSet<int> silentRetiredEnemyIds=new HashSet<int>();
        private sealed class Ledger {
            public bool applying;public int begins,restores;
            public bool BeginApply(){begins++;bool old=applying;applying=true;return old;}
            public void RestoreApply(bool old){restores++;applying=old;}
        }
        private readonly Ledger networkRoomLedger=new Ledger();
        private IEnumerator current;private int starts,stops;
        private void StartCoroutine(IEnumerator routine) {
            if(current!=null)throw new Exception("overlapping routine in one session");
            starts++;current=routine;if(!routine.MoveNext())current=null;
        }
        private void StopCoroutine(IEnumerator routine) {
            if(!object.ReferenceEquals(current,routine))throw new Exception("stopped another routine");
            stops++;current=null;
        }
        private void Advance() { Activate();IEnumerator r=current;if(r==null)throw new Exception("no queued routine");if(!r.MoveNext())current=null; }
        private void Activate(){Instance=this;GameManager.Instance=scene;Pixelator.Instance=screen;Time.unscaledTime+=1.0f;}
        private void Tick(){Activate();TickGunSoulReset();}
        private void Receive(byte[] packet){Activate();HandleGunSoulReset(packet);}
        private void ReceiveAck(byte[] packet,int slot){Activate();HandleGunSoulAck(packet,slot);}
    }
}
'@
$cases = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer {
    using Frame=GunSoulResetWire.Frame;
    using Step=GunSoulResetWire.Step;
    public partial class EtgMultiplayerPlugin {
        private static int positives,negatives;
        private static readonly Guid A=new Guid("11111111-1111-1111-1111-111111111111"),B=new Guid("22222222-2222-2222-2222-222222222222");
        private static void Check(bool ok,string label){if(!ok)throw new Exception(label);positives++;}
        private static void Reject(bool ok,string label){if(!ok)throw new Exception(label);negatives++;}
        private static EtgMultiplayerPlugin New(bool client,Guid id) {
            var p=new EtgMultiplayerPlugin {IsClient=client,mySlot=client?(byte)1:(byte)0,participantId=id};
            p.peers[1]=new Peer{admissionAttempt=A,participantId=B,originBinding=20,handle=new PeerHandle{Id=42}};
            p.playerVitals[1]=new PlayerVitals{flags=32};p.Activate();return p;
        }
        private static byte[] Wire(Frame f){return GunSoulResetWire.Encode(f,ProtocolRevision);}
        private static Frame Read(byte[] packet){Frame f;if(!GunSoulResetWire.TryRead(packet,ProtocolRevision,out f))throw new Exception("invalid test/production frame");return f;}
        private static byte[] Last(List<byte[]> packets){return packets[packets.Count-1];}
        private static Frame Live(uint seq,Guid id,byte phase) {
            return new Frame{phase=phase,selected=1,members=3,participant=id,sequence=seq,deaths=3,cellX=2,cellY=3};
        }
        private static byte[] Ack(uint seq,byte phase) {
            byte[] bytes=new byte[12];Array.Copy(BitConverter.GetBytes(Magic),bytes,4);bytes[4]=GunSoulResetWire.AckMessage;
            bytes[5]=phase;bytes[7]=ProtocolRevision;Array.Copy(BitConverter.GetBytes(seq),0,bytes,8,4);return bytes;
        }
        private static bool Has(List<byte[]> packets,byte[] bytes) {
            foreach(byte[] p in packets){
                if(p.Length!=bytes.Length)continue;bool same=true;for(int i=0;i<p.Length;i++)if(p[i]!=bytes[i])same=false;
                if(same)return true;
            }
            return false;
        }
        private static void ShapeAndInstall() {
            BindingFlags fields=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
            Type service=typeof(GunSoulResetOwnershipService);int holders=0;
            Check(service.IsSealed && !service.IsNested && service.IsNotPublic,"standalone internal sealed service");
            foreach(FieldInfo f in typeof(EtgMultiplayerPlugin).GetFields(fields)) if(f.FieldType==service){
                Check(f.IsPrivate&&f.IsInitOnly&&!f.IsStatic,"owned once per instance");holders++;
            }
            Check(holders==1,"single physical plugin holder");
            var plan=service.GetNestedType("GunSoulResetPlan",BindingFlags.NonPublic);
            Check(plan!=null && plan.IsNestedPrivate,"plan not public to the host");
            foreach(FieldInfo f in service.GetFields(fields))
                Check(f.IsPrivate && !f.IsStatic,"private per-instance reset state "+f.Name);
            foreach(PropertyInfo p in typeof(GunSoulResetReadView).GetProperties())
                Check(!p.CanWrite && p.PropertyType!=typeof(Frame),"read-only projection "+p.Name);
            foreach(FieldInfo f in typeof(GunSoulResetFrameView).GetFields(fields))
                Check(f.IsInitOnly && f.IsPrivate,"immutable frame data "+f.Name);
            foreach(MethodInfo m in service.GetMethods(fields))
                if(!m.IsPrivate && !m.IsSpecialName)Check(m.ReturnType!=typeof(Frame)&&m.ReturnType!=plan,"no plan/frame handout "+m.Name);
            Check(WireProtocol.CompatibilityRevision==410 && ProtocolRevision==255 && GunSoulResetWire.HeaderSize==56 && GunSoulResetWire.StepSize==32,"wire constants");
            var harmony=new Harmony();var p1=New(false,A);p1.InstallGunSoulResetHooks(harmony);
            string[] expected={"PlayerController.TriggerDarkSoulsReset:prefix:NetworkGunSoulDeathPrefix","Dungeon.DarkSoulsReset:prefix:GunSoulDungeonResetPrefix",
                "Dungeon.HandleDarkSoulsReset_CR:transpiler:GunSoulWorldTranspiler","RoomHandler.ResetPredefinedRoomLikeDarkSouls:transpiler:GunSoulRoomTranspiler",
                "ExtraLifeItem.Update:postfix:GunSoulBonfirePostfix"};
            Check(harmony.Records.Count==5 && AccessTools.MoveNextSource.Name=="HandleDarkSoulsReset_CR","five installs and original enumerator target");
            for(int i=0;i<expected.Length;i++)Check(expected[i]==harmony.Records[i],"installation order and role "+i);
            Instance=null; RoomHandler r=p1.scene.Dungeon.data.Entrance;
            Check(GunSoulResetTarget(p1.scene.Dungeon.data)==r && GunSoulResetCell(r,1,1)==new IntVector2(2,3),"no-instance fallback");
        }
        private static void LiveExchange() {
            var h=New(false,A);var c=New(true,B);
            h.Activate();h.down[0]=false;
            Reject(!h.TryBeginGunSoulReset()&&h.gunSoulSequence==0,"standing member blocks start");
            h.down[0]=true;h.peers[1].drillRecovery=true;
            Reject(!h.TryBeginGunSoulReset()&&h.gunSoulReset==null,"recovering soul holder not eligible");
            h.peers[1].drillRecovery=false;
            h.drillRoomHistory.Add(new DrillRoomEvent{Operation=DrillRoomOperation.Expand,Sequence=7});
            h.drillRoomHistory.Add(new DrillRoomEvent{Operation=DrillRoomOperation.ChestState,Sequence=8});
            h.peers[1].drillRoomAcknowledgedCursor=6;
            Check(h.TryBeginGunSoulReset()&&h.scene.pauses==1&&h.gunSoulSequence==1,"host begins once");
            Check(h.TryBeginGunSoulReset()&&h.gunSoulSequence==1&&h.scene.pauses==1,"repeat start idempotent");
            h.Tick();
            Reject(h.gunSoulReset.waitingForTopology&&h.gunSoulReset.frame.topologyCut==7&&h.broadcasts.Count==0&&h.starts==0,"initial topology barrier");
            h.peers[1].drillRoomAcknowledgedCursor=7;h.Tick();
            byte[] start=Last(h.broadcasts);Frame first=Read(start);
            Check(start.Length==56&&first.phase==1&&first.members==3&&first.selected==1&&first.participant==B&&first.deaths==3,
                "selected participant in authority frame");
            Frame bad=Read(start);bad.participant=Guid.Empty;c.Receive(Wire(bad));
            Reject(c.gunSoulReset==null&&c.scene.pauses==0,"wire rejects empty participant");
            bad=Read(start);bad.members=1;bad.selected=0;c.Receive(Wire(bad));
            Reject(c.gunSoulReset==null&&c.scene.pauses==0,"nonmember ignores frame");
            c.Receive(start);object key=c.gunSoulResetOwnership.CapturePoofResetKey();
            GunSoulResetFrameView snapshot=c.gunSoulReset.frame;
            Check(string.Join(",",c.events.ToArray())=="map,pit,status,clear-revival,revival:1,native-player"&&
                c.scene.PrimaryPlayer.CurrentInputState==PlayerInputState.NoInput,"selected client native preparation order");
            c.Receive(start);
            Reject(c.scene.pauses==1&&c.gunSoulResetOwnership.MatchesPoofResetKey(key)&&c.events.Count==6,"duplicate start does not reprepare");
            c.drillRoomAppliedSequence=6;c.Tick();
            Reject(c.sent.Count==0&&!c.gunSoulReset.worldStarted,"no receipt before topology");
            c.drillRoomAppliedSequence=7;c.Tick();byte[] ready=Last(c.sent);
            Check(ready.Length==12&&ready[4]==0xF1&&ready[5]==1&&BitConverter.ToUInt32(ready,8)==1,"ready ack");
            h.ReceiveAck(Ack(2,1),1);h.ReceiveAck(Ack(1,2),1);h.ReceiveAck(ready,2);h.Tick();
            Reject(h.starts==0,"foreign sequence, future phase and outsider ACKs cannot start");
            h.ReceiveAck(ready,1);h.Tick();
            Check(h.starts==1&&h.gunSoulReset.running&&h.gunSoulReset.worldStarted&&h.screen.fades==0,"host world iterator owns fade");
            byte[] raw={1,2,3,4,0x35,6,7,8}, pristine=(byte[])raw.Clone();
            Check(h.BroadcastWorldPacket(raw),"true returned by real buffer caller");raw[4]=0x4B;raw[7]=99;
            Reject(!Has(h.broadcasts,pristine)&&!Has(h.broadcasts,raw),"buffer is not broadcast early");
            h.Advance();h.Tick();byte[] bytes=Last(h.broadcasts);Frame replay=Read(bytes);
            Check(!h.gunSoulReset.running&&replay.phase==2&&replay.steps.Count==2&&bytes.Length==120&&
                replay.steps[0].kind==1&&replay.steps[1].kind==2&&h.scene.Dungeon.data.Entrance.authored==1,"captured room/placement typed steps");
            bad=Read(bytes);bad.participant=A;bad.topologyCut=100;c.Receive(Wire(bad));
            Reject(c.starts==0&&c.gunSoulReset.frame.topologyCut==7,"foreign participant does not move the cut");
            bad=Read(bytes);bad.deaths++;c.Receive(Wire(bad));
            Reject(c.starts==0,"foreign death incarnation");
            c.drillRoomAppliedSequence=6;c.Receive(bytes);
            Reject(c.starts==0&&c.gunSoulReset.frame.phase==1,"replay waits for applied topology");
            c.drillRoomAppliedSequence=7;bad=Read(bytes);bad.cellX=99;c.Receive(Wire(bad));
            Reject(c.starts==0,"invalid cell rejected");
            Frame left=Read(bytes),right=Read(bytes);left.parts=right.parts=2;right.part=1;
            left.steps.RemoveAt(1);right.steps.RemoveAt(0);
            c.Receive(Wire(left));c.Receive(Wire(left));
            Reject(c.starts==0&&c.gunSoulResetOwnership.MatchesPoofResetKey(key),"duplicate fragment cannot complete transfer");
            c.Receive(Wire(right));
            Check(c.starts==1&&c.gunSoulReset.running&&!c.gunSoulResetOwnership.MatchesPoofResetKey(key),"new frame invalidates old token, starts once");
            Check(c.networkRoomLedger.begins==1&&c.networkRoomLedger.restores==1&&!c.networkRoomLedger.applying&&
                c.scene.Dungeon.data.Entrance.resets==1&&c.scene.Dungeon.data.Entrance.authored==0,"replay applies received steps instead of local placement");
            Check(snapshot.phase==1&&snapshot.selected==1&&snapshot.topologyCut==7&&c.gunSoulReset.frame.phase==2,"snapshot remains immutable");
            c.Receive(Wire(right));Reject(c.starts==1,"duplicate part during native replay");
            c.Advance();c.Tick();byte[] done=Last(c.sent);
            Check(done[5]==2&&!c.gunSoulReset.running&&c.scene.Dungeon.disposed==1,"local completion receipt");
            h.ReceiveAck(done,1);h.Tick();byte[] finish=Last(h.broadcasts);
            Check(Read(finish).phase==3 && h.gunSoulWorldState.gunSoulWorldHistory.Count==1 && h.events.Contains("commit:1:3")&&h.playerVitals[1].flags==0,"phase three commits selection and history");
            Check(Has(h.broadcasts,pristine)&&!Has(h.broadcasts,raw)&&object.ReferenceEquals(h.broadcasts[h.broadcasts.Count-2],raw)==false,
                "buffer flush uses preserved bytes before phase three announcement");
            h.ReceiveAck(ready,1);h.Tick();Reject(h.gunSoulReset!=null&&h.gunSoulCompletedSequence==0,"old phase cannot finish host");
            c.allowRestore=false;int sc=c.sent.Count;c.Receive(finish);
            Reject(c.gunSoulReset!=null&&c.sent.Count==sc&&c.gunSoulCompletedSequence==0,"finish waits for native revival");
            c.allowRestore=true;c.Receive(finish);
            Check(c.gunSoulReset==null&&c.gunSoulCompletedSequence==1&&Last(c.sent)[5]==3&&
                !c.scene.paused&&!c.scene.PreventPausing&&c.screen.duration==0.4f&&c.screen.hold==0.6f,"client releases and acknowledges");
            sc=c.sent.Count;int fades=c.screen.fades;c.Receive(finish);
            Reject(c.sent.Count==sc+1&&Last(c.sent)[5]==3&&c.screen.fades==fades,"finished retransmit only re-ACKs");
            h.ReceiveAck(Last(c.sent),1);h.Tick();
            Check(h.gunSoulReset==null&&h.gunSoulCompletedSequence==1&&h.events.Contains("life")&&!h.scene.paused,"host terminal quorum");
        }
        private static void ConcurrentAndInterrupted() {
            var a=New(false,A);var b=New(false,B);
            foreach(EtgMultiplayerPlugin p in new EtgMultiplayerPlugin[]{a,b}){
                p.Activate();p.connected[1]=false;p.localRecoveryVitals.GunSoulWaiting=true;
                Check(p.TryBeginGunSoulReset(),"independent local selection");p.Tick();
            }
            object aKey=a.gunSoulResetOwnership.CapturePoofResetKey(), bKey=b.gunSoulResetOwnership.CapturePoofResetKey();
            Check(a.starts==1&&b.starts==1&&a.gunSoulReset.running&&b.gunSoulReset.running,"two distinct running native iterators");
            Reject(!a.gunSoulResetOwnership.MatchesPoofResetKey(bKey)&&!b.gunSoulResetOwnership.MatchesPoofResetKey(aKey),"session keys never interoperate");
            byte[] input={1,2,3,4,0x39,5};a.BroadcastWorldPacket(input);input[5]=7;b.BroadcastWorldPacket(input);input[5]=9;
            byte[] aBytes={1,2,3,4,0x39,5},bBytes={1,2,3,4,0x39,7};
            b.Advance();b.Tick();b.Tick();
            Check(b.gunSoulCompletedSequence==1&&b.gunSoulReset==null&&Has(b.broadcasts,bBytes),"second host finishes while first is paused");
            Reject(!Has(b.broadcasts,aBytes)&&!Has(a.broadcasts,bBytes)&&!Has(a.broadcasts,aBytes)&&a.gunSoulReset.running,"queues are isolated including shared input array");
            b.Activate();b.localRecoveryVitals.GunSoulWaiting=true;Check(b.TryBeginGunSoulReset()&&b.gunSoulSequence==2,"second sequence independent");
            a.Activate();a.ClearGunSoulReset();
            Check(a.stops==1&&a.scene.Dungeon.disposed==1&&a.current==null&&a.gunSoulReset==null&&
                a.gunSoulSequence==0&&a.gunSoulCompletedSequence==0&&a.scene.PrimaryPlayer.CurrentInputState==PlayerInputState.AllInput,
                "clear disposes paused routine, clears owned sequences and releases input");
            Reject(!Has(a.broadcasts,aBytes)&&b.gunSoulSequence==2&&b.gunSoulReset!=null&&b.stops==0,"interruption discards only its queue");
            var c=New(true,A);c.Receive(Wire(Live(4,A,1)));c.Receive(Wire(Live(4,A,2)));
            Check(c.starts==1&&c.gunSoulReset.running,"client interruption setup");
            c.BeginGunSoulWorldRecovery();
            Check(c.gunSoulReset==null&&c.gunSoulWorldRecovering&&c.stops==1&&c.scene.Dungeon.disposed==1&&c.events.Contains("protect")&&
                c.scene.PrimaryPlayer.CurrentInputState==PlayerInputState.AllInput&&!c.scene.paused,"recovery interrupts the selected native routine");
            c.BeginGunSoulWorldRecovery();Reject(c.stops==1&&c.scene.Dungeon.disposed==1&&b.gunSoulReset!=null,"repeated interruption cannot stop twice or affect peer");
        }
        private static GunSoulWorldTransfer Transfer(uint seq,uint history,params Step[] steps) {
            Frame f=Live(seq,A,3);f.mode=GunSoulResetWire.History;f.history=history;
            return new GunSoulWorldTransfer{frame=f,parts=new List<Step>[]{new List<Step>(steps)},received=1};
        }
        private static void HistoryAndRollback() {
            var a=New(true,A);var b=New(true,B);a.Receive(Wire(Live(30,A,1)));b.Receive(Wire(Live(40,B,1)));
            GunSoulResetReadView original=a.gunSoulReset,other=b.gunSoulReset;
            // Even with the static native boundary aimed at the other plugin, an empty
            // history replay must use a's ledger, not b's still-pending live reset.
            b.Activate();IEnumerator first=a.ReplayGunSoulWorldHistory(Transfer(2,1),true);
            Check(first.MoveNext()&&object.ReferenceEquals(original,a.gunSoulReset)&&object.ReferenceEquals(other,b.gunSoulReset)
                &&a.networkRoomLedger.begins==1&&b.networkRoomLedger.begins==0,"history swaps and restores only the initiating owner");
            Check(!first.MoveNext()&&a.gunSoulCompletedSequence==2&&b.gunSoulCompletedSequence==0,"history commits after yield on owning session");
            a.Activate();var transfer=Transfer(3,2,new Step{kind=1,reset=true,rewarded=true},new Step{kind=2});
            IEnumerator next=a.ReplayGunSoulWorldHistory(transfer,true);
            Check(next.MoveNext()&&a.scene.Dungeon.data.Entrance.m_hasGivenReward&&a.scene.Dungeon.data.Entrance.resets==1
                &&!a.networkRoomLedger.applying&&object.ReferenceEquals(original,a.gunSoulReset),"history replays room steps and restores previous live plan");
            Check(!next.MoveNext()&&a.gunSoulCompletedSequence==3&&a.gunSoulWorldProgress.HistoryApplied==2,"history progress and sequence");
            next=a.ReplayGunSoulWorldHistory(transfer,false);Check(next.MoveNext()&&!next.MoveNext(),"duplicate replay completes iterator");
            Reject(a.scene.Dungeon.data.Entrance.resets==1,"already applied world cannot be reset twice");
            int fullyRestored=a.networkRoomLedger.restores;bool threw=false;
            try { a.ReplayGunSoulWorldHistory(Transfer(9,3,new Step{kind=2}),true).MoveNext(); }
            catch(InvalidOperationException e){threw=e.Message=="GunSoul room plan order";}
            Reject(threw&&object.ReferenceEquals(original,a.gunSoulReset)&&object.ReferenceEquals(other,b.gunSoulReset)&&
                a.networkRoomLedger.restores==fullyRestored+1&&!a.networkRoomLedger.applying&&a.gunSoulCompletedSequence==3&&
                !a.gunSoulWorldAppliedPlans.Contains(9),"replay exception restores plan and room scope without recording completion");
        }
        public static string RunW2104(){
            ShapeAndInstall();LiveExchange();ConcurrentAndInterrupted();HistoryAndRollback();
            return (positives+negatives)+" checks ("+positives+" positive/structural, "+negatives+" negative)";
        }
    }
}
'@
$trees.Add((Tree $native 'NativeStubs.cs'))
$trees.Add((Tree $hostFixture 'SessionStubs.cs'))
$trees.Add((Tree $cases 'RunW2104.cs'))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('GunSoulResetW2104',$trees,$refs,$settings)
$bytes = [IO.MemoryStream]::new()
try {
    $output = $compilation.Emit($bytes)
    if (!$output.Success) { throw (($output.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
    $type = [Reflection.Assembly]::Load($bytes.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
    $result = $type.GetMethod('RunW2104').Invoke($null,$null)
    Write-Host "T3-P3-W21-04 PASS: $result; offline C# 5; two concurrent plugin fixtures, topology, replay, finish, interruption, cloned packet queue. Wire 255 / compat 410; no real Harmony or Unity run."
} finally { $bytes.Dispose() }
