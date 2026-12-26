using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayerPlugin = PastLoadoutFixture;
using Mathf = System.Math;

public partial class PastLoadoutFixture
{
    static PastLoadoutFixture Instance;
    struct SharedKeyPacket { public long TargetId, TxId; }
    class BottleState
    {
        public readonly Dictionary<EmptyBottleItem, SharedKeyPacket> sharedKeyBottles = new Dictionary<EmptyBottleItem, SharedKeyPacket>();
    }
    readonly BottleState sharedKeysLocalState = new BottleState();
    bool IsClient, hosting = true, sessionStarted = true;
    const int MaxPeers = 3;
    int myFloor, hostFloorCounter;
    enum PlayableCharacters { Pilot, Gunslinger }
    class GameManager
    {
        public static bool HasInstance = true, IsGunslingerPast, IsCoopPast;
        public static GameManager Instance = new GameManager();
        public enum LevelOverrideState { NONE, END_TIMES }
        public LevelOverrideState CurrentLevelOverrideState;
        public PlayerController PrimaryPlayer;
        public string loaded;
        public void LoadCustomLevel(string scene) { loaded = scene; }
    }
    static class ArkController { public static bool IsResettingPlayers; }
    class FloorDescriptor
    {
        public uint epoch = 3;
        public int generation = 8;
        public bool resume;
        public byte arkReset;
    }
    byte clientArkReset;
    bool clientRecoveryRequired, clientRecoveryApplied, clientHostResumeRequired;
    enum EtgCleanupReason { FloorTransition }
    PastLoadoutFixture domainRoutes { get { return this; } }
    PastLoadoutFixture clientRecoveryProgress { get { return this; } }
    void RecordArkFactoryReset() { Check(clientRecoveryApplied, "reset during pending recovery"); }
    void Cleanup(EtgCleanupReason reason)
    {
        if (GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES)
            Check(preArkLoadoutSnapshot != null, "client cleared Ark scene before saving inventory");
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
        clears++;
    }
    class QueueState
    {
        public List<SequentialPastEntry> hostSequentialPastQueue = new List<SequentialPastEntry>();
        public bool hasLastAdvancedSequentialPast, acquired;
        public uint lastAdvancedEpoch;
        public int lastAdvancedSourceFloor, hostSequentialPastTransitionToken;
        public float seqPastDupBlockedLogAt;
        public PlayerController seqPastLockedPlayer;
        public IEnumerator hostSequentialPastCoroutine;
        public QueueState seqPastSuppression { get { return this; } }
        public void Acquire() { acquired = true; }
        public void Restore() { acquired = false; }
    }
    readonly QueueState seqPastState = new QueueState();
    class Time { public static float unscaledTime, unscaledDeltaTime = 0.25f; }
    class TimeTubeCreditsController { public static bool IsTimeTubing; }
    class Shader { public static void SetGlobalFloat(string name, float value) { Check(value == 0f, "tube not cleared"); } }
    class AkSoundEngine { public static void PostEvent(string name, object target) { Check(target == Instance, "transition owner"); } }
    class BraveCameraUtility { public static float? OverrideAspect; }
    class SuperReaperController { public static bool PreventShooting; }
    class Minimap { public static bool HasInstance; public static Minimap Instance; public bool TemporarilyPreventMinimap; }
    class Pixelator
    {
        public static bool HasInstance;
        public static Pixelator Instance;
        public bool KillAllFades, DoFinalNonFadedLayer, DoMinimap;
        public object AdditionalCoreStackRenderPass;
        public void ClearFreezeFrame() { throw new Exception("no renderer"); }
        public void LerpToLetterbox(float value, float duration) { throw new Exception("no renderer"); }
    }
    class GameUIRoot
    {
        public static bool HasInstance;
        public static GameUIRoot Instance;
        public void ToggleUICamera(bool enabled) { throw new Exception("no camera"); }
    }
    class PastSceneWire
    {
        public const int SequentialTransition = 1;
        public class Frame
        {
            public int Kind, Id, SortingLayer, SortingOrder;
            public bool Visible;
            public string Source, Text;
            public float[] Values;
        }
    }
    uint sessionEpoch = 3;
    int hostSeqTransitionToken, clears;
    object hostSeqTransitionPackets;
    bool seqPastInputLocked, overlay, settled, victory;
    object gameObject { get { return this; } }
    PastLoadoutFixture floorArrival { get { return this; } }
    PastLoadoutFixture victorySettlementGate { get { return this; } }
    PastLoadoutFixture settlementDisplay { get { return this; } }
    IEnumerator StartCoroutine(IEnumerator work) { Check(work.MoveNext(), "overlay did not wait"); return work; }
    void StopCoroutine(IEnumerator work) { throw new Exception("unexpected replacement"); }
    void ShowSequentialPastTransitionOverlay(int slot, PlayableCharacters character, string name, string scene, int remaining, float duration, int floor) { overlay = true; }
    void PublishSequentialPastTransition(PastSceneWire.Frame frame) { Check(frame.Visible == overlay, "overlay mismatch"); }
    void ResetPixelatorForSequentialPastExit(bool clear, bool unfade) { Check(clear && unfade, "cancel left screen covered"); }
    void ClearSequentialPastTransitionOverlay(bool release) { overlay = !release; }
    void ClearPastScene() { clears++; }
    void ClearBossDeathView() { clears++; }
    void ClearCoopPastDuel() { clears++; }
    void ResetForNextSettlement() { victory = false; }
    void BeginNextPast() { settled = false; }
    void PublishHostVictoryOutcome() { victory = true; }
    void RequestVictorySettlement(int result, bool failed) { settled = victory && !failed; }
    int connected = 7;
    bool CoopSlotConnected(int slot) { return (connected & (1 << slot)) != 0; }
    void CaptureParadoxInfiniteStarterGun(PlayerController player) { Check(player.inventory != null, "missing inventory"); }
    void ApplyCoopPastLoadoutAndCleanup(PlayerController player) { Check(player.factoryResets > 0, "cleanup preceded reset"); }
    void LogBoth(string text) { if (text.Contains("error:")) throw new Exception(text); }
    void ReconstructMergedVolley(Gun gun, PickupState state) { throw new Exception("unexpected gun restore"); }
    void TakeOverChestCarry(ChestTeleporterItem item) { Check(item.owner != null, "unmounted teleporter"); }
    class StatModifier
    {
        public enum ModifyMethod { ADDITIVE }
        public ModifyMethod modifyType;
        public PlayerStats.StatType statToBoost;
        public float amount;
    }
    class PlayerStats
    {
        public enum StatType { Curse }
        public void RecalculateStats(PlayerController player, bool force, bool preview) { player.recalculations++; }
    }
    class PickupObject
    {
        public int PickupObjectId, reads, writes;
        public bool HasBeenStatProcessed, HasProcessedStatMods, PersistsOnDeath;
        public StatModifier[] passiveStatModifiers;
        public PickupObject gameObject { get { return this; } }
        public tk2dBaseSprite sprite;
        public virtual void MidGameSerialize(List<object> data) { writes++; }
        public virtual void MidGameDeserialize(List<object> data) { reads++; }
        public PickupObject Clone() { return (PickupObject)MemberwiseClone(); }
        public T GetComponent<T>() where T : class { return this as T; }
    }
    class PassiveItem : PickupObject { bool m_pickedUpThisRun; }
    class PlayerOrbitalItem : PassiveItem { public PlayerOrbital OrbitalPrefab; }
    class PlayerOrbital : PickupObject {}
    class BabyDragunController { public PickupObject HeadAnimator; }
    class tk2dBaseSprite
    {
        public object Collection;
        public int spriteId;
        public void SetSprite(object collection, int id) { throw new Exception("unexpected orbital"); }
        public void SetSprite(string name) { throw new Exception("unexpected flask"); }
    }
    class EstusFlaskItem : PlayerItem {
        public int numDrinksPerFloor = 2, m_remainingDrinksThisFloor;
        public string HasDrinkSprite, NoDrinkSprite;
    }
    class MetronomeItem : PassiveItem {}
    class ChestTeleporterItem : PlayerItem {}
    class AmmoPickup : PickupObject { public enum AmmoPickupMode { Full } public AmmoPickupMode mode; }
    class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
    class NPCCellKeyItem : PickupObject {}
    class CurrencyPickup : PickupObject { public int currencyValue; }
    class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
    class SilencerItem : PlayerItem {}
    class Gun : PickupObject
    {
        public List<int> DuctTapeMergedGunIDs;
        public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, IsMinusOneGun, CanBeSold, CanBeDropped, InfiniteAmmo;
        public int ammo, ClipShotsRemaining, ClipCapacity, AdjustedMaxAmmo;
    }
    class Inventory
    {
        public List<Gun> AllGuns = new List<Gun>();
        public Gun CurrentGun;
        public void DestroyAllGuns() { AllGuns.Clear(); CurrentGun = null; }
        public Gun AddGunToInventory(Gun gun, bool makeActive)
        {
            var added = (Gun)gun.Clone();
            AllGuns.Add(added);
            if (makeActive) CurrentGun = added;
            return added;
        }
        public void ChangeGun(int delta, bool instant, bool notify) { throw new Exception("unexpected switch"); }
    }
    class HealthHaver
    {
        public float Armor;
        public float GetMaxHealth() { return 3f; }
        public float GetCurrentHealth() { return 2f; }
        public void SetHealthMaximum(float value) { throw new Exception("unexpected health change"); }
        public void ForceSetCurrentHealth(float value) { Check(value == 2f, "health changed"); }
    }
    class Wallet { public int KeyBullets, Currency; }
    class DebrisObject { public PickupObject gameObject; }
    class PlayerController
    {
        public List<PassiveItem> passiveItems = new List<PassiveItem>();
        public List<PlayerItem> activeItems = new List<PlayerItem>();
        public Inventory inventory = new Inventory();
        public Gun CurrentGun { get { return inventory.CurrentGun; } }
        public PlayerStats stats = new PlayerStats();
        public HealthHaver healthHaver = new HealthHaver();
        public Wallet carriedConsumables = new Wallet();
        public int Blanks, capacity = 3, grants, firstRewards, factoryResets, recalculations, drops;
        public bool ForceZeroHealthState, CharacterUsesRandomGuns, IsVisible;
        public bool HasActiveItem(int id) { return activeItems.Exists(item => item.PickupObjectId == id); }
        public void GetEquippedWith(PlayerItem active)
        {
            Check(active.ForceAsExtant && active.owner == this && active.Picked, "not the prepared instance");
            grants++;
            if (HasActiveItem(active.PickupObjectId)) return;
            if (activeItems.Count == capacity) DropActiveItem(activeItems[0], 4f, false);
            activeItems.Add(active);
        }
        public bool HasPickupID(int id) { return HasActiveItem(id); }
        public void SetInputOverride(string name) { Check(name == "seq_past_transition", "unexpected lock"); }
        public void ClearInputOverride(string name) { Check(name == "ark", "not an ark reset"); }
        public void ClearAllInputOverrides() { Check(IsVisible, "invisible after ark reset"); }
        public void ResetToFactorySettings(bool force, bool heal)
        {
            Check(force && heal && ArkController.IsResettingPlayers, "not a past reset");
            factoryResets++;
            inventory.DestroyAllGuns();
            activeItems.RemoveAll(item => !item.PersistsOnDeath);
        }
        public DebrisObject DropPassiveItem(PassiveItem item) { throw new Exception("unexpected passive"); }
        public DebrisObject DropActiveItem(PlayerItem item, float force, bool death)
        {
            Check(activeItems.Remove(item) && !item.PersistsOnDeath, "lost persistent item");
            drops++;
            return new DebrisObject { gameObject = item };
        }
    }
    class PlayerItem : PickupObject
    {
        bool m_pickedUpThisRun, m_pickedUp;
        public bool Picked { get { return m_pickedUp && m_pickedUpThisRun; } }
        PlayerController LastOwner { set { owner = value; } }
        void HandleLootMods(PlayerController player) { player.firstRewards++; }
        void HandleEncounterable(PlayerController player) { player.firstRewards++; }
        public bool ForceAsExtant, UsesNumberOfUsesBeforeCooldown;
        public float CurrentTimeCooldown, CurrentDamageCooldown;
        public int CurrentRoomCooldown, numberOfUses = 1, m_cachedNumberOfUses;
        public PlayerController owner;
        public void Pickup(PlayerController player)
        {
            if (m_pickedUp) return;
            if (!m_pickedUpThisRun) { HandleLootMods(player); HandleEncounterable(player); }
            LastOwner = player;
            m_pickedUp = m_pickedUpThisRun = true;
            player.GetEquippedWith(this);
        }
        IEnumerator deferred;
        public void StartCoroutine(IEnumerator action) { if (action.MoveNext()) deferred = action; }
        void Start() { m_cachedNumberOfUses = numberOfUses; }
        public void StartFrame()
        {
            Start();
            if (deferred != null) deferred.MoveNext();
        }
    }
    class EmptyBottleItem : PlayerItem
    {
        public enum EmptyBottleContents { NONE, BLANK = 7, KEY = 8 }
        public EmptyBottleContents Contents;
        public override void MidGameSerialize(List<object> fields)
        {
            base.MidGameSerialize(fields);
            fields.Add((int)Contents);
        }
        public override void MidGameDeserialize(List<object> fields)
        {
            base.MidGameDeserialize(fields);
            Check(fields.Count == 1, "invalid bottle state");
            Contents = (EmptyBottleContents)fields[0];
        }
        public void Drink()
        {
            if (Contents == EmptyBottleContents.BLANK) owner.Blanks++;
            Contents = EmptyBottleContents.NONE;
        }
    }
    static class PickupObjectDatabase
    {
        public static Dictionary<int, PickupObject> templates = new Dictionary<int, PickupObject>();
        public static PickupObject GetById(int id) { return templates[id]; }
    }
    static class UnityEngine
    {
        public static class Object
        {
            public static T Instantiate<T>(T template) where T : PickupObject { return (T)template.Clone(); }
            public static void Destroy(PickupObject item) { Check(item != null, "missing drop"); }
        }
    }
    static class LootEngine
    {
        public static void GivePrefabToPlayer(PickupObject prefab, PlayerController player)
        {
            var active = (PlayerItem)prefab.Clone();
            active.ForceAsExtant = true;
            active.Pickup(player);
        }
    }
    static void Check(bool condition, string label) { if (!condition) throw new Exception(label); }
    void QueueGunslinger(bool disconnect)
    {
        GameManager.Instance.loaded = null;
        GameManager.IsGunslingerPast = false;
        seqPastState.hostSequentialPastQueue.Add(new SequentialPastEntry { slot = 1, character = PlayableCharacters.Gunslinger,
            isGunslingerPast = true, scene = "tt_bullethell" });
        Check(TryAdvanceToNextQueuedPast() && overlay && seqPastState.acquired && IsSequentialPastTransitionLocked(), "overlay missing");
        if (disconnect) connected = 1;
        var transition = seqPastState.hostSequentialPastCoroutine;
        while (transition.MoveNext()) {}
        if (disconnect)
            Check(settled && !overlay && !seqPastState.acquired && !IsSequentialPastTransitionLocked() && clears == 0
                && ArkReset == 0 && GameManager.Instance.loaded == null, "disconnected during overlay still changed past");
        else
            Check(!settled && clears == 3 && ArkReset == 2 && GameManager.Instance.loaded == "tt_bullethell", "gunslinger handoff missing");
    }
    static void Exercise(bool direct, EmptyBottleItem.EmptyBottleContents wanted, bool client)
    {
        Instance = new PastLoadoutFixture { IsClient = client, hosting = !client };
        var player = GameManager.Instance.PrimaryPlayer = new PlayerController { Blanks = 2 };
        var gun = new Gun { PickupObjectId = 15, AdjustedMaxAmmo = 100 };
        PickupObjectDatabase.templates[15] = gun;
        player.inventory.AddGunToInventory(gun, true).ammo = 37;
        var charge = new PlayerItem { PickupObjectId = 71, UsesNumberOfUsesBeforeCooldown = true, numberOfUses = 3 };
        var flask = new EmptyBottleItem { PickupObjectId = 558 };
        var kept = new PlayerItem { PickupObjectId = 300, PersistsOnDeath = true };
        foreach (var item in new PlayerItem[] { flask, kept, charge })
        {
            PickupObjectDatabase.templates[item.PickupObjectId] = item.Clone();
            item.ForceAsExtant = true;
            item.Pickup(player);
            item.HasBeenStatProcessed = item.HasProcessedStatMods = true;
            item.StartFrame();
        }
        flask.Contents = wanted;
        bool key = wanted == EmptyBottleItem.EmptyBottleContents.KEY;
        if (key) Instance.sharedKeysLocalState.sharedKeyBottles[flask] = new SharedKeyPacket { TargetId = 123, TxId = 17 };
        charge.numberOfUses = 1;
        charge.CurrentRoomCooldown = 2;
        charge.CurrentTimeCooldown = 1.75f;
        charge.CurrentDamageCooldown = 36.5f;
        Check(player.firstRewards == 6 && player.grants == 3, "first pickup control not reached");
        player.grants = player.firstRewards = 0;
        if (client)
        {
            GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
            Instance.AcceptFloor(new FloorDescriptor { arkReset = direct ? (byte)2 : (byte)1 });
            Check(Instance.clears == 1 && flask.writes == 1 && player.factoryResets == 0, "client missed pre-Ark snapshot at descriptor acceptance");
            Instance.FollowFloor();
        }
        else Instance.CapturePreArkLoadoutSnapshot();
        if (!direct)
        {
            if (!client) ResetArkPlayer(player, 1);
            Check(player.activeItems.Count == 1 && player.activeItems[0] == kept, "ordinary past did not clear");
            flask.Contents = EmptyBottleItem.EmptyBottleContents.NONE;
            Instance.sharedKeysLocalState.sharedKeyBottles.Clear();
            charge.numberOfUses = 99;
            player.activeItems.Add(new PlayerItem { PickupObjectId = 558 });
            player.inventory.AddGunToInventory(new Gun { PickupObjectId = 4 }, true);
            if (client) Instance.AcceptFloor(new FloorDescriptor { generation = 9, arkReset = 2 });
            else Instance.CapturePreArkLoadoutSnapshot();
        }
        kept.CurrentRoomCooldown = 4;
        player.carriedConsumables.KeyBullets = 13;
        if (client) Instance.FollowFloor();
        else if (!direct) Instance.QueueGunslinger(false);
        else ResetArkPlayer(player, 2);
        Check(player.inventory.AllGuns.Count == 1 && player.CurrentGun.PickupObjectId == 15 && player.CurrentGun.ammo == 37,
            "ordinary past gun survived or original ammo lost");
        var restored = (EmptyBottleItem)player.activeItems.Find(item => item.PickupObjectId == 558);
        var charges = player.activeItems.Find(item => item.PickupObjectId == charge.PickupObjectId);
        ResetArkPlayer(player, 2);
        Console.WriteLine("{0} {1} wanted={2} got={3} reads={4} uses={5} cd={6}/{7}/{8} first={9}",
            client ? "client" : "host", direct ? "direct" : "ordinary->gunslinger", wanted, restored.Contents,
            restored.reads, charges.numberOfUses, charges.CurrentRoomCooldown, charges.CurrentTimeCooldown, charges.CurrentDamageCooldown, player.firstRewards);
        Check(flask.writes == 1 && charge.writes == 1 && restored.owner == player && charges.owner == player, "capture or ownership mismatch");
        Check(player.activeItems.Count == 3 && player.activeItems.Contains(kept) && kept.CurrentRoomCooldown == 4 && kept.reads == 0 && kept.Picked && kept.owner == player, "persistent overwritten");
        Check(player.carriedConsumables.KeyBullets == 13 && !ArkController.IsResettingPlayers && !Instance.pastTransition.NeedsLoadoutRestore, "key or reset leaked");
        Check((restored == flask) == direct && (charges == charge) == direct && restored.Contents == wanted, "wrong bottle instance or contents");
        Check(player.grants == (direct ? 0 : 2) && player.drops == (direct ? 0 : 1) && player.firstRewards == 0, "extra grant, capacity overflow or first reward replay");
        Check(restored.reads == (direct ? 0 : 1) && charges.reads == restored.reads && restored.HasBeenStatProcessed && restored.HasProcessedStatMods, "read count or picked flags");
        Check(charges.numberOfUses == 1 && charges.CurrentRoomCooldown == 2 && charges.CurrentTimeCooldown == 1.75f && charges.CurrentDamageCooldown == 36.5f, "uses/cooldowns lost");
        if (!direct) charges.StartFrame();
        Check(charges.m_cachedNumberOfUses == 3, "partial uses became future recharge capacity");
        SharedKeyPacket receipt;
        Check(Instance.sharedKeysLocalState.sharedKeyBottles.TryGetValue(restored, out receipt) == key
            && (!key || (receipt.TargetId == 123 && receipt.TxId == 17)), "past bottle lost or minted receipt");
        if (!key) { restored.Drink(); restored.Drink(); }
        Check(player.Blanks == (wanted == EmptyBottleItem.EmptyBottleContents.BLANK ? 3 : 2), "wrong number of blanks");
        Check(((EmptyBottleItem)PickupObjectDatabase.GetById(558)).Contents == EmptyBottleItem.EmptyBottleContents.NONE, "prefab mutated");
    }
    public static void Run()
    {
        int failures = 0;
        Instance = new PastLoadoutFixture { IsClient = true, hosting = false, myFloor = 7 };
        GameManager.Instance.PrimaryPlayer = new PlayerController();
        Instance.AcceptFloor(new FloorDescriptor());
        Instance.AcceptFloor(new FloorDescriptor { generation = 7, arkReset = 1 });
        Instance.AcceptFloor(new FloorDescriptor { epoch = 4, arkReset = 1 });
        Instance.AcceptFloor(new FloorDescriptor { resume = true, arkReset = 1 });
        Instance.clientRecoveryRequired = true;
        Instance.AcceptFloor(new FloorDescriptor { arkReset = 1 });
        Check(Instance.preArkLoadoutSnapshot == null && Instance.clientArkReset == 0, "ineligible descriptor captured inventory");
        Instance.clientRecoveryApplied = true;
        Instance.AcceptFloor(new FloorDescriptor { arkReset = 1 });
        Instance.FollowFloor();
        Check(Instance.preArkLoadoutSnapshot != null && GameManager.Instance.PrimaryPlayer.factoryResets == 1, "applied recovery missed Ark reset");
        foreach (bool direct in new[] { true, false })
            foreach (var contents in new[] { EmptyBottleItem.EmptyBottleContents.BLANK, EmptyBottleItem.EmptyBottleContents.NONE, EmptyBottleItem.EmptyBottleContents.KEY })
                foreach (bool client in new[] { false, true })
                    try { Exercise(direct, contents, client); }
                    catch (Exception error) { failures++; Console.WriteLine("FAIL " + error.Message); }
        Instance = new PastLoadoutFixture();
        var queue = Instance.seqPastState.hostSequentialPastQueue;
        GameManager.IsGunslingerPast = true;
        for (int slot = 1; slot <= 2; slot++) queue.Add(new SequentialPastEntry { slot = slot, isGunslingerPast = true, scene = "tt_bullethell" });
        Instance.NotifyHostCustomLevelLoadedForSequentialPast("tt_bullethell");
        Check(queue.Count == 1 && queue[0].slot == 2 && Instance.HasEligibleQueuedSequentialPast(), "same past consumed twice");
        Instance.connected = 3;
        Check(!Instance.HasEligibleQueuedSequentialPast(), "disconnected past still eligible");
        Instance = new PastLoadoutFixture();
        var player = GameManager.Instance.PrimaryPlayer = new PlayerController();
        player.activeItems.Add(new EmptyBottleItem { PickupObjectId = 558, Contents = EmptyBottleItem.EmptyBottleContents.BLANK });
        Instance.CapturePreArkLoadoutSnapshot();
        ResetArkPlayer(player, 1);
        Instance.QueueGunslinger(true);
        Check(player.grants == 0 && player.activeItems.Count == 0 && Instance.pastTransition.NeedsLoadoutRestore, "ineligible restored inventory");
        Check(failures == 0, "past loadout cases failed: " + failures);
        Console.WriteLine("PASS past loadout: host/client direct and cleared, one read, charge capacity, retained item, same-scene queue and mid-overlay disconnect");
    }
}
