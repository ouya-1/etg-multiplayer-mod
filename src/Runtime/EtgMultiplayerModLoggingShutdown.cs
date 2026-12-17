#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private ManualLogSource Log;
        private StreamWriter fileLog;
        private const int FileLogBufferSize = 16 * 1024;
        private const float FileLogFlushSeconds = 1f;
        private bool fileLogDirty;
        private float fileLogFlushIn = FileLogFlushSeconds;
        private bool verboseLogs = Environment.GetEnvironmentVariable("ETGM_VERBOSE_LOGS") == "1";
        private string tag = "";
        private ConfigEntry<float> cfgLogInterval;

        private sealed class ModLoggingShutdownTailState
        {
            internal float logAccumulator;
            internal LinkState lastLoggedLink;
            internal int lastLoggedPeerCount = -1;
            internal readonly StringBuilder datagramLossText = new StringBuilder(48);
            internal readonly StringBuilder peerLinkText = new StringBuilder(256);
        }

        private readonly ModLoggingShutdownTailState modLoggingShutdownTail = new ModLoggingShutdownTailState();

        private bool applicationQuitting;

        private void OpenFileLog()
        {
            try
            {
                string dir = Path.Combine(Paths.PluginPath, "etgm_logs");
                Directory.CreateDirectory(dir);
                string name = "etgm_pid" + Process.GetCurrentProcess().Id + ".log";
                fileLog = new StreamWriter(Path.Combine(dir, name), false, Encoding.UTF8, FileLogBufferSize);
                Application.logMessageReceived += CaptureNativeFloorError;
            }
            catch (Exception e)
            {
                Log.LogWarning("File log unavailable: " + e.Message);
            }
        }

        private void LogBoth(string msg)
        {
            ProfileLog();
            WriteFileLog(msg, false);
            Log.LogInfo(msg);
        }

        private struct StatusLogSample
        {
            public string Text;
            public float RepeatAt;
        }

        private void LogStatusSample(ref StatusLogSample sample, string message, float now, bool canRepeat)
        {
            if (verboseLogs || !canRepeat) sample = default(StatusLogSample);
            else
            {
                if (sample.Text == message && now < sample.RepeatAt) return;
                sample.Text = message;
                sample.RepeatAt = now + 120f;
            }
            LogBoth(message);
        }

        private void LogCritical(string msg)
        {
            ProfileLog();
            WriteFileLog(msg, true);
            Log.LogError(msg);
        }

        private void WriteFileLog(string msg, bool immediate)
        {
            if (fileLog == null) return;
            try
            {
                fileLog.Write(DateTime.Now.ToString("HH:mm:ss.fff"));
                fileLog.Write(' ');
                fileLog.WriteLine(msg);
                fileLogDirty = true;
            }
            catch (IOException error) { DisableFileLog(error); }
            if (immediate) FlushFileLog();
        }

        private void TickFileLog(float dt)
        {
            if (!fileLogDirty) return;
            fileLogFlushIn -= dt;
            if (fileLogFlushIn <= 0f) FlushFileLog();
        }

        private void FlushFileLog()
        {
            if (!fileLogDirty) return;
            fileLogDirty = false;
            fileLogFlushIn = FileLogFlushSeconds;
            try { fileLog.Flush(); }
            catch (IOException error) { DisableFileLog(error); }
        }

        private void DisableFileLog(IOException error)
        {
            StreamWriter writer = fileLog;
            fileLog = null;
            fileLogDirty = false;
            try { writer.Dispose(); } catch (IOException) { }
            Log.LogWarning("File log disabled: " + error.Message);
        }

        private void CloseFileLog(string message)
        {
            WriteFileLog(message, false);
            if (fileLog == null) return;
            StreamWriter writer = fileLog;
            fileLog = null;
            fileLogDirty = false;
            try { writer.Close(); }
            catch (IOException error) { Log.LogWarning("File log close failed: " + error.Message); }
        }

        // Closed set for the [diag] drop group: ExpectedPoseDropTokenCount is an independent
        // literal so deleting a branch must fail the offline gate instead of shrinking it.
        private static readonly string[] PoseDropTokens = new string[]
        { "slot", "foot", "fin", "env", "cHost", "cOwn", "cId", "hLink", "hBind", "hId" };
        private const int ExpectedPoseDropTokenCount = 10;
        private string DescribePoseDrops()
        {
            long[] values = new long[]
            {
                poseDropSlot, poseDropFootprint, poseDropNonFinite, poseDropEnvelope,
                poseDropClientNotHost, poseDropClientOwnSlot, poseDropClientIdentity,
                poseDropHostLink, poseDropHostBinding, poseDropHostIdentity
            };
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < PoseDropTokens.Length; i++)
            {
                if (i > 0) text.Append(':');
                text.Append(PoseDropTokens[i]).Append(values[i]);
            }
            return text.ToString();
        }

        // V-1②：诊断读数 = 自报增量 − 解出增量，钳 0。
        private static uint DatagramLossOf(Peer peer)
        {
            uint sent = peer.peerDatagramsSent > peer.datagramSentBase
                ? peer.peerDatagramsSent - peer.datagramSentBase : 0u;
            uint decoded = peer.peerDatagramsDecoded > peer.datagramDecodedBase
                ? peer.peerDatagramsDecoded - peer.datagramDecodedBase : 0u;
            return sent > decoded ? sent - decoded : 0u;
        }

        // V-1②：`slot:lost` 逐连接列（`0:` = 还没有槽位的对端，客户端到主机那一条就是它）。
        // 自带一块复用缓冲：调用点在 `TickLog` 的同一个 `sb` 链上，绝不能借用那一块。
        private string DescribeDatagramLoss()
        {
            if (peers.Count == 0) return "-";
            modLoggingShutdownTail.datagramLossText.Length = 0;
            bool first = true;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                if (!kv.Value.hasDatagramBaseline) continue;
                if (!first) modLoggingShutdownTail.datagramLossText.Append('/');
                first = false;
                modLoggingShutdownTail.datagramLossText.Append(kv.Value.assignedSlot).Append(':').Append(DatagramLossOf(kv.Value));
            }
            return first ? "-" : modLoggingShutdownTail.datagramLossText.ToString();
        }

        private void TickLog(float dt)
        {
            modLoggingShutdownTail.logAccumulator -= dt;
            bool detailed = verboseLogs || perfReportAlways;
            if (modLoggingShutdownTail.logAccumulator > 0f && (detailed || (modLoggingShutdownTail.lastLoggedLink == link && modLoggingShutdownTail.lastLoggedPeerCount == peers.Count))) return;
            modLoggingShutdownTail.logAccumulator = detailed ? cfgLogInterval.Value : 30f;
            modLoggingShutdownTail.lastLoggedLink = link;
            modLoggingShutdownTail.lastLoggedPeerCount = peers.Count;
            if (detailed) LogDiagnosticSnapshot();
            LogBoth("LINK tag=" + (tag.Length > 0 ? tag : "-") + " link=" + link
                + " peers=" + peers.Count + " " + DescribePeerLinks());
        }

        private void LogDiagnosticSnapshot()
        {
            GameManager gm = null;
            try { gm = GameManager.Instance; } catch { }

            StringBuilder sb = new StringBuilder();
            sb.Append("[diag] tag=" + (tag.Length > 0 ? tag : "-"));
            sb.Append(", link=" + link);
            sb.Append(", listen=" + boundPort);
            sb.Append(", hosting=" + hosting);
            sb.Append(", mySlot=" + mySlot);
            sb.Append(", peers=" + peers.Count);
            sb.Append(", remotes=" + remotePlayers.Count + ", ghosts=" + ghosts.Count);
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer p = kv.Value;
                sb.Append(" [s").Append(kv.Key).Append(" char=").Append(p.charIdentity);
                if (p.hasPos) sb.Append(" ").Append(p.lastPos.ToString("F1"));
                sb.Append(" seq=").Append(p.poseGate.Watermark.HasPoseSeq
                    ? p.poseGate.Watermark.PoseSeq.ToString() : "-");
                sb.Append(" rx=" + poseRxBySlot[kv.Key]
                    + " rev=" + p.poseGate.Watermark.Revisions
                    + " dup=" + p.poseGate.Watermark.DuplicateRejects
                    + " stale=" + p.poseGate.Watermark.StaleRejects
                    + " nsRej=" + p.poseGate.Watermark.NamespaceRejects
                    + " disc=" + p.poseGate.Watermark.Discontinuities
                    + " rst=" + p.poseGate.Watermark.Resets
                    + " lastReject=" + (p.poseGate.Watermark.LastRejectReason.Length > 0
                        ? p.poseGate.Watermark.LastRejectReason : "-"));
                if (p.originBinding != 0u) sb.Append(" ob=").Append(p.originBinding);
                // 2026-10-27 播放缓冲：当前播放延迟 / 迟到量估计（毫秒）。
                if (p.playoutClock.Started)
                    sb.Append(" po=").Append(Mathf.RoundToInt(p.playoutClock.Delay * 1000f))
                        .Append("/").Append(Mathf.RoundToInt(p.playoutClock.Lateness * 1000f));
                PlayerVitals vitals;
                if (playerVitals.TryGetValue(kv.Key, out vitals))
                    sb.Append(" off=").Append(vitals.hitboxOffset.ToString("F2"));
                sb.Append("]");
            }
            sb.Append(", staleSeq=" + stalePlayerStateRejects);
            // 2026-10-27：远端身体渲染路径帧数（插值/缓冲见底外推/旧外推路径）与断流期间保住的敌人副本次数。
            sb.Append(", playout=" + playoutInterpolatedFrames + "/" + playoutExtrapolatedFrames + "/" + playoutLegacyFrames
                + " heldInOutage=" + enemyReplicasHeldInOutage);
            // 现场闪烁归因：`bodyHidden` = 我上报过多少条"身体被藏"的包，`invuln` = 其中处于无敌帧的条数。
            sb.Append(", bodyHidden=" + bodyHiddenSamples + "/invuln:" + bodyHiddenInvulnSamples);
            // P3-2 诊断：回收请求 / 无描述符销毁 / 移除到达 三个计数，定位 D 端幽灵的最后一环。
            { int recent = 0, total = 0; long maxPoses = 0; float now = Time.unscaledTime;
                foreach (KeyValuePair<int, EnemyState> pe in enemyStates)
                { if (pe.Value == null) continue; total++; if (now - pe.Value.lastPoseAt < 1f) recent++;
                  if (pe.Value.poses > maxPoses) maxPoses = pe.Value.poses; }
                sb.Append(", p32=stale:" + staleReplicaRequests + "/discard:" + enemyReplicasDiscarded
                + "/rmArr:" + enemyRemoveArrivals + "/rmSend:" + enemyRemovalResendsSent
                + "/fb:" + replicaDiscardFallbacks + "/rep:" + total + "/recent:" + recent + "/maxPoses:" + maxPoses
                + "/hostPruned:" + hostDeadReplicaPruned); }
            sb.Append(", " + DescribeBossRx());
            sb.Append(", r2=envRej:" + envelopeRejects + "/sess:" + envelopeSessionRejects
                + "/floor:" + envelopeFloorRejects + "/orig:" + envelopeOriginRejects
                + "/wire:" + wireSessionRejects + " barePose:" + barePoseRejects
                // 按家族细分：goop 操作包在会话/楼层门里被丢了几个（`goop=431/431` 这类"自报已应用"
                // 的读数看不出这一层，而丢掉的 id 一旦被主机 journal 修剪就再也回不来了）。
                + "/goRs:" + envSessionGoopOpRejects + "/goRf:" + envFloorGoopOpRejects
                + " dupSample:" + duplicatePlayerSamples + " poseOrig:" + poseOriginRejects
                + " poseSess:" + poseSessionRejects + " nsReset:" + poseNamespaceResets
                + " poseTx=" + poseTx + " heartbeatAttempts=" + heartbeatAttempts
                + " poseGate=" + poseGate + " sendAccumulator="
                + sendAccumulator.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " sendTargets=" + sendTargets.Count
                + " sameRev=" + sameRevAccepted
                + " poseDrop=" + DescribePoseDrops()
                + " envPoseIn:" + envelopedPosePacketsIn + "/out:" + envelopedPosePacketsOut);
            sb.Append(", r3=" + DescribeIncomeState());
            sb.Append(", hh=recv" + hostHitRequestsReceived + ":none" + hostHitNoSuchEnemy
                + ":floor" + hostHitWrongFloor + ":gone" + hostHitActorGone + ":dead" + hostHitEnemyDead
                + ":noCol" + hostHitNoCollider + ":unk" + hostHitUnexplained
                + ":nosess" + pendingEnemyHitsDroppedNoSession);
            sb.Append(", is=host" + instantSlowHostApplied + ":client" + instantSlowClientApplied
                + ":relay" + instantSlowRelayed + ":dup" + instantSlowDuplicates
                + ":bad" + instantSlowInvalid + ":exp" + instantSlowRejectedClient
                + ":pend" + pendingInstantSlow.Count);
            if (hostHitUnexplained > 0) sb.Append(" hhLast[").Append(hostHitUnexplainedLast).Append("]");
            // P6-2/P3-1: the death-descriptor counters had no periodic output, so the actual
            // loss rate was invisible (diag only carried dsum=unbound).  They are published
            // here so "the animation played wrong because the descriptor was lost" can be
            // told apart from "the descriptor arrived and was applied".
            sb.Append(" dedx=sent").Append(deathDescriptorsSent)
                // #205：碎片簇事实计数（捕获/发送；接收侧计数见 SHARD-FX 日志行）。
                .Append(":shrd").Append(shardBurstsCaptured)
                // E7 诊断（只读）：`sent` 只在 `BroadcastWorldPacket` 之后无条件累加，
                // 因此它**不能**证明包真的出去了；`ns` 是 `WrapWorldPacket` 因会话闸门返回 null 的次数，
                // `res` 是冗余重播实际发出的次数（F.17 读到 4）。
                .Append(":ns").Append(worldPacketsDroppedNoSession)
                .Append(":res").Append(deathDescriptorResendsSent)
                // E7：被会话/纪元门按类型丢掉的死亡描述符数（永久计数，清会话不清零）。
                .Append(":edr").Append(envDeathEpochRejectsEver)
                .Append(":app").Append(deathDescriptorsApplied)
                .Append(":miss").Append(deathDescriptorMisses)
                .Append(":lgc").Append(deathLegacyPlays)
                .Append(":dir").Append(deathDirectionalPlays)
                .Append(":ang").Append(deathAnglePlays)
                // 第 27 轮续⑭：**无描述符**（死亡包丢了）时按尸体自身朝向解析成功的次数 ——
                // 这些以前一律落进 `lgc`（固定 22.5° 的 legacy 顺序），修好之后应当出现在这里。
                .Append(":fbk").Append(deathFacingPlays)
                .Append(":fbp").Append(deathLastFallbackPath)
                // P3-1 验收的"三类完整度逐类断言"（方向 / 冻结 / 碎裂）：前两类已有 `dir`/`ang`，
                // 冻结/碎裂/快速碎裂原先只有内部计数、周期 diag 读不到 ⇒ 补进这一行（只读、不改变行为）。
                .Append(":frz").Append(deathVariantFreezePlays)
                .Append(":sht").Append(deathVariantShatterPlays)
                .Append(":qsh").Append(deathVariantQuickShatterPlays)
                .Append(":pend").Append(pendingDeathDescriptors.Count)
                // These three only ever grew before this: "the descriptor arrived late and was
                // written off against its own tombstone" and "it never arrived" were one number
                // in a run.  `:grace` is opened/resolved/expired.
                .Append(":tomb").Append(deathDescriptorsTombstoned)
                .Append(":ddrop").Append(deathDescriptorsDropped)
                .Append(":grace").Append(corpseGraceOpened).Append("/").Append(corpseGraceResolved)
                .Append("/").Append(corpseGraceExpired)
                // #205/#212：同步终局的捕获/发布数 —— 两者相等才说明每条捕获都带出了描述符。
                .Append(":fin").Append(finalizedDeathCaptures).Append("/").Append(finalizedDeathPublishes)
                .Append(":disc").Append(enemyReplicasDiscarded)
                .Append(":res").Append(deathDescriptorResendsSent)
                // W-1：死亡可靠流（消费/挂起/去重/拒收/补发/越过 + ACK 三计数），定长无界风险。
                .Append(' ').Append(DescribeDeathStream());
            sb.Append(", card=").Append(cardRefreshDiag)
                .Append(", wipe=").Append(coopWipeReleases).Append("[").Append(coopDeathVerdict).Append("]")
                .Append(", dsum=").Append(deathSummaryReport).Append(" open=").Append(deathSummaryOpenReport)
                .Append(" seen=").Append(deathSummaryPagesSeenMax).Append("/").Append(deathSummaryPagesSeen).Append(" sw=").Append(deathSummarySwitches)
                .Append(" rb=").Append(deathSummaryRebuilds).Append(" slots=").Append(deathSummarySlots);
            sb.Append(" rs=pkt").Append(runStatsPacketsReceived).Append(":after")
                .Append(runStatsPacketsAfterFinal).Append(":hwp").Append(hwpStatsEntered)
                .Append(":disp").Append(runStatsDispatchReached);
            sb.Append(" app=try").Append(statsApplyAttempts).Append(":stale").Append(statsApplyStale)
                .Append(":ok").Append(statsIdentitiesApplied).Append(" last[").Append(statsApplyLast).Append("]");
            sb.Append(" st=bc").Append(statsBroadcasts).Append(":chg").Append(statsChangedRecordsLast)
                .Append("/").Append(statsChangedRecordsMax).Append(":sent").Append(statsRecordsSent);
            sb.Append(" post=calls").Append(damagePostfixCalls).Append(":nost").Append(damagePostfixNoState)
                .Append(":zero").Append(damagePostfixZeroApplied).Append(" last[").Append(damagePostfixLastSeen).Append("]");
            sb.Append(" attr[").Append(hostAttributionLast).Append(" tot=")
                .Append(hostAttributionTotal.ToString("0.##",
                    System.Globalization.CultureInfo.InvariantCulture)).Append("]");
            sb.Append(", r3c=" + DescribeIncomeCounters());
            sb.Append(", g=" + DescribeGoopCounters());
            sb.Append(", cells=" + DescribeGoopCellDigest());
            sb.Append(", " + DescribeEnemyStatus());
            // #240：血量镜像的取证计数（tx 三路 / rx / 落写 / 拒收 / 待定 / 日志行数）。
            sb.Append(", " + DescribeEnemyHealth());
            // #207：子相位通道的取证计数（tx / rx / 落写 / 拒收 / 未知路径·clip / 待定 / 日志行数）。
            sb.Append(", " + DescribeEnemyChildAnim());
            sb.Append(", " + DescribeHelicopterDeath());
            sb.Append(", pkc=" + DescribePickupCounters());
            // #319：销毁路径 parent-room 失效计数。逐次 miss 由 RetirePedestalView 打
            // [diag] pedestal-retire 行；这里进周期收据，值自最近一次 ClearPedestalViews 起算。
            sb.Append(", pdRet=" + pedestalRetireRoomMissing);
            sb.Append(", env=" + DescribeEnvironmentIndex());
            sb.Append(", " + DescribeReplicaPresentation());
            sb.Append(", " + DescribeRemoteGuns());
            sb.Append(", " + DescribePresentation());
            sb.Append(", " + DescribeThrowPath());
            sb.Append(", costume=swaps" + costumeSwaps + ":miss" + costumeMissing);
            sb.Append(", snap=tx" + snapChunksSent + ":rx" + snapRxCount + ":inv" + snapInvalidCount
                + ":unf" + snapUndefinedFlagCount + ":read" + snapReadFromSocket);
            // Sizes of the long-lived containers, so a 20-minute soak's managed growth can be
            // attributed to a map (or ruled out) instead of guessed at.  These are sizes, not
            // cumulative counters - a bounded session shows flat numbers here.
            sb.Append(", maps=es" + enemyStates.Count + ":pp" + pendingEnemyPoses.Count
                + ":ps" + pendingEnemySpawns.Count + ":rp" + projectilesState.remoteProjectiles.Count
                + ":pk" + netPickupsById.Count + ":ts" + teammateShots.Count
                + ":ms" + missingEnemyIds.Count);
            // #282: 客机 DOWN 期间 0x30 记录只进 pending 却不再 materialize（本地玩家倒地 -> 就绪闸）。
            // 有界只读计数：每 5s 的 [diag] 里做一次 <=PendingCapacity(512) 项的扫描，无分配；wire/Rev 不变。
            int pendingStuck = 0, pendingAliveStuck = 0;
            {
                float pendingNow = Time.unscaledTime;
                foreach (KeyValuePair<uint, NetworkProjectile> pendingEntry in projectilesState.pendingProjectiles)
                {
                    NetworkProjectile pendingState = pendingEntry.Value;
                    if (pendingState == null) continue;
                    float pendingAge = pendingNow - pendingState.receivedAt;
                    if (pendingAge <= PendingProjectilePolicy.TemplateDeadlineSeconds) continue;
                    pendingStuck++;
                    if (pendingNow - pendingState.lastPacket <= 0.75f)       // 仍在收包刷新
                        pendingAliveStuck++;
                }
            }
            sb.Append(", t282=down" + (localDowned ? 1 : 0) + ":pst" + (pendingStartSeen ? 1 : 0)
                + ":pend" + projectilesState.pendingProjectiles.Count + ":prep" + projectilesState.preparedProjectiles.Count
                + ":stuck" + pendingStuck + ":alive" + pendingAliveStuck
                + ":cg" + workGovernor.CreateGranted(FrameWorkGovernor.CreateClassProjectile)
                + "/" + workGovernor.CreateDeferredItems(FrameWorkGovernor.CreateClassProjectile)
                + "/" + workGovernor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile));
            sb.Append(", shots=tx" + playerShotFramesSent + "/" + playerShotEndsSent
                + ":rx" + playerShotSnapshotsReceived + ":obj" + teammateShotsCreated
                + ":end" + teammateShotsEnded + ":cs" + remoteCasingsSpawned
                // P3-2: why a local projectile did not enter 0x77 (seen-but-not-ready /
                // template-unresolved) and how many tiled sprites are now captured.
                + ":nrdy" + playerShotNotReady + ":unr" + playerShotUnresolved
                + ":tiled" + playerShotTiledCaptured
                // The silently-dropped half: `nospr` is a *player* projectile whose body is not
                // a tk2d sprite at all (no representation in this frame format), `own`/`beam`
                // are the two deliberate skips, `rxpf`/`rxsv` are descriptions that arrived but
                // resolve to no prefab / to a prefab with no sprite on the receiving side.
                + ":nospr" + playerShotNoSprite + ":own" + playerShotForeignOwner
                + ":beam" + playerShotBeamSkipped + ":rxpf" + playerShotNoPrefab
                + ":rxsv" + playerShotNoVisual
                // Frames replayed after a shot ended but before its ending was announced: the
                // recovery a one-snapshot shot (a charged projectile that dies on contact) needs.
                + ":rply" + playerShotReplayFramesSent
                // 第 16 轮：收端三处"能整条丢掉"的闸（此前无计数器 ⇒ "帧没到"与"到了被闸掉"分不开）。
                // 判据（runId 20260921-053137-276 的 `no-replica`/bee 分诊）：任一值在涨 ⇒ 按该闸修；
                // `rx` 在涨而三者恒 0 ⇒ 帧根本没到 ⇒ 走发送/路由。
                + ":frj" + shotFrameRejected + ":latch" + shotEndedLatchDrops + ":cap" + shotCapacityDrops
                // 第 22 轮：收端**剩下的三个静默闸**（头部/乱序/描述变更）——`frj/latch/cap` 全 0 也不再
                // 等于"帧到了"：三者任一在涨就说明帧到了却被闸掉（`:hdr` 还带主机中继的二阶效应）。
                + ":hdr" + shotHeaderRejected + ":seq" + shotStaleSequenceDrops + ":desc" + shotDescriptionDrops);
            // P4-1/P4-2 (D17/D36): the effective global enemy-bullet-speed multiplier and the
            // inputs that decide it.  D17 requires ×1.3 (NOT the ×1.3^4 = ×2.856 the stat
            // product would give if four players carried the modifier in one process) and D36
            // requires the coop 0.9 compensation to be absent.  Reading the game's own
            // effective value (Projectile.EnemyBulletSpeedMultiplier) is what makes this
            // checkable in a live run instead of inferred from the source.
            sb.Append(", ebs=").Append(Projectile.EnemyBulletSpeedMultiplier.ToString("0.###"))
                .Append(":turbo").Append(GameManager.IsTurboMode ? 1 : 0)
                .Append(":type").Append(gm != null ? (int)gm.CurrentGameType : -1)
                .Append(":stat").Append(PlayerStats.GetTotalEnemyProjectileSpeedMultiplier().ToString("0.###"))
                .Append(":coop").Append(gm != null && gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                    ? gm.COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER.ToString("0.###") : "1")
                .Append(":health").Append(gm != null && gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                    ? gm.COOP_ENEMY_HEALTH_MULTIPLIER.ToString("0.###") : "1")
                // `sec` proves the stat product has a single factor in this topology: the mod
                // never leaves a real SecondaryPlayer behind, so GetTotalEnemyProjectileSpeed
                // Multiplier() cannot become a product of four players' modifiers.
                // `p1` is this machine's own player's modifier - the one the vanilla
                // UpdateTurboModeStats writes when Turbo is on.
                .Append(":sec").Append(gm != null && gm.SecondaryPlayer != null ? 1 : 0)
                .Append(":p1").Append(gm != null && gm.PrimaryPlayer != null
                    ? gm.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.EnemyProjectileSpeedMultiplier)
                        .ToString("0.###") : "-");
            // P5-1：每槽位的 Curse 与四人均值（`D34` 的 Mimic 输入；`*` = 该槽位当前不在场，
            // 不计入均值）。放在周期 diag 里，才能从一次实跑里读出"各端 Curse 是否真的分开"。
            sb.Append(", curse=").Append(DescribeCurseAuthority());
            sb.Append(", mimic=").Append(DescribeMimicAuthority());
            // P5-10：Magnificence 的两个分量、降级计数与同步计数（四人共享一个计数器的读数）。
            sb.Append(", mag=").Append(DescribeMagnificence());
            // P5-26：Jammed 的掷点/命中/强制/重放读数（四人 Curse 均值只算一次的缓存命中也在里面）。
            sb.Append(", jam=").Append(DescribeJammed());
            // P5-5：LotJ 的 present/探针/计数（探针把清单那条 A 级争点的实测答案带出来）。
            sb.Append(", lotj=").Append(DescribeLordOfTheJammed());
            // 清单条目：`DescribeShrines()` 此前**零调用点**（四端读不到神龛计数）；`DescribeHeartStorage()`
            // 只在事件点打印过（`EtgMultiplayerHeartStorage.cs:321/448/481`），周期行同样读不到。
            // 两者都是定长计数器（`shrine[...]` + 定长 `shrineLedger` / `heart[...]` + 定长槽位表），
            // 进周期 `[diag]` 行不会产生变长输出。
            sb.Append(", ").Append(DescribeShrines());
            sb.Append(", ").Append(DescribeHeartStorage());
            // P5-19①：地图点选传送的八个只读计数（`maptp=executed/granted/rejected/timeouts/
            // visitedRefused/staleVerdicts/requestsSent/retries`）—— 定长计数器，与上面两条同理
            // 进周期行（四端实跑要能从日志读到"已访问拒绝"与"事务放行"的次数）。
            sb.Append(", ").Append(DescribeMapTeleport());
            // P5-4：本机观测到的属性重算次数 / 其中提前触发上报的次数（离散事件 -> 立即上报）。
            sb.Append(", recalc=").Append(statRecalcObserved).Append('/').Append(statRecalcPushes);
            // P6-1：副本动画器查找次数（改前≈每帧×副本数）与 `Reinitialize()` 次数（改前同上）。
            sb.Append(", replicas=anim").Append(replicaAnimatorLookups).Append(":reinit").Append(replicaReinitializes)
                .Append(":animOn").Append(replicaAnimatorEnabled).Append(":nudge").Append(replicaFrameNudges)
                .Append(":resync").Append(replicaBodyResyncs).Append(":fauOff").Append(replicaForceUpdateCleared);
            sb.Append(", send=try" + sendAttempts + ":err" + sendErrors
                + ":notConn" + sendNotConnected + ":wouldBlk" + sendWouldBlock + ":notAttempted" + sendNotAttempted
                + ":badPkt" + sendInvalidPackets + ":drop" + sendDropped
                + ":unknown" + sendUnknownOpcodes + ":bcast" + broadcastPeerSends + "/skip" + broadcastPeerSkips
                // P3 §8.4：`untolDrop` = 本地丢掉的**不可丢**数据报（SDK 不补发），`untolEsc` = 由此
                // 触发的断开/重同步次数，`bulkPaused` = 因目标连接背压而暂停的新 Bulk 数（不是丢弃）。
                + ":untolDrop" + untoleratedDrops + "/esc" + untoleratedDropEscalations
                + ":bulkPaused" + sendBulkPaused
                // P4 §10.5：`ckptPass` = 检查点整趟交出去的次数，`ckptPassSup` = 被"SDK 会自己重传"
                // 规则抑制掉的重复整趟数（不是丢弃：数据仍在同一传输实体里）。
                + ":ckptPass" + checkpointSenderPasses + "/sup" + checkpointSenderPassSuppressed);
            // 第 24 轮（规格 B②，纯读数，一行可 grep）：`seat`=主机侧已释放的座位数（显式离开），
            // `blk`=本端离开后 `SendTo` 挡下的发送次数（证明"一切上行静默"），
            // `ign`=本端离开后丢掉的入站包数（证明不再被会话内消息驱动/拉回）。
            sb.Append(", leave=seat" + peerSeatsReleased + ":blk" + nativeLeaveSendsBlocked
                + ":ign" + nativeLeaveIgnoredPackets);
            sb.Append(", scene=" + (gm != null ? (gm.IsLoadingLevel ? "loading" : "ready") : "menu"));
            sb.Append(", local=" + (gm != null && gm.PrimaryPlayer != null
                ? "(" + lastLocalPos.x.ToString("F1") + "," + lastLocalPos.y.ToString("F1") + ")"
                  + " off=" + (gm.PrimaryPlayer.specRigidbody != null
                      ? (gm.PrimaryPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                          - (Vector2)gm.PrimaryPlayer.transform.position).ToString("F2")
                      : "-")
                : "absent"));
            sb.Append(", tp=phys" + (udpTransport == null ? 0 : udpTransport.PhysicalReceives)
                + ":defer" + (udpTransport == null ? 0 : udpTransport.DeferredDrains)
                + ":refused" + (udpTransport == null ? 0 : udpTransport.ReceivesRefusedClosed)
                // 第 16 轮：`WSAECONNRESET` 那条静默分支（会连队列里的数据报一起丢）现在有读数。
                + ":rset" + (udpTransport == null ? 0 : udpTransport.ReceivesConnectionReset)
                + ":sent" + (udpTransport == null ? 0 : udpTransport.SendsSent)
                + ":sfail" + (udpTransport == null ? 0 : udpTransport.SendsFailed)
                + ":notup" + packetsOutDroppedNoTransport);
            sb.Append(", rx=" + packetsIn + "(" + positionPacketsIn + " pos), tx=" + packetsOut);
            // V-1②：逐连接的"对端自报发送数 − 本端解出数"（钳 0）。这是内核/网络/解析前丢弃的
            // 唯一用户态口径：Windows 读不到 `SO_RCVBUF` 溢出计数，只能让对端自报。
            sb.Append(", lost=").Append(DescribeDatagramLoss());
            // V-1②：缺计数尾（旧格式 24..27 字节心跳）的**接收次数**。与 `lost=` 必须并排读：
            // `lost=0` 且有 `hbNoCount>0` 说明对端根本没在报数（旧端/旧格式），不是"零丢包"。
            sb.Append(", hbNoCount=").Append(heartbeatCountAbsent);
            LogBoth(sb.ToString());
        }

        // 第 16 轮（会话丢失定性，纯读数，不改行为）：一条连接的收发台账。环形缓冲，稳态零分配。
        private static void NotePeerTrace(Peer peer, byte type, byte channel, bool tx)
        {
            if (peer == null) return;
            int slot = peer.traceWrites % LinkTraceSize;
            peer.trace[slot].at = Time.unscaledTime;
            peer.trace[slot].type = type;
            peer.trace[slot].channel = channel;
            peer.trace[slot].tx = tx;
            peer.traceWrites++;
        }

        private static string ChannelLabel(byte channel)
        {
            switch ((ChannelId)channel)
            {
                case ChannelId.Control: return "control";
                case ChannelId.State: return "state";
                case ChannelId.Event: return "event";
                case ChannelId.Bulk: return "bulk";
            }
            return "?";
        }

        // 一条连接的最近收发记录，按时间顺序（`rx0x02/control@-1234ms`；负号 = 已经过去多久）。
        private void AppendPeerTrace(StringBuilder sb, Peer peer)
        {
            if (peer == null || peer.traceWrites == 0) { sb.Append("-"); return; }
            int count = peer.traceWrites < LinkTraceSize ? peer.traceWrites : LinkTraceSize;
            int first = peer.traceWrites - count;
            float now = Time.unscaledTime;
            for (int i = 0; i < count; i++)
            {
                LinkTraceEntry entry = peer.trace[(first + i) % LinkTraceSize];
                if (i > 0) sb.Append(',');
                sb.Append(entry.tx ? "tx" : "rx").Append("0x").Append(entry.type.ToString("X2"))
                    .Append('/').Append(ChannelLabel(entry.channel))
                    .Append('@').Append(((entry.at - now) * 1000f).ToString("0")).Append("ms");
            }
        }

        // 一个连接的存活读数（两条边都要看得见）：
        // rxMs = 距最后一次**解出**它的数据报多少 ms（= `lastRx` 倒计时换算），
        // txMs = 距最后一次**成功发给它**多少 ms，
        // sent = 本端累计发给它的数据报数，dec = 本端累计从它解出的数据报数，
        // self = 它自己心跳里自报的累计发送数（V-1②；没有基线时打 `-`）。
        // "我们一直在发、它一条都没到"（sent 涨、dec 平）与"我们根本没在发"（txMs 一直涨）
        // 在这几个读数上是两种完全不同的形状。
        private void AppendPeerLink(StringBuilder sb, PeerHandle handle, Peer peer, float now)
        {
            sb.Append("peer=").Append(handle);
            sb.Append(" slot=").Append(peer.assignedSlot);
            sb.Append(" rxMs=").Append((peer.lastRx * 1000f).ToString("0"));
            // 用户需求（2026-09-21）：这条连接测到的 RTT（心跳 ping/pong），`-1` = 还没测到。
            sb.Append(" rtt=").Append(peer.rttMs < 0f ? "-" : peer.rttMs.ToString("0"));
            sb.Append(" txMs=").Append(peer.lastTxAt < 0f ? "never"
                : ((now - peer.lastTxAt) * 1000f).ToString("0"));
            sb.Append(" sent=").Append(peer.datagramsSentTo);
            sb.Append(" dec=").Append(peer.peerDatagramsDecoded);
            sb.Append(" self=").Append(peer.hasDatagramBaseline ? peer.peerDatagramsSent.ToString() : "-");
        }

        private string DescribePeerLinks()
        {
            if (peers.Count == 0) return "-";
            modLoggingShutdownTail.peerLinkText.Length = 0;
            float now = Time.unscaledTime;
            bool first = true;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                if (!first) modLoggingShutdownTail.peerLinkText.Append(" | ");
                first = false;
                AppendPeerLink(modLoggingShutdownTail.peerLinkText, kv.Key, kv.Value, now);
            }
            return first ? "-" : modLoggingShutdownTail.peerLinkText.ToString();
        }

        // 第 16 轮：`Connection expired` 那一刻把现场固定下来（**只读**，不改控制流）。
        // 一条日志要答完三个问题：最后一条来自它的消息是什么/什么时候/哪条通道；本端最后一次发给它
        // 是什么时候；这段静默里本端 socket 的真实形状（还在不在收、有没有被拒/reset、内核里还剩多少
        // 字节、有没有源不匹配的包被丢）。第 15 轮 altboss 的线索正是在这一点上断掉的。
        private void DumpLinkLedger(Peer expiring, string reason)
        {
            float now = Time.unscaledTime;
            StringBuilder sb = new StringBuilder(640);
            sb.Append("LINK-EXPIRED reason=").Append(reason)
                .Append(" tag=").Append(tag.Length > 0 ? tag : "-")
                .Append(" link=").Append(link)
                .Append(" nowMs=").Append((now * 1000f).ToString("0"))
                .Append(" frame=").Append(Time.frameCount)
                .Append(" dtMs=").Append((Time.unscaledDeltaTime * 1000f).ToString("0.0"))
                .Append(" sinceLastRxMs=").Append((sinceLastRx * 1000f).ToString("0"));
            if (expiring != null)
            {
                sb.Append(' ');
                AppendPeerLink(sb, expiring.handle, expiring, now);
            }
            LogBoth(sb.ToString());
            sb.Length = 0;
            sb.Append("LINK-EXPIRED   local phys=").Append(udpTransport == null ? 0 : udpTransport.PhysicalReceives)
                .Append(" refused=").Append(udpTransport == null ? 0 : udpTransport.ReceivesRefusedClosed)
                .Append(" rset=").Append(udpTransport == null ? 0 : udpTransport.ReceivesConnectionReset)
                .Append(" deferred=").Append(udpTransport == null ? 0 : udpTransport.DeferredDrains)
                .Append(" sendTry=").Append(sendAttempts).Append(" sendErr=").Append(sendErrors)
                .Append(" sendNotConn=").Append(sendNotConnected).Append(" sendWouldBlk=").Append(sendWouldBlock)
                .Append(" sendNotAttempted=").Append(sendNotAttempted)
                .Append(" sendBadPkt=").Append(sendInvalidPackets).Append(" sendDrop=").Append(sendDropped)
                .Append(" sendUnknown=").Append(sendUnknownOpcodes)
                // P3 §8.4：`sendBulkPaused` = 因目标连接被 SDK 回压而暂停的新 Bulk（返回 WouldBlock，
                // 不是丢弃）；`untolDrop` = 本地丢掉的**不可丢**数据报，`untolEsc` = 由此升级的次数。
                .Append(" sendBulkPaused=").Append(sendBulkPaused)
                .Append(" untolDrop=").Append(untoleratedDrops).Append(" untolEsc=").Append(untoleratedDropEscalations)
                // P4 §10.5：检查点整趟数与被抑制的重复整趟数（Sockets + 连接健康时由 SDK 负责重传）。
                .Append(" ckptPass=").Append(checkpointSenderPasses)
                .Append(" ckptPassSuppressed=").Append(checkpointSenderPassSuppressed)
                .Append(" recvFatal=").Append(receiveFatal).Append(" recvRejected=").Append(receiveRejected)
                // §8.3：批量读的物理收包与 staging 残留分开报，二者相加才是"读进本进程"的总量。
                .Append(" recvPhys=").Append(receivePhys).Append(" recvStaged=").Append(receiveStaged)
                .Append(" recvStagedFrames=").Append(receiveStagedFrames)
                .Append(" broadcastSkip=").Append(broadcastPeerSkips)
                .Append(" notransport=").Append(packetsOutDroppedNoTransport)
                // R14：`PendingBytes` 已退出控制流契约，这里只报 UDP 的"内核还剩多少字节"。
                .Append(" pending=").Append(UsesUdpTransport && udpTransport != null
                    ? udpTransport.PendingBytes : 0)
                .Append(" srcMismatch=").Append(srcMismatch)
                // 第 16 轮：这一窗的积压/丢包形状。"先来一大波、然后彻底失聪"与"一直零丢失、
                // 到某一刻戛然而止"是两种不同的机理，这两个计数就是它们的分界线。
                .Append(" pumpOverflow=").Append(pumpOverflow)
                .Append(" pumpHardStop=").Append(pumpHardStop)
                .Append(" kernelPeak=").Append(profileQueueDepthMax)
                .Append(" deferredPeak=").Append(pumpLeftoverPeak)
                .Append(" peers=").Append(peers.Count);
            LogBoth(sb.ToString());
            sb.Length = 0;
            sb.Append("LINK-EXPIRED   trace ");
            AppendPeerTrace(sb, expiring);
            LogBoth(sb.ToString());
            LogBoth("LINK-EXPIRED   ledger " + DescribePeerLinks());
            FlushFileLog();
        }
    }
}
#endif
