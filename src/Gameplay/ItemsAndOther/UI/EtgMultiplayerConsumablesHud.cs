using System;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 计划 14.4 的最后一项：ConsumablesHud hook **只在有效的联机会话里**生效。
        //
        // 原生只会在前厅**隐藏**左上角的硬币计数：`GameUIRoot.UpdatePlayerConsumables` 的前厅分支在
        // 元货币为 0 时把标签和图标藏起来，此后没有任何路径再把它们显出来——于是"存档里没有前厅余额"
        // 的账号会在整局游戏里看不到钱。本 mod 里每个人有自己的钱包，这一条就直接表现为"客户端看不见
        // 自己的金币"。
        //
        // 这一版的规矩（都是上一版缺的）：
        //   * 只在**有效联机会话**（前厅之外 + `sessionStarted`）里改可见性；单机、前厅、加载中一概不碰；
        //   * 进会话前先**记住**原生当时的可见性，退出/不在会话时原样还原，
        //     不把"进过联机"这件事留在用户的单机界面上；
        //   * 每一帧只做必要的事：可见性已经对就不再写（`consumablesHudWrites` 只记真正的写），
        //     不做"每帧覆盖所有 UI"；
        //   * 只动硬币标签与它的图标；键/特殊钥匙/Blank 面板一概不碰（那是原生布局，我们要的是
        //     "被藏起来的东西重新看得见"，不是重排 HUD）。
        private sealed class ConsumablesHudLocalState
        {
            public bool consumablesHudCached;
            public bool consumablesHudModifiedByUs;
            public bool consumablesHudSpriteLookupAttempted;
            public float consumablesHudSpriteRetryAt;
            public GameUIRoot consumablesHudCachedUiRoot;
            public dfLabel consumablesHudCachedLabel;
            public dfSprite consumablesHudCachedSprite;
            public bool consumablesHudCoinLabelVisible = true;
            public bool consumablesHudCoinSpriteVisible = true;
            public long consumablesHudWrites;
            public long consumablesHudRestores;
            // `acted` = 会话内**真的检查/必要时写**的帧；`idle` = 不在会话里（前厅/单机/未开局）的帧。
            // 两个计数分开，测试才能说清"前厅那一档一帧都没动过 UI"，而不是把"看过"也算成"动过"。
            public long consumablesHudActedFrames;
            public long consumablesHudIdleFrames;
            public float consumablesHudFoyerSince = -1f;
            public GameManager.LevelOverrideState? consumablesHudLastState;
        }
        private readonly ConsumablesHudLocalState consumablesHudLocalState = new ConsumablesHudLocalState();
        // #E4: C# 5 DynamicMethod(skipVisibility: true) accessors with FieldInfo fallback (safe on Unity 2017.4 Mono 2.0).
        private static readonly FieldInfo dfControlRawVisibleField = AccessTools.Field(typeof(dfControl), "isVisible");
        private static readonly FieldInfo uiRootCoinSpriteField = AccessTools.Field(typeof(GameUIRoot), "p_playerCoinSprite");
        private static readonly Func<dfControl, bool> dfControlRawVisibleGetter = BuildDfControlRawVisibleGetter();
        private static readonly Func<GameUIRoot, dfSprite> uiRootCoinSpriteGetter = BuildUiRootCoinSpriteGetter();

        private static Func<dfControl, bool> BuildDfControlRawVisibleGetter()
        {
            try
            {
                FieldInfo field = dfControlRawVisibleField;
                if (field != null && field.FieldType == typeof(bool))
                {
                    DynamicMethod dm = new DynamicMethod("EtgmGetDfControlIsVisible", typeof(bool),
                        new Type[] { typeof(dfControl) }, typeof(dfControl), true);
                    ILGenerator il = dm.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldfld, field);
                    il.Emit(OpCodes.Ret);
                    return (Func<dfControl, bool>)dm.CreateDelegate(typeof(Func<dfControl, bool>));
                }
            }
            catch (Exception) { }
            return null;
        }

        private static Func<GameUIRoot, dfSprite> BuildUiRootCoinSpriteGetter()
        {
            try
            {
                FieldInfo field = uiRootCoinSpriteField;
                if (field != null && field.FieldType == typeof(dfSprite))
                {
                    DynamicMethod dm = new DynamicMethod("EtgmGetUiRootCoinSprite", typeof(dfSprite),
                        new Type[] { typeof(GameUIRoot) }, typeof(GameUIRoot), true);
                    ILGenerator il = dm.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldfld, field);
                    il.Emit(OpCodes.Ret);
                    return (Func<GameUIRoot, dfSprite>)dm.CreateDelegate(typeof(Func<GameUIRoot, dfSprite>));
                }
            }
            catch (Exception) { }
            return null;
        }

        private static bool GetControlRawVisible(dfControl control)
        {
            if (control == null) return false;
            if (dfControlRawVisibleGetter != null) return dfControlRawVisibleGetter(control);
            return control.IsVisible;
        }

        private void InstallConsumablesHudHooks(Harmony harmony)
        {
            MethodInfo update = AccessTools.Method(typeof(GameUIRoot), "UpdatePlayerConsumables");
            if (update != null)
                harmony.Patch(update, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ConsumablesHudPostfix")));
            LogBoth("Coin counter visibility hook applied (per-player wallet display).");
        }

        // 联机会话里才切：前厅是原生自己的元货币显示，单机根本不是我们的场景。
        // 判据只看**游戏自己的状态**，不看 `sessionStarted`：那一面旗在"协调重开到前厅"之后
        // 由别的路径负责清（实测 `20260918-102734-724`：`IsFoyer` 已经是真、玩家也确实回到了
        // 前厅，插件那一面旗还是开的，于是前厅里照样"在场"）。作用域这件事不该依赖别人的旗。
        private bool ConsumablesHudShouldShow()
        {
            if (!GameManager.HasInstance) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Dungeon == null || gm.IsLoadingLevel) return false;
            if (gm.IsFoyer || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.FOYER)
                return false;
            PlayerController player = gm.PrimaryPlayer;
            if (player == null || player.healthHaver == null) return false;
            return true;
        }

        // 进入"非联机画面"（前厅/单机菜单）那一刻复位：下一次进地牢重新采样原生可见性。
        private void TickConsumablesHudScope()
        {
            if (!GameManager.HasInstance) return;
            GameManager gm = GameManager.Instance;
            bool inRun = ConsumablesHudShouldShow();
            if (inRun) { consumablesHudLocalState.consumablesHudFoyerSince = -1f; return; }
            if (gm == null || (!gm.IsFoyer && gm.CurrentLevelOverrideState
                != GameManager.LevelOverrideState.FOYER)) return;
            if (consumablesHudLocalState.consumablesHudFoyerSince < 0f) consumablesHudLocalState.consumablesHudFoyerSince = Time.unscaledTime;
            if (Time.unscaledTime - consumablesHudLocalState.consumablesHudFoyerSince < 0.5f) return;
            if (consumablesHudLocalState.consumablesHudCached) ResetConsumablesHudSession();
        }

        public static void ConsumablesHudPostfix(GameUIRoot __instance, PlayerConsumables playerConsumables)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            // 原生这个方法是**事件驱动**的：`PlayerController` 只在拾取、换钥匙、进出前厅这些时刻
            // 调它，跑图途中根本不调（实测 `20260918-101201-366`：会话里 `active=0 writes=0`，
            // 只有退出时那几次还原）。所以作用域这一件事必须由插件自己的每帧钩子驱动；这个 postfix
            // 只负责"原生真的调过、顺手保持作用域"的那一半。
            plugin.TickConsumablesHud(__instance);
        }

        // 每帧（`EtgMultiplayerPlugin.Update` 里调用）：会话内在场就把被原生藏起来的硬币计数显出来，
        // 会话外/前厅/单机一律还原。每帧只做**必要**的写。
        private void TickConsumablesHud(GameUIRoot ui)
        {
            if (ui == null) return;
            dfLabel label = ui.p_playerCoinLabel;
            if (label == null) return;
            if (consumablesHudLocalState.consumablesHudCachedUiRoot != ui)
            {
                consumablesHudLocalState.consumablesHudCachedUiRoot = ui;
                consumablesHudLocalState.consumablesHudCachedLabel = null;
                consumablesHudLocalState.consumablesHudCachedSprite = null;
                consumablesHudLocalState.consumablesHudSpriteLookupAttempted = false;
                consumablesHudLocalState.consumablesHudSpriteRetryAt = 0f;
            }
            dfSprite sprite = consumablesHudLocalState.consumablesHudCachedSprite;
            bool needLookup = consumablesHudLocalState.consumablesHudCachedLabel != label
                || (sprite == null && (!consumablesHudLocalState.consumablesHudSpriteLookupAttempted || Time.unscaledTime >= consumablesHudLocalState.consumablesHudSpriteRetryAt));
            if (needLookup)
            {
                sprite = null;
                try
                {
                    if (uiRootCoinSpriteGetter != null) sprite = uiRootCoinSpriteGetter(ui);
                    else if (uiRootCoinSpriteField != null) sprite = uiRootCoinSpriteField.GetValue(ui) as dfSprite;
                    if (sprite == null && label.Parent != null)
                        sprite = label.Parent.GetComponentInChildren<dfSprite>();
                }
                catch (Exception) { }
                consumablesHudLocalState.consumablesHudCachedLabel = label;
                consumablesHudLocalState.consumablesHudCachedSprite = sprite;
                consumablesHudLocalState.consumablesHudSpriteLookupAttempted = true;
                consumablesHudLocalState.consumablesHudSpriteRetryAt = sprite == null ? Time.unscaledTime + 1.0f : 0f;
            }
            // 进会话之前先记住原生当时的样子（一次就够，之后每帧都用它做还原基准）。
            if (!consumablesHudLocalState.consumablesHudCached)
            {
                consumablesHudLocalState.consumablesHudCoinLabelVisible = GetControlRawVisible(label);
                consumablesHudLocalState.consumablesHudCoinSpriteVisible = sprite == null || GetControlRawVisible(sprite);
                consumablesHudLocalState.consumablesHudCached = true;
            }
            if (ConsumablesHudShouldShow())
            {
                // 诊断：作用域一旦判错，第一件要看清的就是"判的时候游戏在哪"——`IsFoyer` 与覆盖态
                // 分别是什么。只在状态**变化**时打一行，不是每帧。
                GameManager.LevelOverrideState state = GameManager.Instance.CurrentLevelOverrideState;
                if (state != consumablesHudLocalState.consumablesHudLastState)
                {
                    consumablesHudLocalState.consumablesHudLastState = state;
                    LogBoth("Consumables HUD scope -> " + state.ToString() + " (sessionStarted=" + sessionStarted
                        + " epoch=" + sessionEpoch + " floor=" + myFloor + ")");
                }
                consumablesHudLocalState.consumablesHudActedFrames++;
                // #E4: Yield for this frame if parent container is intentionally hidden (cutscene / 3rd-party HUD mod).
                if (label.Parent != null && !GetControlRawVisible(label.Parent)) return;
                if (!GetControlRawVisible(label))
                {
                    label.IsVisible = true;
                    consumablesHudLocalState.consumablesHudModifiedByUs = true;
                    consumablesHudLocalState.consumablesHudWrites++;
                }
                if (sprite != null && (sprite.Parent == null || GetControlRawVisible(sprite.Parent))
                    && !GetControlRawVisible(sprite))
                {
                    sprite.IsVisible = true;
                    consumablesHudLocalState.consumablesHudModifiedByUs = true;
                    consumablesHudLocalState.consumablesHudWrites++;
                }
                return;
            }
            // 不在会话里：把**我们改过的**东西还回原生状态（用户单机界面上不该留下联机的痕迹）。
            consumablesHudLocalState.consumablesHudIdleFrames++;
            if (consumablesHudLocalState.consumablesHudCached && (consumablesHudLocalState.consumablesHudModifiedByUs || GetControlRawVisible(label) != consumablesHudLocalState.consumablesHudCoinLabelVisible))
            {
                if (GetControlRawVisible(label) != consumablesHudLocalState.consumablesHudCoinLabelVisible)
                {
                    label.IsVisible = consumablesHudLocalState.consumablesHudCoinLabelVisible;
                    consumablesHudLocalState.consumablesHudRestores++;
                }
                if (sprite != null && GetControlRawVisible(sprite) != consumablesHudLocalState.consumablesHudCoinSpriteVisible)
                {
                    sprite.IsVisible = consumablesHudLocalState.consumablesHudCoinSpriteVisible;
                    consumablesHudLocalState.consumablesHudRestores++;
                }
                consumablesHudLocalState.consumablesHudModifiedByUs = false;
            }
        }

        // 会话结束/换局时复位：下一次进联机重新采样原生状态。
        private void ResetConsumablesHudSession()
        {
            consumablesHudLocalState.consumablesHudCached = false;
            consumablesHudLocalState.consumablesHudModifiedByUs = false;
            consumablesHudLocalState.consumablesHudSpriteLookupAttempted = false;
            consumablesHudLocalState.consumablesHudSpriteRetryAt = 0f;
            consumablesHudLocalState.consumablesHudCachedUiRoot = null;
            consumablesHudLocalState.consumablesHudCachedLabel = null;
            consumablesHudLocalState.consumablesHudCachedSprite = null;
            consumablesHudLocalState.consumablesHudActedFrames = 0;
            consumablesHudLocalState.consumablesHudIdleFrames = 0;
        }
    }
}
