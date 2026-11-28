using System;
using System.Collections.Generic;
using System.IO;
using EtgMultiplayer;
using UnityEngine;
// Old NPC stubs carry only absence or opaque sentinels; they have no pickup references.
#if RECOVERY_PICKUP_REFS
using NpcFixtureDirectory = EtgMultiplayer.EtgMultiplayerPlugin.RecoveryPickupRefs;
#else
using NpcFixtureDirectory = System.Object;
#endif

namespace UnityEngine
{
    public class Object { public static void Destroy(object value) { } }
    public class GameObject { public T AddComponent<T>() where T : new() { return new T(); } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Vector3 { public static Vector3 zero { get { return new Vector3(); } } }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
    public static class Debug { public static void LogError(string message) { Console.WriteLine("NATIVE " + message); } }
}

public class PickupObject { public int PickupObjectId; public GameObject gameObject = new GameObject(); }
#if RECOVERY_PICKUP_REFS
public class MetronomeItem : PassiveItem {
    public virtual void MidGameSerialize(List<object> data) { }
    public virtual void MidGameDeserialize(List<object> data) { }
}
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class HealthPickup : PickupObject { }
public class AmmoPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public class SilencerItem : PickupObject { }
#endif
public class Gun : PickupObject
{
    public bool HasEverBeenAcquiredByPlayer;
    public void CeaseAttack(bool allowed) { }
}
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject
{
    protected virtual void DoEffect(PlayerController player) { throw new NotSupportedException(); }
}
public class Bloodthirst { }
public enum PlayableCharacters { Pilot }
public enum ChallengeModeType { None }
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal }
public enum CustomSynergyType { None }
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
public static class MidGameSaveData { public static bool IsInitializingPlayerData; }
public static class EncounterTrackable { public static bool SuppressNextNotification; }
public static class SaveManager { public enum SaveSlot { A, B, C, D } }
public static class AkSoundEngine
{
    public static void PostEvent(string name, GameObject target) { throw new NotSupportedException("Audio is outside this fixture."); }
}
public static class PickupObjectDatabase
{
#if RECOVERY_PICKUP_REFS
    public static readonly List<PickupObject> Objects = new List<PickupObject>();
    public static PickupObject GetById(int id) { return (uint)id < Objects.Count ? Objects[id] : null; }
#else
    public static PickupObject GetById(int identifier) { throw new NotSupportedException("Equipment is outside this fixture."); }
#endif
}
public class HealthHaver
{
    public float Health = 3f, Armor;
    public bool IsDead;
    public bool IsAlive { get { return !IsDead; } }
    public event Action<float, float, CoreDamageTypes, DamageCategory, Vector2> OnDamaged;
    public float GetCurrentHealth() { return Health; }
    public void ForceSetCurrentHealth(float value) { Health = value; }
    public void ApplyHealing(float value) { throw new NotSupportedException("Healing is outside this fixture."); }
    public void RaiseOldItemCallback()
    {
        if (OnDamaged != null) OnDamaged(Health, 3f, CoreDamageTypes.None, DamageCategory.Normal, new Vector2());
    }
}
public class Consumables { public int KeyBullets, Currency; }
public class Inventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public void DestroyAllGuns() { AllGuns.Clear(); }
    public Gun GetTargetGunWithChange(int amount) { return null; }
    public void ChangeGun(int amount, bool newGun, bool overrideGunLock) { throw new NotSupportedException(); }
}
public partial class PlayerStats
{
    public int Recalculations;
    public float Damage;
    public void RecalculateStats(PlayerController player, bool force = false, bool recursive = false)
    {
        Recalculations++;
        Damage = 1f;
        foreach (StatModifier modifier in player.ownerlessStatModifiers)
            if (modifier.statToBoost == StatType.Damage && modifier.modifyType == StatModifier.ModifyMethod.MULTIPLICATIVE)
                Damage *= modifier.amount;
    }
}
public partial class PlayerController
{
    private int m_selectedItemIndex;
    private StatModifier m_turboSpeedModifier, m_turboRollSpeedModifier, m_turboEnemyBulletModifier;
    public readonly Inventory inventory = new Inventory();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly Consumables carriedConsumables = new Consumables();
    public readonly PlayerStats stats = new PlayerStats();
    public readonly GameObject gameObject = new GameObject();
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
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { throw new NotSupportedException(); }
    public void ResurrectFromBossKill() { throw new NotSupportedException(); }
    public void PlayEffectOnActor(GameObject effect, Vector3 position) { throw new NotSupportedException(); }
}
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public GameType CurrentGameType;
    public PlayerController[] AllPlayers;
    public PlayerController GetOtherPlayer(PlayerController player) { throw new NotSupportedException(); }
}
public class GameStats { public int Sentinel; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulRecovery { }
#if !VITALS_RECOVERY_CONTAINERS
        private sealed class CrestRecoverySnapshot { }
#endif
        private sealed class NpcContribution { }
        private sealed class NpcJailRecovery { }
        private sealed class NpcOxProgress { }
        private sealed class NpcGunslingTask { }
        private sealed class NpcShopRecovery { }
        private sealed class NpcShopPersonal { }
        private sealed class NpcWinchesterGame { }
        private sealed class PlayerVitals { public int Sentinel; public string equipText = ""; }
        public static EtgMultiplayerPlugin Instance;
        private bool applyingPickupGrant, applyingPickupState, spawningSharedPickup, hosting;
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), participantId = Guid.NewGuid();
        private uint sessionEpoch = 7;
        private byte mySlot;
        private int myFloor = 1, hostFloorCounter = 1;
        private bool IsClient { get { return !hosting; } }
        private const int MaxPeers = 3, WorldEnvelopeSize = 1, PickupSpawnLength = 1;
#if !VITALS_RECOVERY_CONTAINERS
        private const int PickupStateMinimum = 1, MaxPickupStateBytes = 900, VitalsRecordSize = 5;
        private sealed class PickupState { public int pickupId; public byte kind, flags; }
#endif
        private void AssertNpcTradeInventoryCapture() { }
        private void LogBoth(string message) { Console.WriteLine("FIXTURE " + message); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static byte CaptureNpcOxItems(PlayerController player) { return 0; }
        private static Exception Outside() { return new NotSupportedException("Equipment or nonempty NPC state is outside this fixture."); }
        private static RecoveryEquipment CaptureRecoveryEquipment(PickupObject pickup) { throw Outside(); }
#if !VITALS_RECOVERY_CONTAINERS
        private static byte[] EncodePickupState(PickupState state) { throw Outside(); }
        private static PickupState DecodePickupState(byte[] packet, int offset, int length) { throw Outside(); }
#endif
#if !RECOVERY_PICKUP_REFS
        private static byte EquipmentKind(PickupObject pickup) { throw Outside(); }
#endif
        private PickupObject CreateRecoveryItem(RecoveryEquipment item, PlayerController player) { throw Outside(); }
        private static bool RecoveryItemMounted(PickupObject pickup, PlayerController player) { throw Outside(); }
        private bool MountRecoveryItem(PickupObject pickup, RecoveryEquipment item, PlayerController player) { throw Outside(); }
        private Gun MountRecoveryGun(RecoveryEquipment item, PlayerController player) { throw Outside(); }
        private void DeserializeRecoveryItem(PickupObject pickup, RecoveryEquipment item) { throw Outside(); }
        private void ApplyPickupState(PickupObject pickup, PickupState state, bool owned) { throw Outside(); }
        private static void RestoreGunSoulRecoveryPlayer(PlayerController player, GunSoulRecovery saved) { if (saved != null) throw Outside(); }
        private static void ValidateClientJournal(ClientRecoveryJournal journal)
        {
            RequireRecovery(journal.inventory != null && journal.vitals != null, "Missing fixture journal state.");
        }
        private static void ValidateNpcContributionInventory(List<NpcContribution> values, Guid owner, RecoveryInventory inventory)
        {
            if (values.Count != 0) throw Outside();
        }
#if !VITALS_RECOVERY_CONTAINERS
        private static void ValidateCrestRecovery(CrestRecoverySnapshot crest, RecoveryInventory inventory, Guid owner, uint epoch, int floor)
        {
            if (crest != null) throw Outside();
        }
#endif
#if RECOVERY_PICKUP_REFS
        private static void WriteVitalsCore(byte[] bytes, int offset, int slot, PlayerVitals vitals)
#else
        private static void WriteVitalsRecord(byte[] bytes, int offset, int slot, PlayerVitals vitals)
#endif
        {
            bytes[offset] = (byte)slot;
            Array.Copy(BitConverter.GetBytes(vitals.Sentinel), 0, bytes, offset + 1, 4);
        }
#if RECOVERY_PICKUP_REFS
        private static PlayerVitals ReadVitalsCore(byte[] bytes, int offset, string equipment)
        {
            return new PlayerVitals { Sentinel = BitConverter.ToInt32(bytes, offset + 1), equipText = equipment };
        }
#else
        private static PlayerVitals ReadVitalsRecord(byte[] bytes, int offset)
        {
            return new PlayerVitals { Sentinel = BitConverter.ToInt32(bytes, offset + 1) };
        }
#endif
        private static void WriteCheckpointStats(BinaryWriter writer, GameStats stats) { writer.Write(stats.Sentinel); }
        private static GameStats ReadCheckpointStats(BinaryReader reader) { return new GameStats { Sentinel = reader.ReadInt32() }; }
        private static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> values, NpcFixtureDirectory refs = null)
        {
            if (values.Count != 0) throw Outside();
            writer.Write((ushort)0);
        }
        private static List<NpcContribution> ReadNpcContributions(BinaryReader reader, NpcFixtureDirectory refs = null)
        {
            if (reader.ReadUInt16() != 0) throw Outside();
            return new List<NpcContribution>();
        }
        private static class NpcTradeCodec
        {
            public static void WriteJournal(BinaryWriter writer, byte[] bytes) { writer.Write(bytes.Length); writer.Write(bytes); }
            public static byte[] ReadJournal(BinaryReader reader) { return reader.ReadBytes(reader.ReadInt32()); }
        }
        private static void WriteNpcTradeJournal(BinaryWriter writer, byte[] bytes, NpcFixtureDirectory refs) { NpcTradeCodec.WriteJournal(writer, bytes); }
        private static byte[] ReadNpcTradeJournal(BinaryReader reader, NpcFixtureDirectory refs) { return NpcTradeCodec.ReadJournal(reader); }
        private static void WriteAbsent(BinaryWriter writer, object value) { if (value != null) throw Outside(); writer.Write(false); }
        private static void ReadAbsent(BinaryReader reader) { if (reader.ReadBoolean()) throw Outside(); }
        private static void WriteNpcJailRecovery(BinaryWriter writer, NpcJailRecovery value) { WriteAbsent(writer, value); }
        private static NpcJailRecovery ReadNpcJailRecovery(BinaryReader reader) { ReadAbsent(reader); return null; }
        private static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> values, NpcFixtureDirectory refs = null)
        {
            if (values.Count != 0) throw Outside();
            writer.Write((ushort)0);
        }
        private static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory, NpcFixtureDirectory refs = null)
        {
            if (reader.ReadUInt16() != 0) throw Outside();
            return new List<NpcGunslingTask>();
        }
        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress value) { WriteAbsent(writer, value); }
        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader) { ReadAbsent(reader); return null; }
        private static void WriteGunSoulRecovery(BinaryWriter writer, GunSoulRecovery value, NpcFixtureDirectory refs = null) { WriteAbsent(writer, value); }
        private static GunSoulRecovery ReadGunSoulRecovery(BinaryReader reader, NpcFixtureDirectory refs = null) { ReadAbsent(reader); return null; }
        private static void WriteNpcShopRecovery(BinaryWriter writer, NpcShopRecovery value, NpcFixtureDirectory refs = null) { WriteAbsent(writer, value); }
        private static NpcShopRecovery ReadNpcShopRecovery(BinaryReader reader, NpcFixtureDirectory refs = null) { ReadAbsent(reader); return null; }
        private static void WriteNpcShopPersonal(BinaryWriter writer, NpcShopPersonal value) { WriteAbsent(writer, value); }
        private static NpcShopPersonal ReadNpcShopPersonal(BinaryReader reader) { ReadAbsent(reader); return null; }
        private static void WriteNpcWinchesterGames(BinaryWriter writer, List<NpcWinchesterGame> values, NpcFixtureDirectory refs = null)
        {
            if (values.Count != 0) throw Outside();
            writer.Write(0x574e4332); writer.Write(0);
        }
        private static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader reader, RecoveryInventory inventory, NpcFixtureDirectory refs = null)
        {
            if (reader.ReadInt32() != 0x574e4332 || reader.ReadInt32() != 0) throw Outside();
            return new List<NpcWinchesterGame>();
        }
#if !VITALS_RECOVERY_CONTAINERS
        private static void WriteCrestRecovery(BinaryWriter writer, CrestRecoverySnapshot value) { WriteAbsent(writer, value); }
        private static CrestRecoverySnapshot ReadCrestRecovery(BinaryReader reader)
        {
            if (reader.BaseStream.Position < reader.BaseStream.Length) ReadAbsent(reader);
            return null;
        }
#endif

        private static int checks, failures;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }
        private static void Case(string label, Action action)
        {
            try { action(); }
            catch (Exception exception) { Check(false, label + " threw " + exception.GetType().Name + ": " + exception.Message); }
        }
        private static void Setup(PlayerController player, bool host)
        {
            Instance = new EtgMultiplayerPlugin { hosting = host, mySlot = host ? (byte)0 : (byte)1 };
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
        }
        private static PlayerController BuffedPlayer()
        {
            PlayerController player = new PlayerController();
            HealPlayerItem item = new HealPlayerItem { ProvidesTemporaryDamageBuff = true, healingAmount = 0f };
            player.ownerlessStatModifiers.Add(StatModifier.Create(PlayerStats.StatType.Damage,
                StatModifier.ModifyMethod.MULTIPLICATIVE, item.TemporaryDamageMultiplier));
            item.UseForFixture(player);
            player.ownerlessStatModifiers.Add(StatModifier.Create(PlayerStats.StatType.Curse, StatModifier.ModifyMethod.ADDITIVE, 3f));
            return player;
        }
        private static void CheckModifiers(RecoveryInventory inventory, bool marked, string label)
        {
            Check(inventory != null, label + " decoded");
            if (inventory == null) return;
            Check(inventory.modifiers.Count == 3, label + " count");
            if (inventory.modifiers.Count != 3) return;
            Check(!inventory.modifiers[0].isMeatBunBuff && inventory.modifiers[1].isMeatBunBuff == marked
                && !inventory.modifiers[2].isMeatBunBuff, label + " only-native-source-marked");
            Check(inventory.modifiers[0].statToBoost == PlayerStats.StatType.Damage
                && inventory.modifiers[1].statToBoost == PlayerStats.StatType.Damage
                && inventory.modifiers[0].modifyType == inventory.modifiers[1].modifyType
                && inventory.modifiers[0].amount == inventory.modifiers[1].amount
                && inventory.modifiers[2].statToBoost == PlayerStats.StatType.Curse
                && inventory.modifiers[2].amount == 3f, label + " same-value-permanent-and-unrelated-preserved");
        }
        private static RecoveryInventory ContainerRoundTrip(RecoveryInventory inventory, bool host, bool legacy)
        {
            if (host)
            {
                CheckpointPlayer saved = new CheckpointPlayer {
                    identity = Guid.NewGuid(), slot = 0, nativeSaveSlot = SaveManager.SaveSlot.C,
                    inventory = inventory, vitals = new PlayerVitals { Sentinel = 713 },
                    sessionStats = new GameStats { Sentinel = 811 }, savedStats = new GameStats { Sentinel = 919 },
                    npcTransactions = new byte[] { 41, 42 }
                };
                saved.synergies.Add(123);
                CheckpointPlayer loaded = DecodeCheckpointPlayer(legacy ? EncodeLegacyCheckpointPlayer(saved) : EncodeCheckpointPlayer(saved));
                Check(loaded != null, "checkpoint payload decoded legacy=" + legacy);
                if (loaded == null) return null;
                Check(loaded.identity == saved.identity && loaded.nativeSaveSlot == saved.nativeSaveSlot
                    && loaded.vitals.Sentinel == 713 && loaded.sessionStats.Sentinel == 811
                    && loaded.savedStats.Sentinel == 919 && loaded.synergies.Contains(123)
                    && loaded.npcTransactions.Length == 2 && loaded.npcTransactions[1] == 42,
                    "checkpoint following sections aligned legacy=" + legacy);
                return loaded.inventory;
            }
            ClientRecoveryJournal journal = new ClientRecoveryJournal {
                identity = Guid.NewGuid(), host = Guid.NewGuid(), slot = 1, nativeSaveSlot = SaveManager.SaveSlot.B,
                epoch = 7, floor = 1, nextDrop = 1, address = "127.0.0.1:7777", inventory = inventory,
                vitals = new PlayerVitals { Sentinel = 617 }, incomeBranch = Guid.NewGuid(), incomeCommit = 99,
                incomeCumulative = 101, npcTransactions = new byte[] { 51, 52 }, gunSoulWorldSequence = 179
            };
            journal.grants.Add(83);
            ClientRecoveryJournal restored = DecodeClientJournal(legacy ? EncodeLegacyClientJournal(journal) : EncodeClientJournal(journal));
            Check(restored != null, "client journal decoded legacy=" + legacy);
            if (restored == null) return null;
            Check(restored.identity == journal.identity && restored.nativeSaveSlot == journal.nativeSaveSlot
                && restored.vitals.Sentinel == 617 && restored.grants.Contains(83)
                && restored.incomeCommit == 99 && restored.incomeCumulative == 101
                && restored.npcTransactions.Length == 2 && restored.npcTransactions[1] == 52
                && restored.gunSoulWorldSequence == 179, "client following sections aligned legacy=" + legacy);
            return restored.inventory;
        }
        private static void RestoredDamage(bool host, bool legacy, bool samePlayer)
        {
            string label = (host ? "host" : "client") + " legacy=" + legacy + " samePlayer=" + samePlayer;
            PlayerController source = BuffedPlayer();
            Setup(source, host);
            RecoveryInventory saved = CaptureRecoveryInventory(source);
            RecoveryInventory loaded = ContainerRoundTrip(saved, host, legacy);
            CheckModifiers(loaded, !legacy, label);
            PlayerController target = samePlayer ? source : new PlayerController();
            Setup(target, host);
            Instance.ApplyRecoveryInventory(target, loaded);
            Check(target.ownerlessStatModifiers.Count == 3 && target.stats.Damage == 4f, label + " installed-damage");
            Check(!ReferenceEquals(target.ownerlessStatModifiers[1], loaded.modifiers[1]), label + " installed-new-modifier");
            if (samePlayer) target.healthHaver.RaiseOldItemCallback();
            Check(target.ownerlessStatModifiers.Count == 3, label + " cannot-rely-on-old-item-callback");
            target.NativeDamageCleanup();
            Check(target.ownerlessStatModifiers.Count == (legacy ? 3 : 2)
                && target.stats.Damage == (legacy ? 4f : 2f), label + " native-damage-cleanup");
            Check(target.ownerlessStatModifiers[0].statToBoost == PlayerStats.StatType.Damage
                && !target.ownerlessStatModifiers[0].isMeatBunBuff, label + " ordinary-identical-buff-survives");
            int remaining = target.ownerlessStatModifiers.Count;
            int recalculations = target.stats.Recalculations;
            target.NativeDamageCleanup();
            Check(target.ownerlessStatModifiers.Count == remaining && target.stats.Recalculations == recalculations,
                label + " repeated-damage-no-extra-removal");
            Check(loaded.modifiers.Count == 3 && loaded.modifiers[1].isMeatBunBuff == !legacy,
                label + " saved-inventory-unchanged");
            RecoveryInventory again = DecodeRecoveryInventory(EncodeRecoveryInventory(CaptureRecoveryInventory(target)));
            Check(again != null && again.modifiers.Count == remaining && !again.modifiers.Exists(modifier => modifier.isMeatBunBuff),
                label + " resave-after-damage");
        }
        private static void CodecCases()
        {
            PlayerController player = BuffedPlayer();
            Setup(player, false);
            StatModifier ignored = StatModifier.Create(PlayerStats.StatType.Damage, StatModifier.ModifyMethod.MULTIPLICATIVE, 5f);
            ignored.ignoredForSaveData = true;
            ignored.isMeatBunBuff = true;
            player.ownerlessStatModifiers.Insert(0, ignored);
            RecoveryInventory captured = CaptureRecoveryInventory(player);
            CheckModifiers(captured, true, "capture-filters-ignored-without-shifting-markers");
            RecoveryInventory decoded = DecodeRecoveryInventory(EncodeRecoveryInventory(captured));
            CheckModifiers(decoded, true, "inventory-codec");
            CheckModifiers(DecodeRecoveryInventory(EncodeLegacyRecoveryInventory(captured)), false, "legacy-inventory-no-inference");
            for (int pass = 0; pass < 3; pass++) decoded = DecodeRecoveryInventory(EncodeRecoveryInventory(decoded));
            CheckModifiers(decoded, true, "three-save-restore-cycles");
            byte[] packet = EncodeRecoveryInventory(captured);
            byte[] truncated = new byte[packet.Length - 1];
            Array.Copy(packet, truncated, truncated.Length);
            Check(DecodeRecoveryInventory(truncated) == null, "truncated-flag-tail-rejected");
            byte[] extra = new byte[packet.Length + 1];
            Array.Copy(packet, extra, packet.Length);
            Check(DecodeRecoveryInventory(extra) == null, "extra-tail-still-rejected");
            byte[] unknown = EncodeLegacyRecoveryInventory(captured);
            Array.Resize(ref unknown, unknown.Length + 4);
            Check(DecodeRecoveryInventory(unknown) == null, "unknown-tail-still-rejected");
            foreach (StatModifier modifier in captured.modifiers) modifier.isMeatBunBuff = false;
            CheckModifiers(DecodeRecoveryInventory(EncodeRecoveryInventory(captured)), false, "all-unmarked");
            CheckModifiers(DecodeLegacyRecoveryInventory(EncodeRecoveryInventory(captured)), false, "unmarked-writer-still-legacy-readable");
            RecoveryInventory empty = new RecoveryInventory();
            Check(DecodeRecoveryInventory(EncodeRecoveryInventory(empty)).modifiers.Count == 0, "zero-modifiers");
            RecoveryInventory full = new RecoveryInventory { health = 3f };
            for (int index = 0; index < 256; index++)
            {
                StatModifier modifier = StatModifier.Create(PlayerStats.StatType.Damage, StatModifier.ModifyMethod.MULTIPLICATIVE, 1f);
                modifier.isMeatBunBuff = index == 0 || index == 127 || index == 255;
                full.modifiers.Add(modifier);
            }
            RecoveryInventory maximum = DecodeRecoveryInventory(EncodeRecoveryInventory(full));
            Check(maximum != null && maximum.modifiers.Count == 256, "maximum-modifier-count");
            if (maximum != null)
            {
                int marked = 0;
                for (int index = 0; index < maximum.modifiers.Count; index++)
                {
                    bool expected = index == 0 || index == 127 || index == 255;
                    Check(maximum.modifiers[index].isMeatBunBuff == expected, "maximum-marker-index-" + index);
                    if (maximum.modifiers[index].isMeatBunBuff) marked++;
                }
                PlayerController target = new PlayerController();
                Setup(target, true);
                Instance.ApplyRecoveryInventory(target, maximum);
                target.NativeDamageCleanup();
                Check(marked == 3 && target.ownerlessStatModifiers.Count == 253, "multiple-marked-cleaned-once");
            }
        }
        public static int Main()
        {
            Case("codec", CodecCases);
            foreach (bool host in new[] { false, true })
                foreach (bool legacy in new[] { false, true })
                    foreach (bool samePlayer in new[] { false, true })
                    {
                        bool selectedHost = host, selectedLegacy = legacy, selectedPlayer = samePlayer;
                        Case("container", delegate { RestoredDamage(selectedHost, selectedLegacy, selectedPlayer); });
                    }
            Console.WriteLine("RECOVERY-MEATBUN checks=" + checks + " failures=" + failures + " nativeUnity=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
