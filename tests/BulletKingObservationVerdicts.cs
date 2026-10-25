// #77 子弹王观察器判据（纯逻辑：不引用 UnityEngine / 游戏类型 / 共享夹具）。
//
// 为什么单独一个文件：Lead 硬规则要求「开窗前先交观察器离线自证」——
// 观察器是桩时，窗再干净也只能产出 INCOMPLETE(native-presentation-not-implemented)。
// 因此把「采样读数 → 收据里的 N1..N5」这段判断从 Unity 代码里拆出来，
// 让离线门（tests/test_bulletking_presentation.ps1 的 csc 分支）能用**合成读数**逐字段验证。
//
// 语义约定（Lead 2026-10-25，与 gull 已验证形态一致）：
//   * 观察器从未进入 Boss 房 ⇒ 全部 `unobserved(phase-absent:never-entered-boss-room)`；
//   * 进了房但一次都没采到 ⇒ `unobserved(phase-absent:no-samples)`；
//   * 某相位确实没发生 ⇒ `unobserved(phase-absent:<具体原因>)`；
//   * 输入被删/破坏 ⇒ `MISSING(input-dropped)`；
//   * `unobserved(not-implemented)` 永远不出现——它只适用于「进了房但驱动返回未实现」，本观察器不返回它。
using System;
using System.Globalization;
using System.Text;

// >>> BK-VERDICT-BEGIN (shared block: keep byte-identical with tests/BulletKingObservationVerdicts.cs)
public sealed class BulletKingReadings
{
    // 端身份 / 窗口
    public string role = "?";              // "A" = host, "B" = client
    public string product = "unavailable";
    public string room = "unavailable";
    public int samples;
    public int observedSeconds;
    public int budgetSeconds;              // 来自 fixture.json 的 observationSeconds（不硬编码）
    public string exitReason = "unknown";  // deadline / death-chain / disposed / retired
    public bool enteredRoom;               // 至少一帧在房内看见过目标 Boss

    // N1 入场：按客机实际收到的素材计数；零素材才是未覆盖
    public int introRunning = -1;          // 共享夹具 BossFixtureIntroSeen（1/0）；-1 = 未采到
    public int introStartFrame = -1;
    public int introEndFrame = -1;
    public int clientIntroSprites = -1;
    public int clientIntroPhases = -1;

    // N2 战斗：根 / 子件 / 侍从 / 权杖 的 (clip#spriteId) 签名
    public string rootSignature = "-";
    public int rootDistinctClips;
    public string childSignature = "-";
    public string rootClipList = "-";
    public string toadieSignature = "-";
    public string scepterSignature = "-";
    public int fightSamples;

    // N3 侍从形态
    public int hatEvents;
    public int scepterDropEvents;
    public int crazedSamples;
    public string crazedClipFirst = "-";
    public int toadieSamples;

    // N4 死亡
    public int deathStarted;
    public string deathOrder = "-";
    public int throneFallSamples;
    public int lights;
    public string lightTriple = "-";
    public int throneCount = -1;
    public int retired;

    // N5 开墙
    public string wallFlags = "-";
    public int wallSamples;
}

public static class BulletKingObservationVerdicts
{
    public const string IntroMaterialGap = "UNCOVERED(product-gap:client-intro-no-material)";
    public const string NotImplemented = "unobserved(not-implemented)";
    public const string NeverEntered = "unobserved(phase-absent:never-entered-boss-room)";
    public const string NoSamples = "unobserved(phase-absent:no-samples)";
    public const string InputMissing = "MISSING(input-dropped)";
    public const string StatusIncomplete =
        "INCOMPLETE(native-readings-recorded; n1..n5 need per-end cross-check)";

    public static string Absent(string reason)
    {
        return "unobserved(phase-absent:" + reason + ")";
    }

    // #316 口径：满窗 = 观察满**本夹具自身阈值**且是跑到 deadline 才退出。
    public static int WindowFull(int observedSeconds, string exitReason, int budgetSeconds)
    {
        if (budgetSeconds <= 0) return 0;
        return observedSeconds >= budgetSeconds && string.Equals(exitReason, "deadline", StringComparison.Ordinal) ? 1 : 0;
    }

    public static void Apply(BulletKingReadings r, out string n1, out string n2, out string n3,
        out string n4, out string n5, out string status, out string notes)
    {
        if (r == null) throw new ArgumentNullException("readings");

        // ---- 窗口级短路：没进房 / 没采到 ----
        if (!r.enteredRoom)
        {
            n1 = NeverEntered; n2 = NeverEntered; n3 = NeverEntered; n4 = NeverEntered; n5 = NeverEntered;
            status = StatusIncomplete;
            notes = Base(r) + " concrete=0/5";
            return;
        }
        if (r.samples <= 0)
        {
            n1 = NoSamples; n2 = NoSamples; n3 = NoSamples; n4 = NoSamples; n5 = NoSamples;
            status = StatusIncomplete;
            notes = Base(r) + " concrete=0/5";
            return;
        }

        // ---- N1 入场 ----
        if (r.introRunning < 0)
            n1 = InputMissing + " n1=introRunning=" + I(r.introRunning);
        else if (r.introRunning == 0)
            n1 = Absent("intro-not-started") + " samples=" + I(r.samples);
        else if (r.role == "B" && r.clientIntroSprites == 0)
            // #317 added the generic intro-material replay (EtgmBossIntro_<id>), so the old blanket
            // "client-boss-intro-gull-only" stamp is no longer a fact about the product: B2 measured
            // clientSprites=2 / clientPhases=4 on the Bullet King client. Only a client that really
            // observed ZERO intro sprites is an uncovered intro now, and it is reported as such
            // instead of being asserted for every run including the host's.
            n1 = "UNCOVERED(product-gap:client-intro-no-material)"
                + " hostIntro=1 start=" + I(r.introStartFrame)
                + " end=" + I(r.introEndFrame)
                + " clientIntroSprites=" + I(r.clientIntroSprites)
                + " clientPhases=" + I(r.clientIntroPhases)
                + " hostIntroClip=" + r.rootSignature;
        else
            n1 = "observed(intro) hostIntro=1 start=" + I(r.introStartFrame)
                + " end=" + I(r.introEndFrame)
                + " clientIntroSprites=" + I(r.clientIntroSprites)
                + " clientPhases=" + I(r.clientIntroPhases)
                + " hostIntroClip=" + r.rootSignature;

        // ---- N2 战斗 ----
        if (r.rootSignature == null || r.toadieSignature == null || r.scepterSignature == null)
            n2 = InputMissing + " n2=root:" + Show(r.rootSignature) + " toadie:" + Show(r.toadieSignature)
                + " scepter:" + Show(r.scepterSignature);
        else if (r.fightSamples <= 0)
            n2 = Absent("no-fight-samples") + " fightSamples=" + I(r.fightSamples);
        else
            n2 = "observed(root=" + r.rootSignature + " rootClips=" + I(r.rootDistinctClips)
                + " child=" + r.childSignature + " clips=" + r.rootClipList
                + " toadie=" + r.toadieSignature + " scepter=" + r.scepterSignature
                + " fightSamples=" + I(r.fightSamples) + ")";

        // ---- N3 侍从形态 ----
        if (r.hatEvents < 0 || r.crazedSamples < 0 || r.scepterDropEvents < 0)
            n3 = InputMissing + " n3=hatEvents:" + I(r.hatEvents) + " crazedSamples:" + I(r.crazedSamples)
                + " drops:" + I(r.scepterDropEvents);
        else if (r.hatEvents == 0 && r.crazedSamples == 0)
            n3 = Absent(r.toadieSamples > 0 ? "toadie-stable" : "no-toadie")
                + " hatEvents=0 crazedSamples=0 scepterDrops=" + I(r.scepterDropEvents);
        else
            n3 = "observed(hatEvents=" + I(r.hatEvents) + " scepterDrops=" + I(r.scepterDropEvents)
                + " crazedSamples=" + I(r.crazedSamples) + " crazedClip=" + r.crazedClipFirst + ")";

        // ---- N4 死亡 ----
        if (r.deathStarted < 0 || r.lights < 0 || r.throneCount < -1 || r.throneFallSamples < 0)
            n4 = InputMissing + " n4=deathStarted:" + I(r.deathStarted) + " lights:" + I(r.lights)
                + " throneCount:" + I(r.throneCount);
        else if (r.deathStarted == 0)
            n4 = Absent("no-death") + " samples=" + I(r.samples);
        else
            n4 = "observed(order=" + r.deathOrder + " throneFall=" + I(r.throneFallSamples)
                + " lights=" + I(r.lights) + " triple=" + r.lightTriple
                + " throne=" + I(r.throneCount) + " retired=" + I(r.retired) + ")";

        // ---- N5 开墙 ----
        if (r.wallFlags == null)
            n5 = InputMissing + " n5=wallFlags=null";
        else if (r.wallSamples <= 0)
            n5 = Absent("wall-not-open") + " wallSamples=" + I(r.wallSamples) + " wall=" + r.wallFlags;
        else
            n5 = "observed(wall=" + r.wallFlags + " wallSamples=" + I(r.wallSamples) + ")";

        // 观察器不得自证 PASS：状态永远 INCOMPLETE，真机判定由分析器交叉完成。
        status = StatusIncomplete;
        notes = Base(r) + " concrete=" + Concrete(n1, n2, n3, n4, n5) + "/5";
    }

    public static string Base(BulletKingReadings r)
    {
        return "role=" + r.role + " product=" + r.product + " room=" + r.room
            + " samples=" + I(r.samples)
            + " observedSeconds=" + I(r.observedSeconds)
            + " budgetSeconds=" + I(r.budgetSeconds)
            + " exitReason=" + r.exitReason
            + " enteredRoom=" + (r.enteredRoom ? "1" : "0")
            + " windowFull=" + I(WindowFull(r.observedSeconds, r.exitReason, r.budgetSeconds));
    }

    private static string I(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Show(string value)
    {
        return value == null ? "null" : "'" + value + "'";
    }

    // 统计「有真实数值」的字段数：phase-absent 与 MISSING 都不算 concrete。
    public static int Concrete(params string[] fields)
    {
        int count = 0;
        for (int i = 0; i < fields.Length; i++)
        {
            string field = fields[i];
            if (string.IsNullOrEmpty(field)) continue;
            if (field.StartsWith("observed(", StringComparison.Ordinal)) { count++; continue; }
            if (field.StartsWith(IntroMaterialGap, StringComparison.Ordinal)) count++;
        }
        return count;
    }
}
// <<< BK-VERDICT-END
