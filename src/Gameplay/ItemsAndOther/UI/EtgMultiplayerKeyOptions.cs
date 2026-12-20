using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : IKeyConflictHost
    {
        // W10-09: drop information binding and host ports.
        private DropInfoToggleBinding dropInfoBinding;
        private DropInfoToggleBinding DropInfoBinding
        {
            get { return dropInfoBinding ?? (dropInfoBinding = new DropInfoToggleBinding(this)); }
        }
        internal KeyCode DropInfoCycleKey { get { return PickupCycleKey; } }
        internal bool DropInfoConfigEnabled { get { return cfgDropInfoEnabled == null || cfgDropInfoEnabled.Value; } }
        internal KeyCode DropInfoConfigKey { get { return cfgDropInfoToggleKey != null ? cfgDropInfoToggleKey.Value : KeyCode.F8; } }
        internal void DropInfoSetConfig(bool enabled) { if (cfgDropInfoEnabled != null) cfgDropInfoEnabled.Value = enabled; }
        internal void DropInfoSave() { Config.Save(); }
        internal void DropInfoLog(string message) { LogBoth(message); }
        internal float DropInfoScale() { return HudScale(); }
        private DropInfoToggleBinding.OwnerText DropInfoTextCurrent() { return DropInfoBinding.CurrentOwnerText(); }
        private static DropInfoToggleBinding.OwnerText DropInfoTextBuiltin() { return DropInfoToggleBinding.BuiltinOwnerText(); }
        private static bool DropInfoIsEnglish() { return DropInfoToggleBinding.DropInfoIsEnglish(); }
        private void TickDropInfoText() { DropInfoBinding.TickDropInfoText(); }
        private static string DropInfoTextOr(string custom, string fallback) { return DropInfoToggleBinding.DropInfoTextOr(custom, fallback); }
        internal string DropInfoTextTitle() { return DropInfoBinding.DropInfoTextTitle(); }
        internal string DropInfoTextQualityLabel() { return DropInfoBinding.DropInfoTextQualityLabel(); }
        internal string DropInfoTextEllipsis() { return DropInfoBinding.DropInfoTextEllipsis(); }
        internal string DropInfoTextCycleHint() { return DropInfoBinding.DropInfoTextCycleHint(); }
        internal string DropInfoTextQuality(PickupObject.ItemQuality quality) { return DropInfoBinding.DropInfoTextQuality(quality); }
        internal string DropInfoTextStyleOverride(ProjectileModule.ShootStyle style) { return DropInfoBinding.DropInfoTextStyleOverride(style); }
        internal string DropInfoTextStyleFallback(ProjectileModule.ShootStyle style) { return DropInfoBinding.DropInfoTextStyleFallback(style); }
        internal string DropInfoTextOwnerNote(int bucket, string shareKey) { return DropInfoBinding.DropInfoTextOwnerNote(bucket, shareKey); }
        internal string DropInfoTextSource() { return DropInfoBinding.DropInfoTextSource(); }
        internal long DropInfoTextFailures { get { return DropInfoBinding.DropInfoTextFailures; } }
        internal int DropInfoTextGeneration { get { return DropInfoBinding.DropInfoTextGeneration; } }
        private string DropInfoTextLabel(DropInfoLabel label) { return DropInfoBinding.DropInfoTextLabel(label); }
        internal string DropInfoTextTypeLabel() { return DropInfoBinding.DropInfoTextTypeLabel(); }
        internal string DropInfoTextTypeGun() { return DropInfoBinding.DropInfoTextTypeGun(); }
        internal string DropInfoTextTypeActive() { return DropInfoBinding.DropInfoTextTypeActive(); }
        internal string DropInfoTextTypePassive() { return DropInfoBinding.DropInfoTextTypePassive(); }
        internal string DropInfoTextTypePickup() { return DropInfoBinding.DropInfoTextTypePickup(); }
        internal string DropInfoTextEstimated() { return DropInfoBinding.DropInfoTextEstimated(); }
        internal string DropInfoTextDamage() { return DropInfoBinding.DropInfoTextDamage(); }
        internal string DropInfoTextExplosion() { return DropInfoBinding.DropInfoTextExplosion(); }
        internal string DropInfoTextPerSecond() { return DropInfoBinding.DropInfoTextPerSecond(); }
        internal string DropInfoTextMagazine() { return DropInfoBinding.DropInfoTextMagazine(); }
        internal string DropInfoTextReserveAmmo() { return DropInfoBinding.DropInfoTextReserveAmmo(); }
        internal string DropInfoTextReload() { return DropInfoBinding.DropInfoTextReload(); }
        internal string DropInfoTextFireInterval() { return DropInfoBinding.DropInfoTextFireInterval(); }
        internal string DropInfoTextBurst() { return DropInfoBinding.DropInfoTextBurst(); }
        internal string DropInfoTextBurstInterval() { return DropInfoBinding.DropInfoTextBurstInterval(); }
        internal string DropInfoTextCharge() { return DropInfoBinding.DropInfoTextCharge(); }
        internal string DropInfoTextProjectileSpeed() { return DropInfoBinding.DropInfoTextProjectileSpeed(); }
        internal string DropInfoTextRange() { return DropInfoBinding.DropInfoTextRange(); }
        internal string DropInfoTextKnockback() { return DropInfoBinding.DropInfoTextKnockback(); }
        internal string DropInfoTextSpread() { return DropInfoBinding.DropInfoTextSpread(); }
        internal string DropInfoTextModules() { return DropInfoBinding.DropInfoTextModules(); }
        internal string DropInfoTextInfinite() { return DropInfoBinding.DropInfoTextInfinite(); }
        internal string DropInfoTextPrice() { return DropInfoBinding.DropInfoTextPrice(); }
        internal string DropInfoTextSale() { return DropInfoBinding.DropInfoTextSale(); }
        internal string DropInfoTextUnsellable() { return DropInfoBinding.DropInfoTextUnsellable(); }
        internal string DropInfoTextUses() { return DropInfoBinding.DropInfoTextUses(); }
        internal string DropInfoTextRoomCooldown() { return DropInfoBinding.DropInfoTextRoomCooldown(); }
        internal string DropInfoTextTimeCooldown() { return DropInfoBinding.DropInfoTextTimeCooldown(); }
        internal string DropInfoTextDamageCooldown() { return DropInfoBinding.DropInfoTextDamageCooldown(); }
        internal string DropInfoTextGunSummary() { return DropInfoBinding.DropInfoTextGunSummary(); }
        internal string DropInfoTextSynergy() { return DropInfoBinding.DropInfoTextSynergy(); }
        internal string DropInfoTextSynergyAny() { return DropInfoBinding.DropInfoTextSynergyAny(); }
        internal string DropInfoTextSynergyMore() { return DropInfoBinding.DropInfoTextSynergyMore(); }
        internal string DropInfoTextSynergyActive() { return DropInfoBinding.DropInfoTextSynergyActive(); }
        internal string DropInfoTextItemNote(int pickupId) { return DropInfoBinding.DropInfoTextItemNote(pickupId); }
        internal string DropInfoTextGunClass(GunClass gunClass) { return DropInfoBinding.DropInfoTextGunClass(gunClass); }
        internal string DropInfoTextCurrency(ShopItemController.ShopCurrencyType currency) { return DropInfoBinding.DropInfoTextCurrency(currency); }
        private bool DropInfoEnabled { get { return DropInfoBinding.DropInfoEnabled; } }
        private KeyCode DropInfoToggleKey { get { return DropInfoBinding.DropInfoToggleKey; } }
        private string DropInfoHideHintText() { return DropInfoBinding.DropInfoHideHintText(); }
        private void ToggleDropInfoPanelEnabled() { DropInfoBinding.ToggleDropInfoPanelEnabled(); }
        private void SetDropInfoPanelEnabled(bool enabled) { DropInfoBinding.SetDropInfoPanelEnabled(enabled); }
        private void DrawDropInfoToggleNotice() { DropInfoBinding.DrawDropInfoToggleNotice(); }
        // End W10-09.

        // The language hook in Menu uses the old clock name. Both paths reach this one owner.
        private readonly KeyConflictDisplayState keyConflictDisplay = new KeyConflictDisplayState();
        private KeyConflictDisplayState keyConflictRescanClock { get { return keyConflictDisplay; } }

        KeyCode IKeyConflictHost.Key(int target) { return MultiplayerKey(target); }
        string IKeyConflictHost.Label(int target) { return MultiplayerKeyLabel(target); }
        string IKeyConflictHost.Text(string english, string chinese) { return MenuText(english, chinese); }
        bool IKeyConflictHost.TryInput(PlayerController player, out BraveInput input) { return TryGetBraveInput(player, out input); }
        float IKeyConflictHost.Scale() { return HudScale(); }
        void IKeyConflictHost.Log(string message) { LogBoth(message); }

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

        private KeyCode MultiplayerKey(int target)
        {
            return target == 0 ? cfgToggleKey.Value : target == 1 ? cfgShareKey.Value
                : target == 2 ? cfgInviteKey.Value : target == 3 ? cfgPickupCycleKey.Value
                : DropInfoToggleKey;
        }

        private void CommitRebindKey(int target, KeyCode pressed)
        {
            if (pressed == KeyCode.None || pressed == KeyCode.Escape) return;
            if (target == 0) cfgToggleKey.Value = pressed;
            else if (target == 1) cfgShareKey.Value = pressed;
            else if (target == 2) cfgInviteKey.Value = pressed;
            else if (target == 3) cfgPickupCycleKey.Value = pressed;
            else if (target == 4) cfgDropInfoToggleKey.Value = pressed;
            else return;
            try { Config.Save(); }
            catch (Exception error) { LogBoth("保存按键设置失败: " + error.Message); }
            LogBoth("按键已更新: " + MultiplayerKeyLabel(target) + " = " + pressed);
            RefreshKeyConflicts();
            ShowKeyConflict(target);
        }

        private void TickKeyConflictNotice()
        {
            if (keyConflictRescanClock.IsDue(Time.unscaledTime)) RefreshKeyConflicts();
            if (nativeRebindTarget >= 0 || (multiplayerOptionsMenu != null && multiplayerOptionsMenu.IsVisible)) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.IsPaused || settlementVisible) return;
            for (int target = 0; target < keyConflictDisplay.TargetCount; target++)
                if (Input.GetKeyDown(MultiplayerKey(target))) { ShowKeyConflict(target); }
        }

        private void RefreshKeyConflicts() { keyConflictDisplay.RefreshKeyConflicts(this); }
        private void ShowKeyConflict(int target) { keyConflictDisplay.ShowKeyConflict(this, target); }
        private void DrawKeyConflictNotice() { keyConflictDisplay.DrawKeyConflictNotice(this); }

        // The mod's rebindable keys live in the NATIVE options menu's
        // keyboard-bindings tab (ESC -> options -> keyboard), styled and
        // keyboard-navigated like the native rows.  Clicking a row opens the
        // same native "press a key" modal the game uses; the pressed key is
        // committed through CommitRebindKey and persisted to the config.
        private sealed class KeyOptionsTailState
        {
            internal KeyboardBindingMenuOption multiplayerKeyPanelRow, multiplayerKeyShareRow;
            internal KeyboardBindingMenuOption multiplayerKeyInviteRow, multiplayerKeyCycleRow, multiplayerKeyDropInfoRow;
            internal float nativeRebindArmedAt;
            internal bool multiplayerKeyRowsPending;
        }
        private readonly KeyOptionsTailState keyOptionsTailState = new KeyOptionsTailState();
        private FullOptionsMenuController multiplayerOptionsMenu;
        private int nativeRebindTarget = -1;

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
            foreach (KeyboardBindingMenuOption row in new[] { keyOptionsTailState.multiplayerKeyPanelRow, keyOptionsTailState.multiplayerKeyShareRow,
                keyOptionsTailState.multiplayerKeyInviteRow, keyOptionsTailState.multiplayerKeyCycleRow, keyOptionsTailState.multiplayerKeyDropInfoRow })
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
            keyOptionsTailState.multiplayerKeyPanelRow = keyOptionsTailState.multiplayerKeyShareRow = keyOptionsTailState.multiplayerKeyInviteRow
                = keyOptionsTailState.multiplayerKeyCycleRow = keyOptionsTailState.multiplayerKeyDropInfoRow = null;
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
            if (plugin == null || !plugin.keyOptionsTailState.multiplayerKeyRowsPending) return;
            try
            {
                plugin.keyOptionsTailState.multiplayerKeyRowsPending = false;
                plugin.AddMultiplayerKeyBindingRows(__instance);
            }
            catch (Exception e) { plugin.LogBoth("key binding rows failed: " + e.Message); }
        }

        public void AddMultiplayerKeyBindingRows(FullOptionsMenuController options)
        {
            if (options == null || options.TabKeyboardBindings == null) return;
            if (keyOptionsTailState.multiplayerKeyPanelRow != null)
            {
                RefreshMultiplayerKeyRows();
                LinkMultiplayerKeyRows(options);
                return;
            }
            // df layout throws on inactive hierarchies: only build while the
            // options menu is actually open; otherwise defer to ShowOptionsMenu.
            if (!options.IsVisible)
            {
                keyOptionsTailState.multiplayerKeyRowsPending = true;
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

            keyOptionsTailState.multiplayerKeyPanelRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_panel", MultiplayerKeyRowLabel(0), 0, previous);
            keyOptionsTailState.multiplayerKeyShareRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_share", MultiplayerKeyRowLabel(1), 1, keyOptionsTailState.multiplayerKeyPanelRow);
            // R13.2：开局之后的邀请入口（计划 16.2 第 4 条）。房主常常是进了前厅才去叫好友，
            // 所以这个键必须能在对局里按，并且和其它两个键一样可以在原生设置里改。
            keyOptionsTailState.multiplayerKeyInviteRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_invite", MultiplayerKeyRowLabel(2), 2, keyOptionsTailState.multiplayerKeyShareRow);
            keyOptionsTailState.multiplayerKeyCycleRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_cycle", MultiplayerKeyRowLabel(3), 3, keyOptionsTailState.multiplayerKeyInviteRow);
            keyOptionsTailState.multiplayerKeyDropInfoRow = BuildMultiplayerKeyRow(parent, prefab,
                "EtgmKeyBindingRow_dropinfo", MultiplayerKeyRowLabel(4), 4, keyOptionsTailState.multiplayerKeyCycleRow);
            RefreshMultiplayerKeyRows();
            LinkMultiplayerKeyRows(options);
            LogBoth("Multiplayer key rows added to the native options menu: panel, share, invite, pickup cycle, info panel.");
        }

        private static string MultiplayerKeyRowLabel(int target)
        {
            switch (target)
            {
                case 0: return MenuText("Network Panel (Co-op)", "网络面板（联机）");
                case 1: return MenuText("Share Loadout (Co-op)", "装备公开（联机）");
                case 2: return MenuText("Invite Friends (Steam)", "邀请好友（Steam）");
                case 3: return MenuText("Cycle Drop (Co-op)", "切换掉落物（联机）");
                default: return MenuText("Toggle Info Panel (Co-op)", "左侧图鉴开关（联机）");
            }
        }

        private void LinkMultiplayerKeyRows(FullOptionsMenuController options)
        {
            KeyboardBindingMenuOption previous = null;
            foreach (KeyboardBindingMenuOption row in options.TabKeyboardBindings.GetComponentsInChildren<KeyboardBindingMenuOption>(true))
                if (row != null && row != keyOptionsTailState.multiplayerKeyPanelRow && row != keyOptionsTailState.multiplayerKeyShareRow
                    && row != keyOptionsTailState.multiplayerKeyInviteRow && row != keyOptionsTailState.multiplayerKeyCycleRow
                    && row != keyOptionsTailState.multiplayerKeyDropInfoRow)
                    previous = row;
            if (previous != null)
            {
                previous.KeyButton.GetComponent<UIKeyControls>().down = keyOptionsTailState.multiplayerKeyPanelRow.KeyButton;
                previous.AltKeyButton.GetComponent<UIKeyControls>().down = keyOptionsTailState.multiplayerKeyPanelRow.KeyButton;
                keyOptionsTailState.multiplayerKeyPanelRow.KeyButton.GetComponent<UIKeyControls>().up = previous.KeyButton;
            }
            keyOptionsTailState.multiplayerKeyDropInfoRow.KeyButton.GetComponent<UIKeyControls>().down = options.PrimaryConfirmButton;
            options.PrimaryConfirmButton.GetComponent<UIKeyControls>().up = keyOptionsTailState.multiplayerKeyDropInfoRow.KeyButton;
            options.PrimaryCancelButton.GetComponent<UIKeyControls>().up = keyOptionsTailState.multiplayerKeyDropInfoRow.KeyButton;
            options.PrimaryResetDefaultsButton.GetComponent<UIKeyControls>().up = keyOptionsTailState.multiplayerKeyDropInfoRow.KeyButton;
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
                    secondary.Text = string.IsNullOrEmpty(keyConflictDisplay.ConflictAt(target))
                        ? MenuText("Esc to cancel; native game bindings stay untouched", "Esc 取消；不会修改游戏原生按键")
                        : keyConflictDisplay.ConflictAt(target);
                }
            }
            catch (Exception) { }
            nativeRebindTarget = target;
            keyOptionsTailState.nativeRebindArmedAt = Time.unscaledTime;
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
            if (Time.unscaledTime - keyOptionsTailState.nativeRebindArmedAt < 0.25f) return;
            if (!Input.anyKeyDown) return;
            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
            {
                if (key == KeyCode.None || !Input.GetKeyDown(key)) continue;
                if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6) continue;
                if (key == KeyCode.Escape)
                {
                    lobbyPanelInput.ConsumeEscape(Time.frameCount);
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
            if (keyOptionsTailState.multiplayerKeyPanelRow != null)
            {
                if (keyOptionsTailState.multiplayerKeyPanelRow.CommandLabel != null)
                    keyOptionsTailState.multiplayerKeyPanelRow.CommandLabel.Text = MultiplayerKeyRowLabel(0);
                if (keyOptionsTailState.multiplayerKeyPanelRow.KeyButton != null)
                    keyOptionsTailState.multiplayerKeyPanelRow.KeyButton.Text = cfgToggleKey.Value.ToString();
            }
            if (keyOptionsTailState.multiplayerKeyShareRow != null)
            {
                if (keyOptionsTailState.multiplayerKeyShareRow.CommandLabel != null)
                    keyOptionsTailState.multiplayerKeyShareRow.CommandLabel.Text = MultiplayerKeyRowLabel(1);
                if (keyOptionsTailState.multiplayerKeyShareRow.KeyButton != null)
                    keyOptionsTailState.multiplayerKeyShareRow.KeyButton.Text = cfgShareKey.Value.ToString();
            }
            if (keyOptionsTailState.multiplayerKeyInviteRow != null)
            {
                if (keyOptionsTailState.multiplayerKeyInviteRow.CommandLabel != null)
                    keyOptionsTailState.multiplayerKeyInviteRow.CommandLabel.Text = MultiplayerKeyRowLabel(2);
                if (keyOptionsTailState.multiplayerKeyInviteRow.KeyButton != null)
                    keyOptionsTailState.multiplayerKeyInviteRow.KeyButton.Text = cfgInviteKey.Value.ToString();
            }
            if (keyOptionsTailState.multiplayerKeyCycleRow != null)
            {
                if (keyOptionsTailState.multiplayerKeyCycleRow.CommandLabel != null)
                    keyOptionsTailState.multiplayerKeyCycleRow.CommandLabel.Text = MultiplayerKeyRowLabel(3);
                if (keyOptionsTailState.multiplayerKeyCycleRow.KeyButton != null)
                    keyOptionsTailState.multiplayerKeyCycleRow.KeyButton.Text = cfgPickupCycleKey.Value.ToString();
            }
            if (keyOptionsTailState.multiplayerKeyDropInfoRow != null)
            {
                if (keyOptionsTailState.multiplayerKeyDropInfoRow.CommandLabel != null)
                    keyOptionsTailState.multiplayerKeyDropInfoRow.CommandLabel.Text = MultiplayerKeyRowLabel(4);
                if (keyOptionsTailState.multiplayerKeyDropInfoRow.KeyButton != null)
                    keyOptionsTailState.multiplayerKeyDropInfoRow.KeyButton.Text = DropInfoToggleKey.ToString();
            }
        }
    }
}
