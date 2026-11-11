using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object { }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public tk2dBaseSprite sprite;
        public T GetComponent<T>() where T : class { return sprite as T; }
    }
    public class Transform : Object
    {
        private Transform ancestor;
        private Vector3 local;
        public Vector3 localPosition { get { return local; } set { local = value; } }
        public Vector3 position
        {
            get { return ancestor == null ? local : ancestor.position + local; }
            set { local = ancestor == null ? value : value - ancestor.position; }
        }
        public Transform parent
        {
            get { return ancestor; }
            set { Vector3 world = position; ancestor = value; position = world; }
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static readonly Vector3 zero = new Vector3(0f, 0f, 0f);
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right)
        { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }
    public static class VectorConversions
    {
        public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static Vector3 QuantizeFloor(this Vector3 value, float step)
        {
            return new Vector3((float)Math.Floor(value.x / step) * step,
                (float)Math.Floor(value.y / step) * step, (float)Math.Floor(value.z / step) * step);
        }
    }
}

public class PickupObject : UnityEngine.Object { public int PickupObjectId; }
public class HealthPickup : PickupObject
{
    public GameObject healVFX, armorVFX;
    public float healAmount;
    public int armorAmount;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Pickup(PlayerController player)
    {
        if (player.IsGhost) return;
        bool missingHealth = player.health != player.maxHealth;
        player.health = Math.Min(player.maxHealth, player.health + (player.HealthAndArmorSwapped ? armorAmount : healAmount));
        player.armor += player.HealthAndArmorSwapped ? (int)Math.Ceiling(healAmount) : armorAmount;
        GameObject effect = armorAmount > 0 && healAmount > 0f
            ? (missingHealth && healVFX != null ? healVFX : armorVFX ?? healVFX)
            : armorAmount > 0 ? armorVFX : healVFX;
        if (effect != null) player.PlayEffectOnActor(effect, Vector3.zero, true, false, false);
    }
}
public class AmmoPickup : PickupObject
{
    public GameObject pickupVFX;
    public bool pickedUp;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Pickup(PlayerController player)
    {
        if (pickedUp || player.ammo == player.maxAmmo || !player.canGainAmmo) return;
        player.ammo = player.maxAmmo;
        pickedUp = true;
        if (pickupVFX != null) player.PlayEffectOnActor(pickupVFX, Vector3.zero, true, false, false);
    }
}
public class GameActor : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public static int calls;
    public static GameObject lastEffect, lastResult;
    public static Vector3 lastOffset;
    public static bool lastAttached, lastMiddle, lastHitbox;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public GameObject PlayEffectOnActor(GameObject effect, Vector3 offset, bool attached, bool alreadyMiddleCenter, bool useHitbox)
    {
        calls++;
        lastEffect = effect;
        lastOffset = offset;
        lastAttached = attached;
        lastMiddle = alreadyMiddleCenter;
        lastHitbox = useHitbox;
        lastResult = new GameObject();
        return lastResult;
    }
}
public class PlayerController : GameActor
{
    public float health = 2f, maxHealth = 4f;
    public int armor, ammo = 1, maxAmmo = 10;
    public bool IsGhost, HealthAndArmorSwapped, canGainAmmo = true;
}
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { return Items[id]; }
}
public class tk2dBaseSprite
{
    public enum Anchor { MiddleCenter }
    public GameObject gameObject;
    public Transform transform { get { return gameObject.transform; } }
    public Vector2 WorldCenter;
    public float HeightOffGround;
    public Anchor lastAnchor;
    public Vector3 placedAt;
    public int attachments;
    public void PlaceAtPositionByAnchor(Vector3 position, Anchor anchor)
    { placedAt = position; lastAnchor = anchor; transform.position = position; }
    public void AttachRenderer(tk2dBaseSprite renderer) { attachments++; }
}
public static class SpawnManager
{
    public static readonly List<GameObject> spawned = new List<GameObject>();
    public static GameObject lastPrefab;
    public static bool lastIgnoresPools;
    public static GameObject SpawnVFX(GameObject prefab, bool ignoresPools)
    {
        lastPrefab = prefab;
        lastIgnoresPools = ignoresPools;
        GameObject result = new GameObject();
        result.sprite = new tk2dBaseSprite { gameObject = result };
        spawned.Add(result);
        return result;
    }
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        public static EtgMultiplayerPlugin Instance;
        private bool client, ready;
        private byte mySlot;
        private PeerHandle manualPeer;
        private bool IsClient { get { return client; } }
        private bool LocalVitalsReady() { return ready; }
        private sealed class Peer
        {
            public int assignedSlot;
            public uint consumablePickupVfxSequence;
            public bool hasConsumablePickupVfxSequence;
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly List<byte[]> sent = new List<byte[]>(), broadcasts = new List<byte[]>();
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private tk2dBaseSprite BodySpriteFor(int key, GameObject ghost) { return ghost == null ? null : ghost.sprite; }
        private static int checks, failures;
        private static void Check(bool passed, string label)
        { checks++; if (!passed) failures++; Console.WriteLine((passed ? "PASS " : "FAIL ") + label); }

        private static EtgMultiplayerPlugin Fresh(bool isClient, byte slot)
        {
            Instance = new EtgMultiplayerPlugin { client = isClient, mySlot = slot, ready = true };
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            PickupObjectDatabase.Items.Clear();
            GameActor.calls = 0;
            SpawnManager.spawned.Clear();
            return Instance;
        }
        private static PickupObject AddPickup(int id)
        {
            PickupObject pickup;
            if (id == 78 || id == 600) pickup = new AmmoPickup { PickupObjectId = id, pickupVFX = new GameObject() };
            else pickup = new HealthPickup { PickupObjectId = id, healVFX = new GameObject(), armorVFX = new GameObject(),
                healAmount = id == 120 ? 0f : id == 73 ? 0.5f : 1f, armorAmount = id == 120 ? 1 : 0 };
            PickupObjectDatabase.Items[id] = pickup;
            return pickup;
        }
        private static GameObject AddGhost(EtgMultiplayerPlugin plugin, int key, int slot)
        {
            GameObject ghost = new GameObject();
            ghost.transform.position = new Vector3(1f, 2f, 0f);
            ghost.sprite = new tk2dBaseSprite { gameObject = ghost, WorldCenter = new Vector2(3.33f, 4.47f) };
            plugin.remotePlayers[key] = new Peer { assignedSlot = slot };
            plugin.ghosts[key] = ghost;
            return ghost;
        }
        private static byte[] Packet(byte slot, ConsumablePickupVfxKind kind, ushort pickupId, uint sequence)
        {
            return ConsumablePickupVfxWire.Build(new ConsumablePickupVfxEvent {
                Slot = slot, Kind = kind, PickupId = pickupId, Sequence = sequence
            }, ProtocolRevision);
        }

        private static void SourceCases()
        {
            foreach (bool isClient in new[] { false, true })
            foreach (int id in new[] { 73, 85, 120, 78, 600 })
            {
                EtgMultiplayerPlugin plugin = Fresh(isClient, isClient ? (byte)2 : (byte)0);
                PickupObject pickup = AddPickup(id);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                HealthPickup health = pickup as HealthPickup;
                if (health != null) health.Pickup(player); else ((AmmoPickup)pickup).Pickup(player);
                List<byte[]> packets = isClient ? plugin.sent : plugin.broadcasts;
                Check(GameActor.calls == 1, "source-original-once-" + id + "-" + isClient);
                Check(GameActor.lastAttached && !GameActor.lastMiddle && !GameActor.lastHitbox,
                    "source-original-arguments-" + id);
                Check(packets.Count == 1, "capture-packet-" + id + "-" + isClient);
                if (packets.Count == 1)
                {
                    ConsumablePickupVfxEvent value = ConsumablePickupVfxWire.Read(packets[0]);
                    Check(ConsumablePickupVfxWire.Valid(packets[0], ProtocolRevision) && value.PickupId == id
                        && value.Slot == plugin.mySlot && value.Sequence == 1,
                        "capture-wire-roundtrip-" + id);
                    Check((byte)value.Kind == (id == 120 ? 2 : id == 78 || id == 600 ? 3 : 1),
                        "capture-selected-field-" + id);
                }
                Check(health != null ? player.health == (id == 120 ? 2f : id == 73 ? 2.5f : 3f)
                    && player.armor == (id == 120 ? 1 : 0) : player.ammo == player.maxAmmo,
                    "source-benefit-once-" + id);
            }
            Fresh(false, 0);
            HealthPickup direct = (HealthPickup)AddPickup(73);
            Vector3 offset = new Vector3(2f, 3f, 4f);
            GameObject result = PlayConsumablePickupVfx(GameManager.Instance.PrimaryPlayer, direct.healVFX,
                offset, true, false, true, direct);
            Check(result == GameActor.lastResult && GameActor.calls == 1 && GameActor.lastOffset.x == 2f
                && GameActor.lastHitbox, "source-return-and-parameters-preserved");
        }

        private static void ChoiceAndRefusalCases()
        {
            foreach (bool swapped in new[] { false, true })
            foreach (bool full in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Fresh(false, 0);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.HealthAndArmorSwapped = swapped;
                if (full) player.health = player.maxHealth;
                HealthPickup mixed = (HealthPickup)AddPickup(120);
                mixed.healAmount = 0.5f;
                mixed.armorAmount = 1;
                mixed.Pickup(player);
                Check(GameActor.lastEffect == (full ? mixed.armorVFX : mixed.healVFX), "mixed-original-selection");
                Check(plugin.broadcasts.Count == 1 && plugin.broadcasts[0][6] == (full ? 2 : 1), "mixed-capture-field");
                Check(player.health == (full ? 4f : swapped ? 3f : 2.5f) && player.armor == 1,
                    "mixed-swapped-benefit-preserved");
            }
            EtgMultiplayerPlugin same = Fresh(false, 0);
            HealthPickup sameEffect = (HealthPickup)AddPickup(120);
            sameEffect.armorVFX = sameEffect.healVFX;
            sameEffect.Pickup(GameManager.Instance.PrimaryPlayer);
            Check(same.broadcasts.Count == 1 && GameActor.lastEffect == sameEffect.healVFX, "same-prefab-still-one-event");
            foreach (string refusal in new[] { "ghost", "no-effect", "full-ammo", "used-ammo", "cannot-gain" })
            {
                EtgMultiplayerPlugin plugin = Fresh(false, 0);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (refusal == "ghost" || refusal == "no-effect")
                {
                    HealthPickup pickup = (HealthPickup)AddPickup(73);
                    player.IsGhost = refusal == "ghost";
                    if (refusal == "no-effect") pickup.healVFX = null;
                    pickup.Pickup(player);
                }
                else
                {
                    AmmoPickup pickup = (AmmoPickup)AddPickup(78);
                    pickup.pickedUp = refusal == "used-ammo";
                    if (refusal == "full-ammo") player.ammo = player.maxAmmo;
                    if (refusal == "cannot-gain") player.canGainAmmo = false;
                    pickup.Pickup(player);
                }
                Check(plugin.broadcasts.Count == 0 && GameActor.calls == 0, "no-fabricated-event-" + refusal);
            }
            EtgMultiplayerPlugin notReady = Fresh(false, 0);
            notReady.ready = false;
            ((AmmoPickup)AddPickup(78)).Pickup(GameManager.Instance.PrimaryPlayer);
            Check(notReady.broadcasts.Count == 0 && GameActor.calls == 1, "not-ready-preserves-native-only");
            EtgMultiplayerPlugin foreign = Fresh(false, 0);
            ((AmmoPickup)AddPickup(78)).Pickup(new PlayerController());
            Check(foreign.broadcasts.Count == 0 && GameActor.calls == 1, "non-primary-native-only");
        }

        private static void RelayCases()
        {
            EtgMultiplayerPlugin host = Fresh(false, 0);
            AddPickup(73);
            AddGhost(host, 7, 3);
            Peer peer = new Peer { assignedSlot = 3 };
            byte[] request = Packet(3, ConsumablePickupVfxKind.Healing, 73, 40);
            host.HandleConsumablePickupVfxUplink(request, peer);
            host.HandleConsumablePickupVfxUplink(request, peer);
            Check(host.broadcasts.Count == 1 && SpawnManager.spawned.Count == 1, "uplink-current-peer-dedup");
            Check(host.broadcasts.Count == 1 && ConsumablePickupVfxWire.Read(host.broadcasts[0]).Sequence == 1,
                "uplink-host-downlink-sequence");
            host.HandleConsumablePickupVfxUplink(request, new Peer { assignedSlot = 3 });
            Check(host.broadcasts.Count == 2 && SpawnManager.spawned.Count == 2, "uplink-new-peer-first-event");
            host.HandleConsumablePickupVfxUplink(request, new Peer { assignedSlot = 2 });
            Check(host.broadcasts.Count == 2, "uplink-wrong-owner-rejected");
            EtgMultiplayerPlugin clientPlugin = Fresh(true, 2);
            AddPickup(73);
            AddGhost(clientPlugin, 7, 1);
            AddGhost(clientPlugin, 8, 2);
            AddPickup(78);
            byte[] latest = Packet(1, ConsumablePickupVfxKind.Healing, 73, 4);
            clientPlugin.HandleConsumablePickupVfx(latest);
            clientPlugin.HandleConsumablePickupVfx(latest);
            clientPlugin.HandleConsumablePickupVfx(Packet(1, ConsumablePickupVfxKind.Healing, 73, 3));
            Check(SpawnManager.spawned.Count == 1, "downlink-dedup-and-older");
            clientPlugin.HandleConsumablePickupVfx(Packet(2, ConsumablePickupVfxKind.Ammo, 78, 5));
            Check(SpawnManager.spawned.Count == 1, "downlink-own-echo-no-replay");
            clientPlugin.hasConsumablePickupVfxSeen = false;
            clientPlugin.HandleConsumablePickupVfx(Packet(1, ConsumablePickupVfxKind.Healing, 73, 1));
            Check(SpawnManager.spawned.Count == 2, "managed-receive-reset-accepts-first-new-sequence");
        }

        private static void PresentationCases()
        {
            foreach (int id in new[] { 73, 85, 120, 78, 600 })
            {
                EtgMultiplayerPlugin plugin = Fresh(true, 2);
                PickupObject pickup = AddPickup(id);
                GameObject ghost = AddGhost(plugin, 9, 1);
                ConsumablePickupVfxKind kind = id == 120 ? ConsumablePickupVfxKind.Armor
                    : id == 78 || id == 600 ? ConsumablePickupVfxKind.Ammo : ConsumablePickupVfxKind.Healing;
                plugin.HandleConsumablePickupVfx(Packet(1, kind, (ushort)id, 10));
                GameObject prefab = kind == ConsumablePickupVfxKind.Ammo ? ((AmmoPickup)pickup).pickupVFX
                    : kind == ConsumablePickupVfxKind.Healing ? ((HealthPickup)pickup).healVFX : ((HealthPickup)pickup).armorVFX;
                Check(SpawnManager.spawned.Count == 1 && SpawnManager.lastPrefab == prefab && SpawnManager.lastIgnoresPools,
                    "presentation-resource-" + id);
                if (SpawnManager.spawned.Count == 0) continue;
                GameObject spawned = SpawnManager.spawned[0];
                Check(spawned.transform.parent == ghost.transform && spawned.sprite.HeightOffGround == 0.2f
                    && ghost.sprite.attachments == 1, "presentation-attachment-" + id);
                Check(spawned.sprite.lastAnchor == tk2dBaseSprite.Anchor.MiddleCenter
                    && spawned.sprite.placedAt.x == 3.33f && spawned.sprite.placedAt.y == 4.47f,
                    "presentation-middle-center-" + id);
                Check(spawned.transform.localPosition.x == 2.3125f && spawned.transform.localPosition.y == 2.4375f,
                    "presentation-original-quantisation-" + id);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                Check(player.health == 2f && player.armor == 0 && player.ammo == 1 && GameActor.calls == 0,
                    "presentation-no-pickup-or-benefit-" + id);
            }
            EtgMultiplayerPlugin absent = Fresh(true, 2);
            AddPickup(73);
            absent.HandleConsumablePickupVfx(Packet(1, ConsumablePickupVfxKind.Healing, 73, 1));
            Check(SpawnManager.spawned.Count == 0, "missing-anchor-no-object");
        }

        private static void WireCases()
        {
            byte[] good = Packet(1, ConsumablePickupVfxKind.Healing, 73, 1);
            Check(ConsumablePickupVfxWire.Valid(good, ProtocolRevision), "wire-valid");
            Check(!ConsumablePickupVfxWire.Valid(null, ProtocolRevision), "wire-null");
            Check(!ConsumablePickupVfxWire.Valid(new byte[13], ProtocolRevision), "wire-truncated");
            Check(!ConsumablePickupVfxWire.Valid(new byte[15], ProtocolRevision), "wire-trailing");
            foreach (int index in new[] { 0, 4, 5, 6, 7, 8, 12 })
            {
                byte[] invalid = (byte[])good.Clone();
                invalid[index] = index == 8 ? (byte)0 : index == 7 ? (byte)254 : (byte)255;
                Check(!ConsumablePickupVfxWire.Valid(invalid, ProtocolRevision), "wire-invalid-field-" + index);
            }
            Check(!ConsumablePickupVfxWire.Valid(Packet(1, ConsumablePickupVfxKind.Ammo, 73, 1), ProtocolRevision),
                "wire-id-kind-domain");
        }

        public static int Main()
        {
            int unexpected = 0;
            try
            {
                Fresh(false, 0).InstallConsumablePickupVfxHooks(new Harmony("etgm-572-real-product"));
                SourceCases();
                ChoiceAndRefusalCases();
                RelayCases();
                PresentationCases();
                WireCases();
            }
            catch (Exception error) { unexpected++; Console.WriteLine("UNEXPECTED " + error); }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " unexpected=" + unexpected
                + " nativeUnityExecution=false realProductInstaller=true nativeLifecycleExecuted=false");
            return failures == 0 && unexpected == 0 ? 0 : 1;
        }
    }
}
