#requires -Version 7.0
# C#5, in-memory only. Compile both complete changed files in their own original scopes.
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$root = Split-Path -Parent $PSScriptRoot
$traversal = 'src/Gameplay/ItemsAndOther/Traversal/'
$c5 = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Source([string]$file) { [IO.File]::ReadAllText((Join-Path $root $file)) }
function Tree([string]$source) { [CSharpSyntaxTree]::ParseText($source, $c5) }
$leaf = Source ($traversal + 'EtgMultiplayerCrestOffering.cs')
$adapter = Source ($traversal + 'EtgMultiplayerCrestConversation.cs')
$ns = (Tree $leaf).GetRoot().Members
if ($ns.Count -ne 1 -or $ns[0].Name.ToString() -cne 'EtgMultiplayer' -or $ns[0].Members.Count -ne 1 -or
    $ns[0].Members[0].Identifier.ValueText -cne 'CrestOfferingCoordinator' -or $ns[0].Members[0].Modifiers.ToString() -cne 'internal static') {
    throw 'Expected the standalone coordinator without a plugin partial.'
}
# Include the existing native-binding types and real sibling entry/prefix, not reimplementations.
$state = (Tree (Source ($traversal + 'EtgMultiplayerCrestState.cs'))).GetRoot().Members[0].Members[0]
$slots = foreach ($name in 'CrestDoorBinding','CrestDoorOffering','crestDoorBindings','crestDoorOfferingScope','ScheduleCrestDoorOffering','CrestDoorRemovePassivePrefix') {
    $match = @($state.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($match.Count -ne 1) { throw "Missing or ambiguous real binding: $name" }
    $match[0].ToString()
}
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

// Managed, in-process doubles. No native game, sockets, Harmony patching or disk persistence.
namespace UnityEngine {
    public class Component { public Transform transform = new Transform(); }
    public class Transform { public Vector3 position; }
    public struct Vector3 { public float x, y; public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); } }
    public struct Vector2 {
        public float x, y;
        public Vector2(float x, float y) { this.x=x; this.y=y; }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public float sqrMagnitude { get { return x*x+y*y; } }
    }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator {
    public class RoomHandler {}
    public class Dungeon {
        public int starts;
        public void StartCoroutine(IEnumerator routine) { if (routine==null) throw new Exception("null door coroutine"); starts++; }
    }
}
namespace HarmonyLib {
    public static class AccessTools {
        private const BindingFlags All = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
        public static FieldInfo Field(Type type,string name) { return type.GetField(name,All); }
        public static MethodInfo Method(Type type,string name) { return type.GetMethod(name,All); }
        public static MethodInfo Method(Type type,string name,Type[] args) { return type.GetMethod(name,All,null,args,null); }
    }
    public class HarmonyMethod {
        public readonly MethodInfo method;
        public HarmonyMethod(Type type,string name) { method=type.GetMethod(name); }
    }
    public class Harmony {
        public readonly List<string> hooks=new List<string>();
        public void Patch(MethodInfo original,HarmonyMethod prefix=null,HarmonyMethod postfix=null) {
            hooks.Add(original.Name+":"+(prefix!=null?"pre:"+prefix.method.Name:"post:"+postfix.method.Name));
        }
    }
}
public class PassiveItem { public int PickupObjectId; }
public class CathedralCrestItem : PassiveItem { public CathedralCrestItem() { PickupObjectId=305; } }
public class HealthHaver { public bool HasCrest=true, IsDead; }
public class PlayerController {
    public bool IsGhost; public HealthHaver healthHaver=new HealthHaver();
    public readonly List<PassiveItem> passiveItems=new List<PassiveItem>();
    public int removals,removeCalls;
    public void RemovePassiveItem(int id) {
        removeCalls++;
        if (!EtgMultiplayer.EtgMultiplayerPlugin.CrestDoorRemovePassivePrefix(this,id)) return;
        int index=passiveItems.FindIndex(delegate(PassiveItem i) { return i.PickupObjectId==id; });
        if(index<0) throw new Exception("missing test crest");
        passiveItems.RemoveAt(index); removals++;
    }
    public void SetInputOverride(string k) {} public void ClearInputOverride(string k) {}
}
public class GameManager {
    public static GameManager Instance; public static bool HasInstance { get { return Instance!=null; } }
    public PlayerController PrimaryPlayer=new PlayerController(); public Dungeon Dungeon=new Dungeon(); public bool IsLoadingLevel;
}
public class SpeculativeRigidbody { public T GetComponent<T>() where T:class { return null; } }
public class CollisionData {}
public sealed class CrestCryoValueStub { public bool Value { get; set; } }
public class CrestDoorController : Component {
    public bool m_isOpen; public CrestCryoValueStub m_cryoBool; public float m_transitionTime,m_previousTransitionTime;
    public bool isActiveAndEnabled; public Transform talkPoint; public string displayTextKey,acceptOptionKey,declineOptionKey;
    public void HandleGoToCathedral(SpeculativeRigidbody a,SpeculativeRigidbody b,CollisionData c) {}
    public IEnumerator HandleShrineConversation(PlayerController p) { yield break; }
    public IEnumerator Open() { yield break; }
}
public static class TextBoxManager {
    public static IDictionary extantTextBoxMap;
    public static bool HasTextBox(Transform p) { return false; } public static void ClearTextBox(Transform p) {}
    public static void ShowStoneTablet(Vector3 v,Transform t,float f,string s) {}
}
public static class StringTableManager { public static string GetString(string k) { return k; } }
public class ConversationBarStub { public void HideBar() {} }
public class GameUIItemController { public void UndimItemSprite() {} }
public class GameUIAmmoController { public void UndimGunSprite() {} }
public class GameUIRoot {
    public static GameUIRoot Instance; public static bool HasInstance { get {return Instance!=null;} }
    public bool DisplayingConversationBar,m_displayingPlayerConversationOptions,hasSelectedOption; public int selectedResponse;
    public ConversationBarStub ConversationBar; public GameUIItemController[] itemControllers; public GameUIAmmoController[] ammoControllers;
    public bool DisplayPlayerConversationOptions(PlayerController p,params string[] options) { return false; }
    public IEnumerator HandlePlayerConversationResponse() { yield break; }
    public bool GetPlayerConversationResponse(out int response) { response=-1; return false; }
    public void StopCoroutine(IEnumerator e) {} public void ToggleLowerPanels(bool a,bool b,string k) {}
}
namespace EtgMultiplayer {
    public struct PeerHandle : IEquatable<PeerHandle> {
        public int id;
        public bool Equals(PeerHandle other) { return id==other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
    }
    public struct CrestDoorEvent { public int Id; public float X,Y; }
    public static class CrestDoorWire { public const byte EnvironmentKind=11; }

    public partial class EtgMultiplayerPlugin {
        private static EtgMultiplayerPlugin Instance;
        private const int PendingHostRequestCapacity=1024, PendingHostRequestPerConnection=256;
        private const float EnvironmentRequestTotalTimeout=5f, PeerTimeout=10f;
        private bool sessionStarted=true,hosting,IsClient,TransportReady=true,HasManualPeer=true,recoveryRuntimeEnabled=true;
        private bool localDowned,settlementPending,settlementFinalized,ClientRecoveryBlocked,CheckpointLocalBlocked;
        private bool applyingRecovery,clientJournalRestoreActive,generationAssemblyOpen;
        private uint sessionEpoch=71, nextRequest;
        private int hostFloorCounter=4,myFloor=4; private byte mySlot=1; private Guid participantId;
        private object currentFloorDescriptor=new object();
        private PeerHandle manualPeer=new PeerHandle{id=7};
        private sealed class Peer {
            public int assignedSlot,environmentInFlight,floor=4; public uint connectionGeneration=27;
            public float lastRx; public Guid participantId; public PeerHandle handle; public bool hasPos=true; public Vector3 netPos;
        }
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private sealed class PendingEnvironmentRequest {
            public CrestOfferingFrame crestOffering; public int slot,floor; public uint epoch,connectionGeneration; public float receivedAt;
        }
        private sealed class HostEnvironmentQueue { public readonly Queue<PendingEnvironmentRequest> requests=new Queue<PendingEnvironmentRequest>(); }
        private sealed class ReplayQueue { public int pending; public void HostRequestQueued() { pending++; } }
        private sealed class EnvironmentState {
            public readonly ReplayQueue replayQueue=new ReplayQueue(); public int pendingHostEnvironmentCount { get {return replayQueue.pending;} }
        }
        private readonly EnvironmentState environmentState=new EnvironmentState();
        private readonly HostEnvironmentQueue environmentQueue=new HostEnvironmentQueue();
        private HostEnvironmentQueue HostEnvironmentQueueFor(Peer peer) { return environmentQueue; }

        /* production crest binding and offering slots */
        private static CrestDoorBinding fixtureDoor;
        private static CrestDoorBinding FindCrestDoor(CrestDoorEvent value) { return value.Id==41?fixtureDoor:null; }
        private int wakes, ranges;
        partial void TryWakeCrestDoorRoom(CrestOfferingFrame f,ref CrestDoorBinding b) { wakes++; }
        partial void CheckCrestOfferingRange(CrestDoorBinding b,CrestOfferingFrame f,Vector2 remotePos,ref bool rejected) { ranges++; }
        private static int EnvironmentId(byte kind,Component c) { return 41; }
        private uint ResolveEnvironmentTransaction(uint txn=0u) { return ++nextRequest; }
        private static bool FloorAlreadyStandsHere(object f) {return f!=null;}
        private bool EnvironmentSceneReady() {return true;} private bool IsHostOrClientLoading() {return false;}
        private void TickHostEnvironmentRequests(bool onlyCrest) { throw new Exception("unexpected environment tick"); }
        private bool CanUseLocalNpc(PlayerController p) {return false;}
        private static CrestDoorBinding FindCrestDoor(CrestDoorController door) { return door==fixtureDoor.door?fixtureDoor:null; }
        private void LogBoth(string s) {} private void ReportNpcInteractionError(Exception e) { throw e; }

        private readonly List<CrestOfferingFrame> packets=new List<CrestOfferingFrame>();
        private void SendRunPacket(byte[] bytes,PeerHandle peer) {
            CrestOfferingFrame f;
            if(!peer.Equals(manualPeer) || !CrestOfferingWire.TryRead(bytes,out f)) throw new Exception("invalid outbound fixture packet");
            packets.Add(f);
        }
        private void QueueRecoveryReceive(byte[] bytes,PeerHandle source) { throw new NotSupportedException(); }
        private int sends(CrestOfferingCommand command) { return packets.FindAll(delegate(CrestOfferingFrame f) { return f.command==command; }).Count; }
        private readonly Queue<bool> results=new Queue<bool>();
        private readonly List<bool> committedAtWrite=new List<bool>();
        private Guid observedOperation; private Action duringEnsure;
        private bool PersistNpcContributionState() {
            CrestOfferingTransaction t;
            committedAtWrite.Add(crestOfferings.TryGetValue(observedOperation,out t) && t.committed);
            return results.Count==0 || results.Dequeue();
        }
        private bool EnsureNpcHostTransactions() {
            if(duringEnsure!=null) { var run=duringEnsure; duringEnsure=null; run(); } return true;
        }
        private class PickupState {public int pickupId;}
        private sealed class RecoveryEquipment {public PickupState state=new PickupState();}
        private sealed class RecoveryInventory {public readonly List<RecoveryEquipment> passives=new List<RecoveryEquipment>();}
        private static RecoveryInventory CaptureRecoveryInventory(PlayerController player) {
            var result=new RecoveryInventory();
            foreach (PassiveItem i in player.passiveItems) result.passives.Add(new RecoveryEquipment{state=new PickupState{pickupId=i.PickupObjectId}});
            return result;
        }
        private static void RequireRecovery(bool ok,string why) {if(!ok)throw new InvalidDataException(why);}
        private static readonly Guid HostId=new Guid("11111111-1111-1111-1111-111111111111");
        private static readonly Guid GuestId=new Guid("22222222-2222-2222-2222-222222222222");
        private static int checks;
        private static void Check(bool ok,string label) { if(!ok) throw new Exception(label); checks++; }
        private static void Invalid(Action action,string label) {
            try { action(); } catch(InvalidDataException) {checks++;return;} throw new Exception(label);
        }
        private static EtgMultiplayerPlugin Fresh(bool client) {
            var p=new EtgMultiplayerPlugin(); Instance=p;
            p.IsClient=client; p.hosting=!client; p.participantId=client?GuestId:HostId;
            GameManager.Instance=new GameManager(); GameManager.Instance.PrimaryPlayer.passiveItems.Add(new CathedralCrestItem());
            Time.unscaledTime=10f;
            fixtureDoor=new CrestDoorBinding { door=new CrestDoorController(),dungeon=GameManager.Instance.Dungeon };
            crestDoorBindings.Clear(); crestDoorBindings.Add(fixtureDoor); crestDoorOfferingScope=null;
            var peer=new Peer { handle=p.manualPeer,participantId=GuestId,assignedSlot=1 };
            p.peers.Add(p.manualPeer,peer); p.remotePlayers.Add(1,peer);
            return p;
        }
        private static CrestOfferingFrame Frame(CrestOfferingCommand cmd,Guid owner,Guid token) {
            return new CrestOfferingFrame { command=cmd,slot=1,epoch=71,floor=4,door=41,
                request=11,operation=Guid.NewGuid(),requester=owner,token=token };
        }
        private void Receive(CrestOfferingFrame f) { ProcessReceivedCrestOffering(CrestOfferingWire.Build(f),manualPeer); }
        private static CrestOfferingFrame Reply(CrestOfferingFrame source,CrestOfferingCommand cmd) {
            var copy=CrestOfferingWire.Copy(source,cmd); copy.offerings.Clear();return copy;
        }
        private static void HookAndRequest() {
            var p=Fresh(true); var other=new EtgMultiplayerPlugin();
            Check(!ReferenceEquals(p.crestOfferings,other.crestOfferings) && !ReferenceEquals(p.crestBindings,other.crestBindings),"per-plugin maps");
            var harmony=new Harmony(); p.InstallCrestConversationHooks(harmony);
            Check(string.Join(",",harmony.hooks.ToArray())=="HandleGoToCathedral:pre:CrestTransitionPrefix,DisplayPlayerConversationOptions:pre:CrestOptionsOpeningPrefix,HandlePlayerConversationResponse:post:CrestOptionsRoutinePostfix,HandleShrineConversation:pre:CrestConversationPrefix","Harmony names and install order");
            var player=GameManager.Instance.PrimaryPlayer;
            p.results.Enqueue(false);
            Check(!p.ScheduleCrestDoorOffering(fixtureDoor.door,player,(CathedralCrestItem)player.passiveItems[0]),"failed client request");
            var rejected=p.crestOfferings[fixtureDoor.requestOperation];
            Check(rejected.cancelled && !rejected.pendingRequest && !fixtureDoor.requestPending && !fixtureDoor.queued,"failed request releases binding");
            Check(p.committedAtWrite.Count==1 && p.packets.Count==0 && player.removeCalls==0,"failed request has no RPC or native removal");
            Check(p.ScheduleCrestDoorOffering(fixtureDoor.door,player,(CathedralCrestItem)player.passiveItems[0]),"new request after rejection");
            Check(fixtureDoor.requestPending && p.sends(CrestOfferingCommand.Request)==1 && p.crestOfferings.Count==2,"successful request only after write");
        }
        private static void ClientReplay() {
            var p=Fresh(true); var player=GameManager.Instance.PrimaryPlayer; var item=player.passiveItems[0];
            Guid token=p.CrestItemToken(item);
            var f=Frame(CrestOfferingCommand.Prepare,GuestId,token); p.observedOperation=f.operation;
            p.crestBindings.SetEpoch(70);
            p.ProcessReceivedCrestOffering(CrestOfferingWire.Build(f),new PeerHandle{id=8});
            Check(p.crestOfferings.Count==0 && p.crestBindings.HasEpochChanged(71),"wrong manual peer");
            f.epoch=70; p.Receive(f); f.epoch=71;
            Check(p.crestOfferings.Count==0 && p.crestBindings.HasEpochChanged(71),"client wrong epoch");
            f.floor=3; p.Receive(f); f.floor=4;
            Check(p.crestOfferings.Count==0 && p.crestBindings.HasEpochChanged(71),"client wrong prepare floor");
            p.results.Enqueue(false); p.Receive(f);
            var t=p.crestOfferings[f.operation];
            Check(!t.prepared && t.frame.offerings[GuestId]==token && p.packets.Count==0 && !p.crestBindings.HasEpochChanged(71),"failed prepare records token but sends nothing");
            p.Receive(f);
            Check(t.prepared && t.expiresAt==15f && p.committedAtWrite.Count==2 && p.sends(CrestOfferingCommand.Offer)==1,"prepare persists before offer");
            var duplicate=Reply(f,CrestOfferingCommand.Prepare); duplicate.token=Guid.NewGuid(); p.Receive(duplicate);
            Check(ReferenceEquals(p.crestOfferings[f.operation],t) && p.committedAtWrite.Count==2 && p.packets.Count==2
                && p.packets[1].token==token && t.frame.token==token,"duplicate prepare reoffers original token");
            var foreign=Frame(CrestOfferingCommand.Commit,HostId,Guid.NewGuid()); foreign.offerings.Add(HostId,foreign.token);
            p.Receive(foreign);
            Check(p.crestOfferings.Count==1 && !t.committed,"commit excluding this owner ignored");
            var commit=Reply(f,CrestOfferingCommand.Commit); commit.offerings.Add(GuestId,token); commit.floor=3;
            fixtureDoor.requestPending=true; fixtureDoor.requestOperation=f.operation; t.pendingRequest=true;
            p.results.Enqueue(false); p.Receive(commit);
            Check(t.committed && !t.pendingRequest && !fixtureDoor.requestPending && !t.cancelled && !t.localApplied
                && player.removeCalls==0 && p.sends(CrestOfferingCommand.Ack)==0,"old-floor committed replay: prewrite failure");
            p.results.Enqueue(true); p.results.Enqueue(false); p.Receive(commit);
            Check(t.localApplied && !t.localPersisted && player.removeCalls==1 && player.removals==1
                && player.passiveItems.Count==0 && crestDoorOfferingScope==null && p.sends(CrestOfferingCommand.Ack)==0,"postwrite failure defers ACK, not removal");
            int writes=p.committedAtWrite.Count; p.Receive(commit);
            Check(t.localPersisted && p.committedAtWrite.Count==writes+1 && player.removeCalls==1 && p.sends(CrestOfferingCommand.Ack)==1,"retry persists without prewrite");
            p.Receive(commit); p.Receive(Reply(f,CrestOfferingCommand.Reject)); p.Receive(f);
            Check(!t.cancelled && t.committed && p.committedAtWrite.Count==writes+1 && player.removeCalls==1
                && p.sends(CrestOfferingCommand.Ack)==2 && p.sends(CrestOfferingCommand.Offer)==2,"committed replay only re-ACKs");
        }
        private static void HostTransitions() {
            var p=Fresh(false); var peer=p.peers[p.manualPeer]; var player=GameManager.Instance.PrimaryPlayer;
            var f=Frame(CrestOfferingCommand.Request,GuestId,Guid.NewGuid()); p.observedOperation=f.operation;
            p.ProcessReceivedCrestOffering(CrestOfferingWire.Build(f),new PeerHandle{id=88});
            f.slot=2;p.Receive(f);f.slot=1;
            Check(p.crestOfferings.Count==0 && peer.environmentInFlight==0,"unknown source or wrong assigned slot");
            f.epoch=70;p.Receive(f);f.epoch=71;
            Check(p.crestOfferings.Count==0,"host wrong epoch");
            f.requester=HostId;p.Receive(f);f.requester=GuestId;
            Check(p.crestOfferings.Count==0 && p.packets.Count==0,"host mismatched requester");
            var old=Frame(CrestOfferingCommand.Request,GuestId,Guid.NewGuid());old.floor=3;p.Receive(old);
            Check(p.crestOfferings[old.operation].cancelled && p.sends(CrestOfferingCommand.Reject)==1 && peer.environmentInFlight==0,"host wrong floor rejects without enqueue");
            p.Receive(old);Check(p.sends(CrestOfferingCommand.Reject)==2,"rejected request replay");
            p.Receive(f);p.Receive(f);
            var t=p.crestOfferings[f.operation]; var queued=p.environmentQueue.requests.Dequeue();
            Check(t.queued && peer.environmentInFlight==1 && p.environmentState.pendingHostEnvironmentCount==1 && queued.slot==1
                && queued.floor==4 && queued.epoch==71 && queued.connectionGeneration==27 && queued.receivedAt==10f,"request queued once with peer/world identity");
            var q=Reply(f,CrestOfferingCommand.Query); p.Receive(q);
            Check(p.packets.Count==2,"no premature query response");
            p.BeginCrestOffering(t,1);
            Check(!t.queued && t.prepared && t.members.Count==2 && t.binding==fixtureDoor && fixtureDoor.queued
                && p.wakes==1 && p.ranges==1 && p.sends(CrestOfferingCommand.Prepare)==1,"door wake and prepare");
            var offer=Reply(f,CrestOfferingCommand.Offer); p.results.Enqueue(false);p.Receive(offer);
            Check(!t.committed && !t.cancelled && p.committedAtWrite[p.committedAtWrite.Count-1] && t.frame.offerings[GuestId]==f.token,"commit write failure rolls back");
            Check(player.removeCalls==0 && GameManager.Instance.Dungeon.starts==0 && p.sends(CrestOfferingCommand.Commit)==0,"failed commit has no native or publish effects");
            offer.token=Guid.NewGuid();p.Receive(offer);
            Check(t.committed && t.localPersisted && t.frame.offerings[GuestId]==f.token && player.removeCalls==1
                && GameManager.Instance.Dungeon.starts==1 && p.sends(CrestOfferingCommand.Commit)==1,"repeated offer commits the first token after a durable write");
            int writes=p.committedAtWrite.Count;
            p.Receive(f);p.Receive(q);p.Receive(Reply(f,CrestOfferingCommand.Cancel));
            Check(t.committed && p.sends(CrestOfferingCommand.Commit)==4 && p.committedAtWrite.Count==writes
                && player.removeCalls==1 && GameManager.Instance.Dungeon.starts==1,"committed request/query/cancel replay without reapplication");
            var ack=Reply(f,CrestOfferingCommand.Ack);p.Receive(ack);p.Receive(ack);
            Check(t.acknowledged.Count==1 && t.acknowledged.Contains(GuestId),"duplicate ACK idempotent");
            var next=Frame(CrestOfferingCommand.Request,GuestId,Guid.NewGuid());p.Receive(next);
            p.BeginCrestOffering(p.crestOfferings[next.operation],1);
            Check(p.crestOfferings[next.operation].cancelled && p.wakes==1,"same door committed only once");
            var absent=Frame(CrestOfferingCommand.Query,GuestId,Guid.NewGuid());p.Receive(absent);
            Check(p.packets[p.packets.Count-1].command==CrestOfferingCommand.Reject
                && p.packets[p.packets.Count-1].operation==absent.operation,"unknown query is rejected from incoming frame");
        }
        private static void AdmissionEdges() {
            var p=Fresh(false);
            var f=Frame(CrestOfferingCommand.Request,GuestId,Guid.NewGuid());
            p.Receive(f);var t=p.crestOfferings[f.operation];
            var cancel=Reply(f,CrestOfferingCommand.Cancel);cancel.requester=HostId;p.Receive(cancel);
            Check(!t.cancelled && t.queued,"cancel from different requester ignored");
            p.BeginCrestOffering(t,1);
            var bad=Reply(f,CrestOfferingCommand.Offer);bad.token=Guid.NewGuid();p.Receive(bad);
            Check(t.cancelled && !t.committed && !fixtureDoor.queued && GameManager.Instance.Dungeon.starts==0,"requester token mismatch rejects");
            var expired=Frame(CrestOfferingCommand.Request,GuestId,Guid.NewGuid());p.Receive(expired);
            Time.unscaledTime=15f;p.BeginCrestOffering(p.crestOfferings[expired.operation],1);
            Check(p.crestOfferings[expired.operation].cancelled && p.wakes==1,"exact timeout boundary before wake");
            var restored=Frame(CrestOfferingCommand.Request,GuestId,Guid.NewGuid());
            p.duringEnsure=delegate {
                var saved=CrestOfferingWire.Copy(restored,CrestOfferingCommand.Commit); saved.offerings.Add(GuestId,saved.token);
                p.crestOfferings.Add(saved.operation,new CrestOfferingTransaction{frame=saved,committed=true});
            };
            int pending=p.environmentState.pendingHostEnvironmentCount;p.Receive(restored);
            Check(p.crestOfferings[restored.operation].committed && p.environmentState.pendingHostEnvironmentCount==pending
                && p.packets[p.packets.Count-1].command==CrestOfferingCommand.Commit,"host lookup sees recovery loaded during ensure");
            // Admission uses the frame captured before Ensure; subsequent commit validation uses the current one.
            p=Fresh(false);var captured=Frame(CrestOfferingCommand.Request,GuestId,Guid.NewGuid());p.Receive(captured);
            var pendingTransaction=p.crestOfferings[captured.operation];
            p.duringEnsure=delegate { var changed=CrestOfferingWire.Copy(captured,captured.command);changed.floor=3;pendingTransaction.frame=changed; };
            p.BeginCrestOffering(pendingTransaction,1);
            Check(p.wakes==1 && p.ranges==1 && pendingTransaction.cancelled && p.sends(CrestOfferingCommand.Prepare)==1,
                "begin keeps the pre-ensure frame; commit uses current frame");
        }
        private static void Recovery() {
            var p=Fresh(true);var player=GameManager.Instance.PrimaryPlayer; Guid token=p.CrestItemToken(player.passiveItems[0]);
            var f=Frame(CrestOfferingCommand.Commit,GuestId,token);f.offerings.Add(GuestId,token);
            p.crestOfferings.Add(f.operation,new CrestOfferingTransaction{frame=f,committed=true});
            var prepared=Frame(CrestOfferingCommand.Prepare,GuestId,token);prepared.offerings.Add(GuestId,token);
            p.crestOfferings.Add(prepared.operation,new CrestOfferingTransaction{frame=prepared,prepared=true});
            var skipped=Frame(CrestOfferingCommand.Prepare,HostId,Guid.NewGuid());
            p.crestOfferings.Add(skipped.operation,new CrestOfferingTransaction{frame=skipped});
            var cancelled=Frame(CrestOfferingCommand.Prepare,GuestId,token);cancelled.offerings.Add(GuestId,token);
            p.crestOfferings.Add(cancelled.operation,new CrestOfferingTransaction{frame=cancelled,cancelled=true});
            CrestRecoverySnapshot capture;
            var inventory=p.CaptureCrestRecoveryInventory(player,out capture);
            Check(capture.items[token]==0 && capture.transactions.Count==2 && !ReferenceEquals(capture.transactions[0],f),"capture copies only committed or own prepared transactions");
            ValidateCrestRecovery(capture,inventory,GuestId,71,4);
            ValidateCrestRecovery(capture,inventory,GuestId,0,0);
            ValidateCrestRecovery(null,null,HostId,0,0);
            Invalid(delegate {ValidateCrestRecovery(capture,inventory,GuestId,72,4);},"saved wrong epoch");
            Invalid(delegate {ValidateCrestRecovery(capture,inventory,GuestId,71,3);},"saved future floor");
            Invalid(delegate {ValidateCrestRecovery(capture,inventory,HostId,71,4);},"saved wrong owner");
            inventory.passives[0].state.pickupId=1;
            Invalid(delegate {ValidateCrestRecovery(capture,inventory,GuestId,71,4);},"saved non-crest slot");
            CrestRecoverySnapshot restored;
            using(var stream=new MemoryStream()) {
                using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)) WriteCrestRecovery(writer,capture);
                stream.Position=0;using(var reader=new BinaryReader(stream)) restored=ReadCrestRecovery(reader);
            }
            Check(restored.items[token]==0 && restored.transactions.Count==2 && restored.transactions[0].token==token,"memory journal round-trip");
            using(var empty=new BinaryReader(new MemoryStream())) Check(ReadCrestRecovery(empty)==null,"legacy absent suffix");
            var host=Fresh(false);host.sessionEpoch=72;host.RestoreCrestTransactions(restored);
            var committed=host.crestOfferings[f.operation];var hostPrepared=host.crestOfferings[prepared.operation];
            Check(committed.committed && !committed.cancelled && committed.frame.epoch==72 && f.epoch==71
                && hostPrepared.cancelled && !hostPrepared.prepared && hostPrepared.expiresAt==0f,"host restores new epoch and cancels undecided");
            committed.localApplied=true;committed.localPersisted=true;host.RestoreCrestTransactions(restored);
            Check(ReferenceEquals(committed,host.crestOfferings[f.operation]) && committed.localApplied && committed.localPersisted,"restoring committed transaction is idempotent");
            var client=Fresh(true);client.RestoreCrestRecovery(restored,GameManager.Instance.PrimaryPlayer);
            var clientPrepared=client.crestOfferings[prepared.operation];PassiveItem bound;
            Check(clientPrepared.prepared && !clientPrepared.cancelled && !clientPrepared.pendingRequest && clientPrepared.retryAt==0f
                && client.crestBindings.TryGetItem(token,out bound) && ReferenceEquals(bound,GameManager.Instance.PrimaryPlayer.passiveItems[0]),"restored client token and prepared state");
        }
        public static int RunW1710() { checks=0;HookAndRequest();ClientReplay();HostTransitions();AdmissionEdges();Recovery();return checks; }
    }
}
'@
$baseTrees = [Collections.Generic.List[SyntaxTree]]::new()
foreach ($file in 'src/Networking/EtgMultiplayerCrestOfferingWire.cs', ($traversal+'EtgMultiplayerCrestBindingCore.cs'), ($traversal+'EtgMultiplayerCrestRecovery.cs')) {
    $baseTrees.Add((Tree (Source $file)))
}
$baseTrees.Add((Tree ($fixture.Replace('/* production crest binding and offering slots */', ($slots -join [Environment]::NewLine)))))
$refs = [Collections.Generic.List[MetadataReference]]::new()
foreach ($dll in Get-ChildItem (Join-Path $PSHOME 'ref') -File -Filter '*.dll') { $refs.Add([MetadataReference]::CreateFromFile($dll.FullName)) }
$opts = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary)
$base = [CSharpCompilation]::Create('W1710', $baseTrees.ToArray(), $refs.ToArray(), $opts)
function Verify([string]$tag, [string]$policy, [string]$hostSource, [string]$expectedFailure) {
    $stream = [IO.MemoryStream]::new()
    try {
        $comp = $base.WithAssemblyName('W1710_' + $tag).AddSyntaxTrees((Tree $policy), (Tree $hostSource))
        $emit = $comp.Emit($stream)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        try { $checks = $type::RunW1710() } catch {
            if (!$expectedFailure -or $_.Exception.GetBaseException().Message -cne $expectedFailure) { throw }
            Write-Output "EXPECTED $tag : $expectedFailure"
            return
        }
        if ($expectedFailure) { throw "Undetected negative control: $tag" }
        Write-Output "W17-10: $checks C#5 managed assertions passed"
    } finally { $stream.Dispose() }
}
Verify 'current' $leaf $adapter ''
Verify 'request_identity' ($leaf.Replace('if (frame.requester != peer) break;', 'if (frame.requester == Guid.Empty) break;')) $adapter 'host mismatched requester'
Verify 'commit_rollback' $leaf ($adapter.Replace('if (!PersistNpcContributionState()) { transaction.committed = false; return; }', 'if (!PersistNpcContributionState()) return;')) 'commit write failure rolls back'
'PASS T3-P3-W17-10: two complete source units, two negative controls; no save files, native game or sockets.'
