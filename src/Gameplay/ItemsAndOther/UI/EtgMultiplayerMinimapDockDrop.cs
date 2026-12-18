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

        // Team HUD: per-plugin owners, existing entry points and native UI adapters.
        private readonly TeamHudPresentation.TeamVitalsLayoutCore teamVitalsLayout = new TeamHudPresentation.TeamVitalsLayoutCore();
        private readonly TeamHudPresentation.HudState hudState = new TeamHudPresentation.HudState();

        private static Camera GameplayCamera()
        {
            if (GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.MainCameraController != null
                && GameManager.Instance.MainCameraController.Camera != null)
                return GameManager.Instance.MainCameraController.Camera;
            return null;
        }

        // Gameplay viewport in IMGUI coordinates (top-left origin, Y downward).
        // Camera.pixelRect is bottom-up, hence the explicit Y flip; when Pixelator
        // attaches a low-res RenderTexture, map normalized camera.rect into Screen space.
        private static Rect CameraHudRect(Camera camera)
        {
            bool normalized = camera != null && camera.targetTexture != null;
            Rect source = camera == null ? default(Rect) : normalized ? camera.rect : camera.pixelRect;
            return TeamHudPresentation.CameraHudRect(source, normalized, Screen.width, Screen.height);
        }

        private Rect HudViewportRect()
        {
            return CameraHudRect(GameplayCamera());
        }

        // Screen-space top-left of the game's rendered area.  GUI coordinates
        // grow downward while Camera.pixelRect is bottom-up, hence the flip.
        private Vector2 HudOrigin()
        {
            Rect viewport = HudViewportRect();
            return new Vector2(viewport.x, viewport.y);
        }

        // World point -> GUI point for the gameplay viewport.  A window whose
        // aspect does not match the render resolution is letterboxed, so the
        // camera's own viewport mapping and IMGUI rect are both needed; raw
        // Screen coordinates put overlays inside the black bars.
        private static bool WorldToHud(Camera camera, Vector3 world, out Vector2 hud)
        {
            hud = Vector2.zero;
            if (camera == null) return false;
            Vector3 viewport = camera.WorldToViewportPoint(world);
            if (viewport.z < 0f) return false;
            return TeamHudPresentation.ViewportToHud(CameraHudRect(camera), viewport, out hud);
        }

        // Steam persona names can be arbitrary length; the team HUD reserves
        // ~76px for the name before the health value, so trim to what fits.
        private static string FitHudLabel(string name)
        {
            return FitHudLabel(name, 11);
        }

        internal static string FitHudLabel(string name, int maxChars)
        { return TeamHudPresentation.FitHudLabel(name, maxChars); }

        internal static Color SlotColor(int slot)
        { return TeamHudPresentation.SlotColor(slot); }

        // 队伍血条**实际**画到的下沿（GUI 坐标，相对屏幕顶）。掉落物信息卡按它定位（用户 2026-09-21：
        // "两个方框上下排列"）；没画过时为 0。
        internal float TeamVitalsBottom()
        {
            return teamVitalsLayout.Bottom;
        }

        // Four-player HUD and cleanup probes look up the old name as a field or getter.
        private float teamVitalsBottom { get { return TeamVitalsBottom(); } }

        // Native controls use tile scaling and animated motion groups. Their
        // actual IMGUI-space bounds include the rows below the hearts too.
        private bool NativeHealthBottom(out float bottom)
        {
            bottom = 0f;
            if (!GameUIRoot.HasInstance) return false;
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null) return false;
            Vector2 origin = HudOrigin();
            float scale = HudScale();
            Rect column = new Rect(origin.x + 12f * scale, origin.y, 160f * scale, Screen.height - origin.y);
            if (ui.heartControllers != null)
                foreach (GameUIHeartController heart in ui.heartControllers)
                    if (heart != null) IncludeNativeHudBottom(heart.GetComponent<dfPanel>(), column, ref bottom);
            if (ui.blankControllers != null)
                foreach (GameUIBlankController blanks in ui.blankControllers)
                    if (blanks != null && blanks.extantBlanks != null)
                        foreach (dfSprite blank in blanks.extantBlanks)
                            IncludeNativeHudBottom(blank, column, ref bottom);
            if (ui.p_playerKeyLabel != null)
                IncludeNativeHudBottom(ui.p_playerKeyLabel.Parent, column, ref bottom);
            if (ui.p_playerCoinLabel != null)
                IncludeNativeHudBottom(ui.p_playerCoinLabel.Parent, column, ref bottom);
            if (ui.p_specialKeySprite != null)
                IncludeNativeHudBottom(ui.p_specialKeySprite.Parent, column, ref bottom);
            return bottom > origin.y;
        }

        private static void IncludeNativeHudBottom(dfControl control, Rect column, ref float bottom)
        {
            if (control == null || !control.IsVisible || !control.enabled
                || !control.gameObject.activeInHierarchy || control.Opacity <= 0f) return;
            TeamHudPresentation.IncludeNativeHudBottom(control.GetScreenRect(), column, ref bottom);
        }

        private float HudScale()
        { return TeamHudPresentation.HudScale(hudState, Screen.height); }

        private void LogPingRows()
        {
            if (!verboseLogs || Time.unscaledTime < hudState.nextPingProbeAt) return;
            hudState.nextPingProbeAt = Time.unscaledTime + 5f;
            int visibleMask = teamVitalsLayout.VisiblePingMask;
            LogBoth("HUD-PING role=" + (IsClient ? "client" : "host")
                + " s0=" + ((visibleMask & 1) != 0 ? hudState.pingRowText[0] : "--")
                + " s1=" + ((visibleMask & 2) != 0 ? hudState.pingRowText[1] : "--")
                + " s2=" + ((visibleMask & 4) != 0 ? hudState.pingRowText[2] : "--")
                + " s3=" + ((visibleMask & 8) != 0 ? hudState.pingRowText[3] : "--")
                + " visible=" + visibleMask + " own=" + mySlot
                + " local[" + PingText(LocalPingMs(0)) + "," + PingText(LocalPingMs(1)) + ","
                + PingText(LocalPingMs(2)) + "," + PingText(LocalPingMs(3)) + "]"
                + " table[" + PingText(DisplayedPingMs(0)) + "," + PingText(DisplayedPingMs(1)) + ","
                + PingText(DisplayedPingMs(2)) + "," + PingText(DisplayedPingMs(3)) + "]"
                + " " + PingChainProbe());
        }

        private static string PingText(float value)
        { return TeamHudPresentation.PingText(value); }

        private bool IsBlockingOverlayUiOpen()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool gamePaused = gm != null && gm.IsPaused;
            bool minimapFullscreen = Minimap.HasInstance && Minimap.Instance != null && Minimap.Instance.IsFullscreen;
            bool ammonomiconOpen = AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening);
            return OverlayGateRules.ShouldSuppressWorldHudOverlay(
                gamePaused, personalPauseActive, minimapFullscreen, ammonomiconOpen);
        }

        private void DrawTeamVitals()
        { TeamHudPresentation.DrawTeamVitals(new TeamHudPort(this)); }

        internal struct TeamHudPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal TeamHudPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal TeamHudPresentation.HudState State { get { return owner.hudState; } }
            internal TeamHudPresentation.TeamVitalsLayoutCore Layout { get { return owner.teamVitalsLayout; } }
            internal bool CanDraw()
            {
                if (!owner.sessionStarted || !GameManager.HasInstance || owner.playerVitals.Count == 0) return false;
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || GameManager.IsBossIntro
                    || gm.IsPaused || owner.settlementVisible || owner.gameOverRequested || !GameUIRoot.HasInstance) return false;
                GameUIRoot ui = GameUIRoot.Instance;
                return ui != null && ui.IsCoreUIVisible() && ui.Manager != null && ui.Manager.enabled
                    && ui.Manager.RenderCamera != null && ui.Manager.RenderCamera.enabled;
            }

            internal float Scale { get { return owner.HudScale(); } }
            internal Rect Viewport { get { return owner.HudViewportRect(); } }
            internal bool NativeHealthBottom(out float bottom) { return owner.NativeHealthBottom(out bottom); }
            internal int ScreenWidth { get { return Screen.width; } }
            internal bool TopRightBadge { get { return owner.versionBadgeTailState.VersionBadgePlacement(owner) == VersionBadge.VersionBadgeTopRight; } }
            internal float BadgeWidth { get { return owner.versionBadgeTailState.Width; } }
            internal float CornerShift { get { return owner.versionBadgeTailState.hudCornerShift; } }
            internal string Dock { get { return owner.cfgTeamHudDock != null ? owner.cfgTeamHudDock.Value : "TopLeft"; } }
            internal float OffsetX { get { return owner.cfgTeamHudOffsetX != null ? owner.cfgTeamHudOffsetX.Value : 0f; } }
            internal float OffsetY { get { return owner.cfgTeamHudOffsetY != null ? owner.cfgTeamHudOffsetY.Value : 0f; } }

            internal bool IsClient { get { return owner.IsClient; } }
            internal int LocalSlot { get { return owner.mySlot; } }
            internal bool HasRemote(int slot) { return owner.remotePlayers.ContainsKey(slot); }
            internal bool HasVitals(int slot) { return owner.playerVitals.ContainsKey(slot); }
            internal bool TryGetVitals(int slot, out float health, out float maximum, out float armor)
            {
                PlayerVitals vitals;
                if (!owner.playerVitals.TryGetValue(slot, out vitals)) { health = maximum = armor = 0f; return false; }
                health = vitals.health;
                maximum = vitals.maximum;
                armor = vitals.armor;
                return true;
            }
            internal string SlotLabel(int slot) { return slotLabels[slot]; }
            internal string DisplayName(int slot) { return owner.DisplayName(slot); }
            internal float DisplayedPingMs(int slot) { return owner.DisplayedPingMs(slot); }
            internal bool IsCoopDown(int slot) { return owner.IsCoopDown(slot); }
            internal bool LockedDifficulty { get { return owner.hasLockedFloorDifficulty; } }
            internal byte PresetId { get { return owner.GetActiveFloorDifficultyRules().PresetId; } }
            internal int ActivePlayerCount { get { return owner.GetActiveFloorPlayerCount(); } }
            internal bool Chinese { get { return UiLanguageIsChinese(); } }
            internal string BlankCapText { get { return owner.GetBlankBossCapHudText(); } }
            internal void LogPingRows() { owner.LogPingRows(); }

            internal void EnsureStyles()
            {
                TeamHudPresentation.HudState hudState = owner.hudState;
                if (hudState.teamNameStyle != null) return;
                float fontScale = hudState.hudScale > 0f ? hudState.hudScale : owner.HudScale();
                hudState.teamNameStyle = new GUIStyle(GUI.skin.label);
                hudState.teamNameStyle.fontSize = Mathf.RoundToInt(12f * fontScale);
                hudState.teamNameStyle.normal.textColor = Color.white;
                hudState.teamValueStyle = new GUIStyle(hudState.teamNameStyle);
                // 用户 2026-09-21：血条数字要与"名字后面的延迟"**同一列对齐**（原先右对齐、贴到 170 太靠右）。
                hudState.teamValueStyle.alignment = TextAnchor.UpperLeft;
                hudState.teamValueStyle.fontSize = Mathf.RoundToInt(11f * fontScale);
                hudState.teamLatencyStyle = new GUIStyle(hudState.teamNameStyle);
                hudState.teamLatencyStyle.fontSize = Mathf.RoundToInt(11f * fontScale);
            }

            internal Color Ink { get { return GUI.color; } set { GUI.color = value; } }
            internal void Label(Rect rect, string text, GUIStyle style) { GUI.Label(rect, text, style); }
            internal void Fill(Rect rect) { GUI.DrawTexture(rect, Texture2D.whiteTexture); }
        }
    }
}
