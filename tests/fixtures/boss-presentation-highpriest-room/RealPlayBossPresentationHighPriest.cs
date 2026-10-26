// Generated Boss-specific native presentation observer. Shared native attack is NOT edited.
using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation HighPriestObservation = new BossPresentationFixtureObservation();

    private const string HighPriestRoomTestId = "boss-presentation-highpriest-room";
    private const float HighPriestRoomBudgetSeconds = 240f;
    // 死亡之后最多再采样这么多帧就收尾（约 2.5 s @60fps）。原生 High Priest 的黑暗/复原
    // 不保证在这个窗口内到来，所以它是**上限**而不是判据：没等到就由 N5 如实写 phase-absent。
    private const int HighPriestRoomAfterDeathFrames = 150;
    private bool highPriestAfterDeathExit;
    private bool highPriestReplicaDeathSeen;
    private int highPriestReplicaDeathFrame = -1;
    private AIActor highPriestRoomBoss;
    private int highPriestRoomSamples;
    private bool highPriestRoomErrorLogged;
    private int highPriestRowSequence;
    private float highPriestHeartbeatAt = -1f;
    private string highPriestHeadLast = "-", highPriestAmuletLast = "-", highPriestMergoLast = "-";
    private string highPriestDarkLast = "-", highPriestDeathLast = "-", highPriestReplicaLast = "-";
    private readonly List<int> highPriestHeadSprites = new List<int>();
    private readonly List<int> highPriestAmuletSprites = new List<int>();
    private int highPriestHeadEnabledFrames, highPriestHeadDisabledFrames, highPriestHeadRendererOffFrames;
    private int highPriestAmuletMissingFrames, highPriestAmuletEnabledFrames;
    private readonly List<string> highPriestMergoStates = new List<string>();
    private int highPriestMergoTransitions;
    private int highPriestDarkEdges, highPriestDarkOnFrame = -1, highPriestDarkOffFrame = -1, highPriestDarkReenterFrame = -1;
    private bool highPriestDarkActive;
    private float highPriestAmbientBaseline = -1f, highPriestAmbientMin = -1f;
    private int highPriestAmbientRestoreFrame = -1;
    private int highPriestDeathFrame = -1;
    private int highPriestReplicaSamples, highPriestReplicaDarkFrame = -1, highPriestReplicaDarkOffFrame = -1;
    private bool highPriestRoomReplicaSeen;

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-highpriest-room", issue = 89, bossGuid = "6c43fddfd401456c916089fdd1c99b1c",
            targetFloor = 4, expectedRoom = "HighPriestRoom01",
            observationSeconds = 120f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveHighPriestPresentation(room);
        },
        HighPriestObservation);
        HighPriestObservation.status = "INCOMPLETE(read-only-sample-only)";
        HighPriestObservation.notes = "read-only bounded sample of the native head/amulet/Mergo objects; no PASS claim";
    }


    private void HighPriestRow(string kind, string payload)
    {
        highPriestRowSequence++;
        BossFixtureLogBoth("HPROW|" + role + "|" + Time.frameCount + "|" + kind + "|" + payload);
    }

    private static string HighPriestFlag(bool value) { return value ? "1" : "0"; }
    private static string HighPriestNum(float value) { return value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture); }
    private static string HighPriestInt(int value) { return value.ToString(System.Globalization.CultureInfo.InvariantCulture); }

    private IEnumerator ObserveHighPriestPresentation(RoomHandler room)
    {
        BossFixtureLogBoth(HighPriestRoomTestId + " observer start role=" + role
            + " readOnly=1 boundedSeconds=" + HighPriestRoomBudgetSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
        float deadline = Time.realtimeSinceStartup + HighPriestRoomBudgetSeconds;
        float nextReplicaPoll = 0f;
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                if (highPriestRoomBoss == null) highPriestRoomBoss = BossFixtureFindBoss(room);
                if (highPriestRoomBoss != null) SampleHighPriestPresentation(room, highPriestRoomBoss);
                if (role != "A" && Time.realtimeSinceStartup >= nextReplicaPoll)
                {
                    nextReplicaPoll = Time.realtimeSinceStartup + 0.5f;
                    AIActor replica = BossFixtureFindReplicaBoss();
                    if (replica != null)
                    {
                        highPriestRoomReplicaSeen = true;
                        SampleHighPriestReplica(room, replica);
                    }
                    // 副本消失本身就是「死亡已发生」的一条独立证据，必须每轮检查。
                    if (highPriestRoomReplicaSeen) HighPriestReplicaDeathCheck(replica);
                }
                // 退出条件必须是**本端可能达到**的相位，否则观察器会一直等到进程被夹具收尾，
                // 连 Summarize 都跑不到（h1 实测：A 端 death-edge 之后没有任何 SUMMARY）。
                //   主机：死亡之后给一个有界收尾窗，够环境光复原就走更早的那条；
                //   客机：见过副本即可，黑暗相位由 N5 如实报「未观测」，不用它当退出前提。
                float sinceDeath = highPriestDeathFrame >= 0
                    ? Time.frameCount - highPriestDeathFrame : -1f;
                if (role == "A" && highPriestDeathFrame >= 0
                    && (highPriestAmbientRestoreFrame >= 0 || sinceDeath >= HighPriestRoomAfterDeathFrames))
                {
                    highPriestAfterDeathExit = true;
                    break;
                }
                // 客机必须跟到**死亡**：h3 里一见副本就退，只采到 36 帧，N4 落到
                // death-not-reached，把「量具提前退出」写成了「产品没死」。
                // 客机的死亡要从两个来源认：产品移除（副本消失）或本端 healthHaver。
                if (role != "A" && highPriestReplicaDeathSeen
                    && Time.frameCount - highPriestReplicaDeathFrame >= HighPriestRoomAfterDeathFrames) break;
            }
            catch (Exception error)
            {
                if (!highPriestRoomErrorLogged)
                {
                    highPriestRoomErrorLogged = true;
                    BossFixtureLogBoth(HighPriestRoomTestId + " sample failed once: "
                        + error.GetType().Name + " " + error.Message);
                }
            }
            yield return null;
        }
        SummarizeHighPriestRoomObservation();
    }

    // Name-only hook kept so the shared harness API matches the other named fixtures.
    internal void SampleHighPriestPresentation(RoomHandler room, string phase)
    {
        SampleHighPriestPresentation(room, highPriestRoomBoss);
    }

    internal void SampleHighPriestPresentation(RoomHandler room, AIActor boss)
    {
        if (boss == null) return;
        highPriestRoomSamples++;
        HighPriestSampleHead(boss);
        HighPriestSampleMergo(boss);
        HighPriestSampleDarkness(room);
        // Death edge: the shared fixture owns combat/damage and records the health-zero frame
        // (tests/RealPlayBossPresentationFixture.cs:187 / :1052-1054). Read-only here; the local
        // healthHaver.IsDead gauge (decompiled/HealthHaver.cs:290) is emitted alongside.
        bool dead = boss.healthHaver != null && boss.healthHaver.IsDead;
        string deathRow = "isDead=" + HighPriestFlag(dead) + ";hzFrame=" + HighPriestInt(BossFixtureHealthZeroFrame);
        if (deathRow != highPriestDeathLast || HighPriestHeartbeat())
        {
            highPriestDeathLast = deathRow;
            HighPriestRow("death", deathRow);
        }
        if (highPriestDeathFrame < 0 && (BossFixtureHealthZeroFrame >= 0 || dead))
        {
            highPriestDeathFrame = BossFixtureHealthZeroFrame >= 0 ? BossFixtureHealthZeroFrame : Time.frameCount;
            BossFixtureLogBoth(HighPriestRoomTestId + " death-edge role=" + role
                + " frame=" + HighPriestInt(highPriestDeathFrame) + " isDead=" + HighPriestFlag(dead));
        }
    }

    // 客机死亡边：副本消失（产品 0x11 移除）或本端 healthHaver 归零都算「死亡已发生」。
    // 只认其中一条会把另一半窗口写成没死。
    private void HighPriestReplicaDeathCheck(AIActor replica)
    {
        if (role == "A" || highPriestReplicaDeathSeen) return;
        bool dead = replica == null || (replica.healthHaver != null && replica.healthHaver.IsDead);
        if (!dead) return;
        highPriestReplicaDeathSeen = true;
        highPriestReplicaDeathFrame = Time.frameCount;
        BossFixtureLogBoth(HighPriestRoomTestId + " client-death-edge role=" + role
            + " frame=" + HighPriestInt(highPriestReplicaDeathFrame)
            + " replicaNull=" + HighPriestFlag(replica == null));
    }

    internal void SampleHighPriestReplica(RoomHandler room, AIActor replica)
    {
        highPriestReplicaSamples++;
        HighPriestIntroDoer priest = replica.GetComponent<HighPriestIntroDoer>();
        int headId = -1, amuletId = -1;
        if (priest != null && priest.head != null && priest.head.sprite != null) headId = priest.head.sprite.spriteId;
        tk2dBaseSprite amulet = HighPriestFindAmulet(replica);
        if (amulet != null) amuletId = amulet.spriteId;
        bool dark = room != null && room.IsDarkAndTerrifying;
        if (dark && highPriestReplicaDarkFrame < 0) highPriestReplicaDarkFrame = Time.frameCount;
        if (!dark && highPriestReplicaDarkFrame >= 0 && highPriestReplicaDarkOffFrame < 0)
            highPriestReplicaDarkOffFrame = Time.frameCount;
        string row = "seen=1;headSid=" + HighPriestInt(headId) + ";amuletSid=" + HighPriestInt(amuletId)
            + ";dark=" + HighPriestFlag(dark);
        if (row != highPriestReplicaLast || HighPriestHeartbeat())
        {
            highPriestReplicaLast = row;
            HighPriestRow("replica", row);
        }
    }

    private bool HighPriestHeartbeat()
    {
        if (Time.realtimeSinceStartup - highPriestHeartbeatAt < 1f) return false;
        highPriestHeartbeatAt = Time.realtimeSinceStartup;
        return true;
    }

    private void HighPriestSampleHead(AIActor actor)
    {
        HighPriestIntroDoer priest = actor.GetComponent<HighPriestIntroDoer>();
        if (priest == null) return;
        AIAnimator head = priest.head;
        if (head == null) return;
        int headId = head.sprite != null ? head.sprite.spriteId : -1;
        bool headRendererOn = head.sprite != null && head.sprite.renderer != null && head.sprite.renderer.enabled;
        HighPriestPushSprite(highPriestHeadSprites, headId);
        if (head.enabled) highPriestHeadEnabledFrames++; else highPriestHeadDisabledFrames++;
        if (!headRendererOn) highPriestHeadRendererOffFrames++;
        string headRow = "enabled=" + HighPriestFlag(head.enabled) + ";sid=" + HighPriestInt(headId)
            + ";clip=" + HighPriestClipName(head.spriteAnimator) + ";ron=" + HighPriestFlag(headRendererOn);
        if (headRow != highPriestHeadLast || HighPriestHeartbeat())
        {
            highPriestHeadLast = headRow;
            HighPriestRow("head", headRow);
        }
        tk2dBaseSprite amulet = HighPriestFindAmulet(actor);
        if (amulet == null)
        {
            highPriestAmuletMissingFrames++;
            if (highPriestAmuletLast != "present=0")
            {
                highPriestAmuletLast = "present=0";
                HighPriestRow("amulet", "present=0;sid=-1;clip=-;ron=0");
            }
            return;
        }
        tk2dSpriteAnimator amuletAnimator = amulet.GetComponent<tk2dSpriteAnimator>();
        if (amuletAnimator != null && amuletAnimator.enabled) highPriestAmuletEnabledFrames++;
        bool amuletRendererOn = amulet.renderer == null || amulet.renderer.enabled;
        HighPriestPushSprite(highPriestAmuletSprites, amulet.spriteId);
        string amuletRow = "present=1;sid=" + HighPriestInt(amulet.spriteId)
            + ";clip=" + HighPriestClipName(amuletAnimator) + ";ron=" + HighPriestFlag(amuletRendererOn);
        if (amuletRow != highPriestAmuletLast || HighPriestHeartbeat())
        {
            highPriestAmuletLast = amuletRow;
            HighPriestRow("amulet", amuletRow);
        }
    }

    private void HighPriestSampleMergo(AIActor actor)
    {
        if (actor.behaviorSpeculator == null) return;
        HighPriestMergoBehavior mergo = HighPriestFindMergo(actor.behaviorSpeculator);
        if (mergo == null) return;
        string state = Convert.ToString(BossFixtureMemberValue(mergo, "m_state"));
        if (string.IsNullOrEmpty(state)) state = "unknown";
        string stateRow = "state=" + state;
        if (stateRow != highPriestMergoLast)
        {
            highPriestMergoLast = stateRow;
            if (highPriestMergoStates.Count == 0
                || highPriestMergoStates[highPriestMergoStates.Count - 1] != state)
            {
                if (highPriestMergoStates.Count > 0) highPriestMergoTransitions++;
                if (highPriestMergoStates.Count < 32) highPriestMergoStates.Add(state);
            }
            HighPriestRow("mergo", stateRow);
        }
    }

    private void HighPriestSampleDarkness(RoomHandler room)
    {
        if (room == null) return;
        bool dark = room.IsDarkAndTerrifying;
        float ambient = RenderSettings.ambientIntensity;
        float pointLight = Pixelator.HasInstance ? Pixelator.Instance.pointLightMultiplier : -1f;
        bool playerIsLight = false;
        float radius = -1f, intensity = -1f;
        GameManager gm = GameManager.Instance;
        if (gm != null && gm.Dungeon != null)
        {
            playerIsLight = gm.Dungeon.PlayerIsLight;
            radius = gm.Dungeon.PlayerLightRadius;
            intensity = gm.Dungeon.PlayerLightIntensity;
        }
        string darkRow = "dark=" + HighPriestFlag(dark) + ";amb=" + HighPriestNum(ambient)
            + ";pl=" + HighPriestNum(pointLight) + ";pil=" + HighPriestFlag(playerIsLight)
            + ";rad=" + HighPriestNum(radius) + ";int=" + HighPriestNum(intensity);
        if (darkRow != highPriestDarkLast || HighPriestHeartbeat())
        {
            highPriestDarkLast = darkRow;
            HighPriestRow("dark", darkRow);
        }
        if (highPriestAmbientBaseline < 0f) highPriestAmbientBaseline = ambient;
        if (highPriestAmbientMin < 0f || ambient < highPriestAmbientMin) highPriestAmbientMin = ambient;
        if (dark != highPriestDarkActive)
        {
            highPriestDarkActive = dark;
            highPriestDarkEdges++;
            if (dark)
            {
                if (highPriestDarkOnFrame < 0) highPriestDarkOnFrame = Time.frameCount;
                else if (highPriestDarkReenterFrame < 0) highPriestDarkReenterFrame = Time.frameCount;
            }
            else if (highPriestDarkOnFrame >= 0 && highPriestDarkOffFrame < 0)
            {
                highPriestDarkOffFrame = Time.frameCount;
            }
        }
        if (!dark && highPriestDarkOnFrame >= 0 && highPriestAmbientBaseline >= 0f
            && Math.Abs(ambient - highPriestAmbientBaseline) <= 0.02f && highPriestAmbientRestoreFrame < 0)
        {
            highPriestAmbientRestoreFrame = Time.frameCount;
            BossFixtureLogBoth(HighPriestRoomTestId + " ambient-restored role=" + role
                + " frame=" + HighPriestInt(highPriestAmbientRestoreFrame) + " ambient=" + HighPriestNum(ambient));
        }
    }

    // Same identity rule the product uses (src/EtgMultiplayerBossChildren.cs:164-177): a direct child
    // named "amulet" in the Boss_High_Priest_Collection; ambiguous matches resolve to null, never guessed.
    private static tk2dBaseSprite HighPriestFindAmulet(AIActor actor)
    {
        if (actor == null) return null;
        tk2dBaseSprite result = null;
        tk2dBaseSprite[] sprites = actor.GetComponentsInChildren<tk2dBaseSprite>(true);
        for (int i = 0; i < sprites.Length; i++)
        {
            tk2dBaseSprite source = sprites[i];
            if (source == null || source == actor.sprite || source.IsOutlineSprite
                || source.transform.parent != actor.transform || source.transform.name != "amulet"
                || source.Collection == null || source.Collection.name != "Boss_High_Priest_Collection")
                continue;
            if (result != null && result != source) return null;
            result = source;
        }
        return result;
    }

    private static HighPriestMergoBehavior HighPriestFindMergo(BehaviorSpeculator speculator)
    {
        if (speculator.AttackBehaviors == null) return null;
        for (int i = 0; i < speculator.AttackBehaviors.Count; i++)
        {
            AttackBehaviorBase behavior = speculator.AttackBehaviors[i];
            HighPriestMergoBehavior direct = behavior as HighPriestMergoBehavior;
            if (direct != null) return direct;
            IAttackBehaviorGroup group = behavior as IAttackBehaviorGroup;
            if (group == null) continue;
            for (int g = 0; g < group.Count; g++)
            {
                HighPriestMergoBehavior nested = group.GetAttackBehavior(g) as HighPriestMergoBehavior;
                if (nested != null) return nested;
            }
        }
        return null;
    }

    private static string HighPriestClipName(tk2dSpriteAnimator animator)
    {
        if (animator == null || animator.CurrentClip == null) return "-";
        return animator.CurrentClip.name;
    }

    private static void HighPriestPushSprite(List<int> list, int spriteId)
    {
        if (spriteId < 0 || list.Count >= 64 || list.Contains(spriteId)) return;
        list.Add(spriteId);
    }

    private static string HighPriestSpriteList(List<int> list)
    {
        if (list.Count == 0) return "-";
        string text = "";
        for (int i = 0; i < list.Count; i++)
        {
            if (i > 0) text += ",";
            text += HighPriestInt(list[i]);
        }
        return text;
    }

    // 派生规则与 self-check.py 的 extract() 逐条对应（同一 HEAD 上两者互为镜像）：
    //   N1 = 入场：头部/护身符是否在场、sprite id 集合
    //   N2 = 战斗：头部被隐藏的帧与重新显形（recloak）是否恢复
    //   N3 = 转阶段：Mergo 状态轨迹与变化次数、黑暗的开关/再入边
    //   N4 = 死亡：HealthHaver 的 isDead 何时为真
    //   N5 = 退场：环境光是否回到基线、客机副本是否出现及其黑暗区间
    // 缺输入一律写 unobserved(phase-absent:...)，绝不写 0 冒充。
    // 这一段刻意做成**纯 C#**（签名里没有 Unity 类型），这样 compile-gate 编出的 DLL
    // 可以被 self-check 反射驱动：正例必须出真实数值，缺输入必须落到 phase-absent。
    private void PublishHighPriestFields()
    {
        HighPriestFieldSet fields = new HighPriestFieldSet {
            headSprites = highPriestHeadSprites.ToArray(),
            amuletSprites = highPriestAmuletSprites.ToArray(),
            headEnabledFrames = highPriestHeadEnabledFrames,
            headDisabledFrames = highPriestHeadDisabledFrames,
            headRendererOffFrames = highPriestHeadRendererOffFrames,
            amuletEnabledFrames = highPriestAmuletEnabledFrames,
            amuletMissingFrames = highPriestAmuletMissingFrames,
            mergoStates = highPriestMergoStates.ToArray(),
            mergoTransitions = highPriestMergoTransitions,
            darkEdges = highPriestDarkEdges,
            darkOnFrame = highPriestDarkOnFrame,
            darkOffFrame = highPriestDarkOffFrame,
            deathFrame = highPriestDeathFrame,
            replicaDeathSeen = highPriestReplicaDeathSeen,
            replicaDeathFrame = highPriestReplicaDeathFrame,
            role = role,
            ambientBaseline = highPriestAmbientBaseline,
            ambientMin = highPriestAmbientMin,
            ambientRestoreFrame = highPriestAmbientRestoreFrame,
            replicaSeen = highPriestRoomReplicaSeen,
            replicaSamples = highPriestReplicaSamples,
            replicaDarkFrame = highPriestReplicaDarkFrame,
            replicaDarkOffFrame = highPriestReplicaDarkOffFrame
        };
        HighPriestObservation.N1 = HighPriestFields.N1(fields);
        HighPriestObservation.N2 = HighPriestFields.N2(fields);
        HighPriestObservation.N3 = HighPriestFields.N3(fields);
        HighPriestObservation.N4 = HighPriestFields.N4(fields);
        HighPriestObservation.N5 = HighPriestFields.N5(fields);
    }

    private void SummarizeHighPriestRoomObservation()
    {
        PublishHighPriestFields();
        string head = "role=" + role + " samples=" + HighPriestInt(highPriestRoomSamples)
            + " headFrames=" + HighPriestInt(highPriestHeadEnabledFrames) + "/" + HighPriestInt(highPriestHeadDisabledFrames)
            + " headSprites=" + HighPriestSpriteList(highPriestHeadSprites)
            + " headRendererOff=" + HighPriestInt(highPriestHeadRendererOffFrames);
        string amulet = "amuletSprites=" + HighPriestSpriteList(highPriestAmuletSprites)
            + " amuletEnabled=" + HighPriestInt(highPriestAmuletEnabledFrames)
            + " amuletMissing=" + HighPriestInt(highPriestAmuletMissingFrames);
        string mergo = "mergoStates=" + (highPriestMergoStates.Count == 0 ? "-" : string.Join(">", highPriestMergoStates.ToArray()))
            + " mergoTransitions=" + HighPriestInt(highPriestMergoTransitions);
        string darkness = "darkEdges=" + HighPriestInt(highPriestDarkEdges)
            + " darkOn=" + HighPriestInt(highPriestDarkOnFrame)
            + " darkOff=" + HighPriestInt(highPriestDarkOffFrame)
            + " darkReenter=" + HighPriestInt(highPriestDarkReenterFrame)
            + " ambientBaseline=" + HighPriestNum(highPriestAmbientBaseline)
            + " ambientMin=" + HighPriestNum(highPriestAmbientMin)
            + " ambientRestored=" + HighPriestInt(highPriestAmbientRestoreFrame)
            + " death=" + HighPriestInt(highPriestDeathFrame);
        string replica = "replicaSeen=" + HighPriestFlag(highPriestRoomReplicaSeen)
            + " replicaSamples=" + HighPriestInt(highPriestReplicaSamples)
            + " replicaDark=" + HighPriestInt(highPriestReplicaDarkFrame)
            + " replicaDarkOff=" + HighPriestInt(highPriestReplicaDarkOffFrame);
        BossFixtureLogBoth(HighPriestRoomTestId + " SUMMARY " + head + " " + amulet + " " + mergo
            + " " + darkness + " " + replica + " verdict=INCOMPLETE(sample-only;no-PASS)");
        HighPriestObservation.notes = "read-only bounded sample (no PASS): " + head + " " + amulet + " "
            + mergo + " " + darkness + " " + replica
            + "; judgement stays with the shared harness groups and the issue-level criteria";
    }
}


// #89 N1..N5 的纯 C# 派生（签名里没有 Unity 类型）。观察器在窗口内用它发布字段，
// compile-gate 编出的 DLL 由 self-check 反射驱动做正负控 —— 同一段代码，两条路径。
// 判据与 self-check.py 的 extract() 对齐：
//   N1 入场（头部/护身符在场与 sprite 集合）、N2 战斗（头部隐藏与 recloak 恢复）、
//   N3 转阶段（Mergo 状态轨迹、黑暗边）、N4 死亡、N5 退场（环境光复原、客机副本）。
public sealed class HighPriestFieldSet
{
    public int[] headSprites;
    public int[] amuletSprites;
    public int headEnabledFrames;
    public int headDisabledFrames;
    public int headRendererOffFrames;
    public int amuletEnabledFrames;
    public int amuletMissingFrames;
    public string[] mergoStates;
    public int mergoTransitions;
    public int darkEdges;
    public int darkOnFrame = -1;
    public int darkOffFrame = -1;
    public int deathFrame = -1;
    public bool replicaDeathSeen;
    public int replicaDeathFrame = -1;
    public string role = "";
    public float ambientBaseline = -1f;
    public float ambientMin = -1f;
    public int ambientRestoreFrame = -1;
    public bool replicaSeen;
    public int replicaSamples;
    public int replicaDarkFrame = -1;
    public int replicaDarkOffFrame = -1;
}

public static class HighPriestFields
{
    public const string Absent = "unobserved(phase-absent:";
    public const string Missing = "unobserved(field-missing:";

    private static string N(int value) { return value.ToString(System.Globalization.CultureInfo.InvariantCulture); }

    private static string F(float value)
    {
        return value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string List(int[] values)
    {
        if (values == null || values.Length == 0) return "-";
        string text = "";
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0) text += ",";
            text += N(values[i]);
        }
        return text;
    }

    public static bool HeadSeen(HighPriestFieldSet f)
    {
        if (f == null) return false;
        bool sprites = f.headSprites != null && f.headSprites.Length > 0;
        return sprites || f.headEnabledFrames + f.headDisabledFrames > 0;
    }

    public static bool AmuletSeen(HighPriestFieldSet f)
    {
        if (f == null) return false;
        bool sprites = f.amuletSprites != null && f.amuletSprites.Length > 0;
        return sprites || f.amuletEnabledFrames > 0;
    }

    public static string N1(HighPriestFieldSet f)
    {
        if (f == null) return Absent + "intro-not-observed)";
        if (!HeadSeen(f) && !AmuletSeen(f)) return Absent + "intro-not-observed)";
        string text = "observed(sample-only) head=";
        text += HeadSeen(f) ? "present=1 sprites=" + List(f.headSprites) : "present=0 sprites=-";
        text += " amulet=";
        if (AmuletSeen(f)) text += "present=1 sprites=" + List(f.amuletSprites);
        else text += "present=0 sprites=- missingFrames=" + N(f.amuletMissingFrames);
        text += " enabled=" + N(f.headEnabledFrames) + "/" + N(f.headDisabledFrames);
        return text;
    }

    public static string N2(HighPriestFieldSet f)
    {
        if (f == null || !HeadSeen(f)) return Absent + "fight-not-observed)";
        // recloak 只在「真的先被隐藏过、之后又显形」时才算恢复；单侧为零不能说成恢复。
        bool restored = f.headDisabledFrames > 0 && f.headEnabledFrames > 0;
        return "observed(sample-only) hiddenFrames=" + N(f.headDisabledFrames)
            + " recloak=" + (restored ? "restored=1" : "restored=0")
            + " rendererOff=" + N(f.headRendererOffFrames);
    }

    public static string N3(HighPriestFieldSet f)
    {
        if (f == null) return Absent + "no-independent-transition-confirmed)";
        bool mergoSeen = f.mergoStates != null && f.mergoStates.Length > 0;
        bool darkSeen = f.darkEdges > 0;
        if (!mergoSeen && !darkSeen) return Absent + "no-independent-transition-confirmed)";
        string text = "observed(sample-only) ";
        if (mergoSeen)
        {
            string states = "";
            for (int i = 0; i < f.mergoStates.Length; i++)
            {
                if (i > 0) states += ">";
                states += f.mergoStates[i];
            }
            text += "mergoStates=" + states + " transitions=" + N(f.mergoTransitions);
        }
        else text += Missing + "mergo)";
        text += " darkEdges=" + N(f.darkEdges)
            + " darkOn=" + N(f.darkOnFrame) + " darkOff=" + N(f.darkOffFrame);
        return text;
    }

    // 主机读原生 HealthHaver；客机没有专属 death controller（本 Boss 走通用 0x11 移除 +
    // 产品死亡回放），所以客机的「死亡已发生」= 副本消失或本端 healthHaver 归零。
    // 两个角色都用 HealthHaver 的 0 冒充「没死」是不对的，因此分开写。
    public static string N4(HighPriestFieldSet f)
    {
        if (f == null) return Absent + "death-not-reached)";
        if (f.role == "A")
        {
            if (f.deathFrame < 0) return Absent + "death-not-reached)";
            return "observed(sample-only) isDeadSeen=1 deathFrame=" + N(f.deathFrame);
        }
        if (!f.replicaDeathSeen) return Absent + "death-not-reached)";
        return "observed(sample-only) replicaDeath=seen=1 deathFrame=" + N(f.replicaDeathFrame)
            + " channel=replica-removal(no-dedicated-death-controller)";
    }

    public static string N5(HighPriestFieldSet f)
    {
        if (f == null) return Absent + "retirement-not-observed)";
        if (!f.replicaSeen && f.ambientRestoreFrame < 0) return Absent + "retirement-not-observed)";
        string text = "observed(sample-only) ambientBaseline=" + F(f.ambientBaseline)
            + " ambientMin=" + F(f.ambientMin) + " ambientRestored=" + N(f.ambientRestoreFrame)
            + " replica=";
        if (f.replicaSeen)
            text += "seen=1 samples=" + N(f.replicaSamples)
                + " darkOn=" + N(f.replicaDarkFrame) + " darkOff=" + N(f.replicaDarkOffFrame);
        else text += "seen=0";
        return text;
    }
}
