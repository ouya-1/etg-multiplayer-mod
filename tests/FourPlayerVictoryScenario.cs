using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Dungeonator;
using EtgMultiplayer;

public sealed partial class FourPlayerScenario
{
    private IEnumerator RunFinalVictoryScenario()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        Check(player != null, "final victory test has a native local player");
        if (failed) yield break;
        player.SetInputOverride("etgm-four-test");
        Mark("victory-flow-ready");
        yield return WaitFor("final victory flow ready on four ends",
            delegate { return AllMarked("victory-flow-ready"); }, 30f);
        if (failed) yield break;

        // Load the native final-floor flow, then test its settlement entry.
        // This scenario does not certify a complete Lich kill.
        if (role == "A")
            GameManager.Instance.LoadCustomLevel("tt_bullethell");
        yield return WaitFor("native Lich boss appears", delegate
        {
            return UnityEngine.Object.FindObjectOfType<LichDeathController>() != null;
        }, 90f);
        if (failed) yield break;
        LichDeathController lichAtEntry = UnityEngine.Object.FindObjectOfType<LichDeathController>();
        RoomHandler lichRoom = lichAtEntry == null ? null : lichAtEntry.aiActor.ParentRoom;
        object victoryAssembly = lichRoom == null ? null
            : typeof(EtgMultiplayerPlugin).GetMethod("GetBossAssembly", Hidden)
                .Invoke(mod, new object[] { lichRoom });
        Check(victoryAssembly != null && Value<bool>(victoryAssembly, "bound"),
            "final Lich room has the native multiplayer boss assembly gate");
        if (failed) yield break;
        Mark("victory-boss-ready");
        yield return WaitFor("final Lich ready on four ends",
            delegate { return AllMarked("victory-boss-ready"); }, 30f);
        if (failed) yield break;

        LichDeathController lich = UnityEngine.Object.FindObjectOfType<LichDeathController>();
        Check(lich != null && lich.healthHaver != null && lich.healthHaver.IsBoss,
            "native final Lich is present before direct victory trigger on " + role);
        AmmonomiconController controller = AmmonomiconController.ForceInstance;
        Check(controller != null, "native Ammonomicon controller is available for victory trigger on " + role);
        if (failed) yield break;
        // 直接调用游戏自己的胜利结算入口。每端都验本端原生页与后台共享表；
        // Harmony 登记原生页 ownership，原版胜利页仍由游戏自己打开。
        // 这个用例验证的是通关结算入口，不把它写成一次真实 Lich 击杀验收。
        controller.OpenAmmonomicon(true, true);
        Log("FINAL-VICTORY direct native OpenAmmonomicon(true,true) invoked on " + role);

        yield return WaitFor("native victory settlement finalized", delegate
        {
            return Field<bool>("settlementFinalized");
        }, 120f);
        Check(Field<bool>("settlementFinalized"),
            "native victory entry reaches a finalized multiplayer settlement on " + role);
        Check(Field<byte>("settlementReason") == 2,
            "native victory entry uses settlement reason=通关 on " + role);
        Check(Field<long>("deathSummaryPagesSeen") > 0,
            "native victory entry opens the native death page on " + role);
        Check(Field<bool>("nativeDeathPageOwnsSettlement") && !Field<bool>("settlementVisible"),
            "native victory page owns the front UI on " + role);
        Check(Field<string>("deathSummaryOpenReport") == "native-victory",
            "each end keeps its native victory page in front on " + role);
        Log("FINAL-VICTORY role=" + role + " finalized=" + Field<bool>("settlementFinalized")
            + " reason=" + Field<byte>("settlementReason") + " nativePages="
            + Field<long>("deathSummaryPagesSeen") + " nativePage="
            + Field<bool>("nativeDeathPageOwnsSettlement") + " visible="
            + Field<bool>("settlementVisible") + " report=" + Field<string>("deathSummaryOpenReport"));
        File.WriteAllText(Path.Combine(directory, "final-victory.tsv"),
            "role\tfinalized\treason\tnativePages\tnativePage\tvisible\treport\n"
            + role + "\t" + (Field<bool>("settlementFinalized") ? "1" : "0")
            + "\t" + Field<byte>("settlementReason")
            + "\t" + Field<long>("deathSummaryPagesSeen")
            + "\t" + (Field<bool>("nativeDeathPageOwnsSettlement") ? "1" : "0")
            + "\t" + (Field<bool>("settlementVisible") ? "1" : "0")
            + "\t" + Field<string>("deathSummaryOpenReport") + "\n");
        yield return LifeBarrier("final-victory-done");
        yield return Capture("victory-team-settlement");
        yield return LifeBarrier("victory-settlement-captured");
        if (failed) yield break;
        // Retire only the fixture's own lock; product/native locks remain observable.
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        if (role == "A") Invoke("RestartToFoyer");
        float nextReturnProbe = 0f;
        yield return WaitFor("victory returns connected party to native foyer", delegate
        {
            if (Time.realtimeSinceStartup >= nextReturnProbe)
            {
                nextReturnProbe = Time.realtimeSinceStartup + 3f;
                Log("VICTORY-RETURN " + DescribeWorld()
                    + " fade=" + (Pixelator.Instance == null ? -1f : Pixelator.Instance.fade)
                    + " selecting=" + GameManager.Instance.IsSelectingCharacter
                    + " menu=" + Foyer.DoMainMenu + " ready=" + ReadyPlayers(0));
                PlayerController returning = GameManager.Instance.PrimaryPlayer;
                if (returning != null)
                {
                    Log("VICTORY-RETURN overrides=" + BossCaseInputOverrideOwners(returning));
                }
            }
            return GameManager.HasInstance && GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel
                && !Field<bool>("sessionStarted") && ReadyPlayers(0)
                && Pixelator.Instance != null && Pixelator.Instance.fade >= 0.99f
                && GameManager.Instance.PrimaryPlayer != null
                && !GameManager.Instance.PrimaryPlayer.IsInputOverridden
                && GameManager.Instance.PrimaryPlayer.CurrentInputState == PlayerInputState.FoyerInputOnly;
        }, 90f);
        if (failed) yield return Capture("victory-return-failed");
        if (failed) yield break;
        Check(!Field<bool>("settlementVisible"), "previous settlement is retired");
        yield return LifeBarrier("victory-foyer-visible");
        if (failed) yield break;
        yield return Capture("victory-return-foyer");
        yield return LifeBarrier("victory-foyer-captured");
        if (failed) yield break;
        yield return AssembleNativeFoyer(438271);
        yield return WaitFor("next run after victory", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 90f);
        if (failed) yield break;
        yield return WaitFor("next run is visible", delegate
        {
            return Pixelator.Instance != null && Pixelator.Instance.fade >= 0.99f;
        }, 15f);
        if (failed) yield break;
        yield return Capture("victory-next-run");
        yield return LifeBarrier("victory-next-run-ready");
    }
}
