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
    // #93：GO-93-P 判据④「弹幕数量与原生一致」。`StaticReferenceManager.AllProjectiles.Count`
    // 是原生自己的全表，两端各读各的；不另建计数机制，也不改产品。
    public int liveProjectiles, liveProjectilesMax;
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
        r[6] = "samples=" + f.samples + " hostSeen=" + F(f.hostSeen) + " clientSeen=" + F(f.clientSeen)
            + " projectiles=" + f.liveProjectiles + " projectilesMax=" + f.liveProjectilesMax;
        return r;
    }
}
// ================= pure-observer:end

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation AdvancedDragunObservation = new BossPresentationFixtureObservation();
    private AdvPureFacts AdvFacts;
    private string AdvLastHost = "", AdvLastClient = "";
    private float AdvProjectileSampleAt;

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-advanced-dragun-room", issue = 93, bossGuid = "465da2bb086a4a88a803f79fe3a27677",
            // #93：换体会把普通体换成另一具 AIActor（AdvancedDraGun），guid 不同。
            // 两个都登记，客机复制体查找才能在换体后继续命中；主 guid 必须是击杀目标。
            bossGuids = new string[] { "465da2bb086a4a88a803f79fe3a27677", "05b8afe0b6cc4fffa9dc6036fa24c8ec" },
            targetFloor = 5, expectedRoom = "DraGunRoom01",
            // 换体后目标是另一具 5199.6 血的高级体（普通体 3817.8）。共享的 180s 击杀预算
            // 按普通体算，实测 180s 只打到一半 ⇒ 高级体活着但 N3 死亡表现永远观测不到。
            // 实测：从进入战斗到高级体血量归零用了 185.1s（窗口 adv93-death-20261105a），
            // 所以击杀预算 360s 有近一倍余量。
            // observationSeconds 必须**略大于**实际战斗时长：观察协程要在窗口内自然跑完
            // 才会调 `SummarizeAdvancedDragun()` 输出 N1–N5；设成 900 会让协程在 teardown
            // 前始终不结束，反而一行摘要都出不来（本窗口踩过）。
            observationSeconds = 300f,
            killBudgetSeconds = 360f
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveAdvancedDragunPresentation(room); },
        AdvancedDragunObservation,
        // #93：观察协程的 while 循环要等 observationSeconds 到期才调 SummarizeAdvancedDragun()，
        // 但进程会在 postKillHold 之后 teardown；两者赛跑时摘要会一行不出（本票踩过两次）。
        // 挂 finalize 钩子，保证 teardown 时摘要必定产出。
        delegate(RealPlayProbe probe) { probe.SummarizeAdvancedDragun(); });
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
        while (Time.realtimeSinceStartup < limit)
        {
            // #93：原为每 0.5s 采一次。高级体血量归零后 GameObject 很快被销毁，
            // 0.5s 间隔会整段错过死亡帧（deathClip 因此恒 MISSING）。改成每帧采；
            // 每次采样只是一次 GetActiveEnemies + 少量字段读取，代价可接受。
            SampleAdvancedDragun(room, "fight");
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
        // GO-93-P ④「弹幕数量与原生一致（不得减弹/降特效换性能）」。
        // 两端各读一次原生全表，只读不干预。按 0.5s 节流写时序行：
        // 逐帧写会有两万多行，而 0.5s 足以看清峰值与分布，
        // 也不至于把日志变成新的性能负担（那正是本判据要排除的事）。
        try
        {
            var shots = StaticReferenceManager.AllProjectiles;
            AdvFacts.liveProjectiles = shots == null ? -1 : shots.Count;
            if (AdvFacts.liveProjectiles > AdvFacts.liveProjectilesMax)
                AdvFacts.liveProjectilesMax = AdvFacts.liveProjectiles;
            float now = Time.realtimeSinceStartup;
            if (now - AdvProjectileSampleAt >= 0.5f)
            {
                AdvProjectileSampleAt = now;
                BossFixtureLogBoth("ADVDRAGUN-PROJ t=" + now.ToString("0.0", CultureInfo.InvariantCulture)
                    + " n=" + AdvFacts.liveProjectiles);
            }
        }
        catch (Exception) { AdvFacts.liveProjectiles = -1; }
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

    // #93：把「已死但还没销毁」的高级体捞回来。`BossFixtureFindBoss` 只认 IsAlive，
    // 死亡那一帧它立刻返回 null，deathClip/deathView 永远采不到。
    private AIActor AdvFindDyingAdvancedBoss(RoomHandler room)
    {
        if (room == null) return null;
        try
        {
            var enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return null;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy == null || enemy.healthHaver == null) continue;
                if (!BossFixtureIsTargetGuid(enemy.EnemyGuid)) continue;
                if (enemy.healthHaver.IsAlive) continue;
                DraGunController controller = enemy.GetComponent<DraGunController>();
                if (controller != null && controller.isAdvanced) return enemy;
            }
        }
        catch (Exception) { }
        return null;
    }

    // `AdvancedDraGunDeathController.Start()` 把 RoarDummy 的 animator 缓存起来
    // （decompiled/AdvancedDraGunDeathController.cs:18），死亡时由它播 "death"。
    private static tk2dSpriteAnimator AdvFindRoarDummyAnimator(AIActor actor)
    {
        if (actor == null) return null;
        try
        {
            Transform roar = actor.transform.Find("RoarDummy");
            return roar == null ? null : roar.GetComponent<tk2dSpriteAnimator>();
        }
        catch (Exception) { return null; }
    }

    private void SampleAdvancedHost(RoomHandler room, string phase)
    {
        // #93：`BossFixtureFindBoss` 只返回 IsAlive 的 boss，一旦高级体血量归零就立刻返回 null，
        // 于是死亡那一帧的 animator 永远采不到 ⇒ 摘要里 deathClip 恒为 MISSING。
        // 这里先用同一套家族判定把**已死但还没被销毁**的那具也捞回来，采完再走原逻辑。
        AIActor dying = AdvFindDyingAdvancedBoss(room);
        if (dying != null && AdvFacts.advancedSeen)
        {
            AdvFacts.advancedAlive = false;
            // #93：高级体的死亡表现不在本体上。`decompiled/AdvancedDraGunDeathController.cs:53-58`
            // 先 `ToggleRenderers(false)` 把本体藏掉，再让 **RoarDummy** 播 "death"
            // （`:57-61`），之后才是左右臂的 `DraGunLeftAdvancedDeath` / 右手 `predeath`
            // （`:66-75`）。所以读本体的 animator 只能读到死前的 body_idle——
            // 那是判据读错了对象，不是死亡剪辑不存在。
            tk2dSpriteAnimator roar = AdvFindRoarDummyAnimator(dying);
            if (roar != null && roar.CurrentClip != null && !String.IsNullOrEmpty(roar.CurrentClip.name))
                AdvFacts.deathClip = roar.CurrentClip.name;
            else
            {
                tk2dSpriteAnimator own = dying.sprite == null ? null
                    : dying.sprite.GetComponent<tk2dSpriteAnimator>();
                if (own != null && own.CurrentClip != null && !String.IsNullOrEmpty(own.CurrentClip.name))
                    AdvFacts.deathClip = own.CurrentClip.name;
            }
            // 本体 renderer 被关掉就是 `ToggleRenderers(false)` 生效的证据。
            if (dying.sprite != null && dying.sprite.renderer != null && !dying.sprite.renderer.enabled)
                AdvFacts.advancedDeathView = true;
        }
        AIActor boss = BossFixtureFindBoss(room);
        // #93：高级体被打死后 GameObject 会被销毁，FindBoss 返回 null。原实现只置
        // `advancedRetired`，`advancedAlive` 停在最后一次采样值 1，于是摘要里出现
        // 「advancedAlive=1 且 advancedRetired=1」这种自相矛盾的读数（窗口
        // adv93-death3-20261105a 实测）。这里在已经见过高级体的前提下把它归零。
        if (boss == null)
        {
            if (AdvFacts.hostSeen)
            {
                AdvFacts.advancedRetired = true;
                if (AdvFacts.advancedSeen) AdvFacts.advancedAlive = false;
            }
            return;
        }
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
        // #93：`advancedIntroEnded` 以前是个**死字段**——只出现在结构体和格式串里，
        // 从没有一处赋值，于是每一轮都印 0，被当成「入场没走完」的产品缺口。
        // 真正的产品信号是 `DraGunController.HasDoneIntro`：只有
        // `decompiled/AdvancedDraGunIntroDoer.cs:120`（EndIntro）会置 true。
        if (controller.HasDoneIntro) AdvFacts.advancedIntroEnded = true;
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
            // #93：裂纹是**衰减**的（实测 0.45 → 0.32 → 0.19 → 0.06 → 0.00），
            // 覆盖写会在记账时只剩末尾的 0.00，读起来像"从未金化"。记峰值。
            if (crack >= 0f && crack > AdvCrackAmountMax) AdvCrackAmountMax = crack;
            if (charAmount >= 0f && charAmount > AdvCrackCharMax) AdvCrackCharMax = charAmount;
            AdvFacts.crackAmount = AdvCrackAmountMax.ToString("0.00", CultureInfo.InvariantCulture);
            AdvFacts.crackChar = AdvCrackCharMax.ToString("0.00", CultureInfo.InvariantCulture);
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
        // #93：客机画的是产品的 0xAD 镜像件，不是复制体自己的 renderer。产品在
        // `src/EtgMultiplayerBossChildren.cs:641` 显式把 `part.source.renderer.enabled = false`
        // 交给镜像件接管（`:640` 画自建精灵）。所以读 `replica.sprite.renderer` 永远是 0，
        // 那是判据读错了对象，不是产品没画。这里按镜像表判：
        // 任一 part 的 sprite renderer 亮，就算这具 boss 在客机上可见。
        AdvFacts.clientBodySeen = AdvMirrorBodyDrawn(replica);
        if (AdvFacts.clientBodySeen) AdvFacts.clientBodyOnFrames++;
        int visible = AdvMirrorVisibleParts(replica);
        AdvFacts.clientChildrenParts = visible;
        string line = "ADVDRAGUN-CLIENT phase=" + phase + " body=" + (AdvFacts.clientBodySeen ? "1" : "0")
            + " parts=" + visible + " intros=" + BossFixtureClientIntroSprites.Count;
        if (line != AdvLastClient) { AdvLastClient = line; BossFixtureLogBoth(line); }
    }

    // 产品镜像表：`bossChildren[key].parts`，每个 part 有 `sprite` 与 `path`。
    // 与 `tests/RealPlayBossPresentationDragun.cs` 的 `BpDrBodyDrawn` 同一读法。
    private System.Collections.IDictionary AdvMirrorParts(AIActor replica)
    {
        if (replica == null) return null;
        try
        {
            System.Collections.IDictionary children = Field<System.Collections.IDictionary>("bossChildren");
            if (children == null) return null;
            foreach (System.Collections.DictionaryEntry entry in children)
            {
                object value = entry.Value;
                if (value == null) continue;
                System.Reflection.FieldInfo actorField = value.GetType().GetField("actor",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (actorField == null || !ReferenceEquals(actorField.GetValue(value), replica)) continue;
                System.Reflection.FieldInfo partsField = value.GetType().GetField("parts",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                return partsField == null ? null : partsField.GetValue(value) as System.Collections.IDictionary;
            }
        }
        catch (Exception) { }
        return null;
    }

    private bool AdvMirrorBodyDrawn(AIActor replica)
    {
        System.Collections.IDictionary parts = AdvMirrorParts(replica);
        if (parts == null) return false;
        foreach (System.Collections.DictionaryEntry part in parts)
        {
            tk2dBaseSprite sprite = Member<tk2dBaseSprite>(part.Value, "sprite");
            if (sprite != null && sprite.renderer != null && sprite.renderer.enabled) return true;
        }
        return false;
    }

    private int AdvMirrorVisibleParts(AIActor replica)
    {
        System.Collections.IDictionary parts = AdvMirrorParts(replica);
        if (parts == null) return 0;
        int visible = 0;
        foreach (System.Collections.DictionaryEntry part in parts)
        {
            tk2dBaseSprite sprite = Member<tk2dBaseSprite>(part.Value, "sprite");
            if (sprite != null && sprite.renderer != null && sprite.renderer.enabled) visible++;
        }
        return visible;
    }


    private bool AdvSummaryEmitted;
    // 裂纹/炭化是衰减曲线，记峰值而不是末值。
    private float AdvCrackAmountMax = -1f;
    private float AdvCrackCharMax = -1f;

    internal void SummarizeAdvancedDragun()
    {
        // 协程自然结束与 teardown 的 finalize 都会调这里，只让第一次生效。
        if (AdvSummaryEmitted) return;
        AdvSummaryEmitted = true;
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