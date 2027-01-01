using System;
using System.Collections.Generic;
using InControl;
using UnityEngine;

namespace EtgMultiplayer
{
    internal interface IKeyConflictHost
    {
        KeyCode Key(int target);
        string Label(int target);
        string Text(string english, string chinese);
        bool TryInput(PlayerController player, out BraveInput input);
        float Scale();
        void Log(string message);
    }

    internal sealed class KeyConflictDisplayState
    {
        private static readonly GungeonActions.GungeonActionType[] NativeGameplayActionTypes = BuildNativeGameplayActionTypes();
        internal static readonly string[] RowNames = { "panel", "share", "invite", "cycle", "dropinfo", "signals", "ping", "chat", "teamequip" };
        private readonly string[] multiplayerKeyConflicts = new string[RowNames.Length];
        private readonly List<string> keyConflictScratchNames = new List<string>(8);
        private string keyConflictNotice;
        private GUIStyle keyConflictNoticeStyle;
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

        internal int TargetCount { get { return multiplayerKeyConflicts.Length; } }
        internal string ConflictAt(int target) { return multiplayerKeyConflicts[target]; }
        internal bool IsDue(float now) { return keyConflictRescanClock.IsDue(now); }
        internal void ResetForLanguageChange() { keyConflictRescanClock.ResetForLanguageChange(); }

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

        private static string NativeKeyActionName(IKeyConflictHost host, GungeonActions.GungeonActionType type, PlayerAction action)
        {
            switch (type)
            {
                case GungeonActions.GungeonActionType.Interact: return host.Text("Interact", "交互／拾取");
                case GungeonActions.GungeonActionType.Shoot: return host.Text("Shoot", "射击");
                case GungeonActions.GungeonActionType.DodgeRoll: return host.Text("Dodge Roll", "翻滚");
                case GungeonActions.GungeonActionType.Reload: return host.Text("Reload", "换弹");
                case GungeonActions.GungeonActionType.UseItem: return host.Text("Use Item", "使用道具");
                case GungeonActions.GungeonActionType.Map: return host.Text("Map", "地图");
                case GungeonActions.GungeonActionType.Blank: return host.Text("Blank", "空响弹");
                case GungeonActions.GungeonActionType.Pause: return host.Text("Pause", "暂停");
                case GungeonActions.GungeonActionType.Left: return host.Text("Move Left", "向左移动");
                case GungeonActions.GungeonActionType.Right: return host.Text("Move Right", "向右移动");
                case GungeonActions.GungeonActionType.Up: return host.Text("Move Up", "向上移动");
                case GungeonActions.GungeonActionType.Down: return host.Text("Move Down", "向下移动");
                default: return action.Name;
            }
        }

        internal void RefreshKeyConflicts(IKeyConflictHost host)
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
                if (!host.TryInput(player, out input)) input = BraveInput.PlayerlessInstance;
            }
            else
            {
                input = BraveInput.PlayerlessInstance;
            }
            GungeonActions actions = input != null ? input.ActiveActions : null;
            for (int target = 0; target < multiplayerKeyConflicts.Length; target++)
            {
                KeyCode key = host.Key(target);
                keyConflictScratchNames.Clear();
                for (int other = 0; other < multiplayerKeyConflicts.Length; other++)
                    if (other != target && key != KeyCode.None && key == host.Key(other))
                        keyConflictScratchNames.Add(host.Label(other));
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
                            if (target == 1 && key == KeyCode.F && type == GungeonActions.GungeonActionType.DropGun
                                && keyboard.Control.IncludeCount == 1 && keyboard.Control.ExcludeCount == 0) continue;
                            keyConflictScratchNames.Add(NativeKeyActionName(host, type, action));
                            break;
                        }
                    }
                }
                multiplayerKeyConflicts[target] = keyConflictScratchNames.Count == 0 ? null
                    : host.Text(
                        "Key conflict: " + key + " is bound to [" + host.Label(target) + "] and [" + string.Join(", ", keyConflictScratchNames.ToArray()) + "]",
                        "快捷键冲突：" + key + " 同时绑定【" + host.Label(target) + "】与【" + string.Join("、", keyConflictScratchNames.ToArray()) + "】");
            }
            keyConflictRescanClock.ScanCompleted(Time.unscaledTime);
        }

        internal void ShowKeyConflict(IKeyConflictHost host, int target)
        {
            if (target < 0 || target >= multiplayerKeyConflicts.Length || string.IsNullOrEmpty(multiplayerKeyConflicts[target])) return;
            keyConflictNotice = multiplayerKeyConflicts[target]
                + host.Text("\nChange in Options -> Controls (native keys stay untouched)", "\n可在 选项 → 按键设置 中修改（不会自动改键）");
            keyConflictNoticeUntil = Time.unscaledTime + 2f;
            host.Log(multiplayerKeyConflicts[target]);
        }

        internal void DrawKeyConflictNotice(IKeyConflictHost host)
        {
            if (string.IsNullOrEmpty(keyConflictNotice) || Time.unscaledTime >= keyConflictNoticeUntil) return;
            // GUI-only, non-modal and non-interactive. Unscaled lifetime is exactly
            // two seconds even if a conflicting key opens a pause/options panel.
            if (keyConflictNoticeStyle == null)
            {
                keyConflictNoticeStyle = new GUIStyle(GUI.skin.box);
                keyConflictNoticeStyle.alignment = TextAnchor.MiddleCenter;
                keyConflictNoticeStyle.wordWrap = true;
                keyConflictNoticeStyle.normal.textColor = new Color(1f, 0.8f, 0.3f);
            }
            float scale = host.Scale();
            keyConflictNoticeStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(15f * scale));
            float width = Mathf.Min(800f * scale, Screen.width - 24f);
            float height = Mathf.Max(64f * scale, keyConflictNoticeStyle.CalcHeight(new GUIContent(keyConflictNotice), width) + 16f);
            GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height - height - 18f * scale, width, height),
                keyConflictNotice, keyConflictNoticeStyle);
        }
    }
}
