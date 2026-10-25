// Boss-specific native presentation observer (issue 77, Bullet King: throne / toadie / death lights).
// Read-only: the shared fixture owns the native elevator, gathering, the real boss door, the original
// character attack, native damage and the HealthHaver lifecycle. This observer only *records* what the
// native Bullet King presentation does, then hands the readings to BulletKingObservationVerdicts
// (tests/BulletKingObservationVerdicts.cs) which writes N1..N5 into the receipt. Keeping the judgement
// in that pure file is what lets the offline gate prove field-by-field that N1..N5 carry real numbers.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Dungeonator;
using UnityEngine;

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

    // N1 入场（本票 = A 类：客机只有编排层，没有素材回放入口）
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
    public const string GullOnlyGap = "UNCOVERED(product-gap:client-boss-intro-gull-only)";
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
        else
            n1 = GullOnlyGap + " hostIntro=1 start=" + I(r.introStartFrame)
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
            if (field.StartsWith(GullOnlyGap, StringComparison.Ordinal)) count++;
        }
        return count;
    }
}
// <<< BK-VERDICT-END

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation BulletKingObservation = new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-bulletking-room", issue = 77, bossGuid = "ffca09398635467da3b1f4a54bcfda80",
            targetFloor = 1, expectedRoom = "BulletKingRoom01",
            observationSeconds = 120f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveBulletKingPresentation(room);
        },
        BulletKingObservation);
    }

    // ---- observation state (A = host, B = client) ----
    private readonly BulletKingReadings BkReadings = new BulletKingReadings();
    private readonly List<string> BkRootClips = new List<string>();
    private readonly List<string> BkDeathSteps = new List<string>();
    private int BkLogs;
    // 收尾/发布时机（不属于判定逻辑）：相位快照 + final 标记，供「窗口被提前结束」时仍留下一份真实读数。
    private int BkSnapshots;
    private int BkFinalized;
    private bool BkSeen;
    private bool BkChildHidden;
    private int BkThroneFallSamples;
    private int BkHatVfxTracked = -1;
    private int BkHatVfxLast;
    private int BkScepterParentDropped;

    // 已验证形态（与 gull 夹具一致）：attach 首行 → 每相位一行 → 0.25 s 采样/发布 →
    // observedSeconds + exitReason → try/finally 里出 SUMMARY。
    // 阈值一律读 fixture.json（BossFixtureRegistrationIdentity.observationSeconds），绝不硬编码。
    private IEnumerator ObserveBulletKingPresentation(RoomHandler room)
    {
        BkReadings.role = role;
        BkReadings.product = BulletKingProductIdentity();
        BkReadings.room = room == null ? "no-room"
            : room.GetRoomName() + "@" + (room.area == null ? "no-area" : room.area.basePosition.ToString());
        BkReadings.budgetSeconds = (int)BossFixtureRegistrationIdentity.observationSeconds;
        BulletKingLog("BK-OBSERVER attach role=" + role + " phase=begin samples=0 product=" + BkReadings.product
            + " room=" + BkReadings.room + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid
            + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor.ToString(CultureInfo.InvariantCulture)
            + " budgetSeconds=" + BkReadings.budgetSeconds.ToString(CultureInfo.InvariantCulture));
        float started = Time.realtimeSinceStartup;
        float limit = started + BossFixtureRegistrationIdentity.observationSeconds;
        float next = 0f;
        float postDeathUntil = -1f;
        string exitReason = "deadline";
        string lastPhase = "begin";
        bool loopCompleted = false;
        // #316 口径：收尾必须在 finally —— 协程被 StopCoroutine / 场景切走 Dispose 时，
        // 循环之后的代码永不执行，旧写法会把整份 SUMMARY / N1..N5 / exit 行丢掉（GO-77 实测就是桩值）。
        try
        {
            while (Time.realtimeSinceStartup < limit)
            {
                if (Time.realtimeSinceStartup >= next)
                {
                    next = Time.realtimeSinceStartup + 0.25f;
                    BkReadings.samples++;
                    string phase = BkPhase();
                    SampleBulletKing(room, phase);
                    if (!String.Equals(phase, lastPhase, StringComparison.Ordinal))
                    {
                        lastPhase = phase;
                        BulletKingLog("BK-OBSERVER attach role=" + role + " phase=" + phase
                            + " samples=" + BkReadings.samples.ToString(CultureInfo.InvariantCulture));
                        // 相位切换即发布一次中途快照（final=false）：窗口若在此后被杀，收据仍有真实读数。
                        if (String.Equals(phase, "retired", StringComparison.Ordinal)
                            || String.Equals(phase, "death", StringComparison.Ordinal))
                            SummarizeBulletKingObservation(phase, false);
                    }
                    // 每 2 s 一条心跳，把 observedSeconds / 当前相位发布出去（窗口被切也能看出走到哪）。
                    if (BkReadings.samples % 8 == 0)
                        BulletKingLog("BK-ALIVE role=" + role + " observedSeconds=" + BkElapsed(started)
                            + " samples=" + BkReadings.samples.ToString(CultureInfo.InvariantCulture) + " phase=" + phase);
                }
                if (BkReadings.deathStarted > 0 && postDeathUntil < 0f) postDeathUntil = Time.realtimeSinceStartup + 25f;
                if (postDeathUntil > 0f && Time.realtimeSinceStartup > postDeathUntil) { exitReason = "death-chain"; break; }
                if (BkReadings.retired > 0 && BkReadings.throneCount > 0) { exitReason = "retired"; break; }
                yield return null;
            }
            loopCompleted = true;
        }
        finally
        {
            if (!loopCompleted && String.Equals(exitReason, "deadline", StringComparison.Ordinal)) exitReason = "disposed";
            BkReadings.observedSeconds = BkElapsed(started);
            BkReadings.exitReason = exitReason;
            SampleBulletKingMarks();
            SummarizeBulletKingObservation(exitReason, true);
        }
    }

    // 相位标签（只用于日志与 <phase-absent:原因>，判据本身在纯逻辑文件里）。
    private string BkPhase()
    {
        if (BkReadings.retired > 0) return "retired";
        if (BkReadings.deathStarted > 0) return "death";
        if (BkReadings.introRunning > 0) return "intro";
        if (BkSeen) return "fight";
        return "waiting";
    }

    private static int BkElapsed(float started)
    {
        float seconds = Time.realtimeSinceStartup - started;
        return seconds < 0f ? 0 : (int)seconds;
    }

    private void SampleBulletKing(RoomHandler room, string phase)
    {
        try
        {
            SampleBulletKingWall();
            SampleBulletKingMarks();
            AIActor boss = BossFixtureFindBoss(room);
            if (boss == null)
            {
                if (BkSeen)
                {
                    BkReadings.retired = 1;
                    BkStep("retired");
                }
                return;
            }
            BkSeen = true;
            BkReadings.enteredRoom = true;
            SampleBulletKingBody(boss, phase);
            SampleBulletKingToadies();
            SampleBulletKingDeath(boss, phase);
        }
        catch (Exception error)
        {
            // 采样失败必须显式留痕：把读数标成不可用，交给判据写成 MISSING，不静默当 0。
            BulletKingLog("SAMPLE-FAILED role=" + role + " " + error.GetType().Name + ": " + error.Message);
            BkReadings.rootSignature = null;
        }
    }

    // ---- N2 战斗：根 / 子件 / 侍从 / 权杖 ----
    private void SampleBulletKingBody(AIActor boss, string phase)
    {
        BkReadings.fightSamples++;
        string root = BulletKingClip(boss.sprite);
        BkReadings.rootSignature = root + "#" + BulletKingSpriteId(boss.sprite);
        BkTrackRoot(root);
        int sprites = 0;
        string ids = "";
        try
        {
            tk2dBaseSprite[] all = boss.GetComponentsInChildren<tk2dBaseSprite>(true);
            sprites = all == null ? 0 : all.Length;
            for (int i = 0; i < sprites && i < 4; i++)
            {
                if (i > 0) ids += ",";
                ids += BulletKingSpriteId(all[i]);
            }
        }
        catch (Exception) { }
        bool childActive = true;
        try
        {
            if (boss.aiAnimator != null && boss.aiAnimator.ChildAnimator != null)
                childActive = boss.aiAnimator.ChildAnimator.gameObject.activeSelf;
        }
        catch (Exception) { }
        BkReadings.childSignature = "sprites=" + sprites.ToString(CultureInfo.InvariantCulture)
            + ";childActive=" + (childActive ? "1" : "0") + ";ids=" + ids;
        if (!childActive) BkChildHidden = true;
    }

    private void SampleBulletKingToadies()
    {
        BulletKingToadieController[] toadies = UnityEngine.Object.FindObjectsOfType<BulletKingToadieController>();
        if (toadies == null || toadies.Length == 0) return;
        BulletKingToadieController toadie = toadies[0];
        if (toadie.spriteAnimator != null && toadie.spriteAnimator.Sprite != null)
        {
            tk2dBaseSprite sprite = toadie.spriteAnimator.Sprite;
            string clip = BulletKingClip(sprite);
            BkReadings.toadieSignature = clip + "#" + BulletKingSpriteId(sprite);
            if (clip.IndexOf("craz", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                BkReadings.crazedSamples++;
                if (BkReadings.crazedClipFirst == "-") BkReadings.crazedClipFirst = clip + "#" + BulletKingSpriteId(sprite);
            }
        }
        if (toadie.scepterAnimator != null && toadie.scepterAnimator.Sprite != null)
        {
            tk2dBaseSprite scepter = toadie.scepterAnimator.Sprite;
            string clip = BulletKingClip(scepter);
            string parent = scepter.transform == null || scepter.transform.parent == null ? "-" : scepter.transform.parent.name;
            BkReadings.scepterSignature = clip + "#" + BulletKingSpriteId(scepter) + "@" + parent;
            if (String.Equals(parent, "VFX", StringComparison.Ordinal)) BkScepterParentDropped = 1;
        }
        int hats = BulletKingHatVfxCount(toadie);
        if (hats >= 0)
        {
            if (BkHatVfxTracked < 0) BkHatVfxTracked = hats;
            if (hats > BkHatVfxLast) BkReadings.hatEvents++;
            BkHatVfxLast = hats;
        }
        BkReadings.scepterDropEvents = BkScepterParentDropped;
    }

    private int BulletKingHatVfxCount(BulletKingToadieController toadie)
    {
        if (toadie == null || toadie.hatVfx == null) return -1;
        string wanted = toadie.hatVfx.name;
        DebrisObject[] debris = UnityEngine.Object.FindObjectsOfType<DebrisObject>();
        int count = 0;
        for (int i = 0; i < debris.Length; i++)
        {
            if (debris[i] == null) continue;
            if (debris[i].gameObject.name.StartsWith(wanted, StringComparison.Ordinal)) count++;
        }
        return count;
    }

    // ---- N4 死亡：death → childHidden → throne_fall → lights → throne → retired ----
    private void SampleBulletKingDeath(AIActor boss, string phase)
    {
        if (boss.healthHaver != null && !boss.healthHaver.IsAlive) BkReadings.deathStarted = 1;
        string root = BulletKingClip(boss.sprite);
        if (BkChildHidden) BkStep("childHidden");
        if (root.IndexOf("throne_fall", StringComparison.Ordinal) >= 0)
        {
            BkThroneFallSamples++;
            BkReadings.throneFallSamples = BkThroneFallSamples;
            BkStep("throne_fall");
        }
        string triple;
        int lights = BulletKingLightCount(out triple);
        if (lights > 0)
        {
            BkReadings.lights = lights;
            BkReadings.lightTriple = triple;
            BkStep("lights");
        }
        GameObject throne = GameObject.Find(BulletKingThroneName);
        if (throne != null)
        {
            BkReadings.throneCount = 1;
            BkStep("throne");
        }
        BkReadings.deathOrder = BkDeathOrder();
    }

    private int BulletKingLightCount(out string triple)
    {
        triple = "-";
        AdditionalBraveLight[] lights = UnityEngine.Object.FindObjectsOfType<AdditionalBraveLight>();
        int count = 0;
        for (int i = 0; i < lights.Length; i++)
        {
            AdditionalBraveLight light = lights[i];
            if (light == null || light.gameObject == null) continue;
            if (!String.Equals(light.gameObject.name, BulletKingLightName, StringComparison.Ordinal)) continue;
            count++;
            if (String.Equals(triple, "-", StringComparison.Ordinal))
                triple = (light.LightColor.r + "," + light.LightColor.g + "," + light.LightColor.b + "," + light.LightColor.a
                    + "/" + light.LightIntensity.ToString("0.00", CultureInfo.InvariantCulture)
                    + "/" + light.LightRadius.ToString("0.00", CultureInfo.InvariantCulture));
        }
        return count;
    }

    // ---- N5 开墙：原生 BulletKingWallOpenDoer 的 4/5 号 PixelCollider ----
    private void SampleBulletKingWall()
    {
        BulletKingWallOpenDoer[] walls = UnityEngine.Object.FindObjectsOfType<BulletKingWallOpenDoer>();
        if (walls == null || walls.Length == 0 || walls[0] == null || walls[0].specRigidbody == null
            || walls[0].specRigidbody.PixelColliders == null || walls[0].specRigidbody.PixelColliders.Count < 6) return;
        bool open4 = walls[0].specRigidbody.PixelColliders[4].Enabled;
        bool open5 = walls[0].specRigidbody.PixelColliders[5].Enabled;
        BkReadings.wallFlags = "collider4=" + (open4 ? "1" : "0") + " collider5=" + (open5 ? "1" : "0")
            + " walls=" + walls.Length.ToString(CultureInfo.InvariantCulture);
        BkReadings.wallSamples++;
    }

    // ---- N1 入场：用共享夹具已经统计的入场读数（本票 A 类：客机没有素材回放入口） ----
    private void SampleBulletKingMarks()
    {
        BkReadings.introRunning = BossFixtureIntroSeen ? 1 : 0;
        BkReadings.introStartFrame = BossFixtureIntroStartFrame;
        BkReadings.introEndFrame = BossFixtureIntroEndFrame;
        BkReadings.clientIntroSprites = BossFixtureClientIntroSprites.Count;
        BkReadings.clientIntroPhases = BossFixtureClientPhases.Count;
    }

    private void SummarizeBulletKingObservation(string exitReason, bool final)
    {
        BkReadings.role = role;
        BkReadings.rootClipList = BkRootClips.Count == 0 ? "-" : string.Join(",", BkRootClips.ToArray());
        string n1, n2, n3, n4, n5, status, notes;
        BulletKingObservationVerdicts.Apply(BkReadings, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        BulletKingObservation.N1 = n1;
        BulletKingObservation.N2 = n2;
        BulletKingObservation.N3 = n3;
        BulletKingObservation.N4 = n4;
        BulletKingObservation.N5 = n5;
        BulletKingObservation.status = status;
        // 快照纪律：收据只接受 final=true；没有 final 时，收据必须显式写明「仅有中途快照 N 条」。
        BkSnapshots = BkSnapshots + 1;
        if (final) BkFinalized = 1;
        BulletKingObservation.notes = notes
            + " snapshot=" + BkSnapshots.ToString(CultureInfo.InvariantCulture)
            + " final=" + (final ? "true" : "false")
            + " snapshots=" + BkSnapshots.ToString(CultureInfo.InvariantCulture)
            + (final ? "" : " no-final-snapshot-yet")
            + (final ? "" : " mid-snapshots=" + BkSnapshots.ToString(CultureInfo.InvariantCulture));
        // Group-3: publishing is delegated to the shared supervisor so the BK- and SNAPSHOT- prefixes
        // can never diverge (single producer); this driver only keeps its receipt counters in sync.
        BossFixturePublishSnapshot(exitReason, final);
        BkSnapshots = BossFixtureSnapshotsPublished;
        if (final) BkFinalized = 1;
        if (final)
            BulletKingLog("BK-OBSERVER finalized=" + BkFinalized.ToString(CultureInfo.InvariantCulture) + " role=" + role + " snapshots="
                + BkSnapshots.ToString(CultureInfo.InvariantCulture) + " exitReason=" + exitReason);
        int windowFull = BulletKingObservationVerdicts.WindowFull(BkReadings.observedSeconds, exitReason, BkReadings.budgetSeconds);
        BulletKingLog("BK-SUMMARY role=" + role + " samples=" + BkReadings.samples.ToString(CultureInfo.InvariantCulture)
            + " observedSeconds=" + BkReadings.observedSeconds.ToString(CultureInfo.InvariantCulture)
            + " budgetSeconds=" + BkReadings.budgetSeconds.ToString(CultureInfo.InvariantCulture)
            + " exitReason=" + exitReason + " windowFull=" + windowFull.ToString(CultureInfo.InvariantCulture)
            + " enteredRoom=" + (BkReadings.enteredRoom ? "1" : "0"));
        BulletKingLog("BK-OBSERVER exit role=" + role + " observedSeconds=" + BkReadings.observedSeconds.ToString(CultureInfo.InvariantCulture)
            + " exitReason=" + exitReason + " samples=" + BkReadings.samples.ToString(CultureInfo.InvariantCulture));
        BulletKingLog("RESULT " + notes);
        BulletKingLog("N1 " + n1);
        BulletKingLog("N2 " + n2);
        BulletKingLog("N3 " + n3);
        BulletKingLog("N4 " + n4);
        BulletKingLog("N5 " + n5);
    }

    private void BkTrackRoot(string clip)
    {
        if (string.IsNullOrEmpty(clip) || String.Equals(clip, "-", StringComparison.Ordinal)) return;
        if (BkRootClips.Contains(clip)) return;
        if (BkRootClips.Count >= 12) return;
        BkRootClips.Add(clip);
        BkReadings.rootDistinctClips = BkRootClips.Count;
    }

    private void BkStep(string step)
    {
        if (BkDeathSteps.Contains(step)) return;
        BkDeathSteps.Add(step);
        BkReadings.deathOrder = BkDeathOrder();
    }

    private string BkDeathOrder()
    {
        if (BkDeathSteps.Count == 0) return "-";
        return string.Join(">", BkDeathSteps.ToArray());
    }

    private void BulletKingLog(string line)
    {
        // 收尾行（SUMMARY / exit / RESULT / N1..N5）必须落盘，不能因为日志上限被吞掉。
        if (BkLogs >= 240 && !line.StartsWith("BK-SUMMARY", StringComparison.Ordinal)
            && !line.StartsWith("BK-OBSERVER exit", StringComparison.Ordinal)
            && !line.StartsWith("RESULT", StringComparison.Ordinal)
            && !line.StartsWith("N1", StringComparison.Ordinal) && !line.StartsWith("N2", StringComparison.Ordinal)
            && !line.StartsWith("N3", StringComparison.Ordinal) && !line.StartsWith("N4", StringComparison.Ordinal)
            && !line.StartsWith("N5", StringComparison.Ordinal)) return;
        BkLogs++;
        BossFixtureLogBoth("BULLETKING-" + line);
    }

    private string BulletKingProductIdentity()
    {
        string env = Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA");
        if (!string.IsNullOrEmpty(env) && env.Length >= 8) return env.Substring(0, 8) + "(env)";
        try
        {
            string path = typeof(RealPlayProbe).Assembly.Location;
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return "unavailable(no-assembly-path)";
            byte[] hash;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            using (System.IO.FileStream stream = System.IO.File.OpenRead(path)) hash = sha.ComputeHash(stream);
            string text = "";
            for (int i = 0; i < 8; i++) text += hash[i].ToString("x2", CultureInfo.InvariantCulture);
            return text + "(assembly " + System.IO.Path.GetFileName(path) + " " + new System.IO.FileInfo(path).Length + "B)";
        }
        catch (Exception error) { return "unavailable(" + error.GetType().Name + ")"; }
    }

    private static string BulletKingClip(tk2dBaseSprite sprite)
    {
        if (sprite == null) return "-";
        try
        {
            tk2dSpriteAnimator animator = sprite.GetComponent<tk2dSpriteAnimator>();
            if (animator == null || animator.CurrentClip == null) return "-";
            return animator.CurrentClip.name.Replace(" ", "_");
        }
        catch (Exception) { return "unavailable"; }
    }

    private static string BulletKingSpriteId(tk2dBaseSprite sprite)
    {
        return sprite == null ? "-" : sprite.spriteId.ToString(CultureInfo.InvariantCulture);
    }

    private const string BulletKingThroneName = "BulletKingThrone(Clone)";
    private const string BulletKingLightName = "bullet king light";
}
