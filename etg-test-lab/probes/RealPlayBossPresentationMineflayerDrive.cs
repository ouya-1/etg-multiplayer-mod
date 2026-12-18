// #87 驱动第二部分：阶段编排、原版脚本驱动与地雷/铃铛采样。
// 与 tests/RealPlayBossPresentationMineflayer.cs 同属 RealPlayProbe 的 partial class；共享三文件只做
// 三处调度注册（W-SHARED 窗口后 append），本文件不碰任何共享源。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Brave.BulletScript;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool mineflayerMotion;

    private void InstallBossPresentationMineflayerDiagnostics(HarmonyLib.Harmony observation)
    {
        if (!MineflayerMode) return;
        mineflayerMotion = string.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // 本驱动不从 Harmony 钩子取数：铃铛/地雷/拖尾都读产品自己的表（enemyStates/bossChildren/
        // mineFlayerTrailCaptures/mineFlayerTrailStreams）与原版行为/脚本自己的字段。
        //
        // 唯一例外：#87「粒子/材质」。具名 VFX 池的存活对象数**在那里读不到**——
        // 窗口 `native87shoot8` 里行为跑了 218/348 帧 `RunContinuous`，三个池却全程
        // `plays=0/maxLive=0`。要分清「帧事件没到」与「池 spawn 了但计数方式不对」，
        // 只能观测 `AIAnimator.PlayVfx` 这个**调用点**本身。它是只读 postfix，不改任何状态。
        try
        {
            System.Reflection.MethodInfo play = typeof(AIAnimator).GetMethod("PlayVfx",
                new Type[] { typeof(string), typeof(Vector2?), typeof(Vector2?), typeof(Vector2?) });
            if (play == null)
            {
                mineflayerVfxPatchProblem = "AIAnimator.PlayVfx(string,Vector2?,Vector2?,Vector2?) not found";
            }
            else
            {
                observation.Patch(play, postfix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "MineflayerPlayVfxPostfix"));
                mineflayerVfxPatchInstalled = true;
            }
        }
        catch (Exception error) { mineflayerVfxPatchProblem = "PlayVfx patch threw: " + error; }
        // #87 N1/音效/音乐：入场量的是原版自己的 `m_isRunning`/`m_currentPhase`（读字段，不需要补丁），
        // 音效与音乐才需要调用点。参数名必须与原生签名逐字一致——Harmony 按**参数名**解析
        // postfix 实参，写成 eventName/emitter 会在装补丁时抛（#84 记过同一条教训）。
        try
        {
            System.Reflection.MethodInfo post = typeof(AkSoundEngine).GetMethod("PostEvent",
                new Type[] { typeof(string), typeof(GameObject) });
            if (post == null)
                mineflayerAudioPatchProblem = "AkSoundEngine.PostEvent(string,GameObject) not found";
            else
            {
                observation.Patch(post, prefix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "MineflayerPostEventPrefix"));
                mineflayerAudioPatchInstalled = true;
            }
            System.Reflection.MethodInfo bossMusic = typeof(DungeonFloorMusicController).GetMethod(
                "SwitchToBossMusic", new Type[] { typeof(string), typeof(GameObject) });
            System.Reflection.MethodInfo endMusic = typeof(DungeonFloorMusicController).GetMethod(
                "EndBossMusic", new Type[0]);
            System.Reflection.MethodInfo endMusicNoVictory = typeof(DungeonFloorMusicController).GetMethod(
                "EndBossMusicNoVictory", new Type[0]);
            if (bossMusic == null || endMusic == null)
                mineflayerMusicPatchProblem = "DungeonFloorMusicController.SwitchToBossMusic/EndBossMusic not found";
            else
            {
                observation.Patch(bossMusic, prefix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "MineflayerBossMusicPrefix"));
                observation.Patch(endMusic, prefix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "MineflayerBossMusicEndPrefix"));
                if (endMusicNoVictory != null)
                    observation.Patch(endMusicNoVictory, prefix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "MineflayerBossMusicEndPrefix"));
                mineflayerMusicPatchInstalled = true;
            }
        }
        catch (Exception error) { mineflayerAudioPatchProblem = "audio/music patch threw: " + error; }
        Log("MINEFLAYER-DIAGNOSTICS installed role=" + role + " motion=" + mineflayerMotion
            + " vfxPatch=" + mineflayerVfxPatchInstalled + " problem=" + (mineflayerVfxPatchProblem ?? "-")
            + " audioPatch=" + mineflayerAudioPatchInstalled + "(" + (mineflayerAudioPatchProblem ?? "-") + ")"
            + " musicPatch=" + mineflayerMusicPatchInstalled + "(" + (mineflayerMusicPatchProblem ?? "-") + ")");
    }

    // 只读：记录原版的每一次具名 VFX 调用。按名字计数，另存前若干条的帧号，
    // 便于和 `MineflayerRunShootRound` 的帧区间对齐。
    public static void MineflayerPlayVfxPostfix(AIAnimator __instance, string name)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.MineflayerMode || !probe.mineflayerRunning) return;
        if (__instance == null || string.IsNullOrEmpty(name)) return;
        probe.mineflayerVfxCalls++;
        if (probe.mineflayerVfxCallNames.Count < 16 && !probe.mineflayerVfxCallNames.Contains(name))
            probe.mineflayerVfxCallNames.Add(name);
        int seen;
        probe.mineflayerVfxCallCounts.TryGetValue(name, out seen);
        probe.mineflayerVfxCallCounts[name] = seen + 1;
        if (probe.mineflayerVfxCallFrames.Count < 64)
            probe.mineflayerVfxCallFrames.Add(ChancebulonObject("name", name, "frame", Time.frameCount));
    }

    // ---------------------------------------------------------------- 原版脚本（真实 AIBulletBank）
    private void MineflayerStartScript(Type scriptType, string label)
    {
        MineflayerStopScript();
        if (mineflayerActor == null || mineflayerActor.bulletBank == null)
        {
            MineflayerHarness("脚本 " + label + " 启动前本体/bank 已不存在");
            return;
        }
        try
        {
            GameObject obj = new GameObject("etgm-mineflayer-script-" + label);
            obj.transform.position = mineflayerActor.transform.position;
            BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
            source.BulletManager = mineflayerActor.bulletBank;
            source.BulletScript = new BulletScriptSelector { scriptTypeName = scriptType.AssemblyQualifiedName };
            mineflayerSubscribedBank = mineflayerActor.bulletBank;
            mineflayerSubscribedBank.OnBulletSpawned += MineflayerOnBulletSpawned;
            UnityEngine.Random.InitState(87000 + (label == "trail" ? 1 : 0));
            source.Initialize();
            mineflayerScriptSource = source;
            if (label == "mines") mineflayerMineScriptFired = true; else mineflayerTrailScriptFired = true;
            Log("MINEFLAYER-SCRIPT started " + label + " type=" + scriptType.Name
                + " root=" + (source.RootBullet == null ? "null" : source.RootBullet.GetType().Name));
        }
        catch (Exception error)
        {
            MineflayerHarness("脚本 " + label + " 启动异常：" + error);
            MineflayerStopScript();
        }
    }

    private void MineflayerStopScript()
    {
        if (mineflayerSubscribedBank != null)
        {
            try { mineflayerSubscribedBank.OnBulletSpawned -= MineflayerOnBulletSpawned; } catch (Exception) { }
            mineflayerSubscribedBank = null;
        }
        if (mineflayerScriptSource != null)
        {
            try { UnityEngine.Object.Destroy(mineflayerScriptSource.gameObject); } catch (Exception) { }
            mineflayerScriptSource = null;
        }
    }

    private void MineflayerOnBulletSpawned(Bullet bullet, Projectile projectile)
    {
        if (!mineflayerRunning || bullet == null) return;
        string type = bullet.GetType().FullName ?? "-";
        if (type.IndexOf("MineBullet", StringComparison.Ordinal) >= 0) mineflayerMineBullets++;
        else mineflayerTrailBullets++;
    }

    // ---------------------------------------------------------------- 地雷 actor 采样（两端）
    private void MineflayerObserveMines()
    {
        IDictionary enemies = Field<IDictionary>("enemyStates");
        if (enemies == null) return;
        HashSet<int> live = new HashSet<int>();
        foreach (DictionaryEntry entry in enemies)
        {
            object state = entry.Value;
            if (state == null) continue;
            if (!string.Equals(MineflayerMember(state, "guid") as string, MineflayerMineGuid, StringComparison.Ordinal)) continue;
            AIActor actor = MineflayerMember(state, "actor") as AIActor;
            if (actor == null) continue;
            int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            live.Add(id);
            MineflayerMineRow row = null;
            for (int i = 0; i < mineflayerMines.Count; i++)
                if (mineflayerMines[i].id == id) { row = mineflayerMines[i]; break; }
            if (row == null)
            {
                row = new MineflayerMineRow { id = id, firstFrame = Time.frameCount,
                    firstX = actor.transform.position.x, firstY = actor.transform.position.y };
                mineflayerMines.Add(row);
            }
            row.lastFrame = Time.frameCount;
            row.lastX = actor.transform.position.x;
            row.lastY = actor.transform.position.y;
            if (actor.healthHaver != null && actor.healthHaver.IsAlive) row.aliveSeen = true;
        }
        for (int i = 0; i < mineflayerMines.Count; i++)
        {
            MineflayerMineRow row = mineflayerMines[i];
            if (row.removedFrame >= 0 || live.Contains(row.id)) continue;
            row.removedFrame = Time.frameCount;
        }
    }

    // ---------------------------------------------------------------- 一轮 shell game
    // 提前击杀轮的可击杀窗口：原版 `OnMyBellDeath` 只在 `State != Reappear` 时置
    // `m_correctBellHit` 并切 Reappear（decompiled/MineFlayerShellGameBehavior.cs:259-263）。
    // 旧条件只要求「本轮采到过铃铛」，而上一轮的铃铛在 Reappear 之后仍留在场上，于是
    // early 轮开跑第一帧就命中 `m_myBell`，此时 State 还是上一轮残留的 Reappear ⇒
    // 原生那句 if 不成立（窗口 `_87native1/2` 两轮都是 `correctBellHit=False`）。
    //
    // 第二轮尝试要求 State == "Disappear"，结果一整轮都没等到（`earlyKillTriggered=False`）：
    // shell game 在两轮之间的推进不是由本夹具的 `Update()` 驱动的，等不到那个状态。
    // 这里改用「本轮见到过非 Reappear 状态」这个更宽的条件——它同样保证击杀时不在 Reappear 里，
    // 但不会因为等不到某个具体状态而整轮不触发。
    private bool MineflayerEarlyKillWindow(MineflayerShellRound round)
    {
        if (round.bellsFrame < 0) return false;
        // #87：**必须等铃铛至少活过一帧**。`HealthHaver.isFirstFrame` 初值为 true
        // （`decompiled/HealthHaver.cs:212`，在 `:442` 才置 false），而
        // `ApplyDamageDirectional` 的早退条件里就有它（`:608`）。铃铛是在
        // `BeginState(Gone)` 里 Spawn 的（`MineFlayerShellGameBehavior.cs:296-305`），
        // 同一帧 `bellsFrame` 就被置位，若这一帧就 `ApplyDamage`，伤害被 `isFirstFrame` 吞掉、
        // `Die()` 不执行、`OnPreDeath` 不触发 ⇒ `m_correctBellHit` 永远保持 false。
        // 窗口 `native87fix1` 的 `earlyKillFrame=7503 == 铃铛 firstFrame`、而
        // `deadFrame=8405`（Reappear 全体击杀）正是这件事：夹具那一枪没生效。
        if (Time.frameCount <= round.bellsFrame) return false;
        string state = MineflayerMemberText(mineflayerShell, "m_state");
        return state != "-" && state != "Reappear";
    }

    private IEnumerator MineflayerRunShellRound(string kind, bool earlyKill)
    {
        MineflayerShellRound round = new MineflayerShellRound { kind = kind };
        mineflayerRounds.Add(round);
        float deadline = Time.realtimeSinceStartup + MineflayerRoundSeconds;
        while (round.endFrame < 0 && Time.realtimeSinceStartup < deadline)
        {
            MineflayerPumpShell(round);
            MineflayerCaptureRoundBells(round);
            if (earlyKill && !round.earlyKillTriggered && MineflayerEarlyKillWindow(round))
            {
                if (!MineflayerKillSelectedBell(round))
                    MineflayerHarness("提前击杀轮没有拿到原版自己的 m_myBell");
            }
            MineflayerRecordAnchor(round);
            yield return null;
        }
        if (round.endFrame < 0)
            MineflayerHarness("shell game 轮 '" + kind + "' 超时（states=" + round.states + " bells=" + round.bellCount + "）");
        Log("MINEFLAYER-ROUND kind=" + kind + " update=" + round.updateFrame + " gone=" + round.goneFrame
            + " bells=" + round.bellsFrame + " reappear=" + round.reappearFrame + " end=" + round.endFrame
            + " goneFrames=" + round.goneFrames + " myBell=" + round.myBellId
            + " anchor=" + round.anchorError + " correctBellHit=" + round.correctBellHit);
        // 收尾窗：让原版自己的 Reappear 全体击杀与产品的 0x11 退役落到两端（3 秒，不重试、不刷样本）。
        float cleanup = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < cleanup) yield return null;
    }

    // 客机侧的轮同步：等到本端看见至少一只铃铛复制体、且它们全部退役（或超时）。
    private IEnumerator MineflayerWaitClientRound(int firstFrameAtStart, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        bool seen = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            int live = 0, fresh = 0;
            for (int i = 0; i < mineflayerBells.Count; i++)
            {
                if (mineflayerBells[i].firstFrame < firstFrameAtStart) continue;
                fresh++;
                if (mineflayerBells[i].removedFrame < 0) live++;
            }
            if (fresh > 0) seen = true;
            if (seen && live == 0) break;
            yield return null;
        }
        Log("MINEFLAYER-CLIENT-ROUND seen=" + seen + " bells=" + mineflayerBells.Count);
    }

    private bool MineflayerAllMinesRemoved()
    {
        if (mineflayerMines.Count == 0) return false;
        for (int i = 0; i < mineflayerMines.Count; i++)
            if (mineflayerMines[i].removedFrame < 0) return false;
        return true;
    }

    private bool MineflayerAnyRing()
    {
        for (int i = 0; i < mineflayerRings.Count; i++)
            if (mineflayerRings[i].samples > 0) return true;
        return false;
    }

    private bool MineflayerAnyCaptureFrames()
    {
        for (int i = 0; i < mineflayerCaptures.Count; i++)
            if (mineflayerCaptures[i].sequences.Count > 0) return true;
        return false;
    }

    private bool MineflayerAnyClientDrawn()
    {
        for (int i = 0; i < mineflayerStreams.Count; i++)
            if (mineflayerStreams[i].sequences.Count > 0 && mineflayerStreams[i].viewCreated) return true;
        return false;
    }

    // ---------------------------------------------------------------- 主流程
    private IEnumerator BossPresentationMineflayerChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            MineflayerHarness("没有主玩家可用于 Mine Flayer 表现入口");
            InstanceFatal(false, "FAIL_HARNESS", "没有主玩家可用于 Mine Flayer 表现入口");
            yield break;
        }
        string problem = null;
        try
        {
            projectileInstanceIssue = MineflayerIssue;
            int fps = MineflayerIntArg("-etgm-projectile-fps", 0);
            if (fps > 0) Application.targetFrameRate = fps;
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                MineflayerHarness("fixture arena 未建立：" + problem);
                InstanceFatal(false, "FAIL_ARENA", "Mine Flayer fixture arena is not established: " + problem);
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage)
            {
                MineflayerHarness("玩家的正常伤害被关掉了（NOT_OBSERVED）");
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            RequestFixtureHealth();
            mineflayerPlayer = player;
            mineflayerRoom = room;
            mineflayerRunning = true;
            Vector2 center = room.area.UnitCenter;
            // 玩家站在 boss 的 (-x/ +x, +9)：不在铃铛出生点（中心 +1x）上，也不挡地雷落点圆。
            Vector2 playerPoint = center + new Vector2(role == "A" ? 6f : -6f, 9f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverMineflayer(out problem))
            {
                MineflayerHarness(problem + " scanned=" + mineflayerScanned);
                InstanceFatal(false, "FAIL_HARNESS", problem);
                yield break;
            }
            // #87 N1 入场：本驱动从未驱动 `GenericIntroDoer`（没有 intro 阶段），所以本票对入场段
            // 没有任何读数。原先这里登记的是 `product-gap:client-boss-intro-gull-only`，
            // 该依据已过时：Gull-only 在 `72434090`（2026-10-25, #317）就泛化为全 Boss
            // （`SelectBossIntroDrawState` 只要求 bit0+bit3；主机侧 `SelectBossIntroMaterial`
            // 对非 Gull 用自身 `actor.sprite` 填素材），`MineFlayer` prefab 也确带
            // `GenericIntroDoer`（`introDirectionalAnim=intro`、`Play_MUS_Boss_Theme_Beholster`）。
            // 缺读数的是夹具不是产品，故改记夹具缺口。
            MineflayerUncovered("fixture-not-driven:mineflayer-intro",
                "本驱动不调 GenericIntroDoer.TriggerSequence ⇒ N1 入场段无量具；"
                + "产品侧的通用入场素材通道（#317）不在本票判定范围内");
            MineflayerUncovered("product-gap:replica-frozen-behaviour",
                "客机敌人复制体的 MonoBehaviour 全被关掉（src/EtgMultiplayerMod.cs:2294-2309），铃铛自身行为表现不判");
            MineflayerUncovered("channel-absent:bells-vfx-audio",
                "铃铛受击/死亡 VFX 与音效没有专用通道（0xAD 只覆盖倒计时子对象）；不判");
            MineflayerUncovered("product-gap:mineflayer-bell-selection-no-channel",
                "m_myBell 是主机本地 RandomElement（decompiled/MineFlayerShellGameBehavior.cs:306,:312-325），线上没有选中字段；"
                + "本票只按本体重现锚点与两端 id 集合间接判，显式选中身份不判");
            MineflayerUncovered("#59-scope", "地雷转敌人归 #59；本驱动只把它当前置 preconditionMineActors，不重复判据");
            if (role == "A")
            {
                mineflayerActor = AIActor.Spawn(mineflayerPrefab, center, room, false,
                    AIActor.AwakenAnimationType.Default, false);
                if (mineflayerActor == null)
                {
                    MineflayerHarness("匹配到的原版 Mine Flayer actor 无法生成");
                    InstanceFatal(false, "FAIL_HARNESS", "Mine Flayer actor could not be spawned");
                    yield break;
                }
                // 驱动按 BehaviorSpeculator 自己的顺序泵单个行为；本体 AI 的其它行为不参与。
                if (mineflayerActor.behaviorSpeculator != null) mineflayerActor.behaviorSpeculator.enabled = false;
                mineflayerActor.State = AIActor.ActorState.Normal;
                mineflayerActor.IsGone = false;
                mineflayerActor.PlayerTarget = player;
                if (mineflayerActor.TargetRigidbody == null)
                {
                    MineflayerHarness("生成的本体没有接受 live player 作为目标");
                    InstanceFatal(false, "FAIL_HARNESS", "spawned Mine Flayer actor did not accept the player target");
                    yield break;
                }
                mineflayerShell = MineflayerShellOf(mineflayerActor);
                if (mineflayerShell == null)
                {
                    MineflayerHarness("生成的本体上没有 MineFlayerShellGameBehavior");
                    InstanceFatal(false, "FAIL_HARNESS", "MineFlayerShellGameBehavior missing on the spawned actor");
                    yield break;
                }
                mineflayerGeneric = mineflayerActor.GetComponent<GenericIntroDoer>();
                if (mineflayerGeneric == null)
                {
                    // prefab 直读确认 `MineFlayer` 带 `GenericIntroDoer`（`introDirectionalAnim=intro`、
                    // `Play_MUS_Boss_Theme_Beholster`）；缺了说明选中的 prefab 不是这具。
                    MineflayerHarness("生成的本体上没有 GenericIntroDoer（入场段无法驱动）");
                    InstanceFatal(false, "FAIL_HARNESS", "Mine Flayer actor has no GenericIntroDoer");
                    yield break;
                }
                // #87 N5：订阅原版自己的清房通知（`RoomHandler.cs:4222` 的同一条件块里
                // 先 `NotifyCurrentRoomEnemiesCleared()` 再 `OnEnemiesCleared()`）。
                // 只加一次订阅，退窗时摘掉；不改房间状态。
                // N5 的判据不依赖清房通知（见 MineflayerObserveRoomClear 的说明）。
                // 原版行为自己的 Init/Start（BehaviorBase.Init/Start 是 public）：之后由本驱动按
                // BehaviorSpeculator 自己的顺序泵它；不自己生成铃铛、不写 m_myBell。
                try
                {
                    mineflayerShell.Init(mineflayerActor.gameObject, mineflayerActor, mineflayerActor.aiShooter);
                    mineflayerShell.Start();
                }
                catch (Exception error)
                {
                    MineflayerHarness("原版 shell game 的 Init/Start 抛出：" + error);
                    InstanceFatal(false, "FAIL_HARNESS", "MineFlayerShellGameBehavior Init/Start threw");
                    yield break;
                }
                if (mineflayerActor.ShadowObject == null)
                {
                    MineflayerHarness("原版 shell game 需要 ShadowObject，但生成的本体没有（INVALID(shadow-missing)）");
                    InstanceFatal(false, "FAIL_HARNESS", "spawned Mine Flayer actor has no ShadowObject");
                    yield break;
                }
                // D1（同 #59）：本体的伤害闸在采样窗内关一次，防止地雷/铃铛的爆炸把本体打死中断窗口；
                // before/after 都发布，收尾恢复。
                mineflayerBossHealthAtStart = mineflayerActor.healthHaver.GetCurrentHealth();
                mineflayerBossDamageGateBefore = mineflayerActor.healthHaver.PreventAllDamage;
                mineflayerActor.healthHaver.PreventAllDamage = true;
                mineflayerBossImmune = mineflayerActor.healthHaver.PreventAllDamage;
                Log("MINEFLAYER-SOURCE immune=" + mineflayerBossImmune + " prior=" + mineflayerBossDamageGateBefore
                    + " health=" + mineflayerBossHealthAtStart);
                yield return MineflayerWaitUntil("host-boss-registered", delegate {
                    return MineflayerEnemyId(mineflayerActor) >= 0;
                }, 10f);
            }
            yield return Barrier("mineflayer-ready");

            // ---- S0 入场 N1：原版自己的 GenericIntroDoer.TriggerSequence（与 #84/#91 同一形态）。
            // `m_room` 由 `AIActor.Spawn` → `DungeonPlaceableUtility.InstantiateDungeonPlaceable`
            // 遍历 `IPlaceConfigurable` 时经 `ConfigureOnPlacement`（`GenericIntroDoer.cs:512`）写入，
            // 夹具不需要自己接。入场期间原版会锁输入、停镜头、锁暂停并注册 0 时标——
            // 这些是原版演出自己的副作用，不做任何绕过；结束后原版在 `EndSequence` 里逐项恢复。
            MineflayerEnterStage("intro");
            if (role == "A")
            {
                mineflayerIntroTriggered = true;
                mineflayerIntroTriggerFrame = Time.frameCount;
                mineflayerGeneric.TriggerSequence(player);
                Log("MINEFLAYER-INTRO explicit TriggerSequence frame=" + mineflayerIntroTriggerFrame);
                yield return MineflayerWaitUntil("intro-complete", delegate {
                    int phase = Convert.ToInt32(MineflayerMember(mineflayerGeneric, "m_currentPhase") ?? -1,
                        CultureInfo.InvariantCulture);
                    return phase >= 5 && !MineflayerMemberBool(mineflayerGeneric, "m_isRunning");
                }, 40f);
                mineflayerIntroEndFrame = Time.frameCount;
                mineflayerIntroCompleted = !MineflayerMemberBool(mineflayerGeneric, "m_isRunning");
                // #87：`MineflayerWaitUntil` 超时只打日志、不抛。入场没走完就继续跑，
                // `shell-natural` 会在「输入被 BossIntro override 锁住、时标仍是 0」的状态下开始
                // （`FrameDelayedTriggerSequence` 的 :566/:572/:575 只在 `EndSequence` :853-871 才恢复），
                // 那条链读出来的东西不能当这一窗的结论。所以这里显式判失败，不静默继续。
                if (!mineflayerIntroCompleted)
                {
                    MineflayerHarness("原版入场在 40s 内没有走到 Cleanup（IntroSequence 未恢复输入/时标）");
                    InstanceFatal(false, "FAIL_HARNESS", "Mine Flayer intro did not finish");
                    yield break;
                }
            }
            yield return Barrier("mineflayer-intro-done");

            // ---- S1a 自然轮：Gone 由 MaxGoneTime 自然计时结束
            MineflayerEnterStage("shell-natural");
            if (role == "A") { yield return StartCoroutine(MineflayerRunShellRound("natural", false)); }
            else
            {
                yield return StartCoroutine(MineflayerWaitClientRound(mineflayerStageStartFrame, MineflayerRoundSeconds + 6f));
            }
            yield return Barrier("mineflayer-shell-natural-done");

            // ---- S1b 提前击杀轮：只对原版自己选中的那只铃铛施加一次真实伤害
            MineflayerEnterStage("shell-early");
            if (role == "A")
            {
                // 自然轮结束时 shell game 停在 Reappear（它自己的 State 机在 `BeginState` 里
                // 等到下一次 Disappear 才继续）。不等它复位就直接开泵，early 轮会在 Reappear 里
                // 击杀选中铃铛 —— 原版 `OnMyBellDeath` 的 `State != Reappear` 不成立，
                // `m_correctBellHit` 永远不置位（窗口 `_87native1/2/3` 三窗一致）。
                // 这段等待必须自己泵：状态机只有 `Upkeep()`/`Update()` 才会往前走，
                // 空转的 `MineflayerWaitUntil` 会把整个 12 秒耗在同一个状态上。
                float resetDeadline = Time.realtimeSinceStartup + 12f;
                MineflayerShellRound warmup = new MineflayerShellRound { kind = "early-warmup" };
                while (Time.realtimeSinceStartup < resetDeadline)
                {
                    MineflayerPumpShell(warmup);
                    if (MineflayerMemberText(mineflayerShell, "m_state") != "Reappear") break;
                    yield return null;
                }
                yield return StartCoroutine(MineflayerRunShellRound("early", true));
            }
            else
            {
                yield return StartCoroutine(MineflayerWaitClientRound(mineflayerStageStartFrame, MineflayerRoundSeconds + 6f));
            }
            yield return Barrier("mineflayer-shell-early-done");

            // ---- S2 倒计时：真实 MineFlayerMineSeeking1 落地出的地雷 actor（#59 只当前置）
            MineflayerEnterStage("countdown-mines");
            if (role == "A")
            {
                MineflayerStartScript(typeof(MineFlayerMineSeeking1), "mines");
                yield return MineflayerWaitUntil("mines-landed", delegate {
                    return mineflayerMines.Count > 0 && MineflayerAnyRing();
                }, MineflayerMineSeconds);
                float mineDeadline = Time.realtimeSinceStartup + MineflayerMineSeconds;
                while (Time.realtimeSinceStartup < mineDeadline)
                {
                    if (mineflayerScriptSource == null) break;
                    Bullet root = mineflayerScriptSource.RootBullet;
                    if (root == null || root.Tick >= 723) break;
                    yield return null;
                }
                MineflayerStopScript();
            }
            else
            {
                yield return MineflayerWaitUntil("client-mines", delegate {
                    return mineflayerMines.Count > 0 && mineflayerRings.Count > 0;
                }, MineflayerMineSeconds);
                float clientMineDeadline = Time.realtimeSinceStartup + MineflayerMineSeconds;
                while (Time.realtimeSinceStartup < clientMineDeadline)
                {
                    if (MineflayerAllMinesRemoved()) break;
                    yield return null;
                }
            }
            yield return Barrier("mineflayer-mines-done");

            // ---- S3 原生拖尾：真实 MineFlayerSoundWaves1 的 "bounce" 弹（原版自己在首撞后停 trail）
            MineflayerEnterStage("trail-waves");
            if (role == "A")
            {
                MineflayerStartScript(typeof(MineFlayerSoundWaves1), "trail");
                yield return MineflayerWaitUntil("trail-captured", delegate {
                    return MineflayerAnyCaptureFrames();
                }, MineflayerTrailSeconds);
                float trailDeadline = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < trailDeadline) yield return null;
                MineflayerStopScript();
            }
            else
            {
                yield return MineflayerWaitUntil("client-trail", delegate {
                    return MineflayerAnyClientDrawn();
                }, MineflayerTrailSeconds);
                float clientTrailDeadline = Time.realtimeSinceStartup + 6f;
                while (Time.realtimeSinceStartup < clientTrailDeadline) yield return null;
            }
            yield return Barrier("mineflayer-trail-done");

            // ---- S4 具名 VFX：驱动 ShootBehavior 播 Tell/Fire 剪辑，触发动画帧的 eventVfx
            //      （三个池 poof/bong/shoot 唯一的生产路径），两端各读一次实际池对象。
            MineflayerEnterStage("shoot-vfx");
            if (role == "A")
            {
                yield return StartCoroutine(MineflayerRunShootRound("Spiral Bong", 12f));
                yield return StartCoroutine(MineflayerRunShootRound("Shoot", 12f));
            }
            else
            {
                float clientVfxDeadline = Time.realtimeSinceStartup + 26f;
                while (Time.realtimeSinceStartup < clientVfxDeadline) yield return null;
            }
            yield return Barrier("mineflayer-shoot-vfx-done");

            // ---- S5 死亡 N4 / 退场 N5：用原版自己的 `HealthHaver.ApplyDamage` 杀掉本体
            //      （与 VFX/演出判据同一个形态，不手动销毁、不调用死亡控制器）。
            //      A 侧杀完等客机副本走完它自己的死亡演出并被销毁；B 侧只等。
            //      产品在死亡终端当帧就把实体摘出 `enemyStates`，所以客机侧的判据
            //      必须看**对象**是否还在（见 `MineflayerObserveDeath`），不能只看表。
            MineflayerEnterStage("death");
            if (role == "A")
            {
                mineflayerDeathDriverSeen = true;
                mineflayerDeathKillFrame = Time.frameCount;
                Log("MINEFLAYER-DEATH host kill frame=" + mineflayerDeathKillFrame
                    + " health=" + mineflayerActor.healthHaver.GetCurrentHealth());
                // 之前为防地雷/铃铛爆炸把本体打死而关的伤害闸，这里按原状恢复后再杀
                // （`finally` 里的恢复仍会执行，同一个值重复写不会改变结果）。
                mineflayerActor.healthHaver.PreventAllDamage = mineflayerBossDamageGateBefore;
                mineflayerActor.healthHaver.ApplyDamage(MineflayerMineKillDamage, Vector2.zero,
                    MineflayerBellDeathSource, CoreDamageTypes.None, DamageCategory.Unstoppable);
                float deathDeadline = Time.realtimeSinceStartup + 20f;
                while (Time.realtimeSinceStartup < deathDeadline && mineflayerActor != null
                    && mineflayerActor.healthHaver != null && mineflayerActor.healthHaver.IsAlive)
                    yield return null;
            }
            else
            {
                // 客机：等副本对象真的消失（产品自己的退役路径），最多 20 s。
                float replicaDeadline = Time.realtimeSinceStartup + 20f;
                while (Time.realtimeSinceStartup < replicaDeadline)
                {
                    if (mineflayerReplicaSeen && mineflayerReplicaRemovedFrame >= 0) break;
                    yield return null;
                }
            }
            yield return Barrier("mineflayer-death-done");

            mineflayerPlayerDown = player == null || player.healthHaver == null || !player.healthHaver.IsAlive;
            if (mineflayerPlayerDown) MineflayerHarness("玩家在窗口内倒地（INVALID(player-down)）");
            MineflayerEnterStage("evaluate");
            MineflayerEvaluate();
        }
        finally
        {
            MineflayerStopScript();
            if (mineflayerActor != null && mineflayerActor.healthHaver != null)
            {
                mineflayerBossHealthAtEnd = mineflayerActor.healthHaver.GetCurrentHealth();
                mineflayerActor.healthHaver.PreventAllDamage = mineflayerBossDamageGateBefore;
                mineflayerBossDamageGateRestored = mineflayerActor.healthHaver.PreventAllDamage == mineflayerBossDamageGateBefore;
            }
            mineflayerRunning = false;
            if (mineflayerChecks.Count == 0 && !mineflayerHarnessFailed)
            {
                mineflayerHarnessFailed = true;
                mineflayerStatus = "FAIL_HARNESS";
                if (mineflayerProblem == null) mineflayerProblem = "没有跑出任何判据行";
            }
            if (mineflayerStatus == "INCOMPLETE" && !mineflayerHarnessFailed
                && (mineflayerBellsCreateObserved || role != "A"))
                mineflayerStatus = mineflayerProductFailed ? "FAIL_PRODUCT" : "PASS";
            WriteMineflayerEvidence();
        }
    }
}
