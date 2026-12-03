using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

// Native behavior below is an explicit, controllable fixture, not a Unity acceptance oracle.
namespace UnityEngine
{
    public class Object
    {
        internal static readonly List<Object> objects = new List<Object>();
        internal static int discoveryCalls;
        public bool destroyed;
        public Object() { objects.Add(this); }
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            discoveryCalls++;
            List<T> result = new List<T>();
            foreach (Object value in objects) if (value is T && !value.destroyed) result.Add((T)value);
            return result.ToArray();
        }
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed, bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
    }
    public class Transform
    {
        public Vector3 position = new Vector3(10, 10, 0), localPosition;
        public GameObject gameObject;
        private Transform parentValue;
        public Transform parent
        {
            get { return parentValue; }
            set { parentValue = value; localPosition = value == null ? position : position - value.position; }
        }
    }
    public class Renderer { public bool enabled = true; }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object { return Object.FindObjectsOfType<T>(); }
    }
    public sealed class Scene
    {
        public bool isLoaded = true;
        public bool IsValid() { return true; }
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } set { gameObject.transform = value; } }
        public Renderer renderer = new Renderer();
        public readonly List<IEnumerator> coroutines = new List<IEnumerator>();
        public void StartCoroutine(IEnumerator routine)
        {
            if (routine.MoveNext()) coroutines.Add(routine);
        }
        public void AdvanceCoroutines()
        {
            foreach (IEnumerator routine in new List<IEnumerator>(coroutines))
                if (!routine.MoveNext()) coroutines.Remove(routine);
        }
    }
    public class WaitForSeconds
    {
        public readonly float seconds;
        public WaitForSeconds(float seconds) { this.seconds = seconds; }
    }
    public class ParticleSystem { public int plays; public void Play() { plays++; } }
    public class GameObject : Object
    {
        public readonly Scene scene = new Scene();
        public bool activeInHierarchy { get { return activeSelf; } }
        public Transform transform = new Transform();
        public tk2dBaseSprite sprite;
        public bool activeSelf;
        public int activations;
        public readonly ParticleSystem particles = new ParticleSystem();
        public GameObject() { transform.gameObject = this; }
        public void SetActive(bool value) { activeSelf = value; if (value) activations++; }
        public T GetComponent<T>() where T : class { return (sprite as T) ?? (particles as T); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class { return GetComponent<T>(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 p) { return new Vector2(p.x, p.y); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public static class Time { public static float unscaledTime; }
    public static class Random
    {
        public static float nextValue = 1f;
        public static int reads;
        public static float value { [MethodImpl(MethodImplOptions.NoInlining)] get { reads++; return nextValue; } }
    }
    public static class Mathf
    {
        public static int RoundToInt(float x) { return (int)Math.Round(x); }
        public static int Max(int a, int b) { return Math.Max(a, b); }
    }
}
namespace Dungeonator
{
    public class CellArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public CellArea area = new CellArea();
        public readonly HashSet<object> interactables = new HashSet<object>();
        public Action onRegister;
        public void RegisterInteractable(object target)
        {
            interactables.Add(target);
            if (onRegister != null) onRegister();
        }
        public void DeregisterInteractable(object target) { interactables.Remove(target); }
    }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public static explicit operator Vector2(IntVector2 p) { return new Vector2(p.x, p.y); }
}
public static class RoomLookup
{
    public static RoomHandler room;
    public static RoomHandler GetAbsoluteRoom(this Vector2 position) { return room; }
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return room; }
}
public class Gun
{
    public int PickupObjectId = 1;
    public bool droppable = true;
    public bool CanActuallyBeDropped(PlayerController player) { return droppable; }
}
public class PlayerController : Component
{
    public Gun CurrentGun = new Gun();
    public int currency = 100;
    public int destroyedGuns;
    public readonly List<int> awardedGuns = new List<int>();
    public RoomHandler CurrentRoom { get { return RoomLookup.room; } }
}
public class PlayerStats { public enum StatType { Health, Curse, Damage } }
public class StatModifier { public PlayerStats.StatType statToBoost; }
public class ShrineCost
{
    public enum CostType { MONEY, HEALTH, ARMOR, BLANK, KEY, CURRENT_GUN, BEATEN_GAME, STATS, MONEY_PER_CURSE, SPECIFIC_ITEM }
    public CostType costType;
    public StatModifier[] statMods;
}
public class ShrineBenefit
{
    public enum BenefitType
    {
        MONEY, HEALTH, ARMOR, BLANK, KEY, AMMO_PERCENTAGE, STATS, CLEANSE_CURSE,
        SPAWN_CHEST, SPECIFIC_ITEM, COMPANION, BLOODTHIRST
    }
    public BenefitType benefitType;
    public StatModifier[] statMods;
}
public class tk2dSpriteAnimator
{
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
    public T GetComponent<T>() where T : class { return renderer as T; }
}
public static class GlassPrayerGeometry
{
    public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, 0); }
    public static Vector3 QuantizeFloor(this Vector3 value, float quantum)
    {
        return new Vector3((float)Math.Floor(value.x / quantum) * quantum,
            (float)Math.Floor(value.y / quantum) * quantum, (float)Math.Floor(value.z / quantum) * quantum);
    }
}
public class tk2dBaseSprite
{
    public enum Anchor { MiddleCenter, LowerCenter }
    public Transform transform;
    public Vector2 WorldCenter;
    public Vector3 placedAt;
    public Anchor placedAnchor;
    public float HeightOffGround;
    public int attachments;
    public tk2dBaseSprite attached;
    public void PlaceAtPositionByAnchor(Vector3 position, Anchor anchor)
    {
        placedAt = transform.position = position;
        placedAnchor = anchor;
    }
    public void AttachRenderer(tk2dBaseSprite sprite) { attachments++; attached = sprite; }
}
public static class SpawnManager
{
    public static readonly List<GameObject> prefabs = new List<GameObject>(), effects = new List<GameObject>();
    public static GameObject SpawnVFX(GameObject prefab)
    {
        GameObject effect = new GameObject();
        effect.sprite = new tk2dBaseSprite { transform = effect.transform };
        prefabs.Add(prefab); effects.Add(effect);
        NativeFixture.feedbackEvents.Add("prayer");
        return effect;
    }
}
public static class AkSoundEngine
{
    public static readonly List<string> events = new List<string>();
    public static readonly List<GameObject> emitters = new List<GameObject>();
    public static uint PostEvent(string name, GameObject emitter)
    {
        events.Add(name); emitters.Add(emitter); NativeFixture.feedbackEvents.Add(name);
        return 1;
    }
}
public static class NativeFixture
{
    public static int attempts, completed, spawns, nativeCostChecks;
    public static readonly List<IntVector2> spawnCells = new List<IntVector2>();
    public static readonly List<Chest> createdChests = new List<Chest>();
    public static readonly List<string> feedbackEvents = new List<string>();
    public static bool throwEffect, spawnChest, costsAllowed = true, nativeCostsAllowed = true;
    public static Action effectCallback, costCallback, spawnCallback;
    public static void Effect(Component shrine, PlayerController player, bool blank)
    {
        attempts++;
        if (!blank) player.currency--;
        if (effectCallback != null) effectCallback();
        if (throwEffect) throw new InvalidOperationException("fixture native partial failure");
        if (spawnChest) GameManager.Instance.RewardManager.SpawnTotallyRandomChest(new IntVector2(12, 13));
        completed++;
    }
    public static void Reset()
    {
        attempts = completed = spawns = nativeCostChecks = 0;
        spawnCells.Clear(); createdChests.Clear(); feedbackEvents.Clear();
        SpawnManager.prefabs.Clear(); SpawnManager.effects.Clear(); AkSoundEngine.events.Clear(); AkSoundEngine.emitters.Clear();
        throwEffect = spawnChest = false; costsAllowed = nativeCostsAllowed = true;
        effectCallback = costCallback = spawnCallback = null;
    }
}
public class ShrineController : Component
{
    private int m_useCount;
    private RoomHandler m_parentRoom = RoomLookup.room;
    public bool takesCurrentGun;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DoShrineEffect(PlayerController player)
    {
        if (takesCurrentGun && (player.CurrentGun == null || !player.CurrentGun.CanActuallyBeDropped(player)))
        {
            m_useCount--;
            m_parentRoom.RegisterInteractable(this);
            return;
        }
        NativeFixture.Effect(this, player, false);
    }
    private void GetRidOfMinimapIcon() { }
    private IEnumerator HandleShrineConversation(PlayerController player)
    {
        DoShrineEffect(player);
        yield break;
    }
    public void Accept(PlayerController player)
    {
        m_useCount++;
        m_parentRoom.DeregisterInteractable(this);
        IEnumerator routine = HandleShrineConversation(player);
        while (routine.MoveNext()) { }
    }
}
public class AdvancedShrineController : Component
{
    private int m_useCount, m_totalUseCount;
    public bool IsBlankShrine, IsRNGShrine, IsHealthArmorSwapShrine, IsJunkShrine, IsBloodShrine,
        IsGlassShrine, IsCleanseShrine, IsLegendaryHeroShrine, IncrementMoneyCostEachUse, CanBeReused;
    public bool ShattersOnUse;
    public Component ShatterSpriteDisable = new Component();
    public GameObject ShatterSystem = new GameObject();
    public GameObject onPlayerVFX;
    public Vector3 playerVFXOffset;
    public int minimapRemovals;
    public List<ShrineCost> Costs = new List<ShrineCost>();
    public List<ShrineBenefit> Benefits = new List<ShrineBenefit>();
    private bool CheckCosts(PlayerController player)
    {
        if (NativeFixture.costCallback != null) NativeFixture.costCallback();
        return NativeFixture.costsAllowed;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool CheckAndApplyCosts(PlayerController player)
    {
        NativeFixture.nativeCostChecks++;
        return CheckCosts(player) && NativeFixture.nativeCostsAllowed;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DoShrineEffect(PlayerController player)
    {
        if (!IsRNGShrine && !IsLegendaryHeroShrine && !IsHealthArmorSwapShrine && !CheckAndApplyCosts(player))
        {
            ResetForReuse();
            return;
        }
        NativeFixture.Effect(this, player, false);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnBlank() { NativeFixture.Effect(this, GameManager.Instance.PrimaryPlayer, true); }
    private void GetRidOfMinimapIcon() { minimapRemovals++; }
    private void ResetForReuse() { m_useCount--; }
    private IEnumerator HandleShrineConversation(PlayerController player)
    {
        DoShrineEffect(player);
        m_totalUseCount++;
        if (IsLegendaryHeroShrine && m_totalUseCount >= 2) CanBeReused = false;
        if (CanBeReused) ResetForReuse();
        yield break;
    }
    public void Accept(PlayerController player)
    {
        m_useCount++;
        IEnumerator routine = HandleShrineConversation(player);
        while (routine.MoveNext()) { }
    }
}
public class BeholsterShrineController : Component
{
    private int m_useCount;
    public int Gun01ID = 1, Gun02ID = 2, Gun03ID = 3, Gun04ID = 4, Gun05ID = 5, Gun06ID = 6;
    public byte visibleMask;
    public int completionSounds;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool NeedsGun(int id)
    {
        return id >= 1 && id <= 6 && !GameStatsManager.Instance.GetFlag((GungeonFlags)(id - 1));
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool CheckCanBeUsed(PlayerController player)
    {
        if (player == null || player.CurrentGun == null || m_useCount > 10) return false;
        int id = player.CurrentGun.PickupObjectId;
        return NeedsGun(id);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void UpdateSpriteVisibility()
    {
        visibleMask = 0;
        for (int slot = 0; slot < 6; slot++)
            if (GameStatsManager.Instance.GetFlag((GungeonFlags)slot)) visibleMask |= (byte)(1 << slot);
    }
    private void SetFlagForID(int id)
    {
        GameStatsManager.Instance.SetFlag((GungeonFlags)(id - 1), true);
        UpdateSpriteVisibility();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DoShrineEffect(PlayerController player)
    {
        NativeFixture.attempts++;
        SetFlagForID(player.CurrentGun.PickupObjectId);
        int count = 0;
        for (int slot = 0; slot < 6; slot++)
            if (GameStatsManager.Instance.GetFlag((GungeonFlags)slot)) count++;
        if (count == 6)
        {
            for (int slot = 1; slot <= 6; slot++) player.awardedGuns.Add(slot);
            StartCoroutine(HandleShrineCompletionVisuals());
            m_useCount = 100;
        }
        else
        {
            player.destroyedGuns++;
            player.CurrentGun = null;
        }
        NativeFixture.completed++;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private IEnumerator HandleShrineCompletionVisuals()
    {
        completionSounds++;
        yield return new WaitForSeconds(0.5f);
        for (int slot = 0; slot < 6; slot++)
        {
            GameStatsManager.Instance.SetFlag((GungeonFlags)slot, false);
            UpdateSpriteVisibility();
            if (slot < 5) yield return new WaitForSeconds(0.2f);
        }
    }
    private void ResetForReuse() { m_useCount--; }
    private IEnumerator HandleShrineConversation(PlayerController player)
    {
        DoShrineEffect(player);
        ResetForReuse();
        yield break;
    }
    public void Accept(PlayerController player)
    {
        m_useCount++;
        IEnumerator routine = HandleShrineConversation(player);
        while (routine.MoveNext()) { }
    }
}
public class ChallengeShrineController : Component
{
    private int m_useCount;
    private RoomHandler m_parentRoom = RoomLookup.room;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DoShrineEffect(PlayerController player) { NativeFixture.Effect(this, player, false); }
    private void GetRidOfMinimapIcon() { }
    private IEnumerator HandleShrineConversation(PlayerController player)
    {
        DoShrineEffect(player);
        yield break;
    }
    public void Accept(PlayerController player)
    {
        m_useCount++;
        m_parentRoom.DeregisterInteractable(this);
        IEnumerator routine = HandleShrineConversation(player);
        while (routine.MoveNext()) { }
    }
}
public class FoyerAlternateGunShrineController : Component { }
public class GenericLootTable { }
public class LootData
{
    public GenericLootTable lootTable;
    public bool canDropMultipleItems;
    public List<GenericLootTable> overrideItemLootTables;
}
public class Chest : Component
{
    public enum GeneralChestType { UNSPECIFIED, WEAPON, ITEM }
    public enum SpecialChestIdentifier { NORMAL, RAT, SECRET_RAINBOW }
    public GeneralChestType ChestType;
    public SpecialChestIdentifier ChestIdentifier;
    public LootData lootTable = new LootData();
    public bool IsRainbowChest, IsLocked = true, IsLockBroken, IsSealed, PreventFuse;
    private bool m_isMimic, m_isGlitchChest;
    public bool IsMimic { get { return m_isMimic; } }
    public bool IsGlitched { get { return m_isGlitchChest; } }
    public tk2dSpriteAnimator LockAnimator = new tk2dSpriteAnimator();
    public byte prefabKind;
    public int initializations;
    public void RegisterChestOnMinimap(RoomHandler room) { }
    public void BecomeRainbowChest()
    {
        IsRainbowChest = true;
        lootTable.canDropMultipleItems = true;
        lootTable.overrideItemLootTables = new List<GenericLootTable> { GameManager.Instance.RewardManager.GunsLootTable };
        if (ChestIdentifier != SpecialChestIdentifier.SECRET_RAINBOW) { IsLocked = false; LockAnimator = null; }
    }
    public void BecomeGlitchChest() { m_isGlitchChest = true; }
    private IEnumerator MimicIdleAnimCR() { yield return null; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Initialize()
    {
        initializations++;
        float roll = UnityEngine.Random.value;
        if (IsRainbowChest || roll < 0.1f) BecomeRainbowChest();
        else if (roll < 0.2f) BecomeGlitchChest();
        else if (roll < 0.3f) m_isMimic = true;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Chest Spawn(Chest chestPrefab, Vector3 basePosition, RoomHandler room, bool ForceNoMimic = false)
    {
        NativeFixture.spawns++;
        NativeFixture.spawnCells.Add(new IntVector2((int)basePosition.x, (int)basePosition.y));
        if (NativeFixture.spawnCallback != null) NativeFixture.spawnCallback();
        Chest chest = new Chest { prefabKind = chestPrefab.prefabKind, IsRainbowChest = chestPrefab.IsRainbowChest,
            ChestIdentifier = chestPrefab.ChestIdentifier, IsLocked = chestPrefab.IsLocked,
            IsLockBroken = chestPrefab.IsLockBroken, IsSealed = chestPrefab.IsSealed, PreventFuse = chestPrefab.PreventFuse };
        chest.transform.position = basePosition;
        chest.Initialize();
        NativeFixture.createdChests.Add(chest);
        return chest;
    }
}
public class RewardManager
{
    public readonly Chest D_Chest = new Chest { prefabKind = 1 }, C_Chest = new Chest { prefabKind = 2 },
        B_Chest = new Chest { prefabKind = 3 }, A_Chest = new Chest { prefabKind = 4 }, S_Chest = new Chest { prefabKind = 5 },
        Rainbow_Chest = new Chest { prefabKind = 6, IsRainbowChest = true }, Synergy_Chest = new Chest { prefabKind = 7 };
    public readonly GenericLootTable GunsLootTable = new GenericLootTable(), ItemsLootTable = new GenericLootTable();
    public byte nextPrefab = 1;
    public bool nextGun = true;
    public int rngCalls, rewardCalls, roomClearCalls;
    private Chest Spawn(IntVector2 position)
    {
        Chest prefab = new Chest[] { D_Chest, C_Chest, B_Chest, A_Chest, S_Chest, Rainbow_Chest, Synergy_Chest }[nextPrefab - 1];
        Chest chest = Chest.Spawn(prefab, new Vector3(position.x, position.y, 0), RoomLookup.room);
        chest.lootTable.lootTable = nextGun ? GunsLootTable : ItemsLootTable;
        if (chest.lootTable.canDropMultipleItems) chest.lootTable.overrideItemLootTables[0] = chest.lootTable.lootTable;
        return chest;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Chest SpawnTotallyRandomChest(IntVector2 position) { rngCalls++; return Spawn(position); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Chest SpawnRewardChestAt(IntVector2 position) { rewardCalls++; return Spawn(position); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Chest SpawnRoomClearChestAt(IntVector2 position) { roomClearCalls++; return Spawn(position); }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public UnityEngine.Object Dungeon = new UnityEngine.Object();
    public RewardManager RewardManager = new RewardManager();
}
public enum GungeonFlags
{
    SHRINE_BEHOLSTER_GUN_01, SHRINE_BEHOLSTER_GUN_02, SHRINE_BEHOLSTER_GUN_03,
    SHRINE_BEHOLSTER_GUN_04, SHRINE_BEHOLSTER_GUN_05, SHRINE_BEHOLSTER_GUN_06
}
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly HashSet<GungeonFlags> m_flags = new HashSet<GungeonFlags>();
    public int writes;
    public bool GetFlag(GungeonFlags flag) { return m_flags.Contains(flag); }
    public void SetFlag(GungeonFlags flag, bool value)
    {
        writes++;
        if (value) m_flags.Add(flag); else m_flags.Remove(flag);
    }
}
namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int value;
        public bool IsValid { get { return value > 0; } }
        public bool Equals(PeerHandle other) { return value == other.value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return value; }
    }
    public enum SendResult { Sent = 0, Dropped = 1, Failed = 2, BufferConsumed = 3,
        WouldBlock = 4, NotConnected = 5, InvalidPacket = 6 }
    public sealed class CheckpointNativeContext { public ShrineMeta shrine; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private const int MaxPeers = 3;
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted, TransportReady = true, ClientRecoveryBlocked;
        private byte mySlot;
        private int myFloor = 1, hostFloorCounter = 1;
        private uint sessionEpoch = 1, currentEnvelopeBinding, binding = 11;
        private Guid wireSessionId = Guid.NewGuid(), participantId = Guid.NewGuid();
        private PeerHandle manualPeer = new PeerHandle { value = 1 };
        private bool HasManualPeer { get { return manualPeer.IsValid; } }
        private CheckpointNativeContext checkpointGenerationContext;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private sealed partial class Peer
        {
            public int assignedSlot;
            public PeerHandle handle;
            public Guid participantId = Guid.NewGuid();
            public uint originBinding, connectionGeneration = 1;
            public bool hasPos = true, recoveryRequired, transportRecoveryPending;
            public Vector3 netPos = new Vector3(10, 10, 0);
            public float poseUpdatedAt = 100;
        }
        private sealed class SentPacket { public byte[] packet; public PeerHandle target; public bool broadcast; }
        private readonly List<SentPacket> sent = new List<SentPacket>();
        private readonly List<SentPacket> sendAttempts = new List<SentPacket>();
        private Action sendCallback;
        private SendResult sendResult = SendResult.Sent;
        private Func<byte[], PeerHandle, SendResult> chooseSendResult;
        private uint LocalOriginBinding() { return binding; }
        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer;
            return null;
        }
#if SHRINE_BODY_CACHE
        private static tk2dBaseSprite FindBodySprite(GameObject ghost) { return ghost == null ? null : ghost.sprite; }
        private static tk2dSpriteAnimator FindBodyAnimator(GameObject ghost) { return null; }
#else
        private tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { return ghost == null ? null : ghost.sprite; }
#endif
        private int shrineIdentityAdmissionReads;
#if !SHRINE_IDENTITY_PROBE
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private bool RemoteIdentityAdmitted(int slot, uint origin, Peer peer)
        {
            shrineIdentityAdmissionReads++;
            Peer current;
            return peer != null && remotePlayers.TryGetValue(slot, out current)
                && ReferenceEquals(current, peer) && current.originBinding == origin;
        }
#endif
        private void LogBoth(string message) { }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sent.Add(new SentPacket { packet = (byte[])packet.Clone(), target = target });
            Action callback = sendCallback;
            if (callback != null) callback();
        }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)
        {
            sendAttempts.Add(new SentPacket { packet = (byte[])packet.Clone(), target = target });
            SendResult result = chooseSendResult == null ? sendResult : chooseSendResult(packet, target);
            if (result == SendResult.Sent) SendWorldPacket(packet, target);
            return result;
        }
        private bool BroadcastWorldPacket(byte[] packet)
        {
            sent.Add(new SentPacket { packet = (byte[])packet.Clone(), broadcast = true });
            Action callback = sendCallback;
            if (callback != null) callback();
            return true;
        }
        private static int checks, failures;
        private static void Check(bool value, string detail)
        {
            if (!value) throw new InvalidOperationException(detail);
        }
        private static void Case(string name, Action run)
        {
            checks++;
            try { run(); Console.WriteLine("PASS " + name); }
            catch (Exception error)
            {
                failures++;
                Exception cause = error is TargetInvocationException ? error.InnerException : error;
                Console.WriteLine("FAIL " + name + " :: " + cause.GetType().Name + ": " + cause.Message);
            }
        }
        private static void Set(object value, string field, object replacement)
        {
            FieldInfo info = AccessTools.Field(value.GetType(), field);
            Check(info != null, "missing field " + field);
            info.SetValue(value, replacement);
        }
        private static void CheckRetiredShrineAudience(EtgMultiplayerPlugin plugin)
        {
            foreach (ShrineDelivery delivery in plugin.shrineDeliveries.Values)
                if (delivery.outcome != null)
                    foreach (ShrineDeliveryTarget target in delivery.targets)
                        Check(!plugin.ShrineDeliveryTargetCurrent(target), "original transaction target was rebound");
            bool snapshot = false;
            foreach (ShrineReplayEntry entry in plugin.replayedShrineOutcomes.Values)
                foreach (ShrineDeliveryTarget target in entry.chestTargets)
                {
                    snapshot = true;
                    Check(plugin.ShrineDeliveryTargetCurrent(target), "world snapshot retained stale identity");
                }
            Check(snapshot, "new admitted identity did not receive the world chest snapshot");
        }
        private static object Get(object value, string field)
        {
            FieldInfo info = AccessTools.Field(value.GetType(), field);
            return info == null ? null : info.GetValue(value);
        }
        private static ShrineUseRequest Request(int id, uint txn, int slot, uint origin)
        {
            object value = new ShrineUseRequest { shrineId = id, txn = txn, requesterSlot = slot,
                known = true, inRange = true, reusable = true };
            FieldInfo field = AccessTools.Field(typeof(ShrineUseRequest), "requesterBinding");
            if (field != null) field.SetValue(value, origin);
            return (ShrineUseRequest)value;
        }
        private static EtgMultiplayerPlugin Fresh(bool client)
        {
            UnityEngine.Object.objects.Clear(); NativeFixture.Reset();
            RoomLookup.room = new RoomHandler();
            GameManager.Instance = new GameManager(); GameStatsManager.Instance = new GameStatsManager();
            Time.unscaledTime = 100;
            UnityEngine.Random.nextValue = 1f;
            UnityEngine.Random.reads = 0;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin; ShrineAuthorityEnabled = true;
            plugin.IsClient = client; plugin.hosting = !client; plugin.mySlot = client ? (byte)1 : (byte)0;
            plugin.sessionStarted = true;
            Peer peer = new Peer { assignedSlot = client ? 0 : 1, handle = plugin.manualPeer,
                originBinding = client ? 10u : 12u };
            plugin.peers[peer.handle] = peer; plugin.remotePlayers[peer.assignedSlot] = peer;
            plugin.participants[peer.participantId] = peer;
            plugin.currentEnvelopeBinding = peer.originBinding;
            plugin.TrackShrineFloor();
            return plugin;
        }
        private static byte[] Use(Component shrine, int slot, uint txn, uint mode, byte flags, uint origin)
        {
            if (mode == (ShrineRules.UseOutcomeRelay | ShrineRules.UseOutcomeHostDecided))
                return ShrineRules.BuildChestResult(ProtocolRevision, (byte)slot, ShrineIdOf(shrine), txn,
                    shrine.transform.position.x, shrine.transform.position.y, (ShrineOutcome)flags, origin,
                    new ShrineChestResult { prefab = 1, lootKind = 1, flags = ShrineChestResult.Locked,
                        x = shrine.transform.position.x, y = shrine.transform.position.y,
                        stateFlags = (byte)(flags | ShrineRules.StateFlagRelayPending) });
            MethodInfo builder = AccessTools.Method(typeof(ShrineRules), "BuildUse");
            List<object> args = new List<object> { ProtocolRevision, (byte)slot, ShrineIdOf(shrine), txn,
                shrine.transform.position.x, shrine.transform.position.y, mode, flags };
            if (builder.GetParameters().Length == args.Count + 1) args.Add(origin);
            byte[] data = (byte[])builder.Invoke(null, args.ToArray());
            if (data.Length >= 32) Array.Copy(BitConverter.GetBytes(origin), 0, data, 28, 4);
            return data;
        }
        private static byte[] State(int id, uint txn, int slot, ShrineVerdict verdict, byte flags, uint origin,
            byte donationMask = 0, uint donationRevision = 0, uint donationCompletedRevision = 0)
        {
            return ShrineRules.BuildState(ProtocolRevision, 0, id, verdict, txn, (byte)slot, flags, origin,
                donationMask, donationRevision, donationCompletedRevision);
        }
        private static byte[] Completion(Component shrine, uint txn, uint origin)
        {
            byte[] packet = Use(shrine, 1, txn, ShrineRules.UseOutcomeRequested, 0, origin);
            Array.Copy(BitConverter.GetBytes(0f), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(0f), 0, packet, 20, 4);
            return packet;
        }
        private PendingShrineInteraction Pending(Component shrine)
        {
            foreach (PendingShrineInteraction pending in pendingShrineUses.Values)
                if (ReferenceEquals(pending.shrine, shrine)) return pending;
            return null;
        }
        private void Grant(PendingShrineInteraction pending, bool tick = true)
        {
            ShrineVerdict reserved = Enum.IsDefined(typeof(ShrineVerdict), (byte)3) ? (ShrineVerdict)3 : ShrineVerdict.Granted;
            HandleShrineStatePacket(State(pending.shrineId, pending.txn, mySlot, reserved, 0, binding));
            if (tick) TickShrines(0);
        }
        private void HostRequest(Component shrine, uint txn, byte flags)
        {
            Peer peer = FindPeerBySlot(1);
            HandleShrineUsePacket(Use(shrine, 1, txn, ShrineRules.UseEffectRequested, flags, peer.originBinding), peer);
            TickHostShrineUses();
        }
        private bool HasGranted()
        {
            foreach (SentPacket packet in sent)
                if (packet.packet[4] == ShrineRules.MsgState && packet.packet[12] == (byte)ShrineVerdict.Granted) return true;
            return false;
        }
        private static void Accept(Component shrine)
        {
            AccessTools.Method(shrine.GetType(), "Accept").Invoke(shrine, new object[] { GameManager.Instance.PrimaryPlayer });
        }
        private sealed class Endpoint
        {
            public EtgMultiplayerPlugin plugin;
            public Component shrine;
            public GameManager game;
            public GameStatsManager stats;
            public RoomHandler room;
            public readonly List<UnityEngine.Object> objects = new List<UnityEngine.Object>();
            public Endpoint(bool client, Func<Component> factory)
            {
                plugin = Fresh(client);
                shrine = factory();
                game = GameManager.Instance; stats = GameStatsManager.Instance; room = RoomLookup.room;
                objects.AddRange(UnityEngine.Object.objects);
            }
            public void Activate()
            {
                Instance = plugin; GameManager.Instance = game; GameStatsManager.Instance = stats; RoomLookup.room = room;
                UnityEngine.Object.objects.Clear(); UnityEngine.Object.objects.AddRange(objects);
            }
        }
        private sealed class Pair
        {
            public Endpoint client, host;
            public Pair(Func<Component> factory)
            {
                client = new Endpoint(true, factory);
                host = new Endpoint(false, factory);
                host.plugin.binding = 10; client.plugin.binding = 12;
                host.plugin.wireSessionId = client.plugin.wireSessionId;
                host.plugin.FindPeerBySlot(1).participantId = client.plugin.participantId;
                client.plugin.FindPeerBySlot(0).participantId = host.plugin.participantId;
                host.Activate(); host.plugin.TrackShrineFloor();
                client.Activate(); client.plugin.TrackShrineFloor();
            }
            public void Start()
            {
                if (client.shrine is BeholsterShrineController)
                {
                    host.Activate(); host.plugin.InitializeBeholsterRecipe();
                    client.Activate();
                    client.plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, 0,
                        ShrineVerdict.Recipe, 0, 0, 0, host.plugin.binding,
                        host.plugin.shrineLedger.beholsterDonationMask, host.plugin.shrineLedger.beholsterDonationRevision,
                        host.plugin.shrineLedger.beholsterCompletedRevision));
                }
                client.Activate();
                AdvancedShrineController blank = client.shrine as AdvancedShrineController;
                if (blank != null && blank.IsBlankShrine) blank.OnBlank(); else Accept(client.shrine);
            }
            public void Uplink()
            {
                List<SentPacket> packets = new List<SentPacket>(client.plugin.sent);
                client.plugin.sent.Clear(); host.Activate();
                foreach (SentPacket packet in packets)
                {
                    host.plugin.currentEnvelopeBinding = client.plugin.binding;
                    host.plugin.HandleShrineUsePacket(packet.packet, host.plugin.FindPeerBySlot(1));
                }
                host.plugin.TickShrines(0);
            }
            public void Downlink(bool reverse)
            {
                List<SentPacket> packets = new List<SentPacket>(host.plugin.sent);
                host.plugin.sent.Clear(); if (reverse) packets.Reverse(); client.Activate();
                foreach (SentPacket packet in packets)
                {
                    client.plugin.currentEnvelopeBinding = host.plugin.binding;
                    if (packet.packet[4] == ShrineRules.MsgState) client.plugin.HandleShrineStatePacket(packet.packet);
                    else if (packet.packet[4] == ShrineRules.MsgUse) client.plugin.HandleShrineUseRelayPacket(packet.packet);
                }
                client.plugin.TickShrines(0);
            }
            public void Finish()
            {
                for (int i = 0; i < 5; i++) { Uplink(); Downlink(false); }
            }
            public void Retry()
            {
                Time.unscaledTime += 0.4f;
                host.plugin.FindPeerBySlot(1).poseUpdatedAt = Time.unscaledTime;
                client.Activate(); client.plugin.TickShrines(0);
            }
        }
        private sealed class Trio
        {
            public Pair pair;
            public Endpoint observer;
            public Func<SentPacket, bool> dropObserver;
            public Trio()
            {
                Func<Component> factory = delegate {
                    return new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                };
                pair = new Pair(factory);
                observer = new Endpoint(true, factory);
                observer.plugin.mySlot = 2; observer.plugin.binding = 13;
                observer.plugin.wireSessionId = pair.host.plugin.wireSessionId;
                observer.plugin.FindPeerBySlot(0).participantId = pair.host.plugin.participantId;
                Peer other = new Peer { assignedSlot = 2, handle = new PeerHandle { value = 2 },
                    originBinding = 13, participantId = observer.plugin.participantId };
                pair.host.plugin.peers.Add(other.handle, other);
                pair.host.plugin.remotePlayers.Add(2, other);
                pair.host.plugin.participants.Add(other.participantId, other);
                Peer requester = new Peer { assignedSlot = 1, handle = new PeerHandle { value = 3 },
                    originBinding = 12, participantId = pair.client.plugin.participantId };
                observer.plugin.remotePlayers.Add(1, requester);
                observer.plugin.participants.Add(requester.participantId, requester);
                observer.Activate(); observer.plugin.TrackShrineFloor();
                pair.client.Activate();
            }
            public void Downlinks()
            {
                List<SentPacket> packets = new List<SentPacket>(pair.host.plugin.sent);
                pair.host.plugin.sent.Clear();
                foreach (Endpoint endpoint in new Endpoint[] { pair.client, observer })
                {
                    endpoint.Activate();
                    int target = ReferenceEquals(endpoint, observer) ? 2 : 1;
                    foreach (SentPacket packet in packets)
                    {
                        if (!packet.broadcast && packet.target.value != target) continue;
                        if (target == 2 && dropObserver != null && dropObserver(packet)) continue;
                        endpoint.plugin.currentEnvelopeBinding = pair.host.plugin.binding;
                        if (packet.packet[4] == ShrineRules.MsgState) endpoint.plugin.HandleShrineStatePacket(packet.packet);
                        else if (packet.packet[4] == ShrineRules.MsgUse) endpoint.plugin.HandleShrineUseRelayPacket(packet.packet);
                    }
                    endpoint.plugin.TickShrines(0);
                }
            }
            public void Finish(int ticks)
            {
                for (int i = 0; i < ticks; i++) { pair.Uplink(); Downlinks(); }
            }
            public void Retry(int ticks)
            {
                for (int i = 0; i < ticks; i++)
                {
                    Time.unscaledTime += 0.4f;
                    pair.host.plugin.FindPeerBySlot(1).poseUpdatedAt = Time.unscaledTime;
                    Finish(1);
                }
            }
        }
        public static int Main()
        {
            Fresh(false).InstallShrineHooks(new Harmony("etgm.shrine.transactions.fixture"));
#if SHRINE_IDENTITY_PROBE
            RunIdentityCases();
            Console.WriteLine("SHRINE-IDENTITY checks=" + checks + " failures=" + failures
                + " identity=product harmony=actual native=fixture unity=0");
#else
#if SHRINE_CHEST_SENDER_ONLY
            RunShrineChestSenderCases();
#else
            RunCases();
#if SHRINE_CHEST_RESULTS
            RunShrineChestResultCases();
#endif
#endif
            Console.WriteLine("SHRINE-TRANSACTIONS checks=" + checks + " failures=" + failures
                + " harmony=actual native=fixture unity=0");
#endif
            return failures == 0 ? 0 : 1;
        }
        private static AdvancedShrineController StandardFeedbackShrine(ShrineKind kind)
        {
            // Installed shapes: Blood/Cleanse HealingSparkles, Companion/Junk ItemPickup (offset zero),
            // FallenAngel Prayer (0,-0.5,0); resource identity/animation retirement remain native boundaries.
            AdvancedShrineController shrine = new AdvancedShrineController {
                CanBeReused = kind == ShrineKind.Cleanse || kind == ShrineKind.Junk, onPlayerVFX = new GameObject() };
            if (kind == ShrineKind.Blood || kind == ShrineKind.Companion || kind == ShrineKind.FallenAngel)
                shrine.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.STATS,
                    statMods = new StatModifier[] { new StatModifier { statToBoost = PlayerStats.StatType.Health } } });
            switch (kind)
            {
                case ShrineKind.Blood:
                    shrine.IsBloodShrine = true;
                    shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.BLOODTHIRST });
                    break;
                case ShrineKind.Cleanse:
                    shrine.IsCleanseShrine = true;
                    shrine.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.MONEY_PER_CURSE });
                    shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.CLEANSE_CURSE });
                    break;
                case ShrineKind.Companion:
                    shrine.IsJunkShrine = true;
                    shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.COMPANION });
                    break;
                case ShrineKind.Junk:
                    shrine.IsJunkShrine = true;
                    shrine.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.SPECIFIC_ITEM });
                    shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.ARMOR });
                    break;
                case ShrineKind.FallenAngel:
                    shrine.playerVFXOffset = new Vector3(0f, -0.5f, 0f);
                    shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.STATS,
                        statMods = new StatModifier[] { new StatModifier { statToBoost = PlayerStats.StatType.Damage },
                            new StatModifier { statToBoost = PlayerStats.StatType.Curse } } });
                    break;
            }
            return shrine;
        }
        private static void RunCases()
        {
            // Ported #706 cases record authored shapes/arguments and actual body-cache behavior, not native acceptance.
            Case("standard-feedback-five-authored-shapes", delegate {
                foreach (ShrineKind kind in new ShrineKind[] { ShrineKind.Blood, ShrineKind.Cleanse,
                    ShrineKind.Companion, ShrineKind.Junk, ShrineKind.FallenAngel })
                {
                    EtgMultiplayerPlugin p = Fresh(true);
                    AdvancedShrineController shrine = StandardFeedbackShrine(kind);
                    ShrineMarkers markers = p.ShrineMarkersOf(shrine);
                    Check(ShrineRules.Classify(markers) == (kind == ShrineKind.Companion ? ShrineKind.Junk : kind)
                        && shrine.IsBloodShrine == (kind == ShrineKind.Blood)
                        && shrine.IsCleanseShrine == (kind == ShrineKind.Cleanse)
                        && shrine.IsJunkShrine == (kind == ShrineKind.Junk || kind == ShrineKind.Companion)
                        && markers.hasCompanionBenefit == (kind == ShrineKind.Companion), "wrong installed shrine flags/classification");
                    GameObject ghost = new GameObject();
                    ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
                    ghost.transform.position = new Vector3(3f, 4f, 0f); p.ghosts[0] = ghost;
                    byte flags = shrine.CanBeReused ? (byte)0 : ShrineRules.StateFlagSpent;
                    int id = ShrineIdOf(shrine);
                    byte[] packet = State(id, 9, 0, ShrineVerdict.Granted, flags, 10);
                    p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                    p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                    ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                    Check(accepted.standardShrineAcceptAttempted && !accepted.ammoAcceptAttempted
                        && !accepted.reusableShrineAcceptAttempted && accepted.stateReplay.done
                        && AkSoundEngine.emitters.Count == 1 && ReferenceEquals(AkSoundEngine.emitters[0], shrine.gameObject)
                        && SpawnManager.effects.Count == 1 && ReferenceEquals(SpawnManager.prefabs[0], shrine.onPlayerVFX)
                        && String.Join(",", NativeFixture.feedbackEvents.ToArray()) == "Play_OBJ_shrine_accept_01,prayer",
                        "missing, duplicate or wrong standard feedback");
                    tk2dBaseSprite effect = SpawnManager.effects[0].sprite;
                    Check(ReferenceEquals(effect.transform.parent, ghost.transform) && effect.HeightOffGround == 0.2f
                        && ghost.sprite.attachments == 1 && ReferenceEquals(ghost.sprite.attached, effect)
                        && effect.placedAnchor == tk2dBaseSprite.Anchor.MiddleCenter
                        && effect.placedAt.x == 4f && effect.placedAt.y == 5f + shrine.playerVFXOffset.y && effect.placedAt.z == 0f
                        && effect.transform.localPosition.x == 1f && effect.transform.localPosition.y == 1f + shrine.playerVFXOffset.y
                        && effect.transform.localPosition.z == 0f, "wrong original VFX arguments");
                    Check(ShrineUseCountOf(shrine) == (shrine.CanBeReused ? 0 : 100)
                        && shrine.minimapRemovals == (shrine.CanBeReused ? 0 : 1)
                        && NativeFixture.attempts == 0 && GameStatsManager.Instance.writes == 0
                        && shrine.ShatterSpriteDisable.renderer.enabled && !shrine.ShatterSystem.activeSelf,
                        "observer repeated gameplay/personal flags or changed consumption");
                }
            });
            Case("fallen-angel-curse-not-limited-to-first-stat", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = StandardFeedbackShrine(ShrineKind.FallenAngel);
                Check(shrine.Benefits[0].statMods[0].statToBoost == PlayerStats.StatType.Damage
                    && shrine.Benefits[0].statMods[1].statToBoost == PlayerStats.StatType.Curse
                    && ShrineRules.Classify(p.ShrineMarkersOf(shrine)) == ShrineKind.FallenAngel, "later Curse missed");
                Array.Reverse(shrine.Benefits[0].statMods);
                Check(ShrineRules.Classify(p.ShrineMarkersOf(shrine)) == ShrineKind.FallenAngel, "first Curse missed");
                shrine.Benefits[0].statMods = new StatModifier[] { new StatModifier { statToBoost = PlayerStats.StatType.Damage } };
                Check(ShrineRules.Classify(p.ShrineMarkersOf(shrine)) == ShrineKind.Unknown, "non-Curse treated as Curse");
                shrine.Benefits[0].statMods = new StatModifier[0];
                Check(!p.ShrineMarkersOf(shrine).benefitIsCurse, "empty stat list classified as Curse");
                shrine.Benefits[0].statMods = null;
                Check(!p.ShrineMarkersOf(shrine).benefitIsCurse, "absent stat list classified as Curse");
            });
            Case("standard-feedback-repeat-state-before-live-body-retry", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = StandardFeedbackShrine(ShrineKind.FallenAngel);
                int id = ShrineIdOf(shrine);
                p.HandleShrineStatePacket(State(id, ShrineRepeatTxn, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                Check(NativeFixture.feedbackEvents.Count == 0 && !p.repeatedShrineStates[id].standardShrineAcceptAttempted,
                    "repeat state invented success");
                byte[] live = State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(live); p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                Check(accepted.stateDone && accepted.standardShrineAcceptAttempted && !accepted.stateReplay.attempted
                    && !accepted.stateReplay.done && !accepted.stateReplay.failed
                    && AkSoundEngine.emitters.Count == 1 && SpawnManager.effects.Count == 0,
                    "repeat swallowed live or audio waited for ghost");
                p.HandleShrineStatePacket(live); p.DrainShrineReplays();
                GameObject ghost = new GameObject(); p.ghosts[0] = ghost; p.DrainShrineReplays();
                Check(AkSoundEngine.emitters.Count == 1 && SpawnManager.effects.Count == 0
                    && !accepted.stateReplay.attempted && !accepted.stateReplay.failed, "missing body repeated sound or dropped visual");
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
#if SHRINE_BODY_CACHE
                p.DrainShrineReplays();
                Check(!accepted.stateReplay.attempted && !accepted.stateReplay.done && !accepted.stateReplay.failed
                    && SpawnManager.effects.Count == 0 && AkSoundEngine.emitters.Count == 1,
                    "same ghost null body cache was bypassed; native late-component lifecycle is not established");
                // Normal cache removal/body replacement, not direct sprite discovery on a cached ghost.
                p.ghostBodies.Remove(0);
                ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
                p.ghosts[0] = ghost;
#endif
                Time.unscaledTime += 1f; p.DrainShrineReplays(); p.HandleShrineStatePacket(live); p.DrainShrineReplays();
                Check(accepted.stateReplay.done && !accepted.stateReplay.failed && AkSoundEngine.emitters.Count == 1
                    && SpawnManager.effects.Count == 1 && ShrineUseCountOf(shrine) == 100 && shrine.minimapRemovals == 1
                    && NativeFixture.attempts == 0, "retry repeated side effects or replacement did not finish");
            });
            Case("cleanse-junk-normal-settlement-allows-second-use", delegate {
                foreach (ShrineKind kind in new ShrineKind[] { ShrineKind.Cleanse, ShrineKind.Junk })
                {
                    Pair pair = new Pair(delegate { return StandardFeedbackShrine(kind); });
                    pair.Start(); uint first = pair.client.plugin.Pending(pair.client.shrine).txn;
                    pair.Finish();
                    Check(pair.client.plugin.pendingShrineUses.Count == 0 && ShrineUseCountOf(pair.client.shrine) == 0,
                        "first normal use did not release pending and conversation");
                    pair.Start(); uint second = pair.client.plugin.Pending(pair.client.shrine).txn;
                    Check(second != first, "second use reused first transaction");
                    pair.Finish();
                    Check(NativeFixture.completed == 2 && AkSoundEngine.emitters.Count == 2
                        && ReferenceEquals(AkSoundEngine.emitters[0], pair.host.shrine.gameObject)
                        && ReferenceEquals(AkSoundEngine.emitters[1], pair.host.shrine.gameObject)
                        && SpawnManager.effects.Count == 0 && pair.client.plugin.pendingShrineUses.Count == 0
                        && pair.client.plugin.acceptedShrineStates.Count == 2,
                        "second use blocked or observer audio missing");
                    foreach (ShrineAcceptedState accepted in pair.client.plugin.acceptedShrineStates.Values)
                        Check(accepted.stateReplay.done && !accepted.standardShrineAcceptAttempted,
                            "operator settlement repeated standard feedback");
                }
            });
            Case("standard-feedback-non-success-and-own-echo-silent", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = StandardFeedbackShrine(ShrineKind.Blood);
                GameObject ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
                p.ghosts[0] = ghost;
                uint transaction = 8;
                foreach (ShrineVerdict verdict in new ShrineVerdict[] { ShrineVerdict.Reserved, ShrineVerdict.Rejected,
                    ShrineVerdict.Failed, ShrineVerdict.Spent })
                {
                    byte flags = verdict == ShrineVerdict.Spent ? ShrineRules.StateFlagSpent : (byte)0;
                    byte[] packet = State(ShrineIdOf(shrine), transaction++, 0, verdict, flags, 10);
                    Check(ShrineRules.IsStateShape(packet, ProtocolRevision), "non-success fixture packet is invalid");
                    p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                }
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), transaction, 1, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 11));
                p.DrainShrineReplays();
                Check(NativeFixture.feedbackEvents.Count == 0 && NativeFixture.attempts == 0,
                    "non-success or own echo generated feedback/gameplay");
                foreach (ShrineAcceptedState accepted in p.acceptedShrineStates.Values)
                    Check(!accepted.standardShrineAcceptAttempted, "non-success or own echo marked audio progress");
            });
            Case("standard-feedback-does-not-expand-to-other-shrines", delegate {
                foreach (ShrineKind kind in new ShrineKind[] { ShrineKind.Ammo, ShrineKind.Glass, ShrineKind.Peace, ShrineKind.YV, ShrineKind.Unknown })
                {
                    EtgMultiplayerPlugin p = Fresh(true);
                    var shrine = new AdvancedShrineController { onPlayerVFX = new GameObject(), IsGlassShrine = kind == ShrineKind.Glass,
                        CanBeReused = kind == ShrineKind.Peace || kind == ShrineKind.YV, IncrementMoneyCostEachUse = kind == ShrineKind.YV };
                    if (kind == ShrineKind.Ammo)
                        shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.AMMO_PERCENTAGE });
                    if (kind == ShrineKind.Peace)
                    {
                        shrine.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.CURRENT_GUN });
                        shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.HEALTH });
                    }
                    if (kind == ShrineKind.YV)
                        shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.STATS });
                    GameObject ghost = new GameObject();
                    ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
                    p.ghosts[0] = ghost;
                    int id = ShrineIdOf(shrine);
                    byte flags = shrine.CanBeReused ? (byte)0 : ShrineRules.StateFlagSpent;
                    byte[] packet = State(id, 9, 0, ShrineVerdict.Granted, flags, 10);
                    p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                    p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                    ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                    string expected = kind == ShrineKind.Glass
                        ? "Play_OBJ_mirror_shatter_01,Play_OBJ_crystal_shatter_01,Play_OBJ_shrine_accept_01,prayer"
                        : kind == ShrineKind.Unknown ? "" : "Play_OBJ_shrine_accept_01,prayer";
                    Check(ShrineRules.Classify(p.ShrineMarkersOf(shrine)) == kind && accepted.stateReplay.done
                        && !accepted.standardShrineAcceptAttempted && accepted.ammoAcceptAttempted == (kind == ShrineKind.Ammo)
                        && accepted.reusableShrineAcceptAttempted == (kind == ShrineKind.Peace || kind == ShrineKind.YV)
                        && String.Join(",", NativeFixture.feedbackEvents.ToArray()) == expected
                        && SpawnManager.effects.Count == (kind == ShrineKind.Unknown ? 0 : 1) && NativeFixture.attempts == 0,
                        "standard scope expanded or changed existing shrine feedback");
                }
            });
            // Ported #700 cases use current feedback records and the actual body-cache projection, not native acceptance.
            Case("peace-feedback-two-transactions-and-body-retry", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var shrine = new AdvancedShrineController {
                    CanBeReused = true, onPlayerVFX = new GameObject(), playerVFXOffset = Vector3.zero };
                shrine.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.CURRENT_GUN });
                shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.HEALTH });
                int id = ShrineIdOf(shrine);
                byte[] first = State(id, 9, 0, ShrineVerdict.Granted, 0, 10);
                p.HandleShrineStatePacket(first); p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                Check(accepted.stateDone && accepted.reusableShrineAcceptAttempted && !accepted.stateReplay.attempted
                    && !accepted.stateReplay.done && !accepted.stateReplay.failed && AkSoundEngine.emitters.Count == 1
                    && ReferenceEquals(AkSoundEngine.emitters[0], shrine.gameObject) && SpawnManager.effects.Count == 0
                    && shrine.CanBeReused && ShrineUseCountOf(shrine) == 0 && shrine.minimapRemovals == 0,
                    "peace feedback waited for ghost, ended pending visual or consumed reusable shrine");
                p.HandleShrineStatePacket(first); p.DrainShrineReplays();
                GameObject ghost = new GameObject(); p.ghosts[0] = ghost; p.DrainShrineReplays();
                Check(AkSoundEngine.emitters.Count == 1 && SpawnManager.effects.Count == 0
                    && !accepted.stateReplay.attempted && !accepted.stateReplay.failed,
                    "missing body repeated accept or discarded visual");
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
#if SHRINE_BODY_CACHE
                p.DrainShrineReplays();
                Check(!accepted.stateReplay.attempted && !accepted.stateReplay.done && !accepted.stateReplay.failed
                    && SpawnManager.effects.Count == 0 && AkSoundEngine.emitters.Count == 1,
                    "same ghost null body cache was bypassed; native late-component lifecycle is not established");
                // Model normal cache removal/body replacement, not an invented direct late-component retry.
                p.ghostBodies.Remove(0);
                ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
                p.ghosts[0] = ghost;
#endif
                ghost.transform.position = new Vector3(3f, 4f, 0f);
                Time.unscaledTime += 1f; p.DrainShrineReplays(); p.HandleShrineStatePacket(first); p.DrainShrineReplays();
                byte[] second = State(id, 10, 0, ShrineVerdict.Granted, 0, 10);
                p.HandleShrineStatePacket(second); p.DrainShrineReplays();
                p.HandleShrineStatePacket(second); p.DrainShrineReplays();
                Check(accepted.stateReplay.done && !accepted.stateReplay.failed && AkSoundEngine.emitters.Count == 2
                    && SpawnManager.effects.Count == 2 && NativeFixture.feedbackEvents[0] == "Play_OBJ_shrine_accept_01"
                    && NativeFixture.feedbackEvents[1] == "prayer", "new transaction swallowed or duplicate replayed");
                tk2dBaseSprite effect = SpawnManager.effects[0].sprite;
                Check(ReferenceEquals(SpawnManager.prefabs[0], shrine.onPlayerVFX)
                    && ReferenceEquals(effect.transform.parent, ghost.transform) && effect.HeightOffGround == 0.2f
                    && ghost.sprite.attachments == 2 && effect.placedAt.x == 4f && effect.placedAt.y == 5f
                    && effect.placedAt.z == 0f && effect.placedAnchor == tk2dBaseSprite.Anchor.MiddleCenter
                    && effect.transform.localPosition.x == 1f && effect.transform.localPosition.y == 1f
                    && effect.transform.localPosition.z == 0f, "wrong Peace VFX arguments");
                Check(NativeFixture.attempts == 0 && shrine.minimapRemovals == 0,
                    "observer replayed Peace gameplay or consumption");
            });
            Case("yv-feedback-keeps-own-prefab-and-offset", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var shrine = new AdvancedShrineController {
                    CanBeReused = true, IncrementMoneyCostEachUse = true,
                    onPlayerVFX = new GameObject(), playerVFXOffset = new Vector3(0f, -0.5f, 0f) };
                shrine.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.MONEY });
                shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.STATS });
                GameObject ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
                p.ghosts[0] = ghost;
                int id = ShrineIdOf(shrine);
                for (uint transaction = 9; transaction <= 10; transaction++)
                {
                    byte[] packet = State(id, transaction, 0, ShrineVerdict.Granted, 0, 10);
                    p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                    p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                }
                Check(AkSoundEngine.emitters.Count == 2 && SpawnManager.effects.Count == 2
                    && ReferenceEquals(SpawnManager.prefabs[0], shrine.onPlayerVFX)
                    && SpawnManager.effects[0].sprite.placedAt.y == 4.5f
                    && shrine.CanBeReused && ShrineUseCountOf(shrine) == 0 && NativeFixture.attempts == 0
                    && shrine.minimapRemovals == 0, "YV repeat, selected resource, offset or gameplay changed");
            });
            Case("reusable-feedback-spent-and-rejected-stay-silent", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var shrine = new AdvancedShrineController {
                    CanBeReused = true, IncrementMoneyCostEachUse = true, onPlayerVFX = new GameObject() };
                shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.STATS });
                GameObject ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
                p.ghosts[0] = ghost;
                int id = ShrineIdOf(shrine);
                p.HandleShrineStatePacket(State(id, 8, 0, ShrineVerdict.Rejected, 0, 10));
                p.HandleShrineStatePacket(State(id, 9, 0, ShrineVerdict.Spent, 0, 10)); p.DrainShrineReplays();
                p.HandleShrineStatePacket(State(id, ShrineRepeatTxn, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                Check(NativeFixture.feedbackEvents.Count == 0, "non-success manufactured feedback");
                byte[] granted = State(id, 10, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(granted); p.DrainShrineReplays();
                p.HandleShrineStatePacket(granted); p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 10)];
                Check(accepted.stateDone && accepted.stateReplay.done && accepted.reusableShrineAcceptAttempted
                    && AkSoundEngine.emitters.Count == 1 && SpawnManager.effects.Count == 1 && shrine.minimapRemovals == 1
                    && NativeFixture.attempts == 0, "spent/repeat swallowed later granted feedback or repeated consumption");
                p.HandleShrineStatePacket(State(id, 11, 1, ShrineVerdict.Granted, 0, 11)); p.DrainShrineReplays();
                Check(AkSoundEngine.emitters.Count == 1 && SpawnManager.effects.Count == 1,
                    "operator replayed reusable feedback");
            });
            Case("reusable-feedback-normal-settlement-allows-second-use", delegate {
                Pair pair = new Pair(delegate {
                    var shrine = new AdvancedShrineController {
                        CanBeReused = true, IncrementMoneyCostEachUse = true, onPlayerVFX = new GameObject() };
                    shrine.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.MONEY });
                    shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.STATS });
                    return shrine;
                });
                pair.Start(); uint first = pair.client.plugin.Pending(pair.client.shrine).txn;
                pair.Finish();
                Check(pair.client.plugin.pendingShrineUses.Count == 0 && ShrineUseCountOf(pair.client.shrine) == 0,
                    "first use did not release pending and conversation");
                pair.Start(); uint second = pair.client.plugin.Pending(pair.client.shrine).txn;
                Check(second != first, "second normal use reused transaction");
                pair.Finish();
                Check(NativeFixture.completed == 2 && AkSoundEngine.emitters.Count == 2
                    && ReferenceEquals(AkSoundEngine.emitters[0], pair.host.shrine.gameObject)
                    && ReferenceEquals(AkSoundEngine.emitters[1], pair.host.shrine.gameObject)
                    && SpawnManager.effects.Count == 0 && pair.client.plugin.pendingShrineUses.Count == 0,
                    "second use blocked, operator feedback repeated, or host feedback missing");
            });
            Case("reusable-feedback-does-not-expand-to-ammo", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var shrine = new AdvancedShrineController { onPlayerVFX = new GameObject() };
                shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.AMMO_PERCENTAGE });
                GameObject ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(4f, 5f) };
                p.ghosts[0] = ghost;
                int id = ShrineIdOf(shrine);
                byte[] packet = State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                Check(accepted.stateReplay.done && accepted.ammoAcceptAttempted && !accepted.reusableShrineAcceptAttempted
                    && !accepted.standardShrineAcceptAttempted
                    && String.Join(",", NativeFixture.feedbackEvents.ToArray()) == "Play_OBJ_shrine_accept_01,prayer"
                    && SpawnManager.effects.Count == 1 && ShrineUseCountOf(shrine) == 100 && shrine.minimapRemovals == 1,
                    "Peace/YV feedback expanded to Ammo or changed its accepted feedback");
            });
            // Ported #693 cases record fixture arguments/order, not Unity/Wwise or native lifecycle acceptance.
            Case("ammo-feedback-sound-before-body-and-prayer-retry", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var shrine = new AdvancedShrineController { onPlayerVFX = new GameObject(),
                    playerVFXOffset = new Vector3(0.17f, -0.5f, 0.1f) };
                shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.AMMO_PERCENTAGE });
                int id = ShrineIdOf(shrine);
                byte[] packet = State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                Check(accepted.stateDone && accepted.ammoAcceptAttempted && !accepted.stateReplay.attempted
                    && !accepted.stateReplay.done && !accepted.stateReplay.failed && shrine.minimapRemovals == 1
                    && ShrineUseCountOf(shrine) == 100 && AkSoundEngine.events.Count == 1
                    && AkSoundEngine.events[0] == "Play_OBJ_shrine_accept_01"
                    && ReferenceEquals(AkSoundEngine.emitters[0], shrine.gameObject) && SpawnManager.effects.Count == 0,
                    "accept waited for ghost, changed emitter, or ended pending prayer/consumption");
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                GameObject ghost = new GameObject(); p.ghosts.Add(0, ghost); p.DrainShrineReplays();
                Check(AkSoundEngine.events.Count == 1 && SpawnManager.effects.Count == 0 && shrine.minimapRemovals == 1
                    && !accepted.stateReplay.attempted && !accepted.stateReplay.failed,
                    "missing body consumed prayer or repeated accept/state");
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(10.13f, 20.27f) };
#if SHRINE_BODY_CACHE
                p.DrainShrineReplays();
                Check(!accepted.stateReplay.attempted && !accepted.stateReplay.done && !accepted.stateReplay.failed
                    && SpawnManager.effects.Count == 0 && AkSoundEngine.events.Count == 1 && shrine.minimapRemovals == 1,
                    "same ghost null body cache was bypassed; native late-component lifecycle is not established");
                // Model the normal body replacement/cache removal, not a new product late-component path.
                p.ghostBodies.Remove(0);
                ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(10.13f, 20.27f) };
                p.ghosts[0] = ghost;
#endif
                ghost.transform.position = new Vector3(3, 4, 0);
                p.DrainShrineReplays(); p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                Time.unscaledTime += 1f; p.DrainShrineReplays();
                Check(accepted.stateReplay.done && !accepted.stateReplay.failed && AkSoundEngine.events.Count == 1
                    && SpawnManager.effects.Count == 1 && shrine.minimapRemovals == 1 && ShrineUseCountOf(shrine) == 100
                    && String.Join(",", NativeFixture.feedbackEvents.ToArray()) == "Play_OBJ_shrine_accept_01,prayer",
                    "feedback repeated, ended failed, consumed twice or changed audio/prayer order");
                tk2dBaseSprite effect = SpawnManager.effects[0].sprite;
                Check(ReferenceEquals(SpawnManager.prefabs[0], shrine.onPlayerVFX)
                    && ReferenceEquals(effect.transform.parent, ghost.transform) && effect.HeightOffGround == 0.2f
                    && ghost.sprite.attachments == 1 && ReferenceEquals(ghost.sprite.attached, effect)
                    && Math.Abs(effect.placedAt.x - 10.30f) < 0.0001f && Math.Abs(effect.placedAt.y - 19.77f) < 0.0001f
                    && Math.Abs(effect.placedAt.z - 0.1f) < 0.0001f && effect.placedAnchor == tk2dBaseSprite.Anchor.MiddleCenter
                    && Math.Abs(effect.transform.localPosition.x - 7.25f) < 0.0001f
                    && Math.Abs(effect.transform.localPosition.y - 15.75f) < 0.0001f
                    && Math.Abs(effect.transform.localPosition.z - 0.0625f) < 0.0001f,
                    "wrong authored prayer fixture prefab/center/offset/anchor/parent/height/renderer/quantization");
                Check(NativeFixture.attempts == 0 && shrine.ShatterSpriteDisable.renderer.enabled
                    && !shrine.ShatterSystem.activeSelf && shrine.ShatterSystem.particles.plays == 0,
                    "observer replayed gameplay or expanded ammo feedback to glass fragments");
            });
            Case("ammo-feedback-spent-and-repeat-before-granted", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var shrine = new AdvancedShrineController { onPlayerVFX = new GameObject() };
                shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.AMMO_PERCENTAGE });
                GameObject ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(10, 10) };
                p.ghosts.Add(0, ghost);
                int id = ShrineIdOf(shrine);
                p.HandleShrineStatePacket(State(id, ShrineRepeatTxn, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                p.HandleShrineStatePacket(State(id, 8, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                Check(NativeFixture.feedbackEvents.Count == 0 && shrine.minimapRemovals == 1
                    && !p.repeatedShrineStates[id].ammoAcceptAttempted
                    && !p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 8)].ammoAcceptAttempted,
                    "spent/repeat manufactured successful feedback or consumed twice");
                byte[] granted = State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(granted); p.DrainShrineReplays();
                p.HandleShrineStatePacket(granted); p.DrainShrineReplays();
                p.HandleShrineStatePacket(State(id, ShrineRepeatTxn, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                Check(accepted.verdict == ShrineVerdict.Granted && accepted.stateDone && accepted.stateReplay.done
                    && accepted.ammoAcceptAttempted && AkSoundEngine.events.Count == 1 && SpawnManager.effects.Count == 1
                    && ReferenceEquals(AkSoundEngine.emitters[0], shrine.gameObject) && shrine.minimapRemovals == 1
                    && ShrineUseCountOf(shrine) == 100 && NativeFixture.attempts == 0,
                    "coalesced spent state swallowed granted feedback or duplicated feedback/consumption");
            });
            Case("ammo-feedback-does-not-repeat-operator-native", delegate {
                Pair pair = new Pair(delegate {
                    var shrine = new AdvancedShrineController { onPlayerVFX = new GameObject() };
                    shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.AMMO_PERCENTAGE });
                    return shrine;
                });
                pair.Start(); pair.Finish();
                ShrineAcceptedState local = null;
                foreach (ShrineAcceptedState accepted in pair.client.plugin.acceptedShrineStates.Values) local = accepted;
                Check(NativeFixture.completed == 1 && AkSoundEngine.events.Count == 1
                    && AkSoundEngine.events[0] == "Play_OBJ_shrine_accept_01"
                    && ReferenceEquals(AkSoundEngine.emitters[0], pair.host.shrine.gameObject)
                    && SpawnManager.effects.Count == 0 && local != null && local.stateReplay.done
                    && !local.ammoAcceptAttempted, "operator replayed feedback or host missed it");
            });
            Case("ammo-feedback-does-not-expand-to-other-shrines", delegate {
                foreach (bool glass in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin p = Fresh(true);
                    var shrine = new AdvancedShrineController { IsGlassShrine = glass, IsBloodShrine = !glass,
                        ShattersOnUse = true, onPlayerVFX = new GameObject() };
                    shrine.Benefits.Add(new ShrineBenefit { benefitType = ShrineBenefit.BenefitType.AMMO_PERCENTAGE });
                    GameObject ghost = new GameObject();
                    ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(10, 10) };
                    p.ghosts.Add(0, ghost);
                    int id = ShrineIdOf(shrine);
                    p.HandleShrineStatePacket(State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10));
                    p.DrainShrineReplays();
                    ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                    Check(accepted.stateReplay.done && !accepted.ammoAcceptAttempted && shrine.minimapRemovals == 1
                        && ShrineUseCountOf(shrine) == 100 && NativeFixture.attempts == 0,
                        "ammo classification expanded to another shrine or changed consumption");
                    Check(String.Join(",", AkSoundEngine.events.ToArray()) == (glass
                        ? "Play_OBJ_mirror_shatter_01,Play_OBJ_crystal_shatter_01,Play_OBJ_shrine_accept_01" : "Play_OBJ_shrine_accept_01")
                        && accepted.standardShrineAcceptAttempted == !glass && !accepted.reusableShrineAcceptAttempted
                        && SpawnManager.effects.Count == 1 && shrine.ShatterSystem.particles.plays == (glass ? 1 : 0),
                        "ammo expanded audio/prayer or changed accepted glass/standard feedback");
                }
            });
            Case("glass-granted-first-event-and-duplicate", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var glass = new AdvancedShrineController { IsGlassShrine = true, ShattersOnUse = true };
                int id = ShrineIdOf(glass);
                byte[] packet = State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                Check(!glass.ShatterSpriteDisable.renderer.enabled && glass.ShatterSystem.activeSelf
                    && glass.ShatterSystem.activations == 1 && glass.ShatterSystem.particles.plays == 1,
                    "granted glass did not hide and emit once");
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                Check(glass.ShatterSystem.activations == 1 && glass.ShatterSystem.particles.plays == 1
                    && NativeFixture.attempts == 0, "duplicate glass replay emitted or granted benefits");
            });
            Case("glass-spent-state-hides-without-event", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var glass = new AdvancedShrineController { IsGlassShrine = true, ShattersOnUse = true };
                p.HandleShrineStatePacket(State(ShrineIdOf(glass), 9, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                Check(!glass.ShatterSpriteDisable.renderer.enabled && !glass.ShatterSystem.activeSelf
                    && glass.ShatterSystem.activations == 0 && glass.ShatterSystem.particles.plays == 0,
                    "ordinary spent state emitted or failed to hide");
            });
            Case("glass-repeat-before-granted-keeps-first-event", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var glass = new AdvancedShrineController { IsGlassShrine = true, ShattersOnUse = true };
                int id = ShrineIdOf(glass);
                p.HandleShrineStatePacket(State(id, ShrineRepeatTxn, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                Check(!glass.ShatterSpriteDisable.renderer.enabled && !glass.ShatterSystem.activeSelf,
                    "repeat did not converge state without emitting");
                p.HandleShrineStatePacket(State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                Check(glass.ShatterSystem.activations == 1 && glass.ShatterSystem.particles.plays == 1
                    && NativeFixture.attempts == 0, "coalesced spent state swallowed first granted event");
            });
            Case("glass-native-played-system-is-not-restarted", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var glass = new AdvancedShrineController { IsGlassShrine = true, ShattersOnUse = true };
                glass.ShatterSpriteDisable.renderer.enabled = false;
                glass.ShatterSystem.SetActive(true); glass.ShatterSystem.particles.Play();
                p.HandleShrineStatePacket(State(ShrineIdOf(glass), 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                ShrineAcceptedState accepted;
                Check(p.acceptedShrineStates.TryGetValue(new ShrineTransactionKey(ShrineIdOf(glass), 0, 10, 9), out accepted)
                    && accepted.stateDone && glass.ShatterSystem.activations == 1
                    && glass.ShatterSystem.particles.plays == 1, "already played glass system did not complete without restart");
            });
            Case("non-glass-spent-has-no-glass-visuals", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var shrine = new AdvancedShrineController { IsBloodShrine = true, ShattersOnUse = true };
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                Check(p.appliedSpentShrineStates.Count == 1 && shrine.ShatterSpriteDisable.renderer.enabled
                    && !shrine.ShatterSystem.activeSelf && shrine.ShatterSystem.particles.plays == 0,
                    "non-glass state changed glass visuals");
            });
            Case("glass-prayer-original-geometry-and-audio", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var glass = new AdvancedShrineController { IsGlassShrine = true, ShattersOnUse = true,
                    onPlayerVFX = new GameObject(),
                    playerVFXOffset = new Vector3(0.17f, 0.29f, 0.1f) };
                GameObject ghost = new GameObject(); ghost.transform.position = new Vector3(3, 4, 0);
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(10.13f, 20.27f) };
                p.ghosts.Add(0, ghost);
                byte[] packet = State(ShrineIdOf(glass), 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                Check(SpawnManager.prefabs.Count == 1 && ReferenceEquals(SpawnManager.prefabs[0], glass.onPlayerVFX),
                    "prayer did not spawn original player prefab once");
                GameObject effect = SpawnManager.effects[0]; tk2dBaseSprite sprite = effect.sprite;
                Check(Math.Abs(sprite.placedAt.x - 10.30f) < 0.0001f && Math.Abs(sprite.placedAt.y - 20.56f) < 0.0001f
                    && Math.Abs(sprite.placedAt.z - 0.1f) < 0.0001f && sprite.placedAnchor == tk2dBaseSprite.Anchor.MiddleCenter,
                    "prayer center, offset or anchor changed");
                Check(ReferenceEquals(effect.transform.parent, ghost.transform) && sprite.HeightOffGround == 0.2f
                    && ghost.sprite.attachments == 1 && ReferenceEquals(ghost.sprite.attached, sprite)
                    && Math.Abs(sprite.transform.localPosition.x - 7.25f) < 0.0001f
                    && Math.Abs(sprite.transform.localPosition.y - 16.5f) < 0.0001f
                    && Math.Abs(sprite.transform.localPosition.z - 0.0625f) < 0.0001f,
                    "prayer parent, height, renderer or quantization changed");
                Check(String.Join(",", AkSoundEngine.events.ToArray()) ==
                    "Play_OBJ_mirror_shatter_01,Play_OBJ_crystal_shatter_01,Play_OBJ_shrine_accept_01"
                    && AkSoundEngine.emitters.TrueForAll(delegate(GameObject emitter) { return ReferenceEquals(emitter, glass.gameObject); }),
                    "original audio events, order or world emitter changed");
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                Check(AkSoundEngine.events.Count == 3 && SpawnManager.effects.Count == 1 && glass.minimapRemovals == 1
                    && NativeFixture.attempts == 0, "duplicate repeated feedback, consumption or gameplay");
            });
            Case("glass-late-body-defers-only-prayer", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var glass = new AdvancedShrineController { IsGlassShrine = true, ShattersOnUse = true, onPlayerVFX = new GameObject() };
                int id = ShrineIdOf(glass);
                byte[] packet = State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                Check(accepted.stateDone && accepted.stateAttempted && !accepted.stateReplay.attempted
                    && !accepted.stateReplay.done && !accepted.stateReplay.failed && glass.minimapRemovals == 1
                    && glass.ShatterSystem.particles.plays == 1 && AkSoundEngine.events.Count == 3 && SpawnManager.effects.Count == 0,
                    "missing ghost delayed audio/state or ended prayer replay");
                GameObject ghost = new GameObject(); p.ghosts.Add(0, ghost);
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                Check(!accepted.stateReplay.attempted && !accepted.stateReplay.failed && SpawnManager.effects.Count == 0
                    && AkSoundEngine.events.Count == 3 && glass.minimapRemovals == 1 && glass.ShatterSystem.particles.plays == 1,
                    "missing body replayed audio/consume/fragments or ended prayer");
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(10, 10) };
#if SHRINE_BODY_CACHE
                p.DrainShrineReplays();
                Check(!accepted.stateReplay.attempted && !accepted.stateReplay.done && !accepted.stateReplay.failed
                    && SpawnManager.effects.Count == 0 && AkSoundEngine.events.Count == 3 && glass.minimapRemovals == 1,
                    "same ghost null body cache was bypassed; this does not prove a native late-component lifecycle");
                // TickGhosts clears the cache when replacing a body; MakeGhost finishes before publication.
                p.ghostBodies.Remove(0);
                GameObject replacement = new GameObject();
                replacement.sprite = new tk2dBaseSprite { transform = replacement.transform, WorldCenter = new Vector2(10, 10) };
                p.ghosts[0] = replacement;
#endif
                Time.unscaledTime += 1f; p.DrainShrineReplays(); p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                Check(accepted.stateReplay.done && SpawnManager.effects.Count == 1 && AkSoundEngine.events.Count == 3
                    && glass.minimapRemovals == 1 && glass.ShatterSystem.particles.plays == 1 && NativeFixture.attempts == 0,
                    "late replacement body did not finish prayer once without replaying earlier side effects");
            });
            Case("glass-spent-repeat-local-and-nonglass-are-silent", delegate {
                foreach (int scenario in new int[] { 0, 1, 2, 3 })
                {
                    EtgMultiplayerPlugin p = Fresh(true);
                    var glass = new AdvancedShrineController { IsGlassShrine = scenario != 3, IsBloodShrine = scenario == 3,
                        ShattersOnUse = true, onPlayerVFX = new GameObject() };
                    uint txn = scenario == 1 ? ShrineRepeatTxn : 9u;
                    int slot = scenario == 2 ? 1 : 0; uint origin = scenario == 2 ? 11u : 10u;
                    ShrineVerdict verdict = scenario < 2 ? ShrineVerdict.Spent : ShrineVerdict.Granted;
                    p.HandleShrineStatePacket(State(ShrineIdOf(glass), txn, slot, verdict, ShrineRules.StateFlagSpent, origin));
                    p.DrainShrineReplays();
                    ShrineAcceptedState accepted;
                    Check(p.TryAcceptedShrineState(new ShrineTransactionKey(ShrineIdOf(glass), slot, origin, txn), out accepted)
                        && accepted.stateDone && !accepted.stateReplay.failed
                        && accepted.stateReplay.done == (scenario != 3)
                        && !accepted.ammoAcceptAttempted && !accepted.reusableShrineAcceptAttempted
                        && accepted.standardShrineAcceptAttempted == (scenario == 3), "branch did not apply actual state/feedback scope");
                    Check(String.Join(",", AkSoundEngine.events.ToArray()) == (scenario == 3 ? "Play_OBJ_shrine_accept_01" : "")
                        && SpawnManager.effects.Count == 0 && NativeFixture.attempts == 0
                        && glass.ShatterSystem.particles.plays == (scenario == 2 ? 1 : 0),
                        "spent/repeat/local replayed Glass feedback or non-glass lost legal standard accept");
                }
            });
            Case("glass-repeat-first-granted-late-prayer", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var glass = new AdvancedShrineController { IsGlassShrine = true, ShattersOnUse = true, onPlayerVFX = new GameObject() };
                int id = ShrineIdOf(glass);
                p.HandleShrineStatePacket(State(id, ShrineRepeatTxn, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                p.HandleShrineStatePacket(State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                Check(accepted.stateDone && !accepted.stateReplay.done && !accepted.stateReplay.attempted
                    && glass.minimapRemovals == 1 && glass.ShatterSystem.particles.plays == 1
                    && AkSoundEngine.events.Count == 3 && SpawnManager.effects.Count == 0,
                    "repeat-first swallowed first granted feedback or terminated deferred prayer");
                GameObject ghost = new GameObject();
                ghost.sprite = new tk2dBaseSprite { transform = ghost.transform, WorldCenter = new Vector2(10, 10) };
                p.ghosts.Add(0, ghost); Time.unscaledTime += 1f; p.DrainShrineReplays();
                Check(accepted.stateReplay.done && SpawnManager.effects.Count == 1 && AkSoundEngine.events.Count == 3
                    && glass.minimapRemovals == 1 && glass.ShatterSystem.particles.plays == 1,
                    "repeat-first late prayer replayed state/audio or was swallowed");
            });
            Case("glass-repeat-first-granted-audio-without-prefab", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                var glass = new AdvancedShrineController { IsGlassShrine = true, ShattersOnUse = true };
                int id = ShrineIdOf(glass);
                p.HandleShrineStatePacket(State(id, ShrineRepeatTxn, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10));
                p.DrainShrineReplays();
                Check(AkSoundEngine.events.Count == 0 && glass.minimapRemovals == 1, "repeat emitted audio");
                byte[] packet = State(id, 9, 0, ShrineVerdict.Granted, ShrineRules.StateFlagSpent, 10);
                p.HandleShrineStatePacket(packet); p.DrainShrineReplays(); p.HandleShrineStatePacket(packet); p.DrainShrineReplays();
                ShrineAcceptedState accepted = p.acceptedShrineStates[new ShrineTransactionKey(id, 0, 10, 9)];
                Check(accepted.stateReplay.done && glass.minimapRemovals == 1 && glass.ShatterSystem.particles.plays == 1
                    && SpawnManager.effects.Count == 0 && AkSoundEngine.events.Count == 3,
                    "repeat-first or missing prefab swallowed first granted sound or repeated state");
            });
            Case("disabled-native-control", delegate {
                Fresh(true); ShrineAuthorityEnabled = false; Accept(new ShrineController());
                Check(NativeFixture.completed == 1, "disabled authority changed native");
            });
            Case("offline-native-control", delegate {
                EtgMultiplayerPlugin p = Fresh(true); p.sessionStarted = false; Accept(new ShrineController());
                Check(NativeFixture.completed == 1, "offline native suppressed");
            });
            Case("host-native-control", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ShrineController shrine = new ShrineController(); Accept(shrine);
                Check(NativeFixture.completed == 1 && p.shrineLedger.UseCountOf(ShrineIdOf(shrine)) == 1,
                    "host completion not committed once");
            });
            Case("client-transport-unavailable", delegate {
                EtgMultiplayerPlugin p = Fresh(true); p.TransportReady = false; Accept(new ShrineController());
                Check(NativeFixture.attempts == 0, "native ran without reservation transport");
            });
            Case("client-host-unavailable", delegate {
                EtgMultiplayerPlugin p = Fresh(true); p.manualPeer = new PeerHandle(); Accept(new ShrineController());
                Check(NativeFixture.attempts == 0, "native ran without host");
            });
            Case("client-unidentified-shrine", delegate {
                Fresh(true); ShrineController shrine = new ShrineController(); shrine.transform = null; Accept(shrine);
                Check(NativeFixture.attempts == 0, "native ran without identity");
            });
            Case("blank-transport-unavailable", delegate {
                EtgMultiplayerPlugin p = Fresh(true); p.TransportReady = false;
                new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true }.OnBlank();
                Check(NativeFixture.attempts == 0, "blank rolled without authority");
            });
            Case("rejected-unlocks-simple", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine);
                p.HandleShrineStatePacket(State(pending.shrineId, pending.txn, p.mySlot, ShrineVerdict.Rejected, 0, p.binding));
                Check(p.Pending(shrine) == null && ShrineUseCountOf(shrine) == 0
                    && RoomLookup.room.interactables.Contains(shrine), "rejected request remained locked");
            });
            Case("reservation-before-commit", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger();
                ShrineDecision decision = ledger.Decide(Request(10, 1, 1, 12));
                Check((byte)decision.verdict == 3 && ledger.UseCountOf(10) == 0 && !ledger.IsSpent(10),
                    "reservation already consumed shrine");
            });
            Case("unowned-outcome-rejected", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                request.kind = ShrineUseKind.OutcomeRequest; request.outcome = ShrineOutcome.RngChest;
                Check(ledger.Decide(request).verdict == ShrineVerdict.Rejected, "unreserved outcome granted");
            });
            Case("conflicting-request-rejected", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                ledger.Decide(request); request.donationSlot = 2;
                Check(ledger.Decide(request).verdict == ShrineVerdict.Rejected, "conflicting duplicate accepted");
            });
            Case("cross-owner-outcome-rejected", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ledger.Decide(Request(10, 1, 1, 12));
                ShrineUseRequest request = Request(10, 1, 2, 13); request.kind = ShrineUseKind.OutcomeRequest;
                request.outcome = ShrineOutcome.RngChest;
                Check(ledger.Decide(request).verdict == ShrineVerdict.Rejected, "other owner completed reservation");
            });
            Case("reservation-does-not-mirror-donation", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                request.donationSlot = 1; ledger.Decide(request);
                Check(ledger.beholsterDonationMask == 0, "donation set before native");
            });
            Case("shape-magic", delegate {
                Fresh(true); byte[] data = Use(new ShrineController(), 1, 1, 1, 0, 11); data[0] ^= 1;
                Check(!ShrineRules.IsUseShape(data, ProtocolRevision), "bad magic admitted");
            });
            Case("shape-positive-id", delegate {
                Fresh(true); byte[] data = Use(new ShrineController(), 1, 1, 1, 0, 11);
                Array.Copy(BitConverter.GetBytes(-1), 0, data, 8, 4);
                Check(!ShrineRules.IsUseShape(data, ProtocolRevision), "negative identity admitted");
            });
            Case("shape-outcome-range", delegate {
                Fresh(true); byte[] data = Use(new ShrineController(), 1, 1, 2, 4, 11);
                Check(!ShrineRules.IsUseShape(data, ProtocolRevision), "unknown outcome admitted");
            });
            Case("state-host-sender", delegate {
                byte[] data = State(10, 1, 1, ShrineVerdict.Granted, 0, 11); data[5] = 1;
                Check(!ShrineRules.IsStateShape(data, ProtocolRevision), "nonhost state admitted");
            });
            Case("state-zero-transaction", delegate {
                Check(!ShrineRules.IsStateShape(State(10, 0, 1, ShrineVerdict.Granted, 0, 11), ProtocolRevision),
                    "zero transaction admitted");
            });
            Case("state-donation-six-control", delegate {
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.None, false, 6);
                Check(ShrineRules.IsStateShape(State(10, 1, 1, ShrineVerdict.Granted, flags, 11), ProtocolRevision)
                    && ShrineRules.StateDonationSlotOf(flags) == 6, "valid donation six rejected");
            });
            Case("host-zero-slot-spoof", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ShrineController shrine = new ShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 0, 1, 1, 0, peer.originBinding), peer); p.TickHostShrineUses();
                Check(p.sent.Count == 0, "zero sender bypassed assigned slot");
            });
            Case("host-envelope-binding", delegate {
                EtgMultiplayerPlugin p = Fresh(false); p.currentEnvelopeBinding = 99;
                p.HostRequest(new ChallengeShrineController(), 1, 0);
                Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "wrong envelope binding admitted");
            });
            Case("queued-owner-replaced", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 1, 1, 1, 0, peer.originBinding), peer);
                p.peers[peer.handle] = new Peer { handle = peer.handle, assignedSlot = 1, originBinding = peer.originBinding };
                p.TickHostShrineUses(); Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "retired connection executed");
            });
            Case("queued-generation-changed", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 1, 1, 1, 0, peer.originBinding), peer);
                peer.connectionGeneration++; p.TickHostShrineUses();
                Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "retired generation executed");
            });
            Case("queued-wire-session-changed", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 1, 1, 1, 0, peer.originBinding), peer);
                p.wireSessionId = Guid.NewGuid(); p.TickHostShrineUses();
                Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "old wire request executed");
            });
            Case("host-stale-pose", delegate {
                EtgMultiplayerPlugin p = Fresh(false); p.FindPeerBySlot(1).poseUpdatedAt = 0;
                p.HostRequest(new ChallengeShrineController(), 1, 0);
                Check(NativeFixture.attempts == 0 && !p.HasGranted(), "stale pose granted native effect");
            });
            Case("host-range-uses-shrine", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                shrine.transform.position = new Vector3(100, 100, 0); Peer peer = p.FindPeerBySlot(1);
                byte[] data = Use(shrine, 1, 1, 1, 0, peer.originBinding);
                Array.Copy(BitConverter.GetBytes(10f), 0, data, 16, 4);
                Array.Copy(BitConverter.GetBytes(10f), 0, data, 20, 4);
                p.HandleShrineUsePacket(data, peer); p.TickHostShrineUses();
                Check(NativeFixture.attempts == 0 && !p.HasGranted(), "claimed coordinates bypassed range");
            });
            Case("blank-range-before-roll", delegate {
                EtgMultiplayerPlugin p = Fresh(false); p.FindPeerBySlot(1).netPos = new Vector3(100, 100, 0);
                p.HostRequest(new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true }, 1,
                    ShrineRules.UseFlagHostRollRequested);
                Check(NativeFixture.attempts == 0, "out-of-range blank rolled before decision");
            });
            Case("blank-kind-before-roll", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                p.HostRequest(new AdvancedShrineController(), 1, ShrineRules.UseFlagHostRollRequested);
                Check(NativeFixture.attempts == 0 && !p.HasGranted(), "nonblank host-roll admitted");
            });
            Case("challenge-duplicate-native-once", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                p.HostRequest(shrine, 1, 0); p.HostRequest(shrine, 1, 0);
                Check(NativeFixture.attempts == 1 && p.HasGranted(), "duplicate challenge executed " + NativeFixture.attempts);
            });
            Case("blank-failure-not-granted", delegate {
                EtgMultiplayerPlugin p = Fresh(false); NativeFixture.throwEffect = true;
                AdvancedShrineController shrine = new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true };
                p.HostRequest(shrine, 1, ShrineRules.UseFlagHostRollRequested);
                p.HostRequest(shrine, 1, ShrineRules.UseFlagHostRollRequested);
                Check(NativeFixture.attempts == 1 && !p.HasGranted(), "failed native roll granted or retried");
            });
            Case("send-callback-retires-host-work", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                p.sendCallback = delegate { p.hostFloorCounter++; };
                p.HostRequest(shrine, 1, 0);
                Check(p.sent.Count == 1 && NativeFixture.attempts <= 1, "retired work continued fanout");
            });
            Case("client-binding-retires-deferred", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); p.binding++;
                p.Grant(pending); Check(NativeFixture.attempts == 0, "old local owner executed");
            });
            Case("client-floor-retires-deferred", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); p.myFloor++;
                p.Grant(pending); Check(NativeFixture.attempts == 0, "old floor executed");
            });
            Case("deferred-duplicate-grant-once", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine);
                p.Grant(pending); p.Grant(pending);
                Check(NativeFixture.attempts == 1, "duplicate grant ran native twice");
            });
            Case("deferred-reentry-once", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                NativeFixture.effectCallback = delegate { p.RunDeferredShrineEffects(); };
                p.Grant(p.Pending(shrine));
                Check(NativeFixture.attempts == 1, "reentrant effect ran twice");
            });
            Case("deferred-failure-is-not-success", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); NativeFixture.throwEffect = true;
                p.Grant(pending); p.RunDeferredShrineEffects();
                Check(NativeFixture.attempts == 1 && !pending.effectDone && Equals(Get(pending, "failed"), true),
                    "partial failure marked done or retried");
            });
            Case("deferred-exact-instance", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); shrine.destroyed = true;
                new ShrineController(); p.Grant(pending);
                Check(NativeFixture.attempts == 0 && !pending.effectDone, "replacement instance received old effect");
            });
            Case("tick-send-reentry", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController first = new ShrineController(); Accept(first);
                ShrineController second = new ShrineController(); second.transform.position.x++;
                Accept(second); Time.unscaledTime += 1;
                p.sendCallback = delegate { p.pendingShrineUses.Clear(); };
                p.TickShrines(0);
                Check(p.pendingShrineUses.Count == 0, "retired dictionary changed after callback");
            });
            Case("deferred-world-capture-survives-postfix", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                Accept(shrine); PendingShrineInteraction pending = p.Pending(shrine); NativeFixture.spawnChest = true;
                p.Grant(pending);
                Check(pending.outcome == ShrineOutcome.RngChest && NativeFixture.spawns == 0,
                    "native postfix lost captured outcome");
            });
            Case("relay-does-not-erase-reservation", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine);
                p.HandleShrineUseRelayPacket(Use(shrine, 1, pending.txn, 12, 1, p.binding));
                Check(ReferenceEquals(p.Pending(shrine), pending), "relay erased unexecuted local effect");
            });
            Case("advanced-conversation-held-until-effect", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { CanBeReused = true };
                Accept(shrine);
                Check((int)Get(shrine, "m_totalUseCount") == 0 && ShrineUseCountOf(shrine) == 1,
                    "suppressed native advanced outer conversation");
                p.Grant(p.Pending(shrine));
                Check((int)Get(shrine, "m_totalUseCount") == 1 && ShrineUseCountOf(shrine) == 0,
                    "deferred native continuation not applied once");
            });
            Case("beholster-conversation-held-until-effect", delegate {
                EtgMultiplayerPlugin p = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                p.shrineLedger.beholsterDonationRevision = 1;
                Accept(shrine);
                Check(ShrineUseCountOf(shrine) == 1, "beholster unlocked while waiting");
                p.Grant(p.Pending(shrine));
                Check(ShrineUseCountOf(shrine) == 0 && NativeFixture.attempts == 1, "beholster continuation missing");
            });
            Case("rejected-unlocks-challenge", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ChallengeShrineController shrine = new ChallengeShrineController();
                Accept(shrine); PendingShrineInteraction pending = p.Pending(shrine);
                p.HandleShrineStatePacket(State(pending.shrineId, pending.txn, p.mySlot, ShrineVerdict.Rejected, 0, p.binding));
                Check(ShrineUseCountOf(shrine) == 0 && RoomLookup.room.interactables.Contains(shrine),
                    "challenge not re-registered after rejection");
            });
            Case("transaction-exhaustion-no-wrap", delegate {
                EtgMultiplayerPlugin p = Fresh(true); p.shrineRequestCounter = 0xFFFFFFFEu;
                Check(p.NextShrineTxn() == 0, "transaction space reused");
            });
            Case("same-instance-pending-bounded", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController();
                p.RequestShrineConsumption(shrine, GameManager.Instance.PrimaryPlayer, ShrineKind.Simple);
                p.RequestShrineConsumption(shrine, GameManager.Instance.PrimaryPlayer, ShrineKind.Simple);
                Check(p.pendingShrineUses.Count == 1, "same instance admitted two reservations");
            });
            Case("host-reserves-before-native-callback", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ShrineController shrine = new ShrineController();
                NativeFixture.effectCallback = delegate {
                    NativeFixture.effectCallback = null; Accept(shrine);
                };
                Accept(shrine);
                Check(NativeFixture.attempts == 1, "host native reentry ran before reservation");
            });
            Case("host-native-failure-cleans-capture", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true };
                NativeFixture.throwEffect = true;
                try { Accept(shrine); } catch (TargetInvocationException) { }
                Check(!p.capturingShrineOutcome && !p.HasGranted(), "failed host effect leaked capture or grant");
            });
            Case("roundtrip-simple", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); }); pair.Start(); pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.game.PrimaryPlayer.currency == 99
                    && pair.host.game.PrimaryPlayer.currency == 100 && pair.client.plugin.pendingShrineUses.Count == 0
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 1,
                    "simple round trip did not settle once");
            });
            Case("roundtrip-world-outcome", delegate {
                Pair pair = new Pair(delegate { return new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true }; });
                NativeFixture.spawnChest = true; pair.Start(); pair.Finish();
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 2
                    && pair.client.plugin.pendingShrineUses.Count == 0, "world completion or relay did not settle");
            });
            Case("roundtrip-blank-host-only", delegate {
                Pair pair = new Pair(delegate { return new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true }; });
                NativeFixture.spawnChest = true; pair.Start(); pair.Finish();
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 2
                    && pair.client.game.PrimaryPlayer.currency == 100
                    && pair.client.plugin.pendingShrineUses.Count == 0, "blank not host-only once");
            });
            Case("roundtrip-challenge-host-only", delegate {
                Pair pair = new Pair(delegate { return new ChallengeShrineController(); }); pair.Start(); pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.game.PrimaryPlayer.currency == 100
                    && pair.client.plugin.pendingShrineUses.Count == 0, "challenge not host-only once");
            });
            Case("roundtrip-reservation-loss", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); }); pair.Start(); pair.Uplink();
                pair.host.plugin.sent.Clear(); pair.Retry(); pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.plugin.pendingShrineUses.Count == 0,
                    "reservation loss not recovered");
            });
            Case("roundtrip-completion-loss", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); }); pair.Start(); pair.Uplink(); pair.Downlink(false);
                pair.client.plugin.sent.Clear(); pair.Retry(); pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.plugin.pendingShrineUses.Count == 0,
                    "completion loss caused retry of native or no settlement");
            });
            Case("roundtrip-commit-loss", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); }); pair.Start(); pair.Uplink(); pair.Downlink(false);
                pair.Uplink(); pair.host.plugin.sent.Clear(); pair.Retry(); pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.plugin.pendingShrineUses.Count == 0
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 1,
                    "committed duplicate did not recover");
            });
            Case("roundtrip-relay-reorder", delegate {
                Pair pair = new Pair(delegate { return new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true }; });
                NativeFixture.spawnChest = true; pair.Start(); pair.Uplink(); pair.Downlink(false); pair.Uplink(); pair.Downlink(true);
                pair.Retry(); pair.Finish();
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 2
                    && pair.client.plugin.pendingShrineUses.Count == 0, "reordered relay did not recover exactly once");
            });
            Case("client-player-replaced", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); GameManager.Instance.PrimaryPlayer = new PlayerController();
                p.Grant(pending, false); Check(!pending.granted, "retired local player admitted a reservation");
                p.TickShrines(0); Check(NativeFixture.attempts == 0, "retired local player received native effect");
            });
            Case("client-participant-replaced", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); p.participantId = Guid.NewGuid();
                p.Grant(pending, false); Check(!pending.granted, "retired local participant admitted a reservation");
                p.TickShrines(0); Check(NativeFixture.attempts == 0, "retired local participant executed");
            });
            Case("queued-owner-slot-changed", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 1, 1, 1, 0, peer.originBinding), peer);
                p.remotePlayers.Remove(1); peer.assignedSlot = 2; p.remotePlayers[2] = peer;
                p.TickHostShrineUses(); Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "retired owner slot answered");
            });
            Case("cost-check-exception-not-stranded", delegate {
                EtgMultiplayerPlugin p = Fresh(true); AdvancedShrineController shrine = new AdvancedShrineController();
                NativeFixture.costCallback = delegate { throw new InvalidOperationException("fixture cost check failure"); };
                Accept(shrine);
                Check(p.pendingShrineUses.Count == 0 && ShrineUseCountOf(shrine) == 0 && NativeFixture.attempts == 0,
                    "cost failure stranded admission");
            });
            Case("send-exception-remains-retryable", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController();
                p.sendCallback = delegate { throw new InvalidOperationException("fixture send failure"); };
                Accept(shrine); p.sendCallback = null;
                Time.unscaledTime += 0.4f; p.TickShrines(0);
                Check(p.Pending(shrine) != null && p.sent.Count >= 2 && NativeFixture.attempts == 0,
                    "send failure escaped or stranded reservation");
            });
            Case("native-cost-rejection-cancels", delegate {
                EtgMultiplayerPlugin p = Fresh(true); AdvancedShrineController shrine = new AdvancedShrineController { CanBeReused = true };
                Accept(shrine); PendingShrineInteraction pending = p.Pending(shrine); NativeFixture.nativeCostsAllowed = false;
                p.Grant(pending);
                Check(NativeFixture.nativeCostChecks == 1 && NativeFixture.attempts == 0 && !pending.effectDone
                    && GameManager.Instance.PrimaryPlayer.currency == 100 && ShrineUseCountOf(shrine) == 0,
                    "native rejected cost became consumed or lost debit");
            });
            Case("simple-nondroppable-not-consumed", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController { takesCurrentGun = true };
                GameManager.Instance.PrimaryPlayer.CurrentGun.droppable = false; Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); if (pending != null) p.Grant(pending);
                Check(NativeFixture.attempts == 0 && (pending == null || !pending.effectDone)
                    && ShrineUseCountOf(shrine) == 0, "native rejected gun sacrifice recorded as success");
            });
            Case("beholster-gun-replaced-before-effect", delegate {
                EtgMultiplayerPlugin p = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                p.shrineLedger.beholsterDonationRevision = 1;
                Accept(shrine); PendingShrineInteraction pending = p.Pending(shrine);
                GameManager.Instance.PrimaryPlayer.CurrentGun = new Gun { PickupObjectId = 2 }; p.Grant(pending);
                Check(NativeFixture.attempts == 0 && !pending.effectDone, "different gun paid for old donation reservation");
            });
            Case("beholster-already-donated-not-reserved", delegate {
                EtgMultiplayerPlugin p = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                p.shrineLedger.beholsterDonationMask = 1;
                p.shrineLedger.beholsterDonationRevision = 1;
                Accept(shrine);
                Check(p.Pending(shrine) == null && NativeFixture.attempts == 0 && ShrineUseCountOf(shrine) == 0,
                    "already donated gun accepted");
            });
            Case("queued-state-exact-instance", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController old = new ShrineController();
                p.HandleShrineStatePacket(State(ShrineIdOf(old), 5, 0, ShrineVerdict.Granted, 0x80, 10));
                old.destroyed = true; ShrineController replacement = new ShrineController(); p.DrainShrineReplays();
                Check(ShrineUseCountOf(replacement) == 0, "queued consumed state targeted replacement shrine");
            });
            Case("host-publish-native-reentry", delegate {
                EtgMultiplayerPlugin p = Fresh(false); AdvancedShrineController shrine = new AdvancedShrineController { CanBeReused = true };
                p.sendCallback = delegate { p.sendCallback = null; Accept(shrine); }; Accept(shrine);
                Check(NativeFixture.attempts == 1 && p.shrineLedger.UseCountOf(ShrineIdOf(shrine)) == 1,
                    "publish callback reentered unfinished native conversation");
            });
            Case("ledger-completion-once", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                ledger.Decide(request); request.kind = ShrineUseKind.OutcomeRequest;
                Check(ledger.Decide(request).verdict == ShrineVerdict.Granted
                    && ledger.Decide(request).duplicate && ledger.UseCountOf(10) == 1, "completion not immutable once");
                request.outcome = ShrineOutcome.RngChest;
                Check(ledger.Decide(request).verdict == ShrineVerdict.Rejected && ledger.UseCountOf(10) == 1,
                    "conflicting completion replaced the committed outcome");
            });
            Case("ledger-cancel-before-reserve", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                request.kind = (ShrineUseKind)3; ledger.Decide(request); request.kind = ShrineUseKind.Consumption;
                Check(ledger.Decide(request).verdict == ShrineVerdict.Rejected, "late request bypassed cancel tombstone");
            });
            Case("ledger-failed-reservation-held", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                ledger.Decide(request); request.kind = (ShrineUseKind)4; ledger.Decide(request);
                Check(ledger.Decide(Request(10, 2, 2, 13)).verdict == ShrineVerdict.Rejected && ledger.UseCountOf(10) == 0,
                    "partially failed reservation reopened");
            });
            Case("ledger-nonworld-outcome-rejected", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                ledger.Decide(request); request.kind = ShrineUseKind.OutcomeRequest; request.outcome = ShrineOutcome.RngChest;
                Check(ledger.Decide(request).verdict == ShrineVerdict.Rejected, "personal effect minted world outcome");
            });
            Case("ledger-owner-key-independent", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                ledger.Decide(request); request.kind = ShrineUseKind.OutcomeRequest; ledger.Decide(request);
                ShrineDecision next = ledger.Decide(Request(10, 1, 2, 12));
                Check((byte)next.verdict == 3 && !next.duplicate, "second owner inherited first owner's cached grant");
            });
            Case("ledger-binding-key-independent", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ShrineUseRequest request = Request(10, 1, 1, 12);
                ledger.Decide(request); request.kind = ShrineUseKind.OutcomeRequest; ledger.Decide(request);
                ShrineDecision next = ledger.Decide(Request(10, 1, 1, 13));
                Check((byte)next.verdict == 3 && !next.duplicate, "rebound owner inherited retired cached grant");
            });
            Case("ledger-donation-already-committed", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger(); ledger.beholsterDonationMask = 1;
                ShrineUseRequest request = Request(10, 1, 1, 12); request.donationSlot = 1;
                Check(ledger.Decide(request).verdict == ShrineVerdict.Rejected, "same donation accepted twice");
            });
            Case("ledger-capacity-no-eviction", delegate {
                ShrineUseLedger ledger = new ShrineUseLedger();
                for (int i = 1; i <= ShrineUseLedger.MaxVerdicts; i++) ledger.Decide(Request(i, 1, 1, 12));
                ShrineDecision first = ledger.Decide(Request(1, 1, 1, 12));
                ShrineDecision extra = ledger.Decide(Request(ShrineUseLedger.MaxVerdicts + 1, 1, 1, 12));
                Check(first.duplicate && extra.verdict == ShrineVerdict.Rejected
                    && ledger.Decide(Request(1, 1, 1, 12)).duplicate, "capacity reopened old transaction");
            });
            Case("queued-owner-handle-changed", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 1, 1, 1, 0, peer.originBinding), peer);
                // Preserve the old lookup entry to isolate the captured handle guard.
                peer.handle = new PeerHandle { value = 9 }; p.peers[peer.handle] = peer;
                p.TickHostShrineUses();
                Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "retired transport handle executed or answered");
            });
            Case("queued-packet-is-frozen", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1); byte[] packet = Use(shrine, 1, 1, 1, 0, peer.originBinding);
                p.HandleShrineUsePacket(packet, peer); Array.Copy(BitConverter.GetBytes(2u), 0, packet, 12, 4);
                p.TickHostShrineUses();
                Check(NativeFixture.attempts == 1 && p.sent.Count > 0
                    && BitConverter.ToUInt32(p.sent[0].packet, 13) == 1, "queued packet used caller's mutated storage");
            });
            Case("queued-deadline-is-exclusive", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 1, 1, 1, 0, peer.originBinding), peer);
                Time.unscaledTime += 5; peer.poseUpdatedAt = Time.unscaledTime; p.TickHostShrineUses();
                Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "expired request ran at exact deadline");
            });
            Case("queued-clock-rewind", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 1, 1, 1, 0, peer.originBinding), peer);
                Time.unscaledTime--; peer.poseUpdatedAt = Time.unscaledTime; p.TickHostShrineUses();
                Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "future queued request ran after clock rewind");
            });
            Case("queued-owner-recovery", delegate {
                EtgMultiplayerPlugin p = Fresh(false); ChallengeShrineController shrine = new ChallengeShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HandleShrineUsePacket(Use(shrine, 1, 1, 1, 0, peer.originBinding), peer);
                peer.recoveryRequired = true; p.TickHostShrineUses();
                Check(NativeFixture.attempts == 0 && p.sent.Count == 0, "recovering owner executed queued native");
            });
            Case("host-queue-budget", delegate {
                EtgMultiplayerPlugin p = Fresh(false); Peer peer = p.FindPeerBySlot(1);
                for (int i = 0; i < 5; i++)
                {
                    ChallengeShrineController shrine = new ChallengeShrineController(); shrine.transform.position.x += i * 0.25f;
                    p.HandleShrineUsePacket(Use(shrine, 1, (uint)i + 1, 1, 0, peer.originBinding), peer);
                }
                p.TickHostShrineUses();
                Check(p.pendingHostShrineUses.Count == 3 && NativeFixture.attempts <= 2, "host decision budget exceeded");
            });
            Case("host-queue-capacity", delegate {
                EtgMultiplayerPlugin p = Fresh(false); Peer peer = p.FindPeerBySlot(1);
                ShrineController shrine = new ShrineController();
                for (uint i = 1; i <= 257; i++) p.HandleShrineUsePacket(Use(shrine, 1, i, 1, 0, peer.originBinding), peer);
                Check(p.pendingHostShrineUses.Count == 256 && p.sent.Count == 0 && NativeFixture.attempts == 0,
                    "queue capacity changed state or was exceeded");
            });
            Case("client-deferred-native-budget", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                for (int i = 0; i < 5; i++)
                {
                    ShrineController shrine = new ShrineController(); shrine.transform.position.x += i;
                    Accept(shrine); PendingShrineInteraction pending = p.Pending(shrine);
                    p.HandleShrineStatePacket(State(pending.shrineId, pending.txn, p.mySlot, (ShrineVerdict)3, 0, p.binding));
                }
                p.TickShrines(0); Check(NativeFixture.attempts == 2, "deferred native batch exceeded two or did not run");
                p.TickShrines(0); p.TickShrines(0);
                Check(NativeFixture.attempts == 5, "deferred native budget lost admitted work");
            });
            Case("client-expiry-send-budget", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                for (int i = 0; i < 8; i++)
                {
                    ShrineController shrine = new ShrineController(); shrine.transform.position.x += i; Accept(shrine);
                }
                p.sent.Clear(); Time.unscaledTime += 5; p.TickShrines(0);
                Check(p.sent.Count <= 4 && NativeFixture.attempts == 0, "expiry cancellation bypassed send budget");
                Time.unscaledTime += 0.4f; p.TickShrines(0);
                HashSet<uint> transactions = new HashSet<uint>();
                foreach (SentPacket packet in p.sent) transactions.Add(BitConverter.ToUInt32(packet.packet, 12));
                Check(transactions.Count == 8, "send budget starved unsent cancellations");
            });
            Case("host-duplicate-native-state-once", delegate {
                EtgMultiplayerPlugin p = Fresh(false); BeholsterShrineController shrine = new BeholsterShrineController();
                Peer peer = p.FindPeerBySlot(1);
                p.HostRequest(shrine, 1, (byte)(1 << ShrineRules.UseFlagDonationShift));
                byte[] complete = Completion(shrine, 1, peer.originBinding);
                p.HandleShrineUsePacket(complete, peer); p.TickShrines(0);
                p.HandleShrineUsePacket(complete, peer); p.TickShrines(0);
                Check(GameStatsManager.Instance.writes == 1 && p.shrineLedger.UseCountOf(ShrineIdOf(shrine)) == 1,
                    "duplicate completion repeated native state mutation");
            });
            Case("client-recovery-retires-deferred", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); p.ClientRecoveryBlocked = true; p.Grant(pending);
                Check(NativeFixture.attempts == 0 && p.Pending(shrine) == null, "recovery retained old native work");
            });
            Case("client-host-binding-retires-deferred", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); p.FindPeerBySlot(0).originBinding++;
                p.currentEnvelopeBinding++; p.Grant(pending, false);
                Check(!pending.granted, "new host binding admitted an old reservation");
                p.TickShrines(0);
                Check(NativeFixture.attempts == 0, "new host binding ran old deferred effect");
            });
            Case("client-checkpoint-retires-deferred", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine);
                p.checkpointGenerationContext = new CheckpointNativeContext(); p.Grant(pending);
                Check(NativeFixture.attempts == 0 && p.Pending(shrine) == null, "checkpoint retained old native work");
            });
            Case("relay-reentry-does-not-respawn", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays();
                NativeFixture.spawnCallback = delegate { p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays(); };
                p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1, "reentrant outcome spawn ran twice");
            });
            Case("relay-native-failure-not-retried", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays();
                NativeFixture.spawnCallback = delegate { throw new InvalidOperationException("fixture partial spawn"); };
                p.DrainShrineReplays(); NativeFixture.spawnCallback = null;
                p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1 && p.shrineRelaysApplied == 0, "partial spawn retried or reported success");
            });
            Case("relay-dependency-not-marked-done", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(Use(shrine, 0, 9, 12, 1, 10)); p.DrainShrineReplays();
                RewardManager rewards = GameManager.Instance.RewardManager; GameManager.Instance.RewardManager = null;
                p.DrainShrineReplays(); Check(NativeFixture.spawns == 0, "missing dependency spawned");
                GameManager.Instance.RewardManager = rewards; Time.unscaledTime += 1f; p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1 && p.shrineRelaysApplied == 1, "missing dependency consumed dedupe receipt");
            });
            Case("relay-conflicting-cell-rejected", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10));
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10); p.HandleShrineUseRelayPacket(relay);
                Array.Copy(BitConverter.GetBytes(11f), 0, relay, 16, 4); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays(); p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1 && p.shrineRelaysApplied == 1, "conflicting duplicate outcome ran");
            });
            Case("late-reservation-after-local-cancel", delegate {
                EtgMultiplayerPlugin p = Fresh(true); ShrineController shrine = new ShrineController(); Accept(shrine);
                PendingShrineInteraction pending = p.Pending(shrine); Time.unscaledTime += 5; p.TickShrines(0); p.Grant(pending);
                Check(NativeFixture.attempts == 0 && ShrineUseCountOf(shrine) == 0, "late reservation reopened cancelled use");
            });
            Case("deferred-gate-callback-changes-held-state", delegate {
                EtgMultiplayerPlugin p = Fresh(true); AdvancedShrineController shrine = new AdvancedShrineController { CanBeReused = true };
                Accept(shrine); PendingShrineInteraction pending = p.Pending(shrine);
                NativeFixture.costCallback = delegate { SetShrineUseCount(shrine, 100); };
                p.Grant(pending);
                Check(NativeFixture.attempts == 0 && !pending.effectDone && ShrineUseCountOf(shrine) == 100,
                    "cost callback replaced admission state before native invocation");
            });
            Case("blank-without-host-roll-rejected", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true };
                p.HostRequest(shrine, 1, 0);
                Check(p.sent.Count == 1 && p.sent[0].packet[12] == (byte)ShrineVerdict.Rejected
                    && NativeFixture.attempts == 0, "blank request bypassed host-roll route");
            });
            Case("recovery-completed-outcome-once", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] state = State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1, "initial outcome did not execute");
                p.ClientRecoveryBlocked = true; p.TickShrines(0);
                p.ClientRecoveryBlocked = false; p.TickShrines(0);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1, "recovery reopened a completed reward");
            });
            Case("transport-completed-outcome-once", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] state = State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                p.TransportReady = false; p.TickShrines(0);
                p.TransportReady = true; p.TickShrines(0);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1, "transport recovery reopened a completed reward");
            });
            Case("recovery-partial-outcome-not-retried", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] state = State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays();
                NativeFixture.spawnCallback = delegate { throw new InvalidOperationException("fixture partial spawn"); };
                p.DrainShrineReplays(); NativeFixture.spawnCallback = null;
                p.ClientRecoveryBlocked = true; p.TickShrines(0);
                p.ClientRecoveryBlocked = false; p.TickShrines(0);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1 && p.shrineRelaysApplied == 0,
                    "recovery retried a partial native spawn or called it successful");
            });
            Case("recovery-native-state-once", delegate {
                EtgMultiplayerPlugin p = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.None, false, 1);
                byte[] state = State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10);
                p.HandleShrineStatePacket(state); p.DrainShrineReplays();
                Check(GameStatsManager.Instance.writes == 1, "initial donation state missing");
                p.ClientRecoveryBlocked = true; p.TickShrines(0);
                p.ClientRecoveryBlocked = false; p.TickShrines(0);
                p.HandleShrineStatePacket(state); p.DrainShrineReplays();
                Check(GameStatsManager.Instance.writes == 1, "recovery repeated a native donation write");
            });
            Case("recovery-exact-completed-target", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] state = State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(state); p.DrainShrineReplays();
                shrine.destroyed = true;
                new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                p.ClientRecoveryBlocked = true; p.TickShrines(0);
                p.ClientRecoveryBlocked = false; p.TickShrines(0);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 0, "recovery rebound a receipt to a replacement shrine");
            });
            Case("roundtrip-paid-after-recovery", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false);
                Check(NativeFixture.attempts == 1, "client payment was not executed");
                pair.client.plugin.sent.Clear();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.plugin.pendingShrineUses.Count == 0
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 1,
                    "paid completion disappeared during recovery or native payment was repeated");
            });
            Case("roundtrip-paid-world-after-recovery", delegate {
                Pair pair = new Pair(delegate { return new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true }; });
                NativeFixture.spawnChest = true; pair.Start(); pair.Uplink(); pair.Downlink(false);
                pair.Uplink(); pair.host.plugin.sent.Clear(); pair.client.Activate();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                pair.Finish();
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 2
                    && pair.client.plugin.pendingShrineUses.Count == 0,
                    "paid world completion or reward was lost across recovery");
            });
            Case("roundtrip-reserved-cancel-after-recovery", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.client.Activate(); pair.host.plugin.sent.Clear();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                pair.Finish();
                Check(NativeFixture.attempts == 0, "retired reservation ran native");
                pair.Start(); pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.plugin.pendingShrineUses.Count == 0,
                    "unpaid retired reservation remained locked at the host");
            });
            Case("host-transport-replays-committed-outcome", delegate {
                Pair pair = new Pair(delegate { return new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true }; });
                NativeFixture.spawnChest = true; pair.Start(); pair.Uplink(); pair.Downlink(false);
                byte[] completion = (byte[])pair.client.plugin.sent[0].packet.Clone();
                pair.Finish(); pair.host.Activate(); pair.host.plugin.sent.Clear();
                pair.host.plugin.TransportReady = false; pair.host.plugin.TickShrines(0);
                pair.host.plugin.TransportReady = true; pair.host.plugin.TickShrines(0);
                Peer owner = pair.host.plugin.FindPeerBySlot(1);
                pair.host.plugin.HandleShrineUsePacket(completion, owner); pair.host.plugin.TickShrines(0);
                bool relay = false;
                foreach (SentPacket packet in pair.host.plugin.sent)
                    if (packet.packet[4] == ShrineRules.MsgUse) relay = true;
                Check(pair.host.plugin.HasGranted() && relay, "host lost the immutable committed outcome");
                pair.Downlink(false); pair.Finish();
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 2,
                    "host recovery repeated native or outcome replay");
            });
            Case("host-native-retirement-quarantined", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true };
                NativeFixture.effectCallback = delegate { p.TransportReady = false; p.TrackShrineFloor(); };
                p.HostRequest(shrine, 1, ShrineRules.UseFlagHostRollRequested);
                NativeFixture.effectCallback = null; p.TransportReady = true; p.TickShrines(0); p.sent.Clear();
                p.HostRequest(shrine, 1, ShrineRules.UseFlagHostRollRequested);
                Check(NativeFixture.attempts == 1 && p.sent.Count == 1
                    && p.sent[0].packet[12] == (byte)4,
                    "partially retired host effect was rerun, left reserved, or reported committed");
            });
            Case("recovery-new-binding-cannot-settle-old-payment", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false); pair.client.plugin.sent.Clear();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.binding++; pair.client.plugin.ClientRecoveryBlocked = false;
                pair.client.plugin.TickShrines(0);
                Check(pair.client.plugin.sent.Count == 0 && NativeFixture.attempts == 1,
                    "new local binding inherited an old payment");
            });
            Case("recovery-new-host-cannot-settle-old-payment", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false); pair.client.plugin.sent.Clear();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.FindPeerBySlot(0).connectionGeneration++;
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                Check(pair.client.plugin.sent.Count == 0 && NativeFixture.attempts == 1,
                    "replacement host connection inherited an old payment");
            });
            Case("recovery-new-player-cannot-settle-old-payment", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false); pair.client.plugin.sent.Clear();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.game.PrimaryPlayer = new PlayerController();
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                Check(pair.client.plugin.sent.Count == 0 && NativeFixture.attempts == 1,
                    "replacement local player inherited an old payment");
            });
            Case("recovery-native-callback-no-retry", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink();
                NativeFixture.effectCallback = delegate {
                    pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TrackShrineFloor();
                };
                pair.Downlink(false); NativeFixture.effectCallback = null;
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                pair.Finish();
                PendingShrineInteraction pending = pair.client.plugin.Pending(pair.client.shrine);
                Check(NativeFixture.attempts == 1 && pair.client.game.PrimaryPlayer.currency == 99
                    && pending != null && !pending.effectDone && (bool)Get(pending, "failed")
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 0,
                    "native retirement was lost, retried, rolled back, or reported successful");
            });
            Case("recovery-spawn-callback-no-retry", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] state = State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays();
                NativeFixture.spawnCallback = delegate { p.ClientRecoveryBlocked = true; p.TrackShrineFloor(); };
                p.DrainShrineReplays(); NativeFixture.spawnCallback = null;
                p.ClientRecoveryBlocked = false; p.TickShrines(0);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1 && p.shrineRelaysApplied == 0,
                    "retired partial spawn lost its quarantine receipt");
            });
            Case("recovery-retired-payment-capacity", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                for (int i = 0; i < 64; i++)
                {
                    ShrineController shrine = new ShrineController();
                    shrine.transform.position = new Vector3(10 + i, 10, 0);
                    Accept(shrine); p.Grant(p.Pending(shrine));
                }
                Check(NativeFixture.attempts == 64, "payment setup incomplete");
                p.ClientRecoveryBlocked = true; p.TickShrines(0); p.binding++;
                p.ClientRecoveryBlocked = false; p.TickShrines(0); p.sent.Clear();
                ShrineController extra = new ShrineController(); extra.transform.position = new Vector3(90, 10, 0);
                Accept(extra);
                Check(p.Pending(extra) == null && p.sent.Count == 0 && NativeFixture.attempts == 64,
                    "retired unresolved payments did not count against the bounded admission limit");
            });
            Case("roundtrip-repeated-recovery-once", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false);
                for (int i = 0; i < 4; i++)
                {
                    pair.client.plugin.sent.Clear();
                    pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                    pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                    Check(pair.client.plugin.pendingShrineUses.Count == 1, "recovery lost or duplicated the settlement");
                }
                pair.Finish();
                Check(NativeFixture.attempts == 1 && pair.client.plugin.pendingShrineUses.Count == 0
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 1,
                    "repeated recovery did not converge exactly once");
            });
            Case("roundtrip-host-commit-before-client-retirement", delegate {
                Pair pair = new Pair(delegate { return new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true }; });
                NativeFixture.spawnChest = true; pair.Start(); pair.Uplink(); pair.host.plugin.sent.Clear();
                pair.client.Activate();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                pair.Finish();
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 2
                    && pair.client.plugin.pendingShrineUses.Count == 0,
                    "host-only result was lost when client cancellation crossed the commit");
            });
            Case("host-renewal-owner-generation-fence", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false);
                byte[] completion = (byte[])pair.client.plugin.sent[0].packet.Clone();
                pair.host.Activate(); pair.host.plugin.sent.Clear();
                Peer owner = pair.host.plugin.FindPeerBySlot(1); owner.connectionGeneration++;
                pair.host.plugin.HandleShrineUsePacket(completion, owner); pair.host.plugin.TickHostShrineUses();
                Check(pair.host.plugin.sent.Count == 0
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 0,
                    "new owner generation completed the old reservation");
            });
            Case("host-renewal-exact-owner-fence", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false);
                byte[] completion = (byte[])pair.client.plugin.sent[0].packet.Clone();
                pair.host.Activate(); pair.host.plugin.sent.Clear();
                Peer owner = pair.host.plugin.FindPeerBySlot(1);
                Peer replacement = new Peer { assignedSlot = owner.assignedSlot, handle = owner.handle,
                    participantId = owner.participantId, originBinding = owner.originBinding,
                    connectionGeneration = owner.connectionGeneration };
                pair.host.plugin.peers[owner.handle] = replacement;
                pair.host.plugin.remotePlayers[1] = replacement;
                pair.host.plugin.HandleShrineUsePacket(completion, replacement); pair.host.plugin.TickHostShrineUses();
                Check(pair.host.plugin.sent.Count == 0
                    && pair.host.plugin.shrineLedger.UseCountOf(ShrineIdOf(pair.host.shrine)) == 0,
                    "a different peer object inherited the old reservation");
            });
            Case("recovery-clones-settlement-not-native-work", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false);
                PendingShrineInteraction original = pair.client.plugin.Pending(pair.client.shrine);
                pair.client.plugin.sent.Clear();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                PendingShrineInteraction restored = pair.client.plugin.Pending(pair.client.shrine);
                Check(restored != null && !ReferenceEquals(original, restored)
                    && !(bool)AccessTools.Method(typeof(EtgMultiplayerPlugin), "PendingShrineCurrent")
                        .Invoke(pair.client.plugin, new object[] { original }) && restored.effectDone,
                    "settlement renewal revived a captured native-work entry");
                pair.Finish();
                Check(NativeFixture.attempts == 1, "settlement renewal retried native");
            });
            Case("recovery-missing-dependency-remains-retryable", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] state = State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays();
                RewardManager rewards = GameManager.Instance.RewardManager; GameManager.Instance.RewardManager = null;
                p.DrainShrineReplays();
                p.ClientRecoveryBlocked = true; p.TickShrines(0);
                p.ClientRecoveryBlocked = false; p.TickShrines(0);
                GameManager.Instance.RewardManager = rewards;
                Time.unscaledTime += 1f;
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1 && p.shrineRelaysApplied == 1,
                    "unattempted replay was permanently retired with its missing dependency");
            });
            Case("recovery-floor-change-clears-settlements", delegate {
                Pair pair = new Pair(delegate { return new ShrineController(); });
                pair.Start(); pair.Uplink(); pair.Downlink(false); pair.client.plugin.sent.Clear();
                pair.client.plugin.ClientRecoveryBlocked = true; pair.client.plugin.TickShrines(0);
                pair.client.plugin.myFloor++;
                pair.client.plugin.ClientRecoveryBlocked = false; pair.client.plugin.TickShrines(0);
                object retired = Get(pair.client.plugin, "retiredShrineSettlements");
                Check(retired == null || ((IDictionary)retired).Count == 0, "old floor kept payment settlements");
                Check(pair.client.plugin.sent.Count == 0 && NativeFixture.attempts == 1,
                    "old-floor completion crossed into the next floor");
            });
            Case("recovery-new-floor-can-reuse-receipt-key", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                byte[] state = State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10);
                byte[] relay = Use(shrine, 0, 9, 12, 1, 10);
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                p.myFloor++; p.TrackShrineFloor();
                p.HandleShrineStatePacket(state); p.HandleShrineUseRelayPacket(relay);
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 2, "old-floor receipt suppressed a new-floor outcome");
            });
            Case("observer-all-wouldblock-recovers", delegate {
                Trio trio = new Trio(); bool blocked = true;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] data, PeerHandle target) {
                    return blocked && target.value == 2 ? SendResult.WouldBlock : SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8);
                Check(trio.pair.client.plugin.pendingShrineUses.Count == 0 && NativeFixture.spawns == 2,
                    "blocked observer stalled the requester or initial control failed");
                blocked = false; trio.Retry(12);
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 3,
                    "observer never received committed state and outcome after WouldBlock");
            });
            Case("observer-state-wouldblock-orders-relay", delegate {
                Trio trio = new Trio(); bool blocked = true;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] data, PeerHandle target) {
                    return blocked && target.value == 2 && data[4] == ShrineRules.MsgState
                        ? SendResult.WouldBlock : SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8); trio.Retry(3);
                foreach (SentPacket packet in trio.pair.host.plugin.sendAttempts)
                    Check(packet.target.value != 2 || packet.packet[4] != ShrineRules.MsgUse,
                        "outcome send preceded SDK acceptance of its committed state");
                blocked = false; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "observer relay was sent without a recoverable committed state");
            });
            Case("observer-relay-wouldblock-recovers", delegate {
                Trio trio = new Trio(); bool blocked = true;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] data, PeerHandle target) {
                    return blocked && target.value == 2 && data[4] == ShrineRules.MsgUse
                        ? SendResult.WouldBlock : SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8);
                blocked = false; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "reusable shrine outcome was lost after the requester finished");
            });
            Case("observer-sdk-sent-is-not-receipt", delegate {
                Trio trio = new Trio(); bool dropped = true;
                trio.dropObserver = delegate(SentPacket packet) { return dropped; };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8);
                Check(trio.pair.client.plugin.pendingShrineUses.Count == 0, "requester did not settle");
                dropped = false; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "SDK Sent was incorrectly treated as observer application receipt");
            });
            Case("observer-admission-recovery-without-requester", delegate {
                Trio trio = new Trio();
                Peer target = trio.pair.host.plugin.FindPeerBySlot(2); target.recoveryRequired = true;
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8);
                target.recoveryRequired = false; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "same observer lost the committed event while recovery admission was closed");
            });
            Case("delivery-native-send-exception-isolated", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                p.chooseSendResult = delegate(byte[] packet, PeerHandle target) {
                    throw new InvalidOperationException("fixture send failure after payment");
                };
                NativeFixture.spawnChest = true; Accept(shrine);
                p.chooseSendResult = null;
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                Check(NativeFixture.attempts == 1 && NativeFixture.spawns == 1 && p.HasGranted(),
                    "send exception escaped native completion or lost its local/remote committed work");
            });
            Case("delivery-target-generation-fence", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                Peer target = p.FindPeerBySlot(1);
                NativeFixture.spawnChest = true;
                p.sendCallback = delegate { target.connectionGeneration++; p.sendCallback = null; };
                Accept(shrine);
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                int relays = 0;
                foreach (SentPacket packet in p.sent) if (packet.packet[4] == ShrineRules.MsgUse) relays++;
                Check(relays > 0 && NativeFixture.attempts == 1, "world snapshot lost or original native effect reran");
                CheckRetiredShrineAudience(p);
            });
            Case("delivery-target-binding-fence", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                Peer target = p.FindPeerBySlot(1);
                NativeFixture.spawnChest = true;
                p.sendCallback = delegate { target.originBinding++; p.sendCallback = null; };
                Accept(shrine);
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                CheckRetiredShrineAudience(p);
            });
            Case("delivery-floor-change-drops-old-outbox", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                NativeFixture.spawnChest = true; p.sendResult = SendResult.WouldBlock; Accept(shrine);
                p.hostFloorCounter++; p.sendResult = SendResult.Sent;
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                Check(NativeFixture.spawns == 0, "old-floor reward crossed floors");
                foreach (SentPacket packet in p.sent)
                    Check(packet.packet[4] == ShrineRules.MsgState && packet.packet[12] == (byte)ShrineVerdict.Recipe,
                        "old-floor transaction delivery crossed floors");
            });
            Case("delivery-retry-send-budget", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                NativeFixture.spawnChest = true; p.sendResult = SendResult.WouldBlock;
                for (int i = 0; i < 20; i++) Accept(shrine);
                p.sendResult = SendResult.Sent;
                for (int i = 0; i < 80; i++)
                {
                    p.sendAttempts.Clear(); Time.unscaledTime += 0.4f; p.TickShrines(0);
                    Check(p.sendAttempts.Count <= 4, "retry delivery exceeded the four-send tick budget");
                }
                HashSet<uint> relays = new HashSet<uint>();
                foreach (SentPacket packet in p.sent)
                    if (packet.packet[4] == ShrineRules.MsgUse) relays.Add(BitConverter.ToUInt32(packet.packet, 12));
                Check(relays.Count == 20 && NativeFixture.attempts == 20, "bounded retries starved a committed event");
            });
            Case("replay-capacity-retains-committed-work", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                for (uint txn = 1; txn <= 140; txn++)
                {
                    p.HandleShrineStatePacket(State(ShrineIdOf(shrine), txn, 0, ShrineVerdict.Granted, flags, 10));
                    p.HandleShrineUseRelayPacket(Use(shrine, 0, txn, 12, 1, 10));
                    Check(p.pendingShrineReplays.Count <= 128 && NativeFixture.spawns == 0,
                        "receive pump ran native work or enlarged the active queue");
                }
                for (int i = 0; i < 400; i++)
                {
                    int prior = NativeFixture.spawns; p.TickShrines(0);
                    Check(NativeFixture.spawns - prior <= 1 && p.pendingShrineReplays.Count <= 128,
                        "draining retained work exceeded the native/active-queue budget");
                }
                Check(NativeFixture.spawns == 140, "full replay queue discarded committed world outcomes");
            });
            Case("replay-committed-age-does-not-erase-payment", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(Use(shrine, 0, 9, 12, 1, 10));
                Time.unscaledTime += 6;
                for (int i = 0; i < 6; i++) p.TickShrines(0);
                Check(NativeFixture.spawns == 1, "queue age erased an already committed outcome on the same floor");
            });
            Case("replay-receipt-capacity-matches-ledger", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                for (uint txn = 1; txn <= 257; txn++)
                {
                    p.HandleShrineStatePacket(State(ShrineIdOf(shrine), txn, 0, ShrineVerdict.Granted, flags, 10));
                    p.HandleShrineUseRelayPacket(Use(shrine, 0, txn, 12, 1, 10));
                    p.DrainShrineReplays(); p.DrainShrineReplays();
                }
                Check(NativeFixture.spawns == 257, "a smaller outcome cache lost a ledger-admissible committed result");
            });
            Case("replay-overflow-conflicting-cell-fenced", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                for (uint txn = 1; txn <= 128; txn++)
                    p.HandleShrineStatePacket(State(ShrineIdOf(shrine), txn, 0, ShrineVerdict.Granted, 0, 10));
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 129, 0, ShrineVerdict.Granted, flags, 10));
                byte[] relay = Use(shrine, 0, 129, 12, 1, 10);
                p.HandleShrineUseRelayPacket(relay);
                Array.Copy(BitConverter.GetBytes(11f), 0, relay, 16, 4);
                p.HandleShrineUseRelayPacket(relay);
                for (int i = 0; i < 140; i++) p.TickShrines(0);
                p.HandleShrineUseRelayPacket(relay); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 1 && NativeFixture.spawnCells[0].x == 10,
                    "queue overflow discarded the immutable first outcome cell");
            });
            Case("replay-recovery-without-wire-resend", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(Use(shrine, 0, 9, 12, 1, 10));
                p.ClientRecoveryBlocked = true; p.TickShrines(0);
                p.ClientRecoveryBlocked = false;
                for (int i = 0; i < 6; i++) p.TickShrines(0);
                Check(NativeFixture.spawns == 1, "admission recovery needed a lost packet to restore committed replay work");
            });
            Case("replay-renewal-owner-generation-fence", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(Use(shrine, 0, 9, 12, 1, 10));
                p.ClientRecoveryBlocked = true; p.TickShrines(0);
                p.FindPeerBySlot(0).connectionGeneration++;
                p.ClientRecoveryBlocked = false;
                for (int i = 0; i < 6; i++) p.TickShrines(0);
                Check(NativeFixture.spawns == 0, "retained work renewed across a different host generation");
            });
            Case("replay-callback-cannot-expand-native-budget", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                for (uint txn = 1; txn <= 2; txn++)
                {
                    p.HandleShrineStatePacket(State(ShrineIdOf(shrine), txn, 0, ShrineVerdict.Granted, flags, 10));
                    p.HandleShrineUseRelayPacket(Use(shrine, 0, txn, 12, 1, 10));
                }
                p.DrainShrineReplays();
                NativeFixture.spawnCallback = delegate { p.DrainShrineReplays(); p.DrainShrineReplays(); };
                p.DrainShrineReplays(); NativeFixture.spawnCallback = null;
                Check(NativeFixture.spawns == 1, "spawn callback ran another transaction outside the replay budget");
                for (int i = 0; i < 4; i++) p.TickShrines(0);
                Check(NativeFixture.spawns == 2, "reentry guard starved the other committed reward");
            });
            Case("delivery-combined-host-send-budget", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                NativeFixture.spawnChest = true; p.sendResult = SendResult.WouldBlock;
                for (int i = 0; i < 8; i++) Accept(shrine);
                Peer peer = p.FindPeerBySlot(1);
                for (uint txn = 100; txn < 102; txn++)
                    p.HandleShrineUsePacket(Use(shrine, 1, txn, ShrineRules.UseEffectRequested, 0, peer.originBinding), peer);
                Time.unscaledTime += 0.4f; p.sendAttempts.Clear(); p.sendResult = SendResult.Sent;
                p.TickShrines(0);
                Check(p.sendAttempts.Count <= 4, "host replies and committed delivery had separate send budgets");
            });
            Case("delivery-target-handle-fence", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                Peer target = p.FindPeerBySlot(1); NativeFixture.spawnChest = true;
                p.sendCallback = delegate {
                    target.handle = new PeerHandle { value = 2 };
                    p.peers[target.handle] = target; p.sendCallback = null;
                };
                Accept(shrine);
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                CheckRetiredShrineAudience(p);
            });
            Case("delivery-target-exact-peer-fence", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                Peer target = p.FindPeerBySlot(1); NativeFixture.spawnChest = true;
                p.sendCallback = delegate {
                    Peer replacement = new Peer { assignedSlot = target.assignedSlot, handle = target.handle,
                        originBinding = target.originBinding, participantId = target.participantId,
                        connectionGeneration = target.connectionGeneration };
                    // Keep identity admission unchanged to isolate replacement of the physical connection object.
                    p.peers[target.handle] = replacement; p.sendCallback = null;
                };
                Accept(shrine);
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                CheckRetiredShrineAudience(p);
            });
            Case("delivery-target-slot-fence", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                Peer target = p.FindPeerBySlot(1); NativeFixture.spawnChest = true;
                p.sendCallback = delegate { target.assignedSlot = 2; p.remotePlayers[2] = target; p.sendCallback = null; };
                Accept(shrine);
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                CheckRetiredShrineAudience(p);
            });
            Case("delivery-target-participant-fence", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                Peer target = p.FindPeerBySlot(1); NativeFixture.spawnChest = true;
                p.sendCallback = delegate { target.participantId = Guid.NewGuid(); p.sendCallback = null; };
                Accept(shrine);
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                CheckRetiredShrineAudience(p);
            });
            Case("observer-notconnected-recovers", delegate {
                Trio trio = new Trio(); bool disconnected = true;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] data, PeerHandle target) {
                    return disconnected && target.value == 2 ? SendResult.NotConnected : SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8);
                disconnected = false; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "adapter NotConnected erased the same observer's committed result");
            });
            Case("observer-buffer-consumed-is-not-receipt", delegate {
                Trio trio = new Trio(); bool consumed = true;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] data, PeerHandle target) {
                    return consumed && target.value == 2 ? SendResult.BufferConsumed : SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8);
                consumed = false; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "adapter buffer ownership was treated as a remote application receipt");
            });
            Case("delivery-clock-rewind", delegate {
                Trio trio = new Trio(); bool dropped = true;
                trio.dropObserver = delegate(SentPacket packet) { return dropped; };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8);
                dropped = false; Time.unscaledTime = 10; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "rewound local clock indefinitely postponed a committed delivery");
            });
            Case("delivery-original-audience-only", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                NativeFixture.spawnChest = true; Accept(shrine);
                Peer late = new Peer { assignedSlot = 2, handle = new PeerHandle { value = 2 }, originBinding = 13 };
                p.peers.Add(late.handle, late); p.remotePlayers.Add(2, late); p.participants.Add(late.participantId, late);
                for (int i = 0; i < 12; i++) { Time.unscaledTime += 0.4f; p.TickShrines(0); }
                foreach (SentPacket packet in p.sent)
                    Check(packet.target.value != 2 || (packet.packet[4] == ShrineRules.MsgState
                        && packet.packet[12] == (byte)ShrineVerdict.Recipe)
                        || (packet.packet[4] == ShrineRules.MsgUse && packet.packet.Length == ShrineRules.ChestResultSize),
                        "a later participant inherited the original transaction audience");
            });
            Case("replay-full-receipt-capacity-and-overflow", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                for (uint txn = 1; txn <= 4097; txn++)
                {
                    p.HandleShrineStatePacket(State(ShrineIdOf(shrine), txn, 0, ShrineVerdict.Granted, flags, 10));
                    p.HandleShrineUseRelayPacket(Use(shrine, 0, txn, 12, 1, 10));
                    p.DrainShrineReplays(); p.DrainShrineReplays();
                }
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 1, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(Use(shrine, 0, 1, 12, 1, 10));
                p.DrainShrineReplays(); p.DrainShrineReplays();
                Check(NativeFixture.spawns == 4096, "receipt capacity dropped admissible work or evicted an old receipt");
            });
            Case("replay-repeat-capacity-separate", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                for (int id = 100000; id < 104096; id++)
                    p.HandleShrineStatePacket(State(id, uint.MaxValue, 0, ShrineVerdict.Spent, 128, 10));
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 1, 0, ShrineVerdict.Granted, 0, 10));
                IDictionary normal = Get(p, "acceptedShrineStates") as IDictionary;
                IDictionary repeated = Get(p, "repeatedShrineStates") as IDictionary;
                Check(normal != null && repeated != null && normal.Count == 1 && repeated.Count == 4096,
                    "spent-state broadcasts consumed the legitimate transaction receipt capacity");
            });
            Case("replay-backlog-missing-dependency-fairness", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                for (int id = 100000; id < 100128; id++)
                    p.HandleShrineStatePacket(State(id, uint.MaxValue, 0, ShrineVerdict.Spent, 128, 10));
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 1, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(Use(shrine, 0, 1, 12, 1, 10));
                for (int i = 0; i < 1024; i++) p.TickShrines(0);
                Check(NativeFixture.spawns == 1 && p.pendingShrineReplays.Count <= 128,
                    "missing dependencies monopolized the active queue and starved ready committed work");
            });
            Case("replay-repeat-no-double-native-write", delegate {
                EtgMultiplayerPlugin p = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                byte flags = (byte)(128 | 16);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 1, 0, ShrineVerdict.Granted, flags, 10));
                p.DrainShrineReplays();
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), uint.MaxValue, 0, ShrineVerdict.Spent, flags, 10));
                for (int i = 0; i < 4; i++) p.TickShrines(0);
                Check(GameStatsManager.Instance.writes == 1, "spent repeat performed a second native donation write");
            });
            Case("replay-repeat-replacement-not-applied", delegate {
                EtgMultiplayerPlugin p = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                int id = ShrineIdOf(shrine); byte flags = (byte)(128 | 16);
                p.HandleShrineStatePacket(State(id, 1, 0, ShrineVerdict.Granted, flags, 10)); p.DrainShrineReplays();
                shrine.destroyed = true; BeholsterShrineController replacement = new BeholsterShrineController();
                p.HandleShrineStatePacket(State(id, uint.MaxValue, 0, ShrineVerdict.Spent, flags, 10));
                for (int i = 0; i < 4; i++) p.TickShrines(0);
                IDictionary repeated = Get(p, "repeatedShrineStates") as IDictionary;
                Check(repeated != null && !(bool)Get(repeated[id], "stateDone")
                    && ShrineUseCountOf(replacement) == 0 && GameStatsManager.Instance.writes == 1,
                    "a completed spent receipt was transferred to a replacement shrine object");
            });
            Case("replay-repeat-donation-conflict-not-applied", delegate {
                EtgMultiplayerPlugin p = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                int id = ShrineIdOf(shrine);
                p.HandleShrineStatePacket(State(id, 1, 0, ShrineVerdict.Granted, (byte)(128 | 16), 10));
                p.DrainShrineReplays();
                p.HandleShrineStatePacket(State(id, uint.MaxValue, 0, ShrineVerdict.Spent, (byte)(128 | 32), 10));
                for (int i = 0; i < 4; i++) p.TickShrines(0);
                IDictionary repeated = Get(p, "repeatedShrineStates") as IDictionary;
                Check(repeated != null && !(bool)Get(repeated[id], "stateDone")
                    && GameStatsManager.Instance.writes == 1,
                    "conflicting donation flags inherited an unrelated completed spent receipt");
            });
            Case("replay-renewal-clones-unattempted-entry", delegate {
                EtgMultiplayerPlugin p = Fresh(true);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                byte flags = ShrineUseLedger.ComposeStateFlags(ShrineOutcome.RngChest, true, 0);
                p.HandleShrineStatePacket(State(ShrineIdOf(shrine), 9, 0, ShrineVerdict.Granted, flags, 10));
                p.HandleShrineUseRelayPacket(Use(shrine, 0, 9, 12, 1, 10));
                object original = p.pendingShrineReplays[1];
                p.ClientRecoveryBlocked = true; p.TickShrines(0);
                p.ClientRecoveryBlocked = false; p.TrackShrineFloor();
                AccessTools.Method(typeof(EtgMultiplayerPlugin), "RefillShrineReplays").Invoke(p, null);
                Check(p.pendingShrineReplays.Count == 2 && !ReferenceEquals(original, p.pendingShrineReplays[1])
                    && !(bool)AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShrineLeaseCurrent")
                        .Invoke(p, new object[] { Get(original, "lease") }),
                    "replay renewal reactivated an old captured entry instead of creating new work");
            });
            Case("delivery-host-admission-without-requester", delegate {
                Trio trio = new Trio(); bool blocked = true;
                trio.pair.host.plugin.chooseSendResult = delegate(byte[] data, PeerHandle target) {
                    return blocked && target.value == 2 ? SendResult.WouldBlock : SendResult.Sent;
                };
                NativeFixture.spawnChest = true; trio.pair.Start(); trio.Finish(8);
                Check(trio.pair.client.plugin.pendingShrineUses.Count == 0, "requester setup did not settle");
                trio.pair.host.Activate();
                trio.pair.host.plugin.TransportReady = false; trio.pair.host.plugin.TickShrines(0);
                trio.pair.host.plugin.TransportReady = true; blocked = false; trio.Retry(12);
                Check(NativeFixture.spawns == 3 && NativeFixture.attempts == 1,
                    "host admission retirement lost delivery to an observer without a requester retry");
            });
            Case("delivery-callback-does-not-expand-send-budget", delegate {
                EtgMultiplayerPlugin p = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                NativeFixture.spawnChest = true; p.sendResult = SendResult.WouldBlock;
                for (int i = 0; i < 8; i++) Accept(shrine);
                Time.unscaledTime += 0.4f; p.sendAttempts.Clear(); p.sendResult = SendResult.Sent;
                bool reentered = false;
                p.sendCallback = delegate {
                    p.sendCallback = null; reentered = true;
                    MethodInfo flush = AccessTools.Method(typeof(EtgMultiplayerPlugin), "FlushShrineDeliveries");
                    if (flush != null) flush.Invoke(p, null);
                };
                p.TickShrines(0);
                Check(reentered && p.sendAttempts.Count <= 4, "nested delivery callback skipped or expanded the shared tick budget");
            });
            Case("beholster-host-old-flags-initialize-shared-recipe", delegate {
                EtgMultiplayerPlugin plugin = Fresh(false);
                GameStatsManager.Instance.m_flags.Add(GungeonFlags.SHRINE_BEHOLSTER_GUN_02);
                plugin.InitializeBeholsterRecipe();
                Check(plugin.shrineLedger.beholsterDonationMask == 2 && GameStatsManager.Instance.writes == 0,
                    "host recipe initialization changed native progress or lost old flags");
            });
            Case("beholster-recipe-wire-boundary", delegate {
                byte[] packet = ShrineRules.BuildState(ProtocolRevision, 0, 0, ShrineVerdict.Recipe, 0, 0, 0, 10, 3, 5, 2);
                ShrineStateFields fields;
                Check(ShrineRules.ReadState(packet, ProtocolRevision, out fields) && fields.donationMask == 3
                    && fields.donationRevision == 5 && fields.donationCompletedRevision == 2,
                    "valid shared recipe did not decode");
                packet[ShrineRules.StateDonationMaskOffset] = 64;
                Check(!ShrineRules.ReadState(packet, ProtocolRevision, out fields), "out-of-recipe flag admitted");
                packet[ShrineRules.StateDonationMaskOffset] = 3;
                Array.Copy(BitConverter.GetBytes(6u), 0, packet, ShrineRules.StateDonationCompletedRevisionOffset, 4);
                Check(!ShrineRules.ReadState(packet, ProtocolRevision, out fields), "future completion revision admitted");
                Array.Copy(BitConverter.GetBytes(2u), 0, packet, ShrineRules.StateDonationCompletedRevisionOffset, 4);
                packet[ShrineRules.StateShrineIdOffset] = 1;
                Check(!ShrineRules.ReadState(packet, ProtocolRevision, out fields), "recipe treated as a shrine transaction");
            });
            Case("beholster-client-eligibility-waits-for-shared-recipe", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.CurrentGun = new Gun { PickupObjectId = 1 };
                MethodInfo eligibility = AccessTools.Method(typeof(BeholsterShrineController), "CheckCanBeUsed");
                Check(!(bool)eligibility.Invoke(shrine, new object[] { player }), "client used personal flags before recipe arrived");
                GameStatsManager.Instance.m_flags.Add(GungeonFlags.SHRINE_BEHOLSTER_GUN_01);
                plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, 0,
                    ShrineVerdict.Recipe, 0, 0, 0, 10, 2, 1));
                Check((bool)eligibility.Invoke(shrine, new object[] { player }), "personal old bit overrode the shared missing slot");
                player.CurrentGun = new Gun { PickupObjectId = 2 };
                Check(!(bool)eligibility.Invoke(shrine, new object[] { player }) && GameStatsManager.Instance.writes == 0,
                    "shared existing slot allowed another donation or eligibility wrote progress");
            });
            Case("beholster-recipe-snapshot-does-not-write-personal-flags", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true);
                GameStatsManager.Instance.m_flags.Add(GungeonFlags.SHRINE_BEHOLSTER_GUN_06);
                plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, 0,
                    ShrineVerdict.Recipe, 0, 0, 0, 10, 3, 5));
                plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, 0,
                    ShrineVerdict.Recipe, 0, 0, 0, 10, 1, 4));
                Check(plugin.shrineLedger.beholsterDonationMask == 3
                    && plugin.shrineLedger.beholsterDonationRevision == 5
                    && GameStatsManager.Instance.writes == 0
                    && GameStatsManager.Instance.m_flags.SetEquals(new GungeonFlags[] { GungeonFlags.SHRINE_BEHOLSTER_GUN_06 }),
                    "world snapshot overwrote personal progress or rolled back recipe");
            });
            Case("beholster-host-native-completion-keeps-reward-and-delays", delegate {
                EtgMultiplayerPlugin plugin = Fresh(false);
                BeholsterShrineController shrine = new BeholsterShrineController();
                for (int slot = 0; slot < 5; slot++) GameStatsManager.Instance.m_flags.Add((GungeonFlags)slot);
                GameManager.Instance.PrimaryPlayer.CurrentGun = new Gun { PickupObjectId = 6 };
                Accept(shrine);
                Check(GameManager.Instance.PrimaryPlayer.awardedGuns.Count == 6
                    && GameManager.Instance.PrimaryPlayer.destroyedGuns == 0
                    && plugin.shrineLedger.beholsterDonationMask == 0
                    && shrine.visibleMask == 63 && shrine.completionSounds == 1
                    && ((WaitForSeconds)shrine.coroutines[0].Current).seconds == 0.5f,
                    "native completion reward, visibility or first delay changed");
                for (int slot = 0; slot < 6; slot++)
                {
                    shrine.AdvanceCoroutines();
                    Check(shrine.visibleMask == (byte)(63 & ~((1 << (slot + 1)) - 1)), "completion did not clear one sprite");
                    if (slot < 5) Check(((WaitForSeconds)shrine.coroutines[0].Current).seconds == 0.2f,
                        "native next delay changed");
                }
                Check(GameStatsManager.Instance.m_flags.Count == 0 && GameStatsManager.Instance.writes == 7,
                    "owner native completion did not clear its six flags exactly once");
            });
            Case("beholster-client-different-old-flags-do-not-change-shared-completion", delegate {
                Pair pair = new Pair(delegate { return new BeholsterShrineController(); });
                for (int slot = 0; slot < 5; slot++) pair.host.stats.m_flags.Add((GungeonFlags)slot);
                pair.host.Activate(); pair.host.plugin.InitializeBeholsterRecipe();
                pair.client.Activate(); pair.client.game.PrimaryPlayer.CurrentGun = new Gun { PickupObjectId = 6 };
                pair.client.plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, 0,
                    ShrineVerdict.Recipe, 0, 0, 0, 10, 31, 1));
                pair.Start(); pair.Finish();
                Check(pair.client.game.PrimaryPlayer.awardedGuns.Count == 6
                    && pair.host.game.PrimaryPlayer.awardedGuns.Count == 0
                    && pair.client.game.PrimaryPlayer.destroyedGuns == 0
                    && ((BeholsterShrineController)pair.host.shrine).visibleMask == 63,
                    "shared native completion used personal missing bits or gave observer guns");
                for (int step = 0; step < 6; step++)
                {
                    pair.client.Activate(); pair.client.shrine.AdvanceCoroutines();
                    pair.host.Activate(); pair.host.shrine.AdvanceCoroutines();
                }
                Check(pair.client.stats.m_flags.Count == 0 && pair.host.stats.m_flags.Count == 0
                    && pair.client.stats.writes == 7 && pair.host.stats.writes == 7,
                    "one side did not complete the six native clears");
            });
            Case("beholster-unfinished-donation-preserves-each-old-record", delegate {
                Pair pair = new Pair(delegate { return new BeholsterShrineController(); });
                pair.host.stats.m_flags.Add(GungeonFlags.SHRINE_BEHOLSTER_GUN_01);
                pair.client.stats.m_flags.Add(GungeonFlags.SHRINE_BEHOLSTER_GUN_02);
                pair.host.Activate(); pair.host.plugin.TickShrines(0); pair.Downlink(false);
                pair.client.Activate(); pair.client.game.PrimaryPlayer.CurrentGun = new Gun { PickupObjectId = 3 };
                pair.Start(); pair.Finish();
                Check(pair.client.game.PrimaryPlayer.destroyedGuns == 1 && pair.host.game.PrimaryPlayer.destroyedGuns == 0
                    && pair.client.game.PrimaryPlayer.awardedGuns.Count == 0 && pair.host.game.PrimaryPlayer.awardedGuns.Count == 0,
                    "unfinished donation changed the wrong inventory or awarded completion guns");
                Check(pair.host.stats.m_flags.SetEquals(new[] { GungeonFlags.SHRINE_BEHOLSTER_GUN_01, GungeonFlags.SHRINE_BEHOLSTER_GUN_03 })
                    && pair.client.stats.m_flags.SetEquals(new[] { GungeonFlags.SHRINE_BEHOLSTER_GUN_02, GungeonFlags.SHRINE_BEHOLSTER_GUN_03 })
                    && pair.host.stats.writes == 1 && pair.client.stats.writes == 1
                    && pair.host.plugin.shrineLedger.beholsterDonationMask == 5
                    && pair.client.plugin.shrineLedger.beholsterDonationMask == 5,
                    "new donation did not reach both present accounts or merged their old flags");
            });
            Case("beholster-owner-late-granted-does-not-resurrect-completed-donation", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                plugin.shrineLedger.beholsterDonationMask = 31; plugin.shrineLedger.beholsterDonationRevision = 1;
                GameManager.Instance.PrimaryPlayer.CurrentGun = new Gun { PickupObjectId = 6 };
                Accept(shrine); PendingShrineInteraction pending = plugin.Pending(shrine);
                plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, pending.shrineId,
                    ShrineVerdict.Reserved, pending.txn, plugin.mySlot, 0, plugin.binding, 31, 1));
                plugin.TickShrines(0);
                for (int step = 0; step < 6; step++) shrine.AdvanceCoroutines();
                byte flags = (byte)(ShrineRules.StateFlagSpent | (6 << ShrineRules.StateFlagDonationShift));
                plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, pending.shrineId,
                    ShrineVerdict.Granted, pending.txn, plugin.mySlot, flags, plugin.binding, 0, 2));
                plugin.DrainShrineReplays();
                Check(GameStatsManager.Instance.m_flags.Count == 0 && GameStatsManager.Instance.writes == 7
                    && shrine.completionSounds == 1 && plugin.Pending(shrine) == null,
                    "late self result repeated writes/completion or stranded pending");
            });
            Case("beholster-repeat-before-granted-is-only-world-state", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                GameStatsManager.Instance.m_flags.Add(GungeonFlags.SHRINE_BEHOLSTER_GUN_02);
                int id = ShrineIdOf(shrine); byte flags = (byte)(128 | 96);
                plugin.HandleShrineStatePacket(State(id, uint.MaxValue, 0, ShrineVerdict.Spent, flags, 10));
                plugin.DrainShrineReplays();
                plugin.HandleShrineStatePacket(State(id, 1, 0, ShrineVerdict.Granted, 16, 10));
                plugin.DrainShrineReplays();
                Check(GameStatsManager.Instance.writes == 0 && shrine.completionSounds == 0
                    && !plugin.appliedSpentShrineStates.ContainsKey(id),
                    "repeat or late nonterminal grant changed old personal progress");
                plugin.HandleShrineStatePacket(State(id, 2, 0, ShrineVerdict.Granted, flags, 10));
                plugin.DrainShrineReplays();
                Check(shrine.completionSounds == 1 && plugin.appliedSpentShrineStates.ContainsKey(id),
                    "world repeat prevented actual in-audience completion");
            });
            Case("beholster-terminal-recipe-suppresses-old-donation-event", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); BeholsterShrineController shrine = new BeholsterShrineController();
                int id = ShrineIdOf(shrine);
                plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, 0,
                    ShrineVerdict.Recipe, 0, 0, 0, 10, 0, 7, 7));
                plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, id,
                    ShrineVerdict.Granted, 1, 0, 16, 10, 1, 2));
                plugin.DrainShrineReplays();
                Check(GameStatsManager.Instance.writes == 0 && plugin.shrineLedger.beholsterDonationMask == 0,
                    "old donation resurrected after completed world recipe");
                byte flags = (byte)(128 | 96);
                plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, id,
                    ShrineVerdict.Granted, 6, 0, flags, 10, 0, 7, 7));
                plugin.DrainShrineReplays();
                Check(shrine.completionSounds == 1 && shrine.visibleMask == 63,
                    "terminal world snapshot prevented original completion event or its first visual frame");
            });
            Case("beholster-host-unrelated-gun-does-not-enter-native", delegate {
                Fresh(false); BeholsterShrineController shrine = new BeholsterShrineController();
                GameManager.Instance.PrimaryPlayer.CurrentGun = new Gun { PickupObjectId = 99 };
                Accept(shrine);
                Check(NativeFixture.attempts == 0 && GameStatsManager.Instance.writes == 0,
                    "host admitted a zero donation slot into native work");
            });
            Case("beholster-checkpoint-resets-recipe-version-on-both-ends", delegate {
                Pair pair = new Pair(delegate { return new BeholsterShrineController(); });
                foreach (Endpoint endpoint in new Endpoint[] { pair.host, pair.client })
                {
                    endpoint.Activate();
                    endpoint.plugin.shrineLedger.beholsterDonationRevision = 20;
                    endpoint.plugin.shrineLedger.beholsterCompletedRevision = 15;
                    endpoint.stats.m_flags.Add(GungeonFlags.SHRINE_BEHOLSTER_GUN_06);
                    endpoint.plugin.checkpointGenerationContext = new CheckpointNativeContext {
                        shrine = new ShrineMeta { beholsterDonationMask = 1 }
                    };
                    endpoint.plugin.InitializeBeholsterRecipe();
                    Check(endpoint.plugin.shrineLedger.beholsterDonationRevision == 1
                        && endpoint.plugin.shrineLedger.beholsterCompletedRevision == 0
                        && endpoint.plugin.shrineLedger.beholsterDonationMask == 1 && endpoint.stats.writes == 0,
                        "checkpoint shared boundary kept old version or imported personal flags");
                }
                pair.client.plugin.HandleShrineStatePacket(ShrineRules.BuildState(ProtocolRevision, 0, 0,
                    ShrineVerdict.Recipe, 0, 0, 0, 10, 3, 2));
                Check(pair.client.plugin.shrineLedger.beholsterDonationMask == 3,
                    "client ignored new host recipe after shared checkpoint reset");
            });
        }
    }
}
