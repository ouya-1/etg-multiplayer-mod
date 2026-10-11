using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// R10.3（13.5 带掉落行）诊断：定位"只存在于权威端的那枚金币是谁造的"。
// 这一支只在 `-etgm-four-scenario deaths` 下安装，只记录、不改行为：任何从 `SpawnManager.SpawnDebris`
// 或 `LootEngine.SpewLoot` 出来且带 `CurrencyPickup` 的对象，以及 LootEngine 三个造币入口的命中，
// 都记一条（栈回溯限流 4 条）。产品自己的钩子看不到那枚币，所以要看它到底从哪条路出来。
public sealed partial class FourPlayerScenario
{
    private static long coinTraceDebrisCoins, coinTraceSpewCoins, coinTraceSpawnItemCoins, coinTraceCurrencyEntries;
    private static int coinTraceStacks;
    private Harmony coinTraceHarmony;

    private void InstallCoinTraceHooks()
    {
        string scenarioArg = Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario");
        WriteCoinTrace("COIN-TRACE entering install: scenario=" + (scenarioArg ?? "null")
            + " activeScenario=" + (activeScenario != null ? 1 : 0));
        if (scenarioArg != "deaths") return;
        coinTraceHarmony = new Harmony("com.local.etg.multiplayer.fourtest.cointrace");
        MethodInfo debris = AccessTools.Method(typeof(SpawnManager), "SpawnDebris",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
        if (debris != null)
            coinTraceHarmony.Patch(debris,
                postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("CoinTraceDebris")));
        MethodInfo spawnItem = AccessTools.Method(typeof(LootEngine), "SpawnItem");
        if (spawnItem != null)
            coinTraceHarmony.Patch(spawnItem,
                postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("CoinTraceSpawnItem")));
        int spew = 0;
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(LootEngine)))
        {
            if (method.Name != "SpewLoot") continue;
            // 两个重载的返回类型不同（`DebrisObject` 与 `List<DebrisObject>`），postfix 必须按返回类型
            // 分派：混用会让 Harmony 在安装阶段抛"__result 类型不匹配"，整支追踪都装不上（本轮实测）。
            string postfix = method.ReturnType == typeof(List<DebrisObject>) ? "CoinTraceSpewList" : "CoinTraceSpew";
            coinTraceHarmony.Patch(method,
                postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod(postfix)));
            spew++;
        }
        int currency = 0;
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(LootEngine)))
        {
            if (method.Name != "SpawnCurrency" && method.Name != "SpawnCurrencyManual") continue;
            coinTraceHarmony.Patch(method,
                prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("CoinTraceCurrencyEntry")));
            currency++;
        }
        WriteCoinTrace("COIN-TRACE hooks installed debris=" + (debris != null ? 1 : 0)
            + " spawnItem=" + (spawnItem != null ? 1 : 0) + " spew=" + spew + " currencyEntries=" + currency);
    }

    private static void WriteCoinTrace(string line)
    {
        if (activeScenario != null) activeScenario.Log(line);
        else Debug.Log("[EtG Four Player Scenario] " + line);
    }

    private static void NoteCoinTrace(GameObject result, string source, ref long counter)
    {
        if (result == null) return;
        CurrencyPickup coin = result.GetComponent<CurrencyPickup>();
        if (coin == null) return;
        counter++;
        if (coinTraceStacks >= 4) return;
        coinTraceStacks++;
        WriteCoinTrace("COIN-TRACE " + source + " coin id=" + coin.PickupObjectId
            + " value=" + coin.currencyValue + " at=" + coin.transform.position
            + "\n" + Environment.StackTrace);
    }

    public static void CoinTraceDebris(GameObject __result)
    {
        if (__result == null) return;
        CurrencyPickup coin = __result.GetComponent<CurrencyPickup>();
        if (coin == null) return;
        coinTraceDebrisCoins++;
        // 关键诊断**写文件**而不是打日志：`LogBoth` 会走 `ProfileLog()`，在关卡生成期与握手窗口里会抛
        // 空引用并把异常传回原生调用者（本轮实测：连续几次运行在最早期阶段 connections=1）。写文件不带
        // Unity/BepInEx 日志路径，安全。
        try
        {
            FourPlayerScenario scenario = activeScenario;
            if (scenario == null) return;
            string line = DateTime.Now.ToString("HH:mm:ss.fff")
                + "	coin=" + coin.PickupObjectId
                + "	value=" + coin.currencyValue
                + "	session=" + (scenario.Field<bool>("sessionStarted") ? 1 : 0)
                + "	spawning=" + (scenario.Field<bool>("spawningSharedPickup") ? 1 : 0)
                + "	client=" + (scenario.Field<bool>("IsClient") ? 1 : 0)
                + "	loading=" + (scenario.IsLoadingNow() ? 1 : 0)
                + "	registered=" + (scenario.CoinRegistered(coin) ? 1 : 0)
                + "	entries=" + coinTraceCurrencyEntries
                + "	at=" + coin.transform.position;
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(scenario.root, "coin-trace.tsv"), line + System.Environment.NewLine);
        }
        catch (Exception) { }
    }

    // 关卡状态（与产品 `IsLoadingLevelForCoins` 同一判据），供上面的判定读取。
    private bool IsLoadingNow()
    {
        GameManager gm = GameManager.Instance;
        return gm == null || gm.IsFoyer || gm.IsLoadingLevel;
    }

    // 这枚币在产品的货币登记表里有没有（金币登记在 currency 侧，不在装备用的 netPickupsByObject 里）。
    private bool CoinRegistered(CurrencyPickup coin)
    {
        try
        {
            IDictionary byObject = Map("coinIdByObject");
            return byObject != null && byObject.Contains(coin.GetInstanceID());
        }
        catch (Exception) { return false; }
    }

    public static void CoinTraceSpawnItem(DebrisObject __result)
    {
        if (__result == null) return;
        CoinTraceSpawnItemResult(__result.gameObject);
    }

    private static void CoinTraceSpawnItemResult(GameObject result)
    {
        NoteCoinTrace(result, "spawnItem", ref coinTraceSpawnItemCoins);
    }

    public static void CoinTraceSpew(DebrisObject __result)
    {
        if (__result == null) return;
        NoteCoinTrace(__result.gameObject, "spew", ref coinTraceSpewCoins);
    }

    public static void CoinTraceSpewList(List<DebrisObject> __result)
    {
        if (__result == null) return;
        for (int i = 0; i < __result.Count; i++)
            if (__result[i] != null) NoteCoinTrace(__result[i].gameObject, "spew", ref coinTraceSpewCoins);
    }

    public static void CoinTraceCurrencyEntry()
    {
        coinTraceCurrencyEntries++;
    }

    private void ReportCoinTrace(string stage)
    {
        Log("COIN-TRACE " + stage + " role=" + role
            + " debrisCoins=" + coinTraceDebrisCoins + " spawnItemCoins=" + coinTraceSpawnItemCoins
            + " spewCoins=" + coinTraceSpewCoins + " currencyEntries=" + coinTraceCurrencyEntries
            + " stacks=" + coinTraceStacks);
    }
}
