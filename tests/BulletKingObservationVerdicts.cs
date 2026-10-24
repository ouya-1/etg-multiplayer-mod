// #77 子弹王观察器判据（纯逻辑：不引用 UnityEngine / 游戏类型 / 共享夹具）。
//
// 为什么单独一个文件：Lead 2026-10-25 硬规则要求「开窗前先交观察器离线自证」——
// 观察器是桩时，窗再干净也只能产出 INCOMPLETE(native-presentation-not-implemented)。
// 因此把「采样读数 → 收据里的 N1..N5」这段判断从 Unity 代码里拆出来，
// 让离线门（tests/test_bulletking_presentation.ps1 的 csc 分支）能用**合成读数**逐字段验证：
//   ① 每个字段都产出真实数值；② 空字段只能是 unobserved(phase-absent)（该相位确实没发生）；
//   ③ 输入被删/被破坏时必须显式标 MISSING(input-dropped) 或抛错，不得静默 0、不得崩；
//   ④ 永远不出现 unobserved(not-implemented)。
using System;
using System.Globalization;
using System.Text;

// >>> BK-VERDICT-BEGIN (shared block: keep byte-identical with tests/BulletKingObservationVerdicts.cs)
public sealed class BulletKingReadings
{
    // 端身份
    public string role = "?";              // "A" = host, "B" = client
    public string product = "unavailable";
    public string room = "unavailable";
    public int samples;
    public float observedSeconds;

    // N1 入场（本票 = A 类：客机只有编排层，没有素材回放入口）
    public int introRunning = -1;          // 共享夹具 BossFixtureIntroSeen（1/0）；-1 = 未采到
    public int introStartFrame = -1;
    public int introEndFrame = -1;
    public int clientIntroSprites = -1;    // 客机收到的入场精灵帧数
    public int clientIntroPhases = -1;

    // N2 战斗：根 / 子件（King Sprite）/ 侍从 / 权杖 的 (clip#frame) 签名
    public string rootSignature = "-";
    public int rootDistinctClips;
    public string childSignature = "-";
    public string rootClipList = "-";   // 观察窗内出现过的根 clip 名（去重、有上限）
    public string toadieSignature = "-";
    public string scepterSignature = "-";
    public int fightSamples;

    // N3 侍从形态：帽子 VFX / crazed clip
    public int hatEvents;
    public int scepterDropEvents;
    public int crazedSamples;
    public string crazedClipFirst = "-";

    // N4 死亡：顺序 + 灯光三元组 + 王座
    public int deathStarted;
    public string deathOrder = "-";
    public int throneFallSamples;
    public int lights;
    public string lightTriple = "-";
    public int throneCount = -1;
    public int retired;

    // N5 开墙：原生 BulletKingWallOpenDoer 的两个碰撞器
    public string wallFlags = "-";
    public int wallSamples;
}

public static class BulletKingObservationVerdicts
{
    // Lead 裁定（A 类）的强制字面量：入场段必须原样记这个串。
    public const string GullOnlyGap = "UNCOVERED(product-gap:client-boss-intro-gull-only)";
    // 禁止出现（观察器是桩时的产物）。
    public const string NotImplemented = "unobserved(not-implemented)";
    // 允许的空值：该相位确实没发生。
    public const string PhaseAbsent = "unobserved(phase-absent)";
    // 输入被删/破坏：显式标缺失，不静默。
    public const string InputMissing = "MISSING(input-dropped)";
    public const string StatusIncomplete =
        "INCOMPLETE(native-readings-recorded; n1..n5 need per-end cross-check)";

    public static void Apply(BulletKingReadings r, out string n1, out string n2, out string n3,
        out string n4, out string n5, out string status, out string notes)
    {
        if (r == null) throw new ArgumentNullException("readings");

        // ---- N1 入场 ----------------
        if (r.introRunning < 0)
            n1 = InputMissing + " n1=introRunning=" + r.introRunning.ToString(CultureInfo.InvariantCulture);
        else if (r.introRunning == 0)
            n1 = PhaseAbsent + " hostIntro=0 samples=" + r.samples.ToString(CultureInfo.InvariantCulture);
        else
            n1 = GullOnlyGap + " hostIntro=1 start=" + r.introStartFrame.ToString(CultureInfo.InvariantCulture)
                + " end=" + r.introEndFrame.ToString(CultureInfo.InvariantCulture)
                + " clientIntroSprites=" + r.clientIntroSprites.ToString(CultureInfo.InvariantCulture)
                + " clientPhases=" + r.clientIntroPhases.ToString(CultureInfo.InvariantCulture)
                + " hostIntroClip=" + r.rootSignature;

        // ---- N2 战斗 ----------------
        if (r.rootSignature == null || r.toadieSignature == null || r.scepterSignature == null)
            n2 = InputMissing + " n2=root:" + Show(r.rootSignature) + " toadie:" + Show(r.toadieSignature)
                + " scepter:" + Show(r.scepterSignature);
        else if (r.fightSamples <= 0)
            n2 = PhaseAbsent + " fightSamples=" + r.fightSamples.ToString(CultureInfo.InvariantCulture);
        else
            n2 = "observed(root=" + r.rootSignature + " rootClips=" + r.rootDistinctClips.ToString(CultureInfo.InvariantCulture)
                + " child=" + r.childSignature + " clips=" + r.rootClipList
                + " toadie=" + r.toadieSignature
                + " scepter=" + r.scepterSignature + " fightSamples=" + r.fightSamples.ToString(CultureInfo.InvariantCulture) + ")";

        // ---- N3 侍从形态 ----------------
        if (r.hatEvents < 0 || r.crazedSamples < 0 || r.scepterDropEvents < 0)
            n3 = InputMissing + " n3=hatEvents:" + r.hatEvents.ToString(CultureInfo.InvariantCulture)
                + " crazedSamples:" + r.crazedSamples.ToString(CultureInfo.InvariantCulture)
                + " drops:" + r.scepterDropEvents.ToString(CultureInfo.InvariantCulture);
        else if (r.hatEvents == 0 && r.crazedSamples == 0)
            n3 = PhaseAbsent + " hatEvents=0 crazedSamples=0 scepterDrops=" + r.scepterDropEvents.ToString(CultureInfo.InvariantCulture);
        else
            n3 = "observed(hatEvents=" + r.hatEvents.ToString(CultureInfo.InvariantCulture)
                + " scepterDrops=" + r.scepterDropEvents.ToString(CultureInfo.InvariantCulture)
                + " crazedSamples=" + r.crazedSamples.ToString(CultureInfo.InvariantCulture)
                + " crazedClip=" + r.crazedClipFirst + ")";

        // ---- N4 死亡 ----------------
        if (r.deathStarted < 0 || r.lights < 0 || r.throneCount < -1 || r.throneFallSamples < 0)
            n4 = InputMissing + " n4=deathStarted:" + r.deathStarted.ToString(CultureInfo.InvariantCulture)
                + " lights:" + r.lights.ToString(CultureInfo.InvariantCulture)
                + " throneCount:" + r.throneCount.ToString(CultureInfo.InvariantCulture);
        else if (r.deathStarted == 0)
            n4 = PhaseAbsent + " deathStarted=0 samples=" + r.samples.ToString(CultureInfo.InvariantCulture);
        else
            n4 = "observed(order=" + r.deathOrder + " throneFall=" + r.throneFallSamples.ToString(CultureInfo.InvariantCulture)
                + " lights=" + r.lights.ToString(CultureInfo.InvariantCulture)
                + " triple=" + r.lightTriple
                + " throne=" + r.throneCount.ToString(CultureInfo.InvariantCulture)
                + " retired=" + r.retired.ToString(CultureInfo.InvariantCulture) + ")";

        // ---- N5 开墙 ----------------
        if (r.wallFlags == null)
            n5 = InputMissing + " n5=wallFlags=null";
        else if (r.wallSamples <= 0)
            n5 = PhaseAbsent + " wallSamples=" + r.wallSamples.ToString(CultureInfo.InvariantCulture) + " wall=" + r.wallFlags;
        else
            n5 = "observed(wall=" + r.wallFlags + " wallSamples=" + r.wallSamples.ToString(CultureInfo.InvariantCulture) + ")";

        // 观察器不得自证 PASS：状态永远是 INCOMPLETE，真机数值由双端收据交叉判定。
        status = StatusIncomplete;
        notes = "role=" + r.role + " product=" + r.product + " room=" + r.room
            + " samples=" + r.samples.ToString(CultureInfo.InvariantCulture)
            + " seconds=" + r.observedSeconds.ToString("0.0", CultureInfo.InvariantCulture)
            + " concrete=" + Concrete(n1, n2, n3, n4, n5) + "/5";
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
            if (field.StartsWith(GullOnlyGap, StringComparison.Ordinal)) count++;
        }
        return count;
    }
}
// <<< BK-VERDICT-END
