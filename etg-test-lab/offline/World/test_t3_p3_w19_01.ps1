#requires -Version 7.0
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$repo = (Join-Path $PSScriptRoot '../../..')
$lang = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Read-Source([string]$path) { [IO.File]::ReadAllText((Join-Path $repo $path)) }
function Tree([string]$s) {
    $t = [CSharpSyntaxTree]::ParseText($s,$lang)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $t
}
function NamedType([string]$path,[string]$name) {
    $match = @((Tree (Read-Source $path)).GetRoot().DescendantNodes() | Where-Object {
        $_.Kind() -in 'ClassDeclaration','StructDeclaration' -and $_.Identifier.ValueText -ceq $name })
    if ($match.Count -ne 1) { throw "Expected one type $name in $path" }
    $match[0]
}
function Members($type,[string[]]$names) {
    foreach ($name in $names) {
        $m = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($m.Count -ne 1) { throw "Expected one member $name on $($type.Identifier.ValueText)" }
        $m[0].ToString()
    }
}
$world = 'src/World/'
$net = 'src/Networking/'
$flow = (Read-Source ($world + 'EtgMultiplayerChestCarrySource.cs')).Replace([string][char]13,'')
$fields = @((Tree $flow).GetRoot().DescendantNodes() | Where-Object { $_.Kind() -eq 'FieldDeclaration' })
$ledgers = @($fields | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'chestCarryLedgers' })
$counter = @($fields | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'chestCarryRequestCounter' })
if ($ledgers.Count -ne 1 -or 'readonly' -notin $ledgers[0].Modifiers.ValueText -or
    $counter.Count -ne 1 -or 'static' -in $ledgers[0].Modifiers.ValueText -or 'static' -in $counter[0].Modifiers.ValueText) {
    throw 'Expected per-plugin chest carry ledger and request counter'
}
$carry = NamedType ($world + 'EtgMultiplayerChestCarry.cs') EtgMultiplayerPlugin
$envType = NamedType ($world + 'EtgMultiplayerEnvironment.cs') EtgMultiplayerPlugin
$scene = NamedType ($world + 'EtgMultiplayerEnvironmentSceneObjects.cs') EtgMultiplayerPlugin
$npc = NamedType ($world + 'EtgMultiplayerNpcPersonalRewards.cs') EtgMultiplayerPlugin
$wire = NamedType ($net + 'EtgMultiplayerProtocol.cs') WireProtocol
# Compile the actual owner binding, private storage, ledger indexer and both request/ack paths.
# Doubles stop at the game, chest-ID, environment publish and transport boundaries.
$projection = @(
    Members $carry @('PendingChestCarry','HostChestCarry','ChestCarryState','chestCarryState','chestCarryScratch',
        'pendingChestCarries','pendingChestCarryOrder','hostChestCarries','hostChestCarryOrder','hostCarryResolvedTokens',
        'hostCarryResolvedOrder','hostCarryResolvePackets','hostCarryResolvePacketOrder','chestCarryResolvedKeys',
        'chestCarryResolvedOrder','chestCarryFloorPlan','ChestCarryReannounceDelay','ChestCarryRecordLimit',
        'ChestCarryRegistryLimit','ChestCarryAnnounceRetryInterval','ChestCarrySlowRetryInterval','chestCarryChestosField','ChestCarryChestos',
        'AnnounceChestCarry','RegisterHostLocalCarry','HandleChestCarry','HandleChestCarryAck','LocalHasDoubleTeleporters',
        'FindDuplicateUnresolvedChestCarry','ResendHostCarryResolve','SendChestCarryAck','ChestCarryKey','ChestCarrryQualityName')
    Members $envType @('EnvironmentChest','EnvironmentState','EnvironmentLedger','EnvironmentDue')
    Members $scene @('ResolveChestIdAlias')
    Members $npc @('NpcPersonalChestData','IsNpcPersonalReward')
)
$constants = Members $wire @('Magic','Revision','CompatibilityRevision')
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;
using HarmonyLib;

namespace UnityEngine
{
    public class Component {}
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public float sqrMagnitude { get { return x*x+y*y; } }
    }
    public struct Vector3
    {
        public float x,y,z;
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
    }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject { public Chest Chest; }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Time { public static float unscaledTime; }
    public static class Object
    {
        public static void Destroy(GameObject go,float delay)
        {
            Chest c=go.Chest;
            if (delay!=0.8f || (c.majorBreakable!=null && !c.majorBreakable.TemporarilyInvulnerable))
                throw new Exception("native destroy arguments");
            c.Retired++; Native.Trace.Add("destroy");
        }
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type t,string name) { return t.GetField(name,BindingFlags.NonPublic|BindingFlags.Instance); }
    }
}
namespace Dungeonator
{
    public class RoomHandler
    {
        public object Nearest;
        public int Lookups;
        public object GetNearestInteractable(Vector2 at,float range,PlayerController p)
        {
            if(range!=1f || p.CurrentRoom!=this || at.x!=p.CenterPosition.x || at.y!=p.CenterPosition.y)
                throw new Exception("nearest chest query");
            Lookups++; return Nearest;
        }
        public void DeregisterInteractable(Chest chest)
        { if(chest.Room!=this) throw new Exception("wrong native room"); Native.Trace.Add("room"); }
    }
}
public static class Native { public static readonly List<string> Trace=new List<string>(); }
public class Sprite { public Vector2 WorldCenter; }
public class MajorBreakable { public bool TemporarilyInvulnerable, IsDestroyed; }
public class FlippableCover {}
public class DraGunRoomPlaceable {}
public class Chest : Component
{
    public RoomHandler Room;
    public int Id, Retired, Quality=2;
    public byte Flags;
    public bool IsOpen;
    public StoreTag Personal;
    public Action BeforeRetirement;
    public Transform transform=new Transform();
    public GameObject gameObject;
    public Sprite sprite=new Sprite();
    public MajorBreakable majorBreakable=new MajorBreakable();
    public Chest(int id,RoomHandler room,float x,float y)
    {
        Id=id; Room=room; gameObject=new GameObject {Chest=this};
        transform.position=new Vector3{x=x,y=y}; sprite.WorldCenter=new Vector2(x,y);
    }
    public RoomHandler GetAbsoluteParentRoom() { return Room; }
    public void DeregisterChestOnMinimap() { Native.Trace.Add("map"); }
}
public class StoreTag { public uint variantRequest; }
public enum CustomSynergyType { DOUBLE_TELEPORTERS }
public class PlayerController
{
    public RoomHandler CurrentRoom;
    public Vector2 CenterPosition=new Vector2(3f,4f);
    public bool Doubles;
    public bool HasActiveBonusSynergy(CustomSynergyType type) { return type==CustomSynergyType.DOUBLE_TELEPORTERS && Doubles; }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance!=null; } }
    public PlayerController PrimaryPlayer;
}
public class CachedChestData
{
    public int Quality; public byte Flags;
    public CachedChestData(Chest c) { Quality=c.Quality; Flags=c.Flags; }
    public CachedChestData(string s) { Deserialize(s); }
    public string Serialize() { return EtgMultiplayer.ChestCarryWire.Serialize(Quality,Flags); }
    public void Deserialize(string s)
    {
        EtgMultiplayer.ChestCarryWire.Record r;
        if(!EtgMultiplayer.ChestCarryWire.TryParseSerialized(s,out r))throw new Exception("fixture cached data");
        Quality=r.quality; Flags=r.flags;
    }
}
public class ChestTeleporterItem
{
    private List<CachedChestData> m_chestos=new List<CachedChestData>();
    public List<CachedChestData> Cache { get { return m_chestos; } set { m_chestos=value; } }
    public GameObject TeleportVFX=new GameObject();
}
public static class StaticReferenceManager { public static List<Chest> AllChests=new List<Chest>(); }
public static class PickupObjectDatabase
{
    public static readonly ChestTeleporterItem Teleporter=new ChestTeleporterItem();
    public static object GetById(int id) { if(id!=573)throw new Exception("native teleporter ID");return Teleporter; }
}
public static class AkSoundEngine
{
    public static void PostEvent(string ev,GameObject go)
    {
        if(ev!="Play_OBJ_chestwarp_use_01")throw new Exception("native sound");
        if(go.Chest.BeforeRetirement!=null)go.Chest.BeforeRetirement();
        Native.Trace.Add("sound");
    }
}
public static class SpawnManager
{
    public static void SpawnVFX(GameObject vfx,Vector2 pos,Quaternion rotation,bool ignorePools)
    { if(vfx==null||!ignorePools)throw new Exception("native VFX"); Native.Trace.Add("vfx"); }
}
namespace EtgMultiplayer
{
    internal static class WireProtocol { __WIRE__ }
    public class ShrineChestResult {}
    public partial class EtgMultiplayerPlugin
    {
        __PRODUCT__
        private sealed class EnvBox
        {
            public readonly Dictionary<int,int> chestIdAliases=new Dictionary<int,int>();
            public readonly EnvironmentLedger environmentStates=new EnvironmentLedger();
        }
        private readonly EnvBox environmentState=new EnvBox();
        private bool IsClient, hosting, HasManualPeer=true;
        private int hostFloorCounter=6, myFloor=6;
        private byte mySlot;
        private const int MaxPeers=3;
        private struct PeerHandle { public int id; }
        private sealed class Peer { public int assignedSlot; public PeerHandle handle; }
        private PeerHandle manualPeer;
        private readonly List<byte[]> sent=new List<byte[]>();
        private readonly List<EnvironmentState> broadcasts=new List<EnvironmentState>();
        private static int EnvironmentId(byte kind, Component c)
        { if(kind!=EnvironmentChest) throw new Exception("wrong identity kind"); return ((Chest)c).Id; }
        private static StoreTag NpcPersonalSource(Component c) { return ((Chest)c).Personal; }
        private void SendWorldPacket(byte[] packet,PeerHandle target) { sent.Add(packet); }
        private void ChestCarryLog(string channel,string message) {}
        private void PublishEnvironmentState(EnvironmentState state, byte status, byte direction=0)
        {
            if(status!=7 || state!=environmentState.environmentStates[state.id])throw new Exception("broadcast stored carried state");
            broadcasts.Add(state); Native.Trace.Add("broadcast");
        }

        private static int checks;
        private static void Check(bool condition,string message)
        { if(!condition) throw new Exception(message); checks++; }
        private static List<ChestCarryWire.Record> OneRecord(int id,int floor,float x,float y)
        { return new List<ChestCarryWire.Record> { new ChestCarryWire.Record {sourceId=id,sourceFloor=floor,x=x,y=y,quality=2} }; }
        private static bool Ack(byte[] b,uint token,byte status,byte reason,int count)
        {
            uint t; byte s,r; List<ChestCarryWire.Record> records;
            return b.Length==14+3*count && b[4]==0x9c && ChestCarryWire.ReadAck(b,out t,out s,out r,out records)
                && t==token && s==status && r==reason && records.Count==count;
        }

        private static void Selection()
        {
            var p=new EtgMultiplayerPlugin {IsClient=true,mySlot=1};
            var room=new RoomHandler(); var other=new RoomHandler();
            var player=new PlayerController(); var item=new ChestTeleporterItem();
            p.SubmitChestCarrySource(item,null); p.SubmitChestCarrySource(item,player);
            player.CurrentRoom=room;
            p.SubmitChestCarrySource(item,player); room.Nearest=new object(); p.SubmitChestCarrySource(item,player);
            var c=new Chest(19,other,1,1); room.Nearest=c; p.SubmitChestCarrySource(item,player);
            Check(room.Lookups==3 && p.sent.Count==0 && c.Retired==0,"wrong room is not submitted");
            c.Room=room; c.IsOpen=true; p.SubmitChestCarrySource(item,player);
            c.IsOpen=false; c.Id=0; p.SubmitChestCarrySource(item,player);
            Check(p.sent.Count==0 && item.Cache.Count==0 && p.chestCarryRequestCounter==0,"open and invalid ID ignored");
            c.Personal=new StoreTag{variantRequest=3}; p.SubmitChestCarrySource(item,player);
            Check(item.Cache.Count==0 && c.Retired==0,"pending personal variant deferred");
            c.Personal.variantRequest=0;
            c.BeforeRetirement=delegate { Check(item.Cache.Count==1 && item.Cache[0] is NpcPersonalChestData,
                "personal cache before native effects"); };
            p.SubmitChestCarrySource(item,player);
            Check(c.Retired==1 && p.sent.Count==0 && p.hostChestCarries.Count==0 && p.pendingChestCarries.Count==0,"personal chest stays local");
        }

        private static void Lookup()
        {
            var p=new EtgMultiplayerPlugin(); var room=new RoomHandler(); var at=new Vector2(10,11);
            const float tol=1f/32f;
            var wrong=new Chest(12,room,10,11);
            var edge=new Chest(11,room,10+tol,11-tol);
            var outside=new Chest(11,room,10+tol+1f/1024f,11);
            var all=new List<Chest>{null,wrong,outside}; StaticReferenceManager.AllChests=all;
            Check(p.FindChestCarrySource(11,at)==null,"outside 1/32 and wrong ID rejected");
            all.Add(edge);
            Check(p.FindChestCarrySource(11,at)==edge,"inclusive per-axis diagonal boundary");
            outside.transform.position=new Vector3{x=10,y=11+tol+1f/1024f}; all.Remove(edge);
            Check(p.FindChestCarrySource(11,at)==null,"outside Y rejected");
            var left=new Chest(11,room,10-tol,11); var right=new Chest(11,room,10+tol,11);
            all.Clear(); all.Add(left); all.Add(left);
            Check(p.FindChestCarrySource(11,at)==left,"same instance not ambiguous");
            all.Add(right); Check(p.FindChestCarrySource(11,at)==null,"distinct equidistant candidates rejected");
            all.Add(edge); Check(p.FindChestCarrySource(11,at)==null,"farther candidate cannot break tie");
            var center=new Chest(11,room,10,11); all.Add(center);
            Check(p.FindChestCarrySource(11,at)==center,"closer candidate resolves tie");
            p.environmentState.environmentStates[11]=new EnvironmentState {bossRewardChestInstance=wrong};
            StaticReferenceManager.AllChests=null;
            Check(p.FindChestCarrySource(11,at)==wrong && p.FindChestCarrySource(44,at)==null,"pinned boss before registry");
            StaticReferenceManager.AllChests=new List<Chest>();
            var a=new EnvironmentState{id=22,kind=EnvironmentChest,lastStatus=7};
            p.environmentState.environmentStates[a.id]=a; p.environmentState.chestIdAliases[21]=21;
            Check(!p.IsChestCarrySourceTerminal(21),"unrelated carried ID is not terminal");
            p.environmentState.chestIdAliases[21]=22;
            Check(p.IsChestCarrySourceTerminal(21) && p.IsChestCarrySourceTerminal(22),"terminal original and alias");
            a.kind=1; Check(!p.IsChestCarrySourceTerminal(21),"carried marker requires chest kind");
            a.kind=EnvironmentChest;a.lastStatus=3;var pend=new PendingChestCarry{sourceId=22};
            p.pendingChestCarries[8]=pend;
            Check(!p.IsChestCarrySourceTerminal(21),"pending is not acceptance");
            pend.sourceAccepted=true; Check(p.IsChestCarrySourceTerminal(21),"accepted pending alias terminal");
        }

        private static void Exchange()
        {
            var c=new EtgMultiplayerPlugin{IsClient=true,mySlot=1};
            var h=new EtgMultiplayerPlugin{hosting=true};
            var room=new RoomHandler(); var player=new PlayerController{CurrentRoom=room,Doubles=true};
            var item=new ChestTeleporterItem(); var local=new Chest(41,room,10.125f,9);
            room.Nearest=local;
            c.SubmitChestCarrySource(item,player);
            Check(c.sent.Count==1 && c.pendingChestCarries.Count==1 && local.Retired==0 && item.Cache.Count==0,"submit waits for authority");
            byte[] request=c.sent[0]; byte slot; uint token; List<ChestCarryWire.Record> records;
            Check(request.Length==31 && request[4]==0x9b && request[7]==255 && ChestCarryWire.ReadCarry(request,out slot,out token,out records)
                && token==1 && slot==1 && records[0].sourceId==41 && records[0].sourceFloor==6 && records[0].x==10.125f,"31-byte source request");
            Check((request[14]&1)==1,"client double teleporters bit");
            c.SubmitChestCarrySource(item,player);
            Check(c.sent.Count==1 && c.chestCarryRequestCounter==1,"duplicate unaccepted submission suppressed");

            var peer=new Peer{assignedSlot=1}; var remote=new Chest(41,new RoomHandler(),10.125f,9){Quality=5,Flags=2};
            StaticReferenceManager.AllChests=new List<Chest>{remote};
            h.HandleChestCarry(ChestCarryWire.BuildCarry(1,1,OneRecord(42,6,10.125f,9)),peer);
            h.HandleChestCarry(ChestCarryWire.BuildCarry(1,1,OneRecord(41,6,10.20f,9)),peer);
            h.HandleChestCarry(ChestCarryWire.BuildCarry(1,1,OneRecord(41,5,10.125f,9)),peer);
            Check(h.sent.Count==3 && Ack(h.sent[0],1,3,6,0) && Ack(h.sent[1],1,3,6,0) && Ack(h.sent[2],1,3,6,0)
                && h.chestCarryLedgers[1].IsNew(1) && remote.Retired==0,"host rejects ID, same-cell position and floor without admission");
            h.sent.Clear();
            var birth=new ShrineChestResult();
            var prior=new EnvironmentState{id=41,kind=EnvironmentChest,revision=uint.MaxValue,bossRewardChest=birth,
                bossRewardChestSpawned=true,bossRewardChestInstance=remote};
            h.environmentState.environmentStates[41]=prior; h.environmentState.environmentStates.Take();
            long key=ChestCarryKey(1,1);
            remote.BeforeRetirement=delegate {
                EnvironmentState now;
                Check(h.environmentState.environmentStates.TryGetValue(41,out now) && now!=prior && now.ledger==h.environmentState.environmentStates
                    && prior.ledger==null && now.lastStatus==7 && now.chestCarryToken==1 && h.broadcasts.Count==0
                    && h.hostChestCarries.ContainsKey(key) && h.chestCarryLedgers[1].Contains(1),"admission and state before native retirement");
            };
            Native.Trace.Clear(); h.HandleChestCarry(request,peer);
            Check(string.Join(",",Native.Trace.ToArray())=="sound,vfx,room,map,destroy,broadcast","ordered native retirement then broadcast");
            Check(h.sent.Count==1 && Ack(h.sent[0],1,1,0,1) && h.hostChestCarries[key].doubleTeleporters,"registered ack and remote synergy");
            var state=h.broadcasts[0];
            Check(state.kind==EnvironmentChest && state.revision==1 && state.chestCarrySlot==1 && state.position.x==10.125f
                && state.bossRewardChest==birth && state.bossRewardChestSpawned && state.bossRewardChestInstance==remote
                && h.environmentState.environmentStates.Take()==state,"revision wrap and boss provenance survive");
            h.HandleChestCarry(request,peer);
            Check(Ack(h.sent[1],1,2,0,1) && remote.Retired==1 && h.hostChestCarries.Count==1 && h.broadcasts.Count==2
                && h.chestCarryLedgers[1].Count==1,"duplicate request rebroadcasts without second retirement");

            var localState=new EnvironmentState{id=41,kind=EnvironmentChest,lastStatus=7,chestCarrySlot=1,chestCarryToken=1};
            c.environmentState.environmentStates[41]=localState;
            Check(!c.TryReplayChestCarrySource(41,state.position) && !localState.chestCarryApplied && item.Cache.Count==0 && local.Retired==0,
                "owner state before ack must wait");
            var pending=c.pendingChestCarries[1];
            local.BeforeRetirement=delegate { Check(pending.sourceAccepted && pending.authorityReceived && item.Cache.Count==1
                && item.Cache[0]==pending.chests[0] && item.Cache[0].Quality==5 && item.Cache[0].Flags==2,"accept and cache before retirement"); };
            c.HandleChestCarryAck(h.sent[0]); c.HandleChestCarryAck(h.sent[1]);
            Check(c.TryReplayChestCarrySource(41,state.position) && c.TryReplayChestCarrySource(41,state.position)
                && localState.chestCarryApplied && item.Cache.Count==1 && local.Retired==1,"duplicate ack and replay are idempotent");

            var c2=new EtgMultiplayerPlugin{IsClient=true,mySlot=2}; player.Doubles=false;
            var chest2=new Chest(52,room,3,4); room.Nearest=chest2;
            c2.SubmitChestCarrySource(new ChestTeleporterItem(),player);
            Check(c2.chestCarryRequestCounter==1 && c.chestCarryRequestCounter==1 && c2.sent[0][14]==0,"independent counter and no synergy");
            var atHost=new Chest(52,new RoomHandler(),3,4); StaticReferenceManager.AllChests.Add(atHost);
            h.HandleChestCarry(c2.sent[0],new Peer{assignedSlot=2});
            Check(Ack(h.sent[2],1,1,0,1) && h.hostChestCarries.ContainsKey(ChestCarryKey(2,1)) && atHost.Retired==1
                && h.chestCarryLedgers.Count==2 && h.chestCarryLedgers[1]!=h.chestCarryLedgers[2] && h.chestCarryLedgers[2].Contains(1),
                "same token independently admitted on second seat");

            var standalone=new EtgMultiplayerPlugin{IsClient=true,mySlot=3,chestCarryRequestCounter=uint.MaxValue};
            standalone.SubmitChestCarrySource(new ChestTeleporterItem(),player);
            Check(standalone.pendingChestCarries.ContainsKey(1) && standalone.chestCarryRequestCounter==1,"request wrap skips zero");

            var hostItem=new ChestTeleporterItem(); var home=new Chest(61,room,6,7); room.Nearest=home; player.Doubles=true;
            home.BeforeRetirement=delegate { Check(hostItem.Cache.Count==1,"host-local cache before retirement"); };
            h.SubmitChestCarrySource(hostItem,player); var hostEntry=h.hostChestCarries[ChestCarryKey(0,0x80000001u)];
            Check(hostEntry.doubleTeleporters && hostEntry.records[0].DoubleTeleporters && hostEntry.localData[0]==hostItem.Cache[0]
                && home.Retired==1 && h.broadcasts[h.broadcasts.Count-1].chestCarrySlot==0,"host-local native route and synergy");
            int n=h.broadcasts.Count;
            var repeats=OneRecord(0,6,0,0); repeats.Add(OneRecord(41,5,0,0)[0]);
            repeats.Add(OneRecord(700,6,0,0)[0]); repeats.Add(OneRecord(41,6,0,0)[0]);
            h.RepeatChestCarrySources(repeats);
            Check(h.broadcasts.Count==n+1 && h.broadcasts[n]==state && remote.Retired==1,"repeat uses current-floor carried states only");
        }

        private static void ReplayAndClear()
        {
            var p=new EtgMultiplayerPlugin{IsClient=true,mySlot=2,chestCarryRequestCounter=50};
            var room=new RoomHandler(); var at=new Vector2(1,2);
            var obs=new Chest(90,room,1,2); var item=new ChestTeleporterItem();
            StaticReferenceManager.AllChests=new List<Chest>{obs};
            var pending=new PendingChestCarry{token=7,sourceId=90,source=obs,item=item,authorityReceived=true,resolveGiveUpLogged=true};
            pending.chests.Add(new CachedChestData(obs)); pending.records.Add(OneRecord(90,6,1,2)[0]); pending.resolved.Add(false);
            p.pendingChestCarries[7]=pending; p.pendingChestCarryOrder.Add(7);
            var state=new EnvironmentState{id=90,kind=EnvironmentChest,lastStatus=7,chestCarrySlot=1,chestCarryToken=7};
            p.environmentState.environmentStates[90]=state;
            Check(p.TryReplayChestCarrySource(90,at) && obs.Retired==1 && !pending.sourceAccepted && item.Cache.Count==0,
                "foreign seat uses native replica, not pending cache");
            Check(p.TryReplayChestCarrySource(90,at) && obs.Retired==1,"already-applied remote state");
            state=new EnvironmentState{id=91,kind=EnvironmentChest,lastStatus=7,chestCarrySlot=2,chestCarryToken=7};
            p.environmentState.environmentStates[91]=state;
            Check(!p.TryReplayChestCarrySource(91,at) && !pending.sourceAccepted,"token with different source is not accepted");
            state.bossRewardChest=new ShrineChestResult();
            Check(p.TryReplayChestCarrySource(91,at) && state.chestCarryApplied,"missing source with authoritative boss birth applies");
            item.Cache=null; p.AcceptChestCarrySource(pending);
            Check(!pending.sourceAccepted && obs.Retired==1,"missing native cache does not consume");
            item.Cache=new List<CachedChestData>(); pending.source=null; p.AcceptChestCarrySource(pending);
            Check(pending.sourceAccepted && item.Cache.Count==1 && obs.Retired==1,"accepted absent native source is cached");
            pending.source=obs; var original=ChestCarryWire.BuildCarry(7,2,pending.records); pending.packet=original;
            var unaccepted=new PendingChestCarry{token=8,sourceId=92,source=obs,resolveGiveUpLogged=true};
            unaccepted.records.Add(OneRecord(92,6,3,4)[0]); byte[] still=ChestCarryWire.BuildCarry(8,2,unaccepted.records);
            unaccepted.packet=still; p.pendingChestCarries[8]=unaccepted; p.pendingChestCarryOrder.Add(8);
            p.pendingChestCarryOrder.Add(999);
            p.chestCarryLedgers[1]=new TransactionLedger(); p.chestCarryLedgers[2]=new TransactionLedger();
            p.chestCarryResolvedKeys.Add(8); p.chestCarryResolvedOrder.Add(8);
            var carry=new HostChestCarry(); p.hostChestCarries[8]=carry; p.hostChestCarryOrder.Add(8);
            p.hostCarryResolvedTokens.Add(7); p.hostCarryResolvedOrder.Add(7);
            p.hostCarryResolvePackets[7]=original; p.hostCarryResolvePacketOrder.Add(7);
            p.chestCarryFloorPlan.RecordHostFloor(6); p.chestCarryFloorPlan.ScheduleFloorPlan(9f);
            Time.unscaledTime=10.25f; p.ClearChestCarrySources();
            Check(p.chestCarryLedgers.Count==0 && p.chestCarryResolvedKeys.Count==0 && p.chestCarryResolvedOrder.Count==0,
                "source clear empties only source history");
            byte slot; uint token; List<ChestCarryWire.Record> records;
            Check(pending.sourceId==0 && pending.packet!=original && pending.packet.Length==31
                && ChestCarryWire.ReadCarry(pending.packet,out slot,out token,out records) && slot==2 && token==7
                && records[0].sourceId==0 && records[0].sourceFloor==0 && records[0].x==0 && records[0].y==0
                && records[0].quality==2 && pending.sourceAccepted && pending.chests.Count==1 && !pending.resolved[0],"accepted record detached and rebuilt");
            Check(unaccepted.packet==still && unaccepted.sourceId==92 && unaccepted.records[0].sourceFloor==6,
                "unaccepted request retains source and packet");
            Check(pending.source==null && unaccepted.source==null && pending.firstSentAt==10.25f && unaccepted.firstSentAt==10.25f
                && pending.nextRetryAt==10.75f && unaccepted.nextRetryAt==10.75f && !pending.resolveGiveUpLogged && !unaccepted.resolveGiveUpLogged
                && p.pendingChestCarries.Count==2 && p.pendingChestCarryOrder.Count==3 && p.chestCarryRequestCounter==50,"pending order and retry clocks preserved");
            Check(p.hostChestCarries[8]==carry && p.hostChestCarryOrder.Count==1 && p.hostCarryResolvedTokens.Contains(7)
                && p.hostCarryResolvedOrder.Count==1 && p.hostCarryResolvePackets[7]==original && p.hostCarryResolvePacketOrder.Count==1
                && p.chestCarryFloorPlan.IsHostFloor(6) && !p.chestCarryFloorPlan.IsIdle,"source clear retains host plan and replay history");
            p.chestCarryLedgers[3]=new TransactionLedger(); p.chestCarryResolvedKeys.Add(4); p.chestCarryResolvedOrder.Add(4);
            byte[] after=pending.packet; Time.unscaledTime=30; p.ClearHostChestCarries(); p.ClearHostChestCarries();
            Check(p.hostChestCarries.Count==0 && p.hostChestCarryOrder.Count==0 && p.hostCarryResolvedTokens.Count==0
                && p.hostCarryResolvedOrder.Count==0 && p.hostCarryResolvePackets.Count==0 && p.hostCarryResolvePacketOrder.Count==0
                && p.chestCarryFloorPlan.IsIdle && !p.chestCarryFloorPlan.IsHostFloor(6),"host clear empties six collections and plan");
            Check(p.chestCarryLedgers.ContainsKey(3) && p.chestCarryResolvedKeys.Contains(4) && p.chestCarryResolvedOrder.Count==1
                && p.pendingChestCarries[7]==pending && p.pendingChestCarries[8]==unaccepted && pending.packet==after
                && pending.nextRetryAt==10.75f && p.chestCarryRequestCounter==50,"host clear retains source and pending state");
        }

        public static int RunW1901()
        {
            var find=typeof(EtgMultiplayerPlugin).GetMethod("FindChestCarrySource",BindingFlags.NonPublic|BindingFlags.Instance,
                null,new Type[]{typeof(int),typeof(Vector2)},null);
            Check(find!=null && find.IsPrivate && !find.IsStatic && find.ReturnType==typeof(Chest),"Mastery reflection target preserved");
            Check(EnvironmentChestCarried==7 && WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==412,"environment and protocol constants");
            Selection(); Lookup(); Exchange(); ReplayAndClear(); return checks;
        }
    }
}
'@
$fixture = $fixture.Replace('__PRODUCT__',($projection -join [Environment]::NewLine)).Replace('__WIRE__',($constants -join [Environment]::NewLine))
$trees = [SyntaxTree[]]@(
    (Tree $fixture)
    (Tree (Read-Source ($net + 'EtgMultiplayerChestCarryWire.cs')))
    (Tree (Read-Source ($net + 'EtgMultiplayerPacketSlice.cs')))
    (Tree (Read-Source ($world + 'EtgMultiplayerChestCarryFloorPlanCore.cs')))
    (Tree (Read-Source 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerTransactionLedger.cs'))
)
$refs = [MetadataReference[]]@([IO.Directory]::GetFiles("$PSHOME/ref",'*.dll') | ForEach-Object { [MetadataReference]::CreateFromFile($_) })
$opts = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([OptimizationLevel]::Release)
$base = [CSharpCompilation]::Create('W1901',$trees,$refs,$opts)
function Run([string]$name,[string]$subject,[string]$expected) {
    $ms = [IO.MemoryStream]::new()
    try {
        $result = $base.WithAssemblyName("ChestCarry_$name").AddSyntaxTrees((Tree $subject)).Emit($ms)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $type = [Reflection.Assembly]::Load($ms.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
        try { $count = $type::RunW1901() }
        catch {
            if (!$expected -or $_.Exception.GetBaseException().Message -cne $expected) { throw }
            "CONTROL $name : $expected"; return
        }
        if ($expected) { throw "Undetected negative control: $name" }
        "W19-01 PASS $count/$count C#5 in-memory checks; wire 255, compat 412, substatus 7; one-record request/ack 31/17 B"
    } finally { $ms.Dispose() }
}
Run current $flow ''
# Each mutation must compile and fail the named behavioral check. No product or legacy fixture is rewritten.
$mutations = @(
    ,@('tolerance','1f / 32f','1f / 16f','outside 1/32 and wrong ID rejected')
    ,@('pending','if (pending.sourceId == sourceId && !pending.sourceAccepted) return;','if (pending.sourceId == sourceId && pending.sourceAccepted) return;','duplicate unaccepted submission suppressed')
    ,@('synergy','bool doubleTeleporters = LocalHasDoubleTeleporters(player);','bool doubleTeleporters = false;','client double teleporters bit')
    ,@('tie','!ReferenceEquals(candidate, closest)','true','same instance not ambiguous')
    ,@('state_order',"environmentState.environmentStates[state.id] = state;__NL__            RetireChestCarrySource(source, item);","RetireChestCarrySource(source, item);__NL__            environmentState.environmentStates[state.id] = state;",'admission and state before native retirement')
    ,@('accept_order',"pending.sourceAccepted = true;__NL__            cached.Add(pending.chests[0]);__NL__            if (pending.source != null)__NL__                RetireChestCarrySource(pending.source, pending.item);",
        "cached.Add(pending.chests[0]);__NL__            if (pending.source != null)__NL__                RetireChestCarrySource(pending.source, pending.item);__NL__            pending.sourceAccepted = true;",'accept and cache before retirement')
    ,@('seat','state.chestCarrySlot == mySlot && ','','foreign seat uses native replica, not pending cache')
    ,@('floor',' || record.sourceFloor != hostFloorCounter','','repeat uses current-floor carried states only')
    ,@('ledgers','chestCarryLedgers.Clear();',';','source clear empties only source history')
    ,@('detach','if (pending.sourceId != 0 && pending.sourceAccepted)','if (pending.sourceId != 0 && !pending.sourceAccepted)','accepted record detached and rebuilt')
    ,@('host_packets','hostCarryResolvePackets.Clear();',';','host clear empties six collections and plan')
)
foreach ($m in $mutations) {
    $from = $m[1].Replace('__NL__',[string][char]10); $to = $m[2].Replace('__NL__',[string][char]10)
    if ([regex]::Matches($flow,[regex]::Escape($from)).Count -ne 1) { throw "Missing or repeated mutation anchor: $($m[0])" }
    Run $m[0] ($flow.Replace($from,$to)) $m[3]
}
"W19-01 PASS $($mutations.Count)/$($mutations.Count) negative controls; no legacy entry, plugin build, game or transport run"
