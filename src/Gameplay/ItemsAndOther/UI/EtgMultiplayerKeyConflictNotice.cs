using System;
using System.Collections.Generic;
using InControl;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static string MultiplayerKeyLabel(int target)
        {
            switch (target)
            {
                case 0: return MenuText("Network Panel", "网络面板");
                case 1: return MenuText("Share Loadout", "装备公开");
                case 2: return MenuText("Invite Friends", "邀请好友");
                case 3: return MenuText("Cycle Drop", "切换掉落物");
                default: return MenuText("Toggle Info Panel", "左侧图鉴开关");
            }
        }

        private static readonly GungeonActions.GungeonActionType[] NativeGameplayActionTypes = BuildNativeGameplayActionTypes();
        private readonly string[] multiplayerKeyConflicts = new string[5];
        private sealed class KeyConflictDisplayState
        {
            public readonly List<string> keyConflictScratchNames = new List<string>(8);
            public string keyConflictNotice;
            public GUIStyle keyConflictNoticeStyle;
        }

        private readonly KeyConflictDisplayState keyConflictDisplay = new KeyConflictDisplayState();
        private sealed class KeyConflictRescanClockCore
        {
            private float keyConflictScanAt;

            public bool IsDue(float now) { return now >= keyConflictScanAt; }
            public void DeferWhileLoading(float now) { keyConflictScanAt = now + 0.5f; }
            public void ScanCompleted(float now) { keyConflictScanAt = now + 1f; }
            public void ResetForLanguageChange() { keyConflictScanAt = 0f; }
        }

        private readonly KeyConflictRescanClockCore keyConflictRescanClock = new KeyConflictRescanClockCore();
        private float keyConflictNoticeUntil;

        private static GungeonActions.GungeonActionType[] BuildNativeGameplayActionTypes()
        {
            Array all = Enum.GetValues(typeof(GungeonActions.GungeonActionType));
            List<GungeonActions.GungeonActionType> list = new List<GungeonActions.GungeonActionType>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                GungeonActions.GungeonActionType type = (GungeonActions.GungeonActionType)all.GetValue(i);
                if (NativeGameplayAction(type)) list.Add(type);
            }
            return list.ToArray();
        }

        private KeyCode MultiplayerKey(int target)
        {
            return target == 0 ? cfgToggleKey.Value : target == 1 ? cfgShareKey.Value
                : target == 2 ? cfgInviteKey.Value : target == 3 ? cfgPickupCycleKey.Value
                : DropInfoToggleKey;
        }

        private static bool NativeGameplayAction(GungeonActions.GungeonActionType type)
        {
            // Menu/summary and gameplay bindings do not execute concurrently. Do
            // not report normal menu E or summary E as a pickup conflict.
            return (int)type <= (int)GungeonActions.GungeonActionType.Pause
                || type == GungeonActions.GungeonActionType.DropGun
                || type == GungeonActions.GungeonActionType.DropItem
                || type == GungeonActions.GungeonActionType.EquipmentMenu
                || type == GungeonActions.GungeonActionType.Blank
                || type == GungeonActions.GungeonActionType.GunQuickEquip
                || type == GungeonActions.GungeonActionType.MinimapZoomIn
                || type == GungeonActions.GungeonActionType.MinimapZoomOut
                || type == GungeonActions.GungeonActionType.SwapDualGuns;
        }

        private static string NativeKeyActionName(GungeonActions.GungeonActionType type, PlayerAction action)
        {
            switch (type)
            {
                case GungeonActions.GungeonActionType.Interact: return MenuText("Interact", "交互／拾取");
                case GungeonActions.GungeonActionType.Shoot: return MenuText("Shoot", "射击");
                case GungeonActions.GungeonActionType.DodgeRoll: return MenuText("Dodge Roll", "翻滚");
                case GungeonActions.GungeonActionType.Reload: return MenuText("Reload", "换弹");
                case GungeonActions.GungeonActionType.UseItem: return MenuText("Use Item", "使用道具");
                case GungeonActions.GungeonActionType.Map: return MenuText("Map", "地图");
                case GungeonActions.GungeonActionType.Blank: return MenuText("Blank", "空响弹");
                case GungeonActions.GungeonActionType.Pause: return MenuText("Pause", "暂停");
                case GungeonActions.GungeonActionType.Left: return MenuText("Move Left", "向左移动");
                case GungeonActions.GungeonActionType.Right: return MenuText("Move Right", "向右移动");
                case GungeonActions.GungeonActionType.Up: return MenuText("Move Up", "向上移动");
                case GungeonActions.GungeonActionType.Down: return MenuText("Move Down", "向下移动");
                default: return action.Name;
            }
        }

        private void RefreshKeyConflicts()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.IsLoadingLevel)
            {
                keyConflictRescanClock.DeferWhileLoading(Time.unscaledTime);
                return;
            }
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            BraveInput input;
            if (player != null)
            {
                if (!TryGetBraveInput(player, out input)) input = BraveInput.PlayerlessInstance;
            }
            else
            {
                input = BraveInput.PlayerlessInstance;
            }
            GungeonActions actions = input != null ? input.ActiveActions : null;
            for (int target = 0; target < multiplayerKeyConflicts.Length; target++)
            {
                KeyCode key = MultiplayerKey(target);
                keyConflictDisplay.keyConflictScratchNames.Clear();
                for (int other = 0; other < multiplayerKeyConflicts.Length; other++)
                    if (other != target && key != KeyCode.None && key == MultiplayerKey(other))
                        keyConflictDisplay.keyConflictScratchNames.Add(MultiplayerKeyLabel(other));
                if (actions != null)
                {
                    for (int t = 0; t < NativeGameplayActionTypes.Length; t++)
                    {
                        GungeonActions.GungeonActionType type = NativeGameplayActionTypes[t];
                        PlayerAction action = actions.GetActionFromType(type);
                        if (action == null) continue;
                        var bindings = action.Bindings;
                        for (int b = 0; b < bindings.Count; b++)
                        {
                            KeyBindingSource keyboard = bindings[b] as KeyBindingSource;
                            if (keyboard == null || !MultiplayerKeyConflict.Overlaps(keyboard.Control, key)) continue;
                            keyConflictDisplay.keyConflictScratchNames.Add(NativeKeyActionName(type, action));
                            break;
                        }
                    }
                }
                multiplayerKeyConflicts[target] = keyConflictDisplay.keyConflictScratchNames.Count == 0 ? null
                    : MenuText(
                        "Key conflict: " + key + " is bound to [" + MultiplayerKeyLabel(target) + "] and [" + string.Join(", ", keyConflictDisplay.keyConflictScratchNames.ToArray()) + "]",
                        "快捷键冲突：" + key + " 同时绑定【" + MultiplayerKeyLabel(target) + "】与【" + string.Join("、", keyConflictDisplay.keyConflictScratchNames.ToArray()) + "】");
            }
            keyConflictRescanClock.ScanCompleted(Time.unscaledTime);
        }

        private void ShowKeyConflict(int target)
        {
            if (target < 0 || target >= multiplayerKeyConflicts.Length || string.IsNullOrEmpty(multiplayerKeyConflicts[target])) return;
            keyConflictDisplay.keyConflictNotice = multiplayerKeyConflicts[target]
                + MenuText("\nChange in Options -> Controls (native keys stay untouched)", "\n可在 选项 → 按键设置 中修改（不会自动改键）");
            keyConflictNoticeUntil = Time.unscaledTime + 2f;
            LogBoth(multiplayerKeyConflicts[target]);
        }

        private void TickKeyConflictNotice()
        {
            if (keyConflictRescanClock.IsDue(Time.unscaledTime)) RefreshKeyConflicts();
            if (nativeRebindTarget >= 0 || (multiplayerOptionsMenu != null && multiplayerOptionsMenu.IsVisible)) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.IsPaused || settlementVisible) return;
            for (int target = 0; target < multiplayerKeyConflicts.Length; target++)
                if (Input.GetKeyDown(MultiplayerKey(target))) { ShowKeyConflict(target); }
        }

        private void DrawKeyConflictNotice()
        {
            if (string.IsNullOrEmpty(keyConflictDisplay.keyConflictNotice) || Time.unscaledTime >= keyConflictNoticeUntil) return;
            // GUI-only, non-modal and non-interactive. Unscaled lifetime is exactly
            // two seconds even if a conflicting key opens a pause/options panel.
            if (keyConflictDisplay.keyConflictNoticeStyle == null)
            {
                keyConflictDisplay.keyConflictNoticeStyle = new GUIStyle(GUI.skin.box);
                keyConflictDisplay.keyConflictNoticeStyle.alignment = TextAnchor.MiddleCenter;
                keyConflictDisplay.keyConflictNoticeStyle.wordWrap = true;
                keyConflictDisplay.keyConflictNoticeStyle.normal.textColor = new Color(1f, 0.8f, 0.3f);
            }
            float scale = HudScale();
            keyConflictDisplay.keyConflictNoticeStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(15f * scale));
            float width = Mathf.Min(800f * scale, Screen.width - 24f);
            float height = Mathf.Max(64f * scale, keyConflictDisplay.keyConflictNoticeStyle.CalcHeight(new GUIContent(keyConflictDisplay.keyConflictNotice), width) + 16f);
            GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height - height - 18f * scale, width, height),
                keyConflictDisplay.keyConflictNotice, keyConflictDisplay.keyConflictNoticeStyle);
        }
    }
}
