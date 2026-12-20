using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgBossState = ActorPacketWire.MsgBossState;
        private const int BossRecordSize = ActorPacketWire.BossRecordSize;
        // #91：`packet[5]` 的 bit0 = 主机在本拍处于**非暂停的**原生手动镜头接管
        // （`CameraController.ManualControl`）。保留包级事实，逐Boss flags 用于表现状态。
        // 旧端不认识这一位也不会误读：`+5` 在 0x70 上原本无人读，位为 0 与旧包等价。
        private const byte BossPacketFlagHostManualCamera = 1;
        // #1531：`packet[5]` bit1 = 主机战斗期 `LockToRoom`；bit2 = 主机当前活跃 Boss 房触发了 `DraGunController.BlockPitTiles(true)`。
        private const byte BossPacketFlagHostLockToRoom = 2;
        private const byte BossPacketFlagHostPitTilesBlocked = 4;
        private const byte BossPacketFlagHostSpotlight = 8;
        private const byte BossPacketFlagHostBlankLimited = 16;
        // #93：本帧入场素材取自**替身**那一具（Dragun 族把本体 renderer 关掉、让 IntroDummy 播 intro）。
        // 替身与本体不一定同 collection（AdvancedDraGun 本体 491 帧、IntroDummy 135 帧），
        // 帧号跨 collection 没有意义 ⇒ 接收端必须知道去哪一具上取 collection。
        // bit7 标独立替身来源；bit6=64 只表示 shadow 可见，二者不能复用。
        private const byte BossIntroFlagDummySource = 128;
        private static readonly FieldInfo BossIntroRunning = AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
        private static readonly FieldInfo BossIntroPhase = AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
        private static readonly float[] bossStateFloatScratch = new float[8];
        private static readonly int[] bossStateFiniteOffsets = new int[] { 44, 48, 52, 60, 64, 68, 76, 80, 84, 88, 92, 96, 100 };
        private static readonly FieldInfo GullIntroRunning = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_isRunning");
        private static readonly FieldInfo GullIntroPhase = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_currentPhase");
        private static readonly FieldInfo GullIntroGun = AccessTools.Field(typeof(GatlingGullIntroDoer), "gunObject");
        private readonly Dictionary<int, BossFrame> bossFrames = new Dictionary<int, BossFrame>();
        private readonly Dictionary<int, BossIntroMotion> bossIntroMotions = new Dictionary<int, BossIntroMotion>();
        private readonly Dictionary<int, BossFrame> incomingBossFrames = new Dictionary<int, BossFrame>();
        private readonly Dictionary<int, tk2dSprite> bossIntroSprites = new Dictionary<int, tk2dSprite>();
        private readonly Dictionary<int, tk2dSprite> bossIntroGuns = new Dictionary<int, tk2dSprite>();
        private sealed class BossesState
        {
            public readonly Dictionary<int, ParticleSystem> bossIntroFeathers = new Dictionary<int, ParticleSystem>();
            public bool gullFeatherLogged;
            public float bossGateClosedSeconds;
            // 去抖诊断（纯计数，不改行为、不进断言）：闸门关闭帧数 与 其中真正触发释放的次数。
            // 修复前二者逐帧相等（= 频闪）；修复后 `gateRescue` 应远小于 `gateFrames`。
            public long bossGateClosedFrames, bossGateClosedRescues;
            public int bossCameraLeaseFrames;
            // Host gather caps frames at 12. The reset queue clones, and both
            // coalescing and wrapping copy the inner bytes during broadcast.
            public readonly byte[][] bossStatePackets = new byte[13][];
            public readonly List<HealthHaver> bossScratchVisible = new List<HealthHaver>();
            public readonly HashSet<int> bossScratchExtant = new HashSet<int>();
            public readonly List<int> bossScratchIntroIds = new List<int>();
            // ── #242 判据仪器（只读观测，不改任何行为）────────────────────────────
            // 客机 boss 入场流程从未执行：历史 7 个 run、22+ 条 BOSS-ANIM 采样里 intro 恒为 0，
            // 即 BeginClientBossIntro() 一次都没被调用过。唯一闸门是 TickBossSync 里那条
            // room 判据（不满足就 continue ⇒ 永不设 running ⇒ 永不进入场流程）。
            // 下面是**精确计数**（每帧每 Boss 累加，不抽样），打在 [diag] 行；
            // 日志行本身是状态翻转 + 每秒一条的有界输出，只用来定位是哪一边对不上。
            public long bossLoopFrames, bossLoopActorNull, bossLoopRoomOk, bossLoopRoomBad;
            public bool bossRoomMatchKnown, bossRoomMatchLast;
            public float bossRoomMatchLoggedAt = -100f;
            public int bossRoomMatchLogs;
            // Boss 本体动画采样点（对所有 boss 都采样；原来埋在 DrawBossIntroActors 的
            // (frame.flags & 9) != 9 早退之后，只有 Gatling Gull 会被观测到）。
            public readonly Dictionary<int, float> bossAnimSampleAt = new Dictionary<int, float>();
            public long bossAnimSamples;
            // #242：把 boss 副本从 ActorState.Inactive 推进到 Normal 的次数 / 清掉 IsGone 的次数。
            public long bossReplicaAwakened, bossReplicaGoneCleared;
            // #317：入场素材通道收据（只读计数，打在 [diag] 行；不改行为）。
            //   主机：通用素材已发帧数/已发 Boss 数（每进程每 id 最多 1 条 BOSS-INTRO-MATERIAL）、
            //         入场在跑但 sprite 缺失的记录数（纯防御路径，正常应由 :189 的 actor.sprite 过滤挡住）。
            //   客机：入场在跑但本帧无素材的帧数/已记录 Boss 数（Meduzi 专属 clip 通道属预期，每入场 1 条）。
            public long bossIntroMaterialFrames, bossIntroMaterialBosses;
            public readonly HashSet<int> bossIntroDummyMissLogged = new HashSet<int>();
            public long bossIntroMaterialUnavailableFrames, bossIntroMaterialUnavailableBosses;
            public long bossIntroNoMaterialFrames, bossIntroNoMaterialBosses;
            public float bossZoomWritten = -1f, bossZoomWrittenCurrent = -1f;
            public int bossZoomWrites;
            // 主机侧：frame.room 是从 `actor.ParentRoom.area.basePosition` 来的。若它不等于 actor 实际
            // 所在房间或主机玩家所在房间，客户端的 room 闸门就永远不开（且主机侧看不出异常）。
            public float bossHostRoomLoggedAt = -100f;
            public int bossHostRoomLogs;
            public float bossLoopLoggedAt = -100f;
            public int bossLoopLogs;
            public long bossBarNoFlag, bossBarNoHealth;
            // #621：逐帧占比。`bossBarFramesWant` = 该有血条的帧（收到过带 bit1 的 boss 帧），
            // `bossBarFramesLit` = 那一刻原生 bossController 真的亮着的帧。
            // 只看「曾经 active=1」会把闪一下就灭也算通过，这两个数才回答「是否持续可见」。
            public long bossBarFramesWant, bossBarFramesLit;
            public float bossBarHostDiagAt = -99f;
            public string bossBarDiagLast = "";
            public bool bossSavedPreventPausing;
            public bool bossCameraLeaseSavedManual;
            public bool bossHostLockToRoom;
            public bool bossHostPitTilesBlocked;
            public float bossCombatViewSavedZoom = 1f;
            public float bossCombatViewAppliedZoom = 1f;
            public bool bossCombatViewSavedLockToRoom;
            public bool bossCombatViewAppliedLockToRoom;
            public float bossSavedZoomTarget = 1f;
            public float bossSavedZoomCurrent = 1f;
            public long bossRootPinsSkipped;
            public int bossRxInvalidLogged;
            public long bossRxIntroInvalid;
            public int bossRxIntroInvalidLogged;
            public long bossSendCandidateFrames, bossSendSkipNoActor, bossSendSkipNoHealth, bossSendSkipNoBar, bossSendSkipDead, bossSendSkipNoRoom, bossSendSkipNoSprite;
            public long bossSendAcceptedTogether;
            public bool clientOldKingIntroStarted;
            public string clientOldKingIntroClip;
            public long bossBarUpdates, bossBarRegisters, bossBarDeregisters;
        }

        private readonly BossesState bossesState = new BossesState();
        // Gatling Gull's intro bursts feathers in native phase 11
        // ("awaken_feathered").  Clients replay the intro from the synced
        // animator sprite, so the sprites are right but the native burst never
        // ran there; the same prefabs are spawned when the replicated phase
        // first reaches 11.
        private const byte GullFeatherPhase = 11;
        private readonly Dictionary<int, byte> bossIntroPhaseSeen = new Dictionary<int, byte>();
        // #317 G2：按 bossId 聚合本次入场出现过的 flags 位（只读诊断，不进 wire/绘制）。
        private readonly Dictionary<int, byte> bossIntroFlagsSeen = new Dictionary<int, byte>();
        private long gullFeatherBursts;
        private long gullFeatherReplaySkips;
        private readonly HashSet<int> shownBossPortraits = new HashSet<int>();
        private float bossSendTimer;
        private uint bossSequence;
        private float bossReceivedAt = -100f;
        private bool clientBossIntro;
        // #317 G2：本机客机侧 BeginClientBossIntro 的累计次数（收据用，不做时序判断）。
        private int clientBossIntroFrames;
        // 闸门（`sessionStarted && CanCreateEnemyDummies()`）**连续**关闭的秒数，用于把“提前释放”
        // 去抖成“持续关闭才释放”（见 `TickBossSync` 开头的注释）。
        private const float BossGateClosedRescueSeconds = 3f;
        // #91：主机在战斗期用原生 `DemonWallController`/`DemonWallMovementBehavior` 锁住镜头
        // （`decompiled/DemonWallController.cs:51` 取锁、`:69-72` 的 OnDestroy 释放），客机副本
        // 不跑那条流程（`controllerSeen=true` 但 `controllerState` 恒 0=Intro，刚体不碰撞 ⇒
        // `CollideWithOthers` 永不成立）。这里镜像原生的取锁/释放语义：只在主机那一位为真时持有。
        // `bossCameraLeaseApplied` 记住本端**自己**改过这个私有标志，释放时只在仍为自己所写
        // 的值时才还回去——原生入场/死亡回放也在写它，不能覆盖别人的锁。
        private bool bossCameraLeaseApplied;
        private Vector3 bossCameraLeaseSavedPosition;
        private Vector3 bossCameraLeaseAppliedPosition;
        // 最近一包 0x70 里主机那一位的读数（包级事实，见 `BossPacketFlagHostManualCamera`）。
        // 新鲜度沿用整条 Boss 帧通道的 3s 窗口：主机停发就等于这个事实不再成立。
        private bool bossHostManualCamera;
        private bool bossHostSpotlight;
        private bool bossHostBlankLimited;
        private bool clientBossBlankLimitApplied;
        private readonly BossRoomViewLeaseCore bossRoomViewLease = new BossRoomViewLeaseCore();
        private bool bossCombatViewLeaseApplied { get { return bossRoomViewLease.CombatViewApplied; } }
        private GameObject dragunClientHeadFocus;
        private CameraController dragunClientHeadCamera;
        private int dragunClientHeadId = -1;
        private RoomHandler bossPitTilesAppliedRoom;
        // Pack both signed IDs without loss; no Unity references survive the frame.
        private static long BossBarKey(int id, int instance)
        {
            return ((long)id << 32) | unchecked((uint)instance);
        }

        private static bool SameBossBars(List<long> current, List<long> previous)
        {
            if (current.Count != previous.Count) return false;
            for (int i = 0; i < current.Count; i++)
                if (current[i] != previous[i]) return false;
            return true;
        }
        private byte[] GetBossStatePacket(int count)
        {
            byte[] packet = bossesState.bossStatePackets[count];
            if (packet == null)
                bossesState.bossStatePackets[count] = packet = new byte[12 + count * BossRecordSize];
            packet[5] = 0; // Flags are ORed; every other byte is overwritten.
            return packet;
        }

        private List<long> bossBarSignature = new List<long>(12);
        private readonly Dictionary<HealthHaver, GameUIBossHealthController> bossBarHealth = new Dictionary<HealthHaver, GameUIBossHealthController>();
        private RoomHandler bossBarRoom;
        private long bossPortraitsShown;
        // v4 F.232 诊断（有界计数，打在 [diag] 行）：Boss 帧收包 接受/过期/非法 与"根节点不再被 Boss 帧覆写"的次数。
        private long bossRxAccepted, bossRxStale, bossRxInvalid;
        // #317：入场素材字段契约违规计数（与其它坏帧分开；违规必须显式记录，见 BOSS-RX-REJECT INVALID）。
        private List<long> bossScratchSignature = new List<long>(12);
        private readonly HashSet<int> bossIntroMaterialLogged = new HashSet<int>();
        private readonly HashSet<int> bossIntroMaterialUnavailableLogged = new HashSet<int>();
        private readonly HashSet<int> bossIntroNoMaterialLogged = new HashSet<int>();
        // #332：主机 BroadcastBossState 的逐具过滤分项（只读）。广播空帧表时，靠它定位是哪一
        // 条过滤条件把那一具挡在门外——否则客机侧只能看到 loop 冻结而无法归因。
        // 通过全部过滤、真正进入帧组装的条目数（只读）。
        // 血条判据挡下的 id（每 id 只打一条，见 `BOSS-SEND-NOBAR`）。
        private readonly HashSet<int> bossSendNoBarLogged = new HashSet<int>();
        // 上一拍枚举到的 Boss 候选 id 序列（只读）。
        private readonly List<int> bossSendSeenIds = new List<int>();
        private readonly Dictionary<int, EnemyState> hostBossCandidates = new Dictionary<int, EnemyState>();
        private readonly List<BossFrame> hostBossFrames = new List<BossFrame>(12);
        private const int BossStateClearRepeats = 3;
        private int hostBossStateClearRemaining;

        private bool HasLiveBosses { get { return hostBossCandidates.Count != 0; } }

        private void TrackHostBossCandidate(int id, EnemyState state)
        {
            AIActor actor = state.actor;
            HealthHaver health = actor.healthHaver;
            if ((health != null && health.IsBoss) || HasMirroredBossChildren(actor)
                || actor.GetComponent<BashelliskHeadController>() != null || actor.GetComponent<BroController>() != null)
                TrackHostBossState(id, state);
        }

        private void TrackHostBossState(int id, EnemyState state)
        {
            if (!HasLiveBosses)
            {
                bossSendTimer = 0f;
                bossReplicaPartCadence.Reset();
            }
            hostBossCandidates[id] = state;
            UpdateHostBlankBossCapEncounter();
        }

        private void RemoveHostBossCandidate(int id)
        {
            if (!hostBossCandidates.Remove(id)) return;
            DropBossActorVisual(id);
            if (!bossChildrenRetirements.ContainsKey(id)) DropBossChildren(id, true);
            if (!HasLiveBosses) bossSendTimer = 0f;
            UpdateHostBlankBossCapEncounter();
        }

        private void ClearHostBossState()
        {
            hostBossCandidates.Clear();
            hostBossFrames.Clear();
            hostBossStateClearRemaining = 0;
            bossSendTimer = 0f;
            bossReplicaPartCadence.Reset();
        }

        private string DescribeBossRx()
        {
            return "bossRx=acc:" + bossRxAccepted + "/stale:" + bossRxStale + "/bad:" + bossRxInvalid
                + "/rootSkip:" + bossesState.bossRootPinsSkipped
                + "/gateFrames:" + bossesState.bossGateClosedFrames + "/gateRescue:" + bossesState.bossGateClosedRescues
                // #242 判据精确计数（不抽样）：boss 帧循环走到哪一步、room 判据真/假各多少帧。
                + "/loop:" + bossesState.bossLoopFrames + "/actorNull:" + bossesState.bossLoopActorNull
                + "/roomOk:" + bossesState.bossLoopRoomOk + "/roomBad:" + bossesState.bossLoopRoomBad
                + "/animSamples:" + bossesState.bossAnimSamples
                + "/awake:" + bossesState.bossReplicaAwakened + "/goneClr:" + bossesState.bossReplicaGoneCleared
                // #317：入场素材通道收据（只读；不改行为）。
                + "/introMat:" + bossesState.bossIntroMaterialFrames + "/" + bossesState.bossIntroMaterialBosses
                + "/introMatMiss:" + bossesState.bossIntroMaterialUnavailableFrames + "/" + bossesState.bossIntroMaterialUnavailableBosses
                + "/introNoMat:" + bossesState.bossIntroNoMaterialFrames + "/" + bossesState.bossIntroNoMaterialBosses
                + "/introBad:" + bossesState.bossRxIntroInvalid
                // #332：主机广播过滤分项（只读）。顺序与 :307 的筛法一致，前一项命中即计入并跳过。
                + "/sendCand:" + bossesState.bossSendCandidateFrames
                + "/sendNoActor:" + bossesState.bossSendSkipNoActor + "/sendNoHealth:" + bossesState.bossSendSkipNoHealth
                + "/sendNoBar:" + bossesState.bossSendSkipNoBar + "/sendDead:" + bossesState.bossSendSkipDead
                + "/sendNoRoom:" + bossesState.bossSendSkipNoRoom + "/sendNoSprite:" + bossesState.bossSendSkipNoSprite
                + "/sendPass:" + bossesState.bossSendAcceptedTogether;
        }

        private sealed class BossIntroMotion
        {
            private const float BlendSeconds = .1f;
            private const float MaxGapSeconds = .25f;
            private const float MaxStepSquared = 16f;
            private BossFrame target;
            private float started, zoomStart, heightStart;
            private Vector2 cameraStart, offsetStart;
            private Vector3 spriteStart;
            internal Vector2 camera, offset;
            internal Vector3 sprite;
            internal float zoom, height;

            internal void Sample(BossFrame frame, float now)
            {
                if (!ReferenceEquals(target, frame))
                {
                    bool continuous = target != null && target.id == frame.id && target.room == frame.room
                        && target.phase == frame.phase && target.hostManualCamera == frame.hostManualCamera
                        && now >= started && now - started <= MaxGapSeconds;
                    if (continuous && now - started < BlendSeconds && target.flags == frame.flags
                        && target.camera == frame.camera && target.zoomCurrent == frame.zoomCurrent
                        && target.spriteOffset == frame.spriteOffset && target.introHeight == frame.introHeight
                        && (target.introPosition - frame.introPosition).sqrMagnitude == 0f)
                    {
                        target = frame;
                        Evaluate(now);
                        return;
                    }
                    if (continuous) Evaluate(now);
                    bool pan = continuous && (frame.camera - camera).sqrMagnitude <= MaxStepSquared;
                    cameraStart = pan ? camera : frame.camera;
                    zoomStart = pan ? zoom : frame.zoomCurrent;
                    offsetStart = continuous && (frame.spriteOffset - offset).sqrMagnitude <= MaxStepSquared
                        ? offset : frame.spriteOffset;
                    bool move = continuous && ((target.flags ^ frame.flags) & (8 | 16 | BossIntroFlagDummySource)) == 0
                        && (frame.introPosition - sprite).sqrMagnitude <= MaxStepSquared;
                    spriteStart = move ? sprite : frame.introPosition;
                    heightStart = move ? height : frame.introHeight;
                    started = now;
                    target = frame;
                }
                Evaluate(now);
            }

            private void Evaluate(float now)
            {
                float progress = Mathf.Clamp01((now - started) / BlendSeconds);
                camera = Vector2.Lerp(cameraStart, target.camera, progress);
                zoom = Mathf.Lerp(zoomStart, target.zoomCurrent, progress);
                offset = Vector2.Lerp(offsetStart, target.spriteOffset, progress);
                sprite = Vector3.Lerp(spriteStart, target.introPosition, progress);
                height = Mathf.Lerp(heightStart, target.introHeight, progress);
            }
        }

        private sealed class BossFrame
        {
            public int id;
            public byte flags;
            public byte phase;
            public byte gullExecutedPhase;
            public IntVector2 room;
            public float health;
            public float maximum;
            public Vector2 camera;
            public float height;
            public float scale;
            public Vector2 spriteOffset;
            public int introSprite;
            public Vector3 introPosition;
            public int gunSprite;
            public float introHeight;
            public Vector2 shadowPosition;
            public int shadowSprite;
            public float shadowHeight;
            // 演出期镜头缩放（用户 2026-09-22 报"四个画面不同步、左上角的 Boss 明显不一样"）：
            // 原生 `CameraController.OverrideZoomScale/CurrentZoomScale` 会被 Boss 演出改（很多入场
            // 会推近镜头）。客户端此前只跟了**机位**（`OverridePosition`）没跟**缩放** ⇒ 主机画面
            // 是推近的、客户端还是全屋远景，同一具 Boss 在四窗里大小/像素质感都不一样。
            // 两个值都发：目标值让客户端的原生插值有终点，当前值让画面**逐帧**对齐（演出只有几秒，
            // 靠插值追会有明显滞后）。
            public float zoomTarget;
            public float zoomCurrent;
            // #91：本包 `+5` 的 bit0——主机这一拍处于原生手动镜头接管
            // （`CameraController.ManualControl`）。包级事实，同包内每条记录同值。
            public bool hostManualCamera;
            // Boss 本体的 `sprite.color`（RGBA）。原生入场会把 Boss 从暗色**淡入**到常色；复制体不跑
            // 原生演出 ⇒ 颜色停在初始值（实测：主机 Boss 亮、客户端 Boss 暗）。逐帧镜像即同色。
            public Color color;
        }

        // ── #317：客机入场回放素材（纯函数，无 Unity 类型；离线单测直接抽取本块）──────────
        // 这里只做「这一帧该发/该画什么」的判定，不做任何写入；Unity 侧读数由调用方作为入参传进来。
        // 保持纯函数是为了能用合成输入离线覆盖：有 sprite⇒真值、无 sprite⇒必须显式记录（负控）。
        private struct BossIntroMaterialSelection
        {
            public bool active;
            public bool recordMissing;
            public int introSprite;
            public float x;
            public float y;
            public float z;
            public float introHeight;
            public bool visible;
            public int gunSprite;
            public byte flags;
        }

        // #317：客机绘制决策（纯函数，无 Unity 类型）。bit0=入场在跑、bit3=本帧有可回放素材。
        private struct BossIntroDrawState
        {
            public bool draw;
            public bool recordMissing;
        }

        // #317：入场素材字段的 wire 契约（sisyphus 2026-10-25 裁定的精确组合 + Gull legacy 白名单）：
        //   ① bit0=1 && bit3=1 ⇒ introSprite >= 0
        //   ② bit5=1 ⇒ gunSprite >= 0
        //   ③ bit3=0 ⇒ introSprite ∈ {-1, 0}（0 = Gull legacy 默认值，-1 = 通用「无素材」）
        //   ④ bit5=0 ⇒ gunSprite ∈ {-1, 0}（同上）
        // ③④ 拒绝「没置位却带真值」（> 0）与 < -1 的非法值；Gull 收尾帧 bit0=0/bit3=1/introSprite=0
        // 与 bit0=0/bit3=1/introSprite=-1 都必须继续被接受（否则 Gull 收尾后整包被拒，血条与帧同步全断）。
        private static bool BossIntroFieldsValid(byte flags, int introSprite, int gunSprite)
        {
            bool running = (flags & 1) != 0;
            bool material = (flags & 8) != 0;
            bool gun = (flags & 32) != 0;
            if (introSprite < -1 || gunSprite < -1) return false;
            if (material)
            {
                if (running && introSprite < 0) return false;
            }
            else if (introSprite > 0) return false;
            if (gun)
            {
                if (gunSprite < 0) return false;
            }
            else if (gunSprite > 0) return false;
            return true;
        }

        // #317：非 Gull/非 Meduzi 的入场素材选择。
        // dedicatedChannel=true 表示该 Boss 已有客机专属回放通道（Gull 的 gullAnimator / Meduzi 的 authored clip），
        // 通用通道不得抢素材；accessoryConfirmed 只有能确证「是该 Boss 入场正在画的附属 sprite」时才允许发枪/附属
        // （本票对所有非 Gull Boss 恒 false：aiShooter.CurrentGun 只能证明"装备的枪"，不能证明"入场正在画的附属"）。
        private static BossIntroMaterialSelection SelectBossIntroMaterial(bool running, bool dedicatedChannel,
            bool spriteAvailable, int spriteId, float x, float y, float z, float height, bool spriteVisible,
            bool accessoryConfirmed, int accessorySpriteId, bool accessoryVisible)
        {
            BossIntroMaterialSelection selection = new BossIntroMaterialSelection();
            selection.introSprite = -1;
            selection.gunSprite = -1;
            if (!running || dedicatedChannel) return selection;
            if (!spriteAvailable)
            {
                // 负控：入场在跑却没有素材 ⇒ 调用方必须显式记录；不得静默跳过，也不得只发 -1 不记。
                selection.recordMissing = true;
                return selection;
            }
            selection.active = true;
            selection.introSprite = spriteId;
            selection.x = x;
            selection.y = y;
            selection.z = z;
            selection.introHeight = height;
            selection.visible = spriteVisible;
            selection.flags = 8;
            if (spriteVisible) selection.flags |= 16;
            if (accessoryConfirmed && accessoryVisible)
            {
                selection.gunSprite = accessorySpriteId;
                selection.flags |= 32;
            }
            return selection;
        }

        // #317：客机绘制决策。bit0=入场在跑、bit3=本帧有素材；只有两者同时成立才建/画替身。
        // 入场在跑却没有素材（例如 Meduzi 的专属 clip 通道）必须显式记录，不能静默 return。
        // #93：入场替身的查找。Dragun 族关掉本体 renderer、改让子节点上的替身播 intro
        // （decompiled/DraGunIntroDoer.cs:58/:88、AdvancedDraGunIntroDoer.cs:55/:41-43）。
        // 判据就三条：**animator 在播、renderer 亮着、不是本体**。
        // **不能**要求与本体同 collection：普通体的 IntroDummy 与本体共用 `Boss_DraGun_Collection`，
        // 而高级体替身用的是 `Boss_DraGun_Gold_Collection`（运行时读数：
        // sameCol=none、playing=IntroDummy/on=1、lit=IntroDummy/diffCol）。
        // 替身自己就是那一帧的正确来源——帧号与 collection 都取自它，客机按 bit7 从替身取 collection。
        private static tk2dBaseSprite FindPlayingIntroSprite(AIActor actor, tk2dBaseSprite body)
        {
            if (actor == null || body == null) return null;
            tk2dSpriteAnimator[] animators = actor.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                tk2dSpriteAnimator animator = animators[i];
                if (animator == null || !animator.enabled) continue;
                if (animator.CurrentClip == null) continue;
                tk2dBaseSprite candidate = animator.Sprite;
                if (candidate == null || ReferenceEquals(candidate, body)) continue;
                if (candidate.Collection == null) continue;
                if (candidate.renderer == null || !candidate.renderer.enabled) continue;
                return candidate;
            }
            return null;
        }

        // #93：客机侧替身查找。复制体由同一 prefab 实例化，所以**它自己的子树里就带着**同一个替身
        // 节点、同一个 collection。主机置 bit7 时明确「这帧素材来自独立替身」。
        // 现有按帧号容量的查找仍可能歧义，资源精确映射留 #923 后续，不取消已有回放能力。
        // 按「与主机同一判定」挑：**displaying（动画器在播且 renderer 亮）的非本体 sprite**。
        // 复制体的动画器是冻结的，所以退化到「collection 能容纳该帧号」作为兜底。
        private static tk2dBaseSprite FindReplicaIntroSprite(AIActor actor, int spriteId)
        {
            if (actor == null || actor.sprite == null) return null;
            if (actor.GetComponent<DraGunIntroDoer>() != null || actor.GetComponent<AdvancedDraGunIntroDoer>() != null)
            {
                Transform intro = actor.transform.Find("IntroDummy");
                if (intro != null)
                {
                    tk2dBaseSprite source = intro.GetComponent<tk2dBaseSprite>();
                    if (source != null && source.Collection != null && spriteId >= 0
                        && spriteId < source.Collection.spriteDefinitions.Length) return source;
                }
            }
            tk2dBaseSprite[] sprites = actor.GetComponentsInChildren<tk2dBaseSprite>(true);
            for (int i = 0; i < sprites.Length; i++)
            {
                tk2dBaseSprite candidate = sprites[i];
                if (candidate == null || ReferenceEquals(candidate, actor.sprite)) continue;
                if (candidate.Collection == null) continue;
                if (spriteId < 0 || spriteId >= candidate.Collection.spriteDefinitions.Length) continue;
                return candidate;
            }
            return null;
        }

        private static BossIntroDrawState SelectBossIntroDrawState(byte flags, bool sourceOwned = false)
        {
            BossIntroDrawState state = new BossIntroDrawState();
            bool running = (flags & 1) != 0;
            bool material = (flags & 8) != 0;
            state.draw = running && material;
            state.recordMissing = running && !material && !sourceOwned;
            return state;
        }

        private PortraitSlideSettings BossPortraitSettings(AIActor actor, RoomHandler room)
        {
            if (actor == null) return null;
            GenericIntroDoer generic = actor.GetComponent<GenericIntroDoer>();
            if (generic != null) return generic.SkipBossCard ? null : generic.portraitSlideSettings;
            GatlingGullIntroDoer gull = actor.GetComponent<GatlingGullIntroDoer>();
            if (gull != null) return gull.portraitSlideSettings;
            BossAssembly gate = GetBossAssembly(room);
            if (gate == null || gate.phase != 2) return null;
            generic = gate.selectedIntro as GenericIntroDoer;
            if (generic == null)
            {
                generic = FindRoomBossPresentationIntro(room);
                gate.selectedIntro = generic;
            }
            return generic != null && BossIntroRoom(generic) == room && !generic.SkipBossCard
                ? generic.portraitSlideSettings : null;
        }

        private string BossHealthBarName(HealthHaver health, RoomHandler room)
        {
            if (health == null || health.aiActor == null) return null;
            AIActor actor = health.aiActor;
            // Statues skip AIActor.OnEngaged and set a collective title in EndIntro.
            if (actor.GetComponent<BossStatueController>() != null)
            {
                BossAssembly gate = GetBossAssembly(room);
                if (gate != null && gate.phase == 2)
                {
                    GenericIntroDoer intro = BossStateIntro(actor, gate) as GenericIntroDoer;
                    if (intro == null) intro = FindRoomBossPresentationIntro(room);
                    if (intro != null && intro.portraitSlideSettings != null)
                        return StringTableManager.GetEnemiesString(intro.portraitSlideSettings.bossNameString);
                }
            }
            return !string.IsNullOrEmpty(health.overrideBossName)
                ? StringTableManager.GetEnemiesString(health.overrideBossName)
                : actor.GetActorName();
        }

        private static GameUIBossHealthController BossController(HealthHaver health)
        {
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null) return null;
            return health.UsesVerticalBossBar ? ui.bossControllerSide
                : health.UsesSecondaryBossBar ? ui.bossController2 : ui.bossController;
        }

        // 主机最近 3s 的帧里是否还有 bit0（入场中）。不能用"帧还新鲜"代替：主机入场结束后
        // 仍会广播 flags=14（bit0=0）的帧，只看新鲜度会让客机永远停在这个早退分支里。
        private bool HostBossIntroStillRunning()
        {
            if (Time.unscaledTime - bossReceivedAt > 3f) return false;
            foreach (BossFrame frame in bossFrames.Values)
                if ((frame.flags & 1) != 0) return true;
            return false;
        }

        private void BroadcastBossState()
        {
            bool live = HasLiveBosses;
            if (!live && hostBossStateClearRemaining == 0) return;
            List<BossFrame> frames = hostBossFrames;
            frames.Clear();
            bool anyHostSpotlight = false;
            if (live) CollectHostBossFrames(frames, out anyHostSpotlight);
            if (SendHostBossState(frames, anyHostSpotlight))
                hostBossStateClearRemaining = live ? BossStateClearRepeats : hostBossStateClearRemaining - 1;
            frames.Clear();
        }

        private void CollectHostBossFrames(List<BossFrame> frames, out bool anyHostSpotlight)
        {
            // 只读：这一拍实际枚举到的 id 集合。与上一拍不同才打一条——上面那些分项计数只能
            // 说明「挡掉了多少」，读不出「表里到底有谁」。R2 的子弹王既不通过也不被挡，唯一
            // 能把这件事讲清的就是这份名单本身。稳态只做一次列表比对，不分配。
            bool changed = verboseLogs && bossSendSeenIds.Count != hostBossCandidates.Count;
            if (verboseLogs && !changed)
            {
                int at = 0;
                foreach (int key in hostBossCandidates.Keys)
                    if (bossSendSeenIds[at++] != key) { changed = true; break; }
            }
            if (changed)
            {
                bossSendSeenIds.Clear();
                StringBuilder detail = new StringBuilder();
                foreach (KeyValuePair<int, EnemyState> e in hostBossCandidates)
                {
                    bossSendSeenIds.Add(e.Key);
                    AIActor a = e.Value != null ? e.Value.actor : null;
                    detail.Append(" id=").Append(e.Key).Append(':');
                    if (a == null) { detail.Append("actor=null"); continue; }
                    detail.Append("bar=").Append(a.healthHaver != null ? a.healthHaver.bossHealthBar.ToString() : "noHH")
                        .Append("/dead=").Append(a.healthHaver != null && a.healthHaver.IsDead ? 1 : 0)
                        .Append("/guid=").Append(String.IsNullOrEmpty(e.Value.guid) ? "-" : e.Value.guid)
                        .Append("/boss=").Append(a.GetActorName());
                }
                LogBoth("BOSS-SEND-SET n=" + hostBossCandidates.Count + detail);
            }
            anyHostSpotlight = false;
            foreach (KeyValuePair<int, EnemyState> entry in hostBossCandidates)
            {
                AIActor actor = entry.Value.actor;
                // 只读计数：主机侧「这一具为什么没被播出去」的分项。没有它，主机只发空帧表时
                // 客机侧只能看到 loop 冻结，无法区分是没生成、没过滤还是没广播。
                bossesState.bossSendCandidateFrames++;
                if (actor == null) { bossesState.bossSendSkipNoActor++; continue; }
                if (actor.healthHaver == null) { bossesState.bossSendSkipNoHealth++; continue; }
                if (!actor.healthHaver.HasHealthBar)
                {
                    bossesState.bossSendSkipNoBar++;
                    // 每个 Boss 候选首次被血条判据挡下时打一条，带原生枚举值与身份。
                    if (verboseLogs && bossSendNoBarLogged.Add(entry.Key))
                        LogBoth("BOSS-SEND-NOBAR id=" + entry.Key + " bar=" + actor.healthHaver.bossHealthBar
                            + " guid=" + (String.IsNullOrEmpty(entry.Value.guid) ? "-" : entry.Value.guid)
                            + " boss=" + actor.GetActorName());
                    continue;
                }
                if (actor.healthHaver.IsDead) { bossesState.bossSendSkipDead++; continue; }
                if (actor.ParentRoom == null) { bossesState.bossSendSkipNoRoom++; continue; }
                if (actor.sprite == null) { bossesState.bossSendSkipNoSprite++; continue; }
                // 通过全部过滤、真正进入帧组装的条目数。与 `sendCand` 的差额就是"这一拍被挡掉多少"，
                // 单独记它是因为 noBar 占绝大多数时，单看分项读不出「Boss 那一具到底过没过」。
                bossesState.bossSendAcceptedTogether++;
                RevealGuideCombatActor(actor);
                BossAssembly assembly;
                bossAssemblies.TryGetValue(NetworkRoomKey(actor.ParentRoom.area.basePosition), out assembly);
                GenericIntroDoer intro = BossStateIntro(actor, assembly);
                GatlingGullIntroDoer gull = actor.GetComponent<GatlingGullIntroDoer>();
                bool running = intro != null ? (bool)BossIntroRunning.GetValue(intro)
                    : gull != null && (bool)GullIntroRunning.GetValue(gull);
                GameUIBossHealthController ui = BossController(actor.healthHaver);
                BossFrame frame = new BossFrame();
                // #317 E1：先落 wire 契约「没有素材时这两个字段必须是 -1」；
                // Gull 专属块/通用素材块只在确有素材时覆盖它们。
                frame.introSprite = -1;
                frame.gunSprite = -1;
                frame.id = entry.Key;
                // #621 修复：这里原来还要求 `actor.HasBeenEngaged`。原版**没有**这个条件——
                // `AIActor.OnEngaged()`（`decompiled/AIActor.cs:2512-2520`）在 boss 入场时
                // 就按 `healthHaver.IsBoss && healthHaver.HasHealthBar` 注册血条，
                // 随后原生 `LateUpdate` 立刻把 `m_barsActive[0]` 点亮；
                // `HasBeenEngaged` 只在 `Damaged()`（`:3227-3231`）里置位，是「挨过打」的标记，
                // 与「血条该不该显示」无关。
                // 产品把它当成血条开关的后果：boss 入场到第一次挨打之间，
                // 客机收到的帧 bit1 恒 0（w9/w10 实测 skipNoFlag≈3093），血条不亮。
                bool bossBarActive = (ui != null && ui.IsActive) || hostRemoteBossBars.Contains(entry.Key);
                bool bodyRendererEnabled = actor.sprite.renderer != null && actor.sprite.renderer.enabled;
                frame.flags = (byte)((running ? 1 : 0)
                    | (bossBarActive ? 2 : 0)
                    | (bodyRendererEnabled ? 4 : 0) | (gull != null ? 8 : 0));
                // #621：bit1 是三个条件的合取，客机血条只看得到结果。分开记，
                // 才能回答「主机自己那一条血条到底亮没亮、为什么没亮」。
                if (verboseLogs && Time.unscaledTime - bossesState.bossBarHostDiagAt >= 5f)
                {
                    bossesState.bossBarHostDiagAt = Time.unscaledTime;
                    LogBoth("BOSS-BAR-HOST id=" + entry.Key
                        + " ui=" + (ui != null ? 1 : 0)
                        + " active=" + (ui != null && ui.IsActive ? 1 : 0)
                        + " engaged=" + (actor.HasBeenEngaged ? 1 : 0)
                        + " bar=" + (actor.healthHaver != null ? actor.healthHaver.bossHealthBar.ToString() : "noHH")
                        + " hp=" + actor.healthHaver.GetCurrentHealth().ToString("F1") + "/"
                        + actor.healthHaver.GetMaxHealth().ToString("F1"));
                }
                frame.phase = intro != null ? (byte)Convert.ToInt32(BossIntroPhase.GetValue(intro))
                    : gull != null ? (byte)(int)GullIntroPhase.GetValue(gull) : (byte)0;
                if (gull != null && running && IsGullIntroActor(actor)) gullDispatchedPhases.TryGetValue(gull, out frame.gullExecutedPhase);
                frame.room = actor.ParentRoom.area.basePosition;
                // #242：客机侧的 room 判据（TickBossSync）就是拿这个值与客机玩家所在房间比较。
                // 先把**主机自己**的三个值打出来：ParentRoom（发出去的）、actor 实际所在房间、
                // 主机玩家所在房间。三者不一致就说明 frame.room 本身不是战斗房间，客户端永远等不到闸门。
                ReportBossHostRoom(actor, frame);
                // #242：主机侧同窗口采样。此前 BOSS-ANIM 只在客机 TickBossSync 里打，全库 17 份
                // 含该行的 player.log 全在 native/B/，于是"客机画得对不对"没有主机参照。这里在
                // 广播帧的同一处、对同一个 actor 每秒采一次，字段与客机相同（id/flags/clip/sprite）。
                BossAnimSample(frame, actor, entry.Value);
                frame.health = actor.healthHaver.GetCurrentHealth();
                frame.maximum = actor.healthHaver.GetMaxHealth();
                frame.camera = GameManager.Instance.MainCameraController.transform.position;
                // 演出期镜头缩放（相对主机外部缩放基准归一化，避免主机缩放 Mod 污染客机）。
                frame.zoomTarget = NormalizeHostZoom(GameManager.Instance.MainCameraController.OverrideZoomScale);
                frame.zoomCurrent = NormalizeHostZoom(GameManager.Instance.MainCameraController.CurrentZoomScale);
                frame.height = actor.sprite.HeightOffGround;
                frame.scale = actor.transform.localScale.y;
                frame.spriteOffset = actor.sprite.transform.localPosition;
                frame.color = actor.sprite.color;
                BroadcastMeduziVisual(frame.id, actor);
                // #317 v3：Gull 运行中若取不到 gullAnimator，也要用自身 actor.sprite 进入通用素材通道；
                // 两个局部量只用于 Gull legacy 还原，避免把兜底素材又清回 0。
                bool gullIntroFilled = gull != null && gull.gullAnimator != null;
                bool genericMaterialFilled = false;
                if (gull != null && gull.gullAnimator != null)
                {
                    tk2dBaseSprite sprite = gull.gullAnimator.Sprite;
                    frame.introSprite = sprite.spriteId;
                    frame.introPosition = sprite.transform.position;
                    frame.introHeight = sprite.HeightOffGround;
                    if (sprite.renderer.enabled) frame.flags |= 16;
                    GameObject gun = (GameObject)GullIntroGun.GetValue(gull);
                    tk2dSprite gunSprite = gun != null ? gun.GetComponent<tk2dSprite>() : null;
                    if (gunSprite != null && gunSprite.renderer.enabled)
                    {
                        frame.flags |= 32;
                        frame.gunSprite = gunSprite.spriteId;
                    }
                }
                // #317 E2：通用入场素材。Gull 专属块（上面）与 Meduzi 专属 clip 通道保持原样；
                // 其余 Boss 在入场期间用**它自己的** actor.sprite 采样，绝不复用 Gull 的 animator。
                // v3：Gull 运行中取不到专属素材时也走本块（用自身 sprite），使 Gull 自己先通。
                // 非 Gull 的枪/附属 sprite 没有可确证的谓词 ⇒ gunSprite=-1、bit5=0（客户端不建/不画枪）。
                if (running && !gullIntroFilled && actor.GetComponent<MeduziIntroDoer>() == null)
                {
                    // #93：Dragun 族的入场 doer 会把本体 renderer 关掉、改让一个**同 collection 的替身**
                    // 播 intro（decompiled/DraGunIntroDoer.cs:58 关本体、:88 `m_introDummy.Play("intro")`；
                    // AdvancedDraGunIntroDoer.cs:55 同理，替身是 `IntroDummy`）。
                    // 直接采 `actor.sprite` 会拿到「正在播动画但 renderer 已关」的那一具 ⇒ 永远 visible=0，
                    // 客机把替身 renderer 也关着，于是入场替身从未被看见。
                    // 替身与本体**共用同一个 collection**（UnityPy 直读 enemies_base_001：本体 sprite 与
                    // IntroDummy 的 tk2dSprite 都指向 8797435810921243989），所以客机仍用本体 collection
                    // 克隆、只是把帧号与可见性取自真正在播的那一具。
                    tk2dBaseSprite introSource = actor.sprite;
                    bool dummySource = false;
                    if (introSource != null && introSource.renderer != null && !introSource.renderer.enabled)
                    {
                        tk2dBaseSprite dummy = FindPlayingIntroSprite(actor, introSource);
                        if (dummy != null) { introSource = dummy; dummySource = true; }
                    }
                    // 本体由身体通道拥有；已映射的子件（含龙族 Dummy）也不再另画一份。
                    bool sourceOwned = gull == null && ReferenceEquals(introSource, actor.sprite);
                    if (!sourceOwned && HasMirroredBossChildren(actor))
                        foreach (BossChildView part in GetBossChildren(frame.id, actor).parts.Values)
                            if (ReferenceEquals(part.source, introSource)) { sourceOwned = true; break; }
                    BossIntroMaterialSelection material = SelectBossIntroMaterial(true, sourceOwned,
                        introSource != null, introSource != null ? introSource.spriteId : -1,
                        introSource != null ? introSource.transform.position.x : 0f,
                        introSource != null ? introSource.transform.position.y : 0f,
                        introSource != null ? introSource.transform.position.z : 0f,
                        introSource != null ? introSource.HeightOffGround : 0f,
                        introSource != null && introSource.renderer != null && introSource.renderer.enabled,
                        false, -1, false);
                    frame.flags |= material.flags;
                    if (gull != null && !material.active) frame.flags &= unchecked((byte)~8);
                    if (dummySource && material.active) frame.flags |= BossIntroFlagDummySource;
                    // #93 诊断：本体关着却没找到替身时打一次，说明是「找不到」而不是「没置位」。
                    if (!dummySource && introSource != null && introSource.renderer != null
                        && !introSource.renderer.enabled && bossesState.bossIntroDummyMissLogged.Add(frame.id))
                    {
                        // 找出"最接近"的候选：同 collection、或在播、或亮着的，各报一个，用来分辨
                        // 是「没有替身」还是「替身存在但条件没满足」。
                        tk2dSpriteAnimator[] all = actor.GetComponentsInChildren<tk2dSpriteAnimator>(true);
                        string sameCollection = "none", playing = "none", lit = "none";
                        for (int i = 0; i < all.Length; i++)
                        {
                            tk2dSpriteAnimator a = all[i];
                            if (a == null || a.Sprite == null || ReferenceEquals(a.Sprite, introSource)) continue;
                            bool en = a.Sprite.renderer != null && a.Sprite.renderer.enabled;
                            bool clip = a.CurrentClip != null;
                            bool same = a.Sprite.Collection == introSource.Collection;
                            if (same && sameCollection == "none") sameCollection = a.gameObject.name + "/on=" + (en ? 1 : 0);
                            if (clip && playing == "none") playing = a.gameObject.name + "/on=" + (en ? 1 : 0);
                            if (en && lit == "none") lit = a.gameObject.name + "/" + (same ? "sameCol" : "diffCol");
                        }
                        LogBoth("BOSS-INTRO-NODUMMY id=" + frame.id + " bodyCollection="
                            + (introSource.Collection != null ? introSource.Collection.name : "null")
                            + " animators=" + all.Length + " sameCol=" + sameCollection
                            + " playing=" + playing + " lit=" + lit);
                    }
                    frame.introSprite = material.introSprite;
                    frame.introPosition = new Vector3(material.x, material.y, material.z);
                    frame.introHeight = material.introHeight;
                    frame.gunSprite = material.gunSprite;
                    genericMaterialFilled = material.active;
                    if (material.active) RecordBossIntroMaterialSent(frame, actor);
                    else if (material.recordMissing)
                    {
                        // v3：Gull 的 bit3 由冻结项 `gull != null` 预置；无素材时必须清掉，
                        // 否则 `bit0=1&bit3=1&intro=-1` 会被接收侧 ① 拒收。
                        if (gull != null) frame.flags &= unchecked((byte)~8);
                        RecordBossIntroMaterialUnavailable(frame);
                    }
                }
                // #317 E1b（Gull legacy 还原）：专属块/通用块都没填时恢复 base 默认 0 ⇒ Gull 的 wire 不变；
                // 通用块已填的自有素材不会被清回 0（情形 A 的关键）。
                if (gull != null)
                {
                    if (!gullIntroFilled && !genericMaterialFilled && frame.introSprite < 0) frame.introSprite = 0;
                    if ((frame.flags & 32) == 0) frame.gunSprite = 0;
                }
                tk2dSprite shadow = actor.ShadowObject != null ? actor.ShadowObject.GetComponent<tk2dSprite>() : null;
                if (shadow != null)
                {
                    frame.shadowPosition = shadow.transform.position;
                    frame.shadowSprite = shadow.spriteId;
                    frame.shadowHeight = shadow.HeightOffGround;
                    if (shadow.renderer != null && shadow.renderer.enabled) frame.flags |= 64;
                }
                if (!running)
                {
                    DraGunController dragun = actor.GetComponent<DraGunController>();
                    if (dragun != null && dragun.SpotlightEnabled)
                    {
                        anyHostSpotlight = true;
                        frame.introPosition = new Vector3(dragun.SpotlightPos.x, dragun.SpotlightPos.y, dragun.SpotlightShrink);
                    }
                }
                frames.Add(frame);
                if (frames.Count == 12) break;
            }
        }

        private bool SendHostBossState(List<BossFrame> frames, bool anyHostSpotlight)
        {
            byte[] packet = GetBossStatePacket(frames.Count);
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgBossState;
            // #91：主机这一拍是否处于原生手动镜头接管。暂停也会置 `ManualControl`
            // （`decompiled/GameManager.cs:2269` 在 `!ManualControl` 时抢锁且不归还），
            // 而那是**本端**的 UI 状态，不该传到客机去锁别人的镜头 ⇒ 暂停时这一位恒 0。
            if (GameManager.HasInstance && !GameManager.Instance.IsPaused
                && GameManager.Instance.MainCameraController != null
                && IsHostInAnyFrameRoom(frames))
            {
                CameraController cam = GameManager.Instance.MainCameraController;
                if (cam.ManualControl) packet[5] |= BossPacketFlagHostManualCamera;
                if (cam.LockToRoom) packet[5] |= BossPacketFlagHostLockToRoom;
            }
            if (anyHostSpotlight) packet[5] |= BossPacketFlagHostSpotlight;
            if (SilencerInstance.s_MaxRadiusLimiter.HasValue && SilencerInstance.s_MaxRadiusLimiter.Value > 0f)
                packet[5] |= BossPacketFlagHostBlankLimited;
            if (bossRoomViewLease.PitTilesBlocked)
            {
                for (int i = 0; i < frames.Count; i++)
                {
                    if (frames[i].room == bossRoomViewLease.PitTilesRoom)
                    {
                        packet[5] |= BossPacketFlagHostPitTilesBlocked;
                        break;
                    }
                }
            }
            packet[6] = (byte)frames.Count;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, ++bossSequence);
            for (int i = 0; i < frames.Count; i++)
            {
                BossFrame frame = frames[i];
                int offset = 12 + i * BossRecordSize;
                ProjectileWire.WriteUInt16(packet, offset, (ushort)frame.id);
                packet[offset + 2] = frame.flags;
                packet[offset + 3] = (byte)(frame.phase | (frame.gullExecutedPhase << 4));
                ProjectileWire.WriteUInt16(packet, offset + 4, unchecked((ushort)frame.room.x));
                ProjectileWire.WriteUInt16(packet, offset + 6, unchecked((ushort)frame.room.y));
                ProjectileWire.WriteSingle(packet, offset + 8, frame.health);
                ProjectileWire.WriteSingle(packet, offset + 12, frame.maximum);
                ProjectileWire.WriteSingle(packet, offset + 16, frame.camera.x);
                ProjectileWire.WriteSingle(packet, offset + 20, frame.camera.y);
                ProjectileWire.WriteSingle(packet, offset + 24, frame.height);
                ProjectileWire.WriteSingle(packet, offset + 28, frame.scale);
                ProjectileWire.WriteSingle(packet, offset + 32, frame.spriteOffset.x);
                ProjectileWire.WriteSingle(packet, offset + 36, frame.spriteOffset.y);
                ProjectileWire.WriteUInt32(packet, offset + 40, unchecked((uint)frame.introSprite));
                ProjectileWire.WriteSingle(packet, offset + 44, frame.introPosition.x);
                ProjectileWire.WriteSingle(packet, offset + 48, frame.introPosition.y);
                ProjectileWire.WriteSingle(packet, offset + 52, frame.introPosition.z);
                ProjectileWire.WriteUInt32(packet, offset + 56, unchecked((uint)frame.gunSprite));
                ProjectileWire.WriteSingle(packet, offset + 60, frame.introHeight);
                ProjectileWire.WriteSingle(packet, offset + 64, frame.shadowPosition.x);
                ProjectileWire.WriteSingle(packet, offset + 68, frame.shadowPosition.y);
                ProjectileWire.WriteUInt32(packet, offset + 72, unchecked((uint)frame.shadowSprite));
                ProjectileWire.WriteSingle(packet, offset + 76, frame.shadowHeight);
                ProjectileWire.WriteSingle(packet, offset + 80, frame.zoomTarget);
                ProjectileWire.WriteSingle(packet, offset + 84, frame.zoomCurrent);
                ProjectileWire.WriteSingle(packet, offset + 88, frame.color.r);
                ProjectileWire.WriteSingle(packet, offset + 92, frame.color.g);
                ProjectileWire.WriteSingle(packet, offset + 96, frame.color.b);
                ProjectileWire.WriteSingle(packet, offset + 100, frame.color.a);
            }
            return BroadcastWorldPacket(packet);
        }

        private void HandleBossState(byte[] packet)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (sequence == 0 || unchecked((int)(sequence - bossSequence)) <= 0) { bossRxStale++; return; }
            bool hostManualCamera = (packet[5] & BossPacketFlagHostManualCamera) != 0;
            bool hostLockToRoom = (packet[5] & BossPacketFlagHostLockToRoom) != 0;
            bool hostPitTilesBlocked = (packet[5] & BossPacketFlagHostPitTilesBlocked) != 0;
            bool hostSpotlight = (packet[5] & BossPacketFlagHostSpotlight) != 0;
            bool hostBlankLimited = (packet[5] & BossPacketFlagHostBlankLimited) != 0;
            // Rejected packets can leave a partial batch; only publish after full validation.
            Dictionary<int, BossFrame> incoming = incomingBossFrames;
            incoming.Clear();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = 12 + i * BossRecordSize;
                BossFrame frame = new BossFrame();
                frame.id = BitConverter.ToUInt16(packet, offset);
                frame.flags = packet[offset + 2];
                frame.phase = packet[offset + 3];
                if (frame.phase > 15 && (frame.flags & 9) == 9)
                {
                    EnemyState owner;
                    if (!enemyStates.TryGetValue(frame.id, out owner)) continue;
                    if (string.Equals(owner.guid, GullEnemyGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        frame.gullExecutedPhase = (byte)(frame.phase >> 4);
                        frame.phase &= 15;
                    }
                }
                frame.hostManualCamera = hostManualCamera;
                frame.room = new IntVector2(BitConverter.ToInt16(packet, offset + 4), BitConverter.ToInt16(packet, offset + 6));
                for (int n = 0; n < bossStateFloatScratch.Length; n++)
                {
                    bossStateFloatScratch[n] = BitConverter.ToSingle(packet, offset + 8 + n * 4);
                    if (!IsFinite(bossStateFloatScratch[n])) return;
                }
                frame.health = bossStateFloatScratch[0]; frame.maximum = bossStateFloatScratch[1];
                frame.camera = new Vector2(bossStateFloatScratch[2], bossStateFloatScratch[3]);
                frame.height = bossStateFloatScratch[4]; frame.scale = bossStateFloatScratch[5];
                frame.spriteOffset = new Vector2(bossStateFloatScratch[6], bossStateFloatScratch[7]);
                for (int k = 0; k < bossStateFiniteOffsets.Length; k++)
                    if (!IsFinite(BitConverter.ToSingle(packet, offset + bossStateFiniteOffsets[k]))) return;
                frame.introSprite = BitConverter.ToInt32(packet, offset + 40);
                frame.introPosition = new Vector3(BitConverter.ToSingle(packet, offset + 44),
                    BitConverter.ToSingle(packet, offset + 48), BitConverter.ToSingle(packet, offset + 52));
                frame.gunSprite = BitConverter.ToInt32(packet, offset + 56);
                frame.introHeight = BitConverter.ToSingle(packet, offset + 60);
                frame.shadowPosition = new Vector2(BitConverter.ToSingle(packet, offset + 64), BitConverter.ToSingle(packet, offset + 68));
                frame.shadowSprite = BitConverter.ToInt32(packet, offset + 72);
                frame.shadowHeight = BitConverter.ToSingle(packet, offset + 76);
                frame.zoomTarget = BitConverter.ToSingle(packet, offset + 80);
                frame.zoomCurrent = BitConverter.ToSingle(packet, offset + 84);
                frame.color = new Color(BitConverter.ToSingle(packet, offset + 88),
                    BitConverter.ToSingle(packet, offset + 92), BitConverter.ToSingle(packet, offset + 96),
                    BitConverter.ToSingle(packet, offset + 100));
                // v4 F.232：原生 `GenericIntroDoer` 的相位会**越过** `Cleanup(5)` 一格（`decompiled/GenericIntroDoer.cs:200`
                // 的 `m_currentPhase++` 与 `:460` 的回钳），这里按 6 放行；否则那一帧整包被拒，同包里所有 Boss 的帧
                // 一起停在上一包（客户端 Boss 帧"冻住"的一个可能来源，由下面的拒收计数实测）。
                if (frame.gullExecutedPhase > 12 || frame.gullExecutedPhase > frame.phase
                    || frame.phase > ((frame.flags & 8) != 0 ? 14 : 6) || frame.health <= 0f
                    || frame.maximum < frame.health || frame.maximum > 1e8f || Mathf.Abs(frame.scale) > 100f
                    || frame.zoomTarget < 0.01f || frame.zoomTarget > 16f
                    || frame.zoomCurrent < 0.01f || frame.zoomCurrent > 16f
                    || frame.shadowSprite < 0 || incoming.ContainsKey(frame.id))
                {
                    bossRxInvalid++;
                    if (bossesState.bossRxInvalidLogged < 8)
                    {
                        bossesState.bossRxInvalidLogged++;
                        LogBoth("BOSS-RX-REJECT id=" + frame.id + " flags=" + frame.flags + " phase=" + frame.phase
                            + " hp=" + frame.health + "/" + frame.maximum + " scale=" + frame.scale
                            + " zoom=" + frame.zoomTarget + "/" + frame.zoomCurrent + " dup=" + (incoming.ContainsKey(frame.id) ? 1 : 0));
                    }
                    return;
                }
                // #317 E6：入场素材字段的精确契约（BossIntroFieldsValid）。Gull 收尾帧
                // bit0=0/bit3=1/introSprite=-1 仍被接受（wire 未变）；违规单独计数并显式记录，不静默丢包。
                if (!BossIntroFieldsValid(frame.flags, frame.introSprite, frame.gunSprite))
                {
                    bossesState.bossRxIntroInvalid++;
                    if (bossesState.bossRxIntroInvalidLogged < 8)
                    {
                        bossesState.bossRxIntroInvalidLogged++;
                        LogBoth("BOSS-RX-REJECT INVALID(boss-intro-frame) id=" + frame.id + " flags=" + frame.flags
                            + " phase=" + frame.phase + " introSprite=" + frame.introSprite
                            + " gunSprite=" + frame.gunSprite);
                    }
                    return;
                }
                incoming[frame.id] = frame;
                RecordBossIntroFlags(frame.id, frame.flags);
            }
            bossRxAccepted++;
            bossFrames.Clear();
            foreach (KeyValuePair<int, BossFrame> frame in incoming) bossFrames[frame.Key] = frame.Value;
            bossSequence = sequence;
            bossReceivedAt = Time.unscaledTime;
            bossHostManualCamera = hostManualCamera;
            bossesState.bossHostLockToRoom = hostLockToRoom;
            bossesState.bossHostPitTilesBlocked = hostPitTilesBlocked;
            bossHostSpotlight = hostSpotlight;
            bossHostBlankLimited = hostBlankLimited;
        }

        private void TickHostBossSync(float dt)
        {
            // Seals may change after the last actor has left hostBossCandidates.
            UpdateBlankBossCapTick();
            if (HasLiveBosses || bossChildrenRetirements.Count != 0)
            {
                if (bossReplicaPartCadence.AdvanceIfDue(dt))
                {
                    if (HasLiveBosses)
                    {
                        try { BroadcastBossParts(); }
                        catch (Exception ex) { LogUpdatePhaseException("BossParts", ex); }
                    }
                    try { BroadcastBossChildren(); }
                    catch (Exception ex) { LogUpdatePhaseException("BossChildren", ex); }
                }
            }
            if (!HasLiveBosses && hostBossStateClearRemaining == 0) return;
            bossSendTimer -= dt;
            if (bossSendTimer <= 0f)
            {
                bossSendTimer = 0.1f;
                try { BroadcastBossState(); }
                catch (Exception ex) { LogUpdatePhaseException("BossState", ex); }
            }
        }

        private void TickBossSync(float dt)
        {
            bool gateOpen = sessionStarted && CanCreateEnemyDummies();
            // The intro rescue debounce must not extend a combat focus into a load.
            if (!gateOpen || !IsClient)
            {
                ClearDragunHeadFocus();
                clientBossFocus.Clear();
            }
            if (!gateOpen)
            {
                // 解除必须先于早退：`BeginClientBossIntro` 注册了 0 倍时间缩放
                // （`BraveTime.RegisterTimeScaleMultiplier(0f, ...)`，`decompiled/BraveTime.cs` 的
                // `UpdateTimeScale` 把它乘进 `Time.timeScale`），而唯一的解除点在下方的
                // `else EndClientBossIntro();`（第 435 行）—— 那要等这条早退**之后**才可能走到。
                // `CanCreateEnemyDummies()` 在正常游玩状态下就会返回 false（读盘/换层、玩家下落、
                // 房间不在 `Dungeon.data.rooms` 等），主机此时也停止广播 Boss 帧 ⇒ 客户端既收不到
                // 帧、又永远到不了解除点，`Time.timeScale` 恒为 0：动画不推进、`WaitForSeconds`
                // 永不返回，画面永久冻结（#78 实机：客户端所有 Boss 均无动画且画面卡死）。
                // 这里保留 0 倍缩放就等于把客户端锁死；`EndClientBossIntro()` 自带
                // `if (!clientBossIntro) return;`，正常路径下是空操作。
                //
                // 但不能**逐帧无条件**释放：闸门会逐帧开合（`CanCreateEnemyDummies()` 在玩家下落、
                // 房间暂不在 `Dungeon.data.rooms` 等瞬时状态下就会翻假），无条件释放会与
                // `BeginClientBossIntro` 交替，导致客机整屏频闪（2026-10-18 用户实机报告）。
                // 改为“**连续**关闭满 `BossGateClosedRescueSeconds` 秒”才释放：瞬时闭合忽略，
                // 真卡死仍会被救援。3 秒沿用本文件既有的 Boss 帧新鲜窗口
                // （`unscaledTime - bossReceivedAt <= 3f`），与“Boss 状态已经不再存活”同义。
                // 客机原生入场会在本地注册 0 倍缩放，闸门 `CanCreateEnemyDummies()` 因此可能
                // 瞬时翻假；只要主机最近 3s 的帧里仍有 bit0（入场中），就不是"主机已停发"的死锁。
                // 不做这个区分时，`EndClientBossIntro` 会在 3s 后把仍在进行的入场掐断，下一帧
                // 又 Begin：run31 实测 BOSS-CLIENT-INTRO-BEGIN/END 每 3.05s 循环，画面反复回到
                // 入场开头（用户看到的就是"客机完全不播 boss 动画"）。
                bool holdClientIntro = clientBossIntro && HostBossIntroStillRunning();
                // 主机帧新鲜、且已经不带 bit0 ⇒ 主机那边入场结束了：立即解锁，不再等 3 s 救援
                // 窗口。2026-10-19 实机报告"boss 入场后主机能动、客机还要冻结几秒"，日志里客机
                // BOSS-GULL intro end 比主机晚 3.02 s，正好等于这里的连续关闭阈值。
                if (clientBossIntro && !holdClientIntro && bossReceivedAt > 0f
                    && Time.unscaledTime - bossReceivedAt <= 3f)
                {
                    bossesState.bossGateClosedRescues++;
                    EndClientBossIntro();
                    return;
                }
                if (!holdClientIntro)
                {
                    bossesState.bossGateClosedFrames++;
                    bossesState.bossGateClosedSeconds += dt;
                    if (bossesState.bossGateClosedSeconds >= BossGateClosedRescueSeconds)
                    {
                        // 越过阈值后每帧再调都是空操作（幂等），不额外加闩锁。
                        bossesState.bossGateClosedRescues++;
                        EndClientBossIntro();
                        ReleaseBossCombatViewLease(GameManager.HasInstance ? GameManager.Instance : null, false);
                        if (bossPitTilesAppliedRoom != null)
                        {
                            ApplyBossRoomPitTiles(bossPitTilesAppliedRoom, false);
                            bossPitTilesAppliedRoom = null;
                        }
                    }
                    return;
                }
                // 入场仍在进行且主机帧还在：**不能 return**。镜头写入在本函数后段的 :527，
                // 早退会让整段入场只写一次镜头；实测 run32/34 客机 local=(117.4,165.5) 已在
                // boss 房，画面却整段停在走廊。放行到下面的客机分支，逐帧刷新镜头/动画/血条。
            }
            else bossesState.bossGateClosedSeconds = 0f;
            if (!IsClient)
            {
                TickHostBossSync(dt);
                return;
            }
            GameManager gm = GameManager.Instance;
            if (gm == null) { ClearDragunHeadFocus(); clientBossFocus.Clear(); return; }
            PlayerController player = gm.PrimaryPlayer;
            // 性能（v4 F.233）：客户端每帧都走这里；原来每帧 new 一个 List/StringBuilder/HashSet，
            // 外加末尾 `new List<int>(bossIntroSprites.Keys)` ⇒ 每帧 4 次托管分配（与有没有 Boss 无关）。
            // 改为复用本类的暂存容器，语义不变。
            List<HealthHaver> visible = bossesState.bossScratchVisible; visible.Clear();
            List<long> signature = bossScratchSignature; signature.Clear();
            BossFrame running = null;
            BossIntroMotion runningMotion = null;
            PortraitSlideSettings runningPortrait = null;
            // #317 E8：肖像相位不能再用 bit3 判 Gull（bit3 语义改后非 Gull 入场期也会置位）；
            // 用组件判定保持 Gull=12、其它=3 的既有行为。
            bool runningGull = false;
            HashSet<int> extant = bossesState.bossScratchExtant; extant.Clear();
            if (Time.unscaledTime - bossReceivedAt <= 3f)
                foreach (BossFrame frame in bossFrames.Values)
                {
                    bossesState.bossLoopFrames++;
                    EnemyState state;
                    if (!enemyStates.TryGetValue(frame.id, out state) || state.actor == null)
                    {
                        bossesState.bossLoopActorNull++;
                        continue;
                    }
                    AIActor actor = state.actor;
                    BossIntroMotion motion = null;
                    if ((frame.flags & 1) != 0)
                    {
                        if (!bossIntroMotions.TryGetValue(frame.id, out motion))
                            bossIntroMotions.Add(frame.id, motion = new BossIntroMotion());
                        motion.Sample(frame, Time.unscaledTime);
                    }
                    else if (bossIntroMotions.Count != 0) bossIntroMotions.Remove(frame.id);
                    // #242：boss prefab 带 invisibleUntilAwaken，而副本没有原生 Awaken 流程 ⇒ 它的
                    // AIActor.State 永远是 ActorState.Inactive ⇒ AIActor.OnEnable 把 IsGone 置 true
                    // （decompiled/AIActor.cs:2062-2065）、renderer 关掉、刚体不碰人。
                    // 实测凭据：客机 realplay.log 的 COMBAT-ENEMY-SNAPSHOT 里 boss 副本
                    // EtgmEnemy_39 boss=1 active=1 dead=0 但 gone=1（build/bosssnap-run8-*/B）。
                    // 后果是原生侧一律把它当"已经不在场"：夹具的对手列表过滤掉它，于是客机进 boss 房
                    // 就被判成"清房"，boss 窗口在开端被砍断。
                    // 按原生同一条退出条件（decompiled/AIActor.cs:1217-1226：State==Normal ⇒
                    // CollideWithOthers=true、IsGone=false）在本端一旦收到"主机那边已经在入场或已交战"
                    // 的帧就推进状态；不碰刚体（刚体碰撞归副本身体通道管）。
                    if (!state.clientTerminal && (frame.flags & 3) != 0)
                    {
                        if (actor.State != AIActor.ActorState.Normal)
                        {
                            actor.State = AIActor.ActorState.Normal;
                            bossesState.bossReplicaAwakened++;
                        }
                        if (actor.IsGone)
                        {
                            actor.IsGone = false;
                            bossesState.bossReplicaGoneCleared++;
                        }
                    }
                    if (actor.sprite != null)
                    {
                        bool bodyDrawn = (frame.flags & 4) != 0;
                        actor.sprite.renderer.enabled = bodyDrawn;
                        // 身体描边：只开关**身体自己那一层**。`actor.sprite` 是 actor 根节点，而
                        // `ToggleOutlineRenderers` 走 `GetComponentsInChildren<tk2dBaseSprite>`
                        // （`decompiled/SpriteOutlineManager.cs:355-365`）⇒ 传根节点会把**整棵子树**里所有
                        // `IsOutlineSprite` 一起点亮，包括枪/手的描边 —— 那是武器栈的领域（副本镜像按
                        // bit3/bit4 管它们，见 `EtgMultiplayerEnemyVisuals.cs` 文件头「庚」）。实机症状就是
                        // 描边子节点被这条每帧重新点亮：`runId=20260921-062330-364` combat 姿
                        // A `weapon=11110000` vs B/C/D `weapon=11110101`。
                        // 这里的写法是上面那句的**严格子集**：目标就是身体自己那个直系子节点（名字与查找
                        // 方式与原生一致 —— `decompiled/SpriteOutlineManager.cs:143-152` 建它时叫
                        // `"BraveOutlineSprite"`、`:104-108` 也是 `Find` 找它），判定条件仍是原生的
                        // `IsOutlineSprite`（`decompiled/tk2dBaseSprite.cs:122`），写入值仍是同一个
                        // `bodyDrawn` ⇒ **身体描边行为逐字不变**；顺带去掉每帧每 Boss 一次
                        // `GetComponentsInChildren` 的数组分配。
                        Transform bodyOutline = actor.sprite.transform.Find("BraveOutlineSprite");
                        if (bodyOutline != null)
                        {
                            tk2dBaseSprite bodyOutlineSprite = bodyOutline.GetComponent<tk2dBaseSprite>();
                            if (bodyOutlineSprite != null && bodyOutlineSprite.IsOutlineSprite
                                && bodyOutlineSprite.renderer != null)
                                bodyOutlineSprite.renderer.enabled = bodyDrawn;
                        }
                        actor.sprite.HeightOffGround = frame.height;
                        // 颜色逐帧镜像：原生入场把 Boss 从暗色淡入，复制体不跑演出 ⇒ 不写就停在初始暗色
                        // （用户 2026-09-22 实测："入场动画开始四窗就不同步，左上角的 Boss 明显不一样"）。
                        actor.sprite.color = frame.color;
                        // v4 F.232（Fuselier/Blockner "冲锋跟不上"）：`spriteOffset` 的本意是"身体子节点相对
                        // actor 的偏移"。但大多数带血条的 prefab（Fusebomb / BlocknerMiniboss / 各 Boss）的
                        // `tk2dSprite` **就挂在 actor 根节点上**（夹具读数 `spritePath == actorRoot`，根节点无父级）
                        // ⇒ 主机发的是根节点的**世界坐标**，这里再写回根节点 = 每帧用 10Hz 的 Boss 帧覆盖姿态插值。
                        // 实测 run `20260923-235021-129`：客户端每帧被写回出生点 S，再被 `TickEnemyGhosts`
                        // 往主机位置 T 拉一步，读数恰为 `S + (1−e^(−16·dt))·(T−S)`，主机静止 4 秒也追不上。
                        // 根节点的位置只归敌人姿态通道管；子节点身体才按 Boss 帧摆偏移。
                        if (!ReferenceEquals(actor.sprite.transform, actor.transform))
                        {
                            Vector3 local = actor.sprite.transform.localPosition;
                            Vector2 offset = motion == null ? frame.spriteOffset : motion.offset;
                            local.x = offset.x; local.y = offset.y;
                            actor.sprite.transform.localPosition = local;
                        }
                        else bossesState.bossRootPinsSkipped++;
                        actor.sprite.UpdateZDepth();
                    }
                    actor.transform.localScale = new Vector3(frame.scale, frame.scale, 1f);
                    DrawBossIntroActors(frame, actor);
                    ApplyMeduziVisual(frame.id, actor);
                    TrackGullFeatherPhase(frame, actor);
                    TrackGullIntroPresentation(frame, actor);
                    // 采样点在主循环里 ⇒ 非 Gatling Gull 的 boss 也进观测（用户报的 2 层 boss 此前从未被采样）。
                    BossAnimSample(frame, actor, state);
                    extant.Add(frame.id);
                    // #242 判据：这条 room 判据是客机进入场流程的**唯一闸门**——不满足就 continue，
                    // 于是永不设 running、永不调 BeginClientBossIntro()。历史证据：7 个 run、22+ 条
                    // BOSS-ANIM 采样 intro 恒为 0。这里把实际取值打出来（frame.room 与玩家所在房间
                    // 坐标是否相等、玩家/房间是否为空），判据本身与跳出时机一律不变。
                    bool roomMatch = player != null && player.CurrentRoom != null
                        && player.CurrentRoom.area.basePosition == frame.room;
                    if (roomMatch) bossesState.bossLoopRoomOk++; else bossesState.bossLoopRoomBad++;
                    ReportBossRoomMatch(frame, player, roomMatch, actor);
                    if (!roomMatch) continue;
                    if ((frame.flags & 1) != 0)
                    {
                        running = frame;
                        runningMotion = motion;
                        runningPortrait = BossPortraitSettings(actor, player.CurrentRoom);
                        runningGull = actor.GetComponent<GatlingGullIntroDoer>() != null;
                    }
                    if ((frame.flags & 2) == 0 || actor.healthHaver == null)
                    {
                        // #621：这一条是客机血条「无声消失」最可能的入口，分两项记，
                        // 免得把「主机没发血条位」和「replica 没有 HealthHaver」混成同一个数。
                        if ((frame.flags & 2) == 0) bossesState.bossBarNoFlag++; else bossesState.bossBarNoHealth++;
                        continue;
                    }
                    HealthHaver health = actor.healthHaver;
                    if (health.GetMaxHealth() != frame.maximum) health.SetHealthMaximum(frame.maximum);
                    health.ForceSetCurrentHealth(frame.health);
                    visible.Add(health);
                    signature.Add(BossBarKey(frame.id, health.GetInstanceID()));
                }
            ReportBossLoop(player, running, extant.Count);
            UpdateClientBossBars(visible, player != null ? player.CurrentRoom : null, signature);
            TickMeduziVisuals();
            if (bossIntroSprites.Count > 0)
            {
                List<int> introIds = bossesState.bossScratchIntroIds; introIds.Clear();
                foreach (int id in bossIntroSprites.Keys) introIds.Add(id);
                for (int i = 0; i < introIds.Count; i++)
                    if (!extant.Contains(introIds[i])) DestroyBossIntroActors(introIds[i]);
            }
            // 顺序契约：#91 的镜头租约必须在入场分支**之前**结算。入场自己会取同一把锁
            // （`BeginClientBossIntro`），若租约的释放跑在它后面，就会把入场刚拿到的锁还回去。
            TickBossCameraLease(gm);
            TickClientDemonWallPlay(gm);
            TickClientBossArenaPlay(gm);
            TickClientBossBlankLimiter(gm);
            if (running != null)
            {
                BeginClientBossIntro();
                gm.MainCameraController.OverridePosition = runningMotion.camera.ToVector3ZUp(-10f);
                // 镜头缩放：按客机自身外部缩放基准叠乘相对倍率，通过中心化租约管理还原。
                ApplyZoomLeaseRelative(ZoomLeaseBossIntro, gm.MainCameraController,
                    running.zoomTarget, runningMotion.zoom, true, false);
                // #95 N3：`BOSS-LOOP` 是 1 秒节流，覆盖不了入场那几百毫秒的窗口，于是
                // 「客机 zoomMax=1 而主机 zoomAtCallback=0.66」分不清是采样粒度还是写回缺口。
                // 这里只在**写进去的值变化**时记一条（有界 32 条），把实际写回的读数固定下来。
                ReportBossZoomWrite(running.id, running.zoomTarget, runningMotion.zoom);
                int portraitPhase = runningGull ? 12 : 3;
                if (running.phase == portraitPhase && (!runningGull || running.gullExecutedPhase == portraitPhase)
                    && runningPortrait != null
                    && shownBossPortraits.Add(NetworkRoomKey(running.room)))
                {
                    bossPortraitsShown++;
                    StartCoroutine(GameUIRoot.Instance.bossController.TriggerBossPortraitCR(runningPortrait));
                }
                else if (running.phase > portraitPhase && GameUIRoot.Instance != null)
                    GameUIRoot.Instance.bossController.EndBossPortraitEarly();
            }
            else EndClientBossIntro();
            if (clientBossIntro)
            {
                foreach (ParticleSystem system in bossesState.bossIntroFeathers.Values)
                    if (system != null) system.Simulate(dt, true, false);
                // 原生用 `realDeltaTime` 手动泵入场动画器（decompiled/GatlingGullIntroDoer.cs:354-357），
                // 客机入场期间时间缩放为 0，必须走未缩放增量（函数内部自取）。
                PumpGullIntroVoices();
            }
            TickBossCombatViewLease(gm);
            TickClientBossFocus(gm);
            TickClientDragunSpotlight(gm);
        }

        // #95 N3：只在写回值变化时记一条（有界 32 条）。不逐帧打——入场期每帧都在写，
        // 逐帧打会刷屏，而这一条要回答的只是「客机到底把什么值写进了镜头」。
        private void ReportBossZoomWrite(int id, float target, float current)
        {
            if (bossesState.bossZoomWritten == target && bossesState.bossZoomWrittenCurrent == current) return;
            if (bossesState.bossZoomWrites >= 32) return;
            bossesState.bossZoomWritten = target; bossesState.bossZoomWrittenCurrent = current;
            bossesState.bossZoomWrites++;
            LogBoth("BOSS-ZOOM-WRITE id=" + id + " target=" + target.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " current=" + current.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " now=" + (Time.unscaledTime - bossReceivedAt).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void DrawBossIntroActors(BossFrame frame, AIActor actor)
        {
            // 影子**对所有 Boss** 都要逐帧跟（用户 2026-09-22 实测："主机 Boss 有影子，非主机没有"）。
            // 原生 `AIActor.Awake` 建影子、`Update` 里按 `ShadowObject` 摆位；复制体不跑原生逻辑 ⇒
            // 必须由这里写。原来这一整段被下面那句 `flags & 9 == 9`（GatlingGull 专属）挡在门外，
            // 于是除 Gull 之外的 Boss 在客户端都没有影子。
            tk2dSprite shadow = actor.ShadowObject != null ? actor.ShadowObject.GetComponent<tk2dSprite>() : null;
            if (shadow != null)
            {
                shadow.renderer.enabled = (frame.flags & 64) != 0;
                if (frame.shadowSprite < shadow.Collection.spriteDefinitions.Length) shadow.SetSprite(frame.shadowSprite);
                // v4 F.232：身体在根节点上时，Boss 帧的 `spriteOffset` 就是主机根节点的世界坐标 ⇒
                // 影子按"相对本体的偏移"落到**本端**本体上（本体位置由姿态插值驱动）。原来直接写主机的
                // 影子世界坐标：Boss 帧（10Hz、带网络延迟）与本体插值不同步 ⇒ 影子和本体各走各的。
                if (actor.sprite != null && ReferenceEquals(actor.sprite.transform, actor.transform))
                    shadow.transform.position = (Vector2)actor.transform.position + (frame.shadowPosition - frame.spriteOffset);
                else
                    shadow.transform.position = frame.shadowPosition;
                shadow.HeightOffGround = frame.shadowHeight;
                shadow.UpdateZDepth();
            }
            TryStartClientMeduziIntro(frame, actor);
            TryStartClientOldKingIntro(frame, actor);
            // #317 E7：去掉 Gull 专属前置条件，改为 bit0（入场在跑）+ bit3（本帧有可回放素材）。
            // 入场在跑却没有素材时必须显式记录（日志 + [diag] 收据），不得静默跳过。
            BossIntroDrawState drawState = SelectBossIntroDrawState(frame.flags,
                (frame.flags & 4) != 0 || HasMirroredBossChildren(actor));
            if (!drawState.draw)
            {
                if (drawState.recordMissing) RecordBossIntroMaterialMissing(frame, actor);
                DestroyBossIntroActors(frame.id);
                return;
            }
            tk2dSprite sprite;
            bool introAlreadyMirrored = false;
            if (!bossIntroSprites.TryGetValue(frame.id, out sprite) || sprite == null)
            {
                tk2dBaseSprite source = actor.sprite;
                if ((frame.flags & BossIntroFlagDummySource) != 0)
                {
                    tk2dBaseSprite dummy = FindReplicaIntroSprite(actor, frame.introSprite);
                    if (dummy != null)
                    {
                        source = dummy;
                        if (HasMirroredBossChildren(actor))
                            foreach (BossChildView part in GetBossChildren(frame.id, actor).parts.Values)
                                if (ReferenceEquals(part.source, dummy)) { introAlreadyMirrored = true; break; }
                    }
                }
                if (!introAlreadyMirrored)
                {
                    sprite = CreateRocketSprite(source, "EtgmBossIntro_" + frame.id);
                    bossIntroSprites[frame.id] = sprite;
                }
            }
            if (introAlreadyMirrored)
            {
                DestroyBossIntroActors(frame.id);
                return;
            }
            if (frame.introSprite < sprite.Collection.spriteDefinitions.Length) sprite.SetSprite(frame.introSprite);
            sprite.renderer.enabled = (frame.flags & 16) != 0;
            BossIntroMotion motion = bossIntroMotions[frame.id];
            sprite.transform.position = motion.sprite;
            sprite.HeightOffGround = motion.height;
            sprite.UpdateZDepth();
            tk2dSprite gun;
            if ((frame.flags & 32) != 0 && (!bossIntroGuns.TryGetValue(frame.id, out gun) || gun == null))
                bossIntroGuns[frame.id] = CreateRocketSprite(actor.sprite, "EtgmBossIntroGun_" + frame.id);
            if (bossIntroGuns.TryGetValue(frame.id, out gun) && gun != null)
            {
                gun.renderer.enabled = (frame.flags & 32) != 0;
                if (frame.gunSprite < gun.Collection.spriteDefinitions.Length) gun.SetSprite(frame.gunSprite);
                gun.transform.position = actor.transform.position;
                gun.UpdateZDepth();
            }
        }

        // #317：主机侧首次为某个 Boss 发通用入场素材（每进程每 id 最多 1 条；帧数走 [diag] introMat 精确计数）。
        private void RecordBossIntroMaterialSent(BossFrame frame, AIActor actor)
        {
            bossesState.bossIntroMaterialFrames++;
            if (!bossIntroMaterialLogged.Add(frame.id)) return;
            bossesState.bossIntroMaterialBosses++;
            LogBoth("BOSS-INTRO-MATERIAL id=" + frame.id + " sprite=" + frame.introSprite
                + " phase=" + frame.phase + " flags=" + frame.flags
                + " height=" + frame.introHeight.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                + " visible=" + ((frame.flags & 16) != 0 ? 1 : 0)
                + " boss=" + (actor != null ? actor.GetActorName() : "null"));
        }

        // #317：主机侧防御路径——入场在跑却没有 sprite（正常被 :189 的 actor.sprite 过滤挡住）。
        // 显式记录（不静默跳过），与客机侧的 BOSS-INTRO-NOMAT 对称。
        private void RecordBossIntroMaterialUnavailable(BossFrame frame)
        {
            bossesState.bossIntroMaterialUnavailableFrames++;
            if (!bossIntroMaterialUnavailableLogged.Add(frame.id)) return;
            bossesState.bossIntroMaterialUnavailableBosses++;
            LogBoth("BOSS-INTRO-NOMAT host id=" + frame.id + " flags=" + frame.flags
                + " phase=" + frame.phase + " reason=sprite-missing");
        }

        // #317：客机入场在跑但本帧无素材的显式记录（Meduzi 专属 clip 通道 / 旧端帧）。
        // 每次入场每个 Boss 只打 1 条（去重集合由 BeginClientBossIntro 在入场起点清空），
        // 帧数走 [diag] introNoMat 的精确计数，所以同一入场内多次无素材帧不会刷屏。
        private void RecordBossIntroMaterialMissing(BossFrame frame, AIActor actor)
        {
            bossesState.bossIntroNoMaterialFrames++;
            if (!bossIntroNoMaterialLogged.Add(frame.id)) return;
            bossesState.bossIntroNoMaterialBosses++;
            string reason = "no-material";
            if (actor != null && actor.GetComponent<MeduziIntroDoer>() != null) reason = "dedicated-meduzi-clip";
            LogBoth("BOSS-INTRO-NOMAT id=" + frame.id + " flags=" + frame.flags + " phase=" + frame.phase
                + " reason=" + reason);
        }

        // #242：room 判据的实际取值。状态翻转必打一条，其余每秒一条，单次装载最多 200 条；
        // 精确总量在 [diag] 的 roomOK/roomBad 里（不抽样），日志只用于定位是哪一边对不上。
        private void ReportBossRoomMatch(BossFrame frame, PlayerController player, bool match, AIActor actor)
        {
            if (!verboseLogs) return;
            if (bossesState.bossRoomMatchLogs >= 200) return;
            float now = Time.unscaledTime;
            bool flipped = bossesState.bossRoomMatchKnown && match != bossesState.bossRoomMatchLast;
            if (bossesState.bossRoomMatchKnown && !flipped && now - bossesState.bossRoomMatchLoggedAt < 1f) return;
            bossesState.bossRoomMatchKnown = true;
            bossesState.bossRoomMatchLast = match;
            bossesState.bossRoomMatchLoggedAt = now;
            bossesState.bossRoomMatchLogs++;
            string playerRoom = "null";
            if (player != null && player.CurrentRoom != null)
            {
                IntVector2 p = player.CurrentRoom.area.basePosition;
                playerRoom = "(" + p.x + "," + p.y + ")";
            }
            string actorRoom = RoomKeyOrNull(actor);
            LogBoth("BOSS-ROOM-MATCH id=" + frame.id
                + " frame.room=(" + frame.room.x + "," + frame.room.y + ")"
                + " player.Room=" + playerRoom
                + " match=" + (match ? 1 : 0)
                + " playerNull=" + (player == null ? 1 : 0)
                + " roomNull=" + (player == null || player.CurrentRoom == null ? 1 : 0)
                + " actorRoom=" + actorRoom
                + " flags=" + frame.flags
                + " phase=" + frame.phase
                + " intro=" + (clientBossIntro ? 1 : 0));
        }

        // 房间键：先取 ParentRoom，取不到再用坐标查本端地牢；两者都取不到返回 null。
        private static string RoomKeyOrNull(AIActor actor)
        {
            if (actor == null) return "null";
            try
            {
                if (actor.ParentRoom != null)
                {
                    IntVector2 b = actor.ParentRoom.area.basePosition;
                    return "(" + b.x + "," + b.y + ")";
                }
            }
            catch (Exception) { }
            try
            {
                RoomHandler r = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    actor.CenterPosition.ToIntVector2(VectorConversions.Floor));
                if (r != null) { IntVector2 b = r.area.basePosition; return "(" + b.x + "," + b.y + ")"; }
            }
            catch (Exception) { }
            return "null";
        }

        private void ReportBossHostRoom(AIActor actor, BossFrame frame)
        {
            if (!verboseLogs) return;
            float now = Time.unscaledTime;
            if (now - bossesState.bossHostRoomLoggedAt < 1f || bossesState.bossHostRoomLogs >= 400) return;
            bossesState.bossHostRoomLoggedAt = now;
            bossesState.bossHostRoomLogs++;
            string posRoom = "null";
            try
            {
                RoomHandler r = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    actor.CenterPosition.ToIntVector2(VectorConversions.Floor));
                if (r != null) { IntVector2 b = r.area.basePosition; posRoom = "(" + b.x + "," + b.y + ")"; }
            }
            catch (Exception) { }
            string playerRoom = "null";
            PlayerController p = GameManager.Instance.PrimaryPlayer;
            if (p != null && p.CurrentRoom != null)
            {
                IntVector2 b = p.CurrentRoom.area.basePosition;
                playerRoom = "(" + b.x + "," + b.y + ")";
            }
            LogBoth("BOSS-HOST-ROOM id=" + frame.id
                + " frame.room=(" + frame.room.x + "," + frame.room.y + ")"
                + " actorPosRoom=" + posRoom
                + " hostPlayer.Room=" + playerRoom
                + " flags=" + frame.flags
                + " phase=" + frame.phase);
        }

        // #242：每帧循环走到哪一步的汇总（每秒一条，有界）。用来区分三种失败：
        //   frames=0            -> 根本没收到 boss 帧（或已过期 3s）
        //   actorNull=frames    -> 帧到了但本地没有对应复制体（enemyStates 缺项）
        //   roomBad>0 roomOk=0  -> 就是那条 room 判据恒假
        // #95 N3：`CanCreateEnemyDummies()` 关着时，把它的四个否条件分别读出来。
        // 只读，不改变闸门本身（闸门语义与调用点一律不动）。
        private string BossGateWhy(PlayerController player)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return "no-gm";
            if (gm.IsLoadingLevel) return "loading";
            if (Dungeonator.Dungeon.IsGenerating) return "generating";
            if (!sessionStarted) return "open-no-session";
            if (pendingStartSeen) return "pendingStart";
            if (followLoadTimer >= 0f) return "followLoad";
            if (gm.IsFoyer) return "foyer";
            if (gm.Dungeon == null) return "no-dungeon";
            if (gm.Dungeon.data == null) return "no-data";
            if (player == null) return "no-player";
            if (player.IsFalling) return "falling";
            if (player.CurrentRoom == null) return "no-room";
            return gm.Dungeon.data.rooms.Contains(player.CurrentRoom) ? "open" : "room-not-in-dungeon";
        }

        private void ReportBossLoop(PlayerController player, BossFrame running, int extantCount)
        {
            if (!verboseLogs) return;
            float now = Time.unscaledTime;
            if (now - bossesState.bossLoopLoggedAt < 1f) return;
            bossesState.bossLoopLoggedAt = now;
            if (bossesState.bossLoopLogs++ >= 300) return;
            string playerRoom = "null";
            if (player != null && player.CurrentRoom != null)
            {
                IntVector2 p = player.CurrentRoom.area.basePosition;
                playerRoom = "(" + p.x + "," + p.y + ")";
            }
            LogBoth("BOSS-LOOP frames=" + bossesState.bossLoopFrames + " actorNull=" + bossesState.bossLoopActorNull
                + " roomOk=" + bossesState.bossLoopRoomOk + " roomBad=" + bossesState.bossLoopRoomBad
                + " extant=" + extantCount + " running=" + (running != null ? 1 : 0)
                + " intro=" + (clientBossIntro ? 1 : 0)
                + " player.Room=" + playerRoom
                // #95 N3：`extant=0` 有两种成因——帧表当次是空的（没收到/被规则挡掉），
                // 或者帧到了但 id 在 `enemyStates` 里找不到。只看 extant 分不清，读这两个计数才分得清。
                + " bossFramesNow=" + bossFrames.Count + " enemyStatesNow=" + enemyStates.Count
                // #95 N3：闸门恒假时还要分清是哪一条挡的。`CanCreateEnemyDummies` 有四个否条件，
                // 只看 gateFrames 不知道是哪一个（窗口 `rat95-bossloop-20261106` 就是 gateFrames=1147
                // 而无法归因）。
                + " gateWhy=" + BossGateWhy(player)
                + " framesAge=" + (Time.unscaledTime - bossReceivedAt).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        }

        // #242：Boss 本体动画采样。**对所有 boss 都采样**（每秒每 boss 一条，有界）。
        // 判据不是帧耗时，而是本地 animator 的 sprite/clip/frame 是否在逐秒变化。
        private void BossAnimSample(BossFrame frame, AIActor actor, EnemyState st)
        {
            if (!verboseLogs) return;
            float now = Time.unscaledTime;
            float last;
            if (bossesState.bossAnimSampleAt.TryGetValue(frame.id, out last) && now - last < 1f) return;
            if (bossesState.bossAnimSampleAt.Count > 64) bossesState.bossAnimSampleAt.Clear();
            bossesState.bossAnimSampleAt[frame.id] = now;
            if (bossesState.bossAnimSamples++ >= 1200) return;
            tk2dSpriteAnimator anim = actor.spriteAnimator;
            // #242：客机到底在画什么。boss 在入场期分三层：本体（host 侧隐藏）、入场替身
            // （host 侧由独立的 gullAnimator 逐帧画，客户端由 DrawBossIntroActors 按 10Hz 复制），
            // 以及枪。只报本体 spriteId 无法区分“本体没动”和“替身没动”。
            tk2dBaseSprite introSprite = null;
            tk2dSprite mappedIntro;
            if (bossIntroSprites.TryGetValue(frame.id, out mappedIntro)) introSprite = mappedIntro;
            tk2dBaseSprite gunSprite = null;
            tk2dSprite mappedGun;
            if (bossIntroGuns.TryGetValue(frame.id, out mappedGun)) gunSprite = mappedGun;
            // 主机没有 DrawBossIntroActors 建立的替身表；它的替身就在 GatlingGullIntroDoer 上。
            // 不补这条，主机侧的 introSpr/gunSpr 会恒为 -1，无法与客机同窗口对比。
            if (introSprite == null || gunSprite == null)
            {
                GatlingGullIntroDoer gull = actor.GetComponent<GatlingGullIntroDoer>();
                if (gull != null && gull.gullAnimator != null)
                {
                    if (introSprite == null) introSprite = gull.gullAnimator.Sprite;
                    if (gunSprite == null)
                    {
                        GameObject gun = (GameObject)GullIntroGun.GetValue(gull);
                        if (gun != null) gunSprite = gun.GetComponent<tk2dSprite>();
                    }
                }
            }
            // #317 E5：主机没有客户端替身表；通用入场帧用本体 sprite 作为同窗口对比读数。
            // 只影响本诊断行的 introSpr/introOn，**不影响 wire、不改任何绘制**。
            if (introSprite == null && (frame.flags & 8) != 0 && actor.sprite != null) introSprite = actor.sprite;
            int bodyOn = (actor.sprite != null && actor.sprite.renderer != null && actor.sprite.renderer.enabled) ? 1 : 0;
            LogBoth("BOSS-ANIM id=" + frame.id
                + " timeScale=" + Time.timeScale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + " intro=" + (clientBossIntro ? 1 : 0)
                + " gameIntro=" + (GameManager.IsBossIntro ? 1 : 0)
                + " sprite=" + (actor.sprite == null ? -1 : actor.sprite.spriteId)
                + " bodyOn=" + bodyOn
                + " clip=" + (anim == null || anim.CurrentClip == null ? "null" : anim.CurrentClip.name)
                + " frameIdx=" + (anim == null || anim.CurrentClip == null ? -1 : anim.CurrentFrame)
                + " animOn=" + (anim == null ? -1 : (anim.enabled ? 1 : 0))
                + " introSpr=" + (introSprite == null ? -1 : introSprite.spriteId)
                + " introOn=" + (introSprite == null || introSprite.renderer == null ? -1 : (introSprite.renderer.enabled ? 1 : 0))
                + " gunSpr=" + (gunSprite == null ? -1 : gunSprite.spriteId)
                + " gunOn=" + (gunSprite == null || gunSprite.renderer == null ? -1 : (gunSprite.renderer.enabled ? 1 : 0))
                + " fIntroSpr=" + frame.introSprite
                // 副本自身的动画状态（byte，255 = 主机此刻没有当前 clip 的哨兵）。
                // 夹具 index.tsv 里的 stateClipIndex/stateFrameIndex 恒为 -1 是它把 byte 字段读成 int
                // 抛异常被吞掉的读数假象，不是产品状态；这里给出真实值。
                + " stClip=" + (st == null ? -1 : (int)st.clipIndex)
                + " stFrame=" + (st == null ? -1 : (int)st.frameIndex)
                + " gullFlags=" + (frame.flags & 9)
                + " flags=" + frame.flags
                + " phase=" + frame.phase);
        }

        // The phase is only tracked while the intro actually runs, so a later
        // intro (e.g. after a reconnect) starts from a clean entry.
        private void TrackGullFeatherPhase(BossFrame frame, AIActor actor)
        {
            if ((frame.flags & 9) != 9 || !IsGullIntroActor(actor)) { bossIntroPhaseSeen.Remove(frame.id); return; }
            byte seen;
            bool had = bossIntroPhaseSeen.TryGetValue(frame.id, out seen);
            bossIntroPhaseSeen[frame.id] = frame.gullExecutedPhase;
            if (!had || seen >= GullFeatherPhase || frame.gullExecutedPhase < GullFeatherPhase) return;
            ReplayGullFeatherBurst(frame.id, actor);
        }

        // Mirrors GatlingGullIntroDoer's phase 11: the feather particle system,
        // numFeathersToSpawn scattered feather debris and the native camera
        // shake.  The prefabs come from the dummy boss's own intro component,
        // so the wire only needs the phase.
        private void ReplayGullFeatherBurst(int id, AIActor actor)
        {
            GatlingGullIntroDoer gull = actor.GetComponent<GatlingGullIntroDoer>();
            if (gull == null || gull.feathersVFX == null || actor.sprite == null)
            {
                gullFeatherReplaySkips++;
                LogBoth("gull intro feather burst skipped: " + (gull == null ? "no intro component"
                    : gull.feathersVFX == null ? "no feathers prefab" : "no actor sprite"));
                return;
            }
            Vector3 position = actor.transform.position + actor.sprite.GetBounds().center + new Vector3(0f, 0f, -5f);
            GameObject spawned = SpawnManager.SpawnVFX(gull.feathersVFX, position, gull.feathersVFX.transform.rotation);
            ParticleSystem system = spawned != null ? spawned.GetComponent<ParticleSystem>() : null;
            if (system != null)
            {
                // Native Gull advances this system explicitly while the intro
                // pauses scaled time. Play alone leaves client feathers frozen.
                bossesState.bossIntroFeathers[id] = system;
                system.Play();
            }
            if (gull.feathersDebris != null)
            {
                int count = Mathf.Max(1, gull.numFeathersToSpawn);
                for (int l = 0; l < count; l++)
                {
                    float z = (float)l * (360f / (float)count);
                    GameObject debrisObject = SpawnManager.SpawnDebris(gull.feathersDebris, position, Quaternion.identity);
                    DebrisObject debris = debrisObject != null ? debrisObject.GetComponent<DebrisObject>() : null;
                    if (debris == null) continue;
                    float speed = UnityEngine.Random.Range(4f, 10f);
                    float z2 = UnityEngine.Random.Range(2f, 5f);
                    float startingHeight = UnityEngine.Random.Range(0.5f, 2f);
                    debris.Trigger((Quaternion.Euler(0f, 0f, z) * Vector2.right * speed).WithZ(z2), startingHeight);
                }
            }
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.MainCameraController != null && gull.featherShakeSettings != null)
                gm.MainCameraController.DoScreenShake(gull.featherShakeSettings, null);
            gullFeatherBursts++;
            if (!bossesState.gullFeatherLogged)
            {
                bossesState.gullFeatherLogged = true;
                LogBoth("gull intro feather burst replayed on this process");
            }
        }

        private void DestroyBossIntroActors(int id)
        {            tk2dSprite sprite;
            if (bossIntroSprites.TryGetValue(id, out sprite) && sprite != null) UnityEngine.Object.Destroy(sprite.gameObject);
            if (bossIntroGuns.TryGetValue(id, out sprite) && sprite != null) UnityEngine.Object.Destroy(sprite.gameObject);
            ParticleSystem feathers;
            if (bossesState.bossIntroFeathers.TryGetValue(id, out feathers) && feathers != null)
                UnityEngine.Object.Destroy(feathers.gameObject);
            bossIntroSprites.Remove(id);
            bossIntroGuns.Remove(id);
            bossesState.bossIntroFeathers.Remove(id);
            // #80：取消勾选 bit3/bit0 的那一帧就是原生相位 14 的 Destroy 点（decompiled/GatlingGullIntroDoer.cs:563）。
            FinishGullIntroPresentation(id);
        }

        // ── #316 只读量具：入场替身表的字段级快照（纯值拷贝）────────────────────────────
        // 背景：客机真正绘制入场走的是本类的 bossIntroSprites（:786-792 写入、:796-805 枪、
        // :717-723 / :1086-1098 回收、:1266 全清），而客机复刻体上的 GatlingGullIntroDoer 从未被驱动
        // ⇒ 夹具读 doer 的 animators/gullAnimator/gunObject 恒为 0/静止。这里给夹具一条**只读**通道，
        // 让它量到「表里有几条 / 取到哪一项 / 该项的 spriteId、renderer.enabled、相位」。
        // 送签约束（#316 PREREG §11.12）：
        //   1) 返回值全部为值类型/值数组拷贝，绝不返回 Dictionary / tk2dSprite / GameObject 或其它活引用；
        //      「只读」由值拷贝保证（约定），不是语言级强制；
        //   2) 不改 bossIntroSprites / bossIntroGuns 的写入与清空时机（本区只读，无副作用）；
        //   3) 每帧可用的方法零分配：无 new 数组 / 无装箱 / 无 LINQ / 无 foreach；
        //   4) ids 数组只在低频调用点取（夹具 0.25 s 发布，≤1 Hz），每帧只走 SnapshotBossIntroCount()。
        private struct BossIntroSpriteSnapshot
        {
            public bool found;
            public int id;
            public int spriteId;
            public bool rendererReadable;
            public bool rendererEnabled;
            public int phase;
            public bool phaseTracked;
            public int height;
        }

        private struct BossIntroTableSnapshot
        {
            public int count;
            public int[] ids;
        }

        private static BossIntroSpriteSnapshot EmptyBossIntroSnapshot()
        {
            BossIntroSpriteSnapshot snapshot = new BossIntroSpriteSnapshot();
            snapshot.id = -1;
            snapshot.spriteId = -1;
            snapshot.height = -1;
            snapshot.phase = -1;
            return snapshot;
        }

        // 只读：把一项 tk2dSprite 的**值**拷进快照。sprite 仅作入参，不出现在返回值里。
        private static BossIntroSpriteSnapshot FillBossIntroSnapshot(BossIntroSpriteSnapshot snapshot, int id, tk2dSprite sprite)
        {
            snapshot.found = true;
            snapshot.id = id;
            if (sprite == null) return snapshot;
            snapshot.spriteId = sprite.spriteId;
            if (sprite.renderer != null)
            {
                snapshot.rendererReadable = true;
                snapshot.rendererEnabled = sprite.renderer.enabled;
            }
            // 高度口径与夹具原有读数一致（像素高度 = bounds.size.y * 16 取整）。
            snapshot.height = (int)Math.Round(sprite.GetBounds().size.y * 16f);
            return snapshot;
        }

        private int SnapshotBossIntroCount()
        {
            return bossIntroSprites.Count;
        }

        private BossIntroTableSnapshot SnapshotBossIntroTable()
        {
            BossIntroTableSnapshot snapshot = new BossIntroTableSnapshot();
            int count = bossIntroSprites.Count;
            snapshot.count = count;
            int[] ids = new int[count];
            int index = 0;
            Dictionary<int, tk2dSprite>.KeyCollection.Enumerator entries = bossIntroSprites.Keys.GetEnumerator();
            while (entries.MoveNext())
            {
                ids[index] = entries.Current;
                index++;
            }
            snapshot.ids = ids;
            return snapshot;
        }

        private int SnapshotBossIntroIdForActor(AIActor actor)
        {
            if (actor == null) return -1;
            Dictionary<int, EnemyState>.Enumerator entries = enemyStates.GetEnumerator();
            while (entries.MoveNext())
            {
                EnemyState state = entries.Current.Value;
                if (state != null && object.ReferenceEquals(state.actor, actor)) return entries.Current.Key;
            }
            return -1;
        }

        private BossIntroSpriteSnapshot SnapshotBossIntroSprite(int id)
        {
            BossIntroSpriteSnapshot snapshot = EmptyBossIntroSnapshot();
            tk2dSprite sprite;
            if (!bossIntroSprites.TryGetValue(id, out sprite)) return snapshot;
            snapshot = FillBossIntroSnapshot(snapshot, id, sprite);
            BossFrame frame;
            if (bossFrames.TryGetValue(id, out frame))
            {
                snapshot.phase = frame.phase;
                snapshot.phaseTracked = true;
            }
            return snapshot;
        }

        private BossIntroSpriteSnapshot SnapshotBossIntroSpriteForActor(AIActor actor)
        {
            return SnapshotBossIntroSprite(SnapshotBossIntroIdForActor(actor));
        }

        // bossIntroGuns 同构：枪表没有独立相位跟踪 ⇒ phase 恒 -1 / phaseTracked=false（显式不可达）。
        private BossIntroSpriteSnapshot SnapshotBossIntroGunForActor(AIActor actor)
        {
            return SnapshotBossIntroGun(SnapshotBossIntroIdForActor(actor));
        }

        // #80：枪表同样补一条按 id 寻址的只读入口。客机的复刻体可能不在 `enemyStates` 里
        // （`SnapshotBossIntroIdForActor` 返回 -1），只有 actor 版本时夹具会把「表里有枪」
        // 误读成 gunActive=0 —— 与第 4 处 sprite 表同一坑。仍然只读、只返回值拷贝。
        private BossIntroSpriteSnapshot SnapshotBossIntroGun(int id)
        {
            tk2dSprite gun;
            if (!bossIntroGuns.TryGetValue(id, out gun)) return EmptyBossIntroSnapshot();
            return FillBossIntroSnapshot(EmptyBossIntroSnapshot(), id, gun);
        }

        // ── #317 G1-G5/G8：客机 N1 字段/镜像行的只读访问面 ────────────────────────
        // 只给夹具读值；不改 bossFrames 写入、wire、绘制或时序。playerSlot 只接受本机槽位。
        public static class ClientGaugeTokens
        {
            public const string N1FieldsRetargeted = "gauge-pending:n1-client-fields-retargeted";
        }

        public struct ClientGaugeSlotFields
        {
            public int playerSlot;
            public int bossId;
            public bool known;
            public byte flagsRaw;
            public byte flagsAggregate;
            public byte phase;
            public bool introRunning;
            public bool hasMaterial;
            public bool materialVisible;
            public int introSprite;
            public float introX;
            public float introY;
            public float introZ;
            public float introHeight;
            public int gunSprite;
            public int clientIntroFrames;
            public float cameraX;
            public float cameraY;
            public float zoomTarget;
            public float zoomCurrent;
        }

        public struct ClientGaugeMirrorRow
        {
            public int playerSlot;
            public int bossId;
            public int spriteId;
            public int gunSpriteId;
            public int featherCount;
            public int phase;
            public bool rendererReadable;
            public bool rendererEnabled;
            public int height;
            public float x;
            public float y;
            public float z;
        }

        private void RecordBossIntroFlags(int bossId, byte flags)
        {
            byte aggregate;
            if (!bossIntroFlagsSeen.TryGetValue(bossId, out aggregate)) aggregate = 0;
            bossIntroFlagsSeen[bossId] = unchecked((byte)(aggregate | flags));
        }

        // 每帧零分配：只读已有 bossFrames 字典值，不建数组、不 foreach。
        public bool TrySlotFields(int playerSlot, int bossId, out ClientGaugeSlotFields fields)
        {
            fields = new ClientGaugeSlotFields();
            fields.playerSlot = playerSlot;
            fields.bossId = bossId;
            if (playerSlot != mySlot) return false;
            BossFrame frame;
            if (!bossFrames.TryGetValue(bossId, out frame) || frame == null) return false;
            byte aggregate;
            if (!bossIntroFlagsSeen.TryGetValue(bossId, out aggregate)) aggregate = frame.flags;
            fields.known = true;
            fields.flagsRaw = frame.flags;
            fields.flagsAggregate = aggregate;
            fields.phase = frame.phase;
            fields.introRunning = (frame.flags & 1) != 0;
            fields.hasMaterial = (frame.flags & 8) != 0;
            fields.materialVisible = (frame.flags & 16) != 0;
            fields.introSprite = frame.introSprite;
            fields.introX = frame.introPosition.x;
            fields.introY = frame.introPosition.y;
            fields.introZ = frame.introPosition.z;
            fields.introHeight = frame.introHeight;
            fields.gunSprite = frame.gunSprite;
            fields.clientIntroFrames = clientBossIntroFrames;
            fields.cameraX = frame.camera.x;
            fields.cameraY = frame.camera.y;
            fields.zoomTarget = frame.zoomTarget;
            fields.zoomCurrent = frame.zoomCurrent;
            return true;
        }

        // 低频（收据）调用：每行一个值拷贝；不返回字典/活引用。
        public bool TryMirrorRows(int bossId, out ClientGaugeMirrorRow[] rows)
        {
            rows = null;
            tk2dSprite sprite;
            if (!bossIntroSprites.TryGetValue(bossId, out sprite) || sprite == null) return false;
            ClientGaugeMirrorRow row = new ClientGaugeMirrorRow();
            row.playerSlot = mySlot;
            row.bossId = bossId;
            row.spriteId = sprite.spriteId;
            tk2dSprite gun;
            row.gunSpriteId = bossIntroGuns.TryGetValue(bossId, out gun) && gun != null ? gun.spriteId : -1;
            row.featherCount = bossesState.bossIntroFeathers.ContainsKey(bossId) ? 1 : 0;
            BossFrame frame;
            row.phase = bossFrames.TryGetValue(bossId, out frame) ? (int)frame.phase : -1;
            row.rendererReadable = sprite.renderer != null;
            row.rendererEnabled = sprite.renderer != null && sprite.renderer.enabled;
            row.height = (int)Math.Round(sprite.GetBounds().size.y * 16f);
            Vector3 position = sprite.transform.position;
            row.x = position.x;
            row.y = position.y;
            row.z = position.z;
            rows = new ClientGaugeMirrorRow[1];
            rows[0] = row;
            return true;
        }

        private const string ClientGaugeCapabilityString =
            "n1.boss.flags=1;n1.boss.phase=1;n1.boss.intro=1;n1.boss.camera=1;"
            + "n1.mirror.rows=1;n1.mirror.gun=1;n1.mirror.vfx=0;"
            + "n1.maxPlayerSlots=4;n1.maxBossRows=255;n1.rateHz=10";

        public string ClientGaugeCapabilities
        {
            get { return ClientGaugeCapabilityString; }
        }

        private readonly MeduziIntroCore meduziIntroCore = new MeduziIntroCore();
        // #236 C4：Old King 的入场身体是王座的 `throne_idle`，在 CameraOutro 相位换 `throne_throned`。
        // 副本创建时 `EtgMultiplayerMod.cs:2790` 把所有 MonoBehaviour 关掉（含 tk2dSpriteAnimator），
        // 所以入场期客机根 animator 一帧剪辑都没有（窗口 native236c4-*：入场 828 帧 rootClips 为空）。
        // 修法与 Meduzi 同形：只启用 spriteAnimator 并按相位选同名剪辑，不启用 AIAnimator
        // （那会重放原生 AI 与动画事件）。

        // #236 C4：Old King 的入场身体剪辑。主机的入场由 `BulletKingIntroDoer.StartIntro` 只登记侍卫
        // animator，王座身体走 AIAnimator 的 idle 变体：相位 0..3 是 `throne_idle`，CameraOutro（4）
        // 起换成 `throne_throned`（窗口 native236c4-012500 的 `phaseRows` 实测）。客机副本的
        // animator 在创建时被统一关闭，因此这里按同一个相位号选同名剪辑放起来。
        private void TryStartClientOldKingIntro(BossFrame frame, AIActor actor)
        {
            if (hosting || !clientBossIntro || actor == null || (frame.flags & 1) == 0) return;
            if (actor.EnemyGuid != OldKingGuid) return;
            tk2dSpriteAnimator animator = actor.spriteAnimator;
            if (animator == null) return;
            string want = frame.phase >= 4 ? "throne_throned" : "throne_idle";
            if (bossesState.clientOldKingIntroStarted && bossesState.clientOldKingIntroClip == want) return;
            // `tk2dSpriteAnimator.Play(string)` 找不到剪辑时只 LogError 再 Play(null)，
            // 所以先经 Library 确认这支剪辑真在这具 prefab 上（与本仓其它处同一读法）。
            if (animator.Library == null || animator.Library.GetClipByName(want) == null) return;
            animator.enabled = true;
            animator.Play(want);
            bossesState.clientOldKingIntroStarted = true;
            bossesState.clientOldKingIntroClip = want;
            LogBoth("oldking client intro clip id=" + frame.id + " clip=" + want
                + " phase=" + frame.phase);
        }

        // Meduzi's opening is a real authored `intro` clip on the boss animator.  The client
        // replica receives boss state but no generic intro playback, so it used to sit on
        // idle/dive while the host played intro -> eye -> dive -> emerge.  Start the same
        // authored clip locally once the host's intro flag is live; EndClientBossIntro stops it.
        private void TryStartClientMeduziIntro(BossFrame frame, AIActor actor)
        {
            if (hosting || !clientBossIntro || actor == null) return;
            EnemyState state;
            if (!enemyStates.TryGetValue(frame.id, out state) || state.actor != actor) return;
            bool running = (frame.flags & 1) != 0 && !state.clientTerminal;
            if (meduziIntroCore.Matches(frame.id)
                && (!running || meduziIntroCore.Actor != actor)) EndClientMeduziIntro();
            MeduziBodyReplay replay;
            if (meduziBodyReplays.TryGetValue(frame.id, out replay) && replay.actor == actor)
            {
                if (!running) replay.introConsumed = false;
                if (replay.introConsumed) return;
            }
            if (!running || meduziIntroCore.Started || state.frameIndex == 255) return;
            if (actor.aiAnimator != null && actor.aiAnimator.enabled && !actor.aiAnimator.IsIdle()) return;
            tk2dSpriteAnimator root = actor.spriteAnimator;
            if (root == null || root.Library == null || root.Library.clips == null
                || state.clipIndex >= root.Library.clips.Length) return;
            tk2dSpriteAnimationClip clip = root.Library.clips[state.clipIndex];
            if (clip == null || clip.name != "intro" || clip.frames == null || clip.frames.Length == 0) return;
            try
            {
                if (actor.GetComponent<MeduziIntroDoer>() == null) return;
                // The replica's local AI animator keeps writing idle/dive over the intro.
                // Disable only that writer while the client-driven authored intro plays; the
                // sprite animator is re-enabled and resumed at EndClientBossIntro.
                if (actor.aiAnimator != null) actor.aiAnimator.enabled = false;
                meduziIntroCore.Begin(actor, frame.id);
                replay = MeduziBodyReplayFor(frame.id, actor);
                replay.introConsumed = true;
                replay.MuteRoot(root);
                replay.introIgnoreTimeScale = root.ignoreTimeScale;
                root.ignoreTimeScale = true;
                root.enabled = true;
                root.Stop();
                root.Play(clip, 0f, state.clipFps, true);
                EnemyChildPlayback.Seek(root, Mathf.Clamp(state.frameIndex, 0, clip.frames.Length - 1), false);
                LogBoth("meduzi client intro clip started id=" + frame.id
                    + " clip=" + (actor.spriteAnimator.CurrentClip == null ? "none" : actor.spriteAnimator.CurrentClip.name));
            }
            catch (Exception error)
            {
                DropMeduziRoot(frame.id);
                LogBoth("meduzi client intro clip failed: " + error.Message);
            }
        }

        private void BeginClientBossIntro()
        {
            if (clientBossIntro) return;
            // #317 G2：每次入场重新累计 flags 聚合与 Begin 次数（只读诊断）。
            bossIntroFlagsSeen.Clear();
            clientBossIntroFrames++;
            ResetClientMeduziIntroEpisode();
            bossesState.clientOldKingIntroStarted = false;
            bossesState.clientOldKingIntroClip = null;
            // #317：每次入场重新允许「每 id 1 条」的 no-material 记录（同一入场内仍由集合去重，不刷屏）。
            bossIntroNoMaterialLogged.Clear();
            GameManager gm = GameManager.Instance;
            if (personalPauseActive)
            {
                EndPersonalBook();
                HandoffPersonalPause();
            }
            clientBossIntro = true;
            // 入场起点的唯一权威记录：客机这次 Begin 是主机 flags bit0 驱动的，时间要与主机
            // BOSS-HOST-ROOM flags=9 的首次出现对齐（容差=一个 10Hz 广播周期）。
            LogBoth("BOSS-CLIENT-INTRO-BEGIN t=" + Time.unscaledTime.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " gameIntro=" + (GameManager.IsBossIntro ? 1 : 0)
                + " timeScale=" + Time.timeScale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            bossesState.bossSavedPreventPausing = gm.PreventPausing;
            gm.PreventPausing = true;
            // 演出会改镜头缩放：由中心化缩放租约统一记录演出前的基准缩放并在全部租约归零时还原。
            AcquireZoomLease(ZoomLeaseBossIntro, gm.MainCameraController);
            bossesState.bossSavedZoomTarget = LocalZoomBaselineTarget();
            bossesState.bossSavedZoomCurrent = gm.MainCameraController.CurrentZoomScale;
            GameManager.IsBossIntro = true;
            gm.PrimaryPlayer.SetInputOverride("etgm-boss-intro");
            // #242：客机**不改时间轴**。客机的原生 boss 入场（GenericIntroDoer/GatlingGullIntroDoer）
            // 仍在本地播放，它自己会注册 0 倍缩放；如果再在这里注册一次，解除路径会互相打架。
            // 主机/客机入场起点是否一致，改由夹具"门口集结 + 同时传送"保证，不从产品层压时间轴。
            GameManager.IsBossIntro = true;
            gm.MainCameraController.StopTrackingPlayer();
            gm.MainCameraController.SetManualControl(true, false);
            GameUIRoot.Instance.HideCoreUI("etgm-boss-intro");
            GameUIRoot.Instance.ToggleLowerPanels(false, false, "etgm-boss-intro");
            bossRoomViewLease.BeginIntroMinimap(Minimap.Instance);
        }

        private void EndClientBossIntro()
        {
            if (bossIntroMotions.Count != 0) bossIntroMotions.Clear();
            if (!clientBossIntro) return;
            clientBossIntro = false;
            if (bossesState.clientOldKingIntroStarted)
            {
                bossesState.clientOldKingIntroStarted = false;
                bossesState.clientOldKingIntroClip = null;
                try
                {
                    foreach (EnemyState state in enemyStates.Values)
                    {
                        AIActor actor = state.actor;
                        if (actor == null || actor.EnemyGuid != OldKingGuid) continue;
                        // 副本的 animator 本来是关的（创建时统一关闭）。`Stop()` 只清播放位、
                        // 不改 `enabled`，所以这里显式关回去，不留一个多开的组件给死亡演出接手。
                        if (actor.spriteAnimator != null)
                        {
                            actor.spriteAnimator.Stop();
                            actor.spriteAnimator.enabled = false;
                        }
                    }
                }
                catch (Exception) { }
            }
            ResetClientMeduziIntroEpisode();
            LogBoth("BOSS-CLIENT-INTRO-END t=" + Time.unscaledTime.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " timeScale=" + Time.timeScale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            bossRoomViewLease.EndIntroMinimap();
            BraveTime.ClearMultiplier(gameObject);
            GameManager.IsBossIntro = false;
            GameManager gm = GameManager.Instance;
            if (gm != null)
            {
                gm.PreventPausing = bossesState.bossSavedPreventPausing;
                if (gm.PrimaryPlayer != null) gm.PrimaryPlayer.ClearInputOverride("etgm-boss-intro");
                if (gm.MainCameraController != null)
                {
                    gm.MainCameraController.StartTrackingPlayer();
                    gm.MainCameraController.SetManualControl(false);
                }
            }
            // 由中心化缩放租约在无其他活跃租约时还原演出前基准缩放（相机为空时也必须释放占坑位）。
            ReleaseZoomLease(ZoomLeaseBossIntro, gm != null ? gm.MainCameraController : null, false, false);
            if (GameUIRoot.Instance != null)
            {
                if (GameUIRoot.Instance.bossController != null)
                    GameUIRoot.Instance.bossController.EndBossPortraitEarly();
                GameUIRoot.Instance.ToggleLowerPanels(true, false, "etgm-boss-intro");
                GameUIRoot.Instance.ShowCoreUI("etgm-boss-intro");
            }
        }

        // #91：镜像原生 `DemonWallController.ModifyCamera`（`decompiled/DemonWallController.cs:224-236`）
        // 的取锁/释放语义。主机在战斗期由 `DemonWallMovementBehavior.Update` 每帧算跟墙机位
        // （`decompiled/DemonWallMovementBehavior.cs:54-58`）并写进它自己的 `OverridePosition`；
        // 客机拿到的是同一个读数（`frame.camera` = 主机 `MainCameraController.transform.position`），
        // 但它此前只在入场 `running != null` 时写一次机位，战斗期 `ManualControl` 恒假 ⇒
        // `CameraController.Update` 走「跟踪玩家」分支，**根本不读** `OverridePosition`
        // （`decompiled/CameraController.cs:497`）。这里补的就是那把锁。
        //
        // 只在主机那一位为真时持有，且仅在帧新鲜时（3s，同本文件既有窗口）——主机停发、
        // 主机暂停（发送侧已排除）、或主机自己松手，客机都必须还回去。
        private void TickBossCameraLease(GameManager gm)
        {
            if (gm == null || gm.MainCameraController == null) return;
            CameraController camera = gm.MainCameraController;
            // 入场期间锁归 `BeginClientBossIntro`，租约不参与（否则释放会把入场的锁还回去）。
            bool want = !clientBossIntro && bossHostManualCamera
                && Time.unscaledTime - bossReceivedAt <= 3f && !gm.IsPaused;
            if (want)
            {
                BossFrame frame = null;
                RoomHandler room = gm.PrimaryPlayer != null ? gm.PrimaryPlayer.CurrentRoom : null;
                foreach (BossFrame candidate in bossFrames.Values)
                    if (room != null && candidate.room == room.area.basePosition) { frame = candidate; break; }
                // 主机说「我还锁着」但本端这一帧找不到同房帧（换房/闸门抖动/该帧被规则挡掉）：
                // 保持现状**不释放**。实测（`native91lease11` cycle-1）这里若返回，租约会在 7 帧
                // 后被释放、然后卡 445 帧不重取，镜头停在旧机位。主机并未松手，本端也不该松。
                if (frame == null) return;
                if (!bossCameraLeaseApplied)
                {
                    bossCameraLeaseApplied = true;
                    bossesState.bossCameraLeaseSavedManual = camera.ManualControl;
                    bossCameraLeaseSavedPosition = camera.OverridePosition;
                    bossesState.bossCameraLeaseFrames = 0;
                    camera.StopTrackingPlayer();
                    camera.SetManualControl(true, false);
                }
                camera.OverridePosition = frame.camera.ToVector3ZUp(-10f);
                bossCameraLeaseAppliedPosition = camera.OverridePosition;
                bossesState.bossCameraLeaseFrames++;
                return;
            }
            if (!bossCameraLeaseApplied) return;
            bossCameraLeaseApplied = false;
            // 入场接管期间不还锁。
            //
            // `want` 里有 `!clientBossIntro`，但那是「我该不该持有」的判据，不是「这把锁现在归谁」。
            // `BeginClientBossIntro` 会自己 `SetManualControl(true)`，并把机位写成
            // `running.camera.ToVector3ZUp(-10f)` —— 与本函数 `want` 分支里写的是**同一个表达式、
            // 同一份主机读数**。所以入场拿到锁的下一帧，`want` 因 `!clientBossIntro` 变假走到这里，
            // 而位置恰好相等 ⇒ 旧代码会把入场刚拿到的锁还回去
            // （`SetManualControl(false)` + `StartTrackingPlayer()`）；`BeginClientBossIntro` 开头的
            // `if (clientBossIntro) return;` 让它无法重取，整段入场演出镜头都在跟玩家。
            //
            // 入场自己的 `EndClientBossIntro` 负责还锁，所以这里只需清掉本端状态。
            // 位置判据保留：锁已被死亡演出之类改过时同样不该动（与
            // `EtgMultiplayerBossDeathView.ClearBossDeathView` 的 `OverridePosition == applied` 同形）。
            // 本节引方法名不引行号：行号会随无关改动漂移，已经因此错过一次。
            if (clientBossIntro) return;
            bool deathViewOwns = bossDeathView != null;
            if (!deathViewOwns && !gm.IsPaused)
            {
                // #22: Always restore player camera tracking when the host releases
                // manual boss camera control (e.g. after DemonWall dies), even if
                // OverridePosition was nudged or savedManual was transiently true.
                if (camera.OverridePosition == bossCameraLeaseAppliedPosition || !bossesState.bossCameraLeaseSavedManual)
                    camera.OverridePosition = bossCameraLeaseSavedPosition;
                if (camera.ManualControl)
                    camera.SetManualControl(false, false);
                camera.StartTrackingPlayer();
                PlayerController lp = gm.PrimaryPlayer;
                if (lp != null && !lp.IsGhost && lp.sprite != null && lp.sprite.renderer != null)
                {
                    lp.IsVisible = true;
                    lp.sprite.renderer.enabled = true;
                }
            }
            else if (camera.OverridePosition == bossCameraLeaseAppliedPosition)
            {
                camera.OverridePosition = bossCameraLeaseSavedPosition;
                if (camera.ManualControl)
                    camera.SetManualControl(bossesState.bossCameraLeaseSavedManual, false);
                if (!bossesState.bossCameraLeaseSavedManual) camera.StartTrackingPlayer();
            }
            LogBoth("BOSS-CAMERA-LEASE release frames=" + bossesState.bossCameraLeaseFrames
                + " restored=" + (deathViewOwns ? (bossesState.bossCameraLeaseSavedManual ? 1 : 0) : 0));
        }

        // #621：「客机看不到 boss 血条」。这条链路有好几个静默早退点
        // （`GameUIRoot==null`、`(flags & 2)==0`、`healthHaver==null`、`removalsOnly && signature 相同`），
        // 光看结果分不清停在哪一步。按「变化时各打一条」记录：进入次数、注册/注销次数，
        // 以及三个 bossController 的 IsActive —— 后者是原生真正决定画不画血条的量。
        private long bossBarClears;

        internal static bool IsAnyBossBarActive(bool primary, bool secondary, bool side)
        {
            return primary || secondary || side;
        }

        internal static void AccumulateBossBarFrames(int visibleCount, bool anyActive,
            ref long framesWant, ref long framesLit)
        {
            if (visibleCount <= 0) return;
            framesWant++;
            if (anyActive) framesLit++;
        }

        private void BossBarCountFrames(int visibleCount)
        {
            if (!GameUIRoot.HasInstance) return;
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null) return;
            bool anyActive = IsAnyBossBarActive(
                ui.bossController != null && ui.bossController.IsActive,
                ui.bossController2 != null && ui.bossController2.IsActive,
                ui.bossControllerSide != null && ui.bossControllerSide.IsActive);
            AccumulateBossBarFrames(visibleCount, anyActive, ref bossesState.bossBarFramesWant, ref bossesState.bossBarFramesLit);
        }
        private static readonly FieldInfo BossBarHealthHaversField =
            AccessTools.Field(typeof(GameUIBossHealthController), "m_healthHavers");
        private static readonly FieldInfo BossBarActiveField =
            AccessTools.Field(typeof(GameUIBossHealthController), "m_barsActive");
        private void LogBossBarDiag(string why, int visibleCount)
        {
            GameUIRoot ui = GameUIRoot.HasInstance ? GameUIRoot.Instance : null;
            string now = why + " visible=" + visibleCount
                + " ui=" + (ui == null ? "null" : "ok")
                + " active=" + (ui == null ? "-" : (ui.bossController != null && ui.bossController.IsActive ? 1 : 0) + "/"
                    + (ui.bossController2 != null && ui.bossController2.IsActive ? 1 : 0) + "/"
                    + (ui.bossControllerSide != null && ui.bossControllerSide.IsActive ? 1 : 0))
                + " reg=" + bossesState.bossBarRegisters + " dereg=" + bossesState.bossBarDeregisters + " clear=" + bossBarClears
                + " skipNoFlag=" + bossesState.bossBarNoFlag + " skipNoHealth=" + bossesState.bossBarNoHealth
                + " hp=" + BossBarDiagHealth()
                + " ctrl=" + BossBarDiagController(ui == null ? null : ui.bossController)
                + " lit=" + bossesState.bossBarFramesLit + "/" + bossesState.bossBarFramesWant;
            if (now == bossesState.bossBarDiagLast) return;
            bossesState.bossBarDiagLast = now;
            LogBoth("BOSS-BAR " + now);
        }

        // #621：注册成功、haver 健康、血量在同步，但 `IsActive` 仍恒 0 时，
        // 唯一还没排除的是「原生那个 controller 组件本身没在跑」——
        // `LateUpdate` 只有组件 enabled 且 GameObject 活跃才会被 Unity 调用。
        // 另外把原生内部三张表的大小读出来：`havers` 是 `LateUpdate` 的入口条件，
        // `bars` 是 `m_barsActive` 的容量（`IsActive => m_barsActive[0]` 需要它非空）。
        private static string BossBarDiagController(GameUIBossHealthController c)
        {
            if (c == null) return "null";
            try
            {
                System.Collections.IList h = BossBarHealthHaversField == null ? null
                    : BossBarHealthHaversField.GetValue(c) as System.Collections.IList;
                System.Collections.IList b = BossBarActiveField == null ? null
                    : BossBarActiveField.GetValue(c) as System.Collections.IList;
                // #621：原生 `LateUpdate` 用的是 `m_healthHavers` 里的那一具，
                // 而产品自己的 `bossBarHealth` 字典可能是别的对象。这两者不一致时
                // "hp 看起来正常但 active 恒 0" 就会出现 —— 所以直接读原生那份的数值。
                string nativeHp = "-";
                if (h != null && h.Count > 0)
                {
                    HealthHaver hv = h[0] as HealthHaver;
                    if (hv == null) nativeHp = "null";
                    else nativeHp = hv.GetCurrentHealth().ToString("F1") + "/" + hv.GetMaxHealth().ToString("F1")
                        + " alive=" + (hv.IsAlive ? 1 : 0);
                }
                return (c.enabled ? 1 : 0) + "/" + (c.isActiveAndEnabled ? 1 : 0)
                    + " go=" + (c.gameObject.activeInHierarchy ? 1 : 0)
                    + " havers=" + (h == null ? -1 : h.Count)
                    + " bars=" + (b == null ? -1 : b.Count)
                    + " sprites=" + (c.barSprites == null ? -1 : c.barSprites.Count)
                    + " nhp=" + nativeHp;
            }
            catch (Exception) { return "err"; }
        }

        // #621：原生 `GameUIBossHealthController.UpdateBossHealth` 只在 `percent > 0` 时
        // `TriggerBossHealth` 点亮血条（`decompiled/GameUIBossHealthController.cs:297-315`）；
        // `percent <= 0` 走「activating a boss health bar at 0 health」分支，永不激活。
        // 所以「注册成功但 IsActive 恒 0」只可能是这具 haver 的当前血量为 0（或上限为 0）。
        private string BossBarDiagHealth()
        {
            try
            {
                foreach (KeyValuePair<HealthHaver, GameUIBossHealthController> entry in bossBarHealth)
                {
                    HealthHaver h = entry.Key;
                    if (h == null) return "null";
                    return h.GetCurrentHealth().ToString("F1") + "/" + h.GetMaxHealth().ToString("F1")
                        + " alive=" + (h.IsAlive ? 1 : 0);
                }
            }
            catch (Exception) { return "err"; }
            return "-";
        }

        private void UpdateClientBossBars(List<HealthHaver> visible, RoomHandler room, List<long> signature)
        {
            if (visible.Count == 0 && bossBarHealth.Count == 0)
            {
                bossBarRoom = room;
                bossBarSignature.Clear();
                return;
            }
            if (!GameUIRoot.HasInstance || GameUIRoot.Instance == null) { LogBossBarDiag("no-uiroot", visible.Count); return; }
            bossesState.bossBarUpdates++;
            // #621：`BOSS-BAR` 只在值变化时打印，所以它只能回答「曾经点亮」，
            // 回答不了「亮着的时间占多少」。有当前或上一帧的血条时逐帧计数，
            // 直接给出「血条亮着」与「该有血条」两类帧数。
            BossBarCountFrames(visible.Count);
            bool removalsOnly = room == bossBarRoom;
            foreach (HealthHaver health in visible)
            {
                GameUIBossHealthController previous;
                if (!bossBarHealth.TryGetValue(health, out previous) || previous != BossController(health))
                    removalsOnly = false;
            }
            if (removalsOnly && SameBossBars(signature, bossBarSignature)) return;
            // Native deregistration preserves a dead member's empty segment until the encounter ends.
            if (removalsOnly && visible.Count > 0)
            {
                foreach (KeyValuePair<HealthHaver, GameUIBossHealthController> entry in bossBarHealth)
                    if (!visible.Contains(entry.Key) && entry.Value != null)
                    { entry.Value.DeregisterBossHealthHaver(entry.Key); bossesState.bossBarDeregisters++; }
            }
            else
            {
                // #621 修复：这里原来调 `ClearBossBars()`，而它在原生里的最后一句是
                // `m_healthHavers.Clear()`（`decompiled/GameUIBossHealthController.cs:266-277`）。
                // 原生 `LateUpdate`（`:101-120`）只有在 `m_healthHavers.Count > 0` 时才调
                // `UpdateBossHealth`，而**只有 `UpdateBossHealth` 会走 `TriggerBossHealth` 把
                // `m_barsActive[0]` 置真**（`:297-372`）；`RegisterBossHealthHaver` 只 Add、不点亮。
                // 于是只要 `ClearBossBars` 在注册之后跑过一次（客机 `visible` 空一阵就会出现，
                // w9 实测 skipNoFlag=1936），客机血条就**永远亮不起来**，无论怎么重新注册。
                //
                // 改成只注销不再可见的那些（走原生 `DeregisterBossHealthHaver`），
                // 保留仍然可见的 haver 让原生 LateUpdate 继续推进点亮与掉血动画。
                //
                // #621 收尾：`DeregisterBossHealthHaver`（`:219-236`）只把 haver 置 null 并
                // `UpdateBossHealth(...,0f)`，**不清 `m_barsActive[0]`**；`UpdateBossHealth` 拿到 0
                // 时只会 `m_targetPercent=0` 且 `m_cachedPercentHealths[0]=0`，于是 `LateUpdate`
                // 的两个分支（`havers.Count>0` / `else if m_barsActive[0] && cached>0`）都不再成立 ——
                // 血条会永久卡在亮着。原版靠 `HealthHaver.EndBossState`（`decompiled/HealthHaver.cs:965-996`）
                // 在注销后紧接着 `DisableBossHealth()` 收拾。客机副本走 `ForceSetCurrentHealth`，
                // 永不进 `Damaged()`，也就永不触发 `EndBossState`，所以那条收尾必须在这里代做。
                // 触发条件与原生一致：本控制器上再无存活 boss（`visible` 空）。
                List<HealthHaver> stale = null;
                foreach (KeyValuePair<HealthHaver, GameUIBossHealthController> entry in bossBarHealth)
                    if (!visible.Contains(entry.Key))
                    {
                        if (stale == null) stale = new List<HealthHaver>();
                        stale.Add(entry.Key);
                    }
                if (stale != null)
                    foreach (HealthHaver gone in stale)
                    {
                        GameUIBossHealthController previous;
                        if (bossBarHealth.TryGetValue(gone, out previous) && previous != null)
                        { previous.DeregisterBossHealthHaver(gone); bossesState.bossBarDeregisters++; }
                    }
                if (visible.Count == 0 && bossBarHealth.Count > 0)
                {
                    // 原生 `DisableBossHealth` 把 `m_barsActive`/`m_cachedPercentHealths` 全部清零、
                    // 收起 tank，血条随之消失（`GameUIBossHealthController.cs:266-277`）。
                    ClearBossBars();
                    bossBarClears++;
                }
                foreach (HealthHaver health in visible)
                {
                    GameUIBossHealthController ui = BossController(health);
                    string name = BossHealthBarName(health, room);
                    if (ui != null) { ui.RegisterBossHealthHaver(health, name); bossesState.bossBarRegisters++; }
                }
            }
            bossBarHealth.Clear();
            foreach (HealthHaver health in visible) bossBarHealth[health] = BossController(health);
            bossBarRoom = room;
            bossScratchSignature = bossBarSignature;
            bossBarSignature = signature;
            LogBossBarDiag(removalsOnly ? "prune" : "rebuild", visible.Count);
        }

        private static void ClearBossBars()
        {
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null) return;
            ui.bossController.DisableBossHealth();
            ui.bossController2.DisableBossHealth();
            ui.bossControllerSide.DisableBossHealth();
        }

        // CacheCensus reflects this nested type and its declared collections.
        private sealed class LichCosmicsState
        {
            public readonly Dictionary<int, LichCosmicMaterialReplay.Entry> lichCosmics =
                new Dictionary<int, LichCosmicMaterialReplay.Entry>();
            public readonly Dictionary<int, LichCosmicMaterialReplay.Entry> pendingLichCosmics =
                new Dictionary<int, LichCosmicMaterialReplay.Entry>();
            public readonly List<int> lichCosmicRetryKeys = new List<int>();
            public int lichCosmicRetryCursor;
            public long lichCosmicSent, lichCosmicReceived, lichCosmicApplied, lichCosmicRestored;
        }

        private readonly LichCosmicsState lichCosmicsState = new LichCosmicsState();

        private void TickLichCosmic(float deltaTime)
        {
            if (!sessionStarted)
            {
                ClearLichCosmic();
                return;
            }
            if (IsClient)
            {
                ApplyPendingLichCosmics();
                return;
            }
            if (!HasLiveBosses && lichCosmicsState.lichCosmics.Count == 0) return;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value == null ? null : pair.Value.actor;
                LichCosmicMaterialReplay.Entry state =
                    LichCosmicMaterialReplay.Sample(lichCosmicsState.lichCosmics, pair.Key, actor);
                if (state == null) continue;
                byte[] packet = LichCosmicWire.Build((ushort)pair.Key, state.sequence, state.active,
                    state.shader, state.texture, state.keywords, ProtocolRevision);
                if (BroadcastWorldPacket(packet)) lichCosmicsState.lichCosmicSent++;
            }
        }

        private void HandleLichCosmic(byte[] data)
        {
            if (!IsClient || !LichCosmicWire.Valid(data, ProtocolRevision)) return;
            int id = LichCosmicWire.ReadId(data);
            LichCosmicsState replay = lichCosmicsState;
            LichCosmicMaterialReplay.Entry state = LichCosmicMaterialReplay.Receive(replay.lichCosmics,
                replay.pendingLichCosmics, id, data, ref replay.lichCosmicReceived);
            if (state != null) TryApplyPendingLichCosmic(id, state);
        }

        private void ApplyPendingLichCosmics()
        {
            LichCosmicsState replay = lichCosmicsState;
            int budget = LichCosmicMaterialReplay.BeginRetries(replay.pendingLichCosmics,
                replay.lichCosmicRetryKeys, ref replay.lichCosmicRetryCursor);
            int keyCount = replay.lichCosmicRetryKeys.Count;
            for (int i = 0; i < budget; i++)
            {
                int id = LichCosmicMaterialReplay.NextRetry(replay.lichCosmicRetryKeys, keyCount,
                    ref replay.lichCosmicRetryCursor);
                LichCosmicMaterialReplay.Entry state;
                if (replay.pendingLichCosmics.TryGetValue(id, out state)) TryApplyPendingLichCosmic(id, state);
            }
        }

        private void TryApplyPendingLichCosmic(int id, LichCosmicMaterialReplay.Entry state)
        {
            LichCosmicsState replay = lichCosmicsState;
            if (LichCosmicMaterialReplay.Expire(replay.lichCosmics, replay.pendingLichCosmics, id, state)) return;
            EnemyState enemy;
            if (enemyStates.TryGetValue(id, out enemy) && enemy != null
                && LichCosmicMaterialReplay.Apply(enemy.actor, state,
                    ref replay.lichCosmicApplied, ref replay.lichCosmicRestored))
            {
                state.appliedSequence = state.sequence;
                replay.pendingLichCosmics.Remove(id);
            }
        }

        private void RestoreLichCosmic(int id)
        {
            LichCosmicMaterialReplay.Entry state;
            if (lichCosmicsState.lichCosmics.TryGetValue(id, out state))
                LichCosmicMaterialReplay.Restore(state, ref lichCosmicsState.lichCosmicRestored);
            lichCosmicsState.lichCosmics.Remove(id);
            lichCosmicsState.pendingLichCosmics.Remove(id);
        }

        private void ClearLichCosmic()
        {
            List<int> ids = new List<int>(lichCosmicsState.lichCosmics.Keys);
            for (int i = 0; i < ids.Count; i++) RestoreLichCosmic(ids[i]);
            lichCosmicsState.lichCosmics.Clear();
            lichCosmicsState.pendingLichCosmics.Clear();
            lichCosmicsState.lichCosmicRetryKeys.Clear();
            lichCosmicsState.lichCosmicRetryCursor = 0;
        }

        private void ClearBossState()
        {
            ClearDragunHeadFocus();
            clientBossFocus.Clear();
            ClearSilentBossIntros();
            ClearHostBossState();
            ResetTerminalCoordination();
            ClearPastScene();
            ClearClientPilotPastPlay();
            EndClientBossIntro();
            if (bossCameraLeaseApplied && GameManager.HasInstance && GameManager.Instance.MainCameraController != null)
            {
                CameraController camera = GameManager.Instance.MainCameraController;
                bossCameraLeaseApplied = false;
                if (camera.OverridePosition == bossCameraLeaseAppliedPosition || !bossesState.bossCameraLeaseSavedManual || !bossHostManualCamera)
                {
                    camera.OverridePosition = bossCameraLeaseSavedPosition;
                    if (camera.ManualControl)
                        camera.SetManualControl(false, false);
                    camera.StartTrackingPlayer();
                }
            }
            else
            {
                bossCameraLeaseApplied = false;
            }
            bossHostManualCamera = false;
            ClearBossDeathView();
            ClearBossChildren();
            ClearGunonReplays();
            ClearGuideReplays();
            ClearConvictReplays();
            ClearHelicopterDeaths();
            ClearMeduziVisuals();
            ClearGullIntroPresentation();
            ClearBossMusicState();
            ClearBossDialogues();
            ClearBossActorVisuals();
            ClearLichCosmic();
            ReleaseBossCombatViewLease(GameManager.HasInstance ? GameManager.Instance : null, false);
            ResetCameraZoomLeases();
            foreach (int id in new List<int>(bossIntroSprites.Keys)) DestroyBossIntroActors(id);
            bossIntroMaterialLogged.Clear();
            bossSendNoBarLogged.Clear();
            bossSendSeenIds.Clear();
            bossIntroMaterialUnavailableLogged.Clear();
            bossIntroNoMaterialLogged.Clear();
            bossIntroFlagsSeen.Clear();
            clientBossIntroFrames = 0;
            if (IsClient && bossBarSignature.Count != 0) ClearBossBars();
            bossBarSignature.Clear();
            bossBarHealth.Clear();
            bossBarRoom = null;
            bossFrames.Clear();
            incomingBossFrames.Clear();
            shownBossPortraits.Clear();
            bossSequence = 0;
            bossReceivedAt = -100f;
            if (bossPitTilesAppliedRoom != null)
            {
                ApplyBossRoomPitTiles(bossPitTilesAppliedRoom, false);
                bossPitTilesAppliedRoom = null;
            }
            bossesState.bossHostLockToRoom = false;
            bossesState.bossHostPitTilesBlocked = false;
            bossHostSpotlight = false;
            bossHostBlankLimited = false;
            ClearClientDragunSpotlight();
            clientBossPlayCandidates.Clear();
            clientGunjurerSpins.Clear();
            ClearClientDemonWallPlay();
            ClearClientBossArenaPlay();
            ClearClientBossBlankLimiter();
            bossRoomViewLease.ClearBossPitTiles();
        }

        internal bool IsClientOfficegeonBossDefeated(Dungeonator.RoomHandler room)
        {
            if (room == null) return false;
            bool sawHelicopter = false;
            foreach (EnemyState st in enemyStates.Values)
            {
                if (st == null || st.floor != myFloor || st.actor == null) continue;
                if (st.actor.ParentRoom != room) continue;
                if (st.actor.GetComponent<HelicopterIntroDoer>() != null || (st.actor.healthHaver != null && st.actor.healthHaver.IsBoss))
                {
                    sawHelicopter = true;
                    if (!st.actor.IsGone && st.actor.healthHaver != null && !st.actor.healthHaver.IsDead)
                        return false;
                }
            }
            return sawHelicopter;
        }

        internal bool HasActiveBossFrameInRoom(RoomHandler room)
        {
            if (room == null || room.area == null || Time.unscaledTime - bossReceivedAt > 3f) return false;
            foreach (BossFrame candidate in bossFrames.Values)
                if (candidate.room == room.area.basePosition) return true;
            return false;
        }

        internal bool HasActiveBossHealthBarInRoom(RoomHandler room)
        {
            if (room == null || room.area == null || Time.unscaledTime - bossReceivedAt > 3f) return false;
            foreach (BossFrame candidate in bossFrames.Values)
                if (candidate.room == room.area.basePosition && (candidate.flags & 2) != 0) return true;
            return false;
        }

        // The client skips GenericIntroDoer.TriggerSequence. Keep just the native
        // combat anchors; the existing camera leases still own zoom and tracking.
        // One set per exact camera/room, including shared points in multi-boss rooms.
        private sealed class ClientBossFocusSet
        {
            private sealed class Entry
            {
                public GameObject point;
                public GenericIntroDoer offsetOwner; // Only room offsets are ours to destroy.
                public bool wanted;
            }

            private readonly List<Entry> entries = new List<Entry>(3);
            private CameraController camera;
            private RoomHandler room;
            private bool checkedRoomIntro;
            private GenericIntroDoer roomIntro;

            public void Begin(CameraController owner, RoomHandler current)
            {
                if (!ReferenceEquals(camera, owner) || room != current) Clear();
                camera = owner;
                room = current;
                foreach (Entry entry in entries) entry.wanted = false;
            }

            public void Keep(GameObject point)
            {
                if (point == null) return;
                foreach (Entry entry in entries)
                    if (entry.point == point) { entry.wanted = true; return; }
                camera.AddFocusPoint(point);
                entries.Add(new Entry { point = point, wanted = true });
            }

            public void KeepGeneric(GenericIntroDoer intro)
            {
                // Room-owned intros can serve several replicas. Resolve once per room,
                // not once per actor per tick; never run the native intro.
                if (intro == null && room.hierarchyParent != null)
                {
                    if (!checkedRoomIntro)
                    {
                        roomIntro = FindRoomBossPresentationIntro(room);
                        checkedRoomIntro = true;
                    }
                    intro = roomIntro;
                }
                if (intro == null) return;
                Keep(intro.cameraFocus);
                if (intro.roomPositionCameraFocus == Vector2.zero) return;

                // GenericIntroDoer.ModifyCamera uses world XY, z=0, then parents.
                Vector3 position = room.area.basePosition.ToVector2() + intro.roomPositionCameraFocus;
                foreach (Entry entry in entries)
                    if (entry.offsetOwner == intro && entry.point != null)
                    {
                        entry.point.transform.position = position;
                        entry.wanted = true;
                        return;
                    }
                GameObject proxy = new GameObject("EtgmBossRoomFocus");
                proxy.transform.position = position;
                if (room.hierarchyParent != null) proxy.transform.parent = room.hierarchyParent;
                camera.AddFocusPoint(proxy);
                entries.Add(new Entry { point = proxy, offsetOwner = intro, wanted = true });
            }

            public void Prune(bool all)
            {
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    Entry entry = entries[i];
                    if (!all && entry.wanted) continue;
                    // Remove the managed list entry even for Unity's destroyed-object null.
                    camera.RemoveFocusPoint(entry.point);
                    if (!ReferenceEquals(entry.offsetOwner, null) && entry.point != null)
                        UnityEngine.Object.Destroy(entry.point);
                    entries.RemoveAt(i);
                }
            }

            public void Clear()
            {
                Prune(true);
                camera = null;
                room = null;
                checkedRoomIntro = false;
                roomIntro = null;
            }
        }

        private readonly ClientBossFocusSet clientBossFocus = new ClientBossFocusSet();

        private bool CanUseClientBossFocus(GameManager gm, RoomHandler room)
        {
            float age = Time.unscaledTime - bossReceivedAt;
            if (!IsClient || !sessionStarted || mySlot <= 0 || sinceLastRx >= PeerTimeout || applicationQuitting
                || gm == null || gm.IsLoadingLevel || gm.IsPaused || GameManager.IsReturningToBreach
                || room == null || room.area == null || bossFrames.Count == 0 || age < 0f || age > 3f
                || gm.MainCameraController == null || gm.MainCameraController.ManualControl
                || bossHostManualCamera || bossCameraLeaseApplied || clientBossIntro || GameManager.IsBossIntro
                || bossDeathView != null || settlementPending || settlementFinalized
                || minigameAuthority.IsActive || IsParallelPunchoutActive() || IsSequentialPastTransitionLocked()
                || CoopPastDuelOwnsCamera() || !CanCreateEnemyDummies()) return false;

            // Unlike the Dragun lease, PastScene and RatMech can own live combat.
            if (pastSceneActive) return !clientMechCameraApplied && CanFocusPastSceneBoss();
            if (clientMechCameraApplied) return CanFocusRatMech(room);
            // A remote player can wake a boss without changing the host's zoom/lock.
            return activeZoomLeases == 0 || activeZoomLeases == ZoomLeaseBossCombat;
        }

        private void TickClientBossFocus(GameManager gm)
        {
            RoomHandler room = gm != null && gm.PrimaryPlayer != null ? gm.PrimaryPlayer.CurrentRoom : null;
            if (!CanUseClientBossFocus(gm, room)) { clientBossFocus.Clear(); return; }

            clientBossFocus.Begin(gm.MainCameraController, room);
            foreach (BossFrame frame in bossFrames.Values)
            {
                // Bit 1 is the active health bar (including remote combat); bit 0 is intro.
                // Replica ParentRoom can be null, so use the verified frame's room and floor.
                EnemyState state;
                if (frame.room != room.area.basePosition || (frame.flags & 3) != 2 || frame.health <= 0f
                    || IsEnemyTombstoned(frame.id) || bossChildrenRetirements.ContainsKey(frame.id)
                    || !enemyStates.TryGetValue(frame.id, out state) || state.floor != myFloor
                    || state.clientTerminal || state.deathObserved) continue;
                AIActor actor = state.actor;
                if (actor == null || !actor.gameObject.activeInHierarchy || actor.healthHaver == null
                    || actor.healthHaver.IsDead || (actor.ParentRoom != null && actor.ParentRoom != room)) continue;

                // Already owned by child-pose replay or TickClientBossArenaPlay.
                if (actor.GetComponent<DraGunController>() != null || actor.GetComponent<DraGunIntroDoer>() != null
                    || actor.GetComponent<AdvancedDraGunIntroDoer>() != null || actor.GetComponent<AgunimIntroDoer>() != null)
                    continue;

                MetalGearRatIntroDoer mech = actor.GetComponent<MetalGearRatIntroDoer>();
                if (mech != null)
                {
                    if (!clientMechCameraApplied) continue; // Never revive it under the ordinary combat lease.
                    // MoveBehavior animates "camera point", but only the serialized
                    // head is registered by ModifyCamera. Do not guess or move a child.
                    clientBossFocus.Keep(mech.head);
                }
                else if (clientMechCameraApplied) continue;
                MegalichIntroDoer lich = actor.GetComponent<MegalichIntroDoer>();
                if (lich != null) clientBossFocus.Keep(lich.head);
                clientBossFocus.KeepGeneric(actor.GetComponent<GenericIntroDoer>());
            }
            clientBossFocus.Prune(false);
        }

        // #2359 F2: the client freezes the gameplay head. Only an accepted child
        // pose may drive this display-only point, never the name or a roar dummy.
        private bool CanFocusDragunHead(GameManager gm, int id)
        {
            if (!IsClient || !sessionStarted || !bossCombatViewLeaseApplied || activeZoomLeases != ZoomLeaseBossCombat
                || gm == null || gm.IsLoadingLevel || gm.IsPaused || GameManager.IsReturningToBreach
                || GameManager.IsBossIntro || clientBossIntro || bossDeathView != null || pastSceneActive
                || minigameAuthority.IsActive || IsParallelPunchoutActive() || clientMechCameraApplied
                || bossHostManualCamera || bossCameraLeaseApplied || gm.MainCameraController == null
                || gm.MainCameraController.ManualControl || !CanCreateEnemyDummies()) return false;

            RoomHandler room = gm.PrimaryPlayer != null ? gm.PrimaryPlayer.CurrentRoom : null;
            BossFrame frame;
            BossChildrenFrame pose;
            EnemyState state;
            float now = Time.unscaledTime;
            return room != null && room.area != null && now >= bossReceivedAt && now - bossReceivedAt <= 3f
                && bossFrames.TryGetValue(id, out frame) && frame.room == room.area.basePosition
                && (frame.flags & 1) == 0 && frame.health > 0f
                && !bossChildrenRetirements.ContainsKey(id) && !IsEnemyTombstoned(id)
                && enemyStates.TryGetValue(id, out state) && !state.clientTerminal && state.actor != null
                && state.actor.gameObject.activeInHierarchy && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead
                && bossChildrenFrames.TryGetValue(id, out pose) && pose.packet != null
                && now >= pose.receivedAt && now - pose.receivedAt <= 3f;
        }

        private bool UpdateDragunHeadFocus(int id, Vector3 position)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (!CanFocusDragunHead(gm, id)) return false;
            CameraController camera = gm.MainCameraController;
            if (dragunClientHeadId != id || dragunClientHeadCamera != camera || dragunClientHeadFocus == null)
            {
                ClearDragunHeadFocus();
                dragunClientHeadId = id;
                dragunClientHeadCamera = camera;
                dragunClientHeadFocus = new GameObject("EtgmDragunHeadFocus");
                dragunClientHeadFocus.transform.position = position;
                camera.AddFocusPoint(dragunClientHeadFocus);
            }
            else dragunClientHeadFocus.transform.position = position;
            return true;
        }

        private void ClearDragunHeadFocus()
        {
            if (dragunClientHeadId < 0) return;
            // MainCameraController may have changed or gone away. Remove exactly
            // our managed list entry, even if Unity already invalidated the proxy.
            if (!ReferenceEquals(dragunClientHeadCamera, null) && !ReferenceEquals(dragunClientHeadFocus, null))
                dragunClientHeadCamera.RemoveFocusPoint(dragunClientHeadFocus);
            if (dragunClientHeadFocus != null) UnityEngine.Object.Destroy(dragunClientHeadFocus);
            dragunClientHeadFocus = null;
            dragunClientHeadCamera = null;
            dragunClientHeadId = -1;
        }

        private void TickBossCombatViewLease(GameManager gm)
        {
            if (gm == null || gm.MainCameraController == null) { ClearDragunHeadFocus(); return; }
            CameraController camera = gm.MainCameraController;
            RoomHandler room = gm.PrimaryPlayer != null ? gm.PrimaryPlayer.CurrentRoom : null;
            BossFrame frame = null;
            bool fresh = Time.unscaledTime - bossReceivedAt <= 3f;
            if (fresh && room != null && room.area != null)
            {
                foreach (BossFrame candidate in bossFrames.Values)
                    if (candidate.room == room.area.basePosition) { frame = candidate; break; }
            }
            bool wantPitBlock = fresh && bossesState.bossHostPitTilesBlocked && frame != null;
            if (wantPitBlock)
            {
                if (bossPitTilesAppliedRoom != room)
                {
                    if (bossPitTilesAppliedRoom != null) ApplyBossRoomPitTiles(bossPitTilesAppliedRoom, false);
                    ApplyBossRoomPitTiles(room, true);
                    bossPitTilesAppliedRoom = room;
                }
            }
            else if (bossPitTilesAppliedRoom != null)
            {
                ApplyBossRoomPitTiles(bossPitTilesAppliedRoom, false);
                bossPitTilesAppliedRoom = null;
            }
            bool otherOwnerActive = clientBossIntro || pastSceneActive || minigameAuthority.IsActive
                || IsParallelPunchoutActive() || clientMechCameraApplied;
            bool wantView = !otherOwnerActive && fresh && !gm.IsPaused && frame != null
                && (Mathf.Abs(frame.zoomTarget - 1f) > 0.01f || bossesState.bossHostLockToRoom);
            if (wantView)
            {
                if (bossRoomViewLease.TryAcquireCombatView())
                {
                    AcquireZoomLease(ZoomLeaseBossCombat, camera);
                    bossesState.bossCombatViewSavedZoom = LocalZoomBaselineTarget();
                    bossesState.bossCombatViewSavedLockToRoom = camera.LockToRoom;
                    bossCombatViewSavedFuseBomb = camera.PreventFuseBombAimOffset;
                }
                bossesState.bossCombatViewAppliedZoom = ApplyZoomLeaseRelative(ZoomLeaseBossCombat, camera,
                    frame.zoomTarget, frame.zoomTarget, false, false);
                camera.LockToRoom = bossesState.bossHostLockToRoom;
                bossesState.bossCombatViewAppliedLockToRoom = bossesState.bossHostLockToRoom;
                bool wantFuseBomb = bossesState.bossHostLockToRoom;
                camera.PreventFuseBombAimOffset = wantFuseBomb;
                bossCombatViewAppliedFuseBomb = wantFuseBomb;
                if (dragunClientHeadId >= 0 && (dragunClientHeadCamera != camera
                    || !CanFocusDragunHead(gm, dragunClientHeadId))) ClearDragunHeadFocus();
                return;
            }
            ReleaseBossCombatViewLease(gm, otherOwnerActive);
        }

        private void ClearBossCameraLeaseOnDisconnect()
        {
            bossHostManualCamera = false;
            bossesState.bossHostLockToRoom = false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (bossCameraLeaseApplied)
            {
                bossCameraLeaseApplied = false;
                CameraController camera = gm != null ? gm.MainCameraController : null;
                if (camera != null && bossDeathView == null && !clientBossIntro)
                {
                    if (camera.OverridePosition == bossCameraLeaseAppliedPosition || !bossesState.bossCameraLeaseSavedManual)
                        camera.OverridePosition = bossCameraLeaseSavedPosition;
                    if (camera.ManualControl)
                        camera.SetManualControl(false, false);
                    camera.StartTrackingPlayer();
                }
            }
            ReleaseBossCombatViewLease(gm, false);
        }

        private void ReleaseBossCombatViewLease(GameManager gm, bool yieldedToOtherOwner)
        {
            ClearDragunHeadFocus();
            if (!bossRoomViewLease.TryReleaseCombatView()) return;
            CameraController camera = (gm != null) ? gm.MainCameraController : null;
            ReleaseZoomLease(ZoomLeaseBossCombat, camera, false, yieldedToOtherOwner);
            if (yieldedToOtherOwner || camera == null) return;
            if (bossesState.bossCombatViewSavedZoom < 0f && bossesState.bossCombatViewAppliedZoom < 0f) { }
            if (camera.LockToRoom == bossesState.bossCombatViewAppliedLockToRoom)
                camera.LockToRoom = bossesState.bossCombatViewSavedLockToRoom;
            if (camera.PreventFuseBombAimOffset == bossCombatViewAppliedFuseBomb)
                camera.PreventFuseBombAimOffset = bossCombatViewSavedFuseBomb;
        }

        private static void ApplyBossRoomPitTiles(RoomHandler room, bool blocked)
        {
            if (room == null || room.area == null || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data == null) return;
            DungeonData data = GameManager.Instance.Dungeon.data;
            int baseX = room.area.basePosition.x;
            int baseY = room.area.basePosition.y;
            int endX = baseX + room.area.dimensions.x;
            int endY = baseY + room.area.dimensions.y;
            for (int x = baseX; x < endX; x++)
            {
                for (int y = baseY; y < endY; y++)
                {
                    if (!data.CheckInBoundsAndValid(x, y)) continue;
                    CellData cell = data[x, y];
                    if (cell != null && cell.type == CellType.PIT) cell.IsPlayerInaccessible = blocked;
                }
            }
        }
    }
}
