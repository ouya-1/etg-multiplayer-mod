using System;
using System.Collections.Generic;
using UnityEngine;

public class OrbitalSynergyProcessor { public PlayerOrbital OrbitalPrefab; }
public partial class PickupObject
{
    public OrbitalSynergyProcessor[] processors = new OrbitalSynergyProcessor[0];
    public T[] GetComponents<T>() where T : class { return processors as T[]; }
}
public class BlinkPassiveItem : PassiveItem { public GameObject BlinkpoofVfx, OtherVFX; }
public class ConsumableStealthItem : PlayerItem { public GameObject poofVfx; }
public class MachoBraceItem : PassiveItem { public GameObject DustUpVFX, BurstVFX; }
public class TeleporterPrototypeItem : PlayerItem { public GameObject TelefragVFXPrefab; }
public class AIActorDummy : AIActor { public GameObject realPrefab; }
public static class EnemyDatabase
{
    public static AIActor GetOrLoadByGuid(string guid) { return guid == "actor-guid" ? new GameObject(guid).AddComponent<AIActor>() : null; }
}
public static class SpawnManager
{
    public static readonly List<GameObject> Prefabs = new List<GameObject>();
    public static GameObject SpawnVFX(GameObject prefab) { Prefabs.Add(prefab); return new GameObject(prefab.name); }
}
public class tk2dSpriteAnimationClip { }
public static class BraveTime { public static float ScaledTimeSinceStartup; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const byte MsgCompanionEnds = CompanionsWire.MsgEnds;
        private struct PeerHandle { public int id; }
        private sealed partial class Peer { public int assignedSlot; public uint originBinding; public PeerHandle handle; }
        private PeerHandle manualPeer;
        private bool HasManualPeer = true;
        private enum SendResult { Sent, BufferConsumed }
        private uint sessionEpoch = 1;
        private Guid wireSessionId = Guid.NewGuid();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private uint LocalOriginBinding() { return 42; }
        private void SendWorldPacket(byte[] data, PeerHandle peer) { packets.Add(data); }
        private SendResult TrySendWorldPacketToPeer(byte[] data, PeerHandle peer) { packets.Add(data); return SendResult.Sent; }
        private bool TryCompanionAnchor(int slot, out Vector2 anchor) { anchor = Vector2.zero; return true; }
        private bool TryCompanionHoverAnchor(int slot, out Vector2 anchor) { return TryCompanionAnchor(slot, out anchor); }
        private void BuildCompanionProxy(CompanionProxy proxy, GameObject prefab) { proxy.go = prefab; }
        private static int CompanionFrameDrift(tk2dSpriteAnimationClip clip, int a, int b) { return Math.Abs(a-b); }
        private void LogCompanionProxy(CompanionProxy proxy) { }
        private static AIActor ResolveAdvancedDragunPrefab() { return null; }
        private static bool IsStatuePartName(string name) { return false; }
        private static AIActor FindStatueResourcePart(GameObject root, string name) { return null; }

        // Stable keys 0..3 sort to 824..827. Raw slots overlap other wire IDs deliberately;
        // a second decode in a relay or a raw-ID lookup chooses a different resource.
        private sealed class End
        {
            public readonly int[] ids;
            public readonly PickupObject[] items;
            public readonly EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            public PlayerOrbitalItem orbital { get { return (PlayerOrbitalItem)items[0]; } }
            public Gun gun { get { return (Gun)items[1]; } }
            public BlinkPassiveItem blink { get { return (BlinkPassiveItem)items[2]; } }
            public TeleporterPrototypeItem tele { get { return (TeleporterPrototypeItem)items[3]; } }
            public End(int[] layout, byte slot)
            {
                ids = layout;
                items = new PickupObject[] { new PlayerOrbitalItem(), new Gun(), new BlinkPassiveItem(), new TeleporterPrototypeItem() };
                BabyDragunCaptureTests.Baby(ids[0], 2);
                items[0] = PickupObjectDatabase.Items[ids[0]];
                orbital.OrbitalPrefab.gameObject.AddComponent<AIActor>();
                orbital.UpgradeOrbitalPrefab = new GameObject("upgrade");
                orbital.processors = new[] { new OrbitalSynergyProcessor(), new OrbitalSynergyProcessor { OrbitalPrefab = new GameObject("processor1").AddComponent<PlayerOrbital>() } };
                gun.art = new GameObject("gun").AddComponent<tk2dSprite>();
                gun.art.Collection = new tk2dSpriteCollectionData();
                blink.BlinkpoofVfx = new GameObject("blink"); blink.OtherVFX = new GameObject("unapproved");
                tele.TelefragVFXPrefab = new GameObject("telefrag");
                var list = new List<PickupObject>(new PickupObject[1000]);
                var catalog = new CompatPickupCatalog();
                for (int i=0; i<items.Length; ++i)
                {
                    items[i].PickupObjectId = ids[i]; list[ids[i]] = items[i]; catalog.Register("test:item" + i, ids[i]);
                }
                p.pickupWireMap = CompatPickupWireMap.Build(list, catalog);
                p.SetClient(slot != 0, slot); p.testHosting = slot == 0;
            }
            public void Enter()
            {
                Instance = p; PickupObjectDatabase.Items.Clear();
                foreach (PickupObject item in items) PickupObjectDatabase.Items[item.PickupObjectId] = item;
                // Cache entries belong to one process, so never share them across simulated installations.
                playerItemPoofFields.Clear(); playerItemPoofPrefabs.Clear(); playerItemPoofLookupFailure.Clear();
            }
        }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        { ++checks; if (!ok) { ++failures; Console.WriteLine("FAIL " + name); } }
        private LocalCompanion AddEntry(uint key, byte kind, int id, string variant)
        {
            var entry = new LocalCompanion { key = key, kind = kind, guid = variant, itemId = id, hoverTargetGunId = id,
                hoverSpriteId = 7, hoverAim = 45, hoverRelX = 1, hoverRelY = -2, hoverCreatorKind = CompanionsWire.HoverCreatorKindItem,
                hoverCreatorIndex = 9, flags = CompanionsWire.FlagVisible, angle = (byte)(kind == CompanionKindHover ? 0 : 61) };
            PrepareCompanionDefinition(entry); companionLocalLive.Add(entry); return entry;
        }
        private static bool View(End e, int slot, uint key, GameObject prefab)
        {
            Dictionary<uint,CompanionProxy> entries; CompanionProxy obj;
            return e.p.companionProxies.TryGetValue(slot, out entries) && entries.TryGetValue(key,out obj) && obj.go == prefab;
        }
        private static void InspectCompanions(End end, int slot, string label)
        {
            Check(View(end,slot,1,end.orbital.OrbitalPrefab.gameObject), label + " base orbital");
            Check(View(end,slot,2,end.orbital.UpgradeOrbitalPrefab), label + " upgraded orbital");
            Check(View(end,slot,3,end.orbital.processors[1].OrbitalPrefab.gameObject), label + " exact processor 1");
            var hover = end.p.companionProxies[slot][4];
            Check(hover.sprite != null && hover.sprite.Collection == end.gun.art.Collection && hover.hoverGunId == end.ids[1]
                && hover.hoverSpriteId == 7 && hover.hoverCreatorIndex == 9 && hover.hoverCreatorKind == CompanionsWire.HoverCreatorKindItem
                && Math.Abs(hover.hoverAim-45) < 0.1 && hover.hoverRelX == 1 && hover.hoverRelY == -2, label + " hover sprite from local gun and raw pose");
            var actor = end.p.companionProxies[slot][5];
            Check(actor.go != null && actor.guid == "actor-guid" && actor.wireAngle == 0, label + " native actor GUID not an item");
            Check(end.p.companionProxies[slot][2].wireAngle == 61 && end.p.companionProxies[slot][3].variant == "p1", label + " phase and variant unmodified");
            Check(end.p.companionProxies[slot][6].go == null, label + " unknown creator variant cannot select a fallback");
        }
        private static void Companions(End from, End to, End observer)
        {
            from.Enter(); int slot = from.p.mySlot;
            from.p.AddEntry(1,CompanionKindOrbital,from.ids[0],"i"); from.p.AddEntry(2,CompanionKindOrbitalUpgrade,from.ids[0],"i");
            from.p.AddEntry(3,CompanionKindOrbital,from.ids[0],"p1"); from.p.AddEntry(4,CompanionKindHover,from.ids[1],"");
            from.p.AddEntry(5,CompanionKindActor,0,"actor-guid"); from.p.AddEntry(6,CompanionKindOrbital,from.ids[0],"q0");
            from.p.AddEntry(7,CompanionKindHover,from.ids[2],""); from.p.AddEntry(8,CompanionKindOrbital,999,"i");
            from.p.SendCompanionState(); byte[] data = from.p.packets[0];
            Check(data[6] == 6 && BitConverter.ToInt32(data, CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize) == 824,"published wire definitions; omit nongun hover and unknown orbital");
            to.Enter(); var peer = new Peer {assignedSlot=slot, originBinding=42}; to.p.remotePlayers[slot] = peer;
            if (from.p.IsClient)
            {
                var src = new PeerHandle {id=1}; to.p.peers[src] = peer; to.p.peers[new PeerHandle {id=2}] = new Peer {assignedSlot=2};
                data[5] = 3; to.p.RelayCompanionPacket(data,src,false);
                Check(to.p.packets.Count == 1 && to.p.packets[0][5] == slot,"relay canonical owner");
                data = to.p.packets[0]; observer.Enter(); observer.p.remotePlayers[slot]=new Peer {originBinding=42};
                observer.p.HandleCompanionState(data); InspectCompanions(observer,slot,"observer");
            }
            else to.p.HandleCompanionState(data);
            InspectCompanions(to,slot,"receiver"); to.Enter();
            foreach (int wire in new[] { 826, 65535 })
            {
                byte[] forged = CompanionsForTest.BuildHoverStateForTest(slot,ProtocolRevision,new uint[]{88},new int[]{wire},new int[]{7},
                    new float[]{20},new float[]{1},new float[]{2},new byte[]{1},new byte[]{0},null,null,null,null,new bool[]{true},null);
                BitConverter.GetBytes(++from.p.companionSequence).CopyTo(forged,8); BitConverter.GetBytes(1).CopyTo(forged,12); BitConverter.GetBytes(42u).CopyTo(forged,16);
                long rejected = to.p.companionStateRejected; to.p.HandleCompanionState(forged);
                Check(to.p.companionStateRejected == rejected+1 && !to.p.companionProxies[slot].ContainsKey(88), "receive refuses nongun/unknown hover without admitting proxy " + wire);
            }
        }
        private static void Poofs(End from, End to, End observer)
        {
            from.Enter(); from.p.packets.Clear(); to.p.packets.Clear();
            var player = new PlayerController(); player.passiveItems.Add(from.blink); GameManager.Instance = new GameManager {PrimaryPlayer=player};
            playerItemPoofHooksReady = true;
            var result = new GameObject("effect"); result.transform.position = new Vector3(3,4,5);
            PlayerItemPoofPostfix(player,from.blink.OtherVFX,false,false,result);
            PlayerItemPoofPostfix(player,from.blink.BlinkpoofVfx,true,false,result);
            PlayerItemPoofPostfix(new PlayerController(),from.blink.BlinkpoofVfx,false,false,result);
            Check(from.p.playerItemPoofQueue.Count == 0,"source field, owner and attachment filters");
            var unknown = new BlinkPassiveItem {PickupObjectId=999, BlinkpoofVfx=new GameObject("unknown")}; player.passiveItems.Add(unknown);
            PlayerItemPoofPostfix(player,unknown.BlinkpoofVfx,false,false,result);
            PlayerItemPoofPostfix(player,from.blink.BlinkpoofVfx,false,false,result);
            TeleporterInstantiateTelefrag(from.tele.TelefragVFXPrefab,new Vector3(6,7,8),new Quaternion(),from.tele);
            int expected = from.p.IsClient ? 1 : 2;
            from.p.TickPlayerItemPoof(); byte[] data = from.p.packets[0]; byte owner; PlayerItemPoofWire.Record[] rec;
            Check(PlayerItemPoofWire.TryRead(data,ProtocolRevision,out owner,out rec) && rec.Length == expected && rec[0].itemId == 826
                && rec[0].x == 3 && (expected == 1 || rec[1].itemId == 827 && rec[1].field == "TelefragVFXPrefab" && rec[1].z == 8),"poof and native telefrag publish stable IDs; unknown omitted without losing neighbors");
            to.Enter(); SpawnManager.Prefabs.Clear();
            if (from.p.IsClient)
            {
                to.p.HandlePlayerItemPoofUplink(data,new Peer {assignedSlot=3});
                Check(SpawnManager.Prefabs.Count == 0 && to.p.packets.Count == 0,"poof spoofed owner not replayed or relayed");
                to.p.HandlePlayerItemPoofUplink(data,new Peer {assignedSlot=from.p.mySlot});
            }
            else to.p.HandlePlayerItemPoof(data);
            Check(SpawnManager.Prefabs.Count == expected && SpawnManager.Prefabs[0] == to.blink.BlinkpoofVfx
                && (expected == 1 || SpawnManager.Prefabs[1] == to.tele.TelefragVFXPrefab),"receiver replays only its own typed item/field prefab");
            if (from.p.IsClient)
            {
                observer.Enter(); SpawnManager.Prefabs.Clear(); observer.p.HandlePlayerItemPoof(to.p.packets[0]); observer.p.HandlePlayerItemPoof(to.p.packets[0]);
                Check(SpawnManager.Prefabs.Count == 1 && SpawnManager.Prefabs[0] == observer.blink.BlinkpoofVfx,"poof forwarded once in wire space, replay deduplicated");
            }
            to.Enter(); SpawnManager.Prefabs.Clear();
            var bad = new[] {new PlayerItemPoofWire.Record {itemId=826,field="OtherVFX",eventSeq=10},
                new PlayerItemPoofWire.Record {itemId=827,field="BlinkpoofVfx",eventSeq=11},new PlayerItemPoofWire.Record {itemId=999,field="BlinkpoofVfx",eventSeq=12}};
            byte[] badData=PlayerItemPoofWire.Build((byte)from.p.mySlot,bad,0,bad.Length,ProtocolRevision);
            if (from.p.IsClient) to.p.HandlePlayerItemPoofUplink(badData,new Peer {assignedSlot=from.p.mySlot}); else to.p.HandlePlayerItemPoof(badData);
            Check(SpawnManager.Prefabs.Count == 0,"unlisted field, wrong source type and unknown wire never spawn");
        }
        private static void Babies(End from, End to)
        {
            from.Enter(); from.p.packets.Clear(); from.p.SetClient(false,0); from.p.testHosting=true;
            var room=new Dungeonator.RoomHandler(); GameManager.Instance=new GameManager { PrimaryPlayer=new PlayerController { CurrentRoom=room } };
            from.p.MakeRoom(GameManager.Instance,room);
            var baby=BabyDragunCaptureTests.Baby(from.ids[0],2); baby.Parent=new DraGunController {aiActor=new AIActor {ParentRoom=room}};
            from.p.AddNativeProxy(2,570,from.ids[0],baby); from.p.TestCapture(baby); from.p.TestRegister(baby);
            byte[] birth=from.p.packets[0]; Check(BabyDragunWire.ReadItemId(birth)==824 && birth[20]==2 && BitConverter.ToUInt32(birth,16)==570,"converted remote orbital birth retains owner/key, encodes local item");
            string identity=OrbitalItemResourceIdentity(from.ids[0]); Check(identity=="etgm-orbital-item:824" && OrbitalItemResourceIdentity(999)==null,"orbital resource key producer");
            to.Enter(); to.p.SetClient(true,1); to.p.HandleBabyDragun(birth);
            Check(to.p.babyDragunView!=null && to.p.ClientSprites==3 && to.p.babyDragunView.sprites[0].Collection == to.orbital.OrbitalPrefab.GetComponent<BabyDragunController>().HeadAnimator.sprite.Collection,"birth selects local native baby head and segments");
            Check(ResolveEnemyResourcePrefab(identity)==to.orbital.OrbitalPrefab.GetComponent<AIActor>(),"enemy resource prefix resolves actual local orbital");
            Check(ResolveEnemyResourcePrefab("etgm-orbital-item:825")==null && ResolveEnemyResourcePrefab("etgm-orbital-item:999")==null,"enemy resource prefix rejects wrong type and unknown");
            var before=to.p.ClientRoot;
            foreach (int bad in new[] {825,999})
            {
                to.p.AddProxy(2,571); var packet=BabyDragunWire.BuildBirth(9,20,571,bad,2,0,0,2,ProtocolRevision); to.p.HandleBabyDragun(packet);
                Check(before!=null && to.p.ClientRoot==before && to.p.HasProxy(2,571),"unresolved birth leaves existing view/companion intact " + bad);
            }
        }
        public static int Main()
        {
            int[] a={826,827,824,825}, b={829,830,831,832}, c={842,843,844,845};
            for (int i=0;i<2;++i)
            {
                var from=new End(i==0?a:b,(byte)(i==0?1:0)); var to=new End(i==0?b:a,(byte)(i==0?0:1)); var other=new End(c,2);
                Companions(from,to,other); Poofs(from,to,other); Babies(from,to);
            }
            Console.WriteLine("PR10 companion/effect checks=" + checks + " failures=" + failures + " native=false"); return failures==0?0:1;
        }
    }
}
