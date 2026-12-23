# W19-05: actual C# 5 history flow, host owner/adapters and reset-owner replay iterator.
# Native scene, coroutine and transport operations are observations, not Unity/network execution.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME ($lib + '.dll')))
}
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Parse-Source([string]$source) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $opts) }
function Method($type, $name) {
    $found = @($type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "Expected one method $name, found $($found.Count)" }
    $found[0]
}
$combat = 'src/Gameplay/Combat/EtgMultiplayerGunSoul'
$world = Read-Source ($combat + 'World.cs')
$worldTree = Parse-Source $world
$plugin = $worldTree.GetRoot().Members[0].Members[0]
$hook = Method $plugin 'OnGunSoulWorldObstacleReinitialized'
$trigger = @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ceq 'GunSoulTriggerMap' })
if ($trigger.Count -ne 1) { throw 'Missing native trigger field' }
# Skip unchanged Harmony hook bodies, not any extracted production members.
$worldProjection = $world.Substring(0, $plugin.OpenBraceToken.Span.End) + [Environment]::NewLine +
    $trigger[0].ToFullString() + $world.Substring($hook.Span.End)
$flow = Read-Source ($combat + 'WorldRecovery.cs')
$flowNode = (Parse-Source $flow).GetRoot().Members[0].Members
if ($flowNode.Count -ne 1 -or $flowNode[0].Identifier.ValueText -cne 'GunSoulWorldRecoveryFlow' -or
    $flowNode[0].Modifiers.ToString() -cne 'internal static') { throw 'Standalone flow expected' }
# Compile the current service, its real plan/read view, and the host adapters used by replay.
function Read-Members($type, [string[]]$names) {
    foreach ($m in $type.Members) {
        $ids = if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $m.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }
        } else { $m.Identifier.ValueText }
        if (@($ids | Where-Object { $_ -cin $names }).Count) { $m.ToFullString() }
    }
}
$reset = (Parse-Source (Read-Source ($combat + 'ResetOwnershipCore.cs'))).GetRoot().Members[0]
$service = $reset.Members | Where-Object { $_.Identifier.ValueText -ceq 'GunSoulResetOwnershipService' }
$resetPlugin = (Parse-Source (Read-Source ($combat + 'Reset.cs'))).GetRoot().Members[0].Members[0]
$hostType = $resetPlugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'GunSoulResetHost' }
$views = (Read-Members $reset @('GunSoulResetReadView','GunSoulResetFrameView')) -join "`n"
$holder = (Read-Members $resetPlugin @('gunSoulResetOwnership','gunSoulSequence','gunSoulCompletedSequence','gunSoulReset')) -join "`n"
$hostMembers = (Read-Members $hostType @('owner','GunSoulResetHost','World','ParticipantId','BeginWorldRecovery',
    'MarkPlanApplied','RecordAppliedHistory','FinishReplay')) -join "`n"
$serviceMembers = (Read-Members $service @('gunSoulSequence','gunSoulCompletedSequence','gunSoulRoutine','gunSoulReset',
    'GunSoulResetPlan','Sequence','CompletedSequence','View','BeginGunSoulWorldRecovery','ReplayGunSoulWorldHistory')) -join "`n"
$native = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace HarmonyLib {
    public static class AccessTools {
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); }
    }
}
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public class Object {
        public bool destroyed;
        public static void Destroy(Object o) { o.destroyed = true; }
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public RoomHandler GetAbsoluteRoom(){return GameManager.Instance.Dungeon.data.room;}
    }
    public class Transform { public Vector3 position; }
    public class GameObject : Object {
        public bool activeSelf = true;
        public object[] components = new object[0];
        public void SetActive(bool value){ activeSelf=value; }
        public List<T> GetInterfacesInChildren<T>(){
            var result=new List<T>(); foreach(object c in components) if(c is T) result.Add((T)c); return result;
        }
    }
}
public struct IntVector2 {
    public int x,y; public IntVector2(int x,int y){this.x=x;this.y=y;}
    public static bool operator ==(IntVector2 a,IntVector2 b){return a.x==b.x && a.y==b.y;}
    public static bool operator !=(IntVector2 a,IntVector2 b){return !(a==b);}
    public override bool Equals(object other){return other is IntVector2 && this==(IntVector2)other;}
    public override int GetHashCode(){return x ^ (y<<8);}
}
public interface IPlayerInteractable {}
public interface IEventTriggerable {}
public class RoomEventTriggerArea {public readonly List<IEventTriggerable> events = new List<IEventTriggerable>();}
public class Hooks : IPlayerInteractable, IEventTriggerable {}
public class RuntimePrototypeRoomData {
    public List<Layer> additionalObjectLayers = new List<Layer>();
    public List<PrototypePlacedObjectData> placedObjects = new List<PrototypePlacedObjectData>();
    public class Layer { public List<PrototypePlacedObjectData> placedObjects=new List<PrototypePlacedObjectData>(); }
}
public class PrototypePlacedObjectData {
    public Content placeableContents;
    public object nonenemyBehaviour;
    public class Content { public List<int> variantTiers = new List<int>(); }
}
namespace Dungeonator {
    public class RoomHandler {
        public static List<IPlayerInteractable> unassignedInteractableObjects=new List<IPlayerInteractable>();
        public readonly List<IPlayerInteractable> interactables = new List<IPlayerInteractable>();
        public readonly Dictionary<int,RoomEventTriggerArea> eventTriggerMap=new Dictionary<int,RoomEventTriggerArea>();
        public void DeregisterInteractable(IPlayerInteractable item){interactables.Remove(item);}
        public Area area=new Area();
        public class Area { public IntVector2 basePosition; public RuntimePrototypeRoomData runtimePrototypeData; }
    }
    public class DungeonData {
        public bool valid=true; public RoomHandler room=new RoomHandler();
        public bool CheckInBoundsAndValid(int x,int y){return valid;}
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 pos){return room;}
    }
    public class Dungeon {public DungeonData data=new DungeonData();}
}
public class HealthHaver {
    public float CursedMaximum, Armor;
    public float GetCurrentHealth(){return 1f;} public float GetMaxHealth(){return 2f;}
}
public enum PlayerInputState {AllInput}
public class PlayerController {
    public bool IsDarkSoulsHollow, IsFalling; public HealthHaver healthHaver=new HealthHaver();
    public Transform transform=new Transform(); public PlayerInputState CurrentInputState;
    public int moves;
    public int GetInstanceID(){return 4;} public void Reinitialize(){moves++;} public void ForceChangeRoom(RoomHandler room){}
}
public class GameManager {
    public static bool HasInstance=true;
    public static GameManager Instance=new GameManager();
    public PlayerController PrimaryPlayer=new PlayerController(); public bool IsLoadingLevel,PreventPausing;
    public Dungeon Dungeon=new Dungeon(); public Camera MainCameraController=new Camera();
    public class Camera { public void ForceToPlayerPosition(PlayerController p){} } public void ForceUnpause(){}
}
public class Pixelator {
    public static Pixelator Instance=new Pixelator(); public void FadeToBlack(float duration,bool fade){}
}
namespace EtgMultiplayer {
    using GunSoulResetHost = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost;
    /*RESET_VIEWS*/
    internal sealed class GunSoulResetOwnershipService {
        /*SERVICE_MEMBERS*/
        // Scenario inputs and observations for operations outside this recovery suite.
        internal void SeedSequence(uint sequence) { gunSoulSequence=sequence; }
        internal void SeedPlan(GunSoulResetWire.Frame frame) {
            gunSoulReset=frame==null ? null : new GunSoulResetPlan {frame=frame};
        }
        internal int handled;
        internal void HandleGunSoulResetFrame(EtgMultiplayerPlugin p,GunSoulResetWire.Frame frame){handled++;}
        private static void GunSoulResetRooms(GunSoulResetHost host, RoomHandler room){}
    }
    public partial class EtgMultiplayerPlugin {
        private const uint Magic=0x4D475445; private const byte ProtocolRevision=255;
        internal sealed class Peer { public Guid admissionAttempt; public int drillRoomAcknowledgedCursor; }
        private bool IsClient=true, sessionStarted=true, clientRecoveryRequired,clientHostResumeRequired,localDowned;
        private uint drillRoomAppliedSequence,drillRoomSentSequence;
        private byte mySlot=1; private int manualPeer=21,myFloor=2;
        private Guid participantId=new Guid("00000000-0000-0000-0000-000000000001");
        private bool currentFloorDescriptor=true;
        private static bool NativeFloorReady(bool floor){return floor;}
        private int localGunSoulCursedMaximum,coopProtectedPlayerId;
        private bool coopSavedPreventDamage; private PlayerController coopProtectedPlayer;
        private class GunSoulRecovery { public bool waiting,hollow; public int pendingCursedMaximum; public float cursedMaximum; public uint personalSequence; }
        private class Revival { public bool failed; }
        private Revival gunSoulRecoveryRevival;
        private class Vitals { public int deaths=3,sequence; public float health,maximum,armor; public byte flags; }
        private readonly Vitals localVitals = new Vitals();
        private class Adapter {
            public void ClearGunSoulWait(){} public void InheritCoopProtection(bool value){} public void ClearIdentity(){}
            public void ClearLocalWait(){} public void RevokeEligibility(){} public void RequestImmediateReport(){}
        }
        private Adapter localRecoveryVitals=new Adapter(), clientRecoveryProgress=new Adapter(), coopProtection=new Adapter(),
            teamCloneWaitSlot=new Adapter(), heroSacrificeFlow=new Adapter();
        private void ResetMapTeleportPending(){} private void ProtectForRecovery(){} private void BeginLocalRecovery(){}
        private void SetLocalDowned(bool value){localDowned=value;} private void ReleaseGhostCorpse(int slot){}
        private void ApplyCoopDowningNative(PlayerController player,Action validate){}
        private int prepared; private bool permitRevival=true;
        private bool PrepareGunSoulRecoveryRevival(GunSoulRecovery saved,int deaths,int floor,uint sequence,Vector3 position,out uint applied)
        {prepared++;applied=sequence;return permitRevival;}
        private readonly List<byte[]> packets=new List<byte[]>();
        private void SendWorldPacket(byte[] packet, int target) {
            if(target!=manualPeer) throw new Exception("wrong transport target"); packets.Add(packet);
        }

        private class TrackRoutine : IEnumerator, IDisposable {
            private readonly IEnumerator inner; internal bool stopped, disposed;
            internal TrackRoutine(IEnumerator inner){this.inner=inner;}
            public object Current {get{return inner.Current;}} public bool MoveNext(){return !disposed && inner.MoveNext();}
            public void Reset(){throw new NotSupportedException();} public void Dispose(){ disposed=true; ((IDisposable)inner).Dispose(); }
        }
        private int starts,stops; private IEnumerator current;
        private void StartCoroutine(IEnumerator routine){ starts++; current=routine; if(!routine.MoveNext())throw new Exception("expected replay yield"); }
        private void StopCoroutine(IEnumerator routine){ if(!object.ReferenceEquals(current,routine))throw new Exception("stopped wrong routine"); stops++; current=null; }
        /*RESET_HOLDER*/
        internal struct GunSoulResetHost {
            /*HOST_MEMBERS*/
        }
    }
}
'@
$native = $native.Replace('/*RESET_VIEWS*/',$views).Replace('/*SERVICE_MEMBERS*/',$serviceMembers).
    Replace('/*RESET_HOLDER*/',$holder).Replace('/*HOST_MEMBERS*/',$hostMembers)
$spec = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;
namespace EtgMultiplayer {
    using Frame = GunSoulResetWire.Frame;
    using Step = GunSoulResetWire.Step;
    public partial class EtgMultiplayerPlugin {
        private static int checks;
        private static void Check(bool yes,string why){if(!yes)throw new Exception(why); checks++;}
        private static readonly Guid A=new Guid("00000000-0000-0000-0000-000000000001");
        private static readonly Guid B=new Guid("00000000-0000-0000-0000-000000000002");
        private static Frame Part(byte mode,byte phase,uint seq,uint history,int part,int count,Guid who,uint mark){
            var f=new Frame {mode=mode,phase=phase,sequence=seq,history=history,part=(ushort)part,parts=(ushort)count,
                participant=who,deaths=3,members=3,selected=1};
            if(mode==GunSoulResetWire.History || (mode==GunSoulResetWire.Live && phase==2)) f.steps.Add(new Step{kind=1,objectId=mark});
            return f;
        }
        private static Frame End(uint history,uint seq,byte phase,uint cut,Guid who){
            return new Frame {mode=GunSoulResetWire.HistoryEnd,phase=phase,sequence=seq,history=history,topologyCut=cut,participant=who,members=1};
        }
        private Frame Receive(Frame frame) {
            Frame read; if(!GunSoulResetWire.TryRead(GunSoulResetWire.Encode(frame,ProtocolRevision),ProtocolRevision,out read))
                throw new Exception("fixture is not a valid wire frame");
            ReceiveGunSoulWorldFrame(read); return read;
        }
        private void Ack(int index, byte phase, byte part, uint value) {
            byte[] expected={0x45,0x54,0x47,0x4D,0xF1,phase,(byte)(128|part),255,(byte)value,(byte)(value>>8),(byte)(value>>16),(byte)(value>>24)};
            byte[] actual=packets[index]; Check(actual.Length==expected.Length,"ack length");
            for(int i=0;i<12;i++) if(actual[i]!=expected[i])throw new Exception("ack byte "+i+" phase "+phase);
            Check(true,"exact raw ack");
        }
        private static void History() {
            var p=new EtgMultiplayerPlugin(); var other=new EtgMultiplayerPlugin(); Time.unscaledTime=0;
            p.clientRecoveryRequired=true; p.BeginGunSoulWorldRecovery();
            Check(p.gunSoulWorldRecovering && !other.gunSoulWorldRecovering,"isolated recovery");
            Frame b=p.Receive(Part(1,3,10,1,1,3,A,20)); var t=p.gunSoulWorldState.gunSoulWorldPending[1];
            p.Receive(Part(1,3,10,1,1,3,A,999)); p.Receive(Part(1,3,10,1,0,3,B,991)); p.Receive(Part(1,3,11,1,0,3,A,992));
            var wrongDeaths=Part(1,3,10,1,0,3,A,993); wrongDeaths.deaths=4; p.Receive(wrongDeaths);
            p.Receive(Part(1,3,10,1,0,2,A,994));
            Check(t.received==1 && t.parts[0]==null && t.parts[1]==b.steps && t.parts[2]==null,"reject duplicates, foreign ID, sequence, deaths and part count");
            Check(other.gunSoulWorldState.gunSoulWorldPending.Count==0,"no shared pending history");
            p.TickGunSoulWorldRecovery(true,true); p.Ack(0,1,0,1);
            p.Receive(Part(1,3,10,1,0,3,A,10));
            Time.unscaledTime=0.34f; p.TickGunSoulWorldRecovery(true,true); Check(p.packets.Count==1,"retry too early");
            Time.unscaledTime=0.35f; p.TickGunSoulWorldRecovery(true,true); p.Ack(1,1,2,1);
            p.Receive(Part(1,3,10,1,2,3,A,30)); var steps=t.Steps();
            Check(steps.Count==3 && steps[0].objectId==10 && steps[1].objectId==20 && steps[2].objectId==30,"wire part order");
            p.TickGunSoulWorldRecovery(true,true); Check(p.starts==0,"waits for late HistoryEnd");
            var end=p.Receive(End(1,11,3,4,Guid.Empty)); p.Receive(End(1,11,3,2,Guid.Empty)); p.Receive(End(0,90,3,9,Guid.Empty));
            Check(p.gunSoulWorldState.gunSoulWorldEnd==end,"stale history and topology cut cannot regress end");
            p.TickGunSoulWorldRecovery(true,true); Check(p.starts==0,"unapplied topology cut");
            p.drillRoomAppliedSequence=4; p.TickGunSoulWorldRecovery(false,true); p.TickGunSoulWorldRecovery(true,false);
            Check(p.starts==0,"personal/topology readiness required");
            var data=GameManager.Instance.Dungeon.data; var room=data.room;
            data.valid=false; p.TickGunSoulWorldRecovery(true,true); Check(p.starts==0,"missing valid replay cell");
            data.valid=true; data.room=null; p.TickGunSoulWorldRecovery(true,true); Check(p.starts==0,"missing replay room");
            data.room=room; room.area.basePosition=new IntVector2(1,0); p.TickGunSoulWorldRecovery(true,true);
            Check(p.starts==0,"step resolves to wrong base room");
            room.area.basePosition=new IntVector2(0,0); p.TickGunSoulWorldRecovery(true,true);
            Check(p.starts==1 && p.gunSoulWorldAppliedPlans.Contains(10) && p.GunSoulWorldRecoveryRevision==0,"suspended before history commit");
            p.TickGunSoulWorldRecovery(true,true); Check(p.starts==1,"no second concurrent replay");
            Check(!p.current.MoveNext(),"history iterator completed");
            Check(p.GunSoulWorldRecoveryRevision==1 && p.gunSoulRecoveryResults.Count==1 && p.gunSoulWorldState.gunSoulWorldPending.Count==0,"commit/remove/result after yield");
            p.Receive(Part(1,3,10,1,0,3,A,999)); Check(p.gunSoulWorldState.gunSoulWorldPending.Count==0,"ignore applied history");
            p.TickGunSoulWorldRecovery(true,true); p.Ack(2,1,0,2); p.Ack(3,2,0,1);
            Check(p.gunSoulWorldRecoveryReady,"world ready");
            p.Receive(End(1,11,2,4,A)); Check(!p.gunSoulWorldRecoveryReady && p.gunSoulWorldState.gunSoulWorldEnd==end,"late phase 2 invalidates readiness without replacing newer end");
        }
        private static void LiveAndCleanup() {
            var p=new EtgMultiplayerPlugin(); Time.unscaledTime=0;
            p.Receive(Part(0,1,20,0,0,1,A,0)); p.currentFloorDescriptor=false; p.gunSoulWorldProgress.ResumePendingLive(p);
            Check(p.gunSoulResetOwnership.handled==0,"phase 1 waits for player/floor");
            p.currentFloorDescriptor=true; p.gunSoulWorldProgress.ResumePendingLive(p); p.gunSoulWorldProgress.ResumePendingLive(p);
            Check(p.gunSoulResetOwnership.handled==1 && !p.gunSoulWorldRecovering,"phase 1 handles once");
            p.Receive(Part(0,2,22,0,1,2,A,22)); p.Receive(Part(0,2,21,0,0,2,A,999));
            p.Receive(Part(0,1,22,0,0,1,A,0)); p.gunSoulWorldProgress.ResumePendingLive(p);
            Check(p.gunSoulWorldRecovering && p.gunSoulResetOwnership.handled==1,"phase 1 cannot demote phase 2; old sequence ignored");
            p.Receive(End(0,21,2,0,A)); p.TickGunSoulWorldRecovery(true,true); p.Ack(0,1,0,1);
            Check(p.starts==0 && !p.gunSoulWorldRecoveryReady,"active live newer than end");
            p.Receive(End(0,22,2,0,A)); p.Receive(Part(0,2,22,0,0,2,B,31));
            var wrong=Part(0,2,22,0,0,2,A,32);wrong.members=7;p.Receive(wrong);
            p.TickGunSoulWorldRecovery(true,true); Check(p.starts==0,"foreign participant/member cannot complete live");
            p.Receive(Part(0,2,22,0,0,2,A,33));p.Receive(Part(0,2,22,0,0,2,A,34));p.TickGunSoulWorldRecovery(true,true);
            Check(p.starts==1 && p.gunSoulWorldAppliedPlans.Contains(22) && p.gunSoulRecoveryResults.Count==0,"live replay not historical");
            var observed=new TrackRoutine(p.current); p.current=observed;
            typeof(GunSoulWorldRecoveryState).GetField("gunSoulWorldRecoveryRoutine",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(p.gunSoulWorldState,observed);
            var room=new RoomHandler(); var obj=new GameObject();var hook=new Hooks();
            obj.components=new object[]{hook};room.interactables.Add(hook);RoomHandler.unassignedInteractableObjects.Add(hook);
            var area=new RoomEventTriggerArea();area.events.Add(hook);room.eventTriggerMap.Add(1,area);
            p.gunSoulWorldState.gunSoulWorldObjects.Add(7,new GunSoulWorldObject {room=room,value=obj,active=true});
            p.gunSoulWorldState.gunSoulWorldHistory.Add(new Frame());p.gunSoulWorldReceipts.Add(new Peer(),new GunSoulWorldReceipt());
            p.RestoreGunSoulPersonalSequence(9);p.gunSoulWorldState.gunSoulWorldObjectSequence=7;
            p.gunSoulRecoveryResults.Add(new Frame());p.Receive(Part(1,3,23,1,0,2,A,9));
            p.ClearGunSoulWorldRecovery();
            Check(p.stops==1 && observed.disposed && !observed.MoveNext(),"stop/dispose pending replay");
            Check(obj.destroyed && !obj.activeSelf && room.interactables.Count==0 && area.events.Count==0 && RoomHandler.unassignedInteractableObjects.Count==0,"native retirement order/results");
            Check(p.gunSoulWorldState.gunSoulWorldPending.Count==0 && p.gunSoulWorldState.gunSoulWorldObjects.Count==0 && p.gunSoulWorldState.gunSoulWorldHistory.Count==0,"all live and historical storage cleared");
            Check(p.gunSoulWorldAppliedPlans.Count==0 && p.gunSoulWorldReceipts.Count==0 && p.gunSoulRecoveryResults.Count==0,"clear applied, receipts, results");
            Check(p.GunSoulWorldRecoveryTopologyCut==null && !p.gunSoulWorldRecovering && p.CaptureGunSoulPersonalSequence()==0 && p.gunSoulWorldState.gunSoulWorldObjectSequence==0,"clear end and watermarks");
            p.gunSoulWorldProgress.ResumePendingLive(p);p.ClearGunSoulWorldRecovery();
            Check(!p.gunSoulWorldRecovering && p.stops==1,"no stale pending replay or second stop");
        }
        private static void Receipts() {
            var p=new EtgMultiplayerPlugin();p.IsClient=false;p.gunSoulResetOwnership.SeedSequence(100);p.drillRoomSentSequence=9;
            var peer=new Peer {admissionAttempt=A,drillRoomAcknowledgedCursor=8};
            var r=new GunSoulWorldReceipt{attempt=B};p.gunSoulWorldReceipts.Add(peer,r);
            Check(!p.GunSoulPeerWorldRecoveryReady(peer),"other admission attempt rejected");
            r.attempt=A;Check(!p.GunSoulPeerWorldRecoveryReady(peer),"below current topology");peer.drillRoomAcknowledgedCursor=9;
            Check(p.GunSoulPeerWorldRecoveryReady(peer),"current attempt eligible");p.CompleteGunSoulPeerWorldRecovery(peer);
            p.drillRoomSentSequence=15;Check(r.completed && r.sequence==100 && r.topologyCut==9 && p.GunSoulPeerWorldRecoveryReady(peer),"completed peer uses frozen cut");
            p.gunSoulResetOwnership.SeedSequence(p.gunSoulSequence+1);Check(!p.GunSoulPeerWorldRecoveryReady(peer),"next sequence requires latest cut");
            peer.drillRoomAcknowledgedCursor=15;
            p.gunSoulResetOwnership.SeedPlan(new Frame{phase=2});
            Check(!p.GunSoulPeerWorldRecoveryReady(peer),"active plan prevents receipt");
            p.gunSoulResetOwnership.SeedPlan(null);p.gunSoulWorldState.gunSoulWorldHistory.Add(new Frame());
            Check(!p.GunSoulPeerWorldRecoveryReady(peer),"new history needs new receipt");
            r.history=1;Check(!p.GunSoulPeerWorldRecoveryReady(new Peer{admissionAttempt=A,drillRoomAcknowledgedCursor=15}),"receipt key is peer identity");
        }
        private static void Online() {
            var p=new EtgMultiplayerPlugin();Time.unscaledTime=0;p.BeginGunSoulWorldRecovery();p.gunSoulOnlineReceipt.RestoreJournal(40);
            p.gunSoulWorldProgress.RecordAppliedHistory(0x01020304);p.Receive(End(0x01020304,45,3,0,Guid.Empty));
            Frame ignored=Part(1,3,44,1,0,1,A,0);ignored.members=1; p.gunSoulRecoveryResults.Add(ignored);
            p.gunSoulRecoveryResults.Add(Part(1,3,40,1,0,1,A,0));
            Frame own=Part(1,3,41,1,0,1,A,0),last=Part(1,3,42,2,0,1,B,0);last.cellX=7;last.cellY=4;
            p.gunSoulRecoveryResults.Add(own);p.gunSoulRecoveryResults.Add(last);p.permitRevival=false;
            p.TickGunSoulOnlineRecovery();
            Check(p.prepared==1 && !p.gunSoulOnlineReceipt.ResultApplied && p.packets.Count==1,"unfinished personal revival cannot acknowledge");
            p.Ack(0,1,0,0x01020305);
            p.permitRevival=true;Time.unscaledTime=1;p.TickGunSoulOnlineRecovery();
            var player=GameManager.Instance.PrimaryPlayer;
            Check(p.prepared==2 && player.moves==1 && player.transform.position.x==7.5f && player.transform.position.y==4.5f,"own result revived, latest eligible result moved player");
            Check(p.gunSoulOnlineReceipt.ResultApplied && !p.gunSoulOnlineReceipt.AcceptsWorldResult(last,1),"committed receipt/watermark");
            p.Ack(1,1,0,0x01020305);p.Ack(2,3,0,0x01020304);
            p.TickGunSoulOnlineRecovery();Check(p.prepared==2 && player.moves==1 && p.packets.Count==3,"duplicates, wrong membership and cadence");
        }
        public static int RunW1905() {
            var field=typeof(EtgMultiplayerPlugin).GetField("gunSoulWorldState",BindingFlags.Instance|BindingFlags.NonPublic);
            Check(field.FieldType.FullName=="EtgMultiplayer.EtgMultiplayerPlugin+GunSoulWorldRecoveryState","CacheCensus owner path");
            foreach(string name in new string[]{"gunSoulWorldHistory","gunSoulWorldObjects","gunSoulWorldPending"})
                Check(field.FieldType.GetField(name,BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Public)!=null,"declared collection "+name);
            History();LiveAndCleanup();Receipts();Online();return checks;
        }
    }
}
'@
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($source in @($native, $spec, $worldProjection, $flow, (Read-Source ($combat + 'WorldReplayProgressCore.cs')),
    (Read-Source 'src/Networking/EtgMultiplayerGunSoulResetWire.cs'), (Read-Source 'src/Networking/EtgMultiplayerPacketSlice.cs'))) {
    $trees.Add((Parse-Source $source))
}
$references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('GunSoulWorld_W19_05', $trees, $references, $settings)
$bytes = [IO.MemoryStream]::new()
try {
    $output = $compilation.Emit($bytes)
    if (!$output.Success) { throw (($output.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
    $type = [Reflection.Assembly]::Load($bytes.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $count = $type.GetMethod('RunW1905').Invoke($null, $null)
    Write-Host "T3-P3-W19-05 PASS: $count checks; actual production flow, host port/forwarders, reset begin/replay and wire; offline C# 5."
} finally { $bytes.Dispose() }
