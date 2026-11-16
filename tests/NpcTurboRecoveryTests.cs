using System;
using System.Collections.Generic;
using System.IO;
using EtgMultiplayer;

namespace UnityEngine
{
    public class Object { public static void Destroy(object value) { } }
    public class GameObject { public T AddComponent<T>() where T : new() { return new T(); } }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
}

public class PickupObject { public UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public class Gun : PickupObject
{
    public bool HasEverBeenAcquiredByPlayer;
    public void CeaseAttack(bool allowed) { }
}
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject { }
public class Bloodthirst { }
public enum PlayableCharacters { Pilot, Marine }
public enum ChallengeModeType { None }
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
public static class MidGameSaveData { public static bool IsInitializingPlayerData; }
public static class EncounterTrackable { public static bool SuppressNextNotification; }
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int identifier) { throw new NotSupportedException("Equipment is outside this fixture."); }
}
public class HealthHaver
{
    public float Health = 3f, Armor;
    public float GetCurrentHealth() { return Health; }
    public void ForceSetCurrentHealth(float value) { Health = value; }
}
public class Consumables { public int KeyBullets, Currency; }
public class Inventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public int Clears;
    public void DestroyAllGuns() { AllGuns.Clear(); Clears++; }
    public Gun GetTargetGunWithChange(int amount) { return null; }
    public void ChangeGun(int amount, bool newGun, bool overrideGunLock)
    { throw new NotSupportedException("Equipment is outside this fixture."); }
}
public partial class PlayerStats
{
    private readonly Dictionary<StatType, float> values = new Dictionary<StatType, float>();
    public int Recalculations;
    public float GetStatValue(StatType stat) { return values[stat]; }
    public void RecalculateStats(PlayerController owner, bool force = false, bool recursive = false)
    {
        Recalculations++;
        foreach (StatType stat in Enum.GetValues(typeof(StatType)))
        {
            float additive = 0f, multiplier = 1f;
            foreach (StatModifier modifier in owner.ownerlessStatModifiers)
            {
                if (modifier.statToBoost != stat) continue;
                if (modifier.modifyType == StatModifier.ModifyMethod.ADDITIVE) additive += modifier.amount;
                else multiplier *= modifier.amount;
            }
            float basis = stat == StatType.MovementSpeed ? 6f : stat == StatType.Health ? 3f : 1f;
            values[stat] = basis * multiplier + additive;
        }
    }
}
public partial class PlayerController
{
    private int m_selectedItemIndex;
    public readonly Inventory inventory = new Inventory();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly Consumables carriedConsumables = new Consumables();
    public readonly PlayerStats stats = new PlayerStats();
    public readonly UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public PlayableCharacters characterIdentity;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun,
        HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public int MasteryTokensCollectedThisRun, Blanks;
    public Gun CurrentGun;
    public PlayerItem CurrentItem;
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public T GetComponent<T>() where T : class { return null; }
    public void RemoveAllPassiveItems() { passiveItems.Clear(); }
    public void RemoveAllActiveItems() { activeItems.Clear(); }
    public void SwapToAlternateCostume() { IsUsingAlternateCostume = !IsUsingAlternateCostume; }
    public void NativeTurboTick() { UpdateTurboModeStats(); }
    public StatModifier[] TurboReferences()
    { return new[] { m_turboSpeedModifier, m_turboRollSpeedModifier, m_turboEnemyBulletModifier }; }
}
public partial class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer, SecondaryPlayer;
}
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool isTurboMode;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulRecovery { }
        private static void RestoreGunSoulRecoveryPlayer(PlayerController player, GunSoulRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("Gun Soul is outside the Turbo fixture.");
        }
        private static byte CaptureNpcOxItems(PlayerController player) { return 0; }
        public static EtgMultiplayerPlugin Instance;
        private bool applyingPickupGrant, applyingPickupState, spawningSharedPickup, hosting;
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), participantId = Guid.NewGuid();
        private uint sessionEpoch = 7;
        private byte mySlot;
        private int myFloor = 1, hostFloorCounter = 1;
        private bool IsClient { get { return !hosting; } }
        private const int PickupStateMinimum = 1, MaxPickupStateBytes = 900;
        private sealed class PickupState { public int pickupId; public byte kind, flags; }
        private void AssertNpcTradeInventoryCapture() { }
        private void LogBoth(string message) { Console.WriteLine("MODEL_LOG " + message); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static RecoveryEquipment CaptureRecoveryEquipment(PickupObject pickup) { throw EquipmentBoundary(); }
        private static byte[] EncodePickupState(PickupState state) { throw EquipmentBoundary(); }
        private static PickupState DecodePickupState(byte[] packet, int offset, int length) { throw EquipmentBoundary(); }
        private static byte EquipmentKind(PickupObject pickup) { throw EquipmentBoundary(); }
        private PickupObject CreateRecoveryItem(RecoveryEquipment item, PlayerController player) { throw EquipmentBoundary(); }
        private static bool RecoveryItemMounted(PickupObject pickup, PlayerController player) { throw EquipmentBoundary(); }
        private bool MountRecoveryItem(PickupObject pickup, RecoveryEquipment item, PlayerController player) { throw EquipmentBoundary(); }
        private Gun MountRecoveryGun(RecoveryEquipment item, PlayerController player) { throw EquipmentBoundary(); }
        private void DeserializeRecoveryItem(PickupObject pickup, RecoveryEquipment item) { throw EquipmentBoundary(); }
        private void ApplyPickupState(PickupObject pickup, PickupState state, bool owned) { throw EquipmentBoundary(); }
        private static Exception EquipmentBoundary() { return new NotSupportedException("Equipment is outside this fixture."); }

        private static int checks, failures;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.0001f; }
        private static PlayerController NewPlayer()
        {
            PlayerController player = new PlayerController { PlayerIDX = 0, Blanks = 2 };
            player.carriedConsumables.Currency = 29;
            player.ownerlessStatModifiers.Add(StatModifier.Create(PlayerStats.StatType.MovementSpeed, StatModifier.ModifyMethod.ADDITIVE, 2f));
            player.ownerlessStatModifiers.Add(StatModifier.Create(PlayerStats.StatType.MovementSpeed, StatModifier.ModifyMethod.MULTIPLICATIVE, 1.25f));
            player.ownerlessStatModifiers.Add(StatModifier.Create(PlayerStats.StatType.DodgeRollSpeedMultiplier, StatModifier.ModifyMethod.MULTIPLICATIVE, 1.1f));
            player.ownerlessStatModifiers.Add(StatModifier.Create(PlayerStats.StatType.EnemyProjectileSpeedMultiplier, StatModifier.ModifyMethod.MULTIPLICATIVE, 0.9f));
            player.ownerlessStatModifiers.Add(StatModifier.Create(PlayerStats.StatType.Damage, StatModifier.ModifyMethod.ADDITIVE, 3f));
            player.stats.RecalculateStats(player);
            return player;
        }
        private static void Setup(PlayerController player, bool host, byte slot, bool turbo)
        {
            Instance = new EtgMultiplayerPlugin { hosting = host, mySlot = slot };
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            GameStatsManager.Instance = new GameStatsManager { isTurboMode = turbo };
        }
        private static bool AllNull(StatModifier[] modifiers)
        {
            foreach (StatModifier modifier in modifiers) if (modifier != null) return false;
            return true;
        }
        private static bool SameReferences(StatModifier[] left, StatModifier[] right)
        {
            for (int index = 0; index < left.Length; index++)
                if (!ReferenceEquals(left[index], right[index])) return false;
            return true;
        }
        private static void CheckPersistent(PlayerController player, string label)
        {
            RecoveryInventory captured = CaptureRecoveryInventory(player);
            Check(captured.modifiers.Count == 5, label + " persistent-count");
            if (captured.modifiers.Count != 5) return;
            Check(captured.modifiers[0].statToBoost == PlayerStats.StatType.MovementSpeed
                && captured.modifiers[0].modifyType == StatModifier.ModifyMethod.ADDITIVE && Near(captured.modifiers[0].amount, 2f)
                && captured.modifiers[1].statToBoost == PlayerStats.StatType.MovementSpeed
                && captured.modifiers[1].modifyType == StatModifier.ModifyMethod.MULTIPLICATIVE && Near(captured.modifiers[1].amount, 1.25f)
                && captured.modifiers[2].statToBoost == PlayerStats.StatType.DodgeRollSpeedMultiplier && Near(captured.modifiers[2].amount, 1.1f)
                && captured.modifiers[3].statToBoost == PlayerStats.StatType.EnemyProjectileSpeedMultiplier && Near(captured.modifiers[3].amount, 0.9f)
                && captured.modifiers[4].statToBoost == PlayerStats.StatType.Damage && Near(captured.modifiers[4].amount, 3f),
                label + " persistent-values-and-same-stat-overlap");
        }
        private static void CheckStats(PlayerController player, bool turbo, string label)
        {
            Check(Near(player.stats.GetStatValue(PlayerStats.StatType.MovementSpeed),
                    6f * 1.25f * (turbo ? TurboModeController.sPlayerSpeedMultiplier : 1f) + 2f), label + " movement");
            Check(Near(player.stats.GetStatValue(PlayerStats.StatType.DodgeRollSpeedMultiplier),
                    1.1f * (turbo ? TurboModeController.sPlayerRollSpeedMultiplier : 1f)), label + " roll");
            Check(Near(player.stats.GetStatValue(PlayerStats.StatType.EnemyProjectileSpeedMultiplier),
                    0.9f * (turbo ? TurboModeController.sEnemyBulletSpeedMultiplier : 1f)), label + " enemy-bullet");
            Check(Near(player.stats.GetStatValue(PlayerStats.StatType.Damage), 4f), label + " unrelated-persistent-damage");
        }
        private static void CheckTurboList(PlayerController player, string label)
        {
            StatModifier[] caches = player.TurboReferences();
            int transientCount = 0;
            foreach (StatModifier modifier in player.ownerlessStatModifiers) if (modifier.ignoredForSaveData) transientCount++;
            Check(player.ownerlessStatModifiers.Count == 8 && transientCount == 3, label + " exactly-three-transients");
            for (int index = 0; index < caches.Length; index++)
            {
                int occurrences = 0;
                foreach (StatModifier modifier in player.ownerlessStatModifiers)
                    if (ReferenceEquals(modifier, caches[index])) occurrences++;
                Check(caches[index] != null && caches[index].ignoredForSaveData && occurrences == 1,
                    label + " native-cache-owned-once-" + index);
            }
        }
        private static void EnabledRecovery(string label, bool host, byte slot, bool newPlayer)
        {
            PlayerController player = NewPlayer();
            Setup(player, host, slot, true);
            StatModifier transient = StatModifier.Create(PlayerStats.StatType.Damage, StatModifier.ModifyMethod.ADDITIVE, 20f);
            transient.ignoredForSaveData = true;
            player.ownerlessStatModifiers.Add(transient);
            player.NativeTurboTick();
            Check(!AllNull(player.TurboReferences()) && player.ownerlessStatModifiers.Count == 9,
                label + " native-built-before-capture");
            RecoveryInventory saved = DecodeRecoveryInventory(EncodeRecoveryInventory(CaptureRecoveryInventory(player)));
            Check(saved != null && saved.modifiers.Count == 5, label + " real-codec-excludes-transients");
            if (newPlayer)
            {
                player = NewPlayer();
                Setup(player, host, slot, true);
                player.NativeTurboTick();
            }
            List<StatModifier> oldList = player.ownerlessStatModifiers;
            StatModifier[] oldCaches = player.TurboReferences();
            Check(player.IsPrimaryPlayer && player.PlayerIDX == 0 && Instance.mySlot == slot,
                label + " network-slot-does-not-change-native-primary");
            Instance.ApplyRecoveryInventory(player, saved);
            Check(!ReferenceEquals(oldList, player.ownerlessStatModifiers) && player.inventory.Clears == 1,
                label + " actual-restore-replaced-list");
            Check(AllNull(player.TurboReferences()), label + " restore-cleared-three-native-caches");
            Check(player.ownerlessStatModifiers.Count == 5 && !player.ownerlessStatModifiers.Contains(transient),
                label + " restore-did-not-persist-transients");
            Check(GameManager.IsTurboMode && ReferenceEquals(GameManager.Instance.PrimaryPlayer, player),
                label + " mode-and-player-preserved");
            CheckStats(player, false, label + " before-native-tick");
            int recalculations = player.stats.Recalculations;
            player.NativeTurboTick();
            Check(player.stats.Recalculations == recalculations + 1, label + " native-rebuild-recalculates-once");
            CheckTurboList(player, label + " rebuilt");
            for (int index = 0; index < oldCaches.Length; index++)
                Check(!ReferenceEquals(oldCaches[index], player.TurboReferences()[index]), label + " new-cache-" + index);
            CheckStats(player, true, label + " rebuilt");
            CheckPersistent(player, label + " rebuilt");
            StatModifier[] rebuilt = player.TurboReferences();
            recalculations = player.stats.Recalculations;
            for (int frame = 0; frame < 12; frame++) player.NativeTurboTick();
            Check(SameReferences(rebuilt, player.TurboReferences()) && player.stats.Recalculations == recalculations,
                label + " later-ticks-do-not-rebuild");
            CheckTurboList(player, label + " later-ticks");
            CheckStats(player, true, label + " no-multiplier-stacking");
            RecoveryInventory nextSnapshot = DecodeRecoveryInventory(EncodeRecoveryInventory(CaptureRecoveryInventory(player)));
            Instance.ApplyRecoveryInventory(player, nextSnapshot);
            player.NativeTurboTick();
            CheckTurboList(player, label + " next-snapshot");
            CheckStats(player, true, label + " next-snapshot");
            GameStatsManager.Instance.isTurboMode = false;
            player.NativeTurboTick();
            Check(AllNull(player.TurboReferences()) && player.ownerlessStatModifiers.Count == 5,
                label + " disable-removes-only-turbo");
            CheckStats(player, false, label + " disabled");
            CheckPersistent(player, label + " disabled");
            recalculations = player.stats.Recalculations;
            player.NativeTurboTick();
            Check(player.stats.Recalculations == recalculations, label + " disabled-idempotent");
            GameStatsManager.Instance.isTurboMode = true;
            player.NativeTurboTick();
            CheckTurboList(player, label + " reenabled");
            CheckStats(player, true, label + " reenabled");
            Check(!Instance.applyingRecovery && !Instance.applyingPickupGrant && !Instance.applyingPickupState
                && !Instance.spawningSharedPickup && !MidGameSaveData.IsInitializingPlayerData
                && !EncounterTrackable.SuppressNextNotification && player.carriedConsumables.Currency == 29 && player.Blanks == 2,
                label + " restore-scope-and-resources");
        }
        private static void DisabledRecovery(bool previouslyEnabled)
        {
            string label = previouslyEnabled ? "disable-before-restore" : "ordinary-disabled";
            PlayerController player = NewPlayer();
            Setup(player, false, 1, previouslyEnabled);
            player.NativeTurboTick();
            RecoveryInventory saved = CaptureRecoveryInventory(player);
            GameStatsManager.Instance.isTurboMode = false;
            Instance.ApplyRecoveryInventory(player, saved);
            Check(AllNull(player.TurboReferences()), label + " restore-cleared-caches");
            player.NativeTurboTick();
            Check(AllNull(player.TurboReferences()) && player.ownerlessStatModifiers.Count == 5, label + " stays-disabled");
            CheckStats(player, false, label);
            CheckPersistent(player, label);
            GameStatsManager.Instance.isTurboMode = true;
            player.NativeTurboTick();
            CheckTurboList(player, label + " later-enabled");
            CheckStats(player, true, label + " later-enabled");
        }
        private static void NativeRoleControl()
        {
            PlayerController primary = NewPlayer(), secondary = NewPlayer();
            secondary.PlayerIDX = 1;
            Setup(primary, true, 0, true);
            GameManager.Instance.SecondaryPlayer = secondary;
            primary.NativeTurboTick();
            secondary.NativeTurboTick();
            CheckTurboList(primary, "native-primary-control");
            StatModifier[] secondaryCaches = secondary.TurboReferences();
            Check(!secondary.IsPrimaryPlayer && secondaryCaches[0] != null && secondaryCaches[1] != null
                && secondaryCaches[2] == null && secondary.ownerlessStatModifiers.Count == 7,
                "native-secondary-control-has-two-transients-no-enemy-bullet-factor");
            secondary.stats.RecalculateStats(secondary);
            Check(Near(secondary.stats.GetStatValue(PlayerStats.StatType.EnemyProjectileSpeedMultiplier), 0.9f),
                "native-secondary-control-preserves-personal-bullet-stat");
            GameStatsManager.Instance.isTurboMode = false;
            primary.NativeTurboTick();
            secondary.NativeTurboTick();
            Check(AllNull(primary.TurboReferences()) && AllNull(secondary.TurboReferences())
                && primary.ownerlessStatModifiers.Count == 5 && secondary.ownerlessStatModifiers.Count == 5,
                "native-role-control-disable-cleans-each-owner");
        }
        private static void RejectedRestorePreservesCaches()
        {
            PlayerController player = NewPlayer();
            Setup(player, false, 1, true);
            player.NativeTurboTick();
            RecoveryInventory saved = CaptureRecoveryInventory(player);
            saved.character = (byte)PlayableCharacters.Marine;
            List<StatModifier> original = player.ownerlessStatModifiers;
            StatModifier[] caches = player.TurboReferences();
            bool rejected = false;
            try { Instance.ApplyRecoveryInventory(player, saved); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && ReferenceEquals(original, player.ownerlessStatModifiers)
                && SameReferences(caches, player.TurboReferences()) && player.inventory.Clears == 0,
                "pre-install-rejection-does-not-clear-native-caches");
            CheckStats(player, true, "pre-install-rejection");
        }
        public static int RunTurboRecoveryCases()
        {
            Console.WriteLine("Extracted product capture/codec/ApplyRecoveryInventory and native UpdateTurboModeStats; modeled Unity, stats and empty equipment.");
            EnabledRecovery("host-local-primary", true, 0, false);
            EnabledRecovery("client-slot1-local-primary", false, 1, false);
            EnabledRecovery("client-slot3-local-primary", false, 3, false);
            EnabledRecovery("fresh-player-native-caches", false, 1, true);
            DisabledRecovery(false);
            DisabledRecovery(true);
            NativeRoleControl();
            RejectedRestorePreservesCaches();
            Console.WriteLine("NPC-TURBO-RECOVERY checks=" + checks + " failures=" + failures + " nativeUnity=false");
            return failures == 0 ? 0 : 1;
        }
    }
    public static class NpcTurboRecoveryTests
    {
        public static int Main() { return EtgMultiplayerPlugin.RunTurboRecoveryCases(); }
    }
}
