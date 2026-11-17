using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool missingLeft = ReferenceEquals(left, null) || left.destroyed;
            bool missingRight = ReferenceEquals(right, null) || right.destroyed;
            return missingLeft || missingRight ? missingLeft == missingRight : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public static implicit operator bool(Object value) { return value != null; }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(Object value)
        {
            if (value == null) return;
            GameObject root = value as GameObject;
            if (root != null)
            {
                foreach (Component component in root.Components) component.destroyed = true;
                foreach (Transform child in root.transform.Children.ToArray()) Destroy(child.gameObject);
            }
            value.destroyed = true;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static GameObject Instantiate(GameObject template, Vector3 position, Quaternion rotation)
        {
            GameObject root = new GameObject(template.name + "(Clone)");
            root.transform.position = position;
            foreach (Component component in template.Components)
            {
                Component clone = root.AddComponent(component.GetType());
                PickupObject sourcePickup = component as PickupObject;
                PickupObject targetPickup = clone as PickupObject;
                if (sourcePickup != null)
                {
                    targetPickup.PickupObjectId = sourcePickup.PickupObjectId;
                    targetPickup.quality = sourcePickup.quality;
                    targetPickup.DisplayName = sourcePickup.DisplayName;
                }
                Chest sourceChest = component as Chest;
                if (sourceChest != null)
                {
                    Chest chest = (Chest)clone;
                    chest.IsLocked = sourceChest.IsLocked;
                    chest.ChestType = sourceChest.ChestType;
                }
            }
            return root;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponentInChildren<T>(); }
        public T GetComponentInParent<T>() where T : class
        {
            for (Transform node = transform; node != null; node = node.parent)
            {
                T found = node.gameObject.GetComponent<T>();
                if (found != null) return found;
            }
            return null;
        }
    }
    public class MonoBehaviour : Component
    {
        public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } }
        public Coroutine StartCoroutine(IEnumerator routine) { return ChestFixture.Start(routine); }
    }
    public class GameObject : Object
    {
        public string name;
        public Transform transform;
        public bool activeSelf = true;
        public readonly List<Component> Components = new List<Component>();
        public GameObject(string name = "fixture") { this.name = name; transform = new Transform { gameObject = this }; }
        public T AddComponent<T>() where T : Component, new() { return (T)AddComponent(typeof(T)); }
        public Component AddComponent(Type type)
        {
            Component component = (Component)Activator.CreateInstance(type);
            component.gameObject = this; Components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : class { return Components.Where(value => value != null).OfType<T>().FirstOrDefault(); }
        public T GetComponentInChildren<T>() where T : class
        {
            T found = GetComponent<T>();
            if (found != null) return found;
            foreach (Transform child in transform.Children)
            {
                found = child.gameObject.GetComponentInChildren<T>();
                if (found != null) return found;
            }
            return null;
        }
        public void SetActive(bool active) { activeSelf = active; }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Vector3 position, localScale = Vector3.one;
        public readonly List<Transform> Children = new List<Transform>();
        private Transform parentValue;
        public Transform parent
        {
            get { return parentValue; }
            set
            {
                if (parentValue != null) parentValue.Children.Remove(this);
                parentValue = value;
                if (value != null) value.Children.Add(this);
            }
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 up { get { return new Vector2(0, 1); } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
        public Vector2 normalized { get { return new Vector2(1, 0); } }
        public Vector3 ToVector3ZUp() { return this; }
        public static Vector2 Lerp(Vector2 left, Vector2 right, float amount) { return new Vector2(left.x + (right.x - left.x) * amount, left.y + (right.y - left.y) * amount); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth = 0) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 right { get { return new Vector3(1, 0); } }
        public Vector2 XY() { return this; }
        public static Vector3 operator -(Vector3 value) { return new Vector3(-value.x, -value.y, -value.z); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 Lerp(Vector3 left, Vector3 right, float amount)
        { return new Vector3(left.x + (right.x - left.x) * amount, left.y + (right.y - left.y) * amount, left.z + (right.z - left.z) * amount); }
    }
    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float horizontal, float vertical, float depth) { return identity; }
        public static Vector3 operator *(Quaternion rotation, Vector3 position) { return position; }
    }
    public struct Bounds { public Vector3 extents; }
    public struct Color { public static Color white { get { return new Color(); } } }
    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
        public static float Lerp(float left, float right, float amount) { return left + (right - left) * amount; }
        public static float SmoothStep(float left, float right, float amount) { return Lerp(left, right, amount); }
    }
    public class AnimationCurve { public float Evaluate(float value) { return value; } }
    public static class Random
    {
        public static int Reads;
        public static float Next = 0.5f;
        public static float value { [MethodImpl(MethodImplOptions.NoInlining)] get { Reads++; return Next; } }
    }
    public class WaitForSeconds { public float Seconds; public WaitForSeconds(float seconds) { Seconds = seconds; } }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 operator -(IntVector2 left, IntVector2 right) { return new IntVector2(left.x - right.x, left.y - right.y); }
}
public enum VectorConversions { Floor }
public static class ChestFixtureExtensions
{
    public static IntVector2 IntXY(this Vector3 value, VectorConversions conversion) { return new IntVector2((int)Math.Floor(value.x), (int)Math.Floor(value.y)); }
}
namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public void RegisterInteractable(object item) { }
    }
    public class CellData { public bool isOccupied; }
    public class DungeonData
    {
        private readonly Dictionary<string, CellData> cells = new Dictionary<string, CellData>();
        public CellData this[IntVector2 position]
        {
            get
            {
                string key = position.x + ":" + position.y;
                if (!cells.ContainsKey(key)) cells.Add(key, new CellData());
                return cells[key];
            }
        }
    }
    public class Dungeon { public GameObject gameObject = new GameObject("dungeon"); public DungeonData data = new DungeonData(); }
}
public interface IPlayerInteractable { }
public class tk2dSprite : Component
{
    public int spriteId;
    public object Collection;
    public float HeightOffGround;
    public Vector2 WorldCenter { get { return transform.position; } }
    public void SetSprite(int id) { spriteId = id; }
    public void SetSprite(string name) { throw new NotSupportedException("Rat note sprite not selected."); }
    public Bounds GetBounds() { return new Bounds { extents = new Vector3(0.5f, 0.5f) }; }
    public void UpdateZDepth() { }
    public static tk2dSprite AddComponent(GameObject root, object collection, int id)
    { tk2dSprite sprite = root.AddComponent<tk2dSprite>(); sprite.Collection = collection; sprite.spriteId = id; return sprite; }
}
public class NotePassiveItem : PassiveItem
{
    public int ResourcefulRatNoteIdentifier = -1;
    public string GetAppropriateSpriteName(bool isAmmonomicon) { throw new NotSupportedException(); }
}
public static class BraveUtility { public static Vector3 QuantizeVector(Vector3 value) { return value; } }
public static class SpriteOutlineManager { public static void AddOutlineToSprite(tk2dSprite sprite, Color color, float thickness) { } }
public class tk2dSpriteAnimationFrame { public int spriteId; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimationClip GetClipByName(string name)
    {
        if (name != "open" && name != "break") throw new InvalidOperationException("Unknown fixture clip " + name);
        return new tk2dSpriteAnimationClip { frames = new[] {
            new tk2dSpriteAnimationFrame { spriteId = 1 }, new tk2dSpriteAnimationFrame { spriteId = name == "open" ? 81 : 91 } } };
    }
}
public class SpeculativeRigidbody : Component
{
    public bool enabled = true;
    public Vector2 UnitBottomLeft { get { return transform.position; } }
    public Vector2 UnitTopRight { get { return transform.position; } }
}
public class EncounterTrackable : Object { public string GetModifiedDisplayName() { return "fixture item"; } }
public class PickupObject : MonoBehaviour, IPlayerInteractable
{
    public enum ItemQuality { EXCLUDED = -2, SPECIAL = -1, COMMON, D, C, B, A, S }
    public int PickupObjectId;
    public ItemQuality quality = ItemQuality.B;
    public string DisplayName = "fixture";
    public bool HasBeenStatProcessed, HasProcessedStatMods, IgnoredByRat, ClearIgnoredByRatFlagOnPickup;
    public EncounterTrackable encounterTrackable = new EncounterTrackable();
    public readonly List<object> Serialized = new List<object>();
    public void MidGameSerialize(List<object> data) { data.AddRange(Serialized); }
    public void MidGameDeserialize(List<object> data) { Serialized.Clear(); Serialized.AddRange(data); }
    public void GetRidOfMinimapIcon() { }
    public virtual void Pickup(PlayerController player) { throw new NotSupportedException("Only native gun pickup is selected."); }
}
public partial class Gun : PickupObject
{
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, IsMinusOneGun;
    public bool CanBeDropped = true, CanBeSold = true;
    public int ammo = 20, ClipShotsRemaining = 4, ClipCapacity = 6;
    public List<int> DuctTapeMergedGunIDs = new List<int>();
    public PlayerController CurrentOwner;
    private bool m_isThrown, m_isBeingEyedByRat;
    private Color m_alienPickupColor;
    public int AdjustedMaxAmmo = 100;
    public void OnSharedPickup() { }
    public bool ShouldBeDestroyedOnExistence() { return false; }
    public void HandleEncounterable(PlayerController player) { }
    public DebrisObject DropGun(float force)
    {
        HasBeenPickedUp = false; CurrentOwner = null;
        DebrisObject debris = gameObject.GetComponent<DebrisObject>() ?? gameObject.AddComponent<DebrisObject>();
        ChestFixture.Ground.Add(this);
        return debris;
    }
}
public class PassiveItem : PickupObject
{
    private bool m_pickedUpThisRun;
    public static bool RatRing;
    public static bool IsFlagSetAtAll(Type type) { return RatRing; }
    public static void DecrementFlag(PlayerController player, Type type) { RatRing = false; }
}
public class ChestTeleporterItem : PlayerItem { }
public class PlayerItem : PickupObject
{
    private bool m_pickedUpThisRun;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown, numberOfUses;
}
public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { ONE, TWO, THREE } public AmmoPickupMode mode; }
public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
public class CurrencyPickup : PickupObject { public int currencyValue; }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public class MetronomeItem : PassiveItem { }
public class RingOfResourcefulRatItem : PassiveItem { }
public class MimicGunMimicModifier : MonoBehaviour { }
public static class DuctTapeItem
{
    public static void DuctTapeGuns(Gun source, Gun target) { target.DuctTapeMergedGunIDs.Add(source.PickupObjectId); }
}
public sealed class ColdDatabaseAccess : Exception { }
public static class PickupObjectDatabase
{
    public static bool Ready;
    public static int Reads;
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id)
    {
        Reads++;
        if (!Ready) throw new ColdDatabaseAccess();
        PickupObject value; return Items.TryGetValue(id, out value) ? value : null;
    }
}
public class PlayerController : MonoBehaviour
{
    public bool HasReceivedNewGunThisFloor, CharacterUsesRandomGuns;
    public GunInventory inventory = new GunInventory();
    public void PlayEffectOnActor(GameObject effect, Vector3 offset) { }
    public void ChangeToRandomGun() { throw new NotSupportedException("Random gun character is outside fixture inputs."); }
}
public class GunInventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public Gun AddGunToInventory(Gun source, bool makeActive)
    {
        Gun clone = Object.Instantiate(source.gameObject, source.transform.position, Quaternion.identity).GetComponent<Gun>();
        clone.HasBeenPickedUp = clone.HasEverBeenAcquiredByPlayer = true;
        clone.ammo = source.ammo; AllGuns.Add(clone); return clone;
    }
}
public static class PileOfDarkSoulsPickup { public static bool IsPileOfDarkSoulsPickup; }
public static class ResourceCache { public static Object Acquire(string name) { return new GameObject(name); } }
public static class PlatformInterface { public static void SetAlienFXColor(Color color, float duration) { } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public class DebrisObject : MonoBehaviour { public bool PreventFallingInPits; }
public static class LootEngine
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DebrisObject SpawnItem(GameObject item, Vector3 position, Vector2 direction, float force,
        bool invalidUntilGrounded = true, bool doDefaultItemPoof = false, bool disableHeightBoost = false)
    {
        GameObject root = Object.Instantiate(item, position, Quaternion.identity);
        PickupObject pickup = root.GetComponent<PickupObject>();
        if (pickup != null) ChestFixture.Ground.Add(pickup);
        ChestFixture.SpawnCalls++;
        return root.GetComponent<DebrisObject>() ?? root.AddComponent<DebrisObject>();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static List<DebrisObject> SpewLoot(List<GameObject> items, Vector3 position)
    {
        ChestFixture.SpewCalls++;
        return items.Select(item => SpawnItem(item, position, Vector2.up, 0)).ToList();
    }
    public static DebrisObject DropItemWithoutInstantiating(GameObject root, Vector3 position, Vector2 direction,
        float force, bool first, bool second, bool third, bool fourth)
    {
        root.transform.position = position;
        ChestFixture.Ground.Add(root.GetComponent<PickupObject>());
        return root.GetComponent<DebrisObject>() ?? root.AddComponent<DebrisObject>();
    }
    public static T GetItemOfTypeAndQuality<T>(PickupObject.ItemQuality quality, object table) where T : PickupObject
    { return (T)PickupObjectDatabase.GetById(ChestFixture.RatReplacement); }
}
public class ChestLootTable { public List<PickupObject.ItemQuality> overrideItemQualities = new List<PickupObject.ItemQuality>(); }
public partial class Chest : MonoBehaviour
{
    public enum GeneralChestType { UNSPECIFIED, WEAPON, ITEM }
    public enum SpecialChestIdentifier { NORMAL, RAT, SECRET_RAINBOW }
    public bool IsOpen, IsBroken, pickedUp, IsRainbowChest, IsGlitched, ForceGlitchChest;
    public bool IsLocked = true, IsLockBroken, IsSealed, PreventFuse;
    public string MimicGuid;
    public float GeneratedMagnificence;
    public GeneralChestType ChestType;
    public SpecialChestIdentifier ChestIdentifier;
    public List<int> forceContentIds = new List<int>();
    public List<PickupObject> contents;
    public ChestLootTable lootTable = new ChestLootTable();
    public string openAnimName = "open", breakAnimName = "break";
    public tk2dSpriteAnimator LockAnimator;
    public tk2dSprite ShadowSprite;
    public tk2dSpriteAnimator spriteAnimator { get { return GetComponent<tk2dSpriteAnimator>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public Transform spawnTransform;
    public AnimationCurve spawnCurve = new AnimationCurve();
    private bool CheckPresentedItemTheoreticalPosition(Vector3 target, Vector3 offset) { return false; }
    private bool m_secretRainbowRevealed, m_forceDropOkayForRainbowRun;
    private RoomHandler m_room;
    public bool SecretRevealed { get { return m_secretRainbowRevealed; } }
    public bool ForceRainbowDrop { get { return m_forceDropOkayForRainbowRun; } }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Chest Spawn(Chest prefab, IntVector2 position, RoomHandler room, bool forceNoMimic)
    {
        GameObject root = Object.Instantiate(prefab.gameObject, new Vector3(position.x, position.y), Quaternion.identity);
        Chest chest = root.GetComponent<Chest>();
        chest.m_room = room; chest.HandleSpawnBehavior();
        return chest;
    }
    public void HandleSpawnBehavior()
    {
        ChestFixture.Chests.Add(this);
        Initialize();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Initialize()
    {
        if (LockAnimator == null) LockAnimator = new GameObject("lock").AddComponent<tk2dSpriteAnimator>();
        if (ShadowSprite == null) ShadowSprite = new GameObject("shadow").AddComponent<tk2dSprite>();
        GameManager.Instance.Dungeon.data[transform.position.IntXY(VectorConversions.Floor)].isOccupied = true;
        if (IsRainbowChest || UnityEngine.Random.value < 0.01f) BecomeRainbowChest();
        else if (ForceGlitchChest || UnityEngine.Random.value < 0.01f) IsGlitched = true;
        else MaybeBecomeMimic();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void BecomeRainbowChest()
    {
        IsRainbowChest = true;
        lootTable.overrideItemQualities = new List<PickupObject.ItemQuality> {
            UnityEngine.Random.value < 0.5f ? PickupObject.ItemQuality.S : PickupObject.ItemQuality.A };
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void MaybeBecomeMimic() { ChestFixture.MimicCalls++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DetermineContents(PlayerController player, int tierShift = 0)
    {
        ChestFixture.ContentRolls++;
        contents = new List<PickupObject> { PickupObjectDatabase.GetById(ChestFixture.NextContentId) };
    }
    public IEnumerator FixturePresent() { return PresentItem(); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SpewContentsOntoGround(List<Transform> transforms)
    {
        if (GameStatsManager.Instance.IsRainbowRun && !IsRainbowChest && !m_forceDropOkayForRainbowRun) return;
        for (int index = 0; index < contents.Count; index++)
            LootEngine.SpewLoot(new List<GameObject> { contents[index].gameObject }, transform.position);
    }
    public void ForceUnlock() { IsLocked = false; }
    public void RevealSecretRainbow() { m_secretRainbowRevealed = true; }
    public void RegisterChestOnMinimap(RoomHandler room) { ChestFixture.MinimapRegistrations++; }
}
public class RewardManager
{
    public Chest D_Chest, C_Chest, B_Chest, A_Chest, S_Chest, Synergy_Chest;
    public object GunsLootTable, ItemsLootTable;
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public RewardManager RewardManager = new RewardManager();
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers;
    public bool InTutorial;
    public static bool AUDIO_ENABLED;
    public static void BroadcastRoomTalkDoerFsmEvent(string name) { throw new NotSupportedException("Tutorial is outside fixture inputs."); }
}
public enum TrackedStats { ITEMS_TAKEN_BY_RAT, GUNS_PICKED_UP }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public bool IsRainbowRun;
    public int RatTaken;
    public void RegisterStatChange(TrackedStats stat, float value) { if (stat == TrackedStats.ITEMS_TAKEN_BY_RAT) RatTaken += (int)value; }
}
public class ArtfulDodgerRoomController : MonoBehaviour
{
    public PlayerController gamePlayingPlayer;
    public bool Completed = true;
    public void DoHandleReward() { throw new NotSupportedException("Only Finished phase is input to chest resume tests."); }
}
public class ProjectileData { public float range = 10f; public float speed = 10f; }
public class Projectile : MonoBehaviour { public ProjectileData baseData = new ProjectileData(); public float Speed; }
public class BounceProjModifier : MonoBehaviour { public int numberOfBounces; }
public static class BraveTime { public static float DeltaTime = 0.1f; }
public class AIAnimator { public void PlayUntilFinished(string animation, bool suppressHitStates = false) { } }
public class TalkDoerLite : MonoBehaviour
{
    public AIAnimator aiAnimator = new AIAnimator();
    public RoomHandler Room;
    public PlayerController TalkingPlayer;
    public RoomHandler GetAbsoluteParentRoom() { return Room; }
}
public class NoteDoer : MonoBehaviour
{
    public string stringKey;
    public bool alreadyLocalized;
    public GameObject InstantiateObject(RoomHandler room, IntVector2 position)
    { return new GameObject("note").AddComponent<NoteDoer>().gameObject; }
}
public static class StringTableManager { public static string GetLongString(string key) { return "stolen %ITEM"; } }
public class FsmState { }
public class Fsm { public FsmState ActiveState; public bool SuppressGlobalTransitions; public string Name; }
public class FsmStateAction
{
    public GameObject Owner;
    public Fsm Fsm;
    public FsmState State;
    public virtual void Awake() { }
    public void Finish() { }
}
namespace HutongGames.PlayMaker.Actions
{
    public partial class ThievingRatGrabby : FsmStateAction
    {
        public IEnumerator FixtureGrabby() { return HandleGrabby(); }
        public void Configure(TalkDoerLite npc) { m_talkDoer = npc; }
    }
    public class SynergraceGiveSelectedPickup : FsmStateAction { }
    public class SpawnPickup : FsmStateAction { }
}
public static class ChestFixture
{
    public static readonly List<PickupObject> Ground = new List<PickupObject>();
    public static readonly List<Chest> Chests = new List<Chest>();
    public static int SpawnCalls, SpewCalls, ContentRolls, MimicCalls, MinimapRegistrations;
    public static int NextContentId = 202, RatReplacement = 202;
    public static readonly List<Coroutine> Routines = new List<Coroutine>();
    public static int CoroutineStarts;
    public static Coroutine Start(IEnumerator routine)
    {
        Coroutine running = new Coroutine(); running.Stack.Push(routine); Routines.Add(running); CoroutineStarts++;
        Advance(running); return running;
    }
    private static void Advance(Coroutine running)
    {
        while (running.Stack.Count > 0)
        {
            IEnumerator active = running.Stack.Peek();
            if (!active.MoveNext()) { running.Stack.Pop(); continue; }
            IEnumerator nested = active.Current as IEnumerator;
            if (nested != null) { running.Stack.Push(nested); continue; }
            return;
        }
        Routines.Remove(running);
    }
    public static void Frame() { foreach (Coroutine running in Routines.ToArray()) if (Routines.Contains(running)) Advance(running); }
    public static void Frames(int count) { for (int index = 0; index < count; index++) Frame(); }
    public static void ClearObservations()
    {
        Ground.Clear(); Chests.Clear(); SpawnCalls = SpewCalls = ContentRolls = MimicCalls = MinimapRegistrations = 0;
        UnityEngine.Random.Reads = 0;
        Routines.Clear(); CoroutineStarts = 0;
    }
    public static void Drain(IEnumerator routine)
    {
        Stack<IEnumerator> stack = new Stack<IEnumerator>(); stack.Push(routine);
        for (int guard = 0; stack.Count > 0 && guard < 200; guard++)
        {
            IEnumerator active = stack.Peek();
            if (!active.MoveNext()) { stack.Pop(); continue; }
            IEnumerator nested = active.Current as IEnumerator;
            if (nested != null) stack.Push(nested);
        }
        if (stack.Count != 0) throw new InvalidOperationException("Fixture iterator exceeded bound.");
    }
}
public class Coroutine { public readonly Stack<IEnumerator> Stack = new Stack<IEnumerator>(); }
namespace EtgMultiplayer
{
    public class NpcPersonalRewardSource : MonoBehaviour { public PlayerController player; public Guid owner; }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private void TakeOverChestCarry(ChestTeleporterItem item) { }
        private bool sessionStarted = true, IsClient = true, applyingPickupState;
        private int myFloor = 1, hostFloorCounter = 1;
        private bool spawningSharedPickup;
        private sealed class NpcWinchesterGame
        {
            public int source;
            public NpcWinchesterChest rewardChest;
            public ArtfulDodgerRoomController controller;
            public NpcWinchesterPhase phase = NpcWinchesterPhase.Finished;
            public Projectile lastProjectile;
            public float waitingRemaining;
            public List<NpcWinchesterShot> shotsInFlight = new List<NpcWinchesterShot>();
        }
        private bool ClientRecoveryBlocked;
        private void InstallNpcWinchesterMachine(NpcWinchesterGame game)
        { if (game.phase != NpcWinchesterPhase.Finished) throw new NotSupportedException("Only Finished is selected."); }
        private IEnumerator ResumeNpcWinchesterReward(NpcWinchesterGame game)
        { throw new NotSupportedException("Reward state belongs to the behavior suite."); }
        private readonly List<NpcWinchesterGame> npcWinchesterGames = new List<NpcWinchesterGame>();
        private sealed class ClientJournalRestore
        {
            public PlayerController player;
            public readonly List<GameObject> created = new List<GameObject>();
        }
        private NpcWinchesterGame FindNpcWinchesterGame(int source) { return npcWinchesterGames.Find(game => game.source == source); }
        private static int NetworkRoomKey(IntVector2 position) { return position.x; }
        private static bool IsFinite(float value) { return !float.IsInfinity(value) && !float.IsNaN(value); }
        private static void RequireRecovery(bool value, string message) { if (!value) throw new InvalidDataException(message); }
        private int persistCalls;
        private bool PersistClientRecovery() { persistCalls++; return true; }
        private void LogBoth(string message) { Console.WriteLine(message); }
    }
}
