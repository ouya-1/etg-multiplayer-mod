using System;
using System.Collections;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo CrestTextBoxes = AccessTools.Field(typeof(TextBoxManager), "extantTextBoxMap");
        private static readonly FieldInfo CrestOptionsVisible = AccessTools.Field(typeof(GameUIRoot), "m_displayingPlayerConversationOptions");
        private static readonly FieldInfo CrestOptionSelected = AccessTools.Field(typeof(GameUIRoot), "hasSelectedOption");
        private static readonly FieldInfo CrestSelectedResponse = AccessTools.Field(typeof(GameUIRoot), "selectedResponse");
        private static readonly FieldInfo CrestIsOpen = AccessTools.Field(typeof(CrestDoorController), "m_isOpen");
        private static readonly FieldInfo CrestCryo = AccessTools.Field(typeof(CrestDoorController), "m_cryoBool");
        private static readonly PropertyInfo CrestCryoValue = CrestCryo != null
            ? CrestCryo.FieldType.GetProperty("Value") : null;
        private static readonly FieldInfo CrestTransitionTime = AccessTools.Field(typeof(CrestDoorController), "m_transitionTime");
        private static readonly FieldInfo CrestPreviousTransitionTime = AccessTools.Field(typeof(CrestDoorController), "m_previousTransitionTime");
        private static readonly MethodInfo CrestOpen = AccessTools.Method(typeof(CrestDoorController), "Open");
        private CrestConversation crestConversation;
        private long crestConversationId, conversationBarGeneration;
        private int crestConversationErrors;
        private bool crestConversationHooksReady;

        private sealed class CrestConversation
        {
            public CrestDoorController door;
            public PlayerController player;
            public Dungeon dungeon;
            public GameUIRoot ui;
            public Transform talkPoint;
            public object textBox;
            public IEnumerator optionsRoutine;
            public uint epoch;
            public int floor;
            public long barGeneration;
            public string inputKey;
            public bool inputHeld, openingOptions, closed;
        }

        private sealed class CrestOptionsEnumerator : IEnumerator
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly CrestConversation scope;
            private readonly IEnumerator native;
            public CrestOptionsEnumerator(EtgMultiplayerPlugin plugin, CrestConversation scope, IEnumerator native)
            { this.plugin = plugin; this.scope = scope; this.native = native; }
            public object Current { get { return native.Current; } }
            public void Reset() { throw new NotSupportedException(); }
            public bool MoveNext()
            {
                if (scope.closed) return false;
                try { return native.MoveNext(); }
                catch { plugin.CloseCrestConversation(scope); throw; }
            }
        }

        private void InstallCrestConversationHooks(Harmony harmony)
        {
            MethodInfo conversation = AccessTools.Method(typeof(CrestDoorController), "HandleShrineConversation");
            MethodInfo display = AccessTools.Method(typeof(GameUIRoot), "DisplayPlayerConversationOptions",
                new Type[] { typeof(PlayerController), typeof(string[]) });
            MethodInfo response = AccessTools.Method(typeof(GameUIRoot), "HandlePlayerConversationResponse");
            MethodInfo transition = AccessTools.Method(typeof(CrestDoorController), "HandleGoToCathedral",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (conversation == null || display == null || response == null || CrestTextBoxes == null
                || CrestOptionsVisible == null || CrestOptionSelected == null || CrestSelectedResponse == null
                || CrestIsOpen == null || CrestCryo == null || CrestOpen == null || transition == null
                || CrestTransitionTime == null || CrestPreviousTransitionTime == null
                || CrestCryoValue == null || CrestCryoValue.PropertyType != typeof(bool) || !CrestCryoValue.CanRead)
                throw new MissingMemberException("Crest conversation ownership hooks");
            harmony.Patch(transition, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestTransitionPrefix"));
            harmony.Patch(display, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestOptionsOpeningPrefix"));
            harmony.Patch(response, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestOptionsRoutinePostfix"));
            harmony.Patch(conversation, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CrestConversationPrefix"));
            crestConversationHooksReady = true;
        }

        public static bool CrestTransitionPrefix(CrestDoorController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            // Reject client floor selection before native fade/input/save side effects.
            // Cryo is save-and-exit, not floor selection; it retains native session-leave semantics.
            if (!plugin.IsClient)
            {
                PlayerController hostPlayer = __0 != null ? __0.GetComponent<PlayerController>() : null;
                if (hostPlayer != null && hostPlayer.IsGhost)
                {
                    try
                    {
                        if (__instance != null)
                        {
                            CrestTransitionTime.SetValue(__instance, 0f);
                            CrestPreviousTransitionTime.SetValue(__instance, 0f);
                        }
                    }
                    catch (Exception e) { plugin.ReportNpcInteractionError(e); }
                    return false;
                }
                return true;
            }
            try
            {
                object cryo = __instance != null ? CrestCryo.GetValue(__instance) : null;
                if (cryo != null && (bool)CrestCryoValue.GetValue(cryo, null)) return true;
                if (__instance != null)
                {
                    CrestTransitionTime.SetValue(__instance, 0f);
                    CrestPreviousTransitionTime.SetValue(__instance, 0f);
                }
            }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
            return false;
        }

        public static bool CrestConversationPrefix(CrestDoorController __instance, PlayerController interactor,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.crestConversationHooksReady) return true;
            __result = plugin.RunCrestConversation(__instance, interactor);
            return false;
        }

        // Generation advances before native UI work, including a partially failed display.
        // Another successful display on the same root must never be cleaned up by an old lease.
        public static void CrestOptionsOpeningPrefix(GameUIRoot __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance.DisplayingConversationBar) return;
            long generation = ++plugin.conversationBarGeneration;
            CrestConversation scope = plugin.crestConversation;
            if (scope != null && scope.openingOptions && scope.ui == __instance)
                scope.barGeneration = generation;
            plugin.ObserveNpcResponseBarOpening(__instance, generation);
            plugin.ObserveNpcCoopBarOpening(__instance, generation);
        }

        public static void CrestOptionsRoutinePostfix(GameUIRoot __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            CrestConversation scope = plugin != null ? plugin.crestConversation : null;
            if (scope != null && scope.openingOptions && scope.ui == __instance
                && scope.barGeneration == plugin.conversationBarGeneration)
            {
                __result = new CrestOptionsEnumerator(plugin, scope, __result);
                scope.optionsRoutine = __result;
            }
            if (plugin != null)
            {
                plugin.ObserveNpcResponseRoutine(__instance, ref __result);
                plugin.ObserveNpcCoopBarRoutine(__instance, ref __result);
            }
        }

        partial void ObserveNpcResponseBarOpening(GameUIRoot ui, long generation);
        partial void ObserveNpcResponseRoutine(GameUIRoot ui, ref IEnumerator routine);
        partial void ObserveNpcCoopBarOpening(GameUIRoot ui, long generation);
        partial void ObserveNpcCoopBarRoutine(GameUIRoot ui, ref IEnumerator routine);

        private bool CrestConversationValid(CrestConversation scope)
        {
            if (scope.closed || crestConversation != scope || !sessionStarted || scope.epoch != sessionEpoch
                || scope.floor != (IsClient ? myFloor : hostFloorCounter) || !GameManager.HasInstance
                || scope.dungeon == null
                || scope.door == null || !scope.door.isActiveAndEnabled || scope.player == null
                || scope.talkPoint == null || scope.ui == null || !GameUIRoot.HasInstance
                || GameUIRoot.Instance != scope.ui || localDowned || settlementPending || settlementFinalized
                || ClientRecoveryBlocked || CheckpointLocalBlocked) return false;
            GameManager gm = GameManager.Instance;
            return gm.Dungeon == scope.dungeon && !gm.IsLoadingLevel && gm.PrimaryPlayer == scope.player
                && scope.player.healthHaver != null && !scope.player.healthHaver.IsDead && !scope.player.IsGhost;
        }

        private static object CrestTextBoxAt(Transform point)
        {
            IDictionary boxes = CrestTextBoxes.GetValue(null) as IDictionary;
            return boxes != null && boxes.Contains(point) ? boxes[point] : null;
        }

        private static bool CrestConversationOfferingCurrent(PlayerController player, CathedralCrestItem item)
        {
            return player != null && item != null && GameManager.HasInstance
                && GameManager.Instance.PrimaryPlayer == player && player.healthHaver != null
                && player.healthHaver.HasCrest && player.passiveItems != null
                && ReferenceEquals(player.passiveItems.Find(candidate =>
                    candidate != null && candidate.PickupObjectId == item.PickupObjectId), item);
        }

        private IEnumerator RunCrestConversation(CrestDoorController door, PlayerController player)
        {
            // Unity may stop a dungeon coroutine without disposing it. The plugin tick
            // and session teardown also close this same idempotent lease.
            if (crestConversation != null || !GameManager.HasInstance || !GameUIRoot.HasInstance
                || door == null || player == null || door.talkPoint == null) yield break;
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui.DisplayingConversationBar || TextBoxManager.HasTextBox(door.talkPoint)) yield break;
            CrestConversation scope = new CrestConversation {
                door = door, player = player, dungeon = GameManager.Instance.Dungeon, ui = ui,
                talkPoint = door.talkPoint, epoch = sessionEpoch,
                floor = IsClient ? myFloor : hostFloorCounter,
                inputKey = "etgm-crest-conversation-" + (++crestConversationId)
            };
            crestConversation = scope;
            bool accepted = false;
            CathedralCrestItem offering = null;
            try
            {
                if (!CrestConversationValid(scope) || (bool)CrestIsOpen.GetValue(door)) yield break;
                try
                {
                    TextBoxManager.ShowStoneTablet(scope.talkPoint.position, scope.talkPoint, -1f,
                        StringTableManager.GetString(door.displayTextKey));
                }
                finally { scope.textBox = CrestTextBoxAt(scope.talkPoint); }
                scope.inputHeld = true;
                player.SetInputOverride(scope.inputKey);
                yield return null;
                if (!CrestConversationValid(scope)) yield break;
                offering = player.passiveItems == null ? null
                    : player.passiveItems.Find(item => item is CathedralCrestItem) as CathedralCrestItem;
                bool canUse = CrestConversationOfferingCurrent(player, offering);
                bool displayed;
                scope.openingOptions = true;
                try
                {
                    displayed = ui.DisplayPlayerConversationOptions(player, null,
                        StringTableManager.GetString(canUse ? door.acceptOptionKey : door.declineOptionKey),
                        canUse ? StringTableManager.GetString(door.declineOptionKey) : string.Empty);
                }
                finally { scope.openingOptions = false; }
                if (!displayed || scope.barGeneration == 0) yield break;
                int response;
                while (CrestConversationValid(scope) && scope.barGeneration == conversationBarGeneration)
                {
                    if (ui.GetPlayerConversationResponse(out response))
                    {
                        // Eligibility can change while the player is considering a response.
                        accepted = canUse && response == 0 && CrestConversationOfferingCurrent(player, offering)
                            && !(bool)CrestIsOpen.GetValue(door);
                        break;
                    }
                    yield return null;
                }
            }
            finally { CloseCrestConversation(scope); }
            if (accepted && CanUseLocalNpc(player) && sessionEpoch == scope.epoch
                && scope.floor == (IsClient ? myFloor : hostFloorCounter)
                && GameManager.Instance.Dungeon == scope.dungeon && door != null && door.isActiveAndEnabled
                && CrestConversationOfferingCurrent(player, offering) && !(bool)CrestIsOpen.GetValue(door))
                ScheduleCrestDoorOffering(door, player, offering);
        }

        private void CrestCleanup(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                if (crestConversationErrors++ < 8)
                    try { LogBoth("CREST conversation cleanup failed: " + e); } catch { }
            }
        }

        private void CloseCrestConversation(CrestConversation scope)
        {
            if (scope == null || scope.closed) return;
            scope.closed = true;
            if (crestConversation == scope) crestConversation = null;
            if (scope.inputHeld)
                CrestCleanup(delegate { if (scope.player != null) scope.player.ClearInputOverride(scope.inputKey); });
            CrestCleanup(delegate {
                if (scope.talkPoint != null && scope.textBox != null
                    && object.ReferenceEquals(CrestTextBoxAt(scope.talkPoint), scope.textBox))
                    TextBoxManager.ClearTextBox(scope.talkPoint);
            });
            CloseOwnedConversationBar(scope.ui, scope.barGeneration, scope.optionsRoutine);
        }

        private void CloseOwnedConversationBar(GameUIRoot ui, long generation, IEnumerator routine)
        {
            if (ui == null || generation == 0 || generation != conversationBarGeneration) return;
            // Stop only the native coroutine obtained by this display. Restoring the
            // native bar's own override leaves boss/loading/recovery overrides intact.
            if (routine != null)
                CrestBarCleanup(ui, generation, delegate { ui.StopCoroutine(routine); });
            CrestBarCleanup(ui, generation, delegate { CrestSelectedResponse.SetValue(ui, -1); });
            CrestBarCleanup(ui, generation, delegate { CrestOptionSelected.SetValue(ui, true); });
            CrestBarCleanup(ui, generation, delegate { ui.ConversationBar.HideBar(); });
            if (ui.itemControllers != null)
                foreach (GameUIItemController item in ui.itemControllers)
                    CrestBarCleanup(ui, generation, delegate { if (item != null) item.UndimItemSprite(); });
            if (ui.ammoControllers != null)
                foreach (GameUIAmmoController ammo in ui.ammoControllers)
                    CrestBarCleanup(ui, generation, delegate { if (ammo != null) ammo.UndimGunSprite(); });
            CrestBarCleanup(ui, generation, delegate { ui.ToggleLowerPanels(true, false, "conversationBar"); });
            CrestBarCleanup(ui, generation, delegate { CrestOptionsVisible.SetValue(ui, false); });
        }

        private void CrestBarCleanup(GameUIRoot ui, long generation, Action action)
        {
            CrestCleanup(delegate {
                if (ui != null && generation == conversationBarGeneration) action();
            });
        }

        private void TickCrestConversation()
        {
            CrestConversation scope = crestConversation;
            if (scope != null && (!CrestConversationValid(scope)
                || (scope.barGeneration != 0 && scope.barGeneration != conversationBarGeneration)))
                CloseCrestConversation(scope);
        }
    }
}
