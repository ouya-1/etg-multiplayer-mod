using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class HealthHaver {public bool PreventAllDamage;}
public class Dungeon {public object data=new object();}
public partial class GameManager {
    public static GameManager Instance; public static bool HasInstance {get{return Instance!=null;}}
    public PlayerController PrimaryPlayer=new PlayerController(); public Dungeon Dungeon=new Dungeon(); public bool IsLoadingLevel;
    public void SetNextLevelIndex(int i) { }
}
public partial class PlayerController {
    public object inventory=new object(),carriedConsumables=new object();public HealthHaver healthHaver=new HealthHaver();public PlayableCharacters characterIdentity;
    public bool inputLocked;public int releases;public void SetInputOverride(string s){inputLocked=true;}public void ClearInputOverride(string s){inputLocked=false;releases++;}
}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    // No native load, mounting or transport. Tick, prepare, receipt image/owner checks and release are product methods.
    private const string RecoveryInput="recovery";
    private struct PeerHandle {public int n;public static implicit operator PeerHandle(int i){return new PeerHandle{n=i};}}
    private class Peer {public Guid participantId;public uint originBinding,connectionGeneration;public PeerHandle handle;public byte assignedSlot;}
    private Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();private Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    private static bool IsClient {get{return false;}}private Guid ParticipantForSlot(int slot){throw new NotSupportedException();}
    private static bool RemoteIdentityAdmitted(byte slot,uint binding,Peer p){throw new NotSupportedException();}
    private bool recoveryRuntimeEnabled=true,sessionStarted=true,hostContinuationPending,hostContinuationPrepared,hostSelectingCharacter,clientHostResumeRequired;
    private bool localDowned,DebugModeEnabled,DebugGodModeSelected,recoverySavedPreventDamage,ready;
    private HashSet<PlayerController> godModePlayers=new HashSet<PlayerController>();private PlayerController recoveryProtectedPlayer,coopProtectedPlayer;
    private FloorDescriptor currentFloorDescriptor,clientLoadingFloor;private object checkpointGenerationContext;
    private int myFloor=2,hostFloorCounter=2,lastFollowedFloor=2,nativeLoads,restoredPlayers;private long hostContinuationRestores;private byte mySlot;
    private Guid wireSessionId=Guid.NewGuid(),runId=Guid.NewGuid();private uint sessionEpoch=7,localOriginBinding=8,layout=7;
    private HostCheckpoint continuingHostCheckpoint,clientHostCheckpoint;
    private void ProtectForRecovery(){var p=GameManager.Instance.PrimaryPlayer;recoveryProtectedPlayer=p;p.SetInputOverride(RecoveryInput);p.healthHaver.PreventAllDamage=true;}
    private bool NativeFloorReady(FloorDescriptor d){return ready;} private uint CheckpointLayoutHash(){return layout;}
    private static bool NativePlayerInputReady(PlayerController p){return true;} private static bool FloorDestinationAvailable(FloorDescriptor d,GameManager gm){return d.scene=="tt_castle";}
    private static bool SelectCheckpointCharacter(byte id){throw new NotSupportedException();} private void RestoreCheckpointPlayer(CheckpointPlayer p){restoredPlayers++;}
    private void InvokeNativeFloorDestination(FloorDescriptor d){nativeLoads++;} private static void ApplyCheckpointNativeContext(CheckpointNativeContext c){}
    private static void RestoreNpcShopPersonal(PlayerController p,NpcShopPersonal s){}private static void RetainMountedCrestBindings(PlayerController p){}

    // A real native stat getter is reached exactly once in each registered enum loop; without
    // any nonzero native stats no second read/write occurs. This passive boundary counts full
    // HCP serializations without patching a statement in the product's tick or encoder.
    private static void HostWait() {
        var bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes));
        foreach(string fault in new[]{"none","content","participant","layout","ended","failed-receipt"}) {
            Install(false,"");var p=Instance;p.participantId=Host;
            var h=p.continuingHostCheckpoint=Checkpoint("ext");p.currentFloorDescriptor=h.floor;
            // The player owns one trade; the host ledger owns that and a second, different transaction.
            var trades=NpcTradeCodec.Decode(h.npcTransactions);var second=NpcTradeCodec.Copy(trades[0]);
            second.id=Guid.NewGuid();second.payments[0].id=Guid.NewGuid();second.pickupId++;trades.Add(second);h.npcTransactions=NpcTradeCodec.Encode(trades);
            GameManager.Instance=new GameManager();var player=GameManager.Instance.PrimaryPlayer;p.hostContinuationPending=true;
            p.TickHostContinuation();Check(p.hostContinuationPrepared && p.nativeLoads==1 && p.restoredPlayers==1 && player.inputLocked,"wait prepare receipt and request exactly one native load/"+fault);
            if(!p.hostContinuationPrepared)continue;
            if(fault=="failed-receipt")p.hostCheckpointNativeRestore.failed=true;
            // Calibrate per encode after setup. Each tick in the wait loop sees the same valid HCP.
            GameStats.Reads=0;EncodeHostCheckpoint(h);int per=GameStats.Reads;
            p.TickHostContinuation();int before=GameStats.Reads;long start=bytes();
            for(int n=0;n<32;n++)p.TickHostContinuation();
            long allocated=bytes()-start;int reads=GameStats.Reads-before;
            if(fault=="none")Console.WriteLine("WAIT frames=32 full-stat-reads="+reads+" reads-per-encode="+per+" B/frame="+(allocated/32.0));
            Check(per>0 && reads==0 && p.hostContinuationPending && player.inputLocked && player.releases==0 && p.nativeLoads==1,"wait no full re-encode or release/"+fault);
            if(fault=="content")h.players[1].inventory.currency++; // still encodable, no longer matches the approved image
            if(fault=="participant")p.participantId=Guid.NewGuid();if(fault=="layout")p.layout++;if(fault=="ended")h.ended=true;
            p.ready=true;p.TickHostContinuation();
            Check(fault=="none"?!p.hostContinuationPending && p.hostContinuationRestores==1 && !player.inputLocked && !player.healthHaver.PreventAllDamage && player.releases==1
                :p.hostContinuationPending && p.hostContinuationRestores==0 && player.inputLocked && player.healthHaver.PreventAllDamage && player.releases==0,
                "ready releases only the approved complete checkpoint/"+fault);
        }
    }
    private static void TextTable(int first) {
        var db=new List<PickupObject>(new PickupObject[first+40]); var keys=new CompatPickupCatalog();
        db[0]=new Gun{PickupObjectId=0};db[1]=new Gun{PickupObjectId=1};db[2]=new Gun{PickupObjectId=2};
        for(int i=0;i<40;i++){int id=first+i;db[id]=new Gun{PickupObjectId=id};keys.Register("fixture:long"+i.ToString("D2"),id);}
        PickupObjectDatabase.Objects=db;CompatApi.InstalledPickups=keys; Instance=new EtgMultiplayerPlugin{pickupWireMap=CompatPickupWireMap.Build(db,keys)};
    }
    private static string IdText(int first,int[] order){return string.Join(",",order.Select(i=>first+i));}
    private static bool FixedPrefix(byte[] payload,int[] ids,int cap) {
        // Independently reconstruct the longest whole-ID prefix leaving the fixed record's NUL.
        string prefix="";foreach(int id in ids){string next=prefix==""?id.ToString():prefix+","+id;if(next.Length>=cap)break;prefix=next;}
        byte[] fixedBytes=new byte[cap];Encoding.ASCII.GetBytes(prefix,0,prefix.Length,fixedBytes,0);
        for(int i=0;i<=payload.Length-cap;i++)if(payload[i]==fixedBytes[0] && fixedBytes.SequenceEqual(new ArraySegment<byte>(payload,i,cap)))return true;
        return false;
    }
    private static void EquipmentTextPressure() {
        var bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes));
        // 27 distinct entries exceed 48-byte vitals, 36-byte card text and 24 numeric card slots.
        // Last ID is a unique marker beyond *all* fixed prefixes, so DB reads count full text passes only.
        int[] ascending=Enumerable.Range(0,27).ToArray(),descending=ascending.Reverse().ToArray();
        foreach(string kind in new[]{"journal","host"}){
            TextTable(12000);var map=Instance.pickupWireMap;
            var p=Player("stock",1);p.vitals.equipText=IdText(12000,ascending);var j=Journal(p,false);
            var h=Checkpoint("stock");h.players[1]=p;ApplyCardItemsText(h.stats[1],IdText(12000,descending));
            Func<byte[]> encode=kind=="journal"?(Func<byte[]>)(()=>EncodeClientJournal(j)):(()=>EncodeHostCheckpoint(h));
            PickupObjectDatabase.CountedId=12026;PickupObjectDatabase.Reads=0;byte[] data=encode();int reads=PickupObjectDatabase.Reads;
            // Host uses the distinct reversed stats list; ID 26 is inside its fixed card fields, hence use
            // an interior ID beyond *both* 24-entry numeric and text prefixes for an independent stats count below.
            if(kind=="journal")Check(reads==1,"CJ one mapping of entire text for fixed record and tail (reads="+reads+")");
            else {
                string previous=p.vitals.equipText;p.vitals.equipText="2";
                PickupObjectDatabase.CountedId=12000;PickupObjectDatabase.Reads=0;encode();int statsReads=PickupObjectDatabase.Reads;
                Check(statsReads==1,"HCP one mapping of complete stats card (reads="+statsReads+")");
                p.vitals.equipText=previous;
                var s=h.stats[1];ApplyCardItemsText(s,"2");PickupObjectDatabase.CountedId=12026;PickupObjectDatabase.Reads=0;encode();
                Check(PickupObjectDatabase.Reads==1,"HCP one mapping of complete player vitals (reads="+PickupObjectDatabase.Reads+")");
                ApplyCardItemsText(s,IdText(12000,descending));
            }
            PickupObjectDatabase.CountedId=-1;
            int[] wire=ascending.Select(i=>map.ToWirePickupId(12000+i)).ToArray();
            Check(FixedPrefix(data,wire,VitalsEquipBytes) && (kind=="journal" || FixedPrefix(data,wire.Reverse().ToArray(),StatsCardItemsTextBytes)),kind+" exact fixed-width whole-ID prefixes");
            for(int i=0;i<64;i++)encode();var means=new double[3];for(int b=0;b<3;b++){long start=bytes();for(int i=0;i<128;i++)encode();means[b]=(bytes()-start)/128.0;}
            Console.WriteLine("TEXT kind="+kind+" unique=27 body="+data.Length+" warm=64 n=128 B/encode="+string.Join(",",means));
            TextTable(2300);
            if(kind=="journal"){var back=DecodeClientJournal(data);Check(back!=null && back.vitals.equipText==IdText(2300,ascending),"CJ all integers and order on receiver");}
            else {var back=DecodeHostCheckpoint(data);Check(back!=null && back.players[1].vitals.equipText==IdText(2300,ascending) && back.stats[1].cardItemsText==IdText(2300,descending)
                && back.stats[1].cardItems.SequenceEqual(descending.Select(i=>2300+i)),"HCP independent complete vitals and stats order");}
        }
    }
    private static int HotPaths(){
        EquipmentTextPressure();HostWait();Install(true,"");
        bool clean=false;try{clean=DecodeCheckpointPlayer(File.ReadAllBytes("notail-hole.fixture"))==null;}catch(NullReferenceException){Console.WriteLine("obsolete unmarked payload escaped as NullReferenceException");}
        Check(clean,"reject pre-tail writer's unprovable external slot without escaping as null dereference");
        var old=DecodeCheckpointPlayer(File.ReadAllBytes("notail-player.fixture"));Check(old!=null && old.vitals.equipText=="2","valid unmarked pre-tail player still falls back to stock inventory");
        Console.WriteLine("PR09-HOT checks="+checks+" failures="+failures);return failures==0?0:1;
    }
}
}
