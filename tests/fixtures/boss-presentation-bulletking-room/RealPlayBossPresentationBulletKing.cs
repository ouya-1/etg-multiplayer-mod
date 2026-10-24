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
    private bool BkSeen;
    private bool BkChildHidden;
    private int BkThroneFallSamples;
    private int BkHatVfxTracked = -1;
    private int BkHatVfxLast;
    private int BkScepterParentDropped;

    private IEnumerator ObserveBulletKingPresentation(RoomHandler room)
    {
        BkReadings.role = role;
        BkReadings.product = BulletKingProductIdentity();
        BkReadings.room = room == null ? "no-room"
            : room.GetRoomName() + "@" + (room.area == null ? "no-area" : room.area.basePosition.ToString());
        BulletKingLog("BEGIN role=" + role + " product=" + BkReadings.product + " room=" + BkReadings.room
            + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid
            + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor.ToString(CultureInfo.InvariantCulture)
            + " observationSeconds=" + BossFixtureRegistrationIdentity.observationSeconds.ToString("0", CultureInfo.InvariantCulture));
        float started = Time.realtimeSinceStartup;
        float limit = started + BossFixtureRegistrationIdentity.observationSeconds;
        float next = 0f;
        float postDeathUntil = -1f;
        while (Time.realtimeSinceStartup < limit)
        {
            if (Time.realtimeSinceStartup >= next)
            {
                next = Time.realtimeSinceStartup + 0.25f;
                BkReadings.samples++;
                SampleBulletKing(room, "fight");
            }
            if (BkReadings.deathStarted > 0 && postDeathUntil < 0f) postDeathUntil = Time.realtimeSinceStartup + 25f;
            if (postDeathUntil > 0f && Time.realtimeSinceStartup > postDeathUntil) break;
            if (BkReadings.retired > 0 && BkReadings.throneCount > 0) break;
            yield return null;
        }
        SampleBulletKing(room, "final");
        BkReadings.observedSeconds = Time.realtimeSinceStartup - started;
        SummarizeBulletKingObservation();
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

    private void SummarizeBulletKingObservation()
    {
        SampleBulletKingMarks();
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
        BulletKingObservation.notes = notes;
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
        if (BkLogs >= 240) return;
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
