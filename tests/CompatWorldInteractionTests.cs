using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

// Native objects, active installation, storage writes and transport are the boundaries.
// All builders, item codecs, receive decisions, transaction journals and wallet arithmetic
// between those boundaries run from SourceRoot; the fixture never maps a packet field.
namespace UnityEngine {
    public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public static Vector2 zero {get{return new Vector2();}} public float sqrMagnitude {get{return x*x+y*y;}} }
    public struct Vector3 {public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} public static Vector3 zero{get{return new Vector3();}} public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);} }
    public struct Quaternion {public static Quaternion identity{get{return new Quaternion();}}}
    public partial class GameObject {public PickupObject item; public T GetComponent<T>() where T:class{
#if PR08_ADMISSION
        if(native is T)return native as T;
#endif
        return item as T;
    } public T GetOrAddComponent<T>() where T:new(){return new T();}}
    public static class Object {public static void Destroy(GameObject obj){}}
    public static class Time { public static float unscaledTime = 1; }
    public static partial class Mathf { public static int Clamp(int n,int lo,int hi){return Math.Min(hi,Math.Max(n,lo));} }
}
public partial class Transform { public Vector3 position; }
public partial class PickupObject { public int PickupObjectId; public GameObject gameObject; public Transform transform = new Transform(); public PickupObject(){gameObject=new GameObject{item=this};} public int GetInstanceID(){return GetHashCode();} }
public static class SpawnManager { public static GameObject SpawnDebris(GameObject prefab, Vector3 p, Quaternion rotation){var src=(CurrencyPickup)prefab.item;var c=new CurrencyPickup{PickupObjectId=src.PickupObjectId, currencyValue=src.currencyValue, IsMetaCurrency=src.IsMetaCurrency};c.transform.position=p;return c.gameObject;} }
public class EphemeralObject {public enum EphemeralPriority {Critical}}
public class DebrisObject {public bool shouldUseSRBMotion,canRotate;public float angularVelocity;public EphemeralObject.EphemeralPriority Priority;public void Trigger(Vector3 velocity,float height){}}
public partial class Gun : PickupObject {} public class PassiveItem : PickupObject {} public partial class PlayerItem : PickupObject {}
public class MetronomeItem : PassiveItem {
    public virtual void MidGameDeserialize(List<object> data) { }
#if !PR08_ADMISSION
    public virtual void MidGameSerialize(List<object> data) { }
#endif
}
#if !PR08_ADMISSION
public class HealthPickup : PickupObject {} public class AmmoPickup : PickupObject {} public class KeyBulletPickup : PickupObject {}
public class SilencerItem : PickupObject {} public class NPCCellKeyItem : PickupObject {}
#endif
public class CurrencyPickup : PickupObject { public int currencyValue; public bool IsMetaCurrency, PreventPickup; }
public static class PickupObjectDatabase { public static List<PickupObject> items; public static PickupObject GetById(int id){return id >= 0 && id < items.Count ? items[id] : null;} }
public struct IntVector2 { public int x,y; public IntVector2(int x,int y){this.x=x;this.y=y;} }
public class Chest {
    public string name="D", MimicGuid="11111111111111111111111111111111"; public IntVector2 mimicOffset;
    public Transform transform = new Transform(); public NpcPersonalRewardSource source = new NpcPersonalRewardSource();
    public bool locked; public Breakable majorBreakable=new Breakable(); public bool fuseKilled; public void ForceKillFuse(){fuseKilled=true;} public int GetInstanceID(){return 1400;}
}
public class NpcPersonalRewardSource {public uint variantRequest;}
public class Breakable {public bool TemporarilyInvulnerable;}
public class RewardManager { public Chest D_Chest=new Chest(), C_Chest=new Chest{name="C"}, B_Chest=new Chest{name="B"}, A_Chest=new Chest{name="A"}, S_Chest=new Chest{name="S"}, Synergy_Chest=new Chest{name="Synergy"}; }
public class Wallet {public int Currency=20;} public partial class PlayerController {public Wallet carriedConsumables=new Wallet();}
public class GameManager { public static GameManager Instance; public bool IsFoyer,IsLoadingLevel; public RewardManager RewardManager=new RewardManager(); public PlayerController PrimaryPlayer=new PlayerController(); }

namespace EtgMultiplayer {
internal static class WireSessionKey {public static string ShortId(Guid id){return id.ToString();}}
public partial class EtgMultiplayerPlugin {
    private const uint Magic=WireProtocol.Magic; private const byte ProtocolRevision=WireProtocol.Revision;
    private static readonly Guid Host=Guid.NewGuid(), Client=Guid.NewGuid(), Branch=Guid.NewGuid(), Op=Guid.NewGuid(), Payment=Guid.NewGuid(), Service=Guid.NewGuid();
    private static EtgMultiplayerPlugin Instance;
    private bool hosting, sessionStarted=true; private bool IsClient {get{return !hosting;}}
    private bool TransportReady=true, HasManualPeer=true;
    private const int Handle=2; private readonly int manualPeer=Handle; private byte mySlot; private int myFloor=1,hostFloorCounter=1; private uint sessionEpoch=9,currentEnvelopeBinding=43;
    private Guid participantId; private static Guid CurrentBranchId(){return Branch;} private static Guid ParticipantForSlot(int slot){return slot==0?Host:Client;}
    private struct PeerHandle : IEquatable<PeerHandle> { public int id; public static implicit operator PeerHandle(int id){return new PeerHandle{id=id};} public bool Equals(PeerHandle other){return id==other.id;} public override int GetHashCode(){return id;} }
    private class Peer {public int assignedSlot=2; public Guid participantId=Client,incarnationId=Guid.NewGuid(); public uint originBinding=43,connectionGeneration=1; public bool recoveryRequired; public int handle=Handle,environmentInFlight; public EnvironmentTransactionLedger environmentLedger=new EnvironmentTransactionLedger();}
    private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>{{Handle,new Peer()}};
    private class Readiness {public bool GameplayAllowed=true; public int Current; public void CancelInstall(string why){GameplayAllowed=false;}}
    private readonly Readiness recoveryReadiness=new Readiness(); private int incomeInstalledNamespace;
    private static bool IsFinite(float v){return !float.IsNaN(v)&&!float.IsInfinity(v);}
    private static class EnvelopeCodec {public static Guid ReadGuid(byte[] p,int at){return new Guid(p.Skip(at).Take(16).ToArray());}}
    private static void LogBoth(string s){} private static void ReportNpcInteractionError(Exception e){Console.WriteLine("  trade: "+e.Message);}

    private List<byte[]> packets=new List<byte[]>(); private void SendWorldPacket(byte[] p,PeerHandle dest){packets.Add(p);} private void BroadcastWorldPacket(byte[] p){packets.Add(p);} private void SendRunPacket(byte[] p,PeerHandle dest){packets.Add(p);}
    private int nextPickupNetId=1400, commits, saves; private bool EnsureNpcHostTransactions(){return true;} private bool CommitNpcHostTransactions(List<NpcTrade> next){npcTrades=next;commits++;return true;}
#if !PR08_ADMISSION
    private bool PersistLocalNpcTrades(){saves++;return true;} private object ResolveNpcService(NpcTrade request){return request.service==Service?(object)Service:null;}
    private bool ValidateNpcReservationNative(NpcTrade request,NpcTradePayment ticket,int slot){throw new NotSupportedException();} private bool NpcRemoteInReach(int slot,Vector2 p,float limit,out Peer remote){throw new NotSupportedException();}
    private class NpcTradeAction {public Guid operation,payment;public bool nativeDebitEntered,nativeStarted,rejected;}
    private Dictionary<int,NpcTradeAction> npcTradeActions=new Dictionary<int,NpcTradeAction>();
    private void SetNpcTradeAdmission(NpcTradeAction a,NpcTrade tr){throw new NotSupportedException();}
#endif
    private void CancelNpcTradeAction(NpcTradeAction a){throw new NotSupportedException();}
    private class PendingEnvironmentRequest {public NpcPersonalVariant personalVariant;public byte[] packet;public int slot,floor;public uint txn,epoch,connectionGeneration;public float receivedAt;public PeerHandle source;}
    private readonly List<byte[]> pendingEnvironmentSends=new List<byte[]>(); private static readonly FieldInfo NpcPersonalUnopenable=typeof(Chest).GetField("locked");
    private static NpcPersonalRewardSource NpcPersonalSource(Chest chest){return chest.source;} private void DispatchEnvironmentRequest(byte[] p,int id,uint txn){packets.Add(p);}
    private void SendEnvironmentAck(PeerHandle to,byte status,uint txn,int source,float applied){}
    private bool spawningSharedPickup,pendingStartSeen; private float followLoadTimer=-1; private object clientLoadingFloor;
    private static string groundLootTracePath; private static int groundLootTraceLines; private static void SweepTrace(string s){} private bool IsLoadingLevelForCoins(){return false;}
    private Dictionary<int,object> netPickupsByObject=new Dictionary<int,object>(),pendingLocalDrops=new Dictionary<int,object>(),clientClaims=new Dictionary<int,object>();
    private bool TryAdvanceHostCoinCut(){return false;} private void RequestIncomePersist(){} private void RequestIncomeBaseline(string why){} private void QueueCoinBaseline(Peer p){}
    private void SendIncomeAck(ulong seq,byte state){} private byte WalletAckState(){return 0;} private void HoldCoinGrant(){} private void BeginRecoveryBarrier(string why,ushort floor){} private bool IncomeApplicationReady(bool installing){return true;}
    private void RetireCoinView(WorldCoin c){throw new NotSupportedException();} private void FollowCoinWirePose(WorldCoin c,Vector2 pos){c.position=pos;}

    // The same two external keys occupy each other's slots. Raw-ID leakage therefore can
    // resolve to a *valid but different* item, not just a null lookup. 68=CurrencyPickup and
    // 7/8=Gun in docs/current/gun-sync-discovery-20261017/resource-verification.json.
    private readonly GameManager game = new GameManager();
    private List<PickupObject> items;
    private int gun, merge, coin;

    private static EtgMultiplayerPlugin End(bool host, bool wrongGun = false, bool extra = false, PickupObject zeroSlot = null)
    {
        var e = new EtgMultiplayerPlugin { hosting=host, mySlot=(byte)(host ? 0 : 2),
            participantId=host ? Host : Client, incomeBranchAuthority=Branch };
        e.items = new List<PickupObject>(new PickupObject[2505]);
        var catalog = new CompatPickupCatalog();
        e.gun = host ? 2400 : 1400;
        e.merge = host ? 2401 : 1401;
        e.coin = host ? 1400 : 2400;
        if (zeroSlot != null) e.Put(0, zeroSlot);
        e.Put(7, new Gun()); e.Put(8, new Gun());
        e.Put(68, new CurrencyPickup { currencyValue=1 });
        e.Put(70, new CurrencyPickup { currencyValue=5 });
        e.Put(74, new CurrencyPickup { currencyValue=50 });
        e.Put(297, new CurrencyPickup { currencyValue=1, IsMetaCurrency=true });
        e.Put(2499, new CurrencyPickup { currencyValue=3 }); // Unnamed on both installations.
        e.Put(e.gun, wrongGun ? (PickupObject)new PassiveItem() : new Gun());
        e.Put(e.merge, new Gun());
        e.Put(e.coin, new CurrencyPickup { currencyValue=host ? 19 : 77 });
        catalog.Register("mock:gun", e.gun); catalog.Register("mock:merge", e.merge); catalog.Register("mock:coin", e.coin);
        if (extra) { e.Put(2500, new Gun()); catalog.Register("mock:z_extra", 2500); }
        e.pickupWireMap = CompatPickupWireMap.Build(e.items, catalog);
        e.incomeLedger.Reset(Branch);
        e.Use();
        return e;
    }
    private void Put(int id, PickupObject item) { item.PickupObjectId=id; items[id]=item; }
    private void Use() { Instance=this; PickupObjectDatabase.items=items; GameManager.Instance=game; }

    private byte[] Equipment(int id, int merged, int ammo)
    {
        var eq = new RecoveryEquipment { state=new PickupState { kind=1, pickupId=id, ammo=ammo, clip=7 } };
        eq.state.mergedGunIds.Add(merged); eq.mergedGuns.Add(merged);
        return EncodeNpcTradeEquipment(eq);
    }
    private bool Matches(byte[] data, int id, int merged, int ammo)
    {
        if (data == null) return false;
        var e = DecodeNpcTradeEquipment(data);
        return e.state.pickupId == id && e.state.ammo == ammo && e.state.clip == 7
            && e.state.mergedGunIds.SequenceEqual(new[]{merged}) && e.mergedGuns.SequenceEqual(new[]{merged});
    }
    private NpcTrade Paid(bool stock)
    {
        var t = new NpcTrade { id=Op, host=Host, branch=Branch, participant=Client, service=Service,
            epoch=sessionEpoch, floor=1, kind=3 };
        t.payments.Add(new NpcTradePayment { id=Payment, authorized=true, stage=NpcTradePaymentStage.Paid,
            local=NpcTradeLocalPayment.Paid, inventoryIndex=7, equipment=Equipment(stock ? 7 : gun, stock ? 8 : merge, 1400) });
        return t;
    }
    private void SendTrade(NpcTrade t, bool reply)
    {
        if (reply) QueueNpcTradeMessage(t, NpcTradeCommand.Result, Payment, Handle, MsgNpcTradeReply);
        else QueueNpcTradeRequest(t, NpcTradeCommand.Result, Payment);
        TickNpcTradeNetwork();
    }
    private static void Trade(bool stock, bool reply)
    {
        var c = End(false); var h = End(true);
        c.Use(); var ct = c.Paid(stock); c.npcTrades.Add(ct);
        h.Use(); var ht = h.Paid(stock); h.npcTrades.Add(ht);
        int cg=stock ? 8 : c.merge, hg=stock ? 8 : h.merge, cm=stock ? 7 : c.gun, hm=stock ? 7 : h.gun;
        if (!reply)
        {
            c.Use(); ct.proposedResult = c.Equipment(cg, cm, 2400); c.SendTrade(ct, false);
            h.Use(); foreach (var p in c.packets) h.HandleNpcTradeRequest(p, Handle);
            var accepted = h.npcTrades.Single();
            Check(h.commits == 1 && accepted.pickupId == 1400 && h.nextPickupNetId == 1401 && accepted.id == Op
                && accepted.Payment(Payment).inventoryIndex == 7 && h.Matches(accepted.result, hg, hm, 2400)
                && h.Matches(accepted.Payment(Payment).equipment, stock ? 7 : h.gun, stock ? 8 : h.merge, 1400),
                "host commits receiver-local reward and escrow, unconverted scene ID/nonce/slot");
        }
        else
        {
            ht.proposedResult = h.Equipment(hg, hm, 2400);
            NpcTradeCodec.CommitResult(ht, 1400, ht.proposedResult, 0, 0); h.SendTrade(ht, true);
            c.Use(); foreach (var p in h.packets) c.HandleNpcTradeReply(p);
            var accepted = c.npcTrades.Single();
            Check(c.saves == 1 && accepted.pickupId == 1400 && accepted.id == Op && c.Matches(accepted.result, cg, cm, 2400)
                && c.Matches(accepted.proposedResult, cg, cm, 2400)
                && c.Matches(accepted.Payment(Payment).equipment, stock ? 7 : c.gun, stock ? 8 : c.merge, 1400),
                "client installs committed reward and native proposal, not converted scene ID");
        }
    }
    private static void RefuseTrade(string fault)
    {
        var c = End(false, false, fault == "unknown");
        var h = End(true, fault == "kind" || fault == "merged kind");
        h.npcTrades.Add(h.Paid(true));
        c.Use();
        var t = c.Paid(true);
        t.proposedResult = c.Equipment(fault == "unknown" ? 2500 : fault == "kind" ? c.gun : 8,
            fault == "merged kind" ? c.gun : 7, 41);
        c.SendTrade(t, false);
        h.Use();
        if (fault == "source") h.currentEnvelopeBinding++;
        Check(c.packets.Count > 0, "real request sent");
        foreach (var p in c.packets) h.HandleNpcTradeRequest(p, Handle);
        Check(h.commits == 0 && h.npcTrades.Single().result == null && h.nextPickupNetId == 1400,
            "bad reward/source cannot assign a scene ID or commit");
    }
    private static void Variant(string mode)
    {
        var c = End(false, false, mode == "unknown"); var h = End(true);
        c.Use(); c.environmentRequestCounter = 2399; var chest = new Chest();
        int id = mode == "unknown" ? 2500 : mode == "unnamed" ? 2499 : mode == "stock" ? 7 : c.gun;
        bool sent = c.RequestNpcPersonalVariant(chest, new List<PickupObject>{c.items[68], c.items[id]}, false);
        if (mode == "unnamed")
        {
            Check(!sent && c.environmentRequestCounter == 2399 && chest.source.variantRequest == 0 && c.packets.Count == 0
                && !chest.locked && !chest.majorBreakable.TemporarilyInvulnerable && !chest.fuseKilled,
                "unregistered trailing content cannot allocate a request or lock/defuse the chest");
            return;
        }
        Check(sent && c.packets.Count == 1 && chest.locked, "chest held for the real request");
        var packet = c.packets.Single(); h.Use(); var peer = h.peers[Handle];
        if (mode == "source") peer.assignedSlot = 1;
        Check(ValidNpcPersonalVariantPacket(packet), "well-formed kind-16 packet");
        h.HandleNpcPersonalVariantRequest(packet, peer);
        if (mode == "source" || mode == "unknown")
        {
            Check(h.pendingHostEnvironmentCount == 0 && peer.environmentLedger.Count == 0 && peer.environmentInFlight == 0,
                "no queue or transaction for bad content/source");
            return;
        }
        var v = h.pendingHostEnvironmentRequests.Single().requests.Single().personalVariant;
        Check(v.contents.SequenceEqual(new[]{h.items[68], h.items[mode == "stock" ? 7 : h.gun]})
            && v.source == chest.GetInstanceID() && v.request == 2400 && peer.environmentLedger.Contains(2400),
            "local reward objects in order, unchanged scene source and request serial");
    }

    private static void Coins(int stock)
    {
        var c = End(false); var h = End(true);
        int cid=stock != 0 ? stock : c.coin, hid=stock != 0 ? stock : h.coin;
        int hostAmount = ((CurrencyPickup)h.items[hid]).currencyValue;
        h.nextCoinId = 1400; c.nextCoinAnnounceToken = 2400;
        c.Use(); c.ObserveWorldCoin((CurrencyPickup)c.items[cid]); byte[] report = c.packets.Single();
        h.Use(); h.HandleCoinAnnounce(report, h.peers[Handle]);
        WorldCoin made;
        Check(h.worldCoins.TryGetValue(1400, out made) && made.pickup != null && made.pickup.PickupObjectId == hid
            && made.amount == hostAmount && made.announceToken == 2400 && made.ordinal == 2400 && h.coinTerminals.Count == 1,
            "client observation mints exactly host asset/value, token and scene coin unchanged");
        h.HandleCoinAnnounce(report, h.peers[Handle]);
        Check(h.nextCoinId == 1401 && h.worldCoins.Count == 1, "duplicate token does not mint again");
        var spawn = h.packets.Single(p => p[4] == MsgCoinSpawn);
        c.Use(); c.HandleCoinSpawn(spawn); var copy = c.worldCoins[1400];
        Check(copy.pickup != null && copy.pickup.PickupObjectId == cid && copy.amount == made.amount
            && copy.pickup.currencyValue == hostAmount && copy.isMeta == (stock == 297)
            && copy.sourceEventId == made.sourceEventId && copy.ordinal == 2400,
            "spawn resolves local currency without changing authority amount/source/ordinal");
    }
    private static void UnnamedCoin(bool host)
    {
        var e = End(host); var coin = (CurrencyPickup)e.items[2499];
        e.ObserveWorldCoin(coin);
        Check(e.worldCoins.Count == 0 && e.announcedCoins.Count == 0 && e.coinTerminals.Count == 0
            && !coin.PreventPickup && e.packets.Count == 0, "unregistered currency not latched, registered or sent");
    }
    private static void BadAnnounce(string fault)
    {
        var c = End(false); var h = End(true);
        c.Use(); c.ObserveWorldCoin((CurrencyPickup)c.items[68]); var packet = c.packets.Single();
        BitConverter.GetBytes((ushort)(fault == "unknown" ? 65534 : 7)).CopyTo(packet, 10);
        h.Use(); h.HandleCoinAnnounce(packet, h.peers[Handle]);
        Check(h.worldCoins.Count == 0 && h.nextCoinId == 1 && h.coinTerminals.Count == 0
            && h.incomeLedger.CommitSeq == 0 && h.game.PrimaryPlayer.carriedConsumables.Currency == 20,
            "invalid announce neither mints nor credits");
    }
    private static void Spawn(string fault)
    {
        var h = End(true); var c = End(false);
        h.Use(); h.nextCoinId = 1400; h.ObserveWorldCoin((CurrencyPickup)h.items[h.coin]); var packet = h.packets.Single();
        if (fault == "kind" || fault == "unknown") BitConverter.GetBytes((ushort)(fault == "kind" ? 7 : 65534)).CopyTo(packet, 10);
        if (fault == "source") BitConverter.GetBytes(77UL).CopyTo(packet, packet.Length - 8);
        c.Use(); c.HandleCoinSpawn(packet);
        if (fault != "none")
        {
            Check(c.worldCoins.Count == 0 && c.coinTerminals.Count == 0, "bad spawn cannot create a coin or ground a terminal");
            return;
        }
        WorldCoin copy;
        Check(c.worldCoins.TryGetValue(1400, out copy) && copy.pickup != null && copy.pickup.PickupObjectId == c.coin
            && copy.amount == 19, "host native spawn resolves to client-local coin");
    }
    private static void Baseline(string fault)
    {
        var h = End(true); var c = End(false);
        h.Use(); h.nextCoinId = 99; h.ObserveWorldCoin((CurrencyPickup)h.items[70]);
        c.Use(); c.HandleCoinSpawn(h.packets.Single()); var keep = c.worldCoins[99]; uint previousRevision = keep.revision;
        h.Use(); h.DestroyCoinReplica(99); h.nextCoinId = 1400;
        h.ObserveWorldCoin((CurrencyPickup)h.items[68]); h.ObserveWorldCoin((CurrencyPickup)h.items[h.coin]);
        IncomeCommit commit; h.incomeLedger.TryCommit(37, 99, 1, new CoinOrigin(123,0), 11, out commit);
        byte[] packet = h.BuildCoinBaseline();
        // The first row is legal. The bad second asset must not credit a wallet, remove
        // a prior visible coin or install a prefix. No terminals precede these live rows.
        if (fault != "none") BitConverter.GetBytes((ushort)(fault == "kind" ? 7 : 65534)).CopyTo(packet, 46 + CoinBaselineCoinSize + 4);
        c.Use(); c.HandleCoinBaseline(packet);
        int balance = c.game.PrimaryPlayer.carriedConsumables.Currency;
        if (fault == "none")
        {
            WorldCoin a, b;
            Check(c.liveCoinsInstalled && c.incomeBaselineInstalled && c.worldCoins.Count == 2
                && c.worldCoins.TryGetValue(1400, out a) && a.pickup != null && a.pickup.PickupObjectId == 68
                && c.worldCoins.TryGetValue(1401, out b) && b.pickup != null && b.pickup.PickupObjectId == c.coin
                && b.amount == 19 && balance == 57 && c.LocalWallet().InMemoryAppliedCommit == commit.CommitSeq,
                "entire native/external coin set and one wallet delta installed");
        }
        else Check(c.worldCoins.Count == 1 && c.worldCoins.ContainsKey(99) && c.worldCoins[99] == keep
            && c.coinTerminals.Count == 1 && c.coinTerminals.RevisionOf(99) == previousRevision
            && balance == 20 && c.LocalWallet().InMemoryAppliedCommit == 0,
            "bad second row leaves old live set, ledger and wallet intact");
    }
    private static void Bello()
    {
        var f = new BelloReactionFrame { Shop=1400, Sequence=2400, Prices=new[]{new BelloPrice{Index=7, Current=1400, Override=2400}} };
        BelloReactionFrame got;
        Check(BelloReactionWire.TryReadReaction(BelloReactionWire.WriteReaction(f, ProtocolRevision), ProtocolRevision, out got)
            && got.Shop == 1400 && got.Sequence == 2400 && got.Prices[0].Index == 7 && got.Prices[0].Current == 1400
            && got.Prices[0].Override == 2400, "shelf, price, override and shop sequence are not item IDs");
    }
    private static void Check(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    private static int failed, total;
    private static void Case(string name, Action run)
    {
        total++;
        try { run(); Console.WriteLine("PASS " + name); }
        catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
    }
    public static int Main()
    {
        Case("Bello price domains", Bello);
        foreach (bool stock in new[]{true,false})
        {
            string tag = stock ? "stock" : "external";
            Case(tag + " trade uplink result", () => Trade(stock, false));
            Case(tag + " trade downlink result", () => Trade(stock, true));
        }
        foreach (string mode in new[]{"unknown","kind","merged kind","source"}) Case("trade rejects " + mode, () => RefuseTrade(mode));
        foreach (string mode in new[]{"stock","external","unknown","source","unnamed"}) Case("chest " + mode, () => Variant(mode));
        foreach (int id in new[]{68,70,74,297,0}) Case((id == 0 ? "external" : "stock " + id) + " coin announce/rebroadcast", () => Coins(id));
        foreach (bool host in new[]{true,false}) Case((host ? "host" : "client") + " unnamed coin", () => UnnamedCoin(host));
        foreach (string mode in new[]{"unknown","kind"}) Case("reject coin announce " + mode, () => BadAnnounce(mode));
        foreach (string mode in new[]{"none","unknown","kind","source"}) Case("coin spawn " + mode, () => Spawn(mode));
        foreach (string mode in new[]{"none","unknown","kind"}) Case("live baseline " + mode, () => Baseline(mode));
        Console.WriteLine("PR08 scenarios=" + total + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}}
