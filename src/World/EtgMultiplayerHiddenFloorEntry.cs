using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class PitSweepState
        {
            public BepInEx.Configuration.ConfigEntry<string> cfgPitGuardMode;
            public int sweepRoundRobinCursor;

            public bool floorLootSummaryDirty = true;
            public bool cachedHasHighValueLoot;
            public int cachedHighValueLootCount;
            public PitGuardState hostPitGuard;
            public readonly float[] remotePitfallConfirmUntil = new float[MaxPeers + 1];
            public readonly string[] remotePitfallConfirmScene = new string[MaxPeers + 1];

            // Hover-reset tracking for SecretFloorInteractableController / SellCellController (fixes vanilla m_timeHovering leak).
            public readonly Dictionary<int, float> pitFlightLastHoverAt = new Dictionary<int, float>();
            public readonly HashSet<int> localClaimedPickupNetIds = new HashSet<int>();
            public readonly System.Text.StringBuilder sweepTextBuilder = new System.Text.StringBuilder(160);
            public readonly List<IntVector2> pitBfsQueue = new List<IntVector2>(64);
            public readonly HashSet<int> pitBfsVisited = new HashSet<int>();
            public bool clientPitSweepWindowActive;
            public float clientPitSweepWindowUntil;
            internal readonly EtgMultiplayer.PitSweepFlow Flow = new EtgMultiplayer.PitSweepFlow();
        }

        private readonly PitSweepState pitSweep = new PitSweepState();

        private sealed class PitSweepTransactionState
        {
            public uint lastPitSweepEpoch;
            public int lastPitSweepFloor = -1;
            public bool pitSweepInProgress;
            // Reusable sweep scratch buffers (0-GC hot path).
            public readonly List<NetPickup> scratchSweepPickups = new List<NetPickup>(64);
            public readonly List<WorldCoin> scratchSweepCoins = new List<WorldCoin>(64);
            public readonly DeferredRewardLedger pitSweepCarryoverLedger = new DeferredRewardLedger(64);
            public readonly HashSet<int> ratCollapseRelocatedRooms = new HashSet<int>();
            public readonly PendingFloorSweepReport pendingFloorSweepReport = new PendingFloorSweepReport();
            public int pitSweepCarryoverDeliveredThisFrame;
            public GameManager pitSweepCarryoverGm;
            public Func<DeferredRewardEntry, bool> cachedPitSweepCarryoverCallback;
            public Action<string> cachedPitSweepLogBoth;
        }

        private readonly PitSweepTransactionState pitSweepTransaction = new PitSweepTransactionState();

        internal struct PitGuardState
        {
            public string confirmTargetKey;
            public float confirmUntil;
            public float bounceCooldownUntil;
            public float noticeUntil;
            public string cachedNoticeText;
        }

        internal sealed class PendingFloorSweepReport
        {
            public bool active;
            public bool armedForFloor;
            public float readyAt;
            public float expiresAt;
            public int totalItems;
            public int keys;
            public int ratKeys;
            public int blanks;
            public int armor;
            public int ammo;
            public int coins;
            public int equipment;
            public string highlight1;
            public string highlight2;
            public string cachedTitle;
            public string cachedDetail;

            public void Clear()
            {
                active = false;
                armedForFloor = false;
                readyAt = 0f;
                expiresAt = 0f;
                totalItems = keys = ratKeys = blanks = armor = ammo = coins = equipment = 0;
                highlight1 = highlight2 = cachedTitle = cachedDetail = null;
            }
        }

        internal sealed class RatCollapseDrops
        {
            public Vector2 center;
            public int flushed;
            public int skipped;
        }

        private void BindPitSweepConfig() { pitSweep.Flow.BindPitSweepConfig(new PitSweepPort(this)); }
        private void ClearPitSweepSessionState() { pitSweep.Flow.ClearPitSweepSessionState(new PitSweepPort(this)); }
        private void DrawPitGuardAndSweepHud() { pitSweep.Flow.DrawPitGuardAndSweepHud(new PitSweepPort(this)); }
        internal void MarkFloorLootSummaryDirty() { pitSweep.Flow.MarkFloorLootSummaryDirty(new PitSweepPort(this)); }
        internal void RecordClientAutoSweptPickup(int pickupId) { pitSweep.Flow.RecordClientAutoSweptPickup(new PitSweepPort(this), pickupId); }
        private void RelocateRatPhaseCollapseLoot(Dungeonator.RoomHandler srcRoom, Dungeonator.RoomHandler dstRoom, string phaseTag) { pitSweep.Flow.RelocateRatPhaseCollapseLoot(new PitSweepPort(this), srcRoom, dstRoom, phaseTag); }
        internal bool ResetHoverIfStale(UnityEngine.Component controller, System.Reflection.FieldInfo hoverField) { return pitSweep.Flow.ResetHoverIfStale(new PitSweepPort(this), controller, hoverField); }
        private void ResetPitSweepFloorState(bool activateReport) { pitSweep.Flow.ResetPitSweepFloorState(new PitSweepPort(this), activateReport); }
        private string ResolvePitfallFloorDestination(global::PlayerController player) { return pitSweep.Flow.ResolvePitfallFloorDestination(new PitSweepPort(this), player); }
        private bool ShouldDeferRemotePitfallForUnclaimedLoot(int slot, string targetScene) { return pitSweep.Flow.ShouldDeferRemotePitfallForUnclaimedLoot(new PitSweepPort(this), slot, targetScene); }
        private void TickPitGuard() { pitSweep.Flow.TickPitGuard(new PitSweepPort(this)); }
        private void TickPitSweepCarryover() { pitSweep.Flow.TickPitSweepCarryover(new PitSweepPort(this)); }
        private void TryCommitPitSweepOnce(uint epoch, int floorGen, FloorDescriptor floor, string targetScene) { pitSweep.Flow.TryCommitPitSweepOnce(new PitSweepPort(this), epoch, floorGen, floor, targetScene); }
        private bool TryDeliverPitSweepCarryoverEntry(DeferredRewardEntry entry) { return pitSweep.Flow.TryDeliverPitSweepCarryoverEntry(new PitSweepPort(this), entry); }
        private bool TryGuardHostPitfallEntry(global::PlayerController player, string targetScene, UnityEngine.Vector2 pitCenter, bool isFlying) { return pitSweep.Flow.TryGuardHostPitfallEntry(new PitSweepPort(this), player, targetScene, pitCenter, isFlying); }
        private bool TryRedropRatPunchoutEntry(DeferredRewardEntry entry, RatCollapseDrops drops) { return pitSweep.Flow.TryRedropRatPunchoutEntry(new PitSweepPort(this), entry, drops); }

        internal struct PitSweepPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal PitSweepPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal PitSweepState Sweep { get { return owner.pitSweep; } }
            internal BepInEx.Configuration.ConfigFile Config { get { return owner.Config; } }
            internal const int MaxPeers = EtgMultiplayerPlugin.MaxPeers;
            internal const float PeerTimeout = EtgMultiplayerPlugin.PeerTimeout;

            internal struct PickupEnumerator
            {
                private System.Collections.Generic.Dictionary<int, NetPickup>.ValueCollection.Enumerator entries;
                internal PickupEnumerator(EtgMultiplayerPlugin p) { entries = p.netPickupsById.Values.GetEnumerator(); }
                public bool MoveNext() { return entries.MoveNext(); }
                public object Current { get { return entries.Current; } }
                public PickupEnumerator GetEnumerator() { return this; }
            }

            internal PickupEnumerator Pickups { get { return new PickupEnumerator(owner); } }
            internal void ClearScratchPickups() { owner.pitSweepTransaction.scratchSweepPickups.Clear(); }
            internal void ClearSweepScratch()
            {
                ClearScratchPickups();
                owner.pitSweepTransaction.scratchSweepCoins.Clear();
            }
            internal void AddScratchPickup(object item) { owner.pitSweepTransaction.scratchSweepPickups.Add((NetPickup)item); }
            internal int ScratchPickupCount { get { return owner.pitSweepTransaction.scratchSweepPickups.Count; } }
            internal object ScratchPickupAt(int index) { return owner.pitSweepTransaction.scratchSweepPickups[index]; }
            internal PickupObject EntryPickup(object e) { return ((NetPickup)e).pickup; }
            internal object EntryState(object e) { return ((NetPickup)e).state; }
            internal bool EntryHasRainbowGroup(object e) { return ((NetPickup)e).rainbowGroup != null; }
            internal RewardPedestal EntryPedestal(object e) { return ((NetPickup)e).pedestal; }
            internal DebrisObject EntryDebris(object e) { return ((NetPickup)e).debris; }
            internal System.Guid EntryOwner(object e) { return ((NetPickup)e).owner; }
            internal bool EntryClaimed(object e) { return ((NetPickup)e).claimed; }
            internal int EntryNetId(object e) { return ((NetPickup)e).netId; }
            internal bool IsPickupTracked(int netId) { return owner.netPickupsById.ContainsKey(netId); }
            internal object CopyState(object s) { return ((PickupState)s).CopyForAcquisition(); }
            internal int StatePickupId(object s) { return ((PickupState)s).pickupId; }
            internal int StateKind(object s) { return ((PickupState)s).kind; }
            internal int StateFlags(object s) { return ((PickupState)s).flags; }
            internal bool IsDownedOrGhost(int slot)
            {
                PlayerVitals v;
                return owner.playerVitals.TryGetValue(slot, out v) && v != null && (v.flags & 1) != 0;
            }

            internal bool HasActiveRatTheft(int netId) { return owner.activeHostRatThefts.ContainsKey(netId); }
            internal int TakePickupNetId() { return owner.pickupGrantAndIdentity.TakePickupNetId(); }
            internal void EnsureCarryoverCallbacks()
            {
                if (owner.pitSweepTransaction.cachedPitSweepCarryoverCallback == null)
                    owner.pitSweepTransaction.cachedPitSweepCarryoverCallback = owner.TryDeliverPitSweepCarryoverEntry;
                if (owner.pitSweepTransaction.cachedPitSweepLogBoth == null)
                    owner.pitSweepTransaction.cachedPitSweepLogBoth = owner.LogBoth;
            }

            internal static bool IsPastScene(string scene) { return EtgMultiplayerPlugin.IsPastScene(scene); }
            internal static string MenuText(string en, string zh) { return EtgMultiplayerPlugin.MenuText(en, zh); }
            internal static bool IsOrdinarySharedKey(PickupObject p) { return EtgMultiplayerPlugin.IsOrdinarySharedKey(p); }
            internal static bool TryDeliverParallelPunchoutSlots(DeferredRewardEntry e, System.Func<int, int, bool> f) { return EtgMultiplayerPlugin.TryDeliverParallelPunchoutSlots(e, f); }
            internal static int NetworkRoomKey(IntVector2 origin) { return EtgMultiplayerPlugin.NetworkRoomKey(origin); }
            internal static object CapturePickupState(PickupObject p) { return EtgMultiplayerPlugin.CapturePickupState(p); }
            internal static byte EquipmentKind(PickupObject p) { return EtgMultiplayerPlugin.EquipmentKind(p); }
            internal void LogBoth(string s) { owner.LogBoth(s); }
            internal void FlushPendingParallelPunchoutLedgerForPitSweep(int floor, System.Func<int, int, bool> f) { owner.FlushPendingParallelPunchoutLedgerForPitSweep(floor, f); }
            internal bool CreditSharedKeyPickup(int id, KeyBulletPickup p) { return owner.CreditSharedKeyPickup(id, p); }
            internal bool TryAcquireSharedPickup(object s, PickupObject p, PlayerController c) { return owner.TryAcquireSharedPickup((PickupState)s, p, c); }
            internal int SweepFloorCoins(int floorGen, ref int skipped)
            {
                return owner.CurrencyClaims.SweepFloorCoins(new CurrencyClaimPort(owner), floorGen,
                    owner.pitSweepTransaction.scratchSweepCoins, ref skipped);
            }
            internal void NotifyHostPickupClaimedForRatTheft(object e, byte slot) { owner.NotifyHostPickupClaimedForRatTheft((NetPickup)e, slot); }
            internal void CommitHostPickup(object e, byte slot) { owner.CommitHostPickup((NetPickup)e, slot); }
            internal bool HasHostPickupCapacity(int count) { return owner.HasHostPickupCapacity(count); }
            internal object CreateOwnedSharedPickup(int id, object state, UnityEngine.Vector2 position, System.Guid recipient, object replacing = null)
            {
                return owner.CreateOwnedSharedPickup(id, (PickupState)state, position, recipient, (NetPickup)replacing);
            }
            internal void PublishPickupDefinition(object e) { owner.PublishPickupDefinition((NetPickup)e); }
            internal bool CommitDirectHostPickup(PickupObject p, byte slot, UnityEngine.Vector2 pos) { return owner.CommitDirectHostPickup(p, slot, pos); }
            internal bool IsHostOrClientLoading() { return owner.IsHostOrClientLoading(); }
            internal bool LocalVitalsReady() { return owner.LocalVitalsReady(); }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool hosting { get { return owner.hosting; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal bool clonePreparationPending { get { return owner.clonePreparationPending; } }
            internal DeferredRewardLedger parallelPunchoutRewardLedger { get { return owner.parallelPunchoutRewardLedger; } }
            internal System.Collections.Generic.Dictionary<PeerHandle, Peer> peers { get { return owner.peers; } }
            internal System.Guid participantId { get { return owner.participantId; } }
            internal CompatPickupWireMap pickupWireMap { get { return owner.pickupWireMap; } }
            internal bool droppingGunSoulIntoPile { get { return owner.droppingGunSoulIntoPile; } }
            internal int hostFloorCounter { get { return owner.hostFloorCounter; } }
            internal int floorSweepSilentDepth { get { return EtgMultiplayerPlugin.floorSweepSilentDepth; } set { EtgMultiplayerPlugin.floorSweepSilentDepth = value; } }
            internal uint lastPitSweepEpoch { get { return owner.pitSweepTransaction.lastPitSweepEpoch; } set { owner.pitSweepTransaction.lastPitSweepEpoch = value; } }
            internal int lastPitSweepFloor { get { return owner.pitSweepTransaction.lastPitSweepFloor; } set { owner.pitSweepTransaction.lastPitSweepFloor = value; } }
            internal bool pitSweepInProgress { get { return owner.pitSweepTransaction.pitSweepInProgress; } set { owner.pitSweepTransaction.pitSweepInProgress = value; } }
            internal DeferredRewardLedger pitSweepCarryoverLedger { get { return owner.pitSweepTransaction.pitSweepCarryoverLedger; } }
            internal System.Collections.Generic.HashSet<int> ratCollapseRelocatedRooms { get { return owner.pitSweepTransaction.ratCollapseRelocatedRooms; } }
            internal PendingFloorSweepReport pendingFloorSweepReport { get { return owner.pitSweepTransaction.pendingFloorSweepReport; } }
            internal int pitSweepCarryoverDeliveredThisFrame { get { return owner.pitSweepTransaction.pitSweepCarryoverDeliveredThisFrame; } set { owner.pitSweepTransaction.pitSweepCarryoverDeliveredThisFrame = value; } }
            internal GameManager pitSweepCarryoverGm { get { return owner.pitSweepTransaction.pitSweepCarryoverGm; } set { owner.pitSweepTransaction.pitSweepCarryoverGm = value; } }
            internal System.Func<DeferredRewardEntry, bool> cachedPitSweepCarryoverCallback { get { return owner.pitSweepTransaction.cachedPitSweepCarryoverCallback; } }
            internal System.Action<string> cachedPitSweepLogBoth { get { return owner.pitSweepTransaction.cachedPitSweepLogBoth; } }
        }

        private static readonly FieldInfo HellEntryCryo = AccessTools.Field(typeof(HellDragZoneController), "m_cryoBool");
        private static readonly FieldInfo SecretFloorCryo = AccessTools.Field(typeof(SecretFloorInteractableController), "m_cryoBool");
        [ThreadStatic] private static ClientSpecialPit clientSpecialPitScope;

        private sealed class ClientSpecialPit
        {
            public PlayerController player;
            public DungeonData data;
        }

        private void InstallHiddenFloorEntryHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerEntered"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientHellEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerEntered"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerFrame"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientHellEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerFrame"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleFlightCollider"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSecretFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleFlightCollider"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleTriggerRemain"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSecretFloorTriggerRemainPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleTriggerRemain"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSecretFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorInteractPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Fall"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientPitfallRouteTranspiler"));
            MethodInfo respawn = AccessTools.Method(typeof(PlayerController), "PitRespawn");
            harmony.Patch(respawn,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSpecialPitRespawnPostfix"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(respawn),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSpecialPitImmunityTranspiler"));
        }

        public static bool ClientHellEntryPrefix(HellDragZoneController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            FsmBool cryo = (FsmBool)HellEntryCryo.GetValue(__instance);
            return cryo != null && cryo.Value;
        }

        public static bool ClientSecretFloorEntryPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static bool ClientSecretFloorTriggerRemainPrefix(SecretFloorInteractableController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            FsmBool cryo = SecretFloorCryo != null && __instance != null ? (FsmBool)SecretFloorCryo.GetValue(__instance) : null;
            return cryo != null && cryo.Value;
        }

        public static bool GhostHiddenFloorEntryPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            PlayerController player = __0.GetComponent<PlayerController>();
            return player == null || !player.IsGhost;
        }

        public static bool GhostHiddenFloorInteractPrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            return !__0.IsGhost;
        }

        public static IEnumerable<CodeInstruction> ClientPitfallRouteTranspiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator)
        {
            FieldInfo destination = AccessTools.Field(typeof(PlayerController), "LevelToLoadOnPitfall");
            FieldInfo cached = AccessTools.Field(typeof(PlayerController), "m_cachedLevelToLoadOnPitfall");
            MethodInfo filter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "FilterClientPitfallDestination");
            MethodInfo fallDown = AccessTools.Method(typeof(PlayerController), "FallDownCR");
            LocalBuilder special = generator.DeclareLocal(typeof(bool));
            List<CodeInstruction> body = new List<CodeInstruction>(instructions);
            for (int index = 0; index < body.Count; index++)
            {
                CodeInstruction instruction = body[index];
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, destination))
                {
                    if (index + 1 < body.Count && body[index + 1].opcode == OpCodes.Stfld
                        && Equals(body[index + 1].operand, cached))
                    {
                        yield return new CodeInstruction(OpCodes.Dup);
                        yield return new CodeInstruction(OpCodes.Call,
                            AccessTools.Method(typeof(EtgMultiplayerPlugin), "IsClientSpecialPitDestination"));
                        yield return new CodeInstruction(OpCodes.Stloc, special);
                    }
                    yield return new CodeInstruction(OpCodes.Call, filter);
                }
                if (instruction.Calls(fallDown))
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, special);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "BindClientSpecialPitFall"));
                }
            }
        }

        public static bool IsClientSpecialPitDestination(string destination)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted && plugin.IsClient
                && !string.IsNullOrEmpty(destination) && destination != "midgamesave";
        }

        public static IEnumerator BindClientSpecialPitFall(IEnumerator native, bool special, PlayerController player)
        {
            if (!special) return native;
            return new ScopedNativeIterator<ClientSpecialPit>(native,
                new ClientSpecialPit { player = player, data = GameManager.Instance.Dungeon.data },
                delegate { return clientSpecialPitScope; },
                delegate(ClientSpecialPit scope) { clientSpecialPitScope = scope; }, null);
        }

        public static void ClientSpecialPitRespawnPostfix(PlayerController __instance, ref IEnumerator __result)
        {
            ClientSpecialPit scope = clientSpecialPitScope;
            if (scope != null && scope.player == __instance)
                __result = new ScopedNativeIterator<ClientSpecialPit>(__result, scope,
                    delegate { return clientSpecialPitScope; },
                    delegate(ClientSpecialPit current) { clientSpecialPitScope = current; }, null);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient)
                __result = plugin.FollowClientPitRespawn(__instance, __result);
        }

        private IEnumerator FollowClientPitRespawn(PlayerController player, IEnumerator native)
        {
            floorsState.clientPitRespawn = player;
            try
            {
                while (native.MoveNext()) yield return native.Current;
            }
            finally
            {
                floorsState.clientPitRespawn = null;
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        public static IEnumerable<CodeInstruction> ClientSpecialPitImmunityTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo immunity = AccessTools.Field(typeof(PlayerController), "ImmuneToPits");
            MethodInfo value = AccessTools.PropertyGetter(typeof(OverridableBool), "Value");
            CodeInstruction owner = null;
            CodeInstruction previous = null;
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (previous != null && previous.opcode == OpCodes.Ldfld
                    && Equals(previous.operand, immunity) && instruction.Calls(value))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldfld, owner.operand);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReadClientSpecialPitImmunity"));
                }
                owner = previous;
                previous = instruction;
            }
        }

        public static bool ReadClientSpecialPitImmunity(bool immune, PlayerController player)
        {
            if (immune) return true;
            ClientSpecialPit scope = clientSpecialPitScope;
            if (scope != null && scope.player == player && scope.data == GameManager.Instance.Dungeon.data)
                return true;
            // #9: On R&G Dept (4.5 floor, OFFICEGEON), HelicopterDeathController.HandleFlightPitfall
            // only sets LevelToLoadOnPitfall="tt_forge" on the host. Grant pitfall immunity to players
            // jumping off the cleared boss roof so they never take pitfall damage.
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && player != null
                && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.OFFICEGEON
                && player.CurrentRoom != null && player.CurrentRoom.area != null
                && player.CurrentRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
            {
                if (!plugin.IsClient)
                {
                    if (!player.CurrentRoom.IsSealed && !player.CurrentRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
                        return true;
                }
                else
                {
                    NetworkRoom state;
                    int key = NetworkRoomKey(player.CurrentRoom.area.basePosition);
                    if (!plugin.networkRooms.TryGetValue(key, out state) || ((state.flags & 1) == 0 && state.enemies <= 0)
                        || plugin.IsClientOfficegeonBossDefeated(player.CurrentRoom))
                        return true;
                }
            }
            return false;
        }

        public static string FilterClientPitfallDestination(string destination)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted && plugin.IsClient && destination != "midgamesave"
                ? string.Empty : destination;
        }
    }
}
