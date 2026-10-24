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
                }
                if (role == "A" && highPriestDeathFrame >= 0 && highPriestAmbientRestoreFrame >= 0) break;
                if (role != "A" && highPriestRoomReplicaSeen && highPriestReplicaDarkFrame >= 0
                    && highPriestReplicaDarkOffFrame >= 0) break;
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

    private void SummarizeHighPriestRoomObservation()
    {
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
