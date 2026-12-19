
// ---------------------------------------------------------------- second half: window / cases / receipts
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool ratArenaRequested, ratArenaIdentityOk, ratArenaEntrance;
    private string ratArenaIdentity = "-", ratArenaLayoutHash = "-", ratArenaProblem = "-";
    private int ratArenaRoomIndex = -1, ratArenaPrototypeIndex = -1;
    private int ratPerfFrames, ratPerfOver50, ratPerfOver100;
    private float ratPerfP50, ratPerfP95, ratPerfP99, ratPerfMax;

    private bool RatHostRegistered(AIActor actor)
    {
        if (actor == null) return false;
        IDictionary states = null;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return false; }
        if (states == null) return false;
        foreach (DictionaryEntry entry in states)
        {
            AIActor candidate = null;
            try { candidate = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { }
            if (ReferenceEquals(candidate, actor)) return true;
        }
        return false;
    }

    private IEnumerator RatWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool done = false;
            try { done = predicate(); }
            catch (Exception error) { Log("RAT-WAIT " + label + " threw: " + error.Message); }
            if (done) yield break;
            yield return null;
        }
        Log("RAT-WAIT timeout label=" + label + " stage=" + ratStage);
    }

    private IEnumerator RatObserveWindow(float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline) yield return null;
    }

    private void RatCheck(string group, string caseName, bool passed, string name, string observed)
    {
        if (!ratGroups.ContainsKey(group))
        { ratGroupsOrder.Add(group); ratGroups[group] = new List<string>(); }
        if (ratChecks.Count >= RatCheckRowsCap) { ratCheckRowsDropped++; return; }
        if (!ratGroups[group].Contains(name)) ratGroups[group].Add(name);
        ratChecks.Add(ChancebulonObject("group", group, "case", caseName, "name", name,
            "passed", passed, "observed", observed == null ? "-" : observed));
        if (!passed && String.Equals(group, "harness", StringComparison.Ordinal)) ratHarnessFailed = true;
    }

    private void RatUnobserved(string group, string caseName, string name, string why)
    {
        string row = group + ":" + caseName + ":" + name + "=" + why;
        if (!ratUnobserved.Contains(row) && ratUnobserved.Count < 64) ratUnobserved.Add(row);
    }

    private void RatAddUncovered(string row)
    {
        if (!ratUncovered.Contains(row) && ratUncovered.Count < 32) ratUncovered.Add(row);
    }

    private bool RatCaseSelected(string caseName)
    {
        for (int i = 0; i < ratCases.Count; i++)
            if (String.Equals(ratCases[i], caseName, StringComparison.Ordinal)) return true;
        return false;
    }

    private string[] RatParseCases(string argument, out string problem)
    {
        problem = null;
        List<string> parsed = new List<string>();
        if (String.IsNullOrEmpty(argument) || String.Equals(argument, "all", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = 0; i < RatCaseOrder.Length; i++) parsed.Add(RatCaseOrder[i]);
            return parsed.ToArray();
        }
        string[] parts = argument.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string one = parts[i].Trim();
            bool known = false;
            for (int k = 0; k < RatCaseOrder.Length; k++)
                if (String.Equals(one, RatCaseOrder[k], StringComparison.OrdinalIgnoreCase)) known = true;
            if (!known) { problem = "unknown case '" + one + "'"; return null; }
            if (!parsed.Contains(one)) parsed.Add(one);
        }
        if (parsed.Count == 0) { problem = "no case selected"; return null; }
        return parsed.ToArray();
    }

    // ---------------------------------------------------------------- the window
    private IEnumerator BossPresentationRatChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            ratHarnessFailed = true;
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Resourceful Rat presentation entry");
            yield break;
        }
        try
        {
            projectileInstanceIssue = RatIssue;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            ratArenaRequested = ProjectileInstanceArena.Enabled;
            string problem = null;
            ratArenaIdentityOk = ratArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out ratArenaRoomIndex, out ratArenaPrototypeIndex);
            ratArenaProblem = problem == null ? "-" : problem;
            if (!ratArenaIdentityOk)
            {
                ratHarnessFailed = true;
                InstanceFatal(false, "FAIL_ARENA", "Resourceful Rat fixture arena is not established: " + ratArenaProblem);
                yield break;
            }
            ratArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            ratArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            ratArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage)
            {
                ratHarnessFailed = true;
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            RequestFixtureHealth();
            ratPlayer = player;
            ratRoom = room;
            ratCasesArgument = Arg("-etgm-boss-presentation-cases");
            string caseProblem;
            string[] cases = RatParseCases(ratCasesArgument, out caseProblem);
            if (cases == null)
            {
                ratHarnessFailed = true;
                InstanceFatal(false, "FAIL_HARNESS", "the Resourceful Rat case argument is invalid: " + caseProblem);
                yield break;
            }
            for (int i = 0; i < cases.Length; i++) ratCases.Add(cases[i]);
            ratBossArgument = Arg("-etgm-boss-presentation-boss");
            if (String.IsNullOrEmpty(ratBossArgument)) ratBossArgument = "resourceful-rat";
            if (!String.Equals(ratBossArgument, "resourceful-rat", StringComparison.OrdinalIgnoreCase))
            {
                ratHarnessFailed = true;
                InstanceFatal(false, "FAIL_HARNESS", "this entry binds resourceful-rat only, got '"
                    + ratBossArgument + "'");
                yield break;
            }
            Log("RAT cases=" + String.Join(",", ratCases.ToArray()) + " boss=" + ratBossArgument);
            ratRunning = true;
            ratStartedFrame = Time.frameCount;
            ratStartedSeconds = Time.realtimeSinceStartup;
            Vector2 center = room.area.UnitCenter;
            player.WarpToPoint(center + new Vector2(role == "A" ? RatPlayerStandoff : -RatPlayerStandoff, -6f), false, true);
            RatHookInput();
            if (!RatDiscover(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                ratHarnessFailed = true;
                yield break;
            }
            Log("RAT binding entry=" + ratEntryName + " prefab=" + ratPrefabName + " guid=" + ratGuid
                + " scanned=" + ratScanned + " matches=" + ratMatches);
            if (role == "A")
            {
                if (!RatSpawn(player, room, out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    ratHarnessFailed = true;
                    yield break;
                }
                yield return RatWaitUntil("authority-rat-registered", delegate { return RatHostRegistered(ratActor); }, RatSpawnTimeoutSeconds);
                if (!RatHostRegistered(ratActor))
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the placed rat actor was not registered by the product.");
                    ratHarnessFailed = true;
                    yield break;
                }
            }
            else
            {
                yield return RatWaitUntil("client-rat-replica", delegate
                { return ratClientRat != null && ratClientRat.actor != null; }, RatReplicaWaitSeconds);
            }
            yield return Barrier("rat-ready");

            bool mechSelected = RatCaseSelected("mech-transition");
            if (mechSelected && role == "A")
            {
                if (!RatSpawnMech(player, room, out problem))
                {
                    ratMechProblem = problem;
                    ratHarnessFailed = true;
                    Log("RAT mech spawn failed: " + problem);
                }
                else
                {
                    yield return RatWaitUntil("authority-mech-registered", delegate { return RatHostRegistered(ratMechActor); }, RatSpawnTimeoutSeconds);
                }
            }
            else if (mechSelected && role != "A")
            {
                // 两端都要先绑 guid：`ratMechGuid` 原先只在 A 端 `RatSpawnMech` 里赋值，
                // B 端 `RatObserveClient` 的 guid 匹配于是永远对不上，`mechReplicaId=-1`
                // 读的是**我的空量具**而不是产品没建副本。这是纯只读的 EnemyDatabase 查找。
                string mechProblem;
                if (!RatDiscoverMech(out mechProblem))
                {
                    ratMechProblem = mechProblem;
                    Log("RAT mech discovery failed on client: " + mechProblem);
                }
                yield return RatWaitUntil("client-mech-replica", delegate
                { return ratClientMech != null && ratClientMech.actor != null; }, RatReplicaWaitSeconds);
            }
            yield return Barrier("rat-setup");

            for (int i = 0; i < ratCases.Count; i++)
            {
                string caseName = ratCases[i];
                if (!ratCompletedCases.Contains(caseName))
                {
                    ratStage = caseName;
                    yield return StartCoroutine(RatRunCase(caseName));
                    ratCompletedCases.Add(caseName);
                    RatRecordStage(caseName);
                }
                yield return Barrier("rat-" + caseName + "-recorded");
            }
            RatEvaluate();
        }
        finally
        {
            ratRunning = false;
            RatUnhookInput();
            if (fixtureHealthArmed) fixtureHealthRestored = InstanceRestoreFixtureHealth();
            WriteBossPresentationRatEvidence();
        }
    }

    private IEnumerator RatRunCase(string caseName)
    {
        if (String.Equals(caseName, "dialogue", StringComparison.Ordinal))
        {
            yield return StartCoroutine(RatCaseDialogue());
            yield break;
        }
        if (String.Equals(caseName, "burrow", StringComparison.Ordinal))
        {
            yield return StartCoroutine(RatCaseBurrow());
            yield break;
        }
        if (String.Equals(caseName, "mech-transition", StringComparison.Ordinal))
        {
            yield return StartCoroutine(RatCaseMechTransition());
            yield break;
        }
        RatCheck("harness", caseName, false, "known case", "unknown case '" + caseName + "'");
    }

    // ---------------------------------------------------------------- dialogue
    private IEnumerator RatCaseDialogue()
    {
        ratStage = "dialogue";
        if (role != "A")
        {
            float until = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < until) yield return null;
            // Fixture positive control for the client textbox instrument (synthetic, not product traffic):
            // proves TextBoxManager.ExtantTextBoxCount is observable on this peer before "client textboxMax=0"
            // is recorded as product-gap evidence. It is excluded from ratClientTextboxMax.
            if (ratPlayer != null)
            {
                ratClientTextboxPositiveControlArmed = true;
                bool controlShown = false;
                try
                {
                    TextBoxManager.ShowTextBox(ratPlayer.transform.position + new Vector3(0f, 2f, 0f),
                        ratPlayer.transform, 1.5f, "ETGM-RAT-CLIENT-TEXTBOX-CONTROL", "", true);
                    controlShown = true;
                }
                catch (Exception error) { Log("RAT client textbox positive control failed: " + error.Message); }
                // A yield cannot live inside a try/catch (CS1626), so the wait stays outside the guard.
                if (controlShown)
                {
                    float controlUntil = Time.realtimeSinceStartup + 1f;
                    while (Time.realtimeSinceStartup < controlUntil) yield return null;
                }
                try { TextBoxManager.ClearTextBox(ratPlayer.transform); } catch (Exception) { }
                ratClientTextboxPositiveControlArmed = false;
            }
            float rest = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < rest) yield return null;
            RatCheck("harness", "dialogue", ratClientTextBoxSamples > 0,
                "client sampled the dialogue window", "samples=" + ratClientTextBoxSamples
                + " maxTextBoxes=" + ratClientTextboxMax
                + " controlSeen=" + ratClientTextboxPositiveControlSeen
                + " controlMax=" + ratClientTextboxPositiveControlMax);
            // 客机真的把主机那段对白画出来了吗（#94 缺口 2026-11-05 已修）。
            // 正控会短暂显示一个合成框，但它被 `ratClientTextboxPositiveControlArmed` 排除在
            // `ratClientTextboxMax` 之外，所以这里的 max 只反映**产品**画上去的框。
            if (ratClientTextboxMax > 0)
                RatCheck("screenVisible", "dialogue", true, "the client replayed the boss dialogue box",
                    "maxTextBoxes=" + ratClientTextboxMax);
            else
                RatAddUncovered("UNCOVERED(product-gap:rat-intro-dialogue): client textboxMax=0"
                    + " controlSeen=" + ratClientTextboxPositiveControlSeen
                    + " controlMax=" + ratClientTextboxPositiveControlMax
                    + "（正控可见 ⇒ 采样器可用，产品没把对白发到客机）");
            yield break;
        }
        if (ratGeneric == null || ratIntro == null)
        {
            RatCheck("objectExists", "dialogue", false, "the rat intro components exist", "generic/intro=null");
            yield break;
        }
        ratIntroTriggered = true;
        ratIntroBeginFrame = Time.frameCount;
        RatDiagnoseIntroStrings();
        Log("RAT text-source language=" + ratTextSourceLanguage + " key=" + ratTextSourceKey
            + " resolved=" + ratTextSourceResolved + " empty=" + ratTextSourceResolvedEmpty
            + " allCandidatesEmpty=" + ratTextSourceAllCandidatesEmpty);
        try { ratGeneric.TriggerSequence(ratPlayer); }
        catch (Exception error)
        {
            RatCheck("screenVisible", "dialogue", false, "the native GenericIntroDoer.TriggerSequence ran",
                "threw: " + error.Message);
            yield break;
        }
        float deadline = Time.realtimeSinceStartup + RatIntroTimeoutSeconds;
        int advanceRequests = 0;
        int lastRequestFrame = -100;
        int boxFirstFrame = -1;
        bool finished = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            RatSampleTextboxes();
            bool running = false;
            try { running = Convert.ToBoolean(RatGenericRunningField.GetValue(ratGeneric), CultureInfo.InvariantCulture); }
            catch (Exception) { }
            try { finished = ratIntro.IsIntroFinished; }
            catch (Exception) { finished = false; }
            // ratTextBoxCount is reset to 0 by RatSampleTextboxes when no box is visible, so it means
            // "a box is on screen now" and does not depend on which child transform the intro doer uses.
            bool boxNow = ratTextBoxCount > 0;
            if (!boxNow) boxFirstFrame = -1;
            else if (boxFirstFrame < 0) boxFirstFrame = Time.frameCount;
            // w1 pressed on the first box frame. The native intro calls ShowTextBox(instant:false), and that
            // path leaves the mesh empty until the reveal coroutine runs after the 0.06 s scale-up
            // (decompiled/TextBoxManager.cs:606-615 and :366-412). Pressing that early cleared the box before
            // the text existed, which is why w1 recorded "text=-". Wait for a sampled non-empty text, with a
            // bounded 90-frame grace so an actually-empty line can still be advanced.
            bool textReadable = !String.Equals(ratTextBoxLastSampleText, "-", StringComparison.Ordinal);
            bool graceExpired = boxNow && boxFirstFrame >= 0 && Time.frameCount - boxFirstFrame > 90;
            if (boxNow && (textReadable || graceExpired) && Time.frameCount - lastRequestFrame > 12)
            {
                RatRequestAdvance();
                advanceRequests++;
                lastRequestFrame = Time.frameCount;
            }
            if (finished && !running) break;
            yield return null;
        }
        RatSampleTextboxes();
        ratAdvancePresses = ratAdvanceCommits;
        ratIntroCompleted = finished;
        ratIntroEndFrame = Time.frameCount;
        // Capture the intro's own truth before the fixture's positive control touches the same bookkeeping.
        string introTextBoxText = ratTextBoxText;
        bool introTextBoxSeen = ratTextBoxSeen;
        bool introTextBoxParentIsRat = ratTextBoxParentIsRat;
        int introTextBoxCount = ratTextBoxCount;
        bool introMatchedCandidate = ratTextMatchedCandidate;
        int introTextBoxFrames = ratTextBoxFrames;
        RatRunTextboxPositiveControl();
        Log("RAT textbox positive control text=" + ratTextboxPositiveControlText
            + " ok=" + ratTextboxPositiveControl + " introText=" + introTextBoxText);
        ratTextBoxText = introTextBoxText;
        ratTextBoxSeen = introTextBoxSeen;
        ratTextBoxParentIsRat = introTextBoxParentIsRat;
        ratTextBoxCount = introTextBoxCount;
        ratTextMatchedCandidate = introMatchedCandidate;
        ratTextBoxFrames = introTextBoxFrames;
        ratMouthObservable = false;
        for (int i = 0; i < ratMouthClips.Count; i++)
        {
            string clip = ratMouthClips[i];
            if (clip.IndexOf("talk", StringComparison.OrdinalIgnoreCase) >= 0
                || clip.IndexOf("mouth", StringComparison.OrdinalIgnoreCase) >= 0
                || clip.IndexOf("speak", StringComparison.OrdinalIgnoreCase) >= 0) ratMouthObservable = true;
        }
        RatCheck("objectExists", "dialogue", ratSpawned && ratIntro != null && ratGeneric != null && ratDeath != null,
            "the original rat prefab carries controller/intro/generic/death",
            "entry=" + ratEntryName + " prefab=" + ratPrefabName + " spawned=" + ratSpawned);
        if (introTextBoxText != "-")
        {
            RatCheck("screenVisible", "dialogue", introTextBoxSeen && introTextBoxParentIsRat,
                "the native intro showed a text box on the rat (speech text observable)",
                "seen=" + introTextBoxSeen + " parentIsRat=" + introTextBoxParentIsRat
                + " text=" + introTextBoxText + " sourceLang=" + ratTextSourceLanguage);
        }
        else
        {
            // FI-015: an empty text witness is not turned into FAIL_NATIVE. Publish the whole instrument
            // picture (source resolution + reader positive control) and let the analyzer classify it
            // INCOMPLETE unless/until the source is shown to carry text in this environment.
            RatUnobserved("screenVisible", "dialogue", "textbox-text",
                "the native intro box was present on the rat but carried no text; seen=" + introTextBoxSeen
                + " parentIsRat=" + introTextBoxParentIsRat + " sourceLang=" + ratTextSourceLanguage
                + " expectedKey=" + ratTextSourceKey + " resolvedEmpty=" + ratTextSourceResolvedEmpty
                + " allCandidatesEmpty=" + ratTextSourceAllCandidatesEmpty
                + " positiveControl=" + ratTextboxPositiveControl
                + " controlText=" + ratTextboxPositiveControlText);
        }
        RatCheck("screenVisible", "dialogue", ratIntroCompleted && ratPhasesSeen.Count >= 1,
            "the native intro finished after the dialogue", "finished=" + ratIntroCompleted
            + " phases=" + ratPhasesSeen.Count + " advanceRequests=" + advanceRequests);
        RatCheck("peersSync", "dialogue", ratAdvancePresses >= 1,
            "at least one native advance press was committed", "advancePresses=" + ratAdvancePresses);
        if (!ratTextMatchedCandidate)
            RatUnobserved("screenVisible", "dialogue", "text-table-match",
                "the shown text did not compare equal to any #RATFIGHTINTRO_* string this process could resolve");
        if (!ratMouthObservable)
        {
            RatUnobserved("screenVisible", "dialogue", "cell:mouth-animation",
                "native TalkRaw only calls TextBoxManager.ShowTextBox/ClearTextBox (decompiled/ResourcefulRatIntroDoer.cs:96-106);"
                + " SpecificIntroDoer.StartIntro is empty (:29-31); observed clips=" + String.Join(",", ratMouthClips.ToArray()));
            RatAddUncovered("UNCOVERED(cell:rat-dialogue-mouth-animation): 原生对白协程没有嘴型/动画播放调用（decompiled/ResourcefulRatIntroDoer.cs:96-106；decompiled/SpecificIntroDoer.cs:29-31），"
                + "嘴型不可观测；只发布发言文本与 intro animator 的 clip 名，不用文本出现代证嘴型。");
        }
        RatUnobserved("screenVisible", "dialogue", "fixture:rat-intro-writes-gamestats-flags",
            "native SelectIntroString calls GameStatsManager.SetFlag (decompiled/ResourcefulRatIntroDoer.cs:30-75),"
            + " so the chosen line depends on the runtime save's flags; the runner owns save backup/restore");
        RatAddUncovered("UNCOVERED(fixture:rat-intro-writes-gamestats-flags): 原生 SelectIntroString 会写 GameStatsManager 标记"
            + "（decompiled/ResourcefulRatIntroDoer.cs:30-75），重复窗口会选不同台词；只影响 runtime save，正式存档由 runner 备份/还原，"
            + "夹具不改产品统计，也不假定固定台词。");
    }

    // ---------------------------------------------------------------- burrow
    private IEnumerator RatCaseBurrow()
    {
        ratStage = "burrow";
        if (role != "A")
        {
            yield return RatWaitUntil("client-burrow-removal", delegate
            { return ratClientRat != null && ratClientRat.goneFrame >= 0; }, 15f);
            // #94：重放在这一具移出 `enemyStates` 之后才开始（0.99 s 预热 + 7 单位/秒的 move 段），
            // 所以不能在 goneFrame 当帧就收工——那正好会漏掉整场戏。等到三个剪辑都出现，
            // 或身体被销毁（`retiringGoneFrame`）为止，上限沿用夹具的观察窗。
            yield return RatWaitUntil("client-burrow-replay", delegate
            {
                if (ratClientRetiringGoneFrame >= 0) return true;
                bool move = false, dodge = false, pitfall = false;
                for (int i = 0; i < ratClientRetiringClips.Count; i++)
                {
                    string clip = ratClientRetiringClips[i];
                    if (RatClipMatchesFamily(clip, RatMoveClipAliases)) move = true;
                    if (RatClipMatchesFamily(clip, RatDodgeClipAliases)) dodge = true;
                    if (RatClipMatchesFamily(clip, RatPitfallClipAliases)) pitfall = true;
                }
                return move && dodge && pitfall;
            }, 20f);
            string clips = ratClientRat == null ? "-" : (ratClientRat.firstClip + ".." + ratClientRat.lastClip);
            string retiring = ratClientRetiringClips.Count == 0
                ? "-" : String.Join(">", ratClientRetiringClips.ToArray());
            // The client's replica values are gap evidence, not a product assertion: a missing replica must not
            // turn the window into a harness failure. This check only proves the observation path ran.
            RatCheck("harness", "burrow", ratFrameDeltas.Count > 0,
                "client sampled frames during the burrow case",
                "id=" + (ratClientRat == null ? -1 : ratClientRat.id) + " first..last=" + clips
                + " goneFrame=" + (ratClientRat == null ? -1 : ratClientRat.goneFrame)
                + " tombstoned=" + (ratClientRat != null && ratClientRat.tombstoned)
                + " retiringClips=" + retiring
                + " retiringFrame=" + ratClientRetiringFrame
                + " retiringGoneFrame=" + ratClientRetiringGoneFrame
                + " frames=" + ratFrameDeltas.Count);
            // #94：缺口行只在**实测不完整**时登记。判据与分析器同一套别名族
            // （`RatClipMatchesFamily` / `clip_matches`），两边不会各说一套。
            bool replayMove = false, replayDodge = false, replayPitfall = false;
            for (int i = 0; i < ratClientRetiringClips.Count; i++)
            {
                string clip = ratClientRetiringClips[i];
                if (RatClipMatchesFamily(clip, RatMoveClipAliases)) replayMove = true;
                if (RatClipMatchesFamily(clip, RatDodgeClipAliases)) replayDodge = true;
                if (RatClipMatchesFamily(clip, RatPitfallClipAliases)) replayPitfall = true;
            }
            if (!(replayMove && replayDodge && replayPitfall))
            {
                RatAddUncovered("UNCOVERED(product-gap:rat-burrow-death-show): 客机钻地重放未完整——"
                    + "实测 retiringClips=" + retiring + " move=" + replayMove + " dodge=" + replayDodge
                    + " pitfall=" + replayPitfall + " goneFrame=" + (ratClientRat == null ? -1 : ratClientRat.goneFrame)
                    + "。客机不进原生 `BossDeathCR`（`OpenGrate`/`EnablePitfalls` 是权威写，且"
                    + "`FindObjectOfType<ResourcefulRatBossRoomController>` 无 null 保护），走专用重放"
                    + "（src/EtgMultiplayerBossDeath.cs 的 `ReplayRatBurrowDeathShowRoutine`）。");
            }
            yield break;
        }
        if (ratActor == null || ratActor.healthHaver == null)
        {
            RatCheck("objectExists", "burrow", false, "the rat actor is alive before the scheduled death",
                "actor/health=null");
            yield break;
        }
        HealthHaver health = ratActor.healthHaver;
        ratDeathPreconditions = health.ManualDeathHandling && health.OverrideKillCamTime.HasValue
            && Math.Abs(health.OverrideKillCamTime.Value - 5f) < 0.001f && health.TrackDuringDeath;
        RatCheck("objectExists", "burrow", ratDeathPreconditions,
            "the native death controller installed ManualDeathHandling/OverrideKillCamTime=5/TrackDuringDeath",
            "manual=" + health.ManualDeathHandling + " killCam=" + (health.OverrideKillCamTime.HasValue
                ? health.OverrideKillCamTime.Value.ToString("0.###", CultureInfo.InvariantCulture) : "null")
            + " track=" + health.TrackDuringDeath);
        string problem;
        if (!RatAttachRoomController(out problem))
        {
            RatCheck("harness", "burrow", false, "the fixture rat room controller was attached", problem);
            yield break;
        }
        yield return RatWaitUntil("room-controller-late-start", delegate
        {
            if (ratRoomController == null) return false;
            RoomHandler wired = null;
            try { wired = Member<RoomHandler>(ratRoomController, "m_ratRoom"); }
            catch (Exception) { }
            return wired != null;
        }, 8f);
        yield return null;
        // w1 sampled the 4x4 baseline *before* the fixture controller's LateStart() ran; LateStart calls
        // EnablePitfalls(false), which sets fallingPrevented=true on the authored cells
        // (decompiled/ResourcefulRatBossRoomController.cs:40 and :86-97). The baseline therefore read 16 open
        // and the native EnablePitfalls(true) afterwards could not show a change. Sample the closed baseline
        // here, after the wiring is up and immediately before the death is dispatched.
        ratPitfallBefore = RatCountOpenPitfallCells();
        string killProblem;
        if (!RatStageKillCam(out killProblem)) Log("RAT kill-cam staging failed: " + killProblem);
        ratDeathFrame = Time.frameCount;
        try
        {
            health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
                "etgm-rat-burrow-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        }
        catch (Exception error)
        {
            RatCheck("screenVisible", "burrow", false, "the real HealthHaver.ApplyDamage dispatched the death",
                "threw: " + error.Message);
            yield break;
        }
        ratDeathDispatched = true;
        yield return RatWaitUntil("burrow-actor-destroyed", delegate { return ratActor == null; }, RatDeathTimeoutSeconds);
        float pitDeadline = Time.realtimeSinceStartup + 6f;
        while (Time.realtimeSinceStartup < pitDeadline)
        {
            int open = RatCountOpenPitfallCells();
            if (open > ratPitfallBefore) break;
            yield return null;
        }
        ratPitfallAfter = RatCountOpenPitfallCells();
        yield return RatObserveWindow(1.5f);
        string sequence = String.Join(">", ratClipSequence.ToArray());
        ratBurrowSequence = sequence;
        // Contract: the product's real clip names are run_left/dodge_left; the check accepts the alias
        // families (move in {move,run_*,walk_*}, dodge in {dodge,dodge_*,roll_*}) and never renames the fixture.
        bool hasMove = RatSequenceHasFamily(ratClipSequence, RatMoveClipAliases);
        bool hasDodge = RatSequenceHasFamily(ratClipSequence, RatDodgeClipAliases);
        bool hasPitfall = RatSequenceHasFamily(ratClipSequence, RatPitfallClipAliases);
        RatCheck("screenVisible", "burrow", hasMove && hasDodge && hasPitfall,
            "the native burrow played move>dodge>pitfall (alias families: " + RatAliasBasis() + ")",
            "clipSequence=" + sequence + " move=" + hasMove + " dodge=" + hasDodge + " pitfall=" + hasPitfall);
        if (ratPitfallBefore < 0 || ratPitfallAfter < 0)
        {
            // FI-015: the cell scan is the witness. When it is unavailable (-1 sentinel) the value is not
            // evidence, so it is published as UNOBSERVED and never turned into a product failure.
            RatUnobserved("peersSync", "burrow", "pitfall-cell-witness",
                "the authored 4x4 pitfall-cell scan was unavailable (before=" + ratPitfallBefore
                + " after=" + ratPitfallAfter + "); UNOBSERVED, not a product verdict");
        }
        else
        {
            RatCheck("peersSync", "burrow", ratPitfallAfter > ratPitfallBefore,
                "the room controller opened the authored 4x4 pitfall cells",
                "before=" + ratPitfallBefore + " after=" + ratPitfallAfter + " cells=" + ratPitfallCells);
        }
        if (ratKillCamSeen)
        {
            RatCheck("screenVisible", "burrow", ratKillCamCountdownSeen,
                "BossKillCam accepted the native phase countdown 0.5",
                "killCamSeen=" + ratKillCamSeen + " staged=" + ratKillCamStaged
                + " countdown=" + ratKillCamCountdown + " countdownSeen=" + ratKillCamCountdownSeen);
        }
        else
        {
            // FI-015: the native call is guarded by Object.FindObjectOfType<BossKillCam>()
            // (decompiled/ResourcefulRatDeathController.cs:62-66). Without a staged cam the 0.5 countdown
            // cannot be witnessed in this arena, and that is INCOMPLETE, not FAIL_NATIVE.
            RatUnobserved("screenVisible", "burrow", "fixture:no-boss-kill-cam",
                "no BossKillCam object was found in the arena; staged=" + ratKillCamStaged
                + " problem=" + ratKillCamProblem + " countdownSeen=" + ratKillCamCountdownSeen
                + " countdown=" + ratKillCamCountdown);
        }
        RatCheck("peersSync", "burrow", ratActorGoneFrame >= 0,
            "the native death sequence destroyed the rat actor", "goneFrame=" + ratActorGoneFrame);
        RatUnobserved("screenVisible", "burrow", "fixture:grate-animation-not-authored",
            "arena has no authored rat_grate resource; grateAnimator borrows the rat's own animator so OpenGrate"
            + " does not throw, but the grate clip lookup fails and is recorded as grateClipPresent=false");
        RatAddUncovered("UNCOVERED(fixture:grate-animation-not-authored): arena 无鼠王房 prefab 的原生格栅；夹具补同类型"
            + " ResourcefulRatBossRoomController 并借用鼠王自己的 animator，rat_grate clip 不存在（只记录，不伪造格栅动画）。");
        RatAddUncovered("UNCOVERED(fixture:pitfall-geometry-not-authored): EnablePitfalls 只翻 4x4 格的 fallingPrevented 标志；"
            + "arena 没有 PIT 格，玩家不会真的坠落，坑洞物理不在本夹具。");
    }

    // ---------------------------------------------------------------- mech transition
    private IEnumerator RatCaseMechTransition()
    {
        ratStage = "mech-transition";
        if (role != "A")
        {
            // 主人在这条 case 里要跑完整套致死驱动（`RatCaseMechTransition` 的 A 分支：
            // 挂房间控制器 → ApplyDamage → 等 Punchout 最多 25 s），客机侧的死亡重放
            // 发生在那之后。原先是固定 14 s，判据在死亡剪辑出现之前就定格了
            //（窗口 `rat95-death5`/`death6`：probe 在 frame 3485 读到 `clip=death`，
            // 而客机检查早已求值）。改为：等到读到死亡剪辑并退休，或 45 s 兜底。
            float until = Time.realtimeSinceStartup + 45f;
            while (Time.realtimeSinceStartup < until)
            {
                if (ratClientMechDeathClips.Contains("death") && ratClientMech.goneFrame >= 0) break;
                yield return null;
            }
            RatCheck("harness", "mech-transition", ratFrameDeltas.Count > 0,
                "client sampled frames during the mech-transition case", "id=" + (ratClientMech == null ? -1 : ratClientMech.id)
                + " firstClip=" + (ratClientMech == null ? "-" : ratClientMech.firstClip)
                + " zoomMax=" + ratClientZoomMax + " clientBossIntro=" + ratClientBossIntroSeen
                + " frames=" + ratFrameDeltas.Count);
            // #95 N2：客机侧的两具部件读数。判据是「两具**彼此不同**」——同一具读两遍时
            // 左右永远相等，那正是量具假阳性；`partChanged` 另记但不当判据：两具静止时
            // clip 本来就不变，拿它判红等于要求产品在 idle 里换帧。
            RatCheck("screenVisible", "mech-transition", ratClientMechPartDiffer,
                "the client mech replica carries two independently-animated parts (TailGun vs Radome)",
                "first=" + ratClientMechPartFirst + " last=" + ratClientMechPartLast
                + " samples=" + ratClientMechPartSamples + " differ=" + ratClientMechPartDiffer
                + " changed=" + ratClientMechPartChanged
                + " mechReplicaId=" + (ratClientMech == null ? -1 : ratClientMech.id));
            // #95 N2 镜像件：产品 0xAD 那一对在客机上到底有没有被画出来、帧号会不会变。
            // 这是「客机也驱动这两具」的唯一直接读数——原件的 clip 恒为初始值，不能代证。
            // 判据是「曾经**两具都**读到帧号」，不是首帧：首帧采样时产品那张表通常还没建，
            // 读到 `none` 是常态（窗口 `rat95-mirror-20261106` 的 `mirrorFirst=none` 就是它，
            // 而同一窗 `mirrorLast=150>141`、`mirrorChanged=True`）。
            RatCheck("children", "mech-transition", ratClientMechMirrorSeen,
                "the client draws the mech TailGun/Radome through the product 0xAD mirror table",
                "mirrorSeen=" + ratClientMechMirrorSeen
                + " mirrorFirst=" + ratClientMechMirrorFirst + " mirrorLast=" + ratClientMechMirrorLast
                + " mirrorChanged=" + ratClientMechMirrorChanged
                + " steps=" + String.Join(">", ratClientMechMirrorSteps.ToArray()));
            // #95 N4 客机侧：机甲死亡重放。产品的专用重放播 `death` 剪辑、播完由退休台账收尾。
            // 这两个字段一起判：只播不收 = 尸体永久留着；只收不播 = 客机看不到死亡演出。
            RatCheck("body", "mech-transition",
                ratClientMechDeathClips.Contains("death") && ratClientMech.goneFrame >= 0,
                "the client replays the mech death clip and then retires the replica",
                "deathClips=[" + String.Join(",", ratClientMechDeathClips.ToArray()) + "]"
                + " deathFrame=" + ratClientMechDeathFrame
                + " goneFrame=" + (ratClientMech == null ? -1 : ratClientMech.goneFrame));
            // #95 N1：产品的 0xB8 灯光流在客机上有没有把这次变暗落下来。只记录，不判红——
            // 客机这一具是**夹具在同房 spawn 出来的**，原生路径上它属于另一个房间，
            // 所以本窗的客机读数不能当成产品缺口证据。
            RatUnobserved("screenVisible", "mech-transition", "fixture:client-dark-same-room",
                "client darkSeen=" + ratClientDarkSeen + " pointLightMin=" + ratClientLightMultiplierMin
                + " darkEndFrame=" + ratClientDarkEndFrame + " ambientMin=" + ratClientAmbientMin
                + " ambientAfterEnd=" + ratClientAmbientAfterEnd
                + "; the arena is one room, so this reading cannot separate product lighting delivery"
                + " from the fixture's own staged spawn");
            // #95 N3：客机镜头跟随。原生推近是把 `OverrideZoomScale` 调**小**（MGR 的
            // `ModifyCamera(true)` 设 0.66），所以判据读 `zoomMin` 而不是 `zoomMax` ——
            // 原来用最大值，0.66 永远输不过初始 1.0，读数恒为 1，那是量具写反了。
            // 产品日志 `BOSS-ZOOM-WRITE target=0.660 current=0.660` 是同一件事的另一条证据。
            RatCheck("screenVisible", "mech-transition", ratClientZoomMin > 0f && ratClientZoomMin < 0.9f,
                "the client followed the host's camera zoom-in (MGR ModifyCamera sets 0.66)",
                "zoomMin=" + ratClientZoomMin + " zoomMax=" + ratClientZoomMax
                + " clientBossIntro=" + ratClientBossIntroSeen);
            // #95「战斗」：0xAD 只传 spriteId，跨端比对只能比 id 序列。
            // 判据**不在这一端算**——主机与客机各写自己的 `projectile-instance.json`，
            // 单端看不到对方。配对在 `tests/analyze_rat_receipts.py` 的 `check_mech_part_ids`
            // 里做（它两端都读）。这里只把序列换出去。
            RatAddUncovered("UNCOVERED(product-gap:rat-mech-room-transition): 客机不做跨房接管"
                + "（WarpToPoint/TransformToDestroyedRoom/Punchout 都是权威写，客机不跑），"
                + "但 0x70 的镜头通道（机位 + zoomTarget/zoomCurrent）逐帧写回、实测成立；"
                + "本窗 zoomMin=" + ratClientZoomMin + " clientBossIntro=" + ratClientBossIntroSeen
                + "；不把 0x70 入场帧或合成入场当作房间接管。");
            yield break;
        }
        string problem;
        if (!ratMechSpawned)
        {
            RatCheck("objectExists", "mech-transition", false, "the metal gear rat prefab was discovered and spawned",
                ratMechProblem == null ? "-" : ratMechProblem);
            yield break;
        }
        if (!RatHostRegistered(ratMechActor))
        {
            RatCheck("harness", "mech-transition", false, "the metal gear rat actor registered in the product",
                "actor=" + (ratMechActor == null ? "null" : ratMechActor.name));
            yield break;
        }
        if (ratActor == null)
        {
            if (!RatSpawn(ratPlayer, ratRoom, out problem))
            {
                RatCheck("harness", "mech-transition", false, "a fresh rat actor for the transition case was placed", problem);
                yield break;
            }
            yield return RatWaitUntil("authority-rat2-registered", delegate { return RatHostRegistered(ratActor); }, RatSpawnTimeoutSeconds);
        }
        if (ratActor == null || ratActor.healthHaver == null)
        {
            RatCheck("harness", "mech-transition", false, "a live rat actor exists before the transition death",
                "actor/health=null");
            yield break;
        }
        if (!RatAttachRoomController(out problem))
        {
            RatCheck("harness", "mech-transition", false, "the fixture rat room controller was attached", problem);
            yield break;
        }
        yield return RatWaitUntil("room-controller-wiring", delegate
        {
            if (ratRoom == null) return false;
            try { return ratRoom.TargetPitfallRoom != null && ratRoom.OnTargetPitfallRoom != null; }
            catch (Exception) { return false; }
        }, 10f);
        ratMechWiring = ratRoom != null && ratRoom.TargetPitfallRoom != null
            && ratRoom.OnTargetPitfallRoom != null;
        ratMechWiringTargetSameRoom = ratRoom != null
            && ReferenceEquals(ratRoom.TargetPitfallRoom, ratRoom);
        ratMechWiringForcePitfall = ratRoom != null && ratRoom.ForcePitfallForFliers;
        ratMechWiringFrame = Time.frameCount;
        RatCheck("peersSync", "mech-transition", ratMechWiring,
            "the native room controller wired TargetPitfallRoom + OnTargetPitfallRoom",
            "wiring=" + ratMechWiring + " sameRoom=" + ratMechWiringTargetSameRoom
            + " forcePitfallForFliers=" + ratMechWiringForcePitfall + " problem=" + ratMechProblem);
        if (!ratMechWiring)
        {
            RatCheck("harness", "mech-transition", false, "the native room controller produced the pitfall callback",
                "TargetPitfallRoom/OnTargetPitfallRoom stayed null; arena has only one room");
            yield break;
        }
        yield return RatWaitUntil("mech-static-list", delegate
        {
            return ratMechActor != null && StaticReferenceManager.AllEnemies != null
                && StaticReferenceManager.AllEnemies.Contains(ratMechActor);
        }, 6f);
        if (ratMechActor == null || StaticReferenceManager.AllEnemies == null
            || !StaticReferenceManager.AllEnemies.Contains(ratMechActor))
        {
            RatCheck("harness", "mech-transition", false,
                "the spawned metal gear rat reached StaticReferenceManager.AllEnemies",
                "the native DoMetalGearPitfall lookup would fail for this actor");
            yield break;
        }
        HealthHaver health = ratActor.healthHaver;
        if (!health.IsDead)
        {
            try
            {
                health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
                    "etgm-rat-mech-transition", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
            }
            catch (Exception error)
            {
                RatCheck("harness", "mech-transition", false, "the transition death was dispatched by real damage",
                    "threw: " + error.Message);
                yield break;
            }
        }
        yield return RatWaitUntil("transition-rat-destroyed", delegate { return ratActor == null; }, RatDeathTimeoutSeconds);
        ratMechCallbackCalled = true;
        ratMechCallbackFrame = Time.frameCount;
        try
        {
            ratRoom.OnTargetPitfallRoom();
            ratMechCallbackInvoked = true;
        }
        catch (Exception error)
        {
            RatCheck("harness", "mech-transition", false, "the native room callback ran",
                "threw: " + error.Message);
            yield break;
        }
        yield return RatObserveWindow(9f);
        RatCheck("screenVisible", "mech-transition", ratMechCameraLocked
            && ratMechZoomAtCallback >= 0.55f && ratMechZoomAtCallback <= 0.8f,
            "the native DoMetalGearPitfall set the 0.66 room camera", "zoomAtCallback=" + ratMechZoomAtCallback
            + " zoomMax=" + ratMechZoomMax + " locked=" + ratMechCameraLocked);
        RatCheck("harness", "mech-transition", ratMechInitSeen,
            "MetalGearRatIntroDoer.Init ran in the arena (harness prerequisite for the mech intro)",
            "init=" + ratMechInitSeen + " music=" + ratMechMusicSeen);
        if (ratMechInitSeen)
            RatCheck("screenVisible", "mech-transition", ratMechIntroTriggered || ratMechIntroPhaseSeen >= 1,
                "the native metal gear rat intro was triggered by the pitfall chain",
                "triggered=" + ratMechIntroTriggered + " phaseSeen=" + ratMechIntroPhaseSeen);
        else
            RatUnobserved("screenVisible", "mech-transition", "mech-intro",
                "Init did not run, so the mech TriggerSequence half is not observable in this arena");
        RatCheck("peersSync", "mech-transition", ratMechInputOverrideSeen && ratMechSpinfallSeen,
            "the native chain overrode player input and spun the players down",
            "inputOverride=" + ratMechInputOverrideSeen + " spinfall=" + ratMechSpinfallSeen);
        // #95 N2：主机侧两具部件各自在动。判据同客机：两具**彼此不同**（同一具读两遍时恒等）。
        RatCheck("screenVisible", "mech-transition", ratMechPartDiffer,
            "the host mech carries two independently-animated parts (TailGun vs Radome)",
            "first=" + ratMechPartFirst + " last=" + ratMechPartLast
            + " samples=" + ratMechPartSamples + " differ=" + ratMechPartDiffer
            + " changed=" + ratMechPartChanged);
        // #95 N1：`Init()` 直调 ParentRoom.BecomeTerrifyingDarkRoom（`:51`），不经房间事件表。
        // 判据只看「那次调用真的把房间变暗了」，不看幅度——0f 时长的目标值由原生取，
        // 拿绝对值判红等于要求产品给出我没读过的常数。
        RatCheck("screenVisible", "mech-transition", ratMechDarkSeen,
            "MetalGearRatIntroDoer.Init drove the room dark (script call, not a room event table)",
            "darkSeen=" + ratMechDarkSeen + " ambientLit=" + ratMechAmbientLit
            + " ambientDark=" + ratMechAmbientDark + " pointLightMin=" + ratMechLightMultiplierMin);
        RatCheck("screenVisible", "mech-transition", ratMechIntroDummySeen || ratMechIntroLightsSeen,
            "the mech intro dummies were lit (intro dummy / intro dummy lights)",
            "dummy=" + ratMechIntroDummySeen + " lights=" + ratMechIntroLightsSeen
            + " samples=" + ratMechDummySamples + " row=" + ratMechDummyRow);
        // #95 N1 退场半格：按一次原生跳过（`MenuSelectAction`，`BraveInput.cs:261` 是
        // `MenuInteractPressed` 的来源之一），`GenericIntroDoer.cs:222-258` 的跳过分支会调
        // `EndIntro()`，后者执行 `EndTerrifyingDarkRoom`（`MetalGearRatIntroDoer.cs:142`）。
        // 只在确实变暗过之后请求；没变暗就不按，免得把默认亮度读成退场。
        if (ratMechDarkSeen && !ratMechSkipRequested)
        {
            ratMechSkipRequested = true;
            ratMechSkipFrame = Time.frameCount;
            RatRequestAdvance();
        }
        yield return RatObserveWindow(6f);
        if (!ratMechDarkSeen)
            RatUnobserved("screenVisible", "mech-transition", "mech-dark-teardown",
                "the room never became dark, so EndIntro's EndTerrifyingDarkRoom half has nothing to undo");
        else if (!ratMechDarkEnded)
            RatUnobserved("screenVisible", "mech-transition", "mech-dark-teardown",
                "the skip was requested at frame " + ratMechSkipFrame + " but the room stayed dark;"
                + " the intro may still be in a phase that ignores MenuInteractPressed"
                + " (SuppressSkipping or a non-BossCard phase)");
        RatCheck("screenVisible", "mech-transition", !ratMechDarkSeen
            || (ratMechSkipRequested && ratMechDarkEnded),
            "the intro skip ran EndIntro and lifted the dark room (EndTerrifyingDarkRoom)",
            "darkSeen=" + ratMechDarkSeen + " skipFrame=" + ratMechSkipFrame
            + " ended=" + ratMechDarkEnded + " endFrame=" + ratMechDarkEndFrame
            + " ambientAfterEnd=" + ratMechAmbientAfterEnd
            + " ambientPeak=" + ratMechAmbientPeak
            + " ambientSettled=" + ratMechAmbientSettled);
        RatUnobserved("screenVisible", "mech-transition", "fixture:staged-same-room",
            "the arena has one room; the rat and metal gear rat share it, so TargetPitfallRoom points at the"
            + " same room and no real cross-room pit fall happens");
        // #95 N3：真正打死机甲，看 Punchout 接管。`OnDeathCR` 需要 `MetalGearRatRoomController`
        // （`:105` 的 `FindObjectOfType`）不判空，所以先把那具组件挂上；这不是绕过产品，
        // 是复现「机甲房里死」的前置条件，与 `ratRoomController` 的既有挂法同源。
        if (ratMechActor != null && ratMechActor.healthHaver != null)
        {
            if (!RatAttachMechRoomController(out problem))
                RatUnobserved("screenVisible", "mech-transition", "mech-punchout",
                    "the MetalGearRatRoomController could not be staged: " + problem);
            else
            {
                HealthHaver mechHealth = ratMechActor.healthHaver;
                if (!mechHealth.IsDead)
                {
                    try
                    {
                        mechHealth.ApplyDamage(mechHealth.GetCurrentHealth() + mechHealth.Armor + 100000f,
                            Vector2.right, "etgm-mech-punchout", CoreDamageTypes.None,
                            DamageCategory.Unstoppable, true, null, true);
                    }
                    catch (Exception error)
                    {
                        RatUnobserved("screenVisible", "mech-transition", "mech-punchout",
                            "the mech death threw: " + error.Message);
                    }
                }
                yield return RatWaitUntil("mech-punchout", delegate { return ratPunchoutSpawned; }, 25f);
            }
        }
        else
        {
            RatUnobserved("screenVisible", "mech-transition", "mech-punchout",
                "no live mech actor to kill, so OnDeathCR's PunchoutMinigame half is not observable");
        }
        if (ratPunchoutSpawned)
        {
            yield return RatObserveWindow(6f);
            // `coop player` **不**算判据：`PunchoutController.Init`（:207）按
            // `CurrentGameType == COOP_2_PLAYER` 显式把它关掉，而本 mod 全程 SINGLE_PLAYER 拓扑，
            // 所以它在原生里本来就该是关的。把它写成判据会得到一条恒假的红。
            RatCheck("screenVisible", "mech-transition", ratPunchoutParts.Contains("player=1")
                && ratPunchoutParts.Contains("rat=1")
                && ratPunchoutParts.Contains("arena=1") && ratPunchoutParts.Contains("ui=1")
                && ratPunchoutParts.Contains("timer=1"),
                "MetalGearRatDeathController.OnDeathCR instantiated the PunchoutMinigame scene objects",
                "frame=" + ratPunchoutFrame + " parts=" + ratPunchoutParts
                + " samples=" + ratPunchoutSamples + " state=" + ratPunchoutState);
            RatCheck("screenVisible", "mech-transition", ratPunchoutCamera && ratPunchoutZoom > 1.0f,
                "Punchout took the camera (InitPunchout sets 1.6x + LockToRoom)",
                "locked=" + ratPunchoutCamera + " zoomMax=" + ratPunchoutZoom);
            RatCheck("peersSync", "mech-transition", ratPunchoutInput,
                "Punchout took player input (SetInputOverride(\"punchout\"))",
                "input=" + ratPunchoutInput + " inited=" + ratPunchoutInited
                + " initFrame=" + ratPunchoutInitFrame);
            // #96 N5 退场：走原生超时/落败收尾（`DoLoseFade`，`:332` → `TeardownPunchout` `:537`），
            // 看镜头与输入有没有还回去。只在确实接管过之后才请求。
            if (ratPunchoutCamera && ratPunchoutInput && !ratPunchoutLoseRequested)
            {
                ratPunchoutLoseRequested = true;
                ratPunchoutLoseFrame = Time.frameCount;
                try { ratPunchout.DoLoseFade(false); }
                catch (Exception error)
                {
                    RatUnobserved("screenVisible", "mech-transition", "punchout-teardown",
                        "DoLoseFade threw: " + error.Message);
                }
            }
            yield return RatObserveWindow(10f);
            if (!ratPunchoutLoseRequested)
                RatUnobserved("screenVisible", "mech-transition", "punchout-teardown",
                    "Punchout never took camera+input, so TeardownPunchout's restore half has nothing to undo");
            else
                RatCheck("screenVisible", "mech-transition", ratPunchoutCameraReleased,
                    "Punchout teardown restored the camera (LockToRoom=false)",
                    "loseFrame=" + ratPunchoutLoseFrame + " cameraReleased=" + ratPunchoutCameraReleased
                    + " zoomAfter=" + ratPunchoutZoomAfter + " zoomDuring=" + ratPunchoutZoom
                    + " inputReleased=" + ratPunchoutInputReleased);
        }
        else
        {
            RatUnobserved("screenVisible", "mech-transition", "mech-punchout",
                "no PunchoutController appeared after the mech death; the mech room controller may be"
                + " missing or OnDeathCR took a path that never reached :113");
        }
        RatAddUncovered("UNCOVERED(fixture:staged-same-room): arena 单房间，鼠王与机甲同房 staged；TargetPitfallRoom 指向同房，"
            + "只触发原生 OnTargetPitfallRoom 回调后的导演链（镜头/输入覆盖/spinfall/机甲 intro），不冒充跨房衔接。");
        RatAddUncovered("UNCOVERED(fixture:pitfall-physics): 玩家没有真的坠入 PIT 格（arena 无坑洞几何），"
            + "PlayerController 的 pit respawn/warp 半段不在本夹具。");
        RatAddUncovered("UNCOVERED(product-gap:rat-mech-room-transition): 客机没有跨房执行器/机甲房接管通道；本 case 只记录 A 端原生链与 B 端可观测副本，"
            + "不把客机 0x70 入场帧或合成入场当作房间接管。");
    }

    // ---------------------------------------------------------------- stage / evaluate
    private void RatRecordStage(string caseName)
    {
        Dictionary<string, object> dialogue = ChancebulonObject(
            "triggered", ratIntroTriggered, "beginFrame", ratIntroBeginFrame, "endFrame", ratIntroEndFrame,
            "completed", ratIntroCompleted, "phasesSeen", ratPhasesSeen.Count, "unknownPhases", ratUnknownPhases,
            "textboxSeen", ratTextBoxSeen, "textboxParentIsRat", ratTextBoxParentIsRat,
            "textboxText", ratTextBoxText, "textMatchedCandidate", ratTextMatchedCandidate,
            "textboxFrames", ratTextBoxFrames, "advancePresses", ratAdvancePresses,
            "mouthClips", ratMouthClips.ToArray(), "mouthObservable", ratMouthObservable,
            "candidateKeys", RatIntroCandidateKeys.Length,
            "textSourceLanguage", ratTextSourceLanguage, "textSourceKey", ratTextSourceKey,
            "textSourceResolved", ratTextSourceResolved, "textSourceResolvedEmpty", ratTextSourceResolvedEmpty,
            "textSourceAllCandidatesEmpty", ratTextSourceAllCandidatesEmpty,
            "textSourceRows", ratTextSourceRows.ToArray(),
            "textboxPositiveControl", ratTextboxPositiveControl,
            "textboxPositiveControlText", ratTextboxPositiveControlText,
            "textboxRows", ratTextboxRows.ToArray(), "rowsDropped", ratTextboxRowsDropped);
        Dictionary<string, object> burrow = ChancebulonObject(
            "preconditions", ratDeathPreconditions, "dispatched", ratDeathDispatched,
            "deathFrame", ratDeathFrame, "actorGoneFrame", ratActorGoneFrame,
            "clipSequence", ratBurrowSequence, "clipRows", ratClipRows.ToArray(),
            "clipRowsDropped", ratClipRowsDropped,
            "pitfallBefore", ratPitfallBefore, "pitfallAfter", ratPitfallAfter, "pitfallCells", ratPitfallCells,
            "killCamSeen", ratKillCamSeen, "killCamCountdown", ratKillCamCountdown,
            "killCamCountdownSeen", ratKillCamCountdownSeen, "killCamStaged", ratKillCamStaged,
            "killCamProblem", ratKillCamProblem);
        Dictionary<string, object> transition = ChancebulonObject(
            "mechEntry", ratMechEntryName, "mechGuid", ratMechGuid, "mechScanned", ratMechScanned,
            "mechMatches", ratMechMatches, "mechReject", ratMechReject, "mechSpawned", ratMechSpawned,
            "wiring", ratMechWiring, "wiringSameRoom", ratMechWiringTargetSameRoom,
            "forcePitfallForFliers", ratMechWiringForcePitfall, "wiringFrame", ratMechWiringFrame,
            "callbackInvoked", ratMechCallbackInvoked, "callbackFrame", ratMechCallbackFrame,
            "cameraLocked", ratMechCameraLocked, "zoomMax", ratMechZoomMax, "zoomAtCallback", ratMechZoomAtCallback,
            "inputOverrideSeen", ratMechInputOverrideSeen, "spinfallSeen", ratMechSpinfallSeen,
            "mechIntroTriggered", ratMechIntroTriggered, "mechIntroPhaseSeen", ratMechIntroPhaseSeen,
            "mechInitSeen", ratMechInitSeen, "mechMusicSeen", ratMechMusicSeen, "problem", ratMechProblem,
            // #95 N2：机甲臂/炮口的独立装配读数（TailGun > Radome，各自 clip#spriteId#autoAim）。
            "partFirst", ratMechPartFirst, "partLast", ratMechPartLast, "partSamples", ratMechPartSamples,
            "partDiffer", ratMechPartDiffer, "partChanged", ratMechPartChanged,
            // #95 N1：Init() 直调的变暗与两具入场替身。
            "darkSeen", ratMechDarkSeen, "ambientLit", ratMechAmbientLit, "ambientDark", ratMechAmbientDark,
            "pointLightMin", ratMechLightMultiplierMin, "introDummy", ratMechIntroDummySeen,
            "introDummyLights", ratMechIntroLightsSeen, "introDummyRow", ratMechDummyRow,
            "introDummySamples", ratMechDummySamples,
            // #95 N1 退场半格：跳过 → EndIntro → EndTerrifyingDarkRoom。
            "skipRequested", ratMechSkipRequested, "skipFrame", ratMechSkipFrame,
            "darkEnded", ratMechDarkEnded, "darkEndFrame", ratMechDarkEndFrame,
            "ambientAfterEnd", ratMechAmbientAfterEnd,
            "ambientPeak", ratMechAmbientPeak, "ambientSettled", ratMechAmbientSettled,
            // #96 N5：Punchout 退场把镜头/输入还回去。
            "punchoutLoseFrame", ratPunchoutLoseFrame, "punchoutCameraReleased", ratPunchoutCameraReleased,
            "punchoutInputReleased", ratPunchoutInputReleased, "punchoutZoomAfter", ratPunchoutZoomAfter,
            "punchoutZoomDuring", ratPunchoutZoom, "punchoutParts", ratPunchoutParts,
            "punchoutState", ratPunchoutState, "punchoutSamples", ratPunchoutSamples,
            "rows", ratTransitionRows.ToArray(), "rowsDropped", ratTransitionRowsDropped);
        Dictionary<string, object> client = ChancebulonObject(
            "textboxMax", ratClientTextboxMax, "textboxSamples", ratClientTextBoxSamples,
            "ratReplicaId", ratClientRat == null ? -1 : ratClientRat.id,
            "ratFirstClip", ratClientRat == null ? "-" : ratClientRat.firstClip,
            "ratLastClip", ratClientRat == null ? "-" : ratClientRat.lastClip,
            "ratGoneFrame", ratClientRat == null ? -1 : ratClientRat.goneFrame,
            "ratTombstoned", ratClientRat != null && ratClientRat.tombstoned,
            "mechReplicaId", ratClientMech == null ? -1 : ratClientMech.id,
            "mechFirstClip", ratClientMech == null ? "-" : ratClientMech.firstClip,
            "clientBossIntro", ratClientBossIntroSeen, "bossFrameMax", ratClientBossFrameMax,
            "cameraZoomMax", ratClientZoomMax, "cameraZoomMin", ratClientZoomMin,
            "textboxPositiveControlSeen", ratClientTextboxPositiveControlSeen,
            "textboxPositiveControlMax", ratClientTextboxPositiveControlMax,
            "replicaInstrumentMoved", ratClientReplicaInstrumentMoved,
            // #95 N2：客机上同一对部件的独立装配读数（`RatDiscoverMech` 现在两端都跑，
            // 否则 `ratMechGuid` 在 B 端恒 "-"，`mechReplicaId=-1` 只是量具空着）。
            "mechPartFirst", ratClientMechPartFirst, "mechPartLast", ratClientMechPartLast,
            "mechPartSamples", ratClientMechPartSamples,
            "mechPartDiffer", ratClientMechPartDiffer, "mechPartChanged", ratClientMechPartChanged,
            // #95 N2：0xAD 镜像件的那一对（`part.sprite`）。与上面原件读数分开——
            // 原件由 prefab 关掉且产品不驱动，恒为初始帧。
            "mechMirrorFirst", ratClientMechMirrorFirst, "mechMirrorLast", ratClientMechMirrorLast,
            "mechMirrorChanged", ratClientMechMirrorChanged, "mechMirrorSeen", ratClientMechMirrorSeen,
            "mechMirrorSteps", ratClientMechMirrorSteps.ToArray(),
            // #95 N4 客机侧死亡重放（读 aiAnimator，不是被产品关掉的 spriteAnimator）。
            "mechDeathClip", ratClientMechDeathClip, "mechDeathFrame", ratClientMechDeathFrame,
            "mechDeathClips", ratClientMechDeathClips.ToArray(),
            "mechGoneFrame", ratClientMech == null ? -1 : ratClientMech.goneFrame,
            // #95 N1 客机侧：0xB8 灯光流有没有把这次变暗带过来（只读本端，同房夹具下不判红）。
            "clientDarkSeen", ratClientDarkSeen, "clientPointLightMin", ratClientLightMultiplierMin,
            "clientDarkEndFrame", ratClientDarkEndFrame, "clientAmbientMin", ratClientAmbientMin,
            "clientAmbientAfterEnd", ratClientAmbientAfterEnd,
            // #94：重放期间的剪辑序列（见 `RatObserveClient` 的退休采样）。
            "retiringClips", ratClientRetiringClips.ToArray(),
            "retiringFrame", ratClientRetiringFrame, "retiringGoneFrame", ratClientRetiringGoneFrame,
            "rows", ratReplicaRows.ToArray());
        Dictionary<string, object> stageRow = ChancebulonObject("case", caseName, "selected", true,
            "role", role, "dialogue", dialogue, "burrow", burrow, "transition", transition, "client", client);
        ratStages.Add(stageRow);
    }

    private void RatEvaluate()
    {
        ratPerfP50 = ProjectileCasePercentile(ratFrameDeltas, .5f) * 1000f;
        ratPerfP95 = ProjectileCasePercentile(ratFrameDeltas, .95f) * 1000f;
        ratPerfP99 = ProjectileCasePercentile(ratFrameDeltas, .99f) * 1000f;
        ratPerfMax = 0f; ratPerfOver50 = 0; ratPerfOver100 = 0;
        for (int i = 0; i < ratFrameDeltas.Count; i++)
        {
            float ms = ratFrameDeltas[i] * 1000f;
            if (ms > ratPerfMax) ratPerfMax = ms;
            if (ms > 50f) ratPerfOver50++;
            if (ms > 100f) ratPerfOver100++;
        }
        ratPerfFrames = ratFrameDeltas.Count;
        if (ratPerfFrames == 0)
        {
            // FI-015: no sample at all is an empty witness; the analyzer classifies it INCOMPLETE, not FAIL_NATIVE.
            RatUnobserved("performance", "all", "frame-samples",
                "no frame samples were collected during the window; UNOBSERVED, not a product verdict");
        }
        else
        {
            RatCheck("performance", "all", ratPerfFrames >= 100 && !Single.IsNaN(ratPerfP95) && ratPerfMax < 5000f,
                "frame samples were collected (thresholds are published, never applied)",
                "frames=" + ratPerfFrames + " p50=" + ratPerfP50 + " p95=" + ratPerfP95 + " p99=" + ratPerfP99
                + " max=" + ratPerfMax + " over50=" + ratPerfOver50 + " over100=" + ratPerfOver100);
        }
        RatAddUncovered("UNCOVERED(cell:rat-client-intro-root-sprite): 鼠王客机入场根精灵本身未被观测——"
            + "Gull-only 前置条件已由 #317 E7 移除（提交 72434090；SelectBossIntroDrawState 只读 bit0+bit3，"
            + "src/EtgMultiplayerBosses.cs:233-241），本条不再是 product-gap，"
            + "但窗口内仍未对鼠王逐帧确认根精灵画出来。");
        // #94 对白缺口 2026-11-05 已修（0xD6 `BossDialogueWire`：主机在 `TextBoxManager.ShowTextBox`
        // 的 prefix 截获已解析文本，客机用原生 `ShowTextBox` 在鼠王副本上重放）。
        // 与下面 burrow 那条同口径：只在**实测仍然没收到**时登记，不无条件补一条，
        // 否则会把已闭合的缺口一直挂在票上。
        // #94 钻地重放的缺口判据只在 `RatCaseBurrow` 里以实测结果登记（那里能读到 retiring 剪辑）；
        // 这里不再无条件补一条，否则会把已经成立的重放又记成缺口。
        RatAddUncovered("UNCOVERED(cell:rat-dialogue-mouth-animation): 原生对白协程无嘴型/动画调用"
            + "（decompiled/ResourcefulRatIntroDoer.cs:96-106；decompiled/SpecificIntroDoer.cs:29-31）。");
        RatAddUncovered("UNCOVERED(fixture:grate-animation-not-authored): arena 无原生格栅资源，grateAnimator 借用鼠王 animator，"
            + "rat_grate clip 不存在。");
        RatAddUncovered("UNCOVERED(fixture:staged-same-room): arena 单房间，鼠王与机甲同房 staged；只触发原生回调后的导演链，不冒充跨房。");
        RatAddUncovered("UNCOVERED(fixture:pitfall-physics): 玩家未真的坠入 PIT 格，pit respawn/warp 半段不在本夹具。");
        ratConclusions.Clear();
        for (int c = 0; c < ratCases.Count; c++)
        {
            string caseName = ratCases[c];
            int total = 0, failed = 0;
            for (int i = 0; i < ratChecks.Count; i++)
            {
                if (!String.Equals(Convert.ToString(ratChecks[i]["case"], CultureInfo.InvariantCulture), caseName, StringComparison.Ordinal)
                    && !String.Equals(Convert.ToString(ratChecks[i]["case"], CultureInfo.InvariantCulture), "all", StringComparison.Ordinal)) continue;
                total++;
                if (!Convert.ToBoolean(ratChecks[i]["passed"], CultureInfo.InvariantCulture)) failed++;
            }
            string status = total == 0 ? "INVALID(incomplete)"
                : failed == 0 ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE";
            ratConclusions.Add(ChancebulonObject("case", caseName, "checks", total, "failed", failed, "status", status));
        }
        ratEvaluated = true;
    }

    private bool RatPassed()
    {
        bool any = false;
        for (int i = 0; i < ratChecks.Count; i++)
        {
            any = true;
            if (!Convert.ToBoolean(ratChecks[i]["passed"], CultureInfo.InvariantCulture)) return false;
        }
        return any && !ratHarnessFailed;
    }

    // ---------------------------------------------------------------- receipts
    // #298 警告的硬规避：本文件的收据只用 FullSerializer 的托管 writer/reader，不用 Unity JsonUtility；
    // 每次写收据都做「写入 N 条 -> 立刻读回 -> readCount==N && N>0」自检并落进收据。
    private static int RatCountJsonList(string json, string key)
    {
        try
        {
            fsData root = fsJsonParser.Parse(json);
            if (root == null || !root.IsDictionary) return -1;
            Dictionary<string, fsData> fields = root.AsDictionary;
            fsData node;
            if (!fields.TryGetValue(key, out node) || node == null || !node.IsList) return -1;
            return node.AsList.Count;
        }
        catch (Exception) { return -1; }
    }

    private void WriteBossPresentationRatEvidence()
    {
        if (ratWriting) return;
        ratWriting = true;
        try
        {
            if (!ratEvaluated) RatEvaluate();
            string status = ratHarnessFailed ? "FAIL_HARNESS"
                : RatPassed() ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE";
            ratStatus = status;
            string runId = Path.GetFileName(output.TrimEnd(Path.DirectorySeparatorChar));
            string[] argv = Environment.GetCommandLineArgs();
            Dictionary<string, object> binding = ChancebulonObject(
                "discovery", "runtime EnemyDatabase scan: AIActorDummy realPrefab carries ResourcefulRatController +"
                    + " ResourcefulRatIntroDoer + GenericIntroDoer + ResourcefulRatDeathController",
                "entry", ratEntryName, "prefab", ratPrefabName, "guid", ratGuid,
                "scanned", ratScanned, "matches", ratMatches, "rejectNotDummy", ratRejectNotDummy,
                "rejectNoPrefab", ratRejectNoPrefab, "rejectComponents", ratRejectComponents,
                "rejectDuplicate", ratRejectDuplicate, "scan", ratScan.ToArray(),
                "introDoer", ratIntro == null ? "-" : ratIntro.GetType().Name,
                "deathController", ratDeath == null ? "-" : ratDeath.GetType().Name,
                "mechEntry", ratMechEntryName, "mechGuid", ratMechGuid, "mechMatches", ratMechMatches,
                "mechScanned", ratMechScanned, "mechReject", ratMechReject);
            Dictionary<string, object> spawn = ChancebulonObject("route",
                "DungeonPlaceableUtility.InstantiateDungeonPlaceable (the rat dummy's realPrefab) + AIActor.Spawn"
                    + " (metal gear rat), the same engine entries the probe's other presentation entries use",
                "placed", ratSpawned, "configured", ratConfigured, "rigidbodyInit", ratRigidbodyInit,
                "roomControllerAttached", ratRoomControllerAttached,
                "mechSpawned", ratMechSpawned, "mechProblem", ratMechProblem);
            Dictionary<string, object> arena = ChancebulonObject("requested", ratArenaRequested,
                "identityOk", ratArenaIdentityOk, "entrance", ratArenaEntrance, "identity", ratArenaIdentity,
                "layoutHash", ratArenaLayoutHash, "roomIndex", ratArenaRoomIndex,
                "prototypeIndex", ratArenaPrototypeIndex, "problem", ratArenaProblem);
            Dictionary<string, object> dialogue = ChancebulonObject(
                "triggered", ratIntroTriggered, "completed", ratIntroCompleted,
                "textboxSeen", ratTextBoxSeen, "textboxParentIsRat", ratTextBoxParentIsRat,
                "textboxText", ratTextBoxText, "textMatchedCandidate", ratTextMatchedCandidate,
                "advancePresses", ratAdvancePresses, "mouthClips", ratMouthClips.ToArray(),
                "mouthObservable", ratMouthObservable,
                "textSourceLanguage", ratTextSourceLanguage, "textSourceKey", ratTextSourceKey,
                "textSourceResolved", ratTextSourceResolved,
                "textSourceResolvedEmpty", ratTextSourceResolvedEmpty,
                "textSourceAllCandidatesEmpty", ratTextSourceAllCandidatesEmpty,
                "textSourceRows", ratTextSourceRows.ToArray(),
                "textboxPositiveControl", ratTextboxPositiveControl,
                "textboxPositiveControlText", ratTextboxPositiveControlText,
                "rows", ratTextboxRows.ToArray(), "rowsDropped", ratTextboxRowsDropped);
            Dictionary<string, object> burrow = ChancebulonObject(
                "preconditions", ratDeathPreconditions, "deathFrame", ratDeathFrame,
                "actorGoneFrame", ratActorGoneFrame, "clipSequence", ratBurrowSequence,
                "pitfallBefore", ratPitfallBefore, "pitfallAfter", ratPitfallAfter,
                "pitfallCells", ratPitfallCells, "killCamCountdown", ratKillCamCountdown,
                "killCamSeen", ratKillCamSeen, "killCamCountdownSeen", ratKillCamCountdownSeen,
                "killCamStaged", ratKillCamStaged, "killCamProblem", ratKillCamProblem,
                "clipRows", ratClipRows.ToArray(), "rowsDropped", ratClipRowsDropped);
            Dictionary<string, object> transition = ChancebulonObject(
                "wiring", ratMechWiring, "wiringSameRoom", ratMechWiringTargetSameRoom,
                "forcePitfallForFliers", ratMechWiringForcePitfall, "callbackInvoked", ratMechCallbackInvoked,
                "cameraLocked", ratMechCameraLocked, "zoomMax", ratMechZoomMax,
                "zoomAtCallback", ratMechZoomAtCallback, "inputOverrideSeen", ratMechInputOverrideSeen,
                "spinfallSeen", ratMechSpinfallSeen, "mechIntroTriggered", ratMechIntroTriggered,
                "mechIntroPhaseSeen", ratMechIntroPhaseSeen, "mechInitSeen", ratMechInitSeen,
                "mechMusicSeen", ratMechMusicSeen, "clientZoomMax", ratClientZoomMax,
                "clientBossIntro", ratClientBossIntroSeen,
                // #95「战斗」：主机两具部件的 spriteId 去重序列，供 analyzer 跨端配对。
                "hostMechPartIds", ratMechPartIds.ToArray());
            Dictionary<string, object> replica = ChancebulonObject("rows", ratReplicaRows.ToArray(),
                "ratId", ratClientRat == null ? -1 : ratClientRat.id,
                "ratGoneFrame", ratClientRat == null ? -1 : ratClientRat.goneFrame,
                "ratLastClip", ratClientRat == null ? "-" : ratClientRat.lastClip,
                "mechId", ratClientMech == null ? -1 : ratClientMech.id,
                "textboxMax", ratClientTextboxMax, "textboxSamples", ratClientTextBoxSamples,
                "textboxPositiveControlSeen", ratClientTextboxPositiveControlSeen,
                "textboxPositiveControlMax", ratClientTextboxPositiveControlMax,
                "replicaInstrumentMoved", ratClientReplicaInstrumentMoved,
                "retiringClips", ratClientRetiringClips.ToArray(),
                "retiringFrame", ratClientRetiringFrame, "retiringGoneFrame", ratClientRetiringGoneFrame,
                // #95「战斗」：客机镜像件的 spriteId 去重序列，供 analyzer 跨端配对。
                "clientMechPartIds", ratClientMechIds.ToArray());
            Dictionary<string, object> performance = ChancebulonObject("axis", Arg("-etgm-projectile-observation"),
                "frames", ratPerfFrames, "p50", ratPerfP50, "p95", ratPerfP95, "p99", ratPerfP99,
                "max", ratPerfMax, "over50", ratPerfOver50, "over100", ratPerfOver100,
                "framesDropped", ratFrameDeltasDropped);
            Dictionary<string, object> fixtureHealth = ChancebulonObject("rule",
                "#314 唯一口径：上限 100、掉血不补，只走 RequestFixtureHealth/InstanceApplyFixtureHealth",
                "armed", fixtureHealthArmed, "restored", fixtureHealthRestored,
                "value", InstanceFixtureHealth, "noRefill", InstanceFixtureHealthNoRefill);
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", RatIssue, "testId", RatTestId, "instanceId", projectileInstanceId,
                "case", "rat-phase-one", "casesRequested", ratCasesArgument,
                "cases", ratCases.ToArray(), "completedCases", new List<string>(ratCompletedCases).ToArray(),
                "boss", ratBossArgument, "role", role, "runId", runId, "argv", String.Join(" ", argv),
                "productSha256", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA") ?? "runner-report",
                "productPath", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_PATH") ?? "runner-report",
                "cameraView", Arg("-etgm-camera-view"), "observationMode", Arg("-etgm-projectile-observation"),
                "measurement", role == "A" ? "authority" : "client",
                "validated", ratChecks.Count, "passed", RatPassed(), "status", status,
                "harnessFailed", ratHarnessFailed, "productFailed", ratProductFailed,
                "problem", ratProblem == null ? "-" : ratProblem,
                "startedFrame", ratStartedFrame,
                "durationSeconds", Time.realtimeSinceStartup - ratStartedSeconds,
                "binding", binding, "spawn", spawn, "arena", arena, "dialogue", dialogue, "burrow", burrow,
                "transition", transition, "stages", ratStages.ToArray(), "replica", replica,
                "performance", performance, "fixtureHealth", fixtureHealth,
                "checks", ratChecks.ToArray(), "conclusions", ratConclusions.ToArray(),
                "unobserved", ratUnobserved.ToArray(), "uncovered", ratUncovered.ToArray(),
                "drops", ChancebulonObject("textboxRows", ratTextboxRowsDropped,
                    "clipRows", ratClipRowsDropped, "replicaRows", ratReplicaRowsDropped,
                    "transitionRows", ratTransitionRowsDropped, "checkRows", ratCheckRowsDropped,
                    "frameDeltas", ratFrameDeltasDropped),
                "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "A: the original rat dummy prefab placed in the frozen arena, the original"
                    + " GenericIntroDoer entrance/dialogue, the real HealthHaver.ApplyDamage death and the original"
                    + " room controller + OnTargetPitfallRoom callback; B: read-only product replica tables and"
                    + " the product's own receipt-side observations. No src change, no prefab/asset mutation,"
                    + " no collision/damage/VFX removal, no synthetic bullet, no fabricated presentation.");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("Resourceful Rat presentation evidence serialization failed: "
                + result.FormattedMessages);
            string json = fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data));
            int checksWritten = ratChecks.Count;
            int casesWritten = ratCases.Count;
            int checksRead = RatCountJsonList(json, "checks");
            int casesRead = RatCountJsonList(json, "cases");
            bool roundTripOk = checksRead == checksWritten && casesRead == casesWritten
                && checksWritten > 0 && casesWritten > 0;
            evidence["writeReadBack"] = ChancebulonObject("jsonUtilUsed", false,
                "writer", "FullSerializer fsSerializer + fsJsonPrinter (managed; tests/RealPlayBossPresentationRatChecks.cs)",
                "checksWritten", checksWritten, "checksRead", checksRead,
                "casesWritten", casesWritten, "casesRead", casesRead,
                "okBasis", "ok=(checksRead==checksWritten)&&(casesRead==casesWritten)&&checksWritten>0&&casesWritten>0",
                "ok", roundTripOk);
            if (!roundTripOk)
            {
                ratHarnessFailed = true;
                evidence["status"] = "FAIL_HARNESS";
                evidence["harnessFailed"] = true;
                status = "FAIL_HARNESS";
            }
            fsData final;
            fsResult finalResult = new fsSerializer().TrySerialize(evidence, out final);
            if (finalResult.Failed) throw new InvalidDataException("Resourceful Rat presentation evidence reserialization failed: "
                + finalResult.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
                fsJsonPrinter.PrettyJson(ChancebulonPlainJson(final)));
            Log("RAT write-readback checks=" + checksRead + "/" + checksWritten
                + " cases=" + casesRead + "/" + casesWritten + " ok=" + roundTripOk);
            RatWriteCaseReceipts(status);
            Log("RAT-PRESENTATION evidence role=" + role + " status=" + status
                + " passed=" + RatPassed() + " checks=" + ratChecks.Count
                + " stages=" + ratStages.Count + " unobserved=" + ratUnobserved.Count
                + " uncovered=" + ratUncovered.Count);
        }
        catch (Exception error)
        {
            Log("RAT-PRESENTATION evidence write failed: " + error);
        }
        finally
        {
            ratWriting = false;
        }
    }

    private void RatWriteCaseReceipts(string overallStatus)
    {
        string dir = Path.Combine(Path.Combine(output, "receipts"), "cycle-1");
        Directory.CreateDirectory(dir);
        for (int c = 0; c < RatCaseOrder.Length; c++)
        {
            string caseName = RatCaseOrder[c];
            bool selected = RatCaseSelected(caseName);
            List<Dictionary<string, object>> caseChecks = new List<Dictionary<string, object>>();
            int failed = 0, total = 0;
            for (int i = 0; i < ratChecks.Count; i++)
            {
                string checkCase = Convert.ToString(ratChecks[i]["case"], CultureInfo.InvariantCulture);
                if (!String.Equals(checkCase, caseName, StringComparison.Ordinal)
                    && !String.Equals(checkCase, "all", StringComparison.Ordinal)) continue;
                caseChecks.Add(ratChecks[i]);
                total++;
                if (!Convert.ToBoolean(ratChecks[i]["passed"], CultureInfo.InvariantCulture)) failed++;
            }
            string status = !selected ? "SKIPPED(not-selected)"
                : total == 0 ? "INVALID(incomplete)"
                    : failed == 0 ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE";
            Dictionary<string, object> stageRow = null;
            for (int i = 0; i < ratStages.Count; i++)
                if (String.Equals(Convert.ToString(ratStages[i]["case"], CultureInfo.InvariantCulture), caseName, StringComparison.Ordinal))
                    stageRow = ratStages[i];
            Dictionary<string, object> receipt = ChancebulonObject("schema", 1, "issue", RatIssue,
                "testId", RatTestId, "instanceId", projectileInstanceId, "case", caseName, "cycle", 1,
                "selected", selected, "status", status, "role", role, "stage", stageRow,
                "checks", caseChecks.ToArray(), "caseFailed", failed, "caseChecks", total,
                "unobserved", ratUnobserved.ToArray(), "uncovered", ratUncovered.ToArray(),
                "overallStatus", overallStatus, "productAcceptance", false, "issueClosureEligible", false);
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(receipt, out data);
            if (result.Failed) throw new InvalidDataException("Resourceful Rat case receipt " + caseName
                + " serialization failed: " + result.FormattedMessages);
            string caseJson = fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data));
            int checksWritten = caseChecks.Count;
            int checksRead = RatCountJsonList(caseJson, "checks");
            bool roundTripOk = checksRead == checksWritten && (checksWritten > 0 || !selected);
            receipt["writeReadBack"] = ChancebulonObject("jsonUtilUsed", false,
                "checksWritten", checksWritten, "checksRead", checksRead,
                "okBasis", "ok=(checksRead==checksWritten)&&((checksWritten>0)||(!selected))",
                "ok", roundTripOk);
            if (selected && !roundTripOk)
            {
                receipt["status"] = "INVALID(fixture:empty-list)";
                ratHarnessFailed = true;
            }
            fsData final;
            fsResult finalResult = new fsSerializer().TrySerialize(receipt, out final);
            if (finalResult.Failed) throw new InvalidDataException("Resourceful Rat case receipt " + caseName
                + " reserialization failed: " + finalResult.FormattedMessages);
            File.WriteAllText(Path.Combine(dir, caseName + ".json"),
                fsJsonPrinter.PrettyJson(ChancebulonPlainJson(final)));
        }
    }
}
