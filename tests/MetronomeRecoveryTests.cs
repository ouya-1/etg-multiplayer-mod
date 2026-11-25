using System;
using System.Collections.Generic;
using System.IO;
using EtgMultiplayer;

namespace UnityEngine
{
    public class Object
    {
        public static GameObject Instantiate(GameObject source, Vector2 point, Quaternion rotation)
        {
            FixtureNative.Creates++;
            PickupObject item = source.pickup is MetronomeItem ? (PickupObject)new MetronomeItem()
                : source.pickup is PassiveItem ? (PickupObject)new PassiveItem() : new PlayerItem();
            item.PickupObjectId = source.pickup.PickupObjectId;
            return item.gameObject;
        }
        public static void Destroy(object value) { }
    }
    public class GameObject
    {
        public PickupObject pickup;
        public T GetComponent<T>() where T : class { return pickup as T; }
        public T AddComponent<T>() where T : new() { return new T(); }
    }
    public struct Vector2 { public static Vector2 zero { get { return new Vector2(); } } }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Abs(float value) { return Math.Abs(value); }
    }
}

public static class FixtureNative
{
    public static int Creates, Clears, Selections, BreakSounds, BreakEffects;
    public static bool LastSelectionWasInitialization;
    public static bool FailFinalSelection;
    public static void Reset()
    {
        Creates = Clears = Selections = BreakSounds = BreakEffects = 0;
        LastSelectionWasInitialization = false;
        FailFinalSelection = false;
    }
}

public class PickupObject
{
    public int PickupObjectId;
    public bool PreventSaveSerialization, HasBeenStatProcessed, HasProcessedStatMods;
    public UnityEngine.GameObject gameObject;
    public PickupObject() { gameObject = new UnityEngine.GameObject { pickup = this }; }
    public virtual void MidGameSerialize(List<object> values) { }
    public virtual void MidGameDeserialize(List<object> values) { }
    public virtual void Pickup(PlayerController player) { }
}
public class Gun : PickupObject
{
    public List<int> DuctTapeMergedGunIDs = new List<int>();
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer;
    public bool IsMinusOneGun, CanBeDropped = true, CanBeSold = true;
    public int ammo, ClipShotsRemaining, ClipCapacity = 6;
    public float ExtraValue;
    public void CeaseAttack(bool allowed) { }
    public override void MidGameSerialize(List<object> values) { values.Add(ExtraValue); }
    public override void MidGameDeserialize(List<object> values) { ExtraValue = (float)values[0]; }
}
public class PassiveItem : PickupObject
{
    private bool m_pickedUpThisRun;
    public PlayerController Owner;
    public override void Pickup(PlayerController player)
    {
        Owner = player;
        m_pickedUpThisRun = true;
        player.passiveItems.Add(this);
    }
    public bool PickedThisRun { get { return m_pickedUpThisRun; } }
}
public class ChestTeleporterItem : PlayerItem { }
public class PlayerItem : PickupObject
{
    private bool m_pickedUpThisRun;
    public bool ForceAsExtant;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown, numberOfUses;
    public override void Pickup(PlayerController player)
    {
        m_pickedUpThisRun = true;
        player.activeItems.Add(this);
    }
    public bool PickedThisRun { get { return m_pickedUpThisRun; } }
}
public class MetronomeItem : PassiveItem
{
    public int Kills;
    public Gun LinkedGun;
    public float Multiplier { get { return Math.Min(3f, 1f + Kills * 0.05f); } }
    public override void Pickup(PlayerController player)
    {
        base.Pickup(player);
        LinkedGun = player.CurrentGun;
        player.GunChanged += ObserveSelection;
    }
    public void Unsubscribe() { Owner.GunChanged -= ObserveSelection; }
    private void ObserveSelection(Gun previous, Gun selected, bool initializing)
    {
        bool ordinaryChange = previous != selected && !initializing;
        if (ordinaryChange && !Owner.CharacterUsesRandomGuns && !Owner.inventory.GunChangeForgiveness)
        {
            if (Kills > 0) { FixtureNative.BreakSounds++; FixtureNative.BreakEffects++; }
            Kills = 0;
            Owner.stats.RecalculateStats(Owner, false, false);
        }
        LinkedGun = selected;
    }
    public override void MidGameSerialize(List<object> values)
    {
        if (LinkedGun == null) return;
        values.Add(LinkedGun.PickupObjectId);
        values.Add(Kills);
    }
    public override void MidGameDeserialize(List<object> values)
    {
        if (Owner == null || values.Count != 2) return;
        Kills = (int)values[1];
        foreach (Gun candidate in Owner.inventory.AllGuns)
            if (candidate.PickupObjectId == (int)values[0]) LinkedGun = candidate;
    }
}
public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { Full, Half, Double } public AmmoPickupMode mode; }
public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
public class CurrencyPickup : PickupObject { public int currencyValue; }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public class Bloodthirst { }
public enum PlayableCharacters { Pilot }
public enum ChallengeModeType { None }
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
public static class MidGameSaveData { public static bool IsInitializingPlayerData; }
public static class EncounterTrackable { public static bool SuppressNextNotification; }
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
    public float DamageMultiplier = 1f;
    public void RecalculateStats(PlayerController player, bool first, bool second)
    {
        DamageMultiplier = 1f;
        foreach (PassiveItem item in player.passiveItems)
            if (item is MetronomeItem) DamageMultiplier *= ((MetronomeItem)item).Multiplier;
    }
}
public class HealthHaver
{
    public float Health = 3f, Armor = 1f;
    public float GetCurrentHealth() { return Health; }
    public void ForceSetCurrentHealth(float health) { Health = health; }
}
public class Consumables { public int KeyBullets, Currency; }
public class Inventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public PlayerController Owner;
    public Gun Current;
    public bool GunChangeForgiveness;
    public Gun AddGunToInventory(Gun template, bool makeActive)
    {
        Gun created = new Gun { PickupObjectId = template.PickupObjectId };
        AllGuns.Add(created);
        if (AllGuns.Count == 1) { Current = created; ChangeGun(0, true, false); }
        if (makeActive) ChangeGun(AllGuns.Count - 1 - AllGuns.IndexOf(Current), true, false);
        return created;
    }
    public void DestroyAllGuns() { AllGuns.Clear(); Current = null; FixtureNative.Clears++; }
    public Gun GetTargetGunWithChange(int amount)
    {
        return AllGuns.Count == 0 ? null : AllGuns[(AllGuns.IndexOf(Current) + amount + AllGuns.Count) % AllGuns.Count];
    }
    public void ChangeGun(int amount, bool newGun, bool overrideGunLock)
    {
        Gun previous = Current;
        Current = GetTargetGunWithChange(amount);
        FixtureNative.Selections++;
        FixtureNative.LastSelectionWasInitialization = newGun;
        Owner.stats.RecalculateStats(Owner, false, false);
        Owner.PublishSelection(previous, Current, newGun);
        if (FixtureNative.FailFinalSelection && AllGuns.Count > 1)
            throw new InvalidOperationException("modeled-final-selection-failure");
    }
}
public static class DuctTapeItem
{
    public static void DuctTapeGuns(Gun source, Gun target) { target.DuctTapeMergedGunIDs.Add(source.PickupObjectId); }
}
public class PlayerController
{
    private StatModifier m_turboSpeedModifier, m_turboRollSpeedModifier, m_turboEnemyBulletModifier;
    private int m_selectedItemIndex;
    public Inventory inventory;
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly Consumables carriedConsumables = new Consumables();
    public readonly PlayerStats stats = new PlayerStats();
    public readonly UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public UnityEngine.Vector2 CenterPosition;
    public PlayableCharacters characterIdentity;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun,
        HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public int MasteryTokensCollectedThisRun, Blanks;
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public event Action<Gun, Gun, bool> GunChanged;
    public PlayerController() { inventory = new Inventory { Owner = this }; }
    public Gun CurrentGun { get { return inventory.Current; } }
    public PlayerItem CurrentItem { get { return activeItems.Count == 0 ? null : activeItems[m_selectedItemIndex]; } }
    public T GetComponent<T>() where T : class { return null; }
    public void PublishSelection(Gun previous, Gun current, bool newGun)
    { if (GunChanged != null) GunChanged(previous, current, newGun); }
    public void RemoveAllPassiveItems()
    {
        foreach (PassiveItem item in passiveItems) if (item is MetronomeItem) ((MetronomeItem)item).Unsubscribe();
        passiveItems.Clear();
    }
    public void RemoveAllActiveItems() { activeItems.Clear(); }
    public void SwapToAlternateCostume() { IsUsingAlternateCostume = !IsUsingAlternateCostume; }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int identifier) { return Items[identifier]; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulRecovery { }
        private static void RestoreGunSoulRecoveryPlayer(PlayerController player, GunSoulRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("Gun Soul is outside the Metronome fixture.");
        }
        private static byte CaptureNpcOxItems(PlayerController player) { return 0; }
        private const int NpcJailKeyId = 392;
        public static EtgMultiplayerPlugin Instance;
        private void TakeOverChestCarry(ChestTeleporterItem item) { }
        private bool applyingPickupGrant, spawningSharedPickup, hosting;
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), participantId = Guid.NewGuid();
        private uint sessionEpoch = 7;
        private byte mySlot = 1;
        private int myFloor = 1, hostFloorCounter = 1;
        private bool IsClient { get { return !hosting; } }
        private void AssertNpcTradeInventoryCapture() { }
        private void LogBoth(string message) { Console.WriteLine("MODEL_LOG " + message); }
        private static int checks, failures;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }
        private static void RestoreCase(int selected, int kills, bool randomized, bool host)
        {
            FixtureNative.Reset();
            Instance = new EtgMultiplayerPlugin { hosting = host };
            PlayerController source = new PlayerController { CharacterUsesRandomGuns = randomized,
                HasTakenDamageThisRun = true, HasFiredNonStartingGun = true, MasteryTokensCollectedThisRun = 3, Blanks = 2 };
            source.carriedConsumables.KeyBullets = 7;
            source.carriedConsumables.Currency = 29;
            PickupObjectDatabase.Items.Clear();
            for (int index = 0; index < 3; index++)
            {
                Gun template = new Gun { PickupObjectId = index + 1 };
                PickupObjectDatabase.Items.Add(template.PickupObjectId, template);
                Gun owned = source.inventory.AddGunToInventory(template, false);
                owned.ammo = 40 + index;
                owned.ClipShotsRemaining = index + 2;
                owned.ExtraValue = index + 0.25f;
            }
            source.inventory.ChangeGun(selected, true, true);
            MetronomeItem metronome = new MetronomeItem { PickupObjectId = 10 };
            PickupObjectDatabase.Items.Add(10, new MetronomeItem { PickupObjectId = 10 });
            metronome.Pickup(source);
            metronome.Kills = kills;
            GameManager.Instance = new GameManager { PrimaryPlayer = source };
            RecoveryInventory captured = CaptureRecoveryInventory(source);
            RecoveryInventory saved = DecodeRecoveryInventory(EncodeRecoveryInventory(captured));
            string label = "selected=" + selected + " kills=" + kills + " random=" + randomized + " hostField=" + host;
            Check(saved != null && saved.selectedGun == selected && (int)saved.passives[0].state.extra[1] == kills,
                label + " capture-codec-retains-input");
            PlayerController restored = new PlayerController();
            GameManager.Instance.PrimaryPlayer = restored;
            FixtureNative.Reset();
            Instance.ApplyRecoveryInventory(restored, saved);
            MetronomeItem back = (MetronomeItem)restored.passiveItems[0];
            Check(restored.CurrentGun.PickupObjectId == selected + 1 && back.LinkedGun == restored.CurrentGun,
                label + " selected-gun-and-link");
            Check(back.Kills == kills && back.Multiplier == metronome.Multiplier,
                label + " streak-and-multiplier");
            Check(restored.stats.DamageMultiplier == metronome.Multiplier, label + " final-stats");
            Check(FixtureNative.BreakSounds == 0 && FixtureNative.BreakEffects == 0, label + " no-modeled-break-effects");
            Check(FixtureNative.LastSelectionWasInitialization, label + " selection-is-initialization");
            Check(restored.inventory.AllGuns.Count == 3 && restored.passiveItems.Count == 1
                && restored.activeItems.Count == 0 && FixtureNative.Creates == 1 && FixtureNative.Clears == 1,
                label + " unchanged-inventory-shape");
            Check(restored.carriedConsumables.KeyBullets == 7 && restored.carriedConsumables.Currency == 29
                && restored.Blanks == 2 && restored.healthHaver.Health == 3f && restored.healthHaver.Armor == 1f,
                label + " resources-preserved");
            Check(restored.inventory.AllGuns[2].ammo == 42 && restored.inventory.AllGuns[2].ClipShotsRemaining == 4
                && restored.inventory.AllGuns[2].ExtraValue == 2.25f, label + " gun-state-and-extra");
            int previousSounds = FixtureNative.BreakSounds;
            int previousKills = back.Kills;
            restored.inventory.ChangeGun(1, false, true);
            Check(back.Kills == (randomized ? previousKills : 0)
                && FixtureNative.BreakSounds == previousSounds + (!randomized && previousKills > 0 ? 1 : 0)
                && !FixtureNative.LastSelectionWasInitialization, label + " ordinary-switch-still-uses-native-model-rule");
            Check(!Instance.applyingRecovery && !Instance.applyingPickupState
                && !MidGameSaveData.IsInitializingPlayerData && !EncounterTrackable.SuppressNextNotification,
                label + " restore-scope-released");
        }
        private static void InvalidInputCase()
        {
            RecoveryInventory bad = new RecoveryInventory { selectedGun = 0 };
            FixtureNative.Reset();
            bool rejected = false;
            try { EncodeRecoveryInventory(bad); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && FixtureNative.Creates == 0 && FixtureNative.Clears == 0,
                "invalid-selection-rejected-before-native-model");
        }
        private static void SelectionFailureCase()
        {
            PlayerController player = new PlayerController();
            Instance = new EtgMultiplayerPlugin();
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            RecoveryInventory saved = new RecoveryInventory { selectedGun = 1 };
            foreach (int identifier in new[] { 1, 2 })
            {
                PickupState state = new PickupState { pickupId = identifier, kind = 1 };
                state.extra.Add(0.25f);
                saved.guns.Add(new RecoveryEquipment { state = state });
            }
            FixtureNative.Reset();
            FixtureNative.FailFinalSelection = true;
            bool failed = false;
            try { Instance.ApplyRecoveryInventory(player, saved); }
            catch (InvalidOperationException error) { failed = error.Message == "modeled-final-selection-failure"; }
            Check(failed, "native-model-selection-failure-is-visible");
            Check(!Instance.applyingRecovery && !Instance.applyingPickupState
                && !MidGameSaveData.IsInitializingPlayerData && !EncounterTrackable.SuppressNextNotification,
                "selection-failure-releases-existing-scope");
            int selections = FixtureNative.Selections;
            bool rejected = false;
            try { Instance.ApplyRecoveryInventory(player, saved); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && selections == FixtureNative.Selections,
                "uncertain-native-model-selection-keeps-existing-no-retry-rule");
            FixtureNative.FailFinalSelection = false;
        }
        public static int RunMetronomeRecoveryCases()
        {
            Console.WriteLine("Source-bound Mod capture/codec/restore; all game and Metronome boundaries are stand-ins.");
            RestoreCase(1, 12, false, false);
            RestoreCase(2, 23, false, false);
            RestoreCase(0, 12, false, false);
            RestoreCase(1, 0, false, false);
            RestoreCase(1, 12, true, false);
            RestoreCase(1, 12, false, true);
            InvalidInputCase();
            SelectionFailureCase();
            Console.WriteLine("METRONOME_RECOVERY_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
    public static class MetronomeRecoveryTests
    { public static int Main() { return EtgMultiplayerPlugin.RunMetronomeRecoveryCases(); } }
}
