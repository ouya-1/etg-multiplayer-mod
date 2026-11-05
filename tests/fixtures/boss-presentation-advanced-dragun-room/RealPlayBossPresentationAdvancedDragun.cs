// Boss-specific native presentation observer (issue 93, Advanced Dragun). Read-only.
// The shared fixture owns the native elevator, the gathering, the real boss door, the original
// character attack, native damage and the HealthHaver lifecycle. This observer only records what
// the native plan does: engaged normal body + HasConvertedBaby -> near-death MaybeConvertToGold ->
// ConvertToGold spawns AdvancedDraGunPrefab in the same ParentRoom -> advanced intro/PreGold ->
// advanced body's own death. It never spawns, warps, teleports, clears rooms, writes health or
// touches the save, and it has no PASS branch.
using System;
using System.Collections;
using System.Globalization;
using Dungeonator;
using UnityEngine;

// ================= pure-observer:begin
public struct AdvPureFacts
{
    public bool hostSeen, normalBodySeen, convertedBaby, advancedSeen, oldBodyGone, advancedIntroEnded;
    public bool advancedDeathPresent, advancedAlive, advancedDeathView, advancedRetired;
    public bool clientSeen, clientBodySeen, clientRetired;
    public int samples, clientBodyOnFrames, clientChildrenParts;
    public string advancedClip, deathClip, crackChar, crackAmount;
}

public static class AdvPureObserver
{
    private static string T(string v) { return String.IsNullOrEmpty(v) ? "MISSING(field-absent)" : v; }
    private static string F(bool v) { return v ? "1" : "0"; }
    public static string[] Summarize(AdvPureFacts f)
    {
        string[] r = new string[7];
        r[0] = "normalBodySeen=" + F(f.normalBodySeen) + " convertedBaby=" + F(f.convertedBaby)
            + " advancedClip=" + T(f.advancedClip) + " samples=" + f.samples;
        r[1] = "advancedSeen=" + F(f.advancedSeen) + " oldBodyGone=" + F(f.oldBodyGone)
            + " crackChar=" + T(f.crackChar) + " crackAmount=" + T(f.crackAmount)
            + " advancedIntroEnded=" + F(f.advancedIntroEnded);
        r[2] = "advancedDeathPresent=" + F(f.advancedDeathPresent) + " advancedAlive=" + F(f.advancedAlive)
            + " deathClip=" + T(f.deathClip) + " deathView=" + F(f.advancedDeathView);
        r[3] = "advancedRetired=" + F(f.advancedRetired) + " clientSeen=" + F(f.clientSeen)
            + " clientBodyOnFrames=" + f.clientBodyOnFrames + " clientChildrenParts=" + f.clientChildrenParts;
        r[4] = "clientBodySeen=" + F(f.clientBodySeen) + " clientRetired=" + F(f.clientRetired)
            + " hostSeen=" + F(f.hostSeen);
        r[5] = "INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)";
        r[6] = "samples=" + f.samples + " hostSeen=" + F(f.hostSeen) + " clientSeen=" + F(f.clientSeen);
        return r;
    }
}
// ================= pure-observer:end

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation AdvancedDragunObservation = new BossPresentationFixtureObservation();
    private AdvPureFacts AdvFacts;
    private string AdvLastHost = "", AdvLastClient = "";

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-advanced-dragun-room", issue = 93, bossGuid = "465da2bb086a4a88a803f79fe3a27677",
            targetFloor = 5, expectedRoom = "DraGunRoom01", observationSeconds = 180f
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveAdvancedDragunPresentation(room); },
        AdvancedDragunObservation);
    }

    private IEnumerator ObserveAdvancedDragunPresentation(RoomHandler room)
    {
        BossFixtureLogBoth("ADVDRAGUN-BEGIN role=" + role + " room="
            + (room == null || room.area == null ? "no-room" : room.GetRoomName())
            + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid
            + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor);
        // #93：换体链没有旁路 —— `DraGunController` 每 1s 找一次 `BabyDragunController`，
        // 找到才置 `HasConvertedBaby = true`，`MaybeConvertToGold` 也只在它成立时才起协程
        // （`decompiled/DraGunController.cs:249-261`、`:407-415`）。场上有幼龙才可能换体，
        // 没有则换体永不发生、高级体的一切表现无从判定。本观察在 gather/入场之前启动
        // （`tests/RealPlayBossPresentationFixture.cs`），所以在这里交付幼龙来得及。
        // 只在 A 端交付：客机交付会多出一具它自己的幼龙，破坏双端对照。
        if (role == "A") AdvGrantBabyDragun(room);
        float limit = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float next = 0f;
        while (Time.realtimeSinceStartup < limit)
        {
            if (Time.realtimeSinceStartup >= next) { next = Time.realtimeSinceStartup + 0.5f; SampleAdvancedDragun(room, "fight"); }
            yield return null;
        }
        SampleAdvancedDragun(room, "final");
        SummarizeAdvancedDragun();
    }

    // #93：幼龙道具（`BabyDragunItem`）的 id。取自真实 prefab 的
    // `GungeonEggItem.BabyDragunItemId` 字段（UnityPy 直读
    // `EtG_Data/StreamingAssets/Assets/brave_resources_001`，实测值 735），
    // 不是按名字猜的。交付后由原生 `PlayerOrbital` 自行生成
    // `BabyDragunController`，再被 `DraGunController` 找到并转换。
    private const int AdvBabyDragunItemId = 735;

    private void AdvGrantBabyDragun(RoomHandler room)
    {
        try
        {
            if (GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null)
            {
                BossFixtureLogBoth("ADVDRAGUN-BABY grant=skipped reason=no-primary-player");
                return;
            }
            PickupObject item = PickupObjectDatabase.GetById(AdvBabyDragunItemId);
            if (item == null)
            {
                BossFixtureLogBoth("ADVDRAGUN-BABY grant=failed reason=no-such-item id=" + AdvBabyDragunItemId);
                return;
            }
            item.Pickup(GameManager.Instance.PrimaryPlayer);
            BossFixtureLogBoth("ADVDRAGUN-BABY grant=ok id=" + AdvBabyDragunItemId
                + " prefab=" + item.name + " type=" + item.GetType().Name);
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("ADVDRAGUN-BABY grant=failed " + error.GetType().Name + ": " + error.Message);
        }
    }

    internal void SampleAdvancedDragun(RoomHandler room, string phase)
    {
        AdvFacts.samples++;
        try
        {
            if (role == "A") SampleAdvancedHost(room, phase); else SampleAdvancedClient(room, phase);
        }
        catch (Exception error) { BossFixtureLogBoth("ADVDRAGUN-SAMPLE-FAILED role=" + role + " " + error.Message); }
    }

    private static float AdvMaterialFloat(Material material, string property)
    {
        if (material == null) return -1f;
        try { if (!material.HasProperty(property)) return -1f; return material.GetFloat(property); }
        catch (Exception) { return -1f; }
    }

    private static bool AdvAlive(HealthHaver health) { return health != null && health.IsAlive; }

    private void SampleAdvancedHost(RoomHandler room, string phase)
    {
        AIActor boss = BossFixtureFindBoss(room);
        if (boss == null) { if (AdvFacts.hostSeen) AdvFacts.advancedRetired = true; return; }
        AdvFacts.hostSeen = true;
        DraGunController controller = boss.GetComponent<DraGunController>();
        if (controller != null && !controller.isAdvanced)
        {
            AdvFacts.normalBodySeen = true;
            if (controller.HasConvertedBaby) AdvFacts.convertedBaby = true;
            string normalLine = "ADVDRAGUN-HOST phase=" + phase + " advanced=0 convertedBaby=" + (AdvFacts.convertedBaby ? "1" : "0");
            if (normalLine != AdvLastHost) { AdvLastHost = normalLine; BossFixtureLogBoth(normalLine); }
            return;
        }
        if (controller == null || !controller.isAdvanced)
        {
            string unknownLine = "ADVDRAGUN-HOST phase=" + phase + " advanced=unknown";
            if (unknownLine != AdvLastHost) { AdvLastHost = unknownLine; BossFixtureLogBoth(unknownLine); }
            return;
        }
        AdvFacts.advancedSeen = true;
        if (AdvFacts.normalBodySeen) AdvFacts.oldBodyGone = true;
        if (boss.GetComponent<AdvancedDraGunDeathController>() != null) AdvFacts.advancedDeathPresent = true;
        HealthHaver health = boss.healthHaver;
        AdvFacts.advancedAlive = AdvAlive(health);
        tk2dSpriteAnimator animator = boss.sprite == null ? null : boss.sprite.GetComponent<tk2dSpriteAnimator>();
        if (animator != null && animator.CurrentClip != null && !String.IsNullOrEmpty(animator.CurrentClip.name))
        {
            AdvFacts.advancedClip = animator.CurrentClip.name;
            if (!AdvAlive(health)) AdvFacts.deathClip = animator.CurrentClip.name;
        }
        if (boss.sprite != null && boss.sprite.renderer != null)
        {
            Material material = boss.sprite.renderer.material;
            float crack = AdvMaterialFloat(material, "_CrackAmount");
            float charAmount = AdvMaterialFloat(material, "_CharAmount");
            if (crack >= 0f) AdvFacts.crackAmount = crack.ToString("0.00", CultureInfo.InvariantCulture);
            if (charAmount >= 0f) AdvFacts.crackChar = charAmount.ToString("0.00", CultureInfo.InvariantCulture);
            if (!AdvAlive(health) && boss.sprite.renderer.enabled) AdvFacts.advancedDeathView = true;
        }
        string line = "ADVDRAGUN-HOST phase=" + phase + " advanced=1 clip=" + AdvFacts.advancedClip
            + " alive=" + (AdvAlive(health) ? "1" : "0") + " crack=" + AdvFacts.crackAmount;
        if (line != AdvLastHost) { AdvLastHost = line; BossFixtureLogBoth(line); }
    }

    private void SampleAdvancedClient(RoomHandler room, string phase)
    {
        AIActor replica = BossFixtureFindReplicaBoss();
        if (replica == null) { if (AdvFacts.clientSeen) AdvFacts.clientRetired = true; return; }
        AdvFacts.clientSeen = true;
        if (replica.sprite != null && replica.sprite.renderer != null && replica.sprite.renderer.enabled)
        {
            AdvFacts.clientBodySeen = true;
            AdvFacts.clientBodyOnFrames++;
        }
        tk2dSprite[] sprites = replica.GetComponentsInChildren<tk2dSprite>(true);
        int visible = 0;
        for (int i = 0; i < sprites.Length; i++)
            if (sprites[i] != null && sprites[i].renderer != null && sprites[i].renderer.enabled) visible++;
        AdvFacts.clientChildrenParts = visible;
        string line = "ADVDRAGUN-CLIENT phase=" + phase + " body=" + (AdvFacts.clientBodySeen ? "1" : "0")
            + " parts=" + visible + " intros=" + BossFixtureClientIntroSprites.Count;
        if (line != AdvLastClient) { AdvLastClient = line; BossFixtureLogBoth(line); }
    }

    private void SummarizeAdvancedDragun()
    {
        string[] rows = AdvPureObserver.Summarize(AdvFacts);
        AdvancedDragunObservation.N1 = rows[0];
        AdvancedDragunObservation.N2 = rows[1];
        AdvancedDragunObservation.N3 = rows[2];
        AdvancedDragunObservation.N4 = rows[3];
        AdvancedDragunObservation.N5 = rows[4];
        AdvancedDragunObservation.status = rows[5];
        AdvancedDragunObservation.notes = rows[6] + " introSeen=" + (BossFixtureIntroSeen ? 1 : 0)
            + " introStart=" + BossFixtureIntroStartFrame + " introEnd=" + BossFixtureIntroEndFrame
            + " clientPhases=" + BossFixtureClientPhases.Count;
        BossFixtureLogBoth("ADVDRAGUN-N1 " + AdvancedDragunObservation.N1);
        BossFixtureLogBoth("ADVDRAGUN-N2 " + AdvancedDragunObservation.N2);
        BossFixtureLogBoth("ADVDRAGUN-N3 " + AdvancedDragunObservation.N3);
        BossFixtureLogBoth("ADVDRAGUN-N4 " + AdvancedDragunObservation.N4);
        BossFixtureLogBoth("ADVDRAGUN-N5 " + AdvancedDragunObservation.N5);
        BossFixtureLogBoth("ADVDRAGUN-RESULT " + AdvancedDragunObservation.notes);
    }
}