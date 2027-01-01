using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

// Tab 全屏地图内的「队友装备」切换按钮与临时覆盖层：
//   - 平时不占地图空间，仅在全屏地图顶部居中放一枚紧凑切换按钮（有可交换协同则带蓝点数字角标）；
//   - 点击后在地图中央临时展开半透明队伍装备面板（自己 + 队友分行，枪/主动/被动分区）；
//   - 鼠标悬浮任意装备可查看详情、与谁哪件装备可交换凑协同，并同步高亮面板中对应的配对装备；
//   - 复用同一套 TeamEquipmentSynergyCore 为平时 Tab 底部自己道具栏悬浮卡补充队友协同提示。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly Color TeamEquipSynergyCyan = new Color(0.59607846f, 0.98039216f, 1f, 1f);

        private sealed class TeamEquipmentMemberRowCache
        {
            internal readonly List<int> guns = new List<int>();
            internal readonly List<int> actives = new List<int>();
            internal readonly List<int> passives = new List<int>();
            internal string displayName = "";
            internal string countsText = "";
        }

        private sealed class TeamEquipmentTooltipCache
        {
            internal bool valid;
            internal int ownerSlot = -1;
            internal int pickupId = -1;
            internal int rosterSignature;
            internal bool english;
            internal float scale = -1f;
            internal float tipW = -1f;

            internal string itemName = "";
            internal Color qualityColor = Color.white;
            internal string metaLine = "";
            internal readonly List<string> exchangeTitles = new List<string>();
            internal readonly List<string> exchangeDetails = new List<string>();
            internal readonly List<float> exchangeTitleHeights = new List<float>();
            internal readonly List<float> exchangeDetailHeights = new List<float>();
            internal readonly List<string> activeLines = new List<string>();
            internal readonly List<float> activeLineHeights = new List<float>();
            internal string summaryText = "";

            internal float titleH;
            internal float metaH;
            internal float headerContentH;
            internal float headerBandH;
            internal float bodyH;
            internal float rawTipH;

            internal void Invalidate()
            {
                valid = false;
                ownerSlot = -1;
                pickupId = -1;
            }
        }

        private sealed class TeamEquipmentUiState
        {
            internal bool hooksInstalled;
            internal bool overlayOpen;
            internal bool buttonHovered;
            internal bool suppressUntilMouseUp;
            internal int escapeConsumedFrame = -1;
            internal float lastMaxScrollY;
            internal Vector2 scrollPos;

            internal int cachedRosterSignature;
            internal bool hasCachedAnalysis;
            internal TeamEquipmentPartyAnalysis cachedAnalysis;

            internal AdvancedSynergyEntry[] cachedSynergySource;
            internal int cachedSynergyCount = -1;
            internal int cachedSynergyLangGen = -1;
            internal TeamEquipmentSynergyRule[] cachedSynergyRules;

            internal int hoveredSlot = -1;
            internal int hoveredPickupId = -1;
            internal Rect hoveredTileRect;
            internal readonly HashSet<long> linkedHighlightKeys = new HashSet<long>();

            // Cached top toggle button text & width (rebuilt only on state/lang/scale change)
            internal bool cachedBtnValid;
            internal bool cachedBtnOverlayOpen;
            internal bool cachedBtnEnglish;
            internal int cachedBtnSwapCount = -1;
            internal float cachedBtnScale = -1f;
            internal string cachedBtnLabel = "";
            internal float cachedBtnDesiredWidth;

            // Cached per-member classified lists & identity strings + pre-allocated row height buffer
            internal bool hasMemberRowCache;
            internal int memberRowCacheSignature;
            internal bool memberRowCacheEnglish;
            internal readonly TeamEquipmentMemberRowCache[] memberRowCaches =
                new TeamEquipmentMemberRowCache[MaxPeers + 1];
            internal readonly float[] rowHeightsScratch = new float[MaxPeers + 1];

            // Cached floating hover tooltip layout & text
            internal readonly TeamEquipmentTooltipCache tooltipCache = new TeamEquipmentTooltipCache();

            internal readonly List<TeamEquipmentMember> scratchMembers = new List<TeamEquipmentMember>();
        }

        private readonly TeamEquipmentUiState teamEquipmentUi = new TeamEquipmentUiState();

        private bool IsMinimapTeamEquipmentOverlayOpen()
        {
            return teamEquipmentUi.overlayOpen;
        }

        internal bool TryConsumeMinimapTeamEquipmentEscape()
        {
            return teamEquipmentUi.overlayOpen || teamEquipmentUi.escapeConsumedFrame == Time.frameCount;
        }

        private bool IsMinimapTeamEquipmentBlocked()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || gm.IsPaused) return true;
            if (AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening))
                return true;
            if (personalPauseActive || panelOpen || settlementPending || settlementFinalized || settlementVisible)
                return true;
            return false;
        }

        private void CloseMinimapTeamEquipmentOverlay()
        {
            teamEquipmentUi.overlayOpen = false;
            teamEquipmentUi.buttonHovered = false;
            teamEquipmentUi.hoveredSlot = -1;
            teamEquipmentUi.hoveredPickupId = -1;
            teamEquipmentUi.linkedHighlightKeys.Clear();
            teamEquipmentUi.tooltipCache.Invalidate();
        }

        private void ClearMinimapTeamEquipmentCache()
        {
            CloseMinimapTeamEquipmentOverlay();
            teamEquipmentUi.hasCachedAnalysis = false;
            teamEquipmentUi.cachedAnalysis = null;
            teamEquipmentUi.cachedRosterSignature = 0;
            teamEquipmentUi.cachedSynergySource = null;
            teamEquipmentUi.cachedSynergyCount = -1;
            teamEquipmentUi.cachedSynergyRules = null;
            teamEquipmentUi.cachedBtnValid = false;
            teamEquipmentUi.hasMemberRowCache = false;
        }

        private void InstallMinimapTeamEquipmentHooks(Harmony harmony)
        {
            if (teamEquipmentUi.hooksInstalled || harmony == null) return;
            const BindingFlags instanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            const BindingFlags hookFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            MethodInfo updateMethod = typeof(MinimapUIController).GetMethod("Update", instanceFlags);
            if (updateMethod != null)
            {
                HarmonyMethod prefix = new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MinimapTeamEquipmentUpdatePrefix", hookFlags));
                prefix.priority = Priority.High;
                harmony.Patch(updateMethod, prefix: prefix);
            }

            MethodInfo deactivateMethod = typeof(MinimapUIController).GetMethod("Deactivate", instanceFlags);
            if (deactivateMethod != null)
            {
                harmony.Patch(deactivateMethod, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MinimapTeamEquipmentDeactivatePostfix", hookFlags)));
            }

            teamEquipmentUi.hooksInstalled = true;
        }

        private static Vector2 CurrentTeamEquipmentMouseGuiPos()
        {
            Vector3 mp = Input.mousePosition;
            return new Vector2(mp.x, Screen.height - mp.y);
        }

        private void ComputeTeamEquipmentLayoutRects(
            float scale,
            out Rect buttonRect,
            out Rect panelRect,
            out Rect closeRect)
        {
            float desiredBtnW = teamEquipmentUi.cachedBtnValid && Mathf.Abs(teamEquipmentUi.cachedBtnScale - scale) <= 0.001f
                ? teamEquipmentUi.cachedBtnDesiredWidth
                : 156f * scale;
            float btnX, btnY, btnW, btnH;
            TeamEquipmentSynergyCore.ComputeTopButtonBounds(Screen.width, Screen.height, scale, desiredBtnW,
                out btnX, out btnY, out btnW, out btnH);
            buttonRect = new Rect(btnX, btnY, btnW, btnH);

            float panelX, panelY, panelW, panelH;
            TeamEquipmentSynergyCore.ComputeOverlayPanelBounds(
                Screen.width, Screen.height, scale, buttonRect.yMax,
                out panelX, out panelY, out panelW, out panelH);
            panelRect = new Rect(panelX, panelY, panelW, panelH);

            float pad = 12f * scale;
            float headerH = 34f * scale;
            closeRect = new Rect(panelRect.xMax - pad - 24f * scale,
                panelRect.y + (headerH - 22f * scale) * 0.5f,
                24f * scale, 22f * scale);
        }

        private static bool MinimapTeamEquipmentUpdatePrefix(MinimapUIController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;

            if (!plugin.ShouldShowMinimapTeamEquipmentUi())
            {
                if (plugin.teamEquipmentUi.overlayOpen) plugin.CloseMinimapTeamEquipmentOverlay();
                plugin.teamEquipmentUi.suppressUntilMouseUp = false;
                return true;
            }

            float scale = plugin.HudScale();
            Rect buttonRect, panelRect, closeRect;
            plugin.ComputeTeamEquipmentLayoutRects(scale, out buttonRect, out panelRect, out closeRect);
            Vector2 mouseGui = CurrentTeamEquipmentMouseGuiPos();
            bool overButton = buttonRect.Contains(mouseGui);
            plugin.teamEquipmentUi.buttonHovered = overButton;

            if (plugin.teamEquipmentUi.overlayOpen)
            {
                if (minimapUiIsPanningField != null) minimapUiIsPanningField.SetValue(__instance, false);
                ClearMinimapDockHoverState();
                plugin.ClearHoveredTeammateTeleport();

                // Pressing Tab or Esc while overlay is open closes both the overlay and the fullscreen map.
                BraveInput primaryInput;
                TryGetBraveInput(0, out primaryInput);
                GungeonActions actions = primaryInput != null ? primaryInput.ActiveActions : null;
                bool closeByKey = (actions != null && (actions.MapAction.WasPressed || actions.PauseAction.WasPressed))
                    || Input.GetKeyDown(KeyCode.Escape);
                if (closeByKey)
                {
                    if (actions != null)
                    {
                        actions.MapAction.Suppress();
                        actions.PauseAction.Suppress();
                    }
                    plugin.teamEquipmentUi.escapeConsumedFrame = Time.frameCount;
                    plugin.CloseMinimapTeamEquipmentOverlay();
                    plugin.teamEquipmentUi.suppressUntilMouseUp = false;
                    if (Minimap.HasInstance && Minimap.Instance != null)
                        Minimap.Instance.ToggleMinimap(false);
                    return false;
                }

                // Handle scroll wheel inside the overlay instead of zooming the underlying minimap.
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (wheel != 0f && plugin.teamEquipmentUi.lastMaxScrollY > 0f)
                {
                    plugin.teamEquipmentUi.scrollPos.y = Mathf.Clamp(
                        plugin.teamEquipmentUi.scrollPos.y - wheel * 240f * scale,
                        0f, plugin.teamEquipmentUi.lastMaxScrollY);
                }

                // Handle left click directly in Update (aligned with GameCursorController & MinimapUIController).
                if (Input.GetMouseButtonDown(0))
                {
                    bool clickClose = overButton || closeRect.Contains(mouseGui) || !panelRect.Contains(mouseGui);
                    if (clickClose)
                    {
                        plugin.CloseMinimapTeamEquipmentOverlay();
                        plugin.teamEquipmentUi.suppressUntilMouseUp = true;
                    }
                    BraveInput.ConsumeAllAcrossInstances(GungeonActions.GungeonActionType.Shoot);
                }
                else if (plugin.teamEquipmentUi.suppressUntilMouseUp && !Input.GetMouseButton(0))
                {
                    plugin.teamEquipmentUi.suppressUntilMouseUp = false;
                }

                return false;
            }

            // Swallow the MouseUp of a click that just closed the overlay so native map doesn't teleport.
            if (plugin.teamEquipmentUi.suppressUntilMouseUp)
            {
                if (minimapUiIsPanningField != null) minimapUiIsPanningField.SetValue(__instance, false);
                if (Input.GetMouseButtonUp(0) || !Input.GetMouseButton(0))
                    plugin.teamEquipmentUi.suppressUntilMouseUp = false;
                return false;
            }

            // Handle clicking the top "Team Gear" button directly in Update so holding Tab never blocks it.
            if (overButton && Input.GetMouseButtonDown(0))
            {
                plugin.teamEquipmentUi.overlayOpen = true;
                plugin.teamEquipmentUi.suppressUntilMouseUp = true;
                plugin.teamEquipmentUi.hoveredSlot = -1;
                plugin.teamEquipmentUi.hoveredPickupId = -1;
                plugin.teamEquipmentUi.linkedHighlightKeys.Clear();
                plugin.teamEquipmentUi.tooltipCache.Invalidate();
                ClearMinimapDockHoverState();
                plugin.ClearHoveredTeammateTeleport();
                if (Minimap.HasInstance && Minimap.Instance != null)
                    Minimap.Instance.HeldOpen = true;
                if (minimapUiIsPanningField != null) minimapUiIsPanningField.SetValue(__instance, false);
                BraveInput.ConsumeAllAcrossInstances(GungeonActions.GungeonActionType.Shoot);
                return false;
            }

            return true;
        }

        private static void MinimapTeamEquipmentDeactivatePostfix(MinimapUIController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.CloseMinimapTeamEquipmentOverlay();
        }

        private int LocalTeamEquipmentSlot()
        {
            return IsClient ? mySlot : 0;
        }

        private bool HasConnectedTeammateForEquipment()
        {
            if (!sessionStarted) return false;
            int localSlot = LocalTeamEquipmentSlot();
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot) continue;
                if (remotePlayers.ContainsKey(slot) || playerVitals.ContainsKey(slot))
                    return true;
            }
            return false;
        }

        private bool ShouldShowMinimapTeamEquipmentUi()
        {
            if (!HasConnectedTeammateForEquipment()) return false;
            if (!Minimap.HasInstance || Minimap.Instance == null || !Minimap.Instance.IsFullscreen) return false;
            if (!GameManager.HasInstance || GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null) return false;
            if (IsMinimapTeamEquipmentBlocked()) return false;

            BraveInput input;
            TryGetBraveInput(0, out input);
            bool mapPressed = input != null && input.ActiveActions != null && input.ActiveActions.MapAction.IsPressed;
            bool kbm = input != null && input.IsKeyboardAndMouse();
            return MinimapDockDragRules.ShouldShowPcMinimapPanels(mapPressed, Minimap.Instance.HeldOpen, kbm);
        }

        private int ComputeTeamEquipmentRosterSignature()
        {
            if (!sessionStarted) return 0;
            int localSlot = LocalTeamEquipmentSlot();
            int sig = 17;
            unchecked
            {
                sig = sig * 31 + localSlot;
                sig = sig * 31 + DropInfoTextGeneration;

                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController primary = gm != null ? gm.PrimaryPlayer : null;
                if (primary != null)
                {
                    sig = sig * 31 + (primary.EverHadMap ? 1 : 0);
                    if (primary.inventory != null && primary.inventory.AllGuns != null)
                    {
                        List<Gun> guns = primary.inventory.AllGuns;
                        sig = sig * 31 + guns.Count;
                        for (int i = 0; i < guns.Count; i++)
                            if (guns[i] != null) sig = sig * 31 + guns[i].PickupObjectId;
                    }
                    if (primary.activeItems != null)
                    {
                        sig = sig * 31 + primary.activeItems.Count;
                        for (int i = 0; i < primary.activeItems.Count; i++)
                            if (primary.activeItems[i] != null) sig = sig * 31 + primary.activeItems[i].PickupObjectId;
                    }
                    if (primary.passiveItems != null)
                    {
                        sig = sig * 31 + primary.passiveItems.Count;
                        for (int i = 0; i < primary.passiveItems.Count; i++)
                            if (primary.passiveItems[i] != null) sig = sig * 31 + primary.passiveItems[i].PickupObjectId;
                    }
                }

                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    if (slot == localSlot) continue;
                    bool present = remotePlayers.ContainsKey(slot) || playerVitals.ContainsKey(slot);
                    if (!present) continue;
                    sig = sig * 31 + (slot + 100);
                    sig = sig * 31 + (IsCoopDown(slot) ? 1 : 0);
                    PlayerVitals vitals;
                    if (playerVitals.TryGetValue(slot, out vitals) && vitals != null)
                    {
                        sig = sig * 31 + unchecked((int)vitals.equipmentRevision);
                        sig = sig * 31 + (vitals.equipText != null ? vitals.equipText.Length : 0);
                    }
                }
            }
            return sig;
        }

        private TeamEquipmentSynergyRule[] EnsureTeamEquipmentSynergyRules()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            AdvancedSynergyDatabase db = gm != null ? gm.SynergyManager : null;
            AdvancedSynergyEntry[] entries = db != null ? db.synergies : null;
            if (entries == null || entries.Length == 0) return null;

            if (teamEquipmentUi.cachedSynergyRules != null
                && ReferenceEquals(teamEquipmentUi.cachedSynergySource, entries)
                && teamEquipmentUi.cachedSynergyCount == entries.Length
                && teamEquipmentUi.cachedSynergyLangGen == DropInfoTextGeneration)
            {
                return teamEquipmentUi.cachedSynergyRules;
            }

            List<TeamEquipmentSynergyRule> built = new List<TeamEquipmentSynergyRule>(entries.Length);
            for (int i = 0; i < entries.Length; i++)
            {
                AdvancedSynergyEntry entry = entries[i];
                if (entry == null) continue;
                if (entry.ActivationStatus == SynergyEntry.SynergyActivation.INACTIVE
                    || entry.ActivationStatus == SynergyEntry.SynergyActivation.DEMO)
                    continue;

                string name = ResolveTeamEquipmentSynergyName(entry.NameKey);
                TeamEquipmentSynergyRule rule = new TeamEquipmentSynergyRule
                {
                    SynergyIndex = i,
                    Name = name,
                    MandatoryGunIds = CopyIdList(entry.MandatoryGunIDs),
                    MandatoryItemIds = CopyIdList(entry.MandatoryItemIDs),
                    OptionalGunIds = CopyIdList(entry.OptionalGunIDs),
                    OptionalItemIds = CopyIdList(entry.OptionalItemIDs),
                    NumberObjectsRequired = entry.NumberObjectsRequired,
                    RequiresAtLeastOneGunAndOneItem = entry.RequiresAtLeastOneGunAndOneItem,
                    IgnoreLichEyeBullets = entry.IgnoreLichEyeBullets
                };
                built.Add(rule);
            }

            teamEquipmentUi.cachedSynergySource = entries;
            teamEquipmentUi.cachedSynergyCount = entries.Length;
            teamEquipmentUi.cachedSynergyLangGen = DropInfoTextGeneration;
            teamEquipmentUi.cachedSynergyRules = built.ToArray();
            return teamEquipmentUi.cachedSynergyRules;
        }

        private static int[] CopyIdList(List<int> list)
        {
            if (list == null || list.Count == 0) return TeamEquipmentSynergyRule.EmptyIds;
            int[] arr = new int[list.Count];
            for (int i = 0; i < list.Count; i++) arr[i] = list[i];
            return arr;
        }

        private static string ResolveTeamEquipmentSynergyName(string nameKey)
        {
            if (string.IsNullOrEmpty(nameKey)) return "";
            try
            {
                string localized = StringTableManager.GetSynergyString(nameKey, 0);
                if (!string.IsNullOrEmpty(localized) && localized[0] != '#') return localized;
            }
            catch (Exception) { }
            return "";
        }

        private TeamEquipmentPartyAnalysis EnsureTeamEquipmentAnalysis()
        {
            int signature = ComputeTeamEquipmentRosterSignature();
            if (teamEquipmentUi.hasCachedAnalysis && teamEquipmentUi.cachedRosterSignature == signature
                && teamEquipmentUi.cachedAnalysis != null)
            {
                return teamEquipmentUi.cachedAnalysis;
            }

            List<TeamEquipmentMember> members = teamEquipmentUi.scratchMembers;
            members.Clear();

            int localSlot = LocalTeamEquipmentSlot();
            TeamEquipmentMember localMember = BuildLocalTeamEquipmentMember(localSlot);
            if (localMember != null) members.Add(localMember);

            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot) continue;
                if (!remotePlayers.ContainsKey(slot) && !playerVitals.ContainsKey(slot)) continue;
                TeamEquipmentMember remoteMember = BuildRemoteTeamEquipmentMember(slot);
                if (remoteMember != null) members.Add(remoteMember);
            }

            TeamEquipmentSynergyRule[] rules = EnsureTeamEquipmentSynergyRules();
            teamEquipmentUi.cachedAnalysis = TeamEquipmentSynergyCore.Analyze(members, rules, GlobalItemIds.Map);
            teamEquipmentUi.cachedRosterSignature = signature;
            teamEquipmentUi.hasCachedAnalysis = true;
            return teamEquipmentUi.cachedAnalysis;
        }

        private TeamEquipmentMember BuildLocalTeamEquipmentMember(int localSlot)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null) return null;

            TeamEquipmentMember member = new TeamEquipmentMember
            {
                Slot = localSlot,
                DisplayName = DisplayName(localSlot),
                IsLocal = true,
                IsDowned = localDowned || player.IsGhost,
                EverHadMap = player.EverHadMap
            };

            if (player.inventory != null && player.inventory.AllGuns != null)
            {
                List<Gun> guns = player.inventory.AllGuns;
                for (int i = 0; i < guns.Count; i++)
                {
                    Gun gun = guns[i];
                    if (gun == null || gun.PickupObjectId <= 0) continue;
                    if (member.ItemIdSet.Add(gun.PickupObjectId))
                        member.ItemIds.Add(gun.PickupObjectId);
                    if (!CanLocalGunBeDropped(gun, player))
                        member.UndroppableIds.Add(gun.PickupObjectId);
                }
            }
            if (player.activeItems != null)
            {
                for (int i = 0; i < player.activeItems.Count; i++)
                {
                    PlayerItem active = player.activeItems[i];
                    if (active == null || active.PickupObjectId <= 0) continue;
                    if (member.ItemIdSet.Add(active.PickupObjectId))
                        member.ItemIds.Add(active.PickupObjectId);
                    if (!CanLocalActiveBeDropped(active, player))
                        member.UndroppableIds.Add(active.PickupObjectId);
                }
            }
            if (player.passiveItems != null)
            {
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    PassiveItem passive = player.passiveItems[i];
                    if (passive == null || passive.PickupObjectId <= 0) continue;
                    if (passive is SynergyCompletionItem) member.HasSynergyCompletionItem = true;
                    if (member.ItemIdSet.Add(passive.PickupObjectId))
                        member.ItemIds.Add(passive.PickupObjectId);
                    if (!CanLocalPassiveBeDropped(passive, player))
                        member.UndroppableIds.Add(passive.PickupObjectId);
                }
            }
            return member;
        }

        private TeamEquipmentMember BuildRemoteTeamEquipmentMember(int slot)
        {
            TeamEquipmentMember member = new TeamEquipmentMember
            {
                Slot = slot,
                DisplayName = DisplayName(slot),
                IsLocal = false,
                IsDowned = IsCoopDown(slot)
            };

            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null && !string.IsNullOrEmpty(vitals.equipText))
            {
                TeamEquipmentSynergyCore.ParseEquipmentIds(vitals.equipText, member.ItemIds, member.ItemIdSet);
                for (int i = 0; i < member.ItemIds.Count; i++)
                {
                    int id = member.ItemIds[i];
                    PickupObject prefab = SafeGetPickupPrefab(id);
                    if (prefab == null) continue;
                    if (prefab is SynergyCompletionItem) member.HasSynergyCompletionItem = true;
                    if (IsPrefabUndroppable(prefab)) member.UndroppableIds.Add(id);
                }
            }
            return member;
        }

        private static PickupObject SafeGetPickupPrefab(int pickupId)
        {
            if (pickupId <= 0) return null;
            try { return PickupObjectDatabase.GetById(pickupId); }
            catch (Exception) { return null; }
        }

        private static bool CanLocalGunBeDropped(Gun gun, PlayerController owner)
        {
            if (gun == null) return false;
            try { return gun.CanActuallyBeDropped(owner); }
            catch (Exception) { return !gun.InfiniteAmmo; }
        }

        private static bool CanLocalActiveBeDropped(PlayerItem active, PlayerController owner)
        {
            if (active == null) return false;
            try { return active.CanBeDropped; }
            catch (Exception) { return true; }
        }

        private static bool CanLocalPassiveBeDropped(PassiveItem passive, PlayerController owner)
        {
            if (passive == null) return false;
            try { return passive.CanActuallyBeDropped(owner); }
            catch (Exception) { return passive.CanBeDropped; }
        }

        private static bool IsPrefabUndroppable(PickupObject prefab)
        {
            if (prefab == null) return false;
            Gun gun = prefab as Gun;
            if (gun != null) return !gun.CanBeDropped;
            PassiveItem passive = prefab as PassiveItem;
            if (passive != null) return !passive.CanBeDropped;
            PlayerItem active = prefab as PlayerItem;
            if (active != null) return !active.CanBeDropped;
            return false;
        }

        // ---------- Dock Tooltip Teammate Synergy Injection ----------

        private void InjectTeammateSynergiesIntoDockTooltip(
            PassiveItem item,
            PlayerController owner,
            bool canDrop,
            DropInfoVisualModel visual)
        {
            if (item == null || visual == null || !HasConnectedTeammateForEquipment()) return;
            TeamEquipmentPartyAnalysis party = EnsureTeamEquipmentAnalysis();
            if (party == null) return;

            int localSlot = LocalTeamEquipmentSlot();
            TeamEquipmentItemAnalysis analysis = party.Find(localSlot, item.PickupObjectId);
            if (analysis == null || analysis.ExchangeMatches.Count == 0) return;

            int actionableCount = 0;
            for (int i = 0; i < analysis.ExchangeMatches.Count; i++)
                if (analysis.ExchangeMatches[i].IsActionable) actionableCount++;
            if (actionableCount == 0) return;

            bool english = DropInfoIsEnglish();
            DropInfoBadge teamBadge = new DropInfoBadge();
            teamBadge.text = actionableCount > 1
                ? (english ? "Team Synergy x" + actionableCount : "可与队友协同 ×" + actionableCount)
                : (english ? "Team Synergy" : "可与队友协同");
            teamBadge.tone = DropInfoBadgeTone.Accent;
            visual.badges.Add(teamBadge);

            // Insert teammate exchange synergies right after already-active synergies,
            // upgrading matching inactive synergy entries in-place so they are not duplicated.
            int insertAt = 0;
            while (insertAt < visual.synergies.Count && visual.synergies[insertAt].active)
                insertAt++;

            int added = 0;
            for (int i = 0; i < analysis.ExchangeMatches.Count && added < 3; i++)
            {
                TeamEquipmentExchangeMatch match = analysis.ExchangeMatches[i];
                if (!match.IsActionable) continue;

                string synName = !string.IsNullOrEmpty(match.SynergyName)
                    ? match.SynergyName
                    : (english ? "Synergy" : "协同");
                string detail = FormatTeamEquipmentExchangeDetail(match, true, english);

                // Remove duplicate unactivated entry with same synergy name if present.
                for (int j = visual.synergies.Count - 1; j >= insertAt; j--)
                {
                    DropInfoSynergyItem existing = visual.synergies[j];
                    if (!existing.active && !existing.IsTeammateExchange
                        && string.Equals(existing.name, synName, StringComparison.OrdinalIgnoreCase))
                    {
                        visual.synergies.RemoveAt(j);
                    }
                }

                DropInfoSynergyItem exchangeItem = new DropInfoSynergyItem();
                exchangeItem.name = synName;
                exchangeItem.needs = detail;
                exchangeItem.active = false;
                exchangeItem.teammateBadge = english ? "Swap" : "可交换";
                visual.synergies.Insert(insertAt + added, exchangeItem);
                added++;
            }
        }

        // ---------- Ground Drop Info Panel Teammate Synergy Injection ----------

        private void InjectTeammateSynergiesIntoGroundDropInfo(
            PickupObject pickup,
            DropInfoVisualModel visual)
        {
            if (pickup == null || visual == null || !HasConnectedTeammateForEquipment()) return;
            TeamEquipmentPartyAnalysis party = EnsureTeamEquipmentAnalysis();
            TeamEquipmentSynergyRule[] rules = EnsureTeamEquipmentSynergyRules();
            if (party == null || rules == null) return;

            List<TeamEquipmentExchangeMatch> matches = TeamEquipmentSynergyCore.FindGroundPickupSynergies(
                pickup.PickupObjectId, party.Members, rules, GlobalItemIds.Map);
            if (matches == null || matches.Count == 0) return;

            bool english = DropInfoIsEnglish();
            DropInfoBadge teamBadge = new DropInfoBadge();
            teamBadge.text = matches.Count > 1
                ? (english ? "Teammate Synergy x" + matches.Count : "队友可协同 ×" + matches.Count)
                : (english ? "Teammate Synergy" : "队友可协同");
            teamBadge.tone = DropInfoBadgeTone.Accent;
            visual.badges.Add(teamBadge);

            int insertAt = 0;
            while (insertAt < visual.synergies.Count && visual.synergies[insertAt].active)
                insertAt++;

            int added = 0;
            for (int i = 0; i < matches.Count && added < 3; i++)
            {
                TeamEquipmentExchangeMatch match = matches[i];
                string synName = !string.IsNullOrEmpty(match.SynergyName)
                    ? match.SynergyName
                    : (english ? "Synergy" : "协同");
                string partnerLabel = string.IsNullOrEmpty(match.PartnerName)
                    ? ("P" + (match.PartnerSlot + 1))
                    : match.PartnerName;
                string partnerItems = FormatPickupIdList(match.PartnerItemIds, 2);
                string detail = english
                    ? ("Give to " + partnerLabel + " to pair with " + partnerItems)
                    : ("给 " + partnerLabel + " 可与其 " + partnerItems + " 凑齐协同");

                for (int j = visual.synergies.Count - 1; j >= insertAt; j--)
                {
                    DropInfoSynergyItem existing = visual.synergies[j];
                    if (!existing.active && !existing.IsTeammateExchange
                        && string.Equals(existing.name, synName, StringComparison.OrdinalIgnoreCase))
                    {
                        visual.synergies.RemoveAt(j);
                    }
                }

                DropInfoSynergyItem exchangeItem = new DropInfoSynergyItem();
                exchangeItem.name = synName;
                exchangeItem.needs = detail;
                exchangeItem.active = false;
                exchangeItem.teammateBadge = english ? "Teammate" : "队友可凑";
                visual.synergies.Insert(insertAt + added, exchangeItem);
                added++;
            }
        }

        private string FormatTeamEquipmentExchangeDetail(
            TeamEquipmentExchangeMatch match,
            bool ownerIsLocal,
            bool english)
        {
            string partnerItems = FormatPickupIdList(match.PartnerItemIds, 2);
            string partnerLabel = string.IsNullOrEmpty(match.PartnerName)
                ? ("P" + (match.PartnerSlot + 1))
                : match.PartnerName;
            if (match.PartnerSlot == LocalTeamEquipmentSlot())
                partnerLabel = english ? "You" : "你";

            string directionHint;
            switch (match.Direction)
            {
                case TeamEquipmentExchangeDirection.Either:
                    directionHint = english ? "either can drop" : "双方皆可丢出";
                    break;
                case TeamEquipmentExchangeDirection.GiveToPartner:
                    directionHint = ownerIsLocal
                        ? (english ? "drop to teammate" : "建议你丢给对方")
                        : (english ? "ask teammate to drop" : "建议对方丢出");
                    break;
                case TeamEquipmentExchangeDirection.ReceiveFromPartner:
                    directionHint = ownerIsLocal
                        ? (english ? "ask teammate to drop" : "建议对方丢给你")
                        : (english ? "drop your item" : "建议你丢给对方");
                    break;
                default:
                    directionHint = english ? "both undroppable" : "双方均不可丢弃";
                    break;
            }

            if (english)
                return "Pairs with " + partnerLabel + "'s " + partnerItems + " (" + directionHint + ")";
            return "与 " + partnerLabel + " 的 " + partnerItems + " 配对（" + directionHint + "）";
        }

        private static string FormatPickupIdList(List<int> ids, int maxNames)
        {
            if (ids == null || ids.Count == 0) return "?";
            StringBuilder sb = new StringBuilder();
            int shown = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                PickupObject prefab = SafeGetPickupPrefab(ids[i]);
                string name = prefab != null ? DropInfoName(prefab) : ("#" + ids[i]);
                if (string.IsNullOrEmpty(name)) continue;
                if (shown >= maxNames) { sb.Append(" …"); break; }
                if (shown > 0) sb.Append(" + ");
                sb.Append(name);
                shown++;
            }
            return sb.Length > 0 ? sb.ToString() : "?";
        }

        // ---------- Main OnGUI Entry Point ----------

        private void DrawMinimapTeamEquipmentUi()
        {
            if (!ShouldShowMinimapTeamEquipmentUi())
            {
                if (teamEquipmentUi.overlayOpen) CloseMinimapTeamEquipmentOverlay();
                teamEquipmentUi.buttonHovered = false;
                return;
            }

            Event ev = Event.current;
            if (ev == null) return;

            float scale = HudScale();
            EnsureDropInfoStyles(scale);
            TeamEquipmentPartyAnalysis party = EnsureTeamEquipmentAnalysis();
            if (party == null || party.Members.Count <= 1)
            {
                if (teamEquipmentUi.overlayOpen) CloseMinimapTeamEquipmentOverlay();
                teamEquipmentUi.buttonHovered = false;
                return;
            }

            bool english = DropInfoIsEnglish();
            int swapCount = party.TotalActionableSynergyPairs;
            GUIStyle btnTextStyle = UiTheme.Text(Mathf.RoundToInt(13f * scale), TextAnchor.MiddleCenter, true);
            if (!teamEquipmentUi.cachedBtnValid
                || teamEquipmentUi.cachedBtnOverlayOpen != teamEquipmentUi.overlayOpen
                || teamEquipmentUi.cachedBtnEnglish != english
                || teamEquipmentUi.cachedBtnSwapCount != swapCount
                || Mathf.Abs(teamEquipmentUi.cachedBtnScale - scale) > 0.001f)
            {
                string label = teamEquipmentUi.overlayOpen
                    ? (english ? "Back to Map" : "返回地图")
                    : (swapCount > 0
                        ? (english ? "Team Gear · " + swapCount : "队友装备 · " + swapCount)
                        : (english ? "Team Gear" : "队友装备"));
                teamEquipmentUi.cachedBtnLabel = label;
                teamEquipmentUi.cachedBtnDesiredWidth = Mathf.Max(136f * scale, MeasureDropInfoWidth(btnTextStyle, label) + 30f * scale);
                teamEquipmentUi.cachedBtnOverlayOpen = teamEquipmentUi.overlayOpen;
                teamEquipmentUi.cachedBtnEnglish = english;
                teamEquipmentUi.cachedBtnSwapCount = swapCount;
                teamEquipmentUi.cachedBtnScale = scale;
                teamEquipmentUi.cachedBtnValid = true;
            }
            string buttonLabel = teamEquipmentUi.cachedBtnLabel;
            float desiredBtnW = teamEquipmentUi.cachedBtnDesiredWidth;
            float btnX, btnY, btnW, btnH;
            TeamEquipmentSynergyCore.ComputeTopButtonBounds(Screen.width, Screen.height, scale, desiredBtnW,
                out btnX, out btnY, out btnW, out btnH);
            Rect buttonRect = new Rect(btnX, btnY, btnW, btnH);

            Matrix4x4 prevMatrix = GUI.matrix;
            Color prevColor = GUI.color;
            Color prevContentColor = GUI.contentColor;
            Color prevBgColor = GUI.backgroundColor;
            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            GUI.backgroundColor = Color.white;
            try
            {
                Vector2 mouse = CurrentTeamEquipmentMouseGuiPos();
                bool overButton = buttonRect.Contains(mouse);
                teamEquipmentUi.buttonHovered = overButton;

                if (teamEquipmentUi.overlayOpen)
                {
                    DrawTeamEquipmentOverlay(party, buttonRect, scale, english, ev, mouse);
                }

                // Draw top toggle button on top during Repaint so it's always reachable.
                if (ev.type == EventType.Repaint)
                {
                    DrawTopTeamEquipmentToggleButton(buttonRect, buttonLabel, swapCount, overButton, scale, btnTextStyle);
                }
            }
            finally
            {
                GUI.backgroundColor = prevBgColor;
                GUI.contentColor = prevContentColor;
                GUI.color = prevColor;
                GUI.matrix = prevMatrix;
            }
        }

        private void DrawTopTeamEquipmentToggleButton(
            Rect rect,
            string label,
            int swapCount,
            bool hovered,
            float scale,
            GUIStyle textStyle)
        {
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            Color fill = teamEquipmentUi.overlayOpen
                ? (hovered ? (Color)UiTheme.BrassHover : (Color)UiTheme.BrassDeep)
                : (hovered ? (Color)UiTheme.SurfaceHover : UiTheme.WithAlpha(UiTheme.Surface, 0.94f));
            Color border = teamEquipmentUi.overlayOpen
                ? (Color)UiTheme.BrassBright
                : (swapCount > 0 ? TeamEquipSynergyCyan : (hovered ? (Color)UiTheme.BrassBright : (Color)UiTheme.Brass));
            Color ink = teamEquipmentUi.overlayOpen
                ? (Color)UiTheme.BrassBright
                : (swapCount > 0 ? TeamEquipSynergyCyan : (Color)UiTheme.Ink);

            UiTheme.Fill(new Rect(rect.x + 2f * unit, rect.y + 2f * unit, rect.width, rect.height), UiTheme.Shadow);
            UiTheme.Fill(rect, fill);
            UiTheme.Frame(rect, border, unit);
            Color prevInk = textStyle.normal.textColor;
            textStyle.normal.textColor = ink;
            UiSkin.ShadowLabel(rect, label, textStyle);
            textStyle.normal.textColor = prevInk;
        }

        private void DrawTeamEquipmentOverlay(
            TeamEquipmentPartyAnalysis party,
            Rect topButtonRect,
            float scale,
            bool english,
            Event ev,
            Vector2 mouse)
        {
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            float panelX, panelY, panelW, panelH;
            TeamEquipmentSynergyCore.ComputeOverlayPanelBounds(
                Screen.width, Screen.height, scale, topButtonRect.yMax,
                out panelX, out panelY, out panelW, out panelH);
            Rect panelRect = new Rect(panelX, panelY, panelW, panelH);

            // Dim backdrop behind overlay (click-to-close is handled in MinimapTeamEquipmentUpdatePrefix).
            if (ev.type == EventType.Repaint)
                UiTheme.Fill(new Rect(0f, 0f, Screen.width, Screen.height), UiTheme.WithAlpha(UiTheme.Backdrop, 0.52f));

            float pad = 12f * scale;
            float headerH = 34f * scale;
            Rect closeRect = new Rect(panelRect.xMax - pad - 24f * scale, panelRect.y + (headerH - 22f * scale) * 0.5f,
                24f * scale, 22f * scale);

            if (ev.type == EventType.Repaint)
            {
                UiTheme.Panel(panelRect, UiTheme.WithAlpha(UiTheme.Surface, 0.96f), UiTheme.Brass, scale);
                Rect headerBand = new Rect(panelRect.x + 2f * unit, panelRect.y + 2f * unit,
                    panelRect.width - 4f * unit, headerH - 2f * unit);
                UiTheme.Fill(headerBand, UiTheme.WithAlpha(UiTheme.Band, 0.96f));
                UiTheme.Fill(new Rect(panelRect.x + 2f * unit, panelRect.y + headerH,
                    panelRect.width - 4f * unit, unit), UiTheme.Line);

                string title = english ? "Party Equipment & Synergies" : "队伍装备与协同";
                UiTheme.ShadowedLabel(new Rect(panelRect.x + pad, panelRect.y, 260f * scale, headerH),
                    title, Mathf.RoundToInt(14f * scale), UiTheme.BrassBright, TextAnchor.MiddleLeft, true, scale);

                string legend = english
                    ? "Cyan dot = swap synergy available · Hover any item for details"
                    : "蓝点 = 可与队友交换凑协同 · 悬浮任意装备查看详情";
                UiTheme.ShadowedLabel(
                    new Rect(panelRect.x + pad + 180f * scale, panelRect.y,
                        Mathf.Max(40f, closeRect.x - (panelRect.x + pad + 188f * scale)), headerH),
                    legend, Mathf.RoundToInt(11f * scale), UiTheme.Muted, TextAnchor.MiddleRight, false, scale);

                bool closeHover = closeRect.Contains(mouse);
                UiTheme.Fill(closeRect, closeHover ? (Color)UiTheme.CrimsonDeep : (Color)UiTheme.SurfaceRaised);
                UiTheme.Frame(closeRect, closeHover ? (Color)UiTheme.Crimson : (Color)UiTheme.Line, unit);
                UiTheme.ShadowedLabel(closeRect, "×", Mathf.RoundToInt(14f * scale), UiTheme.Ink, TextAnchor.MiddleCenter, true, scale);
            }

            // Body scroll view
            float bodyTop = panelRect.y + headerH + unit + 8f * scale;
            Rect viewRect = new Rect(panelRect.x + pad, bodyTop,
                panelRect.width - pad * 2f, Mathf.Max(60f, panelRect.yMax - pad - bodyTop));

            float tileSize = 34f * scale;
            float tileGap = 4f * scale;
            float groupGap = 10f * scale;
            float leftColW = 148f * scale;
            float rowPad = 8f * scale;
            float rowGap = 8f * scale;
            float scrollBarReserve = 16f * scale;
            float contentW = Mathf.Max(120f, viewRect.width - scrollBarReserve);
            float gridW = Mathf.Max(tileSize, contentW - leftColW - rowPad * 3f);

            EnsureMemberRowCaches(party, english);

            // Compute row heights using pre-allocated buffer and cached classified lists
            int memberCount = Math.Min(party.Members.Count, teamEquipmentUi.rowHeightsScratch.Length);
            float totalContentH = 0f;
            float[] rowHeights = teamEquipmentUi.rowHeightsScratch;
            for (int m = 0; m < memberCount; m++)
            {
                TeamEquipmentMemberRowCache rowCache = teamEquipmentUi.memberRowCaches[m];
                float gridH = MeasureGroupedItemGridHeight(
                    rowCache.guns.Count,
                    rowCache.actives.Count,
                    rowCache.passives.Count,
                    gridW, tileSize, tileGap, groupGap);
                float minLeftH = (party.Members[m].HasSynergyCompletionItem ? 62f : 48f) * scale;
                rowHeights[m] = Mathf.Max(minLeftH, gridH) + rowPad * 2f;
                totalContentH += rowHeights[m] + (m > 0 ? rowGap : 0f);
            }

            Rect contentRect = new Rect(0f, 0f, contentW, Mathf.Max(viewRect.height - 2f, totalContentH));
            teamEquipmentUi.lastMaxScrollY = Mathf.Max(0f, contentRect.height - viewRect.height);

            // Track hover during Repaint so highlights and tooltip always match current cursor position.
            int nextHoveredSlot = -1;
            int nextHoveredPickupId = -1;
            Rect nextHoveredTileScreenRect = Rect.zero;
            bool insideView = viewRect.Contains(mouse);

            teamEquipmentUi.scrollPos = GUI.BeginScrollView(viewRect, teamEquipmentUi.scrollPos, contentRect);
            try
            {
                float cursorY = 0f;
                for (int m = 0; m < memberCount; m++)
                {
                    TeamEquipmentMember member = party.Members[m];
                    TeamEquipmentMemberRowCache rowCache = teamEquipmentUi.memberRowCaches[m];
                    float rowH = rowHeights[m];
                    Rect rowRect = new Rect(0f, cursorY, contentW, rowH);

                    if (ev.type == EventType.Repaint)
                    {
                        Color rowFill = member.IsLocal
                            ? Color.Lerp(UiTheme.Band, UiTheme.SurfaceRaised, 0.55f)
                            : UiTheme.WithAlpha(UiTheme.Band, 0.90f);
                        UiTheme.Fill(rowRect, rowFill);
                        UiTheme.Frame(rowRect, member.IsLocal ? (Color)UiTheme.Border : (Color)UiTheme.Line, unit);

                        // Left slot color strip
                        Color slotCol = SlotColor(member.Slot);
                        if (member.IsDowned) slotCol = UiTheme.WithAlpha(slotCol, 0.45f);
                        UiTheme.Fill(new Rect(rowRect.x + unit, rowRect.y + unit, 3f * unit, rowRect.height - 2f * unit), slotCol);

                        DrawMemberLeftIdentity(rowRect, member, rowCache, leftColW, rowPad, scale, english);
                    }

                    float gridStartX = rowRect.x + leftColW + rowPad * 2f;
                    float gridStartY = rowRect.y + rowPad;

                    DrawMemberGroupedItems(
                        party, member,
                        rowCache.guns,
                        rowCache.actives,
                        rowCache.passives,
                        gridStartX, gridStartY, gridW, tileSize, tileGap, groupGap,
                        viewRect, teamEquipmentUi.scrollPos, mouse, insideView, ev.type == EventType.Repaint,
                        unit, scale,
                        ref nextHoveredSlot, ref nextHoveredPickupId, ref nextHoveredTileScreenRect);

                    cursorY += rowH + rowGap;
                }
            }
            finally
            {
                GUI.EndScrollView();
            }

            if (ev.type == EventType.Repaint)
            {
                if (nextHoveredSlot != teamEquipmentUi.hoveredSlot || nextHoveredPickupId != teamEquipmentUi.hoveredPickupId)
                {
                    teamEquipmentUi.hoveredSlot = nextHoveredSlot;
                    teamEquipmentUi.hoveredPickupId = nextHoveredPickupId;
                    if (nextHoveredSlot >= 0 && nextHoveredPickupId > 0)
                        party.CollectLinkedHighlights(nextHoveredSlot, nextHoveredPickupId, teamEquipmentUi.linkedHighlightKeys);
                    else
                        teamEquipmentUi.linkedHighlightKeys.Clear();
                }
                teamEquipmentUi.hoveredTileRect = nextHoveredTileScreenRect;

                if (teamEquipmentUi.hoveredSlot >= 0 && teamEquipmentUi.hoveredPickupId > 0)
                {
                    DrawTeamEquipmentHoverTooltip(party, teamEquipmentUi.hoveredSlot,
                        teamEquipmentUi.hoveredPickupId, teamEquipmentUi.hoveredTileRect, scale, english);
                }
            }
        }

        private void EnsureMemberRowCaches(TeamEquipmentPartyAnalysis party, bool english)
        {
            if (teamEquipmentUi.hasMemberRowCache
                && teamEquipmentUi.memberRowCacheSignature == teamEquipmentUi.cachedRosterSignature
                && teamEquipmentUi.memberRowCacheEnglish == english)
            {
                return;
            }

            int count = Math.Min(party.Members.Count, teamEquipmentUi.memberRowCaches.Length);
            for (int m = 0; m < count; m++)
            {
                TeamEquipmentMemberRowCache cache = teamEquipmentUi.memberRowCaches[m];
                if (cache == null)
                {
                    cache = new TeamEquipmentMemberRowCache();
                    teamEquipmentUi.memberRowCaches[m] = cache;
                }
                TeamEquipmentMember member = party.Members[m];
                ClassifyMemberItems(member, cache.guns, cache.actives, cache.passives);

                string displayName = TeamHudPresentation.FitHudLabel(
                    string.IsNullOrEmpty(member.DisplayName) ? ("P" + (member.Slot + 1)) : member.DisplayName, 10);
                if (member.IsLocal) displayName += english ? " (You)" : " (你)";
                else if (member.IsDowned) displayName += english ? " (Ghost)" : " (幽灵)";
                cache.displayName = displayName;

                cache.countsText = english
                    ? ("G " + cache.guns.Count + " · A " + cache.actives.Count + " · P " + cache.passives.Count)
                    : ("枪 " + cache.guns.Count + " · 主 " + cache.actives.Count + " · 被 " + cache.passives.Count);
            }

            teamEquipmentUi.memberRowCacheSignature = teamEquipmentUi.cachedRosterSignature;
            teamEquipmentUi.memberRowCacheEnglish = english;
            teamEquipmentUi.hasMemberRowCache = true;
        }

        private void DrawMemberLeftIdentity(
            Rect rowRect,
            TeamEquipmentMember member,
            TeamEquipmentMemberRowCache rowCache,
            float leftColW,
            float rowPad,
            float scale,
            bool english)
        {
            float x = rowRect.x + rowPad + 4f * scale;
            float w = Mathf.Max(40f, leftColW - 4f * scale);
            float y = rowRect.y + rowPad;

            Color nameCol = member.IsDowned ? (Color)UiTheme.Muted : SlotColor(member.Slot);
            UiTheme.ShadowedLabel(new Rect(x, y, w, 18f * scale), rowCache.displayName,
                Mathf.RoundToInt(12f * scale), nameCol, TextAnchor.UpperLeft, true, scale);

            UiTheme.ShadowedLabel(new Rect(x, y + 19f * scale, w, 16f * scale), rowCache.countsText,
                Mathf.RoundToInt(11f * scale), UiTheme.Muted, TextAnchor.UpperLeft, false, scale);

            if (member.HasSynergyCompletionItem)
            {
                string lichTag = english ? "Lich's Eye" : "巫妖眼弹";
                UiTheme.ShadowedLabel(new Rect(x, y + 36f * scale, w, 15f * scale), lichTag,
                    Mathf.RoundToInt(10f * scale), UiTheme.BrassBright, TextAnchor.UpperLeft, false, scale);
            }
        }

        private static void ClassifyMemberItems(
            TeamEquipmentMember member,
            List<int> guns,
            List<int> actives,
            List<int> passives)
        {
            guns.Clear();
            actives.Clear();
            passives.Clear();
            if (member == null) return;
            for (int i = 0; i < member.ItemIds.Count; i++)
            {
                int id = member.ItemIds[i];
                PickupObject prefab = SafeGetPickupPrefab(id);
                if (prefab == null) continue;
                if (prefab is Gun) guns.Add(id);
                else if (prefab is PlayerItem) actives.Add(id);
                else passives.Add(id);
            }
        }

        private static float MeasureGroupedItemGridHeight(
            int gunCount,
            int activeCount,
            int passiveCount,
            float gridW,
            float tileSize,
            float tileGap,
            float groupGap)
        {
            int total = gunCount + activeCount + passiveCount;
            if (total == 0) return tileSize;
            float x = 0f;
            float y = 0f;
            bool anyPreviousGroup = false;
            for (int g = 0; g < 3; g++)
            {
                int count = g == 0 ? gunCount : (g == 1 ? activeCount : passiveCount);
                if (count <= 0) continue;
                if (anyPreviousGroup && x > 0f)
                {
                    if (x + groupGap + tileSize <= gridW + 0.5f) x += groupGap;
                    else { x = 0f; y += tileSize + tileGap; }
                }
                for (int i = 0; i < count; i++)
                {
                    if (x > 0f && x + tileSize > gridW + 0.5f)
                    {
                        x = 0f;
                        y += tileSize + tileGap;
                    }
                    x += tileSize + tileGap;
                }
                anyPreviousGroup = true;
            }
            return y + tileSize;
        }

        private void DrawMemberGroupedItems(
            TeamEquipmentPartyAnalysis party,
            TeamEquipmentMember member,
            List<int> guns,
            List<int> actives,
            List<int> passives,
            float startX,
            float startY,
            float gridW,
            float tileSize,
            float tileGap,
            float groupGap,
            Rect viewRect,
            Vector2 scrollPos,
            Vector2 screenMouse,
            bool insideView,
            bool isRepaint,
            float unit,
            float scale,
            ref int nextHoveredSlot,
            ref int nextHoveredPickupId,
            ref Rect nextHoveredTileScreenRect)
        {
            float x = 0f;
            float y = 0f;
            bool anyPreviousGroup = false;

            if (guns.Count == 0 && actives.Count == 0 && passives.Count == 0)
            {
                if (isRepaint)
                {
                    UiTheme.ShadowedLabel(new Rect(startX, startY, gridW, tileSize),
                        DropInfoIsEnglish() ? "No synced equipment yet" : "暂无已同步装备",
                        Mathf.RoundToInt(11f * scale), UiTheme.Faint, TextAnchor.MiddleLeft, false, scale);
                }
                return;
            }

            for (int g = 0; g < 3; g++)
            {
                List<int> list = g == 0 ? guns : (g == 1 ? actives : passives);
                if (list.Count == 0) continue;

                if (anyPreviousGroup && x > 0f)
                {
                    if (x + groupGap + tileSize <= gridW + 0.5f)
                    {
                        if (isRepaint)
                        {
                            float sepX = startX + x + (groupGap - tileGap) * 0.5f;
                            UiTheme.Fill(new Rect(sepX, startY + y + 4f * scale, unit, tileSize - 8f * scale), UiTheme.Line);
                        }
                        x += groupGap;
                    }
                    else
                    {
                        x = 0f;
                        y += tileSize + tileGap;
                    }
                }

                for (int i = 0; i < list.Count; i++)
                {
                    if (x > 0f && x + tileSize > gridW + 0.5f)
                    {
                        x = 0f;
                        y += tileSize + tileGap;
                    }

                    int pickupId = list[i];
                    Rect tileRect = new Rect(startX + x, startY + y, tileSize, tileSize);
                    Rect screenRect = new Rect(
                        viewRect.x + tileRect.x - scrollPos.x,
                        viewRect.y + tileRect.y - scrollPos.y,
                        tileRect.width,
                        tileRect.height);

                    bool isHovered = insideView && screenRect.Contains(screenMouse);
                    if (isHovered)
                    {
                        nextHoveredSlot = member.Slot;
                        nextHoveredPickupId = pickupId;
                        nextHoveredTileScreenRect = screenRect;
                    }

                    if (isRepaint)
                    {
                        long itemKey = TeamEquipmentSynergyCore.MakeItemKey(member.Slot, pickupId);
                        bool isLinked = teamEquipmentUi.linkedHighlightKeys.Contains(itemKey);
                        TeamEquipmentItemAnalysis analysis = party.Find(member.Slot, pickupId);
                        bool hasSwap = analysis != null && analysis.HasActionableExchange;
                        bool undroppable = member.UndroppableIds.Contains(pickupId);

                        Color tileFill = isLinked
                            ? Color.Lerp(UiTheme.Backdrop, TeamEquipSynergyCyan, 0.24f)
                            : (isHovered ? (Color)UiTheme.SurfaceHover : (Color)UiTheme.Backdrop);
                        Color tileBorder = isHovered
                            ? (Color)UiTheme.BrassBright
                            : (isLinked ? TeamEquipSynergyCyan : (Color)UiTheme.Line);
                        float borderThickness = (isHovered || isLinked) ? 2f * unit : unit;

                        UiTheme.Fill(tileRect, tileFill);
                        UiTheme.Frame(tileRect, tileBorder, borderThickness);

                        float inset = 3f * scale;
                        Rect iconCell = new Rect(tileRect.x + inset, tileRect.y + inset,
                            Mathf.Max(4f, tileRect.width - inset * 2f),
                            Mathf.Max(4f, tileRect.height - inset * 2f));
                        DrawTeamEquipmentTileIcon(pickupId, iconCell);

                        // Top-right cyan pip when an actionable swap synergy exists.
                        if (hasSwap)
                        {
                            float pip = Mathf.Max(5f * scale, 4f * unit);
                            Rect pipRect = new Rect(tileRect.xMax - pip - unit, tileRect.y + unit, pip, pip);
                            UiTheme.Fill(pipRect, TeamEquipSynergyCyan);
                        }

                        // Subtle bottom-right bar for undroppable items.
                        if (undroppable)
                        {
                            float lockW = 6f * scale;
                            float lockH = 3f * scale;
                            UiTheme.Fill(new Rect(tileRect.xMax - lockW - 2f * unit,
                                tileRect.yMax - lockH - 2f * unit, lockW, lockH), UiTheme.Faint);
                        }
                    }

                    x += tileSize + tileGap;
                }

                anyPreviousGroup = true;
            }
        }

        private void DrawTeamEquipmentTileIcon(int pickupId, Rect cell)
        {
            SettlementIcon icon = ResolvePickupIcon(pickupId);
            if (icon != null && icon.texture != null)
            {
                Rect fit = FitDropInfoIcon(cell, icon);
                Color before = GUI.color;
                GUI.color = Color.white;
                GUI.DrawTextureWithTexCoords(fit, icon.texture, icon.uv, true);
                GUI.color = before;
                return;
            }
            PickupObject prefab = SafeGetPickupPrefab(pickupId);
            string name = prefab != null ? DropInfoName(prefab) : "?";
            string initial = name.Length > 0 ? name.Substring(0, 1) : "?";
            Color ink = prefab != null ? DropInfoQualityColor(prefab.quality) : (Color)UiTheme.Muted;
            UiTheme.ShadowedLabel(cell, initial, 12, ink, TextAnchor.MiddleCenter, true, 1f);
        }

        // ---------- Floating Hover Tooltip for Overlay ----------

        private void SyncTeamEquipmentTooltipCache(
            TeamEquipmentTooltipCache cache,
            TeamEquipmentPartyAnalysis party,
            int ownerSlot,
            int pickupId,
            float scale,
            bool english,
            float tipW,
            float innerW,
            float iconSize,
            float headerTextW,
            float pad,
            float unit,
            float secHeaderH,
            float cardPad,
            GUIStyle titleStyle,
            GUIStyle metaStyle,
            GUIStyle secStyle,
            GUIStyle bodyStyle)
        {
            if (cache.valid
                && cache.ownerSlot == ownerSlot
                && cache.pickupId == pickupId
                && cache.rosterSignature == teamEquipmentUi.cachedRosterSignature
                && cache.english == english
                && Mathf.Abs(cache.scale - scale) < 0.001f
                && Mathf.Abs(cache.tipW - tipW) < 0.5f)
            {
                return;
            }

            cache.valid = false;
            cache.exchangeTitles.Clear();
            cache.exchangeDetails.Clear();
            cache.exchangeTitleHeights.Clear();
            cache.exchangeDetailHeights.Clear();
            cache.activeLines.Clear();
            cache.activeLineHeights.Clear();
            cache.summaryText = "";

            PickupObject prefab = SafeGetPickupPrefab(pickupId);
            if (prefab == null) return;

            TeamEquipmentMember ownerMember = null;
            for (int i = 0; i < party.Members.Count; i++)
            {
                if (party.Members[i].Slot == ownerSlot) { ownerMember = party.Members[i]; break; }
            }

            TeamEquipmentItemAnalysis analysis = party.Find(ownerSlot, pickupId);
            bool ownerIsLocal = ownerMember != null && ownerMember.IsLocal;
            bool undroppable = ownerMember != null && ownerMember.UndroppableIds.Contains(pickupId);

            cache.itemName = DropInfoName(prefab);
            cache.qualityColor = DropInfoQualityColor(prefab.quality);
            string typeText = DropInfoDetails.ItemType(prefab, this);
            string qualityText = DropInfoQualityText(prefab.quality);
            string ownerName = ownerIsLocal
                ? (english ? "You" : "你")
                : (ownerMember != null && !string.IsNullOrEmpty(ownerMember.DisplayName)
                    ? ownerMember.DisplayName : ("P" + (ownerSlot + 1)));
            cache.metaLine = (english ? "Owner: " : "持有者：") + ownerName
                + " · " + qualityText + " " + typeText
                + (undroppable ? (english ? " · Undroppable" : " · 不可丢弃") : "");

            cache.titleH = DropInfoTextHeight(titleStyle, cache.itemName, headerTextW);
            cache.metaH = DropInfoTextHeight(metaStyle, cache.metaLine, headerTextW);
            cache.headerContentH = Mathf.Max(iconSize, cache.titleH + 2f * scale + cache.metaH);
            cache.headerBandH = pad + cache.headerContentH + 8f * scale;

            if (analysis != null)
            {
                int cap = Math.Min(4, analysis.ExchangeMatches.Count);
                for (int i = 0; i < cap; i++)
                {
                    TeamEquipmentExchangeMatch m = analysis.ExchangeMatches[i];
                    string t = !string.IsNullOrEmpty(m.SynergyName) ? m.SynergyName : (english ? "Synergy" : "协同");
                    string d = FormatTeamEquipmentExchangeDetail(m, ownerIsLocal, english);
                    cache.exchangeTitles.Add(t);
                    cache.exchangeDetails.Add(d);
                    cache.exchangeTitleHeights.Add(DropInfoTextHeight(secStyle, t, innerW - cardPad * 2f));
                    cache.exchangeDetailHeights.Add(DropInfoTextHeight(bodyStyle, d, innerW - cardPad * 2f));
                }

                int actCap = Math.Min(3, analysis.ActiveMatches.Count);
                for (int i = 0; i < actCap; i++)
                {
                    TeamEquipmentActiveMatch m = analysis.ActiveMatches[i];
                    string sName = !string.IsNullOrEmpty(m.SynergyName) ? m.SynergyName : (english ? "Synergy" : "协同");
                    string paired = m.PairedItemIds.Count > 0 ? (" (" + FormatPickupIdList(m.PairedItemIds, 2) + ")") : "";
                    string line = "• " + sName + paired;
                    cache.activeLines.Add(line);
                    cache.activeLineHeights.Add(DropInfoTextHeight(bodyStyle, line, innerW - 6f * scale));
                }
            }

            if (cache.exchangeTitles.Count == 0 && cache.activeLines.Count == 0)
            {
                string summary = DropInfoDescription(prefab, prefab as Gun);
                if (summary.Length > 140) summary = summary.Substring(0, 140) + "…";
                cache.summaryText = summary;
            }

            float bodyH = 0f;
            if (cache.exchangeTitles.Count > 0)
            {
                bodyH += secHeaderH + 4f * scale;
                for (int i = 0; i < cache.exchangeTitles.Count; i++)
                    bodyH += cardPad * 2f + cache.exchangeTitleHeights[i] + 2f * scale + cache.exchangeDetailHeights[i] + 4f * scale;
            }
            if (cache.activeLines.Count > 0)
            {
                if (bodyH > 0f) bodyH += 6f * scale;
                bodyH += secHeaderH + 3f * scale;
                for (int i = 0; i < cache.activeLineHeights.Count; i++)
                    bodyH += cache.activeLineHeights[i] + 2f * scale;
            }
            if (!string.IsNullOrEmpty(cache.summaryText))
            {
                if (bodyH > 0f) bodyH += 6f * scale;
                bodyH += DropInfoTextHeight(bodyStyle, cache.summaryText, innerW);
            }

            cache.bodyH = bodyH;
            cache.rawTipH = cache.headerBandH + (bodyH > 0f ? (unit + 8f * scale + bodyH + pad) : pad);
            cache.ownerSlot = ownerSlot;
            cache.pickupId = pickupId;
            cache.rosterSignature = teamEquipmentUi.cachedRosterSignature;
            cache.english = english;
            cache.scale = scale;
            cache.tipW = tipW;
            cache.valid = true;
        }

        private void DrawTeamEquipmentHoverTooltip(
            TeamEquipmentPartyAnalysis party,
            int ownerSlot,
            int pickupId,
            Rect anchorRect,
            float scale,
            bool english)
        {
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            float pad = 10f * scale;
            float tipW = Mathf.Min(380f * scale, Screen.width - 24f * scale);
            float innerW = Mathf.Max(100f, tipW - pad * 2f);
            float iconSize = 36f * scale;
            float iconGap = 8f * scale;
            float headerTextW = Mathf.Max(60f, innerW - iconSize - iconGap);
            float secHeaderH = 16f * scale;
            float cardPad = 6f * scale;

            GUIStyle titleStyle = UiTheme.Text(Mathf.RoundToInt(14f * scale), TextAnchor.UpperLeft, true);
            GUIStyle metaStyle = UiTheme.Text(Mathf.RoundToInt(11f * scale), TextAnchor.UpperLeft, false);
            GUIStyle secStyle = UiTheme.Text(Mathf.RoundToInt(11f * scale), TextAnchor.UpperLeft, true);
            GUIStyle bodyStyle = UiTheme.Text(Mathf.RoundToInt(11f * scale), TextAnchor.UpperLeft, false);

            bool prevTitleWrap = titleStyle.wordWrap;
            bool prevMetaWrap = metaStyle.wordWrap;
            bool prevSecWrap = secStyle.wordWrap;
            bool prevBodyWrap = bodyStyle.wordWrap;
            Color prevTitleInk = titleStyle.normal.textColor;
            Color prevMetaInk = metaStyle.normal.textColor;
            Color prevSecInk = secStyle.normal.textColor;
            Color prevBodyInk = bodyStyle.normal.textColor;

            titleStyle.wordWrap = true;
            metaStyle.wordWrap = true;
            secStyle.wordWrap = true;
            bodyStyle.wordWrap = true;
            try
            {
                TeamEquipmentTooltipCache cache = teamEquipmentUi.tooltipCache;
                SyncTeamEquipmentTooltipCache(
                    cache, party, ownerSlot, pickupId, scale, english,
                    tipW, innerW, iconSize, headerTextW, pad, unit, secHeaderH, cardPad,
                    titleStyle, metaStyle, secStyle, bodyStyle);
                if (!cache.valid) return;

                float maxTipH = Screen.height - 24f * scale;
                float tipH = cache.rawTipH > maxTipH ? maxTipH : cache.rawTipH;

                float tipX, tipY;
                TeamEquipmentSynergyCore.ComputeFloatingTooltipBounds(
                    anchorRect.x, anchorRect.y, anchorRect.width, anchorRect.height,
                    tipW, tipH, Screen.width, Screen.height, 12f * scale, 10f * scale,
                    out tipX, out tipY);
                Rect tipRect = new Rect(tipX, tipY, tipW, tipH);

                UiTheme.Panel(tipRect, UiTheme.WithAlpha(UiTheme.Surface, 0.98f),
                    cache.exchangeTitles.Count > 0 ? TeamEquipSynergyCyan : (Color)UiTheme.Brass, scale);
                UiTheme.Fill(new Rect(tipRect.x + 2f * unit, tipRect.y + 2f * unit,
                    tipRect.width - 4f * unit, cache.headerBandH - 2f * unit), UiTheme.WithAlpha(UiTheme.Band, 0.95f));

                // Header icon
                Rect iconSlot = new Rect(tipRect.x + pad, tipRect.y + pad + (cache.headerContentH - iconSize) * 0.5f,
                    iconSize, iconSize);
                UiTheme.Fill(iconSlot, UiTheme.Backdrop);
                UiTheme.Frame(iconSlot, UiTheme.WithAlpha(cache.qualityColor, 0.85f), unit);
                DrawTeamEquipmentTileIcon(pickupId, new Rect(iconSlot.x + 3f * scale, iconSlot.y + 3f * scale,
                    iconSlot.width - 6f * scale, iconSlot.height - 6f * scale));

                // Header text
                float textX = iconSlot.xMax + iconGap;
                float textY = tipRect.y + pad;
                titleStyle.normal.textColor = cache.qualityColor;
                UiSkin.ShadowLabel(new Rect(textX, textY, headerTextW, cache.titleH), cache.itemName, titleStyle);
                metaStyle.normal.textColor = UiTheme.Muted;
                UiSkin.ShadowLabel(new Rect(textX, textY + cache.titleH + 2f * scale, headerTextW, cache.metaH), cache.metaLine, metaStyle);

                if (cache.bodyH > 0f)
                {
                    UiTheme.Fill(new Rect(tipRect.x + 2f * unit, tipRect.y + cache.headerBandH,
                        tipRect.width - 4f * unit, unit), UiTheme.Line);
                    float y = tipRect.y + cache.headerBandH + unit + 8f * scale;
                    float x = tipRect.x + pad;

                    if (cache.exchangeTitles.Count > 0)
                    {
                        secStyle.normal.textColor = TeamEquipSynergyCyan;
                        UiSkin.ShadowLabel(new Rect(x, y, innerW, secHeaderH),
                            english ? "★ Swappable Synergies" : "★ 可交换激活的协同", secStyle);
                        y += secHeaderH + 4f * scale;

                        for (int i = 0; i < cache.exchangeTitles.Count; i++)
                        {
                            float tH = cache.exchangeTitleHeights[i];
                            float dH = cache.exchangeDetailHeights[i];
                            float cardH = cardPad * 2f + tH + 2f * scale + dH;
                            if (y + cardH > tipRect.yMax - pad) break;

                            Rect card = new Rect(x, y, innerW, cardH);
                            UiTheme.Fill(card, Color.Lerp(UiTheme.Band, TeamEquipSynergyCyan, 0.14f));
                            UiTheme.Fill(new Rect(card.x, card.y, 2f * unit, card.height), TeamEquipSynergyCyan);

                            secStyle.normal.textColor = TeamEquipSynergyCyan;
                            UiSkin.ShadowLabel(new Rect(card.x + cardPad + 2f * unit, card.y + cardPad,
                                innerW - cardPad * 2f, tH), cache.exchangeTitles[i], secStyle);
                            bodyStyle.normal.textColor = UiTheme.Ink;
                            UiSkin.ShadowLabel(new Rect(card.x + cardPad + 2f * unit, card.y + cardPad + tH + 2f * scale,
                                innerW - cardPad * 2f, dH), cache.exchangeDetails[i], bodyStyle);
                            y += cardH + 4f * scale;
                        }
                    }

                    if (cache.activeLines.Count > 0 && y + secHeaderH < tipRect.yMax - pad)
                    {
                        if (cache.exchangeTitles.Count > 0) y += 4f * scale;
                        secStyle.normal.textColor = UiTheme.Mint;
                        UiSkin.ShadowLabel(new Rect(x, y, innerW, secHeaderH),
                            english ? "✓ Active Synergies" : "✓ 当前已激活", secStyle);
                        y += secHeaderH + 3f * scale;

                        bodyStyle.normal.textColor = UiTheme.Mint;
                        for (int i = 0; i < cache.activeLines.Count; i++)
                        {
                            float lh = cache.activeLineHeights[i];
                            if (y + lh > tipRect.yMax - pad) break;
                            UiSkin.ShadowLabel(new Rect(x + 4f * scale, y, innerW - 6f * scale, lh),
                                cache.activeLines[i], bodyStyle);
                            y += lh + 2f * scale;
                        }
                    }

                    if (!string.IsNullOrEmpty(cache.summaryText) && y + 14f * scale < tipRect.yMax - pad)
                    {
                        bodyStyle.normal.textColor = UiTheme.Muted;
                        float availH = Mathf.Max(14f * scale, tipRect.yMax - pad - y);
                        UiSkin.ShadowLabel(new Rect(x, y, innerW, availH), cache.summaryText, bodyStyle);
                    }
                }
            }
            finally
            {
                titleStyle.wordWrap = prevTitleWrap;
                metaStyle.wordWrap = prevMetaWrap;
                secStyle.wordWrap = prevSecWrap;
                bodyStyle.wordWrap = prevBodyWrap;
                titleStyle.normal.textColor = prevTitleInk;
                metaStyle.normal.textColor = prevMetaInk;
                secStyle.normal.textColor = prevSecInk;
                bodyStyle.normal.textColor = prevBodyInk;
            }
        }
    }
}
