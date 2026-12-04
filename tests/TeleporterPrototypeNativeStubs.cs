using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public IntVector2 ToIntVector2() { return new IntVector2((int)x, (int)y); }
        public Vector3 ToVector3ZisY() { return new Vector3(x, y, y); }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object other) { return other is Vector2 && this == (Vector2)other; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public override string ToString() { return x + "," + y; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
        public static T Instantiate<T>(T prefab, Vector3 position, Quaternion rotation) where T : Object
        {
            var instance = new GameObject { name = ((GameObject)(Object)prefab).name };
            instance.transform.position = position;
            return (T)(Object)instance;
        }
    }
    public struct Quaternion { public static Quaternion identity; }
    public struct Color { public static Color white; }
    public class GameObject : Object { public string name; public Transform transform = new Transform(); }
    public class Transform { public Vector3 position; }
    public class MonoBehaviour : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public void StartCoroutine(IEnumerator routine) { FixtureScheduler.Start(routine); }
    }
    public class WaitForSeconds
    {
        public float seconds;
        public WaitForSeconds(float value) { seconds = value; }
    }
    public static class Time { public static float unscaledTime; public static float realtimeSinceStartup { get { return unscaledTime; } } }
    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(value, maximum)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
    public static class Random
    {
        private static Queue<float> values = new Queue<float>();
        private static Queue<int> ranges = new Queue<int>();
        public static int ValueReads, RangeReads;
        public static readonly List<string> Calls = new List<string>();
        public static void Set(float value, params int[] sequence)
        {
            values = new Queue<float>();
            for (int index = 0; index < 16; index++) values.Enqueue(value);
            ranges = new Queue<int>(sequence);
            ValueReads = RangeReads = 0;
            Calls.Clear();
        }
        public static float value
        {
            get
            {
                ValueReads++;
                if (values.Count == 0) throw new InvalidOperationException("Unexpected extra Random.value");
                float result = values.Dequeue();
                Calls.Add("value:" + result);
                return result;
            }
        }
        public static int Range(int minimum, int maximum)
        {
            RangeReads++;
            int result = ranges.Count == 0 ? 0 : ranges.Dequeue();
            if (result < minimum || result >= maximum) throw new InvalidOperationException("Fixed RNG outside native bounds");
            Calls.Add("range:" + minimum + ":" + maximum + ":" + result);
            return result;
        }
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public Vector2 ToCenterVector2() { return new Vector2(x + 0.5f, y + 0.5f); }
    public static IntVector2 operator +(IntVector2 left, IntVector2 right) { return new IntVector2(left.x + right.x, left.y + right.y); }
    public override string ToString() { return x + "," + y; }
}
public enum CellTypes { FLOOR }
public enum CustomSynergyType { DOUBLE_TELEPORTERS }
public enum GungeonFlags { ITEMSPECIFIC_YELLOW_CHAMBER }
public static class GlobalDungeonData
{
    public enum ValidTilesets { CASTLEGEON, GUNGEON, MINEGEON, CATACOMBGEON, FORGEGEON, HELLGEON, SEWERGEON, CATHEDRALGEON, RATGEON }
}
public class PrototypeDungeonRoom
{
    public enum RoomCategory { NORMAL, REWARD, SPECIAL, BOSS, CONNECTOR }
    public enum RoomNormalSubCategory { COMBAT, TRAP }
}
public class SecretDoor
{
    public int Opens;
    public void BreakOpen() { Opens++; FixtureEvents.Items.Add("secret-open"); }
}
public class SecretRoomManager
{
    public List<SecretDoor> doorObjects = new List<SecretDoor> { new SecretDoor() };
    public int Broken;
    public void HandleDoorBrokenOpen(SecretDoor door) { Broken++; door.BreakOpen(); }
}
namespace Dungeonator
{
    public class RoomArea
    {
        public IntVector2 basePosition, dimensions = new IntVector2(10, 10);
        public string PrototypeRoomName;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        public PrototypeDungeonRoom.RoomNormalSubCategory PrototypeRoomNormalSubcategory;
        public bool IsProceduralRoom;
    }
    public class RoomHandler
    {
        public enum ActiveEnemyType { All, RoomClear }
        public enum NPCSealState { SealNone }
        public RoomArea area = new RoomArea();
        public bool CompletelyPreventLeaving, IsSecretRoom, IsShop, IsStandardRoom, EverHadEnemies, enemies;
        public bool IsSealed, Escapable = true;
        public bool forceTeleportersActive;
        public NPCSealState npcSealState;
        public SecretRoomManager secretRoomManager;
        public List<RoomHandler> DarkSoulsRoomResetDependencies;
        public int Unlocks, Resets;
        public readonly List<AIActor> Actors = new List<AIActor>();
        public IntVector2? Cell;
        public void EnsureUpstreamLocksUnlocked() { Unlocks++; FixtureEvents.Items.Add("unlock:" + area.PrototypeRoomName); }
        public bool HasActiveEnemies(ActiveEnemyType kind) { return enemies; }
        public AIActor GetRandomActiveEnemy() { return Actors[0]; }
        public List<AIActor> GetActiveEnemies(ActiveEnemyType kind) { return Actors; }
        public bool CanBeEscaped() { return Escapable; }
        public IntVector2? GetRandomAvailableCell(IntVector2 size, CellTypes type) { return Cell; }
        public void ResetPredefinedRoomLikeDarkSouls() { Resets++; }
        public void UnsealRoom() { }
    }
    public class DungeonData
    {
        public List<RoomHandler> rooms = new List<RoomHandler>();
        public RoomHandler Entrance;
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position)
        {
            foreach (RoomHandler room in rooms)
                if (position.x >= room.area.basePosition.x && position.x < room.area.basePosition.x + room.area.dimensions.x
                    && position.y >= room.area.basePosition.y && position.y < room.area.basePosition.y + room.area.dimensions.y) return room;
            return null;
        }
    }
    public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
    public class Dungeon
    {
        public DungeonData data = new DungeonData();
        public TileIndices tileIndices = new TileIndices();
    }
}
public static class FixtureRoomExtensions
{
    public static RoomHandler GetAbsoluteRoom(this Vector2 position) { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(position.ToIntVector2()); }
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return ((Vector2)position).GetAbsoluteRoom(); }
}
public class GameLevelDefinition { public float enemyHealthMultiplier = 1f; }
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public GameType CurrentGameType;
    public bool InTutorial, IsLoadingLevel;
    public GameLevelDefinition Definition = new GameLevelDefinition();
    public int NextLoads, CustomLoads;
    public string CustomScene;
    public static GlobalDungeonData.ValidTilesets? SavedTileset;
    public GameLevelDefinition GetLastLoadedLevelDefinition() { return Definition; }
    public void DelayedLoadNextLevel(float delay) { NextLoads++; FixtureEvents.Items.Add("load-next"); }
    public void DelayedLoadCustomLevel(float delay, string scene) { CustomLoads++; CustomScene = scene; FixtureEvents.Items.Add("load:" + scene); }
    public static void DoMidgameSave(GlobalDungeonData.ValidTilesets tileset) { SavedTileset = tileset; FixtureEvents.Items.Add("save"); }
    public PlayerController GetOtherPlayer(PlayerController player) { return player == PrimaryPlayer ? SecondaryPlayer : PrimaryPlayer; }
}
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int EyeFlags;
    public void SetFlag(GungeonFlags flag, bool value) { if (value) EyeFlags++; }
}
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public int Fades, WhiteFlashes;
    public void FadeToBlack(float duration) { Fades++; FixtureEvents.Items.Add("fade"); }
    public void FadeToColor(float duration, Color color, bool reverse, float hold = 0f) { WhiteFlashes++; }
}
public static class AkSoundEngine
{
    public static void PostEvent(string name, GameObject target) { FixtureEvents.Items.Add("sound:" + name); }
}
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal }
public class HealthHaver : UnityEngine.Object
{
    public bool IsAlive = true, IsBoss;
    public int Hits;
    public Action OnDamage;
    public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types, DamageCategory category, bool ignoreInvulnerabilityFrames)
    {
        Hits++; if (OnDamage != null) OnDamage();
    }
}
public class SpeculativeRigidbody : UnityEngine.Object
{
    public Vector2 Velocity = new Vector2(4, 3), UnitBottomLeft, UnitTopRight;
    public PlayerController Player;
    private Position position;
    public Position Position
    {
        get { return position; }
        set { position = value; Player.transform.position = value.Point; Player.CurrentRoom = value.Point.GetAbsoluteRoom(); Player.Movements++; }
    }
}
public struct Position
{
    public Vector2 Point;
    public Position(Vector2 point) { Point = point; }
}
public class EnemySprite { public Vector2 WorldBottomLeft, WorldTopRight; }
public class AIActor
{
    public bool IsNormalEnemy = true;
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public EnemySprite sprite = new EnemySprite();
    public Vector2 CenterPosition = new Vector2(24, 4);
}
public class KnockbackDoer
{
    public int Invulnerabilities;
    public void TriggerTemporaryKnockbackInvulnerability(float seconds) { Invulnerabilities++; }
}
public class Actor : MonoBehaviour
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
}
public class PlayerStats
{
    public enum StatType { Coolness, Curse }
    public float Coolness, Curse;
    public float GetStatValue(StatType type) { return type == StatType.Coolness ? Coolness : Curse; }
}
public partial class PlayerController : Actor
{
    public enum EscapeSealedRoomStyle { NONE, DEATH_SEQUENCE, ESCAPE_SPIN, GRIP_MASTER, TELEPORTER }
    public RoomHandler CurrentRoom;
    public RoomHandler TeleportTarget;
    public HealthHaver healthHaver = new HealthHaver();
    public PlayerStats stats = new PlayerStats();
    public bool IsInCombat, Synergy, ChamberOfEvil, IsInMinecart;
    public float RealtimeEnteredCurrentRoom = -5f;
    public int Teleports, Warps, Reunions, Movements;
    public bool PauseTeleport;
    public IEnumerator TeleportRoutine;
    private object m_lastInteractionTarget;
    public Vector2 CenterPosition { get { return transform.position; } }
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return Synergy; }
    public void TeleportToPoint(Vector2 position, bool useDefaultTeleportVFX)
    {
        Teleports++; TeleportTarget = position.GetAbsoluteRoom();
        specRigidbody.Player = this;
        TeleportRoutine = HandleTeleportToPoint(position, null, null, null);
        StartCoroutine(TeleportRoutine);
        FixtureEvents.Items.Add("teleport");
    }
    public void WarpToPoint(Vector2 position) { Warps++; transform.position = position; CurrentRoom = position.GetAbsoluteRoom(); }
    public void ReuniteWithOtherPlayer(PlayerController player) { Reunions++; }
    private RoomHandler GetPreviousRoom(RoomHandler room) { throw new InvalidOperationException("Unscoped previous-room fallback"); }
    private IEnumerator HandleResetAndRespawn_CR(RoomHandler target, RoomHandler source, bool heal, EscapeSealedRoomStyle style)
    {
        throw new InvalidOperationException("Unscoped non-teleporter respawn");
    }
}
public class ItemSprite { public void SetSprite(string name) { } }
public class PickupObject : MonoBehaviour
{
    public int PickupObjectId;
    public ItemSprite sprite = new ItemSprite();
}
public partial class PlayerItem : PickupObject
{
    public PlayerController LastOwner;
    public float damageCooldown = 100f, timeCooldown, remainingDamageCooldown, remainingTimeCooldown;
    public int roomCooldown, remainingRoomCooldown;
    public string OnCooldownSprite;
    public bool IsActive, AllowDamageCooldownOnActive;
    public float CurrentDamageCooldown { get { return remainingDamageCooldown; } }
    public virtual bool CanBeUsed(PlayerController user) { return true; }
    protected virtual void DoEffect(PlayerController user) { }
    public void FixtureUse(PlayerController user) { DoEffect(user); ForceApplyCooldown(user); }
    public bool FixtureTryUse(PlayerController user)
    {
        if (!CanBeUsed(user) || remainingRoomCooldown > 0 || remainingTimeCooldown > 0f || remainingDamageCooldown > 0f) return false;
        FixtureUse(user); return true;
    }
}
public class ChamberOfEvilItem { }
public class PassiveItem : PickupObject
{
    public static bool IsFlagSetForCharacter(PlayerController owner, Type type) { return owner.ChamberOfEvil; }
}
public partial class TeleporterPrototypeItem : PlayerItem
{
    public int EffectCalls, EyeCalls;
    private void PlayTeleporterEffect(PlayerController player) { EffectCalls++; FixtureEvents.Items.Add("beam"); }
    private IEnumerator HandleCreepyEyeWarp(PlayerController player)
    {
        EyeCalls++;
        yield return new WaitForSeconds(0.25f);
    }
}
public class TargetedAttackPlayerItem : PlayerItem { public float maxDistance; }
public class DirectionalAttackActiveItem : PlayerItem { public float startDistance; }
public static class ChestTeleporterItem
{
    public static RoomHandler BossFoyer;
    public static RoomHandler FindBossFoyer() { return BossFoyer; }
}
public static class PickupObjectDatabase
{
    public static PickupObject Item;
    public static PickupObject GetById(int id) { return Item != null && Item.PickupObjectId == id ? Item : null; }
}
public class Projectile : UnityEngine.Object
{
    public Transform transform = new Transform();
    public int Deaths;
    public void DieInAir() { Deaths++; StaticReferenceManager.Projectiles.Remove(this); }
}
public static class StaticReferenceManager
{
    public static readonly List<Projectile> Projectiles = new List<Projectile>();
    public static ReadOnlyCollection<Projectile> AllProjectiles { get { return Projectiles.AsReadOnly(); } }
}
public static class FixtureEvents { public static readonly List<string> Items = new List<string>(); }
public static class FixtureScheduler
{
    private sealed class Pending
    {
        public IEnumerator Routine;
        public float Due;
        public EtgMultiplayer.EtgMultiplayerPlugin Owner;
        public GameManager Manager;
    }
    private static readonly List<Pending> pending = new List<Pending>();
    public static void Reset() { pending.Clear(); Time.unscaledTime = 0f; }
    public static void Start(IEnumerator routine)
    {
        var entry = new Pending { Routine = routine, Owner = EtgMultiplayer.EtgMultiplayerPlugin.Instance, Manager = GameManager.Instance };
        if (Advance(entry)) pending.Add(entry);
    }
    private static bool Advance(Pending entry)
    {
        if (!entry.Routine.MoveNext()) return false;
        WaitForSeconds delay = entry.Routine.Current as WaitForSeconds;
        entry.Due = Time.unscaledTime + (delay == null ? 0.001f : delay.seconds);
        return true;
    }
    public static void Tick(float elapsed)
    {
        Time.unscaledTime += elapsed;
        foreach (Pending entry in pending.ToArray())
            if (entry.Due <= Time.unscaledTime)
            {
                PlayerController player = entry.Manager.PrimaryPlayer;
                if (player.PauseTeleport && ReferenceEquals(entry.Routine, player.TeleportRoutine)) continue;
                var previous = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
                GameManager manager = GameManager.Instance;
                EtgMultiplayer.EtgMultiplayerPlugin.Instance = entry.Owner;
                GameManager.Instance = entry.Manager;
                try { if (!Advance(entry)) pending.Remove(entry); }
                finally { EtgMultiplayer.EtgMultiplayerPlugin.Instance = previous; GameManager.Instance = manager; }
            }
    }
}
