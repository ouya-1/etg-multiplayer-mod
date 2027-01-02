using System;
using System.Runtime.InteropServices;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class NpcPersonalRewardSource : MonoBehaviour
    {
        public PlayerController player;
        public Guid owner;
        internal int keyOperation;
        public uint variantRequest;
        public byte variantOutcome;
        public bool variantApplying;
    }

    public sealed class NpcPersonalMimicRewards : MonoBehaviour
    {
        public Guid owner;
        public int first, count;
    }

    public partial class EtgMultiplayerPlugin
    {
        internal struct CurrencyAnnouncePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal CurrencyAnnouncePort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal EtgMultiplayerCurrencyState currencyState { get { return owner.currencyState; } }
            internal bool hosting { get { return owner.hosting; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal int hostFloorCounter { get { return owner.hostFloorCounter; } }
            internal int myFloor { get { return owner.myFloor; } }
            internal PeerHandle manualPeer { get { return owner.manualPeer; } }
            internal float Now { get { return Time.unscaledTime; } }
            internal float PersonalLifespan { get { return BankBagItem.cachedCoinLifespan; } }
            internal bool HasParticipant(Guid id)
            {
                foreach (Peer p in owner.peers.Values)
                    if (p != null && p.participantId.Equals(id)) return true;
                return false;
            }
            internal bool AcceptCoinPacket(ref byte[] packet, Peer p = null) { return owner.AcceptCoinPacket(ref packet, p); }
            internal CurrencyPickup CoinPickupFromWire(ushort id) { return owner.CoinPickupFromWire(id); }
            internal void CreateCoinReplica(WorldCoin coin, CurrencyPickup template) { owner.CreateCoinReplica(coin, template); }
            internal void ResetCoinPickupLatch(CurrencyPickup p) { owner.ResetCoinPickupLatch(p); }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal void SendWorldPacket(byte[] p, PeerHandle target) { owner.SendWorldPacket(p, target); }
            internal void BroadcastWorldPacket(byte[] p) { owner.BroadcastWorldPacket(p); }
            internal byte[] BuildCoinSpawn(WorldCoin coin) { return owner.BuildCoinSpawn(coin); }
            internal byte[] BuildCoinAdopt(uint token, uint id, uint rev) { return owner.BuildCoinAdopt(token, id, rev); }
            internal byte[] StampCoinPacket(byte[] p) { return owner.StampCoinPacket(p); }
            internal void TryAdvanceHostCoinCut() { owner.TryAdvanceHostCoinCut(); }
            internal void RequestIncomeBaseline(string reason) { owner.RequestIncomeBaseline(reason); }
            internal const int MaxPeers = EtgMultiplayerPlugin.MaxPeers;
            internal const int MaxActiveAnnounceWindow = EtgMultiplayerPlugin.MaxActiveAnnounceWindow;
            internal const int CoinAnnouncePacketSize = EtgMultiplayerPlugin.CoinAnnouncePacketSize;
            internal const int CoinAdoptPacketSize = EtgMultiplayerPlugin.CoinAdoptPacketSize;
            internal const int CoinAnnounceRetryBudgetPerFrame = EtgMultiplayerPlugin.CoinAnnounceRetryBudgetPerFrame;
            internal const int CoinAnnounceTotalBudgetPerFrame = EtgMultiplayerPlugin.CoinAnnounceTotalBudgetPerFrame;
            internal const int CoinAnnounceNewBudgetPerFrame = EtgMultiplayerPlugin.CoinAnnounceNewBudgetPerFrame;
            internal const int CoinClaimAttemptBudget = EtgMultiplayerPlugin.CoinClaimAttemptBudget;
            internal const int HostRecentTeamMintCapacity = EtgMultiplayerPlugin.HostRecentTeamMintCapacity;
            internal const float CoinAnnounceRetrySeconds = EtgMultiplayerPlugin.CoinAnnounceRetrySeconds;
            internal const float CoinAnnounceWakeThrottleSeconds = EtgMultiplayerPlugin.CoinAnnounceWakeThrottleSeconds;
            internal const float RejectedCoinPruneSeconds = EtgMultiplayerPlugin.RejectedCoinPruneSeconds;
            internal const float CoinAnnounceInactiveGraceSeconds = EtgMultiplayerPlugin.CoinAnnounceInactiveGraceSeconds;
            internal const float CoinClaimSlowRetrySeconds = EtgMultiplayerPlugin.CoinClaimSlowRetrySeconds;
            internal const float HostTeamFoldWindowSeconds = EtgMultiplayerPlugin.HostTeamFoldWindowSeconds;
            internal const float HostTeamFoldDistSq = EtgMultiplayerPlugin.HostTeamFoldDistSq;
            internal const byte CoinPhaseGrounded = EtgMultiplayerPlugin.CoinPhaseGrounded;
            internal const byte MsgCoinAnnounce = EtgMultiplayerPlugin.MsgCoinAnnounce;
            internal const byte ProtocolRevision = EtgMultiplayerPlugin.ProtocolRevision;
            internal const uint Magic = EtgMultiplayerPlugin.Magic;
            internal static void PutU32(byte[] packet, int at, uint value) { new StatsBytes { U32 = value }.Put32(packet, at); }
            internal static void PutU64(byte[] packet, int at, ulong value) { new StatsBytes { U64 = value }.Put64(packet, at); }
            internal static void PutU16(byte[] packet, int at, ushort value) { new StatsBytes { U16 = value }.Put16(packet, at); }
            internal static void PutSingle(byte[] packet, int at, float value) { new StatsBytes { Single = value }.Put32(packet, at); }
        }

        private void RetireCoinAnnounceWindow(Guid participantId, Guid incarnationId)
        {
            CurrencyAnnounceCoordinator.RetireCoinAnnounceWindow(new CurrencyAnnouncePort(this), participantId, incarnationId);
        }

        private void PruneInactiveAnnounceWindows()
        {
            CurrencyAnnounceCoordinator.PruneInactiveAnnounceWindows(new CurrencyAnnouncePort(this));
        }

        private void CheckAnnounceWindowPressure(AnnounceWindow window, int slot)
        {
            CurrencyAnnounceCoordinator.CheckAnnounceWindowPressure(new CurrencyAnnouncePort(this), window, slot);
        }

        private void HandleCoinAnnounce(byte[] packet, Peer connection)
        {
            CurrencyAnnounceCoordinator.HandleCoinAnnounce(new CurrencyAnnouncePort(this), packet, connection);
        }

        private void HandleCoinAdopt(byte[] packet)
        {
            CurrencyAnnounceCoordinator.HandleCoinAdopt(new CurrencyAnnouncePort(this), packet);
        }

        private bool TryCompleteAdoptedCoin(uint token, AnnouncedCoin announced)
        {
            return CurrencyAnnounceCoordinator.TryCompleteAdoptedCoin(new CurrencyAnnouncePort(this), token, announced);
        }

        private void TryCompleteAdoptedCoinsForId(uint coinId)
        {
            CurrencyAnnounceCoordinator.TryCompleteAdoptedCoinsForId(new CurrencyAnnouncePort(this), coinId);
        }

        private void TryCompleteAllAdoptedCoins()
        {
            CurrencyAnnounceCoordinator.TryCompleteAllAdoptedCoins(new CurrencyAnnouncePort(this));
        }

        private void RecomputeMinUnadoptedCoinToken()
        {
            CurrencyAnnounceCoordinator.RecomputeMinUnadoptedCoinToken(new CurrencyAnnouncePort(this));
        }

        private void TryWakeHeadOfLineAnnounce(uint adoptedToken, float now)
        {
            CurrencyAnnounceCoordinator.TryWakeHeadOfLineAnnounce(new CurrencyAnnouncePort(this), adoptedToken, now);
        }

        private void PruneRejectedCoinObjects(float now)
        {
            CurrencyAnnounceCoordinator.PruneRejectedCoinObjects(new CurrencyAnnouncePort(this), now);
        }

        private void TickClientAnnounces(float now)
        {
            CurrencyAnnounceCoordinator.TickClientAnnounces(new CurrencyAnnouncePort(this), now);
        }

        private byte[] BuildCoinAnnounce(AnnouncedCoin announced, CurrencyPickup coin)
        {
            return CurrencyAnnounceCoordinator.BuildCoinAnnounce(new CurrencyAnnouncePort(this), announced, coin);
        }

        private void RecordHostRecentTeamMint(WorldCoin world)
        {
            CurrencyAnnounceCoordinator.RecordHostRecentTeamMint(new CurrencyAnnouncePort(this), world);
        }

        private bool TryFoldClientTeamAnnounce(int slot, int floor, ushort pickupObjectId, int amount, Vector2 position,
            out uint coinId, out uint revision)
        {
            return CurrencyAnnounceCoordinator.TryFoldClientTeamAnnounce(new CurrencyAnnouncePort(this), slot, floor, pickupObjectId, amount, position, out coinId, out revision);
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NpcPersonalRewardBits
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] private byte B0;
            [FieldOffset(1)] private byte B1;
            [FieldOffset(2)] private byte B2;
            [FieldOffset(3)] private byte B3;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] public ushort Short;

            public static void Write(byte[] data, int at, ushort value)
            {
                Check(data, at, 2);
                NpcPersonalRewardBits bits = new NpcPersonalRewardBits { Short = value };
                data[at] = bits.B0;
                data[at + 1] = bits.B1;
            }

            public static void Write(byte[] data, int at, float value)
            {
                Write(data, at, new NpcPersonalRewardBits { Single = value }.Word);
            }

            public static void Write(byte[] data, int at, int value)
            {
                Write(data, at, unchecked((uint)value));
            }

            public static void Write(byte[] data, int at, uint value)
            {
                Check(data, at, 4);
                NpcPersonalRewardBits bits = new NpcPersonalRewardBits { Word = value };
                data[at] = bits.B0;
                data[at + 1] = bits.B1;
                data[at + 2] = bits.B2;
                data[at + 3] = bits.B3;
            }

            private static void Check(byte[] data, int at, int size)
            {
                if (data == null) throw new ArgumentNullException("data");
                if (at < 0) throw new ArgumentOutOfRangeException("at");
                if (at > data.Length - size) throw new ArgumentException("Destination too short.");
            }
        }

        [ThreadStatic] private static PlayerController npcPersonalSpawnPlayer;
        [ThreadStatic] private static Guid npcPersonalSpawnOwner;
        private static FieldInfo npcMuncherDoRewardPlayerField;

        public struct NpcMuncherPersonalScope
        {
            public PlayerController Player;
            public Guid Owner;
        }
        private const string NpcPersonalChestTag = "|npc-personal";
        private static readonly MethodInfo NpcPersonalChestLaunch = AccessTools.Method(typeof(ChestTeleporterItem), "LaunchChestSpawns");
        private static readonly FieldInfo NpcPersonalCarrySpawning = AccessTools.Field(typeof(ChestTeleporterItem), "m_isSpawning");

        private sealed class NpcPersonalChestData : CachedChestData
        {
            public NpcPersonalChestData(Chest chest) : base(chest) { }
            public NpcPersonalChestData(string data) : base(data) { }
        }

        partial void InstallNpcPersonalRewardHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(SynergraceGiveSelectedPickup), "OnEnter"),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalRewardSiteTranspiler"));
            foreach (Type nested in typeof(ArtfulDodgerRoomController).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                if (nested.Name.StartsWith("<HandleReward>", StringComparison.Ordinal))
                    harmony.Patch(AccessTools.Method(nested, "MoveNext"),
                        transpiler: new HarmonyMethod(hooks, "NpcPersonalRewardSiteTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(SpawnPickup), "OnEnter"),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalRewardSiteTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "SpewContentsOntoGround", new Type[] { typeof(List<Transform>) }),
                ilmanipulator: new HarmonyMethod(hooks, "NpcPersonalChestSpewILManipulator"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ThievingRatGrabby), "HandleGrabby")),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalRewardSiteTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Chest), "SpawnBehavior_CR")),
                transpiler: new HarmonyMethod(hooks, "CoopChestModeTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "RoomEntered"),
                transpiler: new HarmonyMethod(hooks, "CoopChestModeTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "OnDamaged"),
                transpiler: new HarmonyMethod(hooks, "CoopChestModeTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Chest), "MimicIdleAnimCR")),
                transpiler: new HarmonyMethod(hooks, "CoopChestModeTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "Spawn", new Type[] {
                typeof(Chest), typeof(Vector3), typeof(RoomHandler), typeof(bool) }),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalCloneTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(LootEngine), "SpewLoot", new Type[] {
                typeof(List<GameObject>), typeof(Vector3) }),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalCloneTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(LootEngine), "SpewLoot", new Type[] {
                typeof(GameObject), typeof(Vector3) }),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalCloneTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(LootEngine), "SpawnInternal"),
                prefix: new HarmonyMethod(hooks, "NpcPersonalSpawnInternalPrefix"));
            harmony.Patch(AccessTools.Method(typeof(CachedChestData), "Serialize"),
                postfix: new HarmonyMethod(hooks, "NpcPersonalChestSerializedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(ChestTeleporterItem), "MidGameDeserialize"),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalChestDeserializeTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerItem), "CopyStateFrom"),
                postfix: new HarmonyMethod(hooks, "NpcPersonalChestCopyPostfix"));
            harmony.Patch(AccessTools.Method(typeof(MidGameSaveData), "InitializePlayerData"),
                postfix: new HarmonyMethod(hooks, "NpcPersonalInventoryRestoredPostfix"));
            harmony.Patch(AccessTools.Method(hooks, "PublishClientRecoveryCompletion"),
                postfix: new HarmonyMethod(hooks, "NpcPersonalRecoveryCompletedPostfix"));
            harmony.Patch(AccessTools.Method(hooks, "TickHostContinuation"),
                prefix: new HarmonyMethod(hooks, "NpcPersonalHostContinuationPrefix"),
                postfix: new HarmonyMethod(hooks, "NpcPersonalHostContinuationPostfix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "DoMimicTransformation"),
                prefix: new HarmonyMethod(hooks, "NpcPersonalMimicPrefix"),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalMimicTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "HandleLootPinata"),
                transpiler: new HarmonyMethod(hooks, "NpcPersonalMimicLootTranspiler"));
            InstallNpcMuncherPersonalRewardHook(harmony, hooks);
        }

        private static void InstallNpcMuncherPersonalRewardHook(Harmony harmony, Type hooks)
        {
            Type iterator = null;
            foreach (Type nested in typeof(GunberMuncherController).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                if (nested.Name.StartsWith("<DoReward>", StringComparison.Ordinal))
                {
                    iterator = nested;
                    break;
                }
            if (iterator == null)
            {
                if (Instance != null) Instance.Logger.LogWarning("NPC-PERSONAL: GunberMuncherController.<DoReward> iterator not found");
                return;
            }
            npcMuncherDoRewardPlayerField = null;
            foreach (FieldInfo field in iterator.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (field.FieldType == typeof(PlayerController))
                {
                    npcMuncherDoRewardPlayerField = field;
                    break;
                }
            MethodInfo moveNext = AccessTools.Method(iterator, "MoveNext", Type.EmptyTypes);
            if (moveNext == null || npcMuncherDoRewardPlayerField == null)
            {
                if (Instance != null) Instance.Logger.LogWarning("NPC-PERSONAL: GunberMuncherController.<DoReward> MoveNext or player field not found");
                return;
            }
            harmony.Patch(moveNext,
                prefix: new HarmonyMethod(hooks, "NpcMuncherPersonalRewardPrefix"),
                finalizer: new HarmonyMethod(hooks, "NpcMuncherPersonalRewardFinalizer"));
        }

        public static void NpcMuncherPersonalRewardPrefix(object __instance, out NpcMuncherPersonalScope __state)
        {
            __state.Player = npcPersonalSpawnPlayer;
            __state.Owner = npcPersonalSpawnOwner;
            PlayerController player = (__instance != null && npcMuncherDoRewardPlayerField != null)
                ? (npcMuncherDoRewardPlayerField.GetValue(__instance) as PlayerController)
                : null;
            npcPersonalSpawnPlayer = NpcPersonalServicePlayer(player);
            npcPersonalSpawnOwner = Guid.Empty;
        }

        public static Exception NpcMuncherPersonalRewardFinalizer(Exception __exception, NpcMuncherPersonalScope __state)
        {
            npcPersonalSpawnPlayer = __state.Player;
            npcPersonalSpawnOwner = __state.Owner;
            return __exception;
        }

        public static void NpcPersonalChestSpewILManipulator(MonoMod.Cil.ILContext il)
        {
            MethodInfo spew = null;
            foreach (MethodInfo method in typeof(LootEngine).GetMethods(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (method.Name != "SpewLoot" || method.IsGenericMethod || method.ReturnType != typeof(List<DebrisObject>))
                    continue;
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != 2 || parameters[0].ParameterType != typeof(List<GameObject>)
                    || parameters[1].ParameterType != typeof(Vector3)) continue;
                spew = method;
                break;
            }
            Mono.Cecil.Cil.Instruction site = null;
            int matches = 0;
            foreach (Mono.Cecil.Cil.Instruction instruction in il.Instrs)
                if (spew != null && MonoMod.Cil.ILPatternMatchingExt.MatchCall(instruction, spew))
                {
                    site = instruction;
                    matches++;
                }
            bool boundary = false;
            if (matches == 1)
            {
                foreach (MonoMod.Cil.ILLabel label in il.GetIncomingLabels(site)) { boundary = true; break; }
                foreach (Mono.Cecil.Cil.ExceptionHandler handler in il.Body.ExceptionHandlers)
                    if (site == handler.TryStart || site == handler.TryEnd || site == handler.HandlerStart
                        || site == handler.HandlerEnd || site == handler.FilterStart) boundary = true;
            }
            if (matches != 1 || boundary)
            {
                string message = "NPC: Chest.SpewContentsOntoGround SpewLoot anchor mismatch: count=" + matches + " boundary=" + boundary;
                if (Instance != null) Instance.LogBoth(message);
                else UnityEngine.Debug.LogWarning(message);
                return;
            }
            Mono.Cecil.MethodReference wrapper = il.Import(typeof(EtgMultiplayerPlugin).GetMethod("NpcPersonalChestSpewLoot",
                new Type[] { typeof(List<GameObject>), typeof(Vector3), typeof(Chest) }));
            il.IL.InsertBefore(site, il.IL.Create(Mono.Cecil.Cil.OpCodes.Ldarg_0));
            site.Operand = wrapper;
        }

        public static IEnumerable<CodeInstruction> NpcPersonalRewardSiteTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                MethodInfo called = instruction.operand as MethodInfo;
                string replacement = null;
                FieldInfo iteratorOwner = null;
                if (called != null && called.DeclaringType == typeof(Chest) && called.Name == "Spawn")
                {
                    if (__originalMethod.DeclaringType == typeof(SynergraceGiveSelectedPickup))
                        replacement = "NpcSynergraceSpawnChest";
                    else
                    {
                        replacement = "NpcDodgerSpawnChest";
                        foreach (FieldInfo field in __originalMethod.DeclaringType.GetFields(
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                            if (field.FieldType == typeof(ArtfulDodgerRoomController)) iteratorOwner = field;
                    }
                }
                else if (called != null && called.DeclaringType == typeof(LootEngine))
                {
                    if (__originalMethod.DeclaringType == typeof(SpawnPickup) && called.Name == "SpawnItem")
                        replacement = "NpcBlacksmithSpawnItem";
                    else if (__originalMethod.DeclaringType == typeof(SpawnPickup) && called.Name == "TryGivePrefabToPlayer")
                        replacement = "NpcPersonalGivePrefab";
                    else if (__originalMethod.DeclaringType.DeclaringType == typeof(ThievingRatGrabby)
                        && called.Name == "SpawnItem")
                    {
                        replacement = "NpcPersonalRatSpawnItem";
                        foreach (FieldInfo field in __originalMethod.DeclaringType.GetFields(
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                            if (field.FieldType == typeof(ThievingRatGrabby)) iteratorOwner = field;
                    }
                }
                if (replacement != null)
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return load;
                    if (iteratorOwner != null) yield return new CodeInstruction(OpCodes.Ldfld, iteratorOwner);
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return instruction;
            }
        }

        public static IEnumerable<CodeInstruction> NpcPersonalCloneTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                MethodInfo called = instruction.operand as MethodInfo;
                if (called != null && called.DeclaringType == typeof(UnityEngine.Object)
                    && called.Name == "Instantiate" && called.ReturnType == typeof(GameObject))
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcPersonalRewardSpawned"));
            }
        }

        public static GameObject NpcPersonalRewardSpawned(GameObject spawned)
        {
            if ((npcPersonalSpawnPlayer != null || npcPersonalSpawnOwner != Guid.Empty) && spawned != null
                && spawned.GetComponent<CurrencyPickup>() == null)
            {
                NpcPersonalRewardSource source = spawned.GetComponent<NpcPersonalRewardSource>();
                if (source == null) source = spawned.AddComponent<NpcPersonalRewardSource>();
                source.player = npcPersonalSpawnPlayer;
                source.owner = npcPersonalSpawnOwner;
            }
            return spawned;
        }

        public static void NpcPersonalSpawnInternalPrefix(GameObject __0)
        {
            NpcPersonalRewardSpawned(__0);
        }

        private static PlayerController NpcPersonalServicePlayer(PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted && GameManager.HasInstance
                && player == GameManager.Instance.PrimaryPlayer ? player : null;
        }

        public static Chest NpcSynergraceSpawnChest(Chest prefab, IntVector2 position,
            SynergraceGiveSelectedPickup action)
        {
            PlayerController previous = npcPersonalSpawnPlayer;
            npcPersonalSpawnPlayer = NpcPersonalServicePlayer(action.Owner.GetComponent<TalkDoerLite>().TalkingPlayer);
            try { return Chest.Spawn(prefab, position); }
            finally { npcPersonalSpawnPlayer = previous; }
        }

        public static Chest NpcDodgerSpawnChest(Chest prefab, IntVector2 position, RoomHandler room,
            bool forceNoMimic, ArtfulDodgerRoomController controller)
        {
            PlayerController previous = npcPersonalSpawnPlayer;
            npcPersonalSpawnPlayer = NpcPersonalServicePlayer(controller.gamePlayingPlayer);
            try
            {
                Chest chest = Chest.Spawn(prefab, position, room, forceNoMimic);
                TrackNpcWinchesterChest(chest, prefab, room);
                return chest;
            }
            finally { npcPersonalSpawnPlayer = previous; }
        }

        public static DebrisObject NpcBlacksmithSpawnItem(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost, SpawnPickup action)
        {
            PlayerController previous = npcPersonalSpawnPlayer;
            npcPersonalSpawnPlayer = null;
            string owner = action.Owner.name;
            if ((owner == "NPC_Blacksmith" || owner == "NPC_Blacksmith(Clone)")
                && action.mode == SpawnPickup.Mode.SpecifyPickup
                && action.pickupId.Value == 303 && action.spawnLocation == SpawnPickup.SpawnLocation.OffsetFromTalkDoer)
            {
                PlayerController player = action.Owner.GetComponent<TalkDoerLite>().TalkingPlayer;
                npcPersonalSpawnPlayer = NpcPersonalServicePlayer(player != null ? player : GameManager.Instance.PrimaryPlayer);
            }
            try { return LootEngine.SpawnItem(item, position, direction, force,
                invalidUntilGrounded, doDefaultItemPoof, disableHeightBoost); }
            finally { npcPersonalSpawnPlayer = previous; }
        }

        public static List<DebrisObject> NpcPersonalChestSpewLoot(List<GameObject> items, Vector3 position, Chest chest)
        {
            PlayerController previous = npcPersonalSpawnPlayer;
            NpcPersonalRewardSource source = NpcPersonalSource(chest);
            npcPersonalSpawnPlayer = source != null ? source.player : null;
            try
            {
                List<DebrisObject> spawned = LootEngine.SpewLoot(items, position);
                if (source == null && Instance != null && Instance.sessionStarted && !Instance.IsClient)
                    Instance.TrackPersonalChestDrop(chest, spawned);
                TrackNpcWinchesterChestLoot(chest, items.Count, spawned);
                return spawned;
            }
            finally { npcPersonalSpawnPlayer = previous; }
        }

        public static DebrisObject NpcPersonalRatSpawnItem(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost, ThievingRatGrabby action)
        {
            NpcPersonalRewardSource source = NpcPersonalSource(action.TargetObject);
            PlayerController previousPlayer = npcPersonalSpawnPlayer;
            Guid previousOwner = npcPersonalSpawnOwner;
            npcPersonalSpawnPlayer = source == null ? null : source.player;
            npcPersonalSpawnOwner = source == null ? Guid.Empty : source.owner;
            try
            {
                DebrisObject spawned = LootEngine.SpawnItem(item, position, direction, force,
                    invalidUntilGrounded, doDefaultItemPoof, disableHeightBoost);
                if (Instance != null && Instance.sessionStarted)
                {
                    foreach (NpcWinchesterGame game in Instance.npcWinchesterGames)
                    {
                        if (game.rewardChest == null) continue;
                        foreach (NpcWinchesterChestItem tracked in game.rewardChest.ground)
                            if (tracked.pickup == action.TargetObject)
                                tracked.pickup = spawned.GetComponentInChildren<PickupObject>();
                    }
                    Instance.OnHostRatRingReplacementSpawned(action, spawned);
                }
                return spawned;
            }
            finally { npcPersonalSpawnPlayer = previousPlayer; npcPersonalSpawnOwner = previousOwner; }
        }

        public static bool NpcPersonalGivePrefab(GameObject item, PlayerController player, bool attemptForce, SpawnPickup action)
        {
            string owner = action.Owner.name;
            bool doctor = (owner == "NPC_Doctor_Greet" || owner == "NPC_Doctor_Greet(Clone)")
                && action.State.Name == "Empty Bottle" && action.mode == SpawnPickup.Mode.SpecifyPickup
                && action.pickupId.Value == 558;
            bool lost = (owner == "NPC_LostAdventurer" || owner == "NPC_LostAdventurer(Clone)")
                && action.State.Name == "Gift" && action.mode == SpawnPickup.Mode.DaveStyleFloorReward;
            bool manservantes = (owner == "NPC_Manservantes" || owner == "NPC_Manservantes(Clone)")
                && action.State.Name == "Gift and End" && action.mode == SpawnPickup.Mode.DaveStyleFloorReward;
            bool manuel = (owner == "NPC_Monster_Manuel" || owner == "NPC_Monster_Manuel(Clone)")
                && action.Fsm.Name == "Tutorial Knight Intro FSM" && action.State.Name == "Set Mode"
                && action.mode == SpawnPickup.Mode.DaveStyleFloorReward;
            PlayerController previous = npcPersonalSpawnPlayer;
            npcPersonalSpawnPlayer = action.spawnLocation == SpawnPickup.SpawnLocation.GiveToPlayer
                && (action.Fsm.Name == "Dungeon FSM" && (doctor || lost || manservantes) || manuel)
                ? NpcPersonalServicePlayer(player) : null;
            try { return LootEngine.TryGivePrefabToPlayer(item, player, attemptForce); }
            finally { npcPersonalSpawnPlayer = previous; }
        }

        private bool RegisterNpcPersonalMimicDrop(PickupObject pickup)
        {
            NpcPersonalRewardSource source = NpcPersonalSource(pickup);
            if (source == null) return false;
            if (!IsClient && source.owner != Guid.Empty)
                RegisterOwnedHostPickup(pickup.PickupObjectId, pickup, source.owner);
            return true;
        }

        private static NpcPersonalRewardSource NpcPersonalSource(Component component)
        {
            if (component == null) return null;
            NpcPersonalRewardSource source = component.GetComponent<NpcPersonalRewardSource>();
            if (source == null) return null;
            PickupObject pickup = component.GetComponent<PickupObject>();
            Gun gun = pickup as Gun;
            PassiveItem passive = pickup as PassiveItem;
            PlayerItem active = pickup as PlayerItem;
            if ((gun != null && gun.HasBeenPickedUp)
                || (passive != null && (bool)PassivePickedThisRun.GetValue(passive))
                || (active != null && (bool)ActivePickedThisRun.GetValue(active))) return null;
            return source;
        }

        private static bool IsNpcPersonalReward(Component component)
        {
            return NpcPersonalSource(component) != null;
        }

        private static bool HasNpcPersonalKeySource(RoomHandler room, string equipment)
        {
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs)
            {
                if (npc == null || npc.ParentRoom != room) continue;
                string name = npc.name.Replace("(Clone)", "");
                if (name == "NPC_Synergrace" || name == "NPC_GunslingKing" || name == "NPC_Manservantes"
                    || name == "NPC_LostAdventurer" || name == "NPC_Monster_Manuel") return true;
            }
            // ChestTeleporterItem relaunches cached personal chests at the entrance or boss foyer.
            if (string.IsNullOrEmpty(equipment) || Array.IndexOf(equipment.Split(','), "573") < 0) return false;
            if (room == GameManager.Instance.Dungeon.data.Entrance) return true;
            foreach (RoomHandler adjacent in room.connectedRooms)
                if (adjacent.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                    && adjacent.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS
                    && room.distanceFromEntrance <= adjacent.distanceFromEntrance) return true;
            return false;
        }

        // A client-local reward has no host ground netId. Keep the original drop
        // operation with the unclaimed item across a lost reply and a journal restore.
        private static PickupState CaptureNpcPersonalGroundState(PickupObject pickup)
        {
            PickupState state = CapturePickupState(pickup);
            if (state != null && IsOrdinarySharedKey(pickup))
            {
                NpcPersonalRewardSource source = NpcPersonalSource(pickup);
                if (source != null && source.keyOperation > 0) state.extra.Add(source.keyOperation);
            }
            return state;
        }

        private static void RestoreNpcPersonalGroundKey(PickupObject pickup, PickupState state)
        {
            if (IsOrdinarySharedKey(pickup) && state.extra.Count == 1 && state.extra[0] is int)
                NpcPersonalSource(pickup).keyOperation = (int)state.extra[0];
        }

        private const byte NpcPersonalVariantKind = 16;
        private const int NpcPersonalVariantHeader = 54;
        private static readonly MethodInfo NpcPersonalNativeOpen = AccessTools.Method(typeof(Chest), "Open");
        private static readonly MethodInfo NpcPersonalNativeMimic = AccessTools.Method(typeof(Chest), "DoMimicTransformation");
        private static readonly FieldInfo NpcPersonalNativeRoom = AccessTools.Field(typeof(Chest), "m_room");
        private static readonly FieldInfo NpcPersonalNativeGlitch = AccessTools.Field(typeof(Chest), "m_isGlitchChest");
        private static readonly FieldInfo NpcPersonalUnopenable = AccessTools.Field(typeof(Chest), "m_temporarilyUnopenable");

        internal sealed class NpcPersonalVariant
        {
            public uint request;
            public int source;
            public bool glitch;
            public byte template;
            public Vector2 position;
            public IntVector2 offset;
            public string mimic;
            public readonly List<PickupObject> contents = new List<PickupObject>();
        }

        private static bool IsNpcPersonalVariantPacket(byte[] packet)
        {
            return NpcPersonalVariantWire.Recognizes(new PacketSlice(packet));
        }

        private static bool ValidNpcPersonalVariantPacket(byte[] packet)
        {
            return NpcPersonalVariantWire.IsValid(new PacketSlice(packet));
        }

        private static Chest NpcPersonalChestTemplate(byte template)
        {
            RewardManager rewards = GameManager.Instance.RewardManager;
            switch (template)
            {
                case 1: return rewards.C_Chest;
                case 2: return rewards.B_Chest;
                case 3: return rewards.A_Chest;
                case 4: return rewards.S_Chest;
                case 5: return rewards.Synergy_Chest;
                default: return rewards.D_Chest;
            }
        }

        private bool RequestNpcPersonalVariant(Chest chest, List<PickupObject> contents, bool glitch)
        {
            NpcPersonalRewardSource source = NpcPersonalSource(chest);
            if (source.variantRequest != 0 || !TransportReady || !HasManualPeer
                || environmentState.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity) return false;
            int count = contents == null ? 0 : contents.Count;
            if (NpcPersonalVariantHeader + count * 2 > WireProtocol.MaxInnerPayload)
                throw new InvalidOperationException("Personal chest contents exceed the environment request payload.");
            byte template = 0;
            for (byte candidate = 1; candidate <= 5; candidate++)
                if (chest.name.StartsWith(NpcPersonalChestTemplate(candidate).name, StringComparison.Ordinal)) template = candidate;
            byte[] packet = new byte[NpcPersonalVariantHeader + count * 2];
            for (int index = 0; index < count; index++)
            {
                PickupObject item = contents[index];
                int wire = item == null || pickupWireMap == null ? -1 : pickupWireMap.ToWirePickupId(item.PickupObjectId);
                if (wire < 0) return false;
                NpcPersonalRewardBits.Write(packet, NpcPersonalVariantHeader + index * 2, (ushort)wire);
            }
            NpcPersonalRewardBits.Write(packet, 0, Magic);
            packet[4] = MsgEnvironmentState; packet[5] = mySlot; packet[7] = ProtocolRevision;
            int id = chest.GetInstanceID() & int.MaxValue;
            uint request = ResolveEnvironmentTransaction();
            NpcPersonalRewardBits.Write(packet, 8, id);
            NpcPersonalRewardBits.Write(packet, 12, request);
            NpcPersonalRewardBits.Write(packet, 16, chest.transform.position.x);
            NpcPersonalRewardBits.Write(packet, 20, chest.transform.position.y);
            packet[24] = EnvironmentDamaged; packet[25] = NpcPersonalVariantKind;
            packet[26] = (byte)(glitch ? 1 : 0); packet[27] = template;
            NpcPersonalRewardBits.Write(packet, 28, chest.mimicOffset.x);
            NpcPersonalRewardBits.Write(packet, 32, chest.mimicOffset.y);
            if (!glitch) new Guid(chest.MimicGuid).ToByteArray().CopyTo(packet, 36);
            NpcPersonalRewardBits.Write(packet, 52, (ushort)count);
            source.variantRequest = request;
            DispatchEnvironmentRequest(packet, id, request);
            NpcPersonalUnopenable.SetValue(chest, true);
            chest.majorBreakable.TemporarilyInvulnerable = true;
            chest.ForceKillFuse();
            return true;
        }

        private void CompleteNpcPersonalVariant(uint request, byte outcome)
        {
            foreach (Chest chest in StaticReferenceManager.AllChests.ToArray())
            {
                NpcPersonalRewardSource source = NpcPersonalSource(chest);
                if (source == null || source.variantRequest != request) continue;
                source.variantOutcome = outcome;
                if (outcome != EnvironmentAckApplied && outcome != EnvironmentAckTerminal)
                {
                    LogBoth("Personal chest handoff outcome is unconfirmed; source retained without a new attempt, request=" + request);
                    return;
                }
                RetireNpcPersonalVariantChest(chest);
                return;
            }
        }

        private static void RetireNpcPersonalVariantChest(Chest chest)
        {
            IntVector2 lower = chest.specRigidbody.UnitBottomLeft.ToIntVector2(VectorConversions.Floor);
            IntVector2 upper = chest.specRigidbody.UnitTopRight.ToIntVector2(VectorConversions.Floor);
            for (int horizontal = lower.x; horizontal <= upper.x; horizontal++)
                for (int vertical = lower.y; vertical <= upper.y; vertical++)
                    GameManager.Instance.Dungeon.data[new IntVector2(horizontal, vertical)].isOccupied = false;
            chest.pickedUp = true;
            chest.GetAbsoluteParentRoom().DeregisterInteractable(chest);
            chest.DeregisterChestOnMinimap();
            UnityEngine.Object.Destroy(chest.gameObject);
        }

        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        {
            NpcPersonalVariant variant = ReadNpcPersonalVariant(packet);
            if (variant == null || packet[5] != connection.assignedSlot) return;
            EnvironmentTransactionLedger ledger = connection.environmentLedger;
            if (!ledger.IsNew(variant.request) && (ledger.Contains(variant.request)
                || unchecked(ledger.Highest - variant.request) >= EnvironmentTransactionLedger.RecentCapacity))
            {
                byte known = ledger.StatusOf(variant.request);
                SendEnvironmentAck(connection.handle, known == EnvironmentTransactionLedger.Unknown ? EnvironmentAckUnknown : known,
                    variant.request, variant.source, 0f);
                return;
            }
            if (environmentState.pendingHostEnvironmentCount >= PendingHostRequestCapacity
                || connection.environmentInFlight >= PendingHostRequestPerConnection)
            {
                SendEnvironmentAck(connection.handle, EnvironmentAckBusy, variant.request, variant.source, 0f);
                return;
            }
            ledger.Admit(variant.request, EnvironmentAckBusy);
            connection.environmentInFlight++;
            HostEnvironmentQueueFor(connection).requests.Enqueue(new PendingEnvironmentRequest {
                personalVariant = variant, packet = (byte[])packet.Clone(), slot = connection.assignedSlot, txn = variant.request,
                floor = hostFloorCounter, epoch = sessionEpoch, connectionGeneration = connection.connectionGeneration,
                receivedAt = Time.unscaledTime, source = connection.handle });
            environmentState.replayQueue.HostRequestQueued();
        }

        private NpcPersonalVariant ReadNpcPersonalVariant(byte[] packet)
        {
            NpcPersonalVariant variant = new NpcPersonalVariant {
                source = BitConverter.ToInt32(packet, 8), request = BitConverter.ToUInt32(packet, 12),
                glitch = packet[26] == 1, template = packet[27],
                position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20)),
                offset = new IntVector2(BitConverter.ToInt32(packet, 28), BitConverter.ToInt32(packet, 32)) };
            byte[] guid = new byte[16]; Array.Copy(packet, 36, guid, 0, guid.Length);
            variant.mimic = new Guid(guid).ToString("N");
            if (!variant.glitch && variant.mimic != NpcPersonalChestTemplate(variant.template).MimicGuid) return null;
            for (int at = NpcPersonalVariantHeader; at < packet.Length; at += 2)
            {
                int local = pickupWireMap == null ? -1 : pickupWireMap.FromWirePickupId(BitConverter.ToUInt16(packet, at));
                PickupObject item = local < 0 ? null : PickupObjectDatabase.GetById(local);
                if (item == null) return null;
                variant.contents.Add(item);
            }
            return variant;
        }

        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid owner)
        {
            if (owner == Guid.Empty) return EnvironmentAckUnknown;
            RoomHandler room = variant.position.GetAbsoluteRoom();
            if (room == null) return EnvironmentAckUnknown;
            Chest chest = UnityEngine.Object.Instantiate(NpcPersonalChestTemplate(variant.template).gameObject,
                variant.position, Quaternion.identity).GetComponent<Chest>();
            NpcPersonalRewardSource source = chest.gameObject.AddComponent<NpcPersonalRewardSource>();
            source.player = GameManager.Instance.PrimaryPlayer;
            source.owner = owner;
            source.variantApplying = true;
            NpcPersonalNativeRoom.SetValue(chest, room);
            chest.pickedUp = true;
            Dictionary<IntVector2, bool> occupied = new Dictionary<IntVector2, bool>();
            try
            {
                if (variant.glitch)
                {
                    NpcPersonalNativeGlitch.SetValue(chest, true);
                    NpcPersonalNativeOpen.Invoke(chest, new object[] { source.player });
                }
                else
                {
                    chest.MimicGuid = variant.mimic;
                    chest.mimicOffset = variant.offset;
                    chest.specRigidbody.Initialize();
                    IntVector2 lower = chest.specRigidbody.UnitBottomLeft.ToIntVector2(VectorConversions.Floor);
                    IntVector2 upper = chest.specRigidbody.UnitTopRight.ToIntVector2(VectorConversions.Floor);
                    for (int horizontal = lower.x; horizontal <= upper.x; horizontal++)
                        for (int vertical = lower.y; vertical <= upper.y; vertical++)
                        {
                            IntVector2 cell = new IntVector2(horizontal, vertical);
                            occupied.Add(cell, GameManager.Instance.Dungeon.data[cell].isOccupied);
                        }
                    NpcPersonalNativeMimic.Invoke(chest, new object[] { variant.contents });
                }
            }
            finally
            {
                foreach (KeyValuePair<IntVector2, bool> cell in occupied)
                    GameManager.Instance.Dungeon.data[cell.Key].isOccupied = cell.Value;
                UnityEngine.Object.Destroy(chest.gameObject);
            }
            return EnvironmentAckApplied;
        }

        public static bool NpcPersonalMimicPrefix(Chest __instance, List<PickupObject> __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (IsNpcPersonalReward(__instance))
            {
                if (!plugin.IsClient) return true;
                plugin.RequestNpcPersonalVariant(__instance, __0, false);
                return false;
            }
            // #8/#23: Never let Client locally run Chest.DoMimicTransformation (prevents spawning an
            // exiled phantom Mimic on Client when TryReplayMajorHitPoints replays damage).
            if (plugin.IsClient) return false;
            // On Host, authoritatively publish EnvironmentChestMimicTransformed (12) for this chest so
            // Clients destroy the exact matching Chest + minimap icon without borrowing EnvironmentBroken.
            if (__instance != null)
            {
                plugin.FreezeEnvironmentId(EnvironmentChest, __instance);
                int id = EnvironmentId(EnvironmentChest, __instance);
                if (id > 0 && !plugin.IsChestCarrySourceTerminal(id))
                {
                    EnvironmentState state;
                    if (!plugin.environmentState.environmentStates.TryGetValue(id, out state))
                    {
                        state = new EnvironmentState { id = id, kind = EnvironmentChest,
                            position = __instance.transform.position };
                        plugin.environmentState.environmentStates[id] = state;
                    }
                    state.revision++;
                    if (state.revision == 0) state.revision = 1;
                    state.destroyed = true;
                    state.truthChest = false;
                    plugin.PublishEnvironmentState(state, EnvironmentChestMimicTransformed);
                }
            }
            return true;
        }

        public static AIActor NpcPersonalSpawnMimic(AIActor prefab, IntVector2 position, RoomHandler room,
            bool correctForWalls, AIActor.AwakenAnimationType awaken, bool engage, Chest chest, List<PickupObject> contents)
        {
            AIActor actor = AIActor.Spawn(prefab, position, room, correctForWalls, awaken, engage);
            NpcPersonalRewardSource source = NpcPersonalSource(chest);
            if (source != null && actor != null)
            {
                NpcPersonalMimicRewards rewards = actor.gameObject.AddComponent<NpcPersonalMimicRewards>();
                rewards.owner = source.owner != Guid.Empty ? source.owner : Instance.participantId;
                rewards.first = actor.AdditionalSafeItemDrops.Count;
                rewards.count = contents == null ? 0 : contents.Count;
            }
            return actor;
        }

        public static IEnumerable<CodeInstruction> NpcPersonalMimicTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                MethodInfo called = instruction.operand as MethodInfo;
                if (called != null && called.DeclaringType == typeof(AIActor) && called.Name == "Spawn")
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels); instruction.labels.Clear();
                    yield return load;
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcPersonalSpawnMimic");
                }
                yield return instruction;
            }
        }

        public static DebrisObject NpcPersonalMimicDrop(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalidUntilGrounded, bool poof, bool disableHeightBoost, AIActor actor, int index)
        {
            NpcPersonalMimicRewards rewards = actor.GetComponent<NpcPersonalMimicRewards>();
            Guid previous = npcPersonalSpawnOwner;
            npcPersonalSpawnOwner = rewards != null && index >= rewards.first && index < rewards.first + rewards.count
                ? rewards.owner : Guid.Empty;
            try
            {
                DebrisObject debris = LootEngine.SpawnItem(item, position, direction, force, invalidUntilGrounded, poof, disableHeightBoost);
                if (debris != null && Instance != null) Instance.RegisterNpcPersonalMimicDrop(debris.GetComponent<PickupObject>());
                return debris;
            }
            finally { npcPersonalSpawnOwner = previous; }
        }

        public static IEnumerable<CodeInstruction> NpcPersonalMimicLootTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            CodeInstruction previous = null, index = null;
            bool safe = false;
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                FieldInfo field = instruction.operand as FieldInfo;
                if (field != null && field.DeclaringType == typeof(AIActor) && field.Name == "AdditionalSafeItemDrops") safe = true;
                MethodInfo called = instruction.operand as MethodInfo;
                if (safe && called != null && called.Name == "get_Item") index = previous;
                if (safe && index != null && called != null && called.DeclaringType == typeof(LootEngine) && called.Name == "SpawnItem")
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels); instruction.labels.Clear();
                    yield return load;
                    yield return new CodeInstruction(index.opcode, index.operand);
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcPersonalMimicDrop");
                    safe = false; index = null;
                }
                yield return instruction;
                previous = original;
            }
        }

        public static void NpcPersonalChestSerializedPostfix(CachedChestData __instance, ref string __result)
        {
            if (__instance is NpcPersonalChestData) __result += NpcPersonalChestTag;
        }

        public static CachedChestData NpcReadPersonalChestData(string data)
        {
            return data.EndsWith(NpcPersonalChestTag, StringComparison.Ordinal)
                ? new NpcPersonalChestData(data) : new CachedChestData(data);
        }

        public static IEnumerable<CodeInstruction> NpcPersonalChestDeserializeTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            ConstructorInfo constructor = AccessTools.Constructor(typeof(CachedChestData), new Type[] { typeof(string) });
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (instruction.opcode == OpCodes.Newobj && Equals(instruction.operand, constructor))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcReadPersonalChestData");
                }
                yield return instruction;
            }
        }

        private void StartNpcPersonalChestCarry(ChestTeleporterItem item)
        {
            if (clientRecoveryRequired || clientHostResumeRequired || hostContinuationPending) return;
            if ((bool)NpcPersonalCarrySpawning.GetValue(item)) return;
            PlayerController player = NpcPersonalServicePlayer(item.LastOwner);
            if (player == null || !player.activeItems.Contains(item)) return;
            List<CachedChestData> cached = ChestCarryChestos(item);
            if (cached == null) return;
            List<CachedChestData> personal = cached.FindAll(chest => chest is NpcPersonalChestData);
            if (personal.Count == 0) return;
            item.StartCoroutine(RunNpcPersonalChestCarry(item, personal));
        }

        public static void NpcPersonalInventoryRestoredPostfix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !chestCarryAuthorityEnabled
                || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer) return;
            foreach (PlayerItem active in __0.activeItems)
            {
                ChestTeleporterItem item = active as ChestTeleporterItem;
                if (item != null) plugin.StartNpcPersonalChestCarry(item);
            }
        }

        public static void NpcPersonalRecoveryCompletedPostfix()
        {
            if (GameManager.HasInstance) NpcPersonalInventoryRestoredPostfix(GameManager.Instance.PrimaryPlayer);
        }

        public static void NpcPersonalHostContinuationPrefix(EtgMultiplayerPlugin __instance, out bool __state)
        {
            __state = __instance.hostContinuationPending;
        }

        public static void NpcPersonalHostContinuationPostfix(EtgMultiplayerPlugin __instance, bool __state)
        {
            if (__state && !__instance.hostContinuationPending) NpcPersonalRecoveryCompletedPostfix();
        }

        public static void NpcPersonalChestCopyPostfix(PlayerItem __instance, PlayerItem __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            ChestTeleporterItem target = __instance as ChestTeleporterItem;
            ChestTeleporterItem source = __0 as ChestTeleporterItem;
            if (plugin == null || !plugin.sessionStarted || target == null || source == null) return;
            List<CachedChestData> cached = ChestCarryChestos(source);
            ChestCarryChestos(target).AddRange(cached.FindAll(chest => chest is NpcPersonalChestData));
            cached.RemoveAll(chest => chest is NpcPersonalChestData);
        }

        private IEnumerator RunNpcPersonalChestCarry(ChestTeleporterItem item, List<CachedChestData> personal)
        {
            IEnumerator native = (IEnumerator)NpcPersonalChestLaunch.Invoke(item, null);
            try
            {
                while (true)
                {
                    List<CachedChestData> shared = ChestCarryChestos(item);
                    personal.RemoveAll(chest => !shared.Contains(chest));
                    if (personal.Count == 0) yield break;
                    CachedChestData[] pending = personal.ToArray();
                    PlayerController previous = npcPersonalSpawnPlayer;
                    bool running;
                    chestCarryChestosField.SetValue(item, personal);
                    npcPersonalSpawnPlayer = NpcPersonalServicePlayer(GameManager.Instance.PrimaryPlayer);
                    try { running = native.MoveNext(); }
                    finally
                    {
                        npcPersonalSpawnPlayer = previous;
                        chestCarryChestosField.SetValue(item, shared);
                    }
                    foreach (CachedChestData chest in pending)
                        if (!personal.Contains(chest)) shared.Remove(chest);
                    if (!running) yield break;
                    yield return native.Current;
                }
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                if (item != null) NpcPersonalCarrySpawning.SetValue(item, false);
            }
        }
    }
}
