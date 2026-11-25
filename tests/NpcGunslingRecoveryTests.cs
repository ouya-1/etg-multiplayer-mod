using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using HutongGames.PlayMaker.Actions;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static GameObject Instantiate(GameObject source, Vector2 position, Quaternion rotation)
        { throw new InvalidOperationException("Passive/active creation is outside this gun fixture."); }
    }
    public class GameObject : Object
    {
        public readonly List<object> components = new List<object>();
        public T GetComponent<T>() where T : class
        { foreach (object component in components) if (component is T) return component as T; return null; }
        public T[] GetInterfaces<T>() where T : class
        {
            List<T> found = new List<T>();
            foreach (object component in components) if (component is T) found.Add(component as T);
            return found.ToArray();
        }
        public T AddComponent<T>() where T : new()
        { T component = new T(); components.Add(component); return component; }
    }
    public struct Vector2 { }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Abs(float value) { return Math.Abs(value); }
    }
}

public partial class PickupObject : UnityEngine.Object
{
    public int PickupObjectId;
    public bool PreventSaveSerialization, HasBeenStatProcessed, HasProcessedStatMods;
    public readonly GameObject gameObject = new GameObject();
    public PickupObject() { gameObject.components.Add(this); }
    public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    public virtual void Pickup(PlayerController player) { throw new InvalidOperationException("Non-gun pickup boundary."); }
}
public partial class Gun : PickupObject
{
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, UsesRechargeLikeActiveItem;
    public List<int> DuctTapeMergedGunIDs = new List<int>();
    public int ammo = 40, ClipShotsRemaining = 4, ClipCapacity = 6;
    private float m_remainingActiveCooldownAmount;
    public EncounterTrackable encounterTrackable;
    public int CurrentAmmo { get { return ammo; } }
    public int AdjustedMaxAmmo { get { return 200; } }
    public void CeaseAttack(bool allowed) { }
    public void SetCooldown(float value) { m_remainingActiveCooldownAmount = value; }
    public float Cooldown { get { return m_remainingActiveCooldownAmount; } }
}
public class PassiveItem : PickupObject { private bool m_pickedUpThisRun; }
public class ChestTeleporterItem : PlayerItem { }
public class PlayerItem : PickupObject
{
    private bool m_pickedUpThisRun;
    public bool ForceAsExtant;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown, numberOfUses;
}
public class MetronomeItem : PassiveItem { }
public class RobotArmItem : PickupObject { }
public class RobotArmBalloonsItem : PickupObject { }
public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { Full, Half, Double } public AmmoPickupMode mode; }
public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
public class CurrencyPickup : PickupObject { public int currencyValue; }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public class Bloodthirst : UnityEngine.Object { }
public enum PlayableCharacters { Pilot }
public enum ChallengeModeType { None }
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
public static class MidGameSaveData { public static bool IsInitializingPlayerData; }
public class JournalEntry { public string name; public string GetPrimaryDisplayName() { return name; } }
public class EncounterTrackable : UnityEngine.Object
{
    public static bool SuppressNextNotification;
    public JournalEntry journalData;
    public void HandleEncounter() { }
}
public class StatModifier
{
    public enum ModifyMethod { Additive }
    public PlayerStats.StatType statToBoost;
    public ModifyMethod modifyType;
    public float amount;
    public bool ignoredForSaveData;
    public bool isMeatBunBuff;
}
public class PlayerStats
{
    public enum StatType { Health }
    public void RecalculateStats(PlayerController player, bool first = false, bool second = false) { }
}
public class HealthHaver
{
    public float health = 3f, Armor = 1f;
    public float GetCurrentHealth() { return health; }
    public void ForceSetCurrentHealth(float value) { health = value; }
}
public class Consumables { public int KeyBullets, Currency; }
public class SpeculativeRigidbody { public Vector2 UnitCenter; }
public partial class Inventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public Gun Current;
    public int maxGuns = 99, destroyedGuns;
    public Gun AddGunToInventory(Gun template, bool makeActive = false)
    {
        Gun existing = AllGuns.Find(candidate => candidate.PickupObjectId == template.PickupObjectId);
        if (existing != null) { existing.ammo += template.ammo; return existing; }
        Gun created = new Gun { PickupObjectId = template.PickupObjectId,
            CanBeDropped = template.CanBeDropped, CanBeSold = template.CanBeSold,
            IsMinusOneGun = template.IsMinusOneGun, UsesRechargeLikeActiveItem = template.UsesRechargeLikeActiveItem,
            encounterTrackable = template.encounterTrackable, HasBeenPickedUp = true,
            HasEverBeenAcquiredByPlayer = true };
        created.CopyStateFrom(template);
        AllGuns.Add(created);
        if (Current == null || makeActive) Current = created;
        return created;
    }
    public void RemoveGunFromInventory(Gun gun)
    {
        if (AllGuns.Remove(gun)) destroyedGuns++;
        if (Current == gun) Current = AllGuns.Count == 0 ? null : AllGuns[0];
    }
    public void DestroyAllGuns()
    { foreach (Gun gun in new List<Gun>(AllGuns)) DestroyGun(gun); }
    public Gun GetTargetGunWithChange(int amount)
    { return AllGuns.Count == 0 ? null : AllGuns[(AllGuns.IndexOf(Current) + amount + AllGuns.Count) % AllGuns.Count]; }
    public void ChangeGun(int amount, bool newGun, bool overrideGunLock) { Current = GetTargetGunWithChange(amount); }
}
public static class DuctTapeItem
{
    public static void DuctTapeGuns(Gun source, Gun target)
    { throw new InvalidOperationException("Duct tape is outside this gun fixture."); }
}
public class PlayerController : UnityEngine.Object
{
    private StatModifier m_turboSpeedModifier, m_turboRollSpeedModifier, m_turboEnemyBulletModifier;
    private int m_selectedItemIndex;
    public readonly Inventory inventory = new Inventory();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly Consumables carriedConsumables = new Consumables();
    public readonly PlayerStats stats = new PlayerStats();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly GameObject gameObject = new GameObject();
    public Vector2 CenterPosition;
    public PlayableCharacters characterIdentity;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun,
        HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public int MasteryTokensCollectedThisRun, Blanks;
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<PickupObject> additionalItems = new List<PickupObject>();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public Gun CurrentGun { get { return inventory.Current; } }
    public PlayerItem CurrentItem { get { return activeItems.Count == 0 ? null : activeItems[m_selectedItemIndex]; } }
    public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    public void RemoveAllPassiveItems() { passiveItems.Clear(); }
    public void RemoveAllActiveItems() { activeItems.Clear(); }
    public void SwapToAlternateCostume() { IsUsingAlternateCostume = !IsUsingAlternateCostume; }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers;
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int identifier) { return Items[identifier]; }
}
public static partial class LootEngine
{
    public static void SpewLoot(GameObject item, Vector2 position)
    { throw new InvalidOperationException("Full inventory is outside this fixture."); }
}
public class TalkDoerLite { public PlayerController TalkingPlayer; }
public class Minimap
{
    public static readonly Minimap Instance = new Minimap();
    public void DeregisterRoomIcon(object room, GameObject icon) { }
}
public enum GungeonFlags
{
    GUNSLING_KING_CHALLENGE_TYPE_ONE_COMPLETE, GUNSLING_KING_CHALLENGE_TYPE_TWO_COMPLETE,
    GUNSLING_KING_CHALLENGE_TYPE_THREE_COMPLETE, GUNSLING_KING_CHALLENGE_TYPE_FOUR_COMPLETE,
    GUNSLING_KING_ACTIVE_IN_FOYER
}
public enum TrackedStats { GUNSLING_KING_CHALLENGES_FAILED }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public float failed;
    public void SetFlag(GungeonFlags flag, bool value) { if (value) flags.Add(flag); else flags.Remove(flag); }
    public bool GetFlag(GungeonFlags flag) { return flags.Contains(flag); }
    public void RegisterStatChange(TrackedStats stat, float amount) { failed += amount; }
}
public class tk2dSprite { public object Collection; public int spriteId; }
public static class ResourceCache
{
    public static object Acquire(string name)
    { GameObject icon = new GameObject(); icon.components.Add(new tk2dSprite()); return icon; }
}
public static class StringTableManager { public static string GetString(string key) { return key; } }
public class UINotificationController
{
    public enum NotificationColor { GOLD }
    public void DoCustomNotification(string header, string body, object collection, int sprite,
        NotificationColor color = NotificationColor.GOLD) { }
}
public class GameUIRoot
{
    public static readonly GameUIRoot Instance = new GameUIRoot();
    public readonly UINotificationController notificationController = new UINotificationController();
}
namespace HutongGames.PlayMaker.Actions
{
    public class FsmEvent { }
    public class FixtureFsm
    {
        public FsmEvent lastEvent;
        public void Event(FsmEvent value) { lastEvent = value; }
    }
    public class BraveFsmStateAction
    {
        public GameObject Owner;
        public readonly List<object> actions = new List<object>();
        public readonly FixtureFsm Fsm = new FixtureFsm();
        public bool finished;
        public virtual void OnEnter() { }
        public T FindActionOfType<T>() where T : class
        { foreach (object action in actions) if (action is T) return action as T; return null; }
        public void Finish() { finished = true; }
    }
    public class SelectGunslingGun { public GameObject SelectedObject; }
    public partial class SpawnGunslingGun : BraveFsmStateAction { }
    public partial class CheckGunslingChallengeComplete : BraveFsmStateAction
    {
        public GunslingChallengeType ChallengeType = GunslingChallengeType.SPECIFIC_GUN;
        public Gun GunToUsePrefab, GunToUse;
        public FsmEvent SuccessEvent = new FsmEvent(), FailEvent = new FsmEvent();
        private object m_challengeRoom;
        private GameObject m_extantIcon;
        private bool m_success = true, m_hasSucceeded;
        public int informed;
        private void InformManservantSuccess() { informed++; }
        public void Complete(bool success) { if (success) Succeed(); else Fail(); }
        public void CleanSuppliedGun() { GetRidOfSuppliedGun(); }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulRecovery { }
        private static void RestoreGunSoulRecoveryPlayer(PlayerController player, GunSoulRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("Gun Soul is outside the Gunsling inventory fixture.");
        }
        public static EtgMultiplayerPlugin Instance;
        private void TakeOverChestCarry(ChestTeleporterItem item) { }
        private const int NpcJailKeyId = 392;
        private bool applyingPickupGrant, spawningSharedPickup, hosting;
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), participantId = Guid.NewGuid();
        private uint sessionEpoch = 7;
        private byte mySlot = 1;
        private int myFloor = 1, hostFloorCounter = 1;
        private bool IsClient { get { return !hosting; } }
        private void AssertNpcTradeInventoryCapture() { }
        private void LogBoth(string message) { Console.WriteLine("MODEL_LOG " + message); }
        private static int checks, failures, errors, cases;
        private static string currentCase;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + currentCase + " " + label);
        }
        private static void RunCase(string name, Action action)
        {
            currentCase = name;
            cases++;
            try { action(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " " + error); }
        }
        private static Gun Template(int identifier, string name)
        {
            Gun gun = new Gun { PickupObjectId = identifier,
                encounterTrackable = new EncounterTrackable { journalData = new JournalEntry { name = name } } };
            gun.gameObject.components.Add(gun.encounterTrackable);
            PickupObjectDatabase.Items[identifier] = gun;
            return gun;
        }
        private static CheckGunslingChallengeComplete Spawn(PlayerController player, Gun template, bool talking)
        {
            GameObject owner = new GameObject();
            owner.components.Add(new TalkDoerLite { TalkingPlayer = talking ? player : null });
            CheckGunslingChallengeComplete checker = new CheckGunslingChallengeComplete();
            SpawnGunslingGun spawn = new SpawnGunslingGun { Owner = owner };
            spawn.actions.Add(new SelectGunslingGun { SelectedObject = template.gameObject });
            spawn.actions.Add(checker);
            spawn.OnEnter();
            Check(spawn.finished && checker.GunToUse == player.CurrentGun && checker.GunToUsePrefab == template,
                "native spawn binds selected prefab and owned gun");
            Check(player.CurrentGun.IsMinusOneGun && !player.CurrentGun.CanBeDropped && !player.CurrentGun.CanBeSold,
                "native spawn establishes all three supplied-gun semantics");
            return checker;
        }
        private static void Lifecycle(bool host, bool success, bool freshPlayer)
        {
            Instance = new EtgMultiplayerPlugin { hosting = host };
            GameStatsManager.Instance = new GameStatsManager();
            PlayerController player = new PlayerController();
            PlayerController other = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = player, AllPlayers = new[] { player, other } };
            Gun template = Template(31, "same supplied/ordinary name");
            Gun ordinary = other.inventory.AddGunToInventory(template);
            CheckGunslingChallengeComplete checker = Spawn(player, template, !host);
            Gun before = player.CurrentGun;
            before.ammo = 17;
            before.ClipShotsRemaining = 2;
            RecoveryInventory captured = CaptureRecoveryInventory(player);
            Check((captured.guns[0].state.flags & 16) != 0, "capture records marker from runtime gun");
            RecoveryInventory saved = DecodeRecoveryInventory(EncodeRecoveryInventory(captured));
            Check(saved != null && (saved.guns[0].state.flags & 16) != 0, "inventory and pickup codecs retain marker");
            if (saved == null) throw new InvalidDataException("Captured inventory did not decode.");
            if (freshPlayer) player = new PlayerController();
            Instance = new EtgMultiplayerPlugin { hosting = host };
            GameManager.Instance.PrimaryPlayer = player;
            GameManager.Instance.AllPlayers = new[] { other, player };
            Instance.ApplyRecoveryInventory(player, saved);
            Gun restored = player.CurrentGun;
            Check(restored != before && restored != template, "real recovery replaces owned object from database prefab");
            Check(restored.IsMinusOneGun && !restored.CanBeDropped && !restored.CanBeSold,
                "restored supplied gun retains marker and drop/sale restrictions");
            Check(restored.ammo == 17 && restored.ClipShotsRemaining == 2, "existing ammo and clip restoration retained");
            Check(!template.IsMinusOneGun && template.CanBeDropped && template.CanBeSold,
                "source prefab remains ordinary");
            Check(checker.GunToUse == before && checker.GunToUse != restored, "cleanup receives original stale gun reference");
            checker.Complete(success);
            Check(player.inventory.AllGuns.Count == 0 && restored.gameObject.destroyed,
                "native result removes recovered supplied gun by marker and journal name");
            Check(other.inventory.AllGuns.Count == 1 && other.CurrentGun == ordinary
                && ordinary.CanBeDropped && ordinary.CanBeSold && !ordinary.IsMinusOneGun,
                "same-ID ordinary gun on another native player survives cleanup");
            Check(checker.GunToUse == null && checker.GunToUsePrefab == null, "native cleanup clears checker gun references");
            Check(checker.finished && checker.Fsm.lastEvent == (success ? checker.SuccessEvent : checker.FailEvent),
                "native success/fail method reaches its event and Finish");
            Check(GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLING_KING_CHALLENGE_TYPE_THREE_COMPLETE) == success
                && GameStatsManager.Instance.failed == (success ? 0f : 1f) && checker.informed == (success ? 1 : 0),
                "native result branches retain their flags/stat and modeled notification boundary");
            int destroyed = player.inventory.destroyedGuns;
            checker.CleanSuppliedGun();
            Check(player.inventory.destroyedGuns == destroyed, "second cleanup does not consume another gun");
            Check(!Instance.applyingRecovery && !Instance.applyingPickupState && !Instance.applyingPickupGrant
                && !Instance.spawningSharedPickup && !MidGameSaveData.IsInitializingPlayerData
                && !EncounterTrackable.SuppressNextNotification, "real recovery releases temporary scopes");
        }
        private static void OrdinaryAndLegacy()
        {
            foreach (bool restricted in new[] { false, true })
            {
                Instance = new EtgMultiplayerPlugin();
                Gun template = Template(31, "ordinary same-ID control");
                template.CanBeDropped = template.CanBeSold = !restricted;
                PlayerController source = new PlayerController();
                source.inventory.AddGunToInventory(template);
                RecoveryInventory captured = CaptureRecoveryInventory(source);
                Check((captured.guns[0].state.flags & 16) == 0, "ordinary same-ID gun is never inferred to be supplied");
                captured.guns[0].state.flags &= 15;
                RecoveryInventory legacy = DecodeRecoveryInventory(EncodeRecoveryInventory(captured));
                PlayerController restored = new PlayerController();
                GameManager.Instance = new GameManager { PrimaryPlayer = restored, AllPlayers = new[] { restored } };
                Instance.ApplyRecoveryInventory(restored, legacy);
                Gun gun = restored.CurrentGun;
                Check(!gun.IsMinusOneGun && gun.CanBeDropped == !restricted && gun.CanBeSold == !restricted,
                    "legacy zero high bit leaves prefab drop/sale rules intact restricted=" + restricted);
                CheckGunslingChallengeComplete checker = new CheckGunslingChallengeComplete { GunToUsePrefab = template };
                checker.CleanSuppliedGun();
                Check(restored.CurrentGun == gun && !gun.gameObject.destroyed, "legacy ordinary gun is not cleaned as supplied");
            }
        }
        private static void CodecFlags()
        {
            Gun template = Template(600, "non-table ID semantic control");
            foreach (byte low in new byte[] { 0, 1, 2, 4, 8, 15 })
            {
                PickupState state = new PickupState { kind = 1, pickupId = template.PickupObjectId, flags = (byte)(low | 16) };
                byte[] encoded = EncodePickupState(state);
                PickupState decoded = DecodePickupState(encoded, 0, encoded.Length);
                Check(decoded != null && decoded.flags == state.flags, "defined bit16 preserves low flags=" + low);
                foreach (byte invalid in new byte[] { 32, 64, 128 })
                {
                    byte[] bad = (byte[])encoded.Clone();
                    bad[3] |= invalid;
                    Check(DecodePickupState(bad, 0, bad.Length) == null, "undefined bit rejected=" + invalid + " low=" + low);
                }
            }
            Instance = new EtgMultiplayerPlugin();
            PlayerController player = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = player, AllPlayers = new[] { player } };
            CheckGunslingChallengeComplete checker = Spawn(player, template, true);
            RecoveryInventory saved = DecodeRecoveryInventory(EncodeRecoveryInventory(CaptureRecoveryInventory(player)));
            Instance.ApplyRecoveryInventory(player, saved);
            Check(player.CurrentGun.IsMinusOneGun && !player.CurrentGun.CanBeDropped && !player.CurrentGun.CanBeSold,
                "semantic marker works independently of the five actual loot-table IDs");
            checker.CleanSuppliedGun();
            Check(player.inventory.AllGuns.Count == 0, "non-table semantic control reaches native cleanup");
        }
        private static void NativeSerializationBoundary()
        {
            Gun source = new Gun { IsMinusOneGun = true, CanBeDropped = false, CanBeSold = false,
                UsesRechargeLikeActiveItem = true };
            source.SetCooldown(2.5f);
            List<object> data = new List<object>();
            source.MidGameSerialize(data);
            Gun restored = new Gun { UsesRechargeLikeActiveItem = true };
            restored.MidGameDeserialize(data);
            Check(data.Count == 1 && restored.Cooldown == 2.5f, "extracted native serializer still transfers recharge cooldown");
            Check(!restored.IsMinusOneGun && restored.CanBeDropped && restored.CanBeSold,
                "native serializer alone omits marker and restrictions");
            restored.CopyStateFrom(source);
            Check(!restored.IsMinusOneGun && restored.CanBeDropped && restored.CanBeSold,
                "native CopyStateFrom does not preserve supplied-gun semantics");
        }
        public static int RunGunslingRecoveryCases()
        {
            Console.WriteLine("Extracted product recovery and native Spawn/serialization/result cleanup; Unity and FSM persistence excluded.");
            foreach (bool host in new[] { false, true })
                foreach (bool success in new[] { false, true })
                    foreach (bool fresh in new[] { false, true })
                        RunCase("host=" + host + " success=" + success + " freshPlayer=" + fresh,
                            delegate { Lifecycle(host, success, fresh); });
            RunCase("ordinary-and-legacy", OrdinaryAndLegacy);
            RunCase("codec-defined-and-undefined-bits", CodecFlags);
            RunCase("native-serialization-boundary", NativeSerializationBoundary);
            Console.WriteLine("NPC-GUNSLING-RECOVERY cases=" + cases + " checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
    public static class NpcGunslingRecoveryTests
    { public static int Main() { return EtgMultiplayerPlugin.RunGunslingRecoveryCases(); } }
}
