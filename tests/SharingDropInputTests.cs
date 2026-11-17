using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace Dungeonator
{
    public sealed class RoomHandler { }
}

namespace UnityEngine
{
    public enum KeyCode { F, V }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public struct Vector2
    {
        public float x, y;
        public RoomHandler room;
        public Vector2(float horizontal, float vertical, RoomHandler currentRoom)
        { x = horizontal; y = vertical; room = currentRoom; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public RoomHandler GetAbsoluteRoom() { return room; }
        public static Vector2 operator -(Vector2 first, Vector2 second)
        { return new Vector2(first.x - second.x, first.y - second.y, first.room); }
    }
    public static class Input
    {
        public static bool held, pressed;
        public static bool GetKey(KeyCode key) { return held; }
        public static bool GetKeyDown(KeyCode key) { return pressed; }
    }
}

public enum PlayerInputState { AllInput, NoInput }
public enum ColliderType { HitBox }
public interface IPlayerInteractable { }
public sealed class tk2dBaseSprite { }
public sealed class DebrisObject { }
public class PickupObject : IPlayerInteractable
{
    private static int nextId;
    private readonly int instanceId = ++nextId;
    public readonly GameObject gameObject = new GameObject();
    public bool IsBeingSold;
    public int GetInstanceID() { return instanceId; }
}
public sealed class Gun : PickupObject
{
    public bool canDrop = true;
    public bool CanActuallyBeDropped(PlayerController player) { return canDrop; }
}
public sealed class RewardPedestal : IPlayerInteractable
{
    public bool pickedUp;
    public readonly GameObject gameObject = new GameObject();
}
public sealed class ShopItemController : IPlayerInteractable { }
public sealed class BooleanValue { public bool Value; }
public sealed class GunInventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public readonly BooleanValue GunLocked = new BooleanValue();
}
public sealed class PlayerAction { public bool IsPressed; }
public sealed class GungeonActions { public readonly PlayerAction DropGunAction = new PlayerAction(); }
public static class BraveTime { public static float DeltaTime; }
public static class Vibration
{
    public enum Time { Quick }
    public enum Strength { Medium }
}
public sealed class SpeculativeRigidbody
{
    public Vector2 center;
    public Vector2 GetUnitCenter(ColliderType collider) { return center; }
}
public partial class PlayerController
{
    public Gun CurrentGun;
    public readonly GunInventory inventory = new GunInventory();
    public readonly GungeonActions m_activeActions = new GungeonActions();
    public readonly RoomHandler CurrentRoom = new RoomHandler();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public PlayerInputState CurrentInputState = PlayerInputState.AllInput;
    public bool IsInputOverridden;
    public int dropAttempts, drops, vibrations;
    public bool WasDropped { get { return m_gunWasDropped; } }
    public float DropTimer { get { return m_dropGunTimer; } }

    public PlayerController()
    {
        inventory.AllGuns.Add(new Gun());
        inventory.AllGuns.Add(new Gun());
        inventory.AllGuns.Add(new Gun());
        CurrentGun = inventory.AllGuns[0];
        specRigidbody.center = new Vector2(0f, 0f, CurrentRoom);
    }

    public void ForceDropGun(Gun gun)
    {
        dropAttempts++;
        if (!EtgMultiplayer.EtgMultiplayerPlugin.EquipmentDropAllowedPrefix(gun)) return;
        drops++;
        inventory.AllGuns.Remove(gun);
        CurrentGun = inventory.AllGuns.Count > 0 ? inventory.AllGuns[0] : null;
    }

    private void DoVibration(Vibration.Time duration, Vibration.Strength strength) { vibrations++; }
}
public sealed class GameManager
{
    public static bool HasInstance = true, IsBossIntro;
    public static GameManager Instance = new GameManager();
    public bool IsPaused;
    public readonly PlayerController PrimaryPlayer = new PlayerController();
}
public static class ArkController { public static bool IsResettingPlayers; }
public sealed class ConfigEntry<ValueType> { public ValueType Value; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private sealed class PickupState { }
        private sealed class RainbowLootGroup { }
        private ConfigEntry<KeyCode> cfgShareKey;
        private bool sessionStarted = true, droppingGunSoulIntoPile, localDowned, settlementPending,
            settlementFinalized, CheckpointLocalBlocked, ClientRecoveryBlocked, clientBossIntro, panelOpen, IsClient;
        private bool vitalsReady = true, captureAllowed = true, persistAllowed = true, shareInReach = true;
        private bool captureThrows, persistThrows;
        private int rescueTarget = -1, mySlot = 1, npcShopPurchasing;
        private int captureCalls, persistCalls, logs;
        private readonly Guid participantId = new Guid("00000000-0000-0000-0000-000000000001");
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly List<int> shareRequests = new List<int>();
        private bool pickupHighlightManual;
        private int pickupHighlightSelection = -1;

        private bool LocalVitalsReady() { return vitalsReady; }
        private int FindLocalRescueTarget(PlayerController player) { return rescueTarget; }
        private bool PickupShareInReach(int slot, NetPickup entry) { return shareInReach; }
        private void CommitPickupSharing(NetPickup entry)
        { shareRequests.Add(entry.netId); entry.owner = Guid.Empty; entry.pendingShare = false; }
        private void SendPickupShare(NetPickup entry) { shareRequests.Add(entry.netId); }
        private static PickupState CapturePickupState(PickupObject pickup)
        {
            Instance.captureCalls++;
            if (Instance.captureThrows) throw new InvalidOperationException("fixture capture");
            return Instance.captureAllowed ? new PickupState() : null;
        }
        private bool PersistClientRecovery()
        {
            persistCalls++;
            if (persistThrows) throw new InvalidOperationException("fixture persistence");
            return persistAllowed;
        }
        private void LogBoth(string message) { logs++; }
        private string ShareKeyName() { return "F"; }
        private string DropInfoTextOwnerNote(int bucket, string key)
        { return bucket == 1 ? "共享中" : key + " 共享"; }

        private static int checks, failures;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }
        private static EtgMultiplayerPlugin Endpoint()
        {
            GameManager.HasInstance = true;
            GameManager.IsBossIntro = false;
            GameManager.Instance = new GameManager();
            ArkController.IsResettingPlayers = false;
            Input.held = Input.pressed = false;
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }
        private NetPickup Ground(int id, bool personal, float distance)
        {
            NetPickup entry = new NetPickup { netId = id, pickup = new PickupObject(),
                owner = personal ? participantId : Guid.Empty,
                position = new Vector2(distance, 0f, GameManager.Instance.PrimaryPlayer.CurrentRoom) };
            netPickupsById.Add(id, entry);
            netPickupsByObject.Add(entry.pickup.GetInstanceID(), entry);
            return entry;
        }
        private void Select(PickupObject pickup, IPlayerInteractable native)
        {
            pickupHighlightManual = true;
            pickupHighlightCandidates.Clear();
            pickupHighlightCandidates.Add(new PickupHighlightCandidate { pickup = pickup,
                sprite = new tk2dBaseSprite(), native = native });
            pickupHighlightSelection = 0;
        }
        private void Frame(bool held, bool pressed, float delta, bool nativeFirst)
        {
            Input.held = held;
            Input.pressed = pressed;
            BraveTime.DeltaTime = delta;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.m_activeActions.DropGunAction.IsPressed = held;
            if (nativeFirst) player.StepNativeDrop();
            TickPickupSharingInput();
            if (!nativeFirst) player.StepNativeDrop();
            Input.pressed = false;
        }

        private static void NonPrivateSelection(string source, bool nativeFirst)
        {
            EtgMultiplayerPlugin plugin = Endpoint();
            NetPickup nearby = plugin.Ground(1, true, 1f);
            PickupObject selected;
            IPlayerInteractable native;
            if (source == "public")
            { selected = plugin.Ground(2, false, 1.5f).pickup; native = selected; }
            else
            { selected = new PickupObject(); native = source == "shop" ? (IPlayerInteractable)new ShopItemController() : new RewardPedestal(); }
            plugin.Select(selected, native);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            string label = source + (nativeFirst ? " native-first " : " sharing-first ");
            Check(plugin.NearestPrivatePickup() == nearby && plugin.PrivatePickupToShare() == null,
                label + "nearby private does not replace manual nonshareable selection");
            Check(plugin.DropInfoShareHintText(selected) == "", label + "selected item has no share prompt");
            plugin.Frame(true, true, 0.25f, nativeFirst);
            Check(plugin.shareRequests.Count == 0 && !plugin.shareKeyConsumed,
                label + "press does not share or consume the key");
            plugin.Frame(true, false, 0.25f, nativeFirst);
            Check(player.dropAttempts == 0 && player.DropTimer == 0.5f,
                label + "exact half second does not drop");
            plugin.Frame(true, false, 0.125f, nativeFirst);
            Check(player.dropAttempts == 1 && player.drops == 1 && player.WasDropped,
                label + "long hold drops held gun through real prefix");
            Check(plugin.shareRequests.Count == 0 && nearby.owner == plugin.participantId && !plugin.shareKeyConsumed,
                label + "drop does not share nearby item or consume sharing key");
            plugin.Frame(true, false, 1f, nativeFirst);
            Check(player.dropAttempts == 1 && player.drops == 1,
                label + "native latch prevents a second held drop");
            plugin.Frame(false, false, 0.125f, nativeFirst);
            Check(!player.WasDropped && player.DropTimer == 0f && !plugin.shareKeyConsumed,
                label + "release resets native and sharing latches");
        }

        private static void PrivateSelection(bool client, bool nativeFirst)
        {
            EtgMultiplayerPlugin plugin = Endpoint();
            plugin.IsClient = client;
            NetPickup nearby = plugin.Ground(1, true, 0.75f);
            NetPickup selected = plugin.Ground(2, true, 1.5f);
            plugin.Select(selected.pickup, selected.pickup);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            string label = (client ? "client" : "host") + (nativeFirst ? " native-first " : " sharing-first ");
            Check(plugin.PrivatePickupToShare() == selected && plugin.DropInfoShareHintText(selected.pickup) == "F 共享",
                label + "manual private selection and prompt agree");
            plugin.Frame(true, true, 0.25f, nativeFirst);
            Check(plugin.shareRequests.Count == 1 && plugin.shareRequests[0] == 2 && plugin.shareKeyConsumed
                && nearby.owner == plugin.participantId,
                label + "press requests selected private item instead of nearest");
            Check(client ? selected.pendingShare : selected.owner == Guid.Empty,
                label + "real request preserves client pending or host publication path");
            selected.owner = Guid.Empty;
            selected.pendingShare = false;
            plugin.Frame(true, false, 0.25f, nativeFirst);
            Check(player.dropAttempts == 0 && player.DropTimer == 0.5f,
                label + "native threshold remains strictly greater than half second");
            plugin.Frame(true, false, 0.125f, nativeFirst);
            Check(player.dropAttempts == 1 && player.drops == 0 && player.WasDropped && plugin.shareKeyConsumed,
                label + "shared item becoming public does not permit an extra held drop");
            plugin.Frame(true, false, 1f, nativeFirst);
            Check(player.dropAttempts == 1 && plugin.shareRequests.Count == 1,
                label + "continuous hold neither retries native drop nor shares twice");
            plugin.Frame(false, false, 0.125f, nativeFirst);
            Check(!plugin.shareKeyConsumed && !player.WasDropped && player.DropTimer == 0f,
                label + "release clears both latches after sharing");
            plugin.Frame(true, true, 0.25f, nativeFirst);
            plugin.Frame(true, false, 0.25f, nativeFirst);
            plugin.Frame(true, false, 0.125f, nativeFirst);
            Check(player.dropAttempts == 2 && player.drops == 1 && plugin.shareRequests.Count == 1,
                label + "new hold drops while selected item is public and another private remains");
        }

        private static void AutomaticSelection(bool nativeFirst)
        {
            EtgMultiplayerPlugin plugin = Endpoint();
            NetPickup nearest = plugin.Ground(1, true, 0.75f);
            NetPickup farther = plugin.Ground(2, true, 2f);
            NetPickup shown = plugin.Ground(3, false, 0.25f);
            plugin.Select(shown.pickup, shown.pickup);
            plugin.pickupHighlightManual = false;
            string label = nativeFirst ? "automatic native-first " : "automatic sharing-first ";
            Check(plugin.PrivatePickupToShare() == nearest, label + "uses nearest private despite displayed public item");
            plugin.Frame(true, true, 0.25f, nativeFirst);
            plugin.Frame(true, false, 0.375f, nativeFirst);
            Check(plugin.shareRequests.Count == 1 && plugin.shareRequests[0] == nearest.netId
                && farther.owner == plugin.participantId && GameManager.Instance.PrimaryPlayer.drops == 0,
                label + "shares nearest private and blocks same hold drop");
            plugin.Frame(false, false, 0.125f, nativeFirst);
            Check(!plugin.shareKeyConsumed, label + "release resets consumption");
            plugin.Frame(true, true, 0.125f, nativeFirst);
            Check(plugin.shareRequests.Count == 2 && plugin.shareRequests[1] == farther.netId,
                label + "next press shares next nearest private");
        }

        private static void PrefixGates()
        {
            EtgMultiplayerPlugin plugin = Endpoint();
            Gun gun = GameManager.Instance.PrimaryPlayer.CurrentGun;
            Input.held = true;
            plugin.Ground(1, true, 1f);
            Instance = null;
            Check(EquipmentDropAllowedPrefix(gun), "missing plugin keeps native drop");
            Instance = plugin;
            plugin.sessionStarted = false;
            Check(EquipmentDropAllowedPrefix(gun) && plugin.captureCalls == 0,
                "no session bypasses sharing capture and persistence");
            plugin.sessionStarted = true;
            Check(EquipmentDropAllowedPrefix(null) && plugin.captureCalls == 0, "null pickup remains an early allow");
            ArkController.IsResettingPlayers = true;
            plugin.localDowned = true;
            Check(EquipmentDropAllowedPrefix(gun) && plugin.captureCalls == 0, "Ark reset retains early allow");
            ArkController.IsResettingPlayers = false;
            plugin.droppingGunSoulIntoPile = true;
            Check(EquipmentDropAllowedPrefix(gun) && plugin.captureCalls == 0, "gun soul pile retains early allow");
            plugin.droppingGunSoulIntoPile = false;
            Check(!EquipmentDropAllowedPrefix(gun) && plugin.captureCalls == 0, "downed drop remains blocked");
            plugin.localDowned = false;
            plugin.settlementPending = true;
            Check(!EquipmentDropAllowedPrefix(gun), "pending settlement remains blocked");
            plugin.settlementPending = false;
            plugin.settlementFinalized = true;
            Check(!EquipmentDropAllowedPrefix(gun), "final settlement remains blocked");
            plugin.settlementFinalized = false;
            plugin.CheckpointLocalBlocked = true;
            Check(!EquipmentDropAllowedPrefix(gun), "checkpoint drop remains blocked");
            plugin.CheckpointLocalBlocked = false;
            plugin.shareKeyConsumed = true;
            Check(EquipmentDropAllowedPrefix(new PickupObject()) && plugin.captureCalls == 1 && plugin.persistCalls == 1,
                "non gun retains capture and persistence even while F is consumed");
            Input.held = false;
            Check(EquipmentDropAllowedPrefix(gun) && plugin.captureCalls == 2,
                "released sharing key does not block gun drop");
            plugin.ClientRecoveryBlocked = true;
            Check(!EquipmentDropAllowedPrefix(gun) && plugin.captureCalls == 2, "client recovery blocks before capture");
            plugin.ClientRecoveryBlocked = false;
            plugin.captureAllowed = false;
            Check(!EquipmentDropAllowedPrefix(gun) && plugin.persistCalls == 2, "failed capture does not persist or drop");
            plugin.captureAllowed = true;
            plugin.persistAllowed = false;
            Check(!EquipmentDropAllowedPrefix(gun), "failed persistence keeps equipment");
            plugin.npcShopPurchasing = 1;
            int persistsBefore = plugin.persistCalls;
            Check(EquipmentDropAllowedPrefix(gun) && plugin.persistCalls == persistsBefore,
                "NPC purchase retains persistence bypass");
            plugin.npcShopPurchasing = 0;
            plugin.captureThrows = true;
            Check(!EquipmentDropAllowedPrefix(gun) && plugin.logs == 1, "capture exception retains existing logged refusal");
            plugin.captureThrows = false;
            plugin.persistThrows = true;
            Check(!EquipmentDropAllowedPrefix(gun) && plugin.logs == 2, "persistence exception retains existing logged refusal");
        }

        private static void SelectionAndNativeGates()
        {
            EtgMultiplayerPlugin plugin = Endpoint();
            NetPickup selected = plugin.Ground(1, true, 1f);
            plugin.Select(selected.pickup, selected.pickup);
            Input.held = Input.pressed = true;
            GameManager.Instance.IsPaused = true;
            plugin.TickPickupSharingInput();
            Check(plugin.PrivatePickupToShare() == null && plugin.shareRequests.Count == 0 && !plugin.shareKeyConsumed,
                "paused sharing does not consume F");
            GameManager.Instance.IsPaused = false;
            plugin.vitalsReady = false;
            Check(plugin.PrivatePickupToShare() == null, "vitals readiness still gates sharing");
            plugin.vitalsReady = true;
            plugin.rescueTarget = 1;
            Check(plugin.PrivatePickupToShare() == null, "rescue priority still gates sharing");
            plugin.rescueTarget = -1;
            selected.claimed = true;
            Check(plugin.PrivatePickupToShare() == null, "claimed manual item remains ineligible");
            selected.claimed = false;
            selected.pendingClaim = true;
            Check(plugin.PrivatePickupToShare() == null, "pending claim remains ineligible");
            selected.pendingClaim = false;
            selected.position.room = new RoomHandler();
            Check(plugin.PrivatePickupToShare() == null, "manual sharing retains same room check");
            selected.position.room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
            selected.pickup.gameObject.activeInHierarchy = false;
            Check(plugin.PrivatePickupToShare() == null, "inactive manual pickup remains ineligible");

            foreach (string gate in new string[] { "one gun", "locked", "undroppable", "missing gun" })
            {
                plugin = Endpoint();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (gate == "one gun") player.inventory.AllGuns.RemoveRange(1, 2);
                else if (gate == "locked") player.inventory.GunLocked.Value = true;
                else if (gate == "undroppable") player.CurrentGun.canDrop = false;
                else player.CurrentGun = null;
                plugin.Frame(true, true, 0.75f, false);
                Check(player.dropAttempts == 0 && !player.WasDropped, "native " + gate + " eligibility remains intact");
            }
        }

        public static int RunSharingDropInputTests()
        {
            foreach (bool nativeFirst in new bool[] { false, true })
            {
                foreach (string source in new string[] { "public", "shop", "pedestal" })
                    NonPrivateSelection(source, nativeFirst);
                PrivateSelection(false, nativeFirst);
                PrivateSelection(true, nativeFirst);
                AutomaticSelection(nativeFirst);
            }
            PrefixGates();
            SelectionAndNativeGates();
            Console.WriteLine("SHARING_DROP_INPUT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class SharingDropInputTests
{
    public static int Main()
    {
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunSharingDropInputTests(); }
        catch (Exception error) { Console.WriteLine("ERROR " + error); return 2; }
    }
}
