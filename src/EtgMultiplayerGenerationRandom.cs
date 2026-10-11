using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // 2026-09-26 本机双开实测：两端布局指纹一致（07E49B5E），但同一房间里的墙面装饰、桶、桌子位置不同，
    // 于是客户端推桌子时 `Environment target ... found=False`、主机拒绝 unknown id。
    //
    // 原因：`Dungeon.Regenerate` 在第一步 `UnityEngine.Random.InitState(dSeed)` 后，布局（BraveRandom，
    // 同步完成）两端一致；但随后的 `DungeonData.Apply` / 组装 / 后处理是**分帧协程**，每次 `yield` 之间
    // 其他任何代码（原生特效、UI、本 mod）调用 `UnityEngine.Random` 都会推进同一个全局序列，
    // 而每个进程的帧间消耗量不同 ⇒ 装饰与可放置物的随机序列错位。
    //
    // 修复：联机会话中把 `Regenerate` 的枚举器包一层——每一步 MoveNext 前恢复"生成专用"的随机状态，
    // 结束后保存它并把全局状态还给外部代码。生成过程看到的是一条不被打断的序列，与帧数、帧间逻辑无关。
    public partial class EtgMultiplayerPlugin
    {
        private static long isolatedGenerationRuns;

        private void InstallGenerationRandomHooks(Harmony harmony)
        {
            MethodInfo regenerate = AccessTools.Method(typeof(Dungeonator.Dungeon), "Regenerate", new Type[] { typeof(bool) });
            if (regenerate == null) { LogBoth("GEN-RANDOM hook target missing: Dungeon.Regenerate"); return; }
            harmony.Patch(regenerate, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                "IsolateRegenerateRandom", BindingFlags.Public | BindingFlags.Static)));
            MethodInfo preload = AccessTools.Method(typeof(GameManager), "LoadNextLevelAsync_CR",
                new Type[] { typeof(GameLevelDefinition) });
            if (preload == null) throw new MissingMethodException("GameManager", "LoadNextLevelAsync_CR");
            harmony.Patch(preload, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "IsolatePreloadRandom"));
            InstallNativeGenerationTraceHooks(harmony);
            LogBoth("Generation random isolation hooks applied (background layout and Dungeon.Regenerate).");
        }

        public static void IsolatePreloadRandom(ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__result == null || plugin == null || !plugin.sessionStarted) return;
            plugin.LogBoth("GEN-RANDOM isolating GameManager.LoadNextLevelAsync_CR");
            __result = plugin.TraceNativeGeneration(new RandomIsolatedEnumerator(__result),
                "GameManager.LoadNextLevelAsync_CR", __result);
        }

        public static void IsolateRegenerateRandom(Dungeonator.Dungeon __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__result == null || plugin == null || !plugin.sessionStarted) return;
            if (plugin.generationAssemblyOpen) plugin.generationAssemblyDungeon = __instance;
            isolatedGenerationRuns++;
            plugin.LogBoth("GEN-RANDOM isolating Dungeon.Regenerate run=" + isolatedGenerationRuns);
            __result = plugin.TraceNativeGeneration(new RandomIsolatedEnumerator(__result),
                "Dungeon.Regenerate", __result);
        }

        private sealed class RandomIsolatedEnumerator : IEnumerator, IDisposable
        {
            private readonly IEnumerator inner;
            private UnityEngine.Random.State generationState;
            private bool hasState;

            public RandomIsolatedEnumerator(IEnumerator inner) { this.inner = inner; }

            public object Current { get { return inner.Current; } }

            public bool MoveNext()
            {
                UnityEngine.Random.State outer = UnityEngine.Random.state;
                if (hasState) UnityEngine.Random.state = generationState;
                try { return inner.MoveNext(); }
                finally
                {
                    generationState = UnityEngine.Random.state;
                    hasState = true;
                    UnityEngine.Random.state = outer;
                }
            }

            public void Reset() { inner.Reset(); hasState = false; }

            public void Dispose()
            {
                IDisposable disposable = inner as IDisposable;
                if (disposable == null) return;
                UnityEngine.Random.State outer = UnityEngine.Random.state;
                if (hasState) UnityEngine.Random.state = generationState;
                try { disposable.Dispose(); }
                finally { UnityEngine.Random.state = outer; }
            }
        }
    }
}
