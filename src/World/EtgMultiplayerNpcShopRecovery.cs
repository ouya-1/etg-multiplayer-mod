using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
        private sealed class NpcShopPersonal
        {
            public float stealChance, ratKeyPaid, beetleChance, beetleUsedChance;
            public int stolen, ratSeed;
            public bool empty, thief, metBeetle, beetleActive;
        }

        private sealed class NpcShopRecovery
        {
            public NpcShopPersonal personal;
            public readonly List<NpcShopState> shops = new List<NpcShopState>();
            public readonly List<NpcShopState> initial = new List<NpcShopState>();
        }

        private sealed class NpcShopState
        {
            public Vector2 position;
            public byte kind, state;
            public int purchased, stolen, hits, firstTypeCount;
            public float stealChance, hitTimer, teleportTimer, spriteHeight, clipTime, interactableTimer;
            public bool entered, firstTime, caught, preventTeleport, interactable, suppressEvents;
            public bool fsmEnabled, bodyEnabled, catActive, talked, presentationOwned;
            public bool fortune, behavior, animator, spriteAnimator, animationPlaying, forceNonInteractable;
            public string mode = "", clip = "";
            public int animationFrame;
            public NpcShopBelloState bello;
            public readonly List<NpcShopSlot> slots = new List<NpcShopSlot>();
        }

        private sealed class NpcShopSlot
        {
            public Vector2 position;
            public int pickup = -1, index = -1, price, overridePrice, stealFlag;
            public byte facing, currency;
            public bool acquired, sign, locked, hasOverride, setsFlag, noDiscounts;

            public NpcShopSlot Copy() { return (NpcShopSlot)MemberwiseClone(); }
        }

        private sealed class NpcShopSlotRuntime
        {
            public Transform anchor;
            public ShopItemController item;
            public GameObject sign;
            public NpcShopSlot saved;
        }

        private sealed class NpcShopRuntime
        {
            public BaseShopController shop;
            public bool started;
            public NpcShopState initial, pending;
            public NpcShopKeeperInitial keeper;
            public readonly List<NpcShopSlotRuntime> slots = new List<NpcShopSlotRuntime>();
            public readonly List<NpcShopZone> zones = new List<NpcShopZone>();
        }

        private sealed class NpcShopZone
        {
            public ShopSubsidiaryZone zone;
            public SpeculativeRigidbody[] bodies;
            public bool[] enabled;
        }

        private sealed class NpcShopKeeperInitial
        {
            public GameObject sparks;
            public PixelCollider bulletCollider, beamCollider;
            public float vfxOffset, bulletRadius, bulletSpeed, beamRadius, goopRadius;
        }

        private static readonly FieldInfo NpcShopRoom = AccessTools.Field(typeof(BaseShopController), "m_room");
        private static readonly FieldInfo NpcShopItems = AccessTools.Field(typeof(BaseShopController), "m_itemControllers");
        private static readonly FieldInfo NpcShopPrefabs = AccessTools.Field(typeof(BaseShopController), "m_shopItems");
        private static readonly FieldInfo NpcShopKeeper = AccessTools.Field(typeof(BaseShopController), "m_shopkeep");
        private static readonly FieldInfo NpcShopPurchased = AccessTools.Field(typeof(BaseShopController), "m_numberThingsPurchased");
        private static readonly FieldInfo NpcShopEntered = AccessTools.Field(typeof(BaseShopController), "m_hasBeenEntered");
        private static readonly FieldInfo NpcShopFirstTime = AccessTools.Field(typeof(BaseShopController), "firstTime");
        private static readonly FieldInfo NpcShopFirstTypeCount = AccessTools.Field(typeof(BaseShopController), "m_numberOfFirstTypeItems");
        private static readonly FieldInfo NpcShopCaught = AccessTools.Field(typeof(BaseShopController), "m_wasCaughtStealing");
        private static readonly FieldInfo NpcShopStateField = AccessTools.Field(typeof(BaseShopController), "m_state");
        private static readonly FieldInfo NpcShopStealChance = AccessTools.Field(typeof(BaseShopController), "m_stealChance");
        private static readonly FieldInfo NpcShopStolen = AccessTools.Field(typeof(BaseShopController), "m_itemsStolen");
        private static readonly FieldInfo NpcShopHits = AccessTools.Field(typeof(BaseShopController), "m_hitCount");
        private static readonly FieldInfo NpcShopHitTimer = AccessTools.Field(typeof(BaseShopController), "m_timeSinceLastHit");
        private static readonly FieldInfo NpcShopTeleportTimer = AccessTools.Field(typeof(BaseShopController), "m_preTeleportTimer");
        private static readonly FieldInfo NpcShopPreventTeleport = AccessTools.Field(typeof(BaseShopController), "PreventTeleportingPlayerAway");
        private static readonly FieldInfo NpcShopItemAcquired = AccessTools.Field(typeof(ShopItemController), "pickedUp");
        private static readonly FieldInfo NpcShopInteractableTimer = AccessTools.Field(typeof(TalkDoerLite), "m_setInteractableTimer");
        private readonly Dictionary<BaseShopController, NpcShopRuntime> npcShopRuntimes =
            new Dictionary<BaseShopController, NpcShopRuntime>();
        private bool npcShopRebuilding;
        private int npcShopPurchasing;

        private sealed class NpcShopRecoveryState
        {
            internal Dungeon npcShopDungeon;
            internal NpcShopRecovery npcShopRestored;
            internal bool npcShopRecoverySetup;
            internal tk2dSpriteAnimator npcShopRestoringAnimator;

            internal UnityEngine.Random.State npcShopSavedRandomState;
            internal System.Random npcShopSavedBraveRandom;
            internal bool npcShopRandomSalted;
        }

        private readonly NpcShopRecoveryState npcShopRecoveryState = new NpcShopRecoveryState();

        partial void InstallNpcShopRecoveryHooks(Harmony harmony)
        {
            foreach (string method in new[] { "Interact", "ForceSteal" })
                harmony.Patch(AccessTools.Method(typeof(ShopItemController), method),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopPurchaseBegin") { priority = Priority.Last },
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopPurchaseEnd"));
            harmony.Patch(AccessTools.Method(typeof(BaseShopController), "DoSetup"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopSetupPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopSetupFinished"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopSetupFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(BaseShopController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopStartPostfix"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(BaseShopController), "Start")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopStartTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BaseShopController), "PurchaseItem"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopPurchaseFinished"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopPurchaseTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(ShopItemController), "Initialize", new Type[] {
                typeof(PickupObject), typeof(BaseShopController) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopItemInitialized"));
            harmony.Patch(AccessTools.Method(typeof(ShopSubsidiaryZone), "HandleSetup", new Type[] {
                typeof(BaseShopController), typeof(RoomHandler), typeof(List<GameObject>), typeof(List<ShopItemController>) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopZoneSetup"));
            harmony.Patch(AccessTools.Method(typeof(ShopItemController), "ForceOutOfStock"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopRebuildNativeEffect"));
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "SingleIncrementDifferentiator"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopRebuildNativeEffect"));
            harmony.Patch(AccessTools.Method(typeof(UltraFortunesFavor), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopFortuneStarted"));
            harmony.Patch(AccessTools.Method(typeof(tk2dSpriteAnimator), "Play", new Type[] {
                typeof(tk2dSpriteAnimationClip), typeof(float), typeof(float), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopAnimationPlay"));
            foreach (string method in new string[] { "Start", "OnEnable" })
                harmony.Patch(AccessTools.Method(typeof(PlayMakerFSM), method),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcShopFsmEnabled"));
        }

        public static bool NpcShopPurchaseBegin(PlayerController player, bool __runOriginal, out bool __state)
        {
            __state = false;
            if (!__runOriginal) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || !GameManager.HasInstance
                || GameManager.Instance.IsFoyer || player != GameManager.Instance.PrimaryPlayer) return true;
            if (plugin.npcShopPurchasing != 0)
            {
                __state = true;
                return true;
            }
            if (!plugin.CanUseLocalNpc(player)) return false;
            plugin.npcShopPurchasing = player.GetInstanceID();
            __state = true;
            return true;
        }

        public static void NpcShopPurchaseEnd(bool __state, Exception __exception)
        {
            if (!__state) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.npcShopPurchasing = 0;
            if (__exception == null) plugin.PersistClientRecovery();
        }

        private void RefreshNpcShopDungeon()
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            if (npcShopRecoveryState.npcShopDungeon == dungeon) return;
            npcShopRuntimes.Clear();
            npcShopRecoveryState.npcShopRestored = null;
            npcShopRecoveryState.npcShopDungeon = dungeon;
        }

        private void ResetNpcShopRecovery()
        {
            npcShopRuntimes.Clear();
            npcShopRecoveryState.npcShopRestored = null;
            npcShopRecoveryState.npcShopDungeon = null;
        }

        private NpcShopRuntime BindNpcShop(BaseShopController shop)
        {
            RefreshNpcShopDungeon();
            if (shop == null || npcShopRecoveryState.npcShopDungeon == null || GameManager.Instance.IsFoyer
                || shop.baseShopType == BaseShopController.AdditionalShopType.FOYER_META
                || !RecoveryScenes.Current().Contains(shop.gameObject)) return null;
            NpcShopRuntime runtime;
            if (npcShopRuntimes.TryGetValue(shop, out runtime)) return runtime;
            if (npcShopRecoveryState.npcShopRestored == null && IsClient && clientRecoveryRequired && !clientRecoveryApplied && !clientHostResumeRequired
                && pendingClientJournal != null && pendingClientJournal.floor == myFloor)
                npcShopRecoveryState.npcShopRestored = pendingClientJournal.shop;
            runtime = new NpcShopRuntime { shop = shop };
            npcShopRuntimes.Add(shop, runtime);
            if (npcShopRecoveryState.npcShopRestored != null)
                runtime.pending = npcShopRecoveryState.npcShopRestored.shops.Find(saved => saved.kind == (byte)shop.baseShopType
                    && (saved.position - (Vector2)shop.transform.position).sqrMagnitude < 0.01f);
            return runtime;
        }

        private static void ReadNpcShopItem(NpcShopSlotRuntime slot)
        {
            ShopItemController item = slot.item;
            if (item == null) return;
            slot.saved.pickup = item.item.PickupObjectId;
            slot.saved.acquired = item.Acquired;
            slot.saved.price = item.CurrentPrice;
            slot.saved.locked = item.Locked;
            slot.saved.hasOverride = item.OverridePrice.HasValue;
            slot.saved.overridePrice = item.OverridePrice.GetValueOrDefault();
            slot.saved.facing = (byte)item.itemFacing;
            slot.saved.currency = (byte)item.CurrencyType;
            slot.saved.noDiscounts = item.PrecludeAllDiscounts;
            slot.saved.setsFlag = item.SetsFlagOnSteal;
            slot.saved.stealFlag = (int)item.FlagToSetOnSteal;
        }

        public static void NpcShopItemInitialized(ShopItemController __instance, BaseShopController __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.npcShopRebuilding) return;
            NpcShopRuntime runtime = plugin.BindNpcShop(__1);
            if (runtime == null) return;
            NpcShopSlotRuntime slot = runtime.slots.Find(value => value.anchor == __instance.transform.parent);
            if (slot == null)
            {
                slot = new NpcShopSlotRuntime { anchor = __instance.transform.parent,
                    saved = new NpcShopSlot { position = __instance.transform.parent.position } };
                runtime.slots.Add(slot);
            }
            slot.item = __instance;
            ReadNpcShopItem(slot);
        }

        private static List<Transform> CollectShopAnchors(BaseShopController shop)
        {
            List<Transform> anchors = new List<Transform>();
            if (shop.spawnPositions != null) anchors.AddRange(shop.spawnPositions);
            if (shop.spawnPositionsGroup2 != null) anchors.AddRange(shop.spawnPositionsGroup2);
            if (shop.baseShopType == BaseShopController.AdditionalShopType.NONE
                || shop.baseShopType == BaseShopController.AdditionalShopType.BLACKSMITH)
            {
                RoomHandler room = (RoomHandler)NpcShopRoom.GetValue(shop);
                List<ShopSubsidiaryZone> zones = new List<ShopSubsidiaryZone>();
                foreach (ShopSubsidiaryZone zone in Resources.FindObjectsOfTypeAll<ShopSubsidiaryZone>())
                    if (zone != null && zone.gameObject.scene == shop.gameObject.scene
                        && zone.transform.position.GetAbsoluteRoom() == room) zones.Add(zone);
                zones.Sort((a, b) =>
                {
                    int cmp = Mathf.RoundToInt(a.transform.position.x * 16f)
                        .CompareTo(Mathf.RoundToInt(b.transform.position.x * 16f));
                    if (cmp != 0) return cmp;
                    return Mathf.RoundToInt(a.transform.position.y * 16f)
                        .CompareTo(Mathf.RoundToInt(b.transform.position.y * 16f));
                });
                foreach (ShopSubsidiaryZone zone in zones)
                    if (zone.spawnPositions != null) anchors.AddRange(zone.spawnPositions);
            }
            return anchors;
        }

        public static void NpcShopSetupFinished(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.npcShopRebuilding) return;
            NpcShopRuntime runtime = plugin.BindNpcShop(__instance);
            if (runtime == null) return;
            List<Transform> anchors = CollectShopAnchors(__instance);
            List<ShopItemController> items = (List<ShopItemController>)NpcShopItems.GetValue(__instance);
            List<NpcShopSlotRuntime> ordered = new List<NpcShopSlotRuntime>(anchors.Count);
            foreach (Transform anchor in anchors)
            {
                NpcShopSlotRuntime slot = runtime.slots.Find(value => value.anchor == anchor);
                if (slot == null)
                {
                    slot = new NpcShopSlotRuntime { anchor = anchor,
                        saved = new NpcShopSlot { position = anchor.position } };
                }
                slot.saved.index = ReferenceEquals(slot.item, null) ? -1 : items.IndexOf(slot.item);
                ReadNpcShopItem(slot);
                if (!ordered.Contains(slot)) ordered.Add(slot);
            }
            foreach (NpcShopSlotRuntime extra in runtime.slots)
                if (!ordered.Contains(extra)) ordered.Add(extra);
            runtime.slots.Clear();
            runtime.slots.AddRange(ordered);
        }

        private static readonly FieldInfo BraveRandomGenField =
            AccessTools.Field(typeof(BraveRandom), "m_generationRandom");

        public static void NpcShopSetupPrefix(BaseShopController __instance, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null && plugin.npcShopRecoveryState.npcShopRecoverySetup;
            NpcShopRuntime runtime = plugin == null ? null : plugin.BindNpcShop(__instance);
            if (plugin != null)
            {
                plugin.npcShopRecoveryState.npcShopRecoverySetup = runtime != null && runtime.pending != null;
                if (plugin.sessionStarted && !plugin.npcShopRebuilding && !plugin.npcShopRecoveryState.npcShopRecoverySetup
                    && !plugin.npcShopRecoveryState.npcShopRandomSalted && __instance != null
                    && __instance.baseShopType != BaseShopController.AdditionalShopType.FOYER_META)
                {
                    plugin.npcShopRecoveryState.npcShopSavedRandomState = UnityEngine.Random.state;
                    int slotSalt = plugin.IsClient ? (plugin.mySlot + 1) * 7919 : 104729;
                    int pidSalt = plugin.participantId.GetHashCode();
                    int posSalt = Mathf.RoundToInt(__instance.transform.position.x * 31f)
                        ^ Mathf.RoundToInt(__instance.transform.position.y * 131f);
                    int seed = Environment.TickCount ^ slotSalt ^ pidSalt ^ posSalt;
                    UnityEngine.Random.InitState(seed);
                    // #24: In seeded co-op (GameManager.Instance.IsSeeded == true), BaseShopController.DoSetup
                    // rolls Blacksmith & shop items via BraveRandom.m_generationRandom (System.Random), not
                    // UnityEngine.Random. Salt m_generationRandom per player/shop and restore in Finalizer.
                    if (BraveRandomGenField != null)
                    {
                        plugin.npcShopRecoveryState.npcShopSavedBraveRandom = BraveRandomGenField.GetValue(null) as System.Random;
                        BraveRandomGenField.SetValue(null, new System.Random(seed));
                    }
                    plugin.npcShopRecoveryState.npcShopRandomSalted = true;
                }
            }
        }

        public static void NpcShopSetupFinalizer(bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
            {
                if (plugin.npcShopRecoveryState.npcShopRandomSalted)
                {
                    UnityEngine.Random.state = plugin.npcShopRecoveryState.npcShopSavedRandomState;
                    if (BraveRandomGenField != null && plugin.npcShopRecoveryState.npcShopSavedBraveRandom != null)
                        BraveRandomGenField.SetValue(null, plugin.npcShopRecoveryState.npcShopSavedBraveRandom);
                    plugin.npcShopRecoveryState.npcShopSavedBraveRandom = null;
                    plugin.npcShopRecoveryState.npcShopRandomSalted = false;
                }
                plugin.npcShopRecoveryState.npcShopRecoverySetup = __state;
            }
        }

        public static void NpcShopZoneSetup(ShopSubsidiaryZone __instance, BaseShopController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcShopRuntime runtime = plugin == null ? null : plugin.BindNpcShop(__0);
            if (runtime == null) return;
            SpeculativeRigidbody[] bodies = __instance.GetComponentsInChildren<SpeculativeRigidbody>(true);
            bool[] enabled = new bool[bodies.Length];
            for (int index = 0; index < bodies.Length; index++) enabled[index] = bodies[index].enabled;
            runtime.zones.Add(new NpcShopZone { zone = __instance, bodies = bodies, enabled = enabled });
        }

        public static void NpcShopStartPostfix(BaseShopController __instance, ref IEnumerator __result)
        {
            __result = NpcShopStartRoutine(__instance, __result);
        }

        private static IEnumerator NpcShopStartRoutine(BaseShopController shop, IEnumerator native)
        {
            while (native.MoveNext()) yield return native.Current;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) yield break;
            NpcShopRuntime runtime = plugin.BindNpcShop(shop);
            if (runtime == null) yield break;
            runtime.started = true;
            TalkDoerLite keeper = (TalkDoerLite)NpcShopKeeper.GetValue(shop);
            UltraFortunesFavor fortune = keeper.ultraFortunesFavor;
            runtime.keeper = new NpcShopKeeperInitial();
            if (fortune != null)
            {
                runtime.keeper.sparks = fortune.sparkOctantVFX; runtime.keeper.vfxOffset = fortune.vfxOffset;
                runtime.keeper.bulletRadius = fortune.bulletRadius; runtime.keeper.bulletSpeed = fortune.bulletSpeedModifier;
                runtime.keeper.beamRadius = fortune.beamRadius; runtime.keeper.goopRadius = fortune.goopRadius;
                runtime.keeper.bulletCollider = (PixelCollider)AccessTools.Field(typeof(UltraFortunesFavor), "m_bulletBlocker").GetValue(fortune);
                runtime.keeper.beamCollider = (PixelCollider)AccessTools.Field(typeof(UltraFortunesFavor), "m_beamReflector").GetValue(fortune);
            }
            runtime.initial = plugin.CaptureNpcShopState(runtime);
        }

        public static void NpcShopFortuneStarted(UltraFortunesFavor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            foreach (NpcShopRuntime runtime in plugin.npcShopRuntimes.Values)
            {
                if (runtime.shop == null || runtime.keeper == null || runtime.shop.shopkeepFSM == null
                    || runtime.shop.shopkeepFSM.gameObject != __instance.gameObject) continue;
                runtime.keeper.bulletCollider = (PixelCollider)AccessTools.Field(typeof(UltraFortunesFavor), "m_bulletBlocker").GetValue(__instance);
                runtime.keeper.beamCollider = (PixelCollider)AccessTools.Field(typeof(UltraFortunesFavor), "m_beamReflector").GetValue(__instance);
                break;
            }
        }

        public static void NpcShopAnimationPlay(tk2dSpriteAnimator __instance, ref bool __3)
        {
            if (Instance != null && Instance.npcShopRecoveryState.npcShopRestoringAnimator == __instance) __3 = true;
        }

        public static IEnumerable<CodeInstruction> NpcShopStartTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo setter = AccessTools.PropertySetter(typeof(BaseShopController), "StealChance");
            MethodInfo restore = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcShopStartStealChance");
            MethodInfo state = AccessTools.PropertySetter(typeof(BaseShopController), "State");
            MethodInfo restoreState = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcShopStartState");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(setter))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = restore;
                }
                else if (instruction.Calls(state))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = restoreState;
                }
                yield return instruction;
            }
        }

        public static void NpcShopStartStealChance(BaseShopController shop, float value)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcShopRuntime runtime = plugin != null ? plugin.BindNpcShop(shop) : null;
            if (runtime != null && runtime.pending != null) return;
            MidGameStaticShopData data = BaseShopController.GetStaticShopDataForMidGameSave();
            data.MainShopkeepStealChance = value;
            BaseShopController.LoadFromMidGameSave(data);
        }

        public static void NpcShopStartState(BaseShopController shop, int value)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NpcShopRuntime runtime = plugin != null ? plugin.BindNpcShop(shop) : null;
            if (runtime != null && runtime.pending != null) return;
            AccessTools.PropertySetter(typeof(BaseShopController), "State").Invoke(shop,
                new object[] { Enum.ToObject(NpcShopStateField.FieldType, value) });
        }

        public static void NpcShopPurchaseFinished(BaseShopController __instance, ShopItemController item, bool allowSign)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.npcShopRebuilding) return;
            NpcShopRuntime runtime = plugin.BindNpcShop(__instance);
            if (runtime == null) return;
            NpcShopSlotRuntime slot = runtime.slots.Find(value => ReferenceEquals(value.item, item));
            if (slot == null) return;
            ReadNpcShopItem(slot);
            slot.saved.sign = allowSign && slot.saved.acquired && !item.item.PersistsOnPurchase;
        }

        public static bool NpcShopRebuildNativeEffect()
        {
            return Instance == null || (!Instance.npcShopRebuilding && !Instance.npcShopRecoveryState.npcShopRecoverySetup);
        }

        public static IEnumerable<CodeInstruction> NpcShopPurchaseTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo instantiate = AccessTools.Method(typeof(UnityEngine.Object), "Instantiate", new Type[] { typeof(UnityEngine.Object) });
            MethodInfo capture = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcShopInstantiatePurchaseObject");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(instantiate))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return load;
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = capture;
                }
                yield return instruction;
            }
        }

        public static UnityEngine.Object NpcShopInstantiatePurchaseObject(UnityEngine.Object original,
            BaseShopController shop, ShopItemController item)
        {
            UnityEngine.Object result = UnityEngine.Object.Instantiate(original);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || original.name != "Sign_SoldOut") return result;
            NpcShopRuntime runtime = plugin.BindNpcShop(shop);
            NpcShopSlotRuntime slot = runtime == null ? null : runtime.slots.Find(value => ReferenceEquals(value.item, item));
            if (runtime != null && slot == null)
            {
                slot = new NpcShopSlotRuntime { anchor = item.transform.parent, item = item,
                    saved = new NpcShopSlot { position = item.transform.parent.position } };
                runtime.slots.Add(slot);
            }
            if (slot != null)
            {
                slot.sign = (GameObject)result;
                slot.sign.transform.parent = shop.transform;
            }
            return result;
        }

        private static NpcShopPersonal CaptureNpcShopPersonal(PlayerController player)
        {
            MidGameStaticShopData native = BaseShopController.GetStaticShopDataForMidGameSave();
            GameStatsManager stats = GameStatsManager.Instance;
            GameStats session = (GameStats)NativeSessionStats.GetValue(stats);
            float ratPaid = session == null ? 0f : session.GetStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY);
            foreach (GameStats character in stats.m_characterStats.Values)
                ratPaid += character.GetStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY);
            return new NpcShopPersonal { stealChance = native.MainShopkeepStealChance,
                stolen = native.MainShopkeepItemsStolen, empty = native.EmptyFutureShops, thief = player.IsThief,
                ratKeyPaid = ratPaid, ratSeed = stats.CurrentResRatShopSeed,
                beetleChance = stats.AccumulatedBeetleMerchantChance,
                beetleUsedChance = stats.AccumulatedUsedBeetleMerchantChance,
                metBeetle = stats.m_flags.Contains(GungeonFlags.SHOP_HAS_MET_BEETLE),
                beetleActive = stats.m_flags.Contains(GungeonFlags.SHOP_BEETLE_ACTIVE) };
        }

        private static void RestoreNpcShopPersonal(PlayerController player, NpcShopPersonal saved)
        {
            if (saved == null) return;
            MidGameStaticShopData native = BaseShopController.GetStaticShopDataForMidGameSave();
            native.MainShopkeepStealChance = saved.stealChance;
            native.MainShopkeepItemsStolen = saved.stolen;
            native.EmptyFutureShops = saved.empty;
            BaseShopController.LoadFromMidGameSave(native);
            player.IsThief = saved.thief;
            GameStatsManager stats = GameStatsManager.Instance;
            float permanent = 0f;
            foreach (GameStats character in stats.m_characterStats.Values)
                permanent += character.GetStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY);
            GameStats session = (GameStats)NativeSessionStats.GetValue(stats);
            session.SetStat(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY, saved.ratKeyPaid - permanent);
            stats.CurrentResRatShopSeed = saved.ratSeed;
            stats.AccumulatedBeetleMerchantChance = saved.beetleChance;
            stats.AccumulatedUsedBeetleMerchantChance = saved.beetleUsedChance;
            if (saved.metBeetle) stats.m_flags.Add(GungeonFlags.SHOP_HAS_MET_BEETLE);
            if (saved.beetleActive) stats.m_flags.Add(GungeonFlags.SHOP_BEETLE_ACTIVE);
            else stats.m_flags.Remove(GungeonFlags.SHOP_BEETLE_ACTIVE);
        }

        private NpcShopState CaptureNpcShopState(NpcShopRuntime runtime)
        {
            BaseShopController shop = runtime.shop;
            NpcShopState saved = new NpcShopState { position = shop.transform.position, kind = (byte)shop.baseShopType,
                state = Convert.ToByte(NpcShopStateField.GetValue(shop)),
                purchased = (int)NpcShopPurchased.GetValue(shop), stolen = shop.ItemsStolen, stealChance = shop.StealChance,
                firstTypeCount = (int)NpcShopFirstTypeCount.GetValue(shop),
                entered = (bool)NpcShopEntered.GetValue(shop), firstTime = (bool)NpcShopFirstTime.GetValue(shop),
                caught = shop.WasCaughtStealing, hits = (int)NpcShopHits.GetValue(shop),
                hitTimer = (float)NpcShopHitTimer.GetValue(shop), teleportTimer = (float)NpcShopTeleportTimer.GetValue(shop),
                preventTeleport = (bool)NpcShopPreventTeleport.GetValue(shop), catActive = shop.cat != null && shop.cat.activeSelf };
            foreach (NpcShopSlotRuntime slot in runtime.slots)
            {
                ReadNpcShopItem(slot);
                if (slot.saved.index < 0 && slot.saved.pickup >= 0 && slot.item != null)
                {
                    List<ShopItemController> items = (List<ShopItemController>)NpcShopItems.GetValue(shop);
                    slot.saved.index = items.IndexOf(slot.item);
                }
                saved.slots.Add(slot.saved.Copy());
            }
            if (shop.baseShopType == BaseShopController.AdditionalShopType.RESRAT_SHORTCUT
                && (shop.shopkeepFSM == null || saved.state == (byte)BelloShopState.Gone))
            {
                saved.state = (byte)BelloShopState.Gone;
                return saved;
            }
            CaptureNpcShopKeeper(shop, saved);
            return saved;
        }

        private void CaptureNpcShopKeeper(BaseShopController shop, NpcShopState saved)
        {
            TalkDoerLite keeper = shop.shopkeepFSM.GetComponent<TalkDoerLite>();
            FsmString mode = shop.shopkeepFSM.FsmVariables.FindFsmString("currentMode");
            FsmBool talked = shop.shopkeepFSM.FsmVariables.FindFsmBool("talkedThisTime");
            NpcShopRestoredFsm binding = shop.shopkeepFSM.GetComponent<NpcShopRestoredFsm>();
            bool deferred = binding != null && binding.target == shop.shopkeepFSM && !binding.applied;
            saved.interactable = keeper.IsInteractable;
            saved.suppressEvents = keeper.SuppressRoomEnterExitEvents;
            saved.fsmEnabled = shop.shopkeepFSM.enabled;
            saved.bodyEnabled = keeper.specRigidbody.enabled;
            saved.mode = deferred ? binding.mode : mode == null ? "" : mode.Value;
            saved.talked = deferred ? binding.talked : talked != null && talked.Value;
            saved.clip = keeper.spriteAnimator.CurrentClip == null ? "" : keeper.spriteAnimator.CurrentClip.name;
            saved.animationFrame = keeper.spriteAnimator.CurrentClip == null ? 0 : keeper.spriteAnimator.CurrentFrame;
            saved.clipTime = keeper.spriteAnimator.clipTime;
            saved.animationPlaying = keeper.spriteAnimator.Playing;
            saved.fortune = keeper.ultraFortunesFavor != null;
            saved.behavior = keeper.behaviorSpeculator != null && keeper.behaviorSpeculator.enabled;
            saved.animator = keeper.aiAnimator.enabled;
            saved.spriteAnimator = keeper.spriteAnimator.enabled;
            saved.spriteHeight = keeper.sprite.HeightOffGround;
            saved.forceNonInteractable = keeper.ForceNonInteractable;
            saved.interactableTimer = (float)NpcShopInteractableTimer.GetValue(keeper);
            BelloBinding bello;
            saved.presentationOwned = belloBindings.TryGetValue(shop, out bello) && bello.PresentationOwned;
            if (deferred) saved.bello = binding.bello;
            else if (shop.cat != null && shop.shopkeepFSM.FsmName == "Shopkeeper FSM")
            {
                FsmVariables variables = shop.shopkeepFSM.FsmVariables;
                saved.bello = new NpcShopBelloState {
                    betrayed = variables.FindFsmBool("IsBetrayed").Value,
                    idleAnimation = variables.FindFsmString("IdleAnimName").Value,
                    idleChat = variables.FindFsmString("IdleChatKey").Value,
                    idleChatStopper = variables.FindFsmString("IdleChatStopperKey").Value,
                    purchaseAnimation = variables.FindFsmString("PurchaseAnimName").Value,
                    purchaseChat = variables.FindFsmString("PurchaseChatKey").Value,
                    talkAnimation = variables.FindFsmString("TalkAnimName").Value };
            }
        }

        private NpcShopRecovery CaptureNpcShopRecovery(PlayerController player)
        {
            RefreshNpcShopDungeon();
            NpcShopRecovery saved = new NpcShopRecovery { personal = CaptureNpcShopPersonal(player) };
            foreach (NpcShopRuntime runtime in npcShopRuntimes.Values)
            {
                if (runtime.shop == null) continue;
                if (runtime.pending != null)
                {
                    saved.shops.Add(runtime.pending);
                    NpcShopState init = runtime.initial;
                    NpcShopRecovery restored = npcShopRecoveryState.npcShopRestored;
                    if (restored != null && restored.initial != null)
                        foreach (NpcShopState value in restored.initial)
                            if (value != null && value.kind == runtime.pending.kind && value.position == runtime.pending.position)
                            {
                                init = value;
                                break;
                            }
                    if (init != null) saved.initial.Add(init);
                }
                else if (runtime.started)
                {
                    saved.shops.Add(CaptureNpcShopState(runtime));
                    if (runtime.initial != null) saved.initial.Add(runtime.initial);
                }
            }
            return saved;
        }

        private bool NpcShopRecoveryReady(ClientRecoveryJournal journal)
        {
            if (journal.shop == null || journal.floor != myFloor) return true;
            RefreshNpcShopDungeon();
            foreach (BaseShopController shop in Resources.FindObjectsOfTypeAll<BaseShopController>())
            {
                NpcShopRuntime runtime = BindNpcShop(shop);
                if (runtime != null && runtime.pending != null && !runtime.started) return false;
            }
            return true;
        }

        private void RestoreNpcShopRecovery(ClientJournalRestore restore)
        {
            NpcShopRecovery saved = restore.snapshot.shop;
            if (saved == null) return;
            RefreshNpcShopDungeon();
            npcShopRecoveryState.npcShopRestored = saved;
            foreach (BaseShopController shop in Resources.FindObjectsOfTypeAll<BaseShopController>())
            {
                NpcShopRuntime runtime = BindNpcShop(shop);
                if (runtime == null) continue;
                NpcShopState state = saved.shops.Find(value => value.kind == (byte)shop.baseShopType
                    && (value.position - (Vector2)shop.transform.position).sqrMagnitude < 0.01f);
                if (state == null) continue;
                runtime.initial = saved.initial != null
                    ? saved.initial.Find(value => value != null && value.kind == state.kind && value.position == state.position)
                    : null;
                RestoreNpcShopState(runtime, state, restore.created);
                runtime.pending = null;
            }
        }

        private void CancelNpcShopRecovery(ClientJournalRestore restore)
        {
            foreach (GameObject root in restore.created)
            {
                if (root == null) continue;
                ShopItemController item = root.GetComponent<ShopItemController>();
                if (item == null) continue;
                RoomHandler room = root.transform.position.GetAbsoluteRoom();
                if (room != null) room.DeregisterInteractable(item);
                GameUIRoot.Instance.DeregisterDefaultLabel(item.transform);
            }
            if (ReferenceEquals(npcShopRecoveryState.npcShopRestored, restore.snapshot.shop))
            {
                npcShopRecoveryState.npcShopRestored = null;
                foreach (NpcShopRuntime runtime in npcShopRuntimes.Values) runtime.pending = null;
            }
        }

        private void RestoreNpcShopCheckpointFloor()
        {
            RefreshNpcShopDungeon();
            npcShopRecoveryState.npcShopRestored = null;
            MidGameStaticShopData native = BaseShopController.GetStaticShopDataForMidGameSave();
            foreach (NpcShopRuntime runtime in npcShopRuntimes.Values)
            {
                runtime.pending = null;
                if (runtime.shop == null || !runtime.started || runtime.initial == null) continue;
                RestoreNpcShopState(runtime, runtime.initial, null);
                BelloBinding bello;
                if (belloBindings.TryGetValue(runtime.shop, out bello))
                {
                    belloReactions.Remove(bello.Id);
                    bello.AppliedSequence = 0;
                    bello.TeleportCompleted = false;
                }
                TalkDoerLite keeper = (TalkDoerLite)NpcShopKeeper.GetValue(runtime.shop);
                if (keeper != null && runtime.initial.fortune && runtime.initial.state != (byte)BelloShopState.Gone
                    && keeper.ultraFortunesFavor == null)
                {
                    keeper.specRigidbody.PixelColliders.Remove(runtime.keeper.bulletCollider);
                    keeper.specRigidbody.PixelColliders.Remove(runtime.keeper.beamCollider);
                    UltraFortunesFavor fortune = keeper.gameObject.AddComponent<UltraFortunesFavor>();
                    fortune.sparkOctantVFX = runtime.keeper.sparks;
                    fortune.vfxOffset = runtime.keeper.vfxOffset;
                    fortune.bulletRadius = runtime.keeper.bulletRadius;
                    fortune.bulletSpeedModifier = runtime.keeper.bulletSpeed;
                    fortune.beamRadius = runtime.keeper.beamRadius;
                    fortune.goopRadius = runtime.keeper.goopRadius;
                    keeper.RegenerateCache();
                }
                if (runtime.shop.cat != null)
                    native.MainShopkeepStealChance = Mathf.Min(native.MainShopkeepStealChance + 0.25f, 1f);
            }
            BaseShopController.LoadFromMidGameSave(native);
        }

        private void RestoreNpcShopState(NpcShopRuntime runtime, NpcShopState saved, List<GameObject> created)
        {
            BaseShopController shop = runtime.shop;
            RoomHandler room = (RoomHandler)NpcShopRoom.GetValue(shop);
            List<ShopItemController> items = (List<ShopItemController>)NpcShopItems.GetValue(shop);
            List<GameObject> prefabs = (List<GameObject>)NpcShopPrefabs.GetValue(shop);
            foreach (GameObject prefab in prefabs)
                if (prefab != null)
                {
                    EncounterTrackable trackable = prefab.GetComponent<EncounterTrackable>();
                    if (trackable != null) GameManager.Instance.ExtantShopTrackableGuids.Remove(trackable.EncounterGuid);
                }
            foreach (ShopItemController item in items)
                if (item != null)
                {
                    room.DeregisterInteractable(item);
                    GameUIRoot.Instance.DeregisterDefaultLabel(item.transform);
                    item.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(item.gameObject);
                }
            items.Clear();
            foreach (NpcShopSlotRuntime slot in runtime.slots)
            {
                if (slot.sign != null) UnityEngine.Object.Destroy(slot.sign);
                slot.item = null;
            }
            foreach (NpcShopZone zone in runtime.zones)
            {
                bool present = false;
                foreach (Transform anchor in zone.zone.spawnPositions)
                    if (saved.slots.Exists(slot => slot.pickup >= 0
                        && (slot.position - (Vector2)anchor.position).sqrMagnitude < 0.01f)) present = true;
                zone.zone.gameObject.SetActive(present);
                for (int index = 0; index < zone.bodies.Length; index++)
                    zone.bodies[index].enabled = present && zone.enabled[index];
            }
            npcShopRebuilding = true;
            try
            {
                List<NpcShopSlot> ordered = new List<NpcShopSlot>(saved.slots);
                ordered.Sort((left, right) => left.index.CompareTo(right.index));
                foreach (NpcShopSlot state in ordered)
                {
                    NpcShopSlotRuntime slot = runtime.slots.Find(value =>
                        ((Vector2)value.anchor.position - state.position).sqrMagnitude < 0.01f);
                    RequireRecovery(slot != null, "Saved shop shelf anchor is unavailable.");
                    slot.saved = state.Copy();
                    if (state.pickup < 0) continue;
                    PickupObject prefab = PickupObjectDatabase.GetById(state.pickup);
                    RequireRecovery(prefab != null, "Saved shop item is unavailable.");
                    if (prefab.encounterTrackable != null)
                        GameManager.Instance.ExtantShopTrackableGuids.Add(prefab.encounterTrackable.EncounterGuid);
                    GameObject root = new GameObject("Restored shop item");
                    if (created != null) created.Add(root);
                    root.transform.parent = slot.anchor;
                    root.transform.localPosition = Vector3.zero;
                    ShopItemController item = root.AddComponent<ShopItemController>();
                    item.itemFacing = (DungeonData.Direction)state.facing;
                    item.PrecludeAllDiscounts = state.noDiscounts;
                    item.Initialize(prefab, shop);
                    item.CurrencyType = (ShopItemController.ShopCurrencyType)state.currency;
                    item.CurrentPrice = state.price;
                    item.OverridePrice = state.hasOverride ? (int?)state.overridePrice : null;
                    item.Locked = state.locked;
                    item.SetsFlagOnSteal = state.setsFlag;
                    item.FlagToSetOnSteal = (GungeonFlags)state.stealFlag;
                    NpcShopItemAcquired.SetValue(item, state.acquired);
                    slot.item = item;
                    items.Add(item);
                    if (state.acquired && !prefab.PersistsOnPurchase)
                    {
                        if (state.sign)
                        {
                            GameObject sign = UnityEngine.Object.Instantiate(
                                (GameObject)BraveResources.Load("Global Prefabs/Sign_SoldOut"));
                            if (created != null) created.Add(sign);
                            tk2dBaseSprite sprite = sign.GetComponent<tk2dBaseSprite>();
                            sprite.PlaceAtPositionByAnchor(item.sprite.WorldCenter, tk2dBaseSprite.Anchor.MiddleCenter);
                            sign.transform.position = sign.transform.position.Quantize(0.0625f);
                            sprite.HeightOffGround = item.sprite.HeightOffGround;
                            sprite.UpdateZDepth();
                            sign.transform.parent = shop.transform;
                            slot.sign = sign;
                        }
                        root.SetActive(false);
                        UnityEngine.Object.Destroy(root);
                    }
                    else room.RegisterInteractable(item);
                }
            }
            finally { npcShopRebuilding = false; }
            List<Transform> prefabAnchors = new List<Transform>(shop.spawnPositions);
            if (shop.shopItemsGroup2 != null) prefabAnchors.AddRange(shop.spawnPositionsGroup2);
            foreach (NpcShopZone zone in runtime.zones) prefabAnchors.AddRange(zone.zone.spawnPositions);
            prefabs.Clear();
            foreach (Transform anchor in prefabAnchors)
            {
                NpcShopSlotRuntime slot = runtime.slots.Find(value => value.anchor == anchor);
                prefabs.Add(slot.saved.pickup < 0 ? null : PickupObjectDatabase.GetById(slot.saved.pickup).gameObject);
            }
            NpcShopPurchased.SetValue(shop, saved.purchased);
            NpcShopEntered.SetValue(shop, saved.entered);
            NpcShopFirstTime.SetValue(shop, saved.firstTime);
            NpcShopFirstTypeCount.SetValue(shop, saved.firstTypeCount);
            NpcShopCaught.SetValue(shop, saved.caught);
            NpcShopStealChance.SetValue(shop, saved.stealChance);
            NpcShopStolen.SetValue(shop, saved.stolen);
            NpcShopStateField.SetValue(shop, Enum.ToObject(NpcShopStateField.FieldType, saved.state));
            NpcShopHits.SetValue(shop, saved.hits);
            NpcShopHitTimer.SetValue(shop, saved.hitTimer);
            NpcShopTeleportTimer.SetValue(shop, saved.teleportTimer);
            NpcShopPreventTeleport.SetValue(shop, saved.preventTeleport);
            TalkDoerLite keeper = (TalkDoerLite)NpcShopKeeper.GetValue(shop);
            if (shop.baseShopType == BaseShopController.AdditionalShopType.RESRAT_SHORTCUT)
            {
                if (keeper == null) return;
                if (saved.state == (byte)BelloShopState.Gone)
                {
                    room.DeregisterInteractable(keeper);
                    keeper.gameObject.SetActive(false);
                    return;
                }
                if (!keeper.gameObject.activeSelf)
                {
                    keeper.gameObject.SetActive(true);
                    room.RegisterInteractable(keeper);
                }
            }
            BelloBinding bello = shop.cat == null ? null : BindBello(shop);
            keeper.IsInteractable = saved.interactable;
            keeper.SuppressRoomEnterExitEvents = saved.suppressEvents;
            keeper.specRigidbody.enabled = saved.bodyEnabled;
            if (saved.bodyEnabled) OnNpcShopKeeperReenabled(keeper.specRigidbody);
            if (keeper.behaviorSpeculator != null) keeper.behaviorSpeculator.enabled = saved.behavior;
            keeper.aiAnimator.enabled = saved.animator;
            keeper.spriteAnimator.enabled = saved.spriteAnimator;
            keeper.sprite.HeightOffGround = saved.spriteHeight;
            keeper.sprite.UpdateZDepth();
            if (shop.cat != null) shop.cat.SetActive(saved.catActive);
            NpcShopRestoredFsm fsm = shop.shopkeepFSM.GetComponent<NpcShopRestoredFsm>();
            if (fsm == null) fsm = shop.shopkeepFSM.gameObject.AddComponent<NpcShopRestoredFsm>();
            fsm.target = shop.shopkeepFSM;
            fsm.mode = saved.mode; fsm.talked = saved.talked; fsm.applied = false;
            fsm.bello = saved.bello;
            fsm.interactable = saved.interactable; fsm.suppressEvents = saved.suppressEvents;
            fsm.forceNonInteractable = saved.forceNonInteractable; fsm.interactableTimer = saved.interactableTimer;
            if (keeper.IsTalking) HutongGames.PlayMaker.Actions.EndConversation.ForceEndConversation(keeper);
            keeper.CompletedTalkingPlayer = null;
            shop.shopkeepFSM.enabled = saved.fsmEnabled;
            NpcShopFsmEnabled(shop.shopkeepFSM);
            keeper.IsInteractable = saved.interactable;
            keeper.SuppressRoomEnterExitEvents = saved.suppressEvents;
            keeper.ForceNonInteractable = saved.forceNonInteractable;
            NpcShopInteractableTimer.SetValue(keeper, saved.interactableTimer);
            npcShopRecoveryState.npcShopRestoringAnimator = keeper.spriteAnimator;
            try
            {
                if (shop.cat != null)
                {
                    if (bello != null)
                    {
                        bello.PresentationOwned = saved.presentationOwned;
                        bello.TeleportApplied = saved.state == (byte)BelloShopState.Gone;
                    }
                    if (saved.state == (byte)BelloShopState.Gone)
                    {
                        keeper.behaviorSpeculator.InterruptAndDisable();
                        if (keeper.ultraFortunesFavor != null) UnityEngine.Object.Destroy(keeper.ultraFortunesFavor);
                        keeper.RegenerateCache();
                        keeper.aiAnimator.PlayUntilCancelled("hide");
                    }
                    else if (saved.state == (byte)BelloShopState.TeleportAway)
                        keeper.aiAnimator.PlayUntilCancelled("button");
                    else if (saved.bello != null)
                        keeper.aiAnimator.PlayUntilCancelled(saved.bello.idleAnimation);
                    else
                        AccessTools.Field(typeof(AIAnimator), "m_currentActionState").SetValue(keeper.aiAnimator, null);
                    if (keeper.bulletBank != null)
                    {
                        Action<Projectile> handler = (Action<Projectile>)Delegate.CreateDelegate(typeof(Action<Projectile>), shop,
                            AccessTools.Method(typeof(BaseShopController), "OnProjectileCreated"));
                        keeper.bulletBank.OnProjectileCreated -= handler;
                        if (saved.state == (byte)BelloShopState.Hostile) keeper.bulletBank.OnProjectileCreated += handler;
                    }
                }
                if (saved.clip.Length != 0 && saved.bello == null)
                {
                    tk2dSpriteAnimationClip clip = keeper.spriteAnimator.GetClipByName(saved.clip);
                    if (clip != null)
                    {
                        keeper.spriteAnimator.Stop();
                        keeper.spriteAnimator.Play(clip, saved.clipTime / clip.fps, 0f, true);
                        keeper.spriteAnimator.SetFrame(Mathf.Min(saved.animationFrame, clip.frames.Length - 1), false);
                        if (!saved.animationPlaying) keeper.spriteAnimator.Stop();
                    }
                }
            }
            finally { npcShopRecoveryState.npcShopRestoringAnimator = null; }
        }

        public static void NpcShopFsmEnabled(PlayMakerFSM __instance)
        {
            NpcShopRestoredFsm saved = __instance.GetComponent<NpcShopRestoredFsm>();
            if (saved == null || saved.target != __instance || saved.applied || !__instance.Fsm.Started
                || !__instance.gameObject.activeInHierarchy) return;
            saved.applied = true;
            __instance.Fsm.RestartOnEnable = false;
            FsmString mode = __instance.FsmVariables.FindFsmString("currentMode");
            if (mode != null) mode.Value = saved.mode;
            FsmBool talked = __instance.FsmVariables.FindFsmBool("talkedThisTime");
            if (talked != null) talked.Value = saved.talked;
            TalkDoerLite keeper = __instance.GetComponent<TalkDoerLite>();
            if (saved.bello != null)
            {
                FsmVariables variables = __instance.FsmVariables;
                variables.FindFsmBool("IsBetrayed").Value = saved.bello.betrayed;
                variables.FindFsmString("IdleAnimName").Value = saved.bello.idleAnimation;
                variables.FindFsmString("IdleChatKey").Value = saved.bello.idleChat;
                variables.FindFsmString("IdleChatStopperKey").Value = saved.bello.idleChatStopper;
                variables.FindFsmString("PurchaseAnimName").Value = saved.bello.purchaseAnimation;
                variables.FindFsmString("PurchaseChatKey").Value = saved.bello.purchaseChat;
                variables.FindFsmString("TalkAnimName").Value = saved.bello.talkAnimation;
                EtgMultiplayerPlugin plugin = Instance;
                tk2dSpriteAnimator previous = plugin.npcShopRecoveryState.npcShopRestoringAnimator;
                plugin.npcShopRecoveryState.npcShopRestoringAnimator = keeper.spriteAnimator;
                try { if (__instance.enabled) __instance.Fsm.SetState("Idlin"); }
                finally { plugin.npcShopRecoveryState.npcShopRestoringAnimator = previous; }
            }
            else if (__instance.enabled
                && Array.Exists(__instance.FsmStates, state => state.Name == "Idle")) __instance.Fsm.SetState("Idle");
            keeper.IsInteractable = saved.interactable;
            keeper.SuppressRoomEnterExitEvents = saved.suppressEvents;
            keeper.ForceNonInteractable = saved.forceNonInteractable;
            NpcShopInteractableTimer.SetValue(keeper, saved.interactableTimer);
        }

        private static void WriteNpcShopPersonal(BinaryWriter writer, NpcShopPersonal saved)
        {
            writer.Write(saved != null);
            if (saved == null) return;
            writer.Write(saved.stealChance); writer.Write(saved.stolen); writer.Write(saved.empty); writer.Write(saved.thief);
            writer.Write(saved.ratKeyPaid); writer.Write(saved.ratSeed);
            writer.Write(saved.beetleChance); writer.Write(saved.beetleUsedChance);
            writer.Write(saved.metBeetle); writer.Write(saved.beetleActive);
        }

        private static NpcShopPersonal ReadNpcShopPersonal(BinaryReader reader)
        {
            if (!ReadCheckpointBool(reader)) return null;
            NpcShopPersonal saved = new NpcShopPersonal { stealChance = reader.ReadSingle(), stolen = reader.ReadInt32(),
                empty = ReadCheckpointBool(reader), thief = ReadCheckpointBool(reader),
                ratKeyPaid = reader.ReadSingle(), ratSeed = reader.ReadInt32(), beetleChance = reader.ReadSingle(),
                beetleUsedChance = reader.ReadSingle(), metBeetle = ReadCheckpointBool(reader), beetleActive = ReadCheckpointBool(reader) };
            RequireRecovery(IsFinite(saved.stealChance) && saved.stealChance >= 0f && saved.stealChance <= 1f
                && saved.stolen >= 0 && IsFinite(saved.ratKeyPaid) && saved.ratKeyPaid >= 0f
                && saved.ratKeyPaid <= 1e12f && saved.ratSeed >= -1
                && IsFinite(saved.beetleChance) && saved.beetleChance >= 0f && saved.beetleChance <= 1f
                && IsFinite(saved.beetleUsedChance) && saved.beetleUsedChance >= 0f
                && saved.beetleUsedChance <= 1e12f, "Invalid personal shop recovery.");
            return saved;
        }

        private static void WriteNpcShopRecovery(BinaryWriter writer, NpcShopRecovery saved, RecoveryPickupRefs refs = null)
        {
            writer.Write(saved != null);
            if (saved == null) return;
            WriteNpcShopPersonal(writer, saved.personal);
            writer.Write((ushort)saved.shops.Count);
            for (int index = 0; index < saved.shops.Count; index++)
            {
                WriteNpcShopState(writer, saved.shops[index], refs);
                WriteNpcShopState(writer, saved.initial[index], refs);
            }
        }

        private static void WriteNpcShopState(BinaryWriter writer, NpcShopState shop, RecoveryPickupRefs refs)
        {
            writer.Write(shop.position.x); writer.Write(shop.position.y); writer.Write(shop.kind); writer.Write(shop.state);
            writer.Write(shop.purchased); writer.Write(shop.stolen); writer.Write(shop.hits); writer.Write(shop.firstTypeCount);
            writer.Write(shop.stealChance); writer.Write(shop.hitTimer); writer.Write(shop.teleportTimer);
            writer.Write(shop.entered); writer.Write(shop.firstTime); writer.Write(shop.caught); writer.Write(shop.preventTeleport);
            writer.Write(shop.interactable); writer.Write(shop.suppressEvents); writer.Write(shop.fsmEnabled);
            writer.Write(shop.bodyEnabled); writer.Write(shop.catActive); writer.Write(shop.talked); writer.Write(shop.presentationOwned);
            writer.Write(shop.fortune); writer.Write(shop.behavior); writer.Write(shop.animator); writer.Write(shop.spriteAnimator);
            writer.Write(shop.spriteHeight); writer.Write(shop.animationPlaying); writer.Write(shop.clipTime);
            writer.Write(shop.forceNonInteractable); writer.Write(shop.interactableTimer);
            WriteCheckpointString(writer, shop.mode, 128);
            WriteCheckpointString(writer, shop.clip, 128); writer.Write(shop.animationFrame);
            writer.Write(shop.bello != null);
            if (shop.bello != null)
            {
                writer.Write(shop.bello.betrayed);
                WriteCheckpointString(writer, shop.bello.idleAnimation, 128);
                WriteCheckpointString(writer, shop.bello.idleChat, 128);
                WriteCheckpointString(writer, shop.bello.idleChatStopper, 128);
                WriteCheckpointString(writer, shop.bello.purchaseAnimation, 128);
                WriteCheckpointString(writer, shop.bello.purchaseChat, 128);
                WriteCheckpointString(writer, shop.bello.talkAnimation, 128);
            }
            writer.Write((ushort)shop.slots.Count);
            foreach (NpcShopSlot slot in shop.slots)
            {
                writer.Write(slot.position.x); writer.Write(slot.position.y);
                writer.Write(refs == null || slot.pickup == -1 ? slot.pickup : refs.WriteId(slot.pickup));
                writer.Write(slot.index);
                writer.Write(slot.price); writer.Write(slot.overridePrice); writer.Write(slot.stealFlag); writer.Write(slot.facing); writer.Write(slot.currency);
                writer.Write(slot.acquired); writer.Write(slot.sign); writer.Write(slot.locked); writer.Write(slot.hasOverride);
                writer.Write(slot.setsFlag); writer.Write(slot.noDiscounts);
            }
        }

        private static NpcShopRecovery ReadNpcShopRecovery(BinaryReader reader, RecoveryPickupRefs refs = null)
        {
            if (!ReadCheckpointBool(reader)) return null;
            NpcShopRecovery saved = new NpcShopRecovery { personal = ReadNpcShopPersonal(reader) };
            int count = reader.ReadUInt16();
            RequireRecovery(saved.personal != null && count <= 128, "Invalid shop recovery count.");
            for (int shopIndex = 0; shopIndex < count; shopIndex++)
            {
                NpcShopState shop = ReadNpcShopState(reader, refs);
                NpcShopState initial = ReadNpcShopState(reader, refs);
                RequireRecovery(initial.kind == shop.kind && initial.position == shop.position
                    && !saved.shops.Exists(value => value.kind == shop.kind && value.position == shop.position),
                    "Invalid shop recovery identity.");
                saved.shops.Add(shop);
                saved.initial.Add(initial);
            }
            return saved;
        }

        private static NpcShopState ReadNpcShopState(BinaryReader reader, RecoveryPickupRefs refs)
        {
            NpcShopState shop = new NpcShopState { position = new Vector2(reader.ReadSingle(), reader.ReadSingle()),
                kind = reader.ReadByte(), state = reader.ReadByte(), purchased = reader.ReadInt32(),
                stolen = reader.ReadInt32(), hits = reader.ReadInt32(), firstTypeCount = reader.ReadInt32(), stealChance = reader.ReadSingle(),
                hitTimer = reader.ReadSingle(), teleportTimer = reader.ReadSingle(), entered = ReadCheckpointBool(reader),
                firstTime = ReadCheckpointBool(reader), caught = ReadCheckpointBool(reader), preventTeleport = ReadCheckpointBool(reader),
                interactable = ReadCheckpointBool(reader), suppressEvents = ReadCheckpointBool(reader), fsmEnabled = ReadCheckpointBool(reader),
                bodyEnabled = ReadCheckpointBool(reader), catActive = ReadCheckpointBool(reader), talked = ReadCheckpointBool(reader),
                presentationOwned = ReadCheckpointBool(reader), fortune = ReadCheckpointBool(reader), behavior = ReadCheckpointBool(reader),
                animator = ReadCheckpointBool(reader), spriteAnimator = ReadCheckpointBool(reader), spriteHeight = reader.ReadSingle(),
                animationPlaying = ReadCheckpointBool(reader), clipTime = reader.ReadSingle(),
                forceNonInteractable = ReadCheckpointBool(reader), interactableTimer = reader.ReadSingle(), mode = ReadCheckpointString(reader, 128),
                clip = ReadCheckpointString(reader, 128), animationFrame = reader.ReadInt32() };
            if (ReadCheckpointBool(reader))
                shop.bello = new NpcShopBelloState { betrayed = ReadCheckpointBool(reader),
                    idleAnimation = ReadCheckpointString(reader, 128), idleChat = ReadCheckpointString(reader, 128),
                    idleChatStopper = ReadCheckpointString(reader, 128), purchaseAnimation = ReadCheckpointString(reader, 128),
                    purchaseChat = ReadCheckpointString(reader, 128), talkAnimation = ReadCheckpointString(reader, 128) };
            RequireRecovery(IsFinite(shop.position.x) && IsFinite(shop.position.y) && shop.position.sqrMagnitude < 1e10f
                && shop.kind <= 8 && shop.kind != 6 && shop.state <= 6 && shop.purchased >= 0 && shop.stolen >= 0 && shop.hits >= 0
                && shop.firstTypeCount >= 0 && shop.firstTypeCount <= 128
                && IsFinite(shop.stealChance) && shop.stealChance >= 0f && shop.stealChance <= 1f
                && IsFinite(shop.hitTimer) && shop.hitTimer >= 0f && IsFinite(shop.teleportTimer) && shop.teleportTimer >= 0f
                && IsFinite(shop.spriteHeight) && IsFinite(shop.clipTime) && shop.clipTime >= 0f && shop.animationFrame >= 0
                && IsFinite(shop.interactableTimer),
                "Invalid shop state.");
            int slots = reader.ReadUInt16();
            RequireRecovery(slots <= 128, "Invalid shop shelf count.");
            HashSet<int> indices = new HashSet<int>();
            HashSet<Vector2> positions = new HashSet<Vector2>();
            for (int slotIndex = 0; slotIndex < slots; slotIndex++)
            {
                NpcShopSlot slot = new NpcShopSlot { position = new Vector2(reader.ReadSingle(), reader.ReadSingle()),
                    pickup = reader.ReadInt32(), index = reader.ReadInt32(), price = reader.ReadInt32(),
                    overridePrice = reader.ReadInt32(), stealFlag = reader.ReadInt32(), facing = reader.ReadByte(), currency = reader.ReadByte(),
                    acquired = ReadCheckpointBool(reader), sign = ReadCheckpointBool(reader), locked = ReadCheckpointBool(reader),
                    hasOverride = ReadCheckpointBool(reader), setsFlag = ReadCheckpointBool(reader), noDiscounts = ReadCheckpointBool(reader) };
                if (refs != null && slot.pickup != -1) slot.pickup = refs.ReadId(slot.pickup);
                RequireRecovery(IsFinite(slot.position.x) && IsFinite(slot.position.y) && slot.position.sqrMagnitude < 1e10f
                    && positions.Add(slot.position) && slot.pickup >= -1 && slot.pickup <= ushort.MaxValue
                    && slot.price >= 0 && (!slot.hasOverride || slot.overridePrice >= 0)
                    && (slot.pickup < 0 ? slot.index == -1 : slot.index >= 0 && slot.index < slots && indices.Add(slot.index))
                    && Enum.IsDefined(typeof(DungeonData.Direction), (int)slot.facing)
                    && slot.currency <= (byte)ShopItemController.ShopCurrencyType.BLANKS
                    && (!slot.setsFlag || Enum.IsDefined(typeof(GungeonFlags), slot.stealFlag)), "Invalid shop shelf.");
                shop.slots.Add(slot);
            }
            for (int index = 0; index < indices.Count; index++) RequireRecovery(indices.Contains(index), "Invalid shop shelf order.");
            return shop;
        }

        static partial void OnNpcShopKeeperReenabled(object obstacle);
    }

    internal sealed class NpcShopBelloState
    {
        public bool betrayed;
        public string idleAnimation, idleChat, idleChatStopper, purchaseAnimation, purchaseChat, talkAnimation;
    }

    internal sealed class NpcShopRestoredFsm : MonoBehaviour
    {
        public PlayMakerFSM target;
        public string mode;
        public bool talked, applied, interactable, suppressEvents, forceNonInteractable;
        public float interactableTimer;
        public NpcShopBelloState bello;
    }
}
