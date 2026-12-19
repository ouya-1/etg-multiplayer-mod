using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // The mod's rebindable keys live in the NATIVE options menu's
        // keyboard-bindings tab (ESC -> options -> keyboard), styled and
        // keyboard-navigated like the native rows.  Clicking a row opens the
        // same native "press a key" modal the game uses; the pressed key is
        // committed through CommitRebindKey and persisted to the config.
        private KeyboardBindingMenuOption multiplayerKeyPanelRow, multiplayerKeyShareRow;
        private KeyboardBindingMenuOption multiplayerKeyInviteRow, multiplayerKeyCycleRow, multiplayerKeyDropInfoRow;
        private KeyboardBindingMenuOption multiplayerKeySignalRow, multiplayerKeyPingRow;
        private FullOptionsMenuController multiplayerOptionsMenu;
        private int nativeRebindTarget = -1;
        private float nativeRebindArmedAt;
        private bool multiplayerKeyRowsPending;

        private void InstallKeyOptionsHooks(Harmony harmony)
        {
            try
            {
                MethodInfo init = typeof(FullOptionsMenuController).GetMethod(
                    "InitializeKeyboardBindingsPanel",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (init != null)
                    harmony.Patch(init, postfix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("OptionsBindingsInitializedPostfix")));
                MethodInfo shown = typeof(FullOptionsMenuController).GetMethod(
                    "ShowOptionsMenu", BindingFlags.Instance | BindingFlags.NonPublic);
                if (shown != null)
                    harmony.Patch(shown, postfix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("OptionsMenuShownPostfix")));
                MethodInfo rebuild = typeof(FullOptionsMenuController).GetMethod("FullyReinitializeKeyboardBindings");
                if (rebuild != null)
                    harmony.Patch(rebuild, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("OptionsBindingsRebuildingPrefix")),
                        postfix: new HarmonyMethod(
                            typeof(EtgMultiplayerPlugin).GetMethod("OptionsBindingsInitializedPostfix")));
                LogBoth("Native options key binding hooks applied.");
            }
            catch (Exception e) { LogBoth("Key options hook failed: " + e.Message); }
        }

        public static void OptionsBindingsRebuildingPrefix(FullOptionsMenuController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.RemoveMultiplayerKeyRows();
        }

        private void RemoveMultiplayerKeyRows()
        {
            foreach (KeyboardBindingMenuOption row in new[] { multiplayerKeyPanelRow, multiplayerKeyShareRow,
                multiplayerKeyInviteRow, multiplayerKeyCycleRow, multiplayerKeyDropInfoRow, multiplayerKeySignalRow, multiplayerKeyPingRow })
            {
                if (row == null) continue;
                // These rows are not in the native m_keyboardBindingLines list,
                // so its rebuild never removes them. Detach before deferred Destroy
                // to avoid stale ordering/template selection and duplicate rows.
                dfControl control = row.GetComponent<dfControl>();
                if (control != null && control.Parent != null) control.Parent.RemoveControl(control);
                row.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(row.gameObject);
            }
            multiplayerKeyPanelRow = multiplayerKeyShareRow = multiplayerKeyInviteRow
                = multiplayerKeyCycleRow = multiplayerKeyDropInfoRow = multiplayerKeySignalRow = multiplayerKeyPingRow = null;
            nativeRebindTarget = -1;
        }

        public static void OptionsBindingsInitializedPostfix(FullOptionsMenuController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try { plugin.AddMultiplayerKeyBindingRows(__instance); }
            catch (Exception e) { plugin.LogBoth("key binding rows failed: " + e.Message); }
        }

        public static void OptionsMenuShownPostfix(FullOptionsMenuController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.multiplayerKeyRowsPending) return;
            try
            {
                plugin.multiplayerKeyRowsPending = false;
                plugin.AddMultiplayerKeyBindingRows(__instance);
            }
            catch (Exception e) { plugin.LogBoth("key binding rows failed: " + e.Message); }
        }

        public void AddMultiplayerKeyBindingRows(FullOptionsMenuController options)
        {
            if (options == null || options.TabKeyboardBindings == null) return;
            if (multiplayerKeyPanelRow != null)
            {
                RefreshMultiplayerKeyRows();
                LinkMultiplayerKeyRows(options);
                return;
            }
            // df layout throws on inactive hierarchies: only build while the
            // options menu is actually open; otherwise defer to ShowOptionsMenu.
            if (!options.IsVisible)
            {
                multiplayerKeyRowsPending = true;
                return;
            }
            // The options tab may not be open yet: include inactive children.
            KeyboardBindingMenuOption[] templates =
                options.TabKeyboardBindings.GetComponentsInChildren<KeyboardBindingMenuOption>(true);
            KeyboardBindingMenuOption template = templates != null && templates.Length > 0 ? templates[0] : null;
            if (template == null)
            {
                LogBoth("key rows: no binding row template found");
                return;
            }
            dfPanel rowPanel = template.GetComponent<dfPanel>();
            dfControl parent = rowPanel != null ? rowPanel.Parent : null;
            if (parent == null)
            {
                LogBoth("key rows: row template has no parent panel");
                return;
            }
            GameObject prefab = template.gameObject;
            multiplayerOptionsMenu = options;

            // The last native row before ours, for up/down keyboard nav.
            KeyboardBindingMenuOption previous = null;
            KeyboardBindingMenuOption[] existing =
                options.TabKeyboardBindings.GetComponentsInChildren<KeyboardBindingMenuOption>(true);
            for (int i = 0; i < existing.Length; i++)
                if (existing[i] != null) previous = existing[i];

            multiplayerKeyPanelRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_panel", MultiplayerKeyRowLabel(0), 0, previous);
            multiplayerKeyShareRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_share", MultiplayerKeyRowLabel(1), 1, multiplayerKeyPanelRow);
            // R13.2：开局之后的邀请入口（计划 16.2 第 4 条）。房主常常是进了前厅才去叫好友，
            // 所以这个键必须能在对局里按，并且和其它两个键一样可以在原生设置里改。
            multiplayerKeyInviteRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_invite", MultiplayerKeyRowLabel(2), 2, multiplayerKeyShareRow);
            multiplayerKeyCycleRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_cycle", MultiplayerKeyRowLabel(3), 3, multiplayerKeyInviteRow);
            multiplayerKeyDropInfoRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_dropinfo", MultiplayerKeyRowLabel(4), 4, multiplayerKeyCycleRow);
            multiplayerKeySignalRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_signal", MultiplayerKeyRowLabel(5), 5, multiplayerKeyDropInfoRow);
            multiplayerKeyPingRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_ping", MultiplayerKeyRowLabel(6), 6, multiplayerKeySignalRow);
            RefreshMultiplayerKeyRows();
            LinkMultiplayerKeyRows(options);
            LogBoth("Multiplayer key rows added to the native options menu: panel, share, invite, pickup cycle, info panel, quick signals, ping.");
        }

        private static string MultiplayerKeyRowLabel(int target)
        {
            switch (target)
            {
                case 0: return MenuText("Network Panel (Co-op)", "网络面板（联机）");
                case 1: return MenuText("Share Loadout (Co-op)", "装备公开（联机）");
                case 2: return MenuText("Invite Friends (Steam)", "邀请好友（Steam）");
                case 3: return MenuText("Cycle Drop (Co-op)", "切换掉落物（联机）");
                case 4: return MenuText("Toggle Info Panel (Co-op)", "左侧图鉴开关（联机）");
                case 5: return MenuText("Quick Signals (Co-op)", "快捷信号（联机）");
                case 6: return MenuText("Ping (Co-op)", "标点（联机）");
                default: return string.Empty;
            }
        }

        private void LinkMultiplayerKeyRows(FullOptionsMenuController options)
        {
            KeyboardBindingMenuOption previous = null;
            foreach (KeyboardBindingMenuOption row in options.TabKeyboardBindings.GetComponentsInChildren<KeyboardBindingMenuOption>(true))
                if (row != null && row != multiplayerKeyPanelRow && row != multiplayerKeyShareRow
                    && row != multiplayerKeyInviteRow && row != multiplayerKeyCycleRow
                    && row != multiplayerKeyDropInfoRow && row != multiplayerKeySignalRow && row != multiplayerKeyPingRow)
                    previous = row;
            if (previous != null)
            {
                previous.KeyButton.GetComponent<UIKeyControls>().down = multiplayerKeyPanelRow.KeyButton;
                previous.AltKeyButton.GetComponent<UIKeyControls>().down = multiplayerKeyPanelRow.KeyButton;
                multiplayerKeyPanelRow.KeyButton.GetComponent<UIKeyControls>().up = previous.KeyButton;
            }
            multiplayerKeyPingRow.KeyButton.GetComponent<UIKeyControls>().down = options.PrimaryConfirmButton;
            options.PrimaryConfirmButton.GetComponent<UIKeyControls>().up = multiplayerKeyPingRow.KeyButton;
            options.PrimaryCancelButton.GetComponent<UIKeyControls>().up = multiplayerKeyPingRow.KeyButton;
            options.PrimaryResetDefaultsButton.GetComponent<UIKeyControls>().up = multiplayerKeyPingRow.KeyButton;
        }

        private KeyboardBindingMenuOption BuildMultiplayerKeyRow(dfControl parent, GameObject prefab,
            string rowName, string label, int target, KeyboardBindingMenuOption previous)
        {
            dfControl control = parent.AddPrefab(prefab);
            control.name = rowName;
            control.transform.localScale = prefab.transform.localScale;
            KeyboardBindingMenuOption row = control.GetComponent<KeyboardBindingMenuOption>();
            // The cloned native component still refers to the template's ActionType.
            // Native Delete/assignment must NEVER edit that unrelated game action.
            row.enabled = false;
            row.NonBindable = true;
            row.CommandLabel.Text = label;
            row.CommandLabel.IsInteractive = true;
            row.CommandLabel.Color = new Color(0.596f, 0.596f, 0.596f, 1f);
            // Our rows bind one key each: hide the alternate-key column.
            if (row.AltKeyButton != null) row.AltKeyButton.IsVisible = false;
            if (row.AltAlignLabel != null) row.AltAlignLabel.IsVisible = false;
            if (previous != null && previous.KeyButton != null)
            {
                UIKeyControls keys = row.KeyButton.GetComponent<UIKeyControls>();
                UIKeyControls previousKeys = previous.KeyButton.GetComponent<UIKeyControls>();
                if (keys != null) keys.up = previous.KeyButton;
                if (previousKeys != null) previousKeys.down = row.KeyButton;
            }
            row.KeyButton.Click += delegate { OnMultiplayerKeyRowClicked(target, label); };
            return row;
        }

        private void OnMultiplayerKeyRowClicked(int target, string label)
        {
            if (nativeRebindTarget >= 0 || multiplayerOptionsMenu == null) return;
            string currentLabel = MultiplayerKeyRowLabel(target);
            multiplayerOptionsMenu.DoModalKeyBindingDialog(currentLabel);
            try
            {
                dfLabel top = multiplayerOptionsMenu.ModalKeyBindingDialog.transform
                    .Find("TopLabel").GetComponent<dfLabel>();
                if (top != null) top.Text = MenuText("Press new key for [" + currentLabel + "]", "请按下【" + currentLabel + "】的新按键");
                dfLabel secondary = multiplayerOptionsMenu.ModalKeyBindingDialog.transform
                    .Find("SecondaryLabel").GetComponent<dfLabel>();
                RefreshKeyConflicts();
                if (secondary != null)
                {
                    secondary.IsVisible = true;
                    secondary.Text = string.IsNullOrEmpty(multiplayerKeyConflicts[target])
                        ? MenuText("Esc to cancel; native game bindings stay untouched", "Esc 取消；不会修改游戏原生按键")
                        : multiplayerKeyConflicts[target];
                }
            }
            catch (Exception) { }
            nativeRebindTarget = target;
            nativeRebindArmedAt = Time.unscaledTime;
            LogBoth("等待【" + currentLabel + "】的新按键");
        }

        private void TickNativeKeyRebind()
        {
            if (nativeRebindTarget < 0) return;
            if (multiplayerOptionsMenu == null
                || !multiplayerOptionsMenu.ModalKeyBindingDialog.IsVisible)
            {
                nativeRebindTarget = -1;
                return;
            }
            // Swallow the click that armed the rebind (mouse buttons are not
            // bindable here anyway).
            if (Time.unscaledTime - nativeRebindArmedAt < 0.25f) return;
            if (!Input.anyKeyDown) return;
            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
            {
                if (key == KeyCode.None || !Input.GetKeyDown(key)) continue;
                if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6) continue;
                if (key == KeyCode.Escape)
                {
                    panelEscapeConsumedFrame = Time.frameCount;
                    multiplayerOptionsMenu.ClearModalKeyBindingDialog(null, null);
                }
                else
                {
                    CommitRebindKey(nativeRebindTarget, key);
                    RefreshMultiplayerKeyRows();
                    multiplayerOptionsMenu.ClearModalKeyBindingDialog(null, null);
                }
                nativeRebindTarget = -1;
                return;
            }
        }

        private void RefreshMultiplayerKeyRows()
        {
            if (multiplayerKeyPanelRow != null)
            {
                if (multiplayerKeyPanelRow.CommandLabel != null)
                    multiplayerKeyPanelRow.CommandLabel.Text = MultiplayerKeyRowLabel(0);
                if (multiplayerKeyPanelRow.KeyButton != null)
                    multiplayerKeyPanelRow.KeyButton.Text = cfgToggleKey.Value.ToString();
            }
            if (multiplayerKeyShareRow != null)
            {
                if (multiplayerKeyShareRow.CommandLabel != null)
                    multiplayerKeyShareRow.CommandLabel.Text = MultiplayerKeyRowLabel(1);
                if (multiplayerKeyShareRow.KeyButton != null)
                    multiplayerKeyShareRow.KeyButton.Text = cfgShareKey.Value.ToString();
            }
            if (multiplayerKeyInviteRow != null)
            {
                if (multiplayerKeyInviteRow.CommandLabel != null)
                    multiplayerKeyInviteRow.CommandLabel.Text = MultiplayerKeyRowLabel(2);
                if (multiplayerKeyInviteRow.KeyButton != null)
                    multiplayerKeyInviteRow.KeyButton.Text = cfgInviteKey.Value.ToString();
            }
            if (multiplayerKeyCycleRow != null)
            {
                if (multiplayerKeyCycleRow.CommandLabel != null)
                    multiplayerKeyCycleRow.CommandLabel.Text = MultiplayerKeyRowLabel(3);
                if (multiplayerKeyCycleRow.KeyButton != null)
                    multiplayerKeyCycleRow.KeyButton.Text = cfgPickupCycleKey.Value.ToString();
            }
            if (multiplayerKeyDropInfoRow != null)
            {
                if (multiplayerKeyDropInfoRow.CommandLabel != null)
                    multiplayerKeyDropInfoRow.CommandLabel.Text = MultiplayerKeyRowLabel(4);
                if (multiplayerKeyDropInfoRow.KeyButton != null)
                    multiplayerKeyDropInfoRow.KeyButton.Text = DropInfoToggleKey.ToString();
            }
            if (multiplayerKeySignalRow != null)
            {
                if (multiplayerKeySignalRow.CommandLabel != null)
                    multiplayerKeySignalRow.CommandLabel.Text = MultiplayerKeyRowLabel(5);
                if (multiplayerKeySignalRow.KeyButton != null)
                    multiplayerKeySignalRow.KeyButton.Text = cfgSignalWheelKey.Value.ToString();
            }
            if (multiplayerKeyPingRow != null)
            {
                if (multiplayerKeyPingRow.CommandLabel != null)
                    multiplayerKeyPingRow.CommandLabel.Text = MultiplayerKeyRowLabel(6);
                if (multiplayerKeyPingRow.KeyButton != null)
                    multiplayerKeyPingRow.KeyButton.Text = cfgPingKey.Value.ToString();
            }
        }
    }
}
