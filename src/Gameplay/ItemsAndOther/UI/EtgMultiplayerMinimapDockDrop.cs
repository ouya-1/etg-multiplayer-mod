using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool minimapDockDropHooksInstalled;

        private static FieldInfo minimapUiActiveField;
        private static FieldInfo minimapUiIsPanningField;
        private static FieldInfo minimapUiSelectedIndexField;
        private static FieldInfo minimapUiDockItemsField;
        private static FieldInfo minimapUiSecondaryDockItemsField;
        private static MethodInfo minimapUiDeselectMethod;
        private static MethodInfo minimapUiArrangeMethod;

        private static bool minimapDockDragging;
        private static bool minimapDockDragMoved;
        private static bool minimapDockSuppressTeleport;
        private static PassiveItem minimapDockDraggedItem;
        private static tk2dSprite minimapDockDraggedSprite;
        private static Vector2 minimapDockDragStartMouse;
        private static Vector3 minimapDockDragOriginLocal;
        private static float minimapDockDragWorldZ;
        private static MinimapUIController minimapDockDragController;

        private void InstallMinimapDockDropHooks(Harmony harmony)
        {
            if (minimapDockDropHooksInstalled || harmony == null) return;
            try
            {
                const BindingFlags instanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                const BindingFlags hookFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                Type controller = typeof(MinimapUIController);

                minimapUiActiveField = AccessTools.Field(controller, "m_active");
                minimapUiIsPanningField = AccessTools.Field(controller, "m_isPanning");
                minimapUiSelectedIndexField = AccessTools.Field(controller, "m_selectedDockItemIndex");
                minimapUiDockItemsField = AccessTools.Field(controller, "dockItems");
                minimapUiSecondaryDockItemsField = AccessTools.Field(controller, "secondaryDockItems");
                minimapUiDeselectMethod = AccessTools.Method(controller, "DeselectDockItem");
                minimapUiArrangeMethod = controller.GetMethod("ArrangeDockItems", instanceFlags, null,
                    new Type[] { typeof(List<Tuple<tk2dSprite, PassiveItem>>), typeof(dfSprite), typeof(int) }, null);

                int patched = 0;
                MethodInfo handlePanels = controller.GetMethod("HandlePanelVisibility", instanceFlags);
                if (handlePanels != null)
                {
                    harmony.Patch(handlePanels, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "MinimapHandlePanelVisibilityPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo selectDock = controller.GetMethod("SelectDockItem", instanceFlags);
                if (selectDock != null)
                {
                    harmony.Patch(selectDock, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "MinimapSelectDockItemPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo updateMethod = controller.GetMethod("Update", instanceFlags);
                if (updateMethod != null)
                {
                    harmony.Patch(updateMethod,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                            "MinimapUpdateDockDragPrefix", hookFlags)),
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                            "MinimapUpdateDockHoverPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo deactivateMethod = controller.GetMethod("Deactivate", instanceFlags);
                if (deactivateMethod != null)
                {
                    harmony.Patch(deactivateMethod, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "MinimapDeactivateDockDragPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo dropSelected = controller.GetMethod("DropSelectedItem", instanceFlags);
                if (dropSelected != null)
                {
                    harmony.Patch(dropSelected, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "MinimapDropSelectedItemPostfix", hookFlags)));
                    patched++;
                }
                LogBoth("Minimap dock drop hooks installed (" + patched + "/5 methods).");
            }
            catch (Exception e)
            {
                LogBoth("Minimap dock drop hooks failed: " + e.Message);
            }
            minimapDockDropHooksInstalled = true;
        }

        private static bool ConsumeMinimapDockTeleportSuppression()
        {
            if (!minimapDockSuppressTeleport) return false;
            minimapDockSuppressTeleport = false;
            return true;
        }

        private static void ClearMinimapDockDragState(bool restoreSpritePosition)
        {
            if (restoreSpritePosition && minimapDockDraggedSprite != null)
                minimapDockDraggedSprite.transform.localPosition = minimapDockDragOriginLocal;
            minimapDockDragging = false;
            minimapDockDragMoved = false;
            minimapDockDraggedItem = null;
            minimapDockDraggedSprite = null;
            minimapDockDragController = null;
        }

        private static bool ContainDockItem(List<Tuple<tk2dSprite, PassiveItem>> items, PassiveItem target)
        {
            if (items == null || target == null) return false;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && items[i].Second == target) return true;
            return false;
        }

        private static float DockTopScreenY(MinimapUIController controller)
        {
            if (controller == null || controller.DockSprite == null || controller.minimapCamera == null) return 0f;
            try
            {
                Vector3[] corners = controller.DockSprite.GetCorners();
                if (corners == null || corners.Length == 0) return 0f;
                float topY = 0f;
                for (int i = 0; i < corners.Length; i++)
                {
                    Vector3 screenPoint = controller.minimapCamera.WorldToScreenPoint(corners[i]);
                    if (screenPoint.y > topY) topY = screenPoint.y;
                }
                return topY;
            }
            catch (Exception)
            {
                return 0f;
            }
        }

        private static void ArrangeDockItemsAfterDrop(MinimapUIController controller)
        {
            if (controller == null || minimapUiArrangeMethod == null || minimapUiDockItemsField == null
                || controller.DockSprite == null) return;
            if (!GameManager.HasInstance || GameManager.Instance == null
                || GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER) return;
            List<Tuple<tk2dSprite, PassiveItem>> items = minimapUiDockItemsField.GetValue(controller)
                as List<Tuple<tk2dSprite, PassiveItem>>;
            if (items == null) return;
            if (items.Count == 0)
            {
                SetControlGroupVisibility(controller.DockPanel, false);
                SetControlGroupVisibility(controller.ItemPanel_PC, false);
                SetControlGroupVisibility(controller.ItemPanel_PC_Foreign, false);
                return;
            }
            minimapUiArrangeMethod.Invoke(controller, new object[] { items, controller.DockSprite, 0 });
        }

        private static void SetControlGroupVisibility(dfControl control, bool visible)
        {
            if (control != null) control.IsVisible = visible;
        }

        private static void MinimapHandlePanelVisibilityPostfix(MinimapUIController __instance)
        {
            if (__instance == null || !Minimap.HasInstance || Minimap.Instance == null) return;
            if (!Minimap.Instance.HeldOpen) return;
            BraveInput input;
            if (!TryGetBraveInput(0, out input)) return;
            if (!MinimapDockDragRules.ShouldShowPcMinimapPanels(false, true, input.IsKeyboardAndMouse())) return;

            List<Tuple<tk2dSprite, PassiveItem>> items = minimapUiDockItemsField != null
                ? minimapUiDockItemsField.GetValue(__instance) as List<Tuple<tk2dSprite, PassiveItem>>
                : null;
            int selectedIndex = minimapUiSelectedIndexField != null
                ? (int)minimapUiSelectedIndexField.GetValue(__instance)
                : -1;
            bool hasDockItems = items != null && items.Count > 0;
            bool hasSelection = hasDockItems && selectedIndex != -1;

            SetControlGroupVisibility(__instance.GrabbyPanel, true);
            bool english = GameManager.Options != null
                && GameManager.Options.CurrentLanguage == StringTableManager.GungeonSupportedLanguages.ENGLISH;
            if (english)
            {
                SetControlGroupVisibility(__instance.ItemPanel_PC, hasSelection);
                SetControlGroupVisibility(__instance.ItemPanel_PC_Foreign, false);
                if (__instance.ItemPanel_PC != null && __instance.ItemPanel_PC.Parent != null)
                    __instance.ItemPanel_PC.Parent.IsInteractive = true;
                if (__instance.ItemPanel_PC_Foreign != null && __instance.ItemPanel_PC_Foreign.Parent != null)
                    __instance.ItemPanel_PC_Foreign.Parent.IsInteractive = false;
            }
            else
            {
                SetControlGroupVisibility(__instance.ItemPanel_PC_Foreign, hasSelection);
                SetControlGroupVisibility(__instance.ItemPanel_PC, false);
                if (__instance.ItemPanel_PC != null && __instance.ItemPanel_PC.Parent != null)
                    __instance.ItemPanel_PC.Parent.IsInteractive = false;
                if (__instance.ItemPanel_PC_Foreign != null && __instance.ItemPanel_PC_Foreign.Parent != null)
                    __instance.ItemPanel_PC_Foreign.Parent.IsInteractive = true;
            }

            if (GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType != GameManager.GameType.COOP_2_PLAYER)
            {
                SetControlGroupVisibility(__instance.CoopDockPanelLeft, false);
                SetControlGroupVisibility(__instance.CoopDockPanelRight, false);
                SetControlGroupVisibility(__instance.DockPanel, hasDockItems);
            }

            SetControlGroupVisibility(__instance.SonyControlsPanel01, false);
            SetControlGroupVisibility(__instance.SonyControlsPanel02, false);
            SetControlGroupVisibility(__instance.SonyControlsPanel01Foreign, false);
            SetControlGroupVisibility(__instance.SonyControlsPanel02Foreign, false);
        }

        private static void MinimapSelectDockItemPostfix(MinimapUIController __instance)
        {
            if (__instance == null || __instance.DropItemButton == null || __instance.DropItemButtonForeign == null) return;
            __instance.DropItemButtonForeign.IsEnabled = __instance.DropItemButton.IsEnabled;
        }

        private static void MinimapUpdateDockDragPrefix(MinimapUIController __instance)
        {
            if (!Input.GetMouseButtonUp(0)) minimapDockSuppressTeleport = false;

            if (__instance == null || minimapUiActiveField == null || minimapUiDockItemsField == null
                || !Minimap.HasInstance || Minimap.Instance == null || !Minimap.Instance.IsFullscreen
                || !GameManager.HasInstance || GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null)
            {
                ClearMinimapDockDragState(true);
                return;
            }

            if (!__instance.m_active || IsMinimapDockTooltipBlocked())
            {
                ClearMinimapDockDragState(true);
                return;
            }

            BraveInput input;
            TryGetBraveInput(0, out input);
            bool mapPressed = input != null && input.ActiveActions != null && input.ActiveActions.MapAction.IsPressed;
            bool kbm = input != null && input.IsKeyboardAndMouse();
            if (!MinimapDockDragRules.ShouldShowPcMinimapPanels(mapPressed, Minimap.Instance.HeldOpen, kbm))
            {
                ClearMinimapDockDragState(true);
                return;
            }

            List<Tuple<tk2dSprite, PassiveItem>> items = __instance.dockItems;
            if (items == null || items.Count == 0)
            {
                ClearMinimapDockDragState(false);
                return;
            }

            if (!minimapDockDragging)
            {
                if (!Input.GetMouseButtonDown(0) || __instance.minimapCamera == null || __instance.DockPanel == null
                    || !Pixelator.HasInstance || Pixelator.Instance == null) return;
                float hitRadius = 20f * Pixelator.Instance.CurrentTileScale / 2f * __instance.DockPanel.PixelsToUnits();
                Vector2 cursorWorld = __instance.minimapCamera.ScreenToWorldPoint(Input.mousePosition).XY();
                for (int i = 0; i < items.Count; i++)
                {
                    Tuple<tk2dSprite, PassiveItem> entry = items[i];
                    if (entry == null || entry.First == null || entry.Second == null) continue;
                    if (Vector2.Distance(entry.First.WorldCenter, cursorWorld) < hitRadius)
                    {
                        minimapDockDragging = true;
                        minimapDockDragMoved = false;
                        minimapDockDraggedItem = entry.Second;
                        minimapDockDraggedSprite = entry.First;
                        minimapDockDragStartMouse = Input.mousePosition;
                        minimapDockDragOriginLocal = entry.First.transform.localPosition;
                        minimapDockDragWorldZ = entry.First.transform.position.z;
                        minimapDockDragController = __instance;
                        break;
                    }
                }
                return;
            }

            if (minimapDockDragController != __instance || minimapDockDraggedItem == null
                || minimapDockDraggedSprite == null || !ContainDockItem(items, minimapDockDraggedItem))
            {
                ClearMinimapDockDragState(false);
                return;
            }

            Vector2 mousePos = Input.mousePosition;
            if (Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))
            {
                if (minimapUiIsPanningField != null) minimapUiIsPanningField.SetValue(__instance, false);
                if (!minimapDockDragMoved && MinimapDockDragRules.HasEnteredDrag(
                    mousePos.x - minimapDockDragStartMouse.x,
                    mousePos.y - minimapDockDragStartMouse.y,
                    Screen.height))
                {
                    minimapDockDragMoved = true;
                }
                if (minimapDockDragMoved && __instance.minimapCamera != null)
                {
                    Vector3 world = __instance.minimapCamera.ScreenToWorldPoint(new Vector3(mousePos.x, mousePos.y, 0f));
                    minimapDockDraggedSprite.transform.position = new Vector3(world.x, world.y, minimapDockDragWorldZ);
                }
                return;
            }

            float dockTopY = DockTopScreenY(__instance);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            PlayerController owner = minimapDockDraggedItem.Owner ?? player;
            EtgMultiplayerPlugin dockPlugin = Instance;
            bool blockedByState = GameManager.Instance.IsPaused
                || IsMinimapDockTooltipBlocked()
                || (dockPlugin != null && (dockPlugin.localDowned || dockPlugin.personalPauseActive))
                || (player != null && (player.IsGhost || player.IsInputOverridden));
            bool canDrop = !blockedByState && player != null && player.passiveItems != null
                && player.passiveItems.Contains(minimapDockDraggedItem)
                && minimapDockDraggedItem.CanActuallyBeDropped(owner);

            MinimapDockDragRules.DragReleaseAction action = MinimapDockDragRules.ResolveDragRelease(
                true, minimapDockDragMoved, minimapDockDragStartMouse.y, mousePos.y,
                dockTopY, Screen.height, canDrop);

            PassiveItem itemToDrop = minimapDockDraggedItem;
            ClearMinimapDockDragState(true);
            if (action != MinimapDockDragRules.DragReleaseAction.None)
            {
                minimapDockSuppressTeleport = true;
                SuppressMinimapDockHoverThisFrame();
            }

            if (action == MinimapDockDragRules.DragReleaseAction.Drop)
            {
                ClearMinimapDockHoverState();
                player.DropPassiveItem(itemToDrop);
                if (!player.passiveItems.Contains(itemToDrop))
                {
                    if (minimapUiDeselectMethod != null) minimapUiDeselectMethod.Invoke(__instance, null);
                    ArrangeDockItemsAfterDrop(__instance);
                }
            }
        }

        private static void MinimapDeactivateDockDragPostfix(MinimapUIController __instance)
        {
            ClearMinimapDockDragState(true);
            ClearMinimapDockHoverState();
            minimapDockSuppressTeleport = false;
        }

        private static void MinimapDropSelectedItemPostfix(MinimapUIController __instance)
        {
            ClearMinimapDockHoverState();
            if (__instance == null || minimapUiActiveField == null) return;
            if (!(bool)minimapUiActiveField.GetValue(__instance)) return;
            ArrangeDockItemsAfterDrop(__instance);
        }

        // Player statistics: instance storage and native/network boundary.
        private readonly PlayerStatsTable statsTable =
            new PlayerStatsTable(MaxPeers, PlayerStatsWire.StatIndexCount);
        // 本机自己那一槽的采集缓冲 / 上一次真正发出去的终值（变化去重的比较对象）。
        internal sealed class StatsLocalState
        {
            public readonly float[] statsScratch = new float[PlayerStatsWire.StatIndexCount];
            public readonly float[] statsLastSent = new float[PlayerStatsWire.StatIndexCount];
            public readonly List<int> statsMirrorScratch = new List<int>();
            public readonly Dictionary<int, float[]> statsSnapshotRows = new Dictionary<int, float[]>();
            public int statsFloor = -1;
            public int[] statsSnapshotSlots = new int[0];
            public float[][] statsSnapshotValues = new float[0][];
            public float statsSendTimer;
            public float statsSnapshotTimer;
            public float statsDiagTimer;
            public float statsDiagRepeatAt;
            public int statsDiagRevision, statsDiagMeterRevision, statsDiagStealthSlots;
            public long statsDiagFaults, statsDiagMeterFaults;
            public bool statsDirty;
            public bool statsBaselineSent;
            public bool hasStatsSnapshot;
            public uint statsSnapshotRevision;
            public long statsReportsSent, statsSendSkipped, statsDedupSkipped, statsAccepted, statsRejected;
            public long statsSlotMismatch, playerStatsSnapshotsSent, statsSnapshotRejected, statsSnapshotsApplied;
            public long statsSelfDrift, statsCollected, statsCollectFailed, statsNonFinite, statsResendsQueued;
        }
        private readonly StatsLocalState statsLocalState = new StatsLocalState();
        private readonly Dictionary<int, Peer> statsReportOwners = new Dictionary<int, Peer>();

        internal struct StatsPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal StatsPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal uint Magic { get { return EtgMultiplayerPlugin.Magic; } }
            internal byte ProtocolRevision { get { return EtgMultiplayerPlugin.ProtocolRevision; } }
            internal StatsLocalState statsLocalState { get { return owner.statsLocalState; } }
            internal PlayerStatsTable statsTable { get { return owner.statsTable; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal byte mySlot { get { return owner.mySlot; } }
            internal bool hosting { get { return owner.hosting; } }
            internal int myFloor { get { return owner.myFloor; } }
            internal int hostFloorCounter { get { return owner.hostFloorCounter; } }
            internal bool verboseLogs { get { return owner.verboseLogs; } }
            internal bool perfReportAlways { get { return owner.perfReportAlways; } }
            internal bool LocalVitalsReady() { return owner.LocalVitalsReady(); }
            internal object TurboModifier(PlayerController player) { return EnemyProjectileTurboModifier.GetValue(player); }
            internal SendResult SendReport(byte[] packet) { return owner.TrySendWorldPacketToPeer(packet, owner.manualPeer); }
            internal void RememberOwner(int slot) { owner.statsReportOwners[slot] = owner.FindPeerBySlot(slot); }
            internal void ClearOwners() { owner.statsReportOwners.Clear(); }
            internal int MeterDiagnosticState(out long faults, out int slots) { return owner.MeterDiagnosticState(out faults, out slots); }
            internal string DescribeMeterAuthority() { return owner.DescribeMeterAuthority(); }
            internal void LogBoth(string line) { owner.LogBoth(line); }
            internal void BroadcastWorldPacket(byte[] packet) { owner.BroadcastWorldPacket(packet); }
        }

        private int LocalStatsSlot()
        { return PlayerStatsReplication.LocalStatsSlot(new StatsPort(this)); }

        private void NoteLocalStatDirty()
        { PlayerStatsReplication.NoteLocalStatDirty(new StatsPort(this)); }

        private bool CollectLocalStatValues(float[] into)
        { return PlayerStatsReplication.CollectLocalStatValues(new StatsPort(this), into); }

        private void TickPlayerStats(float dt)
        { PlayerStatsReplication.TickPlayerStats(new StatsPort(this), dt); }

        private void LogPlayerStatsWindow(float now)
        { PlayerStatsReplication.LogPlayerStatsWindow(new StatsPort(this), now); }

        private byte[] BuildPlayerStatsPacket(int slot, float[] values)
        { return PlayerStatsReplication.BuildPlayerStatsPacket(new StatsPort(this), slot, values); }

        private void AcceptPlayerStats(int slot, byte[] packet)
        { PlayerStatsReplication.AcceptPlayerStats(new StatsPort(this), slot, packet); }

        private byte[] BuildPlayerStatsSnapshot()
        { return PlayerStatsReplication.BuildPlayerStatsSnapshot(new StatsPort(this)); }

        private void BroadcastPlayerStats()
        { PlayerStatsReplication.BroadcastPlayerStats(new StatsPort(this)); }

        private void HandlePlayerStatsSnapshot(byte[] data)
        { PlayerStatsReplication.HandlePlayerStatsSnapshot(new StatsPort(this), data); }

        private string DescribePlayerStatsAuthority()
        { return PlayerStatsReplication.DescribePlayerStatsAuthority(new StatsPort(this)); }

        private void RefreshPlayerStatsFloor()
        { PlayerStatsReplication.RefreshPlayerStatsFloor(new StatsPort(this)); }

        private void ResetPlayerStatsSession()
        { PlayerStatsReplication.ResetPlayerStatsSession(new StatsPort(this)); }

        public byte[] StatsReportForTest(int slot, float[] values)
        { return PlayerStatsReplication.StatsReportForTest(new StatsPort(this), slot, values); }

        public byte[] StatsSnapshotForTest()
        { return PlayerStatsReplication.StatsSnapshotForTest(new StatsPort(this)); }

        public string StatsAuthorityForTest()
        { return PlayerStatsReplication.StatsAuthorityForTest(new StatsPort(this)); }

        public string StatsValuesForTest(int slot)
        { return PlayerStatsReplication.StatsValuesForTest(new StatsPort(this), slot); }
    }
}
