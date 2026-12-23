using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// #79 扳机双子 Trigger Twins 表现用例的**纯判据与收据写出**。
//
// 这文件刻意不引用 UnityEngine/Assembly-CSharp：判据只吃"已经取出来的数"，所以
//   * 原生侧（`tests/RealPlayBossPresentationTwinsCase.cs`）只负责采样；
//   * 离线侧（`tests/analyze_twins_receipts.py`）只负责从 case-result.json 重新算一遍。
// 一份判据、两处复算，避免"夹具自己判自己通过"。
//
// 票面口径（`docs/current/boss-presentation-discovery-20261016.md:208-273`）：
//   twins-pair（双体）/ twins-smiley-enraged（Shades 先死）/ twins-shades-enraged（Smiley 先死）。
//   两种单存活者分别选择和出结果；单体死亡不能提前清掉另一体血条/演出。
public sealed class TwinsCheck
{
    public readonly string name, expected, observed, reason;
    public readonly bool equal;
    public TwinsCheck(string name, string expected, string observed, bool equal, string reason)
    {
        this.name = name; this.expected = expected; this.observed = observed;
        this.equal = equal; this.reason = reason;
    }
}

public sealed class TwinsUncovered
{
    public readonly string name, reason;
    public TwinsUncovered(string name, string reason) { this.name = name; this.reason = reason; }
}

public static class TwinsRules
{
    public static string Num(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }
    public static string Num(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
    // 逐通道容差：狂暴染色不是普通黑化（0x8B bit4 送的是**终值色**，不是 lerp 形态），
    // 所以这里只判"稳态终值是否一致"，lerp 形态本身记 UNCOVERED(channel-absent:color-lerp-shape)。
    public static bool ColorClose(float ar, float ag, float ab, float aa,
        float br, float bg, float bb, float ba, float tolerance)
    {
        if (Math.Abs(ar - br) > tolerance) return false;
        if (Math.Abs(ag - bg) > tolerance) return false;
        if (Math.Abs(ab - bb) > tolerance) return false;
        return Math.Abs(aa - ba) <= tolerance;
    }

    public static TwinsCheck Check(string name, string expected, string observed, bool equal, string reason)
    {
        return new TwinsCheck(name, expected, observed, equal, reason);
    }

    // 双体：两端各两具副本、两具 guid 不同、两端镜像的是同一对 guid。
    public static TwinsCheck BodiesBothPeers(int replicasAuthority, int replicasClient, int distinctGuids, bool guidsMirror)
    {
        bool ok = replicasAuthority == 2 && replicasClient == 2 && distinctGuids == 2 && guidsMirror;
        return new TwinsCheck("pair.bodies", "authority=2 client=2 distinctGuids=2 mirrored=1",
            "authority=" + Num(replicasAuthority) + " client=" + Num(replicasClient)
            + " distinctGuids=" + Num(distinctGuids) + " mirrored=" + (guidsMirror ? "1" : "0"),
            ok, ok ? "two independent bodies on both peers"
                   : "the pair is not two independent mirrored bodies (GUID merge or missing replica)");
    }

    // 血条：两条血条（原生 CombinedBar 的段数），单具死亡后**仍是两段**（原生分母不变）。
    public static TwinsCheck BarsBothPeers(int countAuthority, int countClient, int segmentsAuthority, int segmentsClient)
    {
        bool ok = countAuthority == 2 && countClient == 2 && segmentsAuthority == 2 && segmentsClient == 2;
        return new TwinsCheck("pair.bars", "count=2/2 segments=2/2",
            "count=" + Num(countAuthority) + "/" + Num(countClient)
            + " segments=" + Num(segmentsAuthority) + "/" + Num(segmentsClient),
            ok, ok ? "both twins own one native bar segment each" : "the twins do not own two native bar segments");
    }

    // 第一具死后：原生注销那一具的 HealthHaver（m_healthHavers 由 2 变 1），但段数仍是 2。
    public static TwinsCheck PairBarsAfterFirstDeath(int bars, int segments)
    {
        bool ok = segments == 2 && bars >= 1;
        return new TwinsCheck("pair.barsAfterFirstDeath", "segments=2 bars>=1",
            "segments=" + Num(segments) + " bars=" + Num(bars), ok,
            ok ? "the native combined bar keeps its two segments and only drops the dead twin's registration"
               : "the first death changed the native two-segment bar layout");
    }

    // 单体死亡不能提前清掉另一体血条：原生 CombinedBar 的分母是 2，单具死后仍是 2 段。
    public static TwinsCheck SingleSurvivorBar(int segmentsAfterFirstDeath, int expectedSegments)
    {
        bool ok = segmentsAfterFirstDeath == expectedSegments;
        return new TwinsCheck("singleSurvivor.barSegments", "segments=" + Num(expectedSegments),
            "segments=" + Num(segmentsAfterFirstDeath), ok,
            ok ? "the surviving twin keeps the native two-segment denominator"
               : "the first death cleared or rescaled the surviving twin's bar");
    }

    public static TwinsCheck SurvivorAlive(bool authorityAlive, bool clientAlive)
    {
        bool ok = authorityAlive && clientAlive;
        return new TwinsCheck("singleSurvivor.alive", "authority=alive client=alive",
            "authority=" + (authorityAlive ? "alive" : "dead") + " client=" + (clientAlive ? "alive" : "dead"),
            ok, ok ? "exactly one twin is left alive on both peers" : "the survivor is missing on at least one peer");
    }

    // 狂暴动画：权威端在窗口内真的播了 BroController.enrageAnim（decompiled/BroController.cs:133-134）。
    public static TwinsCheck EnrageClip(string clip, string enrageAnim, int framesWithClip, int framesObserved)
    {
        bool ok = !string.IsNullOrEmpty(enrageAnim) && framesWithClip > 0;
        return new TwinsCheck("enrage.clip", "reached authored " + enrageAnim + " frames>0",
            "clip=" + (clip == null ? "-" : clip) + " frames=" + Num(framesWithClip) + "/" + Num(framesObserved),
            ok, ok ? "the authority played the native enrage animation"
                   : "the authority never played BroController.enrageAnim inside the window");
    }

    // 狂暴回血：BroController.EnrageCR 在血量低于 enrageHealToPercent 时把血拉回该比例
    // （decompiled/BroController.cs:122-125）。本来就在阈值之上时不回血，也算符合原生。
    public static TwinsCheck EnrageHeal(float healthBefore, float healthAfter, float maxHealth, float healToPercent)
    {
        bool ok;
        string reason;
        if (maxHealth <= 0f)
        {
            ok = false; reason = "no native max health observed";
        }
        else if (healthBefore >= healToPercent * maxHealth - 0.01f)
        {
            ok = healthAfter >= healthBefore - 0.01f;
            reason = ok ? "survivor was already above the native heal threshold; no heal required"
                        : "survivor health fell although it was above the heal threshold";
        }
        else
        {
            ok = healthAfter >= healToPercent * maxHealth - 0.01f;
            reason = ok ? "native enrage heal restored the observed health to the heal threshold"
                        : "native enrage heal did not restore the survivor to enrageHealToPercent";
        }
        return new TwinsCheck("enrage.heal", "after>=" + Num(healToPercent * maxHealth),
            "before=" + Num(healthBefore) + " after=" + Num(healthAfter) + " max=" + Num(maxHealth)
            + " healTo=" + Num(healToPercent), ok, reason);
    }

    // 狂暴藏枪窗口：BroController.EnrageCR 期间 ToggleGunAndHandRenderers(false,"BroController")，
    // 结束后恢复（decompiled/BroController.cs:133/163）。窗口内必须有隐藏帧、窗口后必须有恢复帧。
    public static TwinsCheck EnrageGunHand(int hiddenFrames, int restoredFrames)
    {
        bool ok = hiddenFrames > 0 && restoredFrames > 0;
        return new TwinsCheck("enrage.gunHand", "hiddenFrames>0 restoredFrames>0",
            "hiddenFrames=" + Num(hiddenFrames) + " restoredFrames=" + Num(restoredFrames), ok,
            ok ? "the native gun/hand window opened and closed inside the observation window"
               : "the native gun/hand window was not observed both ways (fixture normalization may have failed)");
    }

    // postEnrageMoveSpeed（decompiled/BroController.cs:164-167）。expectedAfter<0 = prefab 没设，判"未设定"只记录不加分。
    public static TwinsCheck EnrageMoveSpeed(float speedBefore, float speedAfter, float expectedAfter, bool expectedKnown)
    {
        if (!expectedKnown || expectedAfter < 0f)
            return new TwinsCheck("enrage.moveSpeed", "prefab postEnrageMoveSpeed=-",
                "before=" + Num(speedBefore) + " after=" + Num(speedAfter), true,
                "the prefab does not publish postEnrageMoveSpeed; recorded only");
        bool ok = Math.Abs(speedAfter - expectedAfter) <= 0.01f;
        return new TwinsCheck("enrage.moveSpeed", "after=" + Num(expectedAfter),
            "before=" + Num(speedBefore) + " after=" + Num(speedAfter), ok,
            ok ? "the native post-enrage movement speed took effect"
               : "postEnrageMoveSpeed was not applied on the authority");
    }

    // 行动变化：原生在 EnrageCR 里改写攻击组概率（decompiled/BroController.cs:126-132/171-216）。
    public static TwinsCheck EnrageBehavior(bool shifted, string beforeSignature, string afterSignature)
    {
        return new TwinsCheck("enrage.behavior", "probability table changed", 
            "shifted=" + (shifted ? "1" : "0") + " before=[" + beforeSignature + "] after=[" + afterSignature + "]",
            shifted, shifted ? "the native attack-probability rewrite really happened"
                             : "the authority's attack-probability table did not change (enrage not established)");
    }

    // 客机狂暴染色：终值色与权威端一致（0x8B bit4 + 合成 key etgm-other-tint，
    // src/EtgMultiplayerEnemyStatus.cs:36-44,141-157）。
    public static TwinsCheck ClientTint(float ar, float ag, float ab, float aa,
        float br, float bg, float bb, float ba, float tolerance)
    {
        bool ok = ColorClose(ar, ag, ab, aa, br, bg, bb, ba, tolerance);
        return new TwinsCheck("clientEnrage.tint", "authority rgba within " + Num(tolerance),
            "authority=(" + Num(ar) + "," + Num(ag) + "," + Num(ab) + "," + Num(aa) + ")"
            + " client=(" + Num(br) + "," + Num(bg) + "," + Num(bb) + "," + Num(ba) + ")", ok,
            ok ? "the client replica carries the authority's enrage tint"
               : "the client replica does not carry the authority's enrage tint (0x8B bit4 path)");
    }

    // 客机狂暴动画：副本在窗口内播到同一个 enrageAnim（clip 下标随 0x10 快照下发）。
    public static TwinsCheck ClientClip(string clip, string enrageAnim, int framesWithClip)
    {
        bool ok = !string.IsNullOrEmpty(enrageAnim) && framesWithClip > 0;
        return new TwinsCheck("clientEnrage.clip", "reached=" + enrageAnim + " frames>0",
            "clip=" + (clip == null ? "-" : clip) + " frames=" + Num(framesWithClip), ok,
            ok ? "the client replica played the streamed enrage animation"
               : "the client replica never reached the enrage animation");
    }

    public static TwinsCheck NativeIntro(bool triggered, bool completed, int clientNativeIntroFrames)
    {
        bool ok = triggered && completed && clientNativeIntroFrames == 0;
        return new TwinsCheck("intro.nativeAndMirrored", "triggered=1 completed=1 clientNativeIntro=0",
            "triggered=" + (triggered ? "1" : "0") + " completed=" + (completed ? "1" : "0")
            + " clientNativeIntro=" + Num(clientNativeIntroFrames), ok,
            ok ? "the authority completed the original intro and the client did not run its native controller"
               : "the original intro did not complete or the client ran its native intro");
    }

    public static TwinsCheck IntroVisuals(int smileyIntro, int shadesIntro, int smileyDummy,
        int shadesDummy, int dummyCleared, int introGunHidden, int introGunShown)
    {
        // The shadow dummy is lit only while the native "intro" clip runs. On the client the intro
        // clip arrives through the ordinary clip stream, so the same rule still holds, but a client
        // replica that never received an intro clip must not be judged against a zero dummy count.
        bool dummyOk = (smileyDummy + shadesDummy) > 0 && dummyCleared > 0;
        bool ok = smileyIntro > 0 && shadesIntro > 0 && dummyOk
            && introGunHidden > 0 && introGunShown > 0;
        return new TwinsCheck("intro.bodyDummyAndWeapons", "introBodies=2 dummy>0 cleared>0 gunHidden>0 restored>0",
            "smileyIntro=" + Num(smileyIntro) + " shadesIntro=" + Num(shadesIntro)
            + " smileyDummy=" + Num(smileyDummy) + " shadesDummy=" + Num(shadesDummy)
            + " cleared=" + Num(dummyCleared) + " gunHidden=" + Num(introGunHidden)
            + " restored=" + Num(introGunShown), ok,
            ok ? "both bodies, the authored shadow dummy and the weapon window were observed"
               : "the intro body/dummy/weapon sequence was not fully observed");
    }

    public static TwinsCheck EnrageVfx(bool bodyAuthored, bool overheadAuthored,
        int bodySpawned, int bodyLive, int overheadSpawned, int overheadLive)
    {
        bool ok = (!bodyAuthored || (bodySpawned > 0 && bodyLive > 0))
            && (!overheadAuthored || (overheadSpawned > 0 && overheadLive > 0))
            && (bodyAuthored || overheadAuthored);
        return new TwinsCheck("enrage.vfx", "every authored enrage/overhead VFX spawned and stayed observable",
            "bodyAuthored=" + (bodyAuthored ? "1" : "0") + " spawned=" + Num(bodySpawned)
            + " live=" + Num(bodyLive) + " overheadAuthored=" + (overheadAuthored ? "1" : "0")
            + " spawned=" + Num(overheadSpawned) + " live=" + Num(overheadLive), ok,
            ok ? "the actual authored VFX instances were produced and observed" : "an authored VFX was not produced or visible");
    }

    public static TwinsCheck EnrageTintTransition(int changes, int enrageFrames, float alpha)
    {
        bool ok = changes > 0 && enrageFrames > 0 && alpha > 0f;
        return new TwinsCheck("enrage.tintTransition", "color changed during enrage and retained nonzero alpha",
            "changes=" + Num(changes) + " enrageFrames=" + Num(enrageFrames) + " alpha=" + Num(alpha), ok,
            ok ? "the authored enrage color transition was observed" : "no authored color transition was sampled");
    }

    public static TwinsCheck ClientEnrageVfx(int bodyLive, int overheadLive, bool bodyAuthored, bool overheadAuthored)
    {
        bool ok = (!bodyAuthored || bodyLive > 0) && (!overheadAuthored || overheadLive > 0)
            && (bodyAuthored || overheadAuthored);
        return new TwinsCheck("clientEnrage.vfx", "client carries every authored enrage VFX instance",
            "bodyLive=" + Num(bodyLive) + " overheadLive=" + Num(overheadLive)
            + " bodyAuthored=" + (bodyAuthored ? "1" : "0") + " overheadAuthored=" + (overheadAuthored ? "1" : "0"),
            ok, ok ? "the client contains the real enrage VFX objects" : "the client lacks an authored enrage VFX object");
    }

    // 死体退休：权威端已消失、客户端只少了那一具、幸存者副本保留。
    public static TwinsCheck Retirement(bool authorityGone, bool clientGone, bool survivorKept,
        int framesToRetire, int maxFrames)
    {
        bool ok = authorityGone && clientGone && survivorKept && framesToRetire <= maxFrames;
        return new TwinsCheck("retirement.deadBrother", "gone=1/1 survivorKept=1 frames<=" + Num(maxFrames),
            "authorityGone=" + (authorityGone ? "1" : "0") + " clientGone=" + (clientGone ? "1" : "0")
            + " survivorKept=" + (survivorKept ? "1" : "0") + " frames=" + Num(framesToRetire), ok,
            ok ? "the dead brother retired on both peers and only that one"
               : "the dead brother's retirement is not isolated to that body");
    }

    // 单存活后不得重播整套入场（BossFrame.flags bit0 = GenericIntroDoer.m_isRunning）。
    public static TwinsCheck NoIntroReplay(bool introRunningSeen)
    {
        return new TwinsCheck("noIntroReplay", "introRunning=0",
            "introRunning=" + (introRunningSeen ? "1" : "0"), !introRunningSeen,
            introRunningSeen ? "an entrance/intro phase restarted after the first death"
                             : "no entrance period was re-entered after the first death");
    }
}

// 手写 JSON 写出（确定性、不变文化、无第三方依赖）：收据给 `tests/analyze_twins_receipts.py` 复算。
public sealed class TwinsJson
{
    private readonly StringBuilder text = new StringBuilder();
    private readonly List<int> counts = new List<int>();
    private readonly List<bool> arrays = new List<bool>();

    private void Separate(string name)
    {
        if (counts.Count == 0) return;
        int top = counts.Count - 1;
        if (counts[top] > 0) text.Append(',');
        counts[top] = counts[top] + 1;
        if (arrays[top]) return;
        if (name != null) text.Append(TwinsJson.Quote(name)).Append(':');
    }
    public static string Quote(string value)
    {
        if (value == null) return "null";
        StringBuilder escaped = new StringBuilder(value.Length + 2);
        escaped.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '"' || c == '\\') { escaped.Append('\\').Append(c); }
            else if (c == '\n') escaped.Append("\\n");
            else if (c == '\r') escaped.Append("\\r");
            else if (c == '\t') escaped.Append("\\t");
            else if (c < ' ') escaped.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else escaped.Append(c);
        }
        escaped.Append('"');
        return escaped.ToString();
    }
    public TwinsJson BeginObject(string name)
    {
        Separate(name); text.Append('{'); counts.Add(0); arrays.Add(false); return this;
    }
    public TwinsJson BeginArray(string name)
    {
        Separate(name); text.Append('['); counts.Add(0); arrays.Add(true); return this;
    }
    public TwinsJson End()
    {
        int top = counts.Count - 1;
        bool array = arrays[top];
        counts.RemoveAt(top); arrays.RemoveAt(top);
        text.Append(array ? ']' : '}');
        return this;
    }
    public TwinsJson String(string name, string value)
    {
        Separate(name); text.Append(value == null ? "null" : TwinsJson.Quote(value)); return this;
    }
    public TwinsJson Number(string name, int value)
    {
        Separate(name); text.Append(value.ToString(CultureInfo.InvariantCulture)); return this;
    }
    public TwinsJson Number(string name, float value)
    {
        Separate(name); text.Append(TwinsRules.Num(value)); return this;
    }
    public TwinsJson Bool(string name, bool value)
    {
        Separate(name); text.Append(value ? "true" : "false"); return this;
    }
    public TwinsJson Raw(string name, string raw)
    {
        Separate(name); text.Append(string.IsNullOrEmpty(raw) ? "null" : raw); return this;
    }
    public TwinsJson Check(TwinsCheck check)
    {
        BeginObject(null);
        String("name", check.name);
        String("expected", check.expected);
        String("observed", check.observed);
        Bool("equal", check.equal);
        String("reason", check.reason);
        End();
        return this;
    }
    public TwinsJson Uncovered(TwinsUncovered item)
    {
        BeginObject(null);
        String("name", item.name);
        String("reason", item.reason);
        End();
        return this;
    }
    public string Done()
    {
        return text.ToString();
    }
}
