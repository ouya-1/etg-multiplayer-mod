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
        private const byte MsgBossState = 0x70;
        private const int BossRecordSize = 104;
        private static readonly FieldInfo BossIntroRunning = AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
        private static readonly FieldInfo BossIntroPhase = AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
        private static readonly FieldInfo GullIntroRunning = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_isRunning");
        private static readonly FieldInfo GullIntroPhase = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_currentPhase");
        private static readonly FieldInfo GullIntroGun = AccessTools.Field(typeof(GatlingGullIntroDoer), "gunObject");
        private readonly Dictionary<int, BossFrame> bossFrames = new Dictionary<int, BossFrame>();
        private readonly Dictionary<int, tk2dSprite> bossIntroSprites = new Dictionary<int, tk2dSprite>();
        private readonly Dictionary<int, tk2dSprite> bossIntroGuns = new Dictionary<int, tk2dSprite>();
        private readonly Dictionary<int, ParticleSystem> bossIntroFeathers = new Dictionary<int, ParticleSystem>();
        // Gatling Gull's intro bursts feathers in native phase 11
        // ("awaken_feathered").  Clients replay the intro from the synced
        // animator sprite, so the sprites are right but the native burst never
        // ran there; the same prefabs are spawned when the replicated phase
        // first reaches 11.
        private const byte GullFeatherPhase = 11;
        private readonly Dictionary<int, byte> bossIntroPhaseSeen = new Dictionary<int, byte>();
        private long gullFeatherBursts;
        private long gullFeatherReplaySkips;
        private bool gullFeatherLogged;
        private readonly HashSet<int> shownBossPortraits = new HashSet<int>();
        private float bossSendTimer;
        private uint bossSequence;
        private float bossReceivedAt = -100f;
        private bool clientBossIntro;
        // 闸门（`sessionStarted && CanCreateEnemyDummies()`）**连续**关闭的秒数，用于把“提前释放”
        // 去抖成“持续关闭才释放”（见 `TickBossSync` 开头的注释）。
        private const float BossGateClosedRescueSeconds = 3f;
        private float bossGateClosedSeconds;
        // 去抖诊断（纯计数，不改行为、不进断言）：闸门关闭帧数 与 其中真正触发释放的次数。
        // 修复前二者逐帧相等（= 频闪）；修复后 `gateRescue` 应远小于 `gateFrames`。
        private long bossGateClosedFrames, bossGateClosedRescues;
        private bool bossSavedPreventPausing;
        private Minimap bossIntroMinimap;
        private bool bossSavedPreventMinimap;
        private float bossSavedZoomTarget = 1f;
        private float bossSavedZoomCurrent = 1f;
        private string bossBarSignature = "";
        private readonly Dictionary<HealthHaver, GameUIBossHealthController> bossBarHealth = new Dictionary<HealthHaver, GameUIBossHealthController>();
        private RoomHandler bossBarRoom;
        private long bossPortraitsShown;
        // v4 F.232 诊断（有界计数，打在 [diag] 行）：Boss 帧收包 接受/过期/非法 与"根节点不再被 Boss 帧覆写"的次数。
        private long bossRxAccepted, bossRxStale, bossRxInvalid, bossRootPinsSkipped;
        private int bossRxInvalidLogged;
        private readonly List<HealthHaver> bossScratchVisible = new List<HealthHaver>();
        private readonly StringBuilder bossScratchSignature = new StringBuilder();
        private readonly HashSet<int> bossScratchExtant = new HashSet<int>();
        private readonly List<int> bossScratchIntroIds = new List<int>();

        private string DescribeBossRx()
        {
            return "bossRx=acc:" + bossRxAccepted + "/stale:" + bossRxStale + "/bad:" + bossRxInvalid
                + "/rootSkip:" + bossRootPinsSkipped
                + "/gateFrames:" + bossGateClosedFrames + "/gateRescue:" + bossGateClosedRescues;
        }

        private sealed class BossFrame
        {
            public int id;
            public byte flags;
            public byte phase;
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
            // Boss 本体的 `sprite.color`（RGBA）。原生入场会把 Boss 从暗色**淡入**到常色；复制体不跑
            // 原生演出 ⇒ 颜色停在初始值（实测：主机 Boss 亮、客户端 Boss 暗）。逐帧镜像即同色。
            public Color color;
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

        private void BroadcastBossState()
        {
            List<BossFrame> frames = new List<BossFrame>();
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
            {
                AIActor actor = entry.Value.actor;
                if (actor == null || actor.healthHaver == null || !actor.healthHaver.HasHealthBar
                    || actor.healthHaver.IsDead || actor.ParentRoom == null || actor.sprite == null) continue;
                BossAssembly assembly;
                bossAssemblies.TryGetValue(NetworkRoomKey(actor.ParentRoom.area.basePosition), out assembly);
                GenericIntroDoer intro = BossStateIntro(actor, assembly);
                GatlingGullIntroDoer gull = actor.GetComponent<GatlingGullIntroDoer>();
                bool running = intro != null ? (bool)BossIntroRunning.GetValue(intro)
                    : gull != null && (bool)GullIntroRunning.GetValue(gull);
                GameUIBossHealthController ui = BossController(actor.healthHaver);
                BossFrame frame = new BossFrame();
                frame.id = entry.Key;
                frame.flags = (byte)((running ? 1 : 0) | (ui != null && ui.IsActive && actor.HasBeenEngaged ? 2 : 0)
                    | (actor.sprite.renderer.enabled ? 4 : 0) | (gull != null ? 8 : 0));
                frame.phase = intro != null ? (byte)Convert.ToInt32(BossIntroPhase.GetValue(intro))
                    : gull != null ? (byte)(int)GullIntroPhase.GetValue(gull) : (byte)0;
                frame.room = actor.ParentRoom.area.basePosition;
                frame.health = actor.healthHaver.GetCurrentHealth();
                frame.maximum = actor.healthHaver.GetMaxHealth();
                frame.camera = GameManager.Instance.MainCameraController.transform.position;
                // 演出期镜头缩放（原生 `CameraController`）：目标值 + 当前值一起发，客户端逐帧对齐。
                frame.zoomTarget = GameManager.Instance.MainCameraController.OverrideZoomScale;
                frame.zoomCurrent = GameManager.Instance.MainCameraController.CurrentZoomScale;
                frame.height = actor.sprite.HeightOffGround;
                frame.scale = actor.transform.localScale.y;
                frame.spriteOffset = actor.sprite.transform.localPosition;
                frame.color = actor.sprite.color;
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
                tk2dSprite shadow = actor.ShadowObject != null ? actor.ShadowObject.GetComponent<tk2dSprite>() : null;
                if (shadow != null)
                {
                    frame.shadowPosition = shadow.transform.position;
                    frame.shadowSprite = shadow.spriteId;
                    frame.shadowHeight = shadow.HeightOffGround;
                    if (shadow.renderer.enabled) frame.flags |= 64;
                }
                frames.Add(frame);
                if (frames.Count == 12) break;
            }
            byte[] packet = new byte[12 + frames.Count * BossRecordSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgBossState;
            packet[6] = (byte)frames.Count;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(++bossSequence), 0, packet, 8, 4);
            for (int i = 0; i < frames.Count; i++)
            {
                BossFrame frame = frames[i];
                int offset = 12 + i * BossRecordSize;
                Array.Copy(BitConverter.GetBytes((ushort)frame.id), 0, packet, offset, 2);
                packet[offset + 2] = frame.flags;
                packet[offset + 3] = frame.phase;
                Array.Copy(BitConverter.GetBytes((short)frame.room.x), 0, packet, offset + 4, 2);
                Array.Copy(BitConverter.GetBytes((short)frame.room.y), 0, packet, offset + 6, 2);
                float[] values = new float[] { frame.health, frame.maximum, frame.camera.x, frame.camera.y,
                    frame.height, frame.scale, frame.spriteOffset.x, frame.spriteOffset.y };
                for (int n = 0; n < values.Length; n++)
                    Array.Copy(BitConverter.GetBytes(values[n]), 0, packet, offset + 8 + n * 4, 4);
                Array.Copy(BitConverter.GetBytes(frame.introSprite), 0, packet, offset + 40, 4);
                Array.Copy(BitConverter.GetBytes(frame.introPosition.x), 0, packet, offset + 44, 4);
                Array.Copy(BitConverter.GetBytes(frame.introPosition.y), 0, packet, offset + 48, 4);
                Array.Copy(BitConverter.GetBytes(frame.introPosition.z), 0, packet, offset + 52, 4);
                Array.Copy(BitConverter.GetBytes(frame.gunSprite), 0, packet, offset + 56, 4);
                Array.Copy(BitConverter.GetBytes(frame.introHeight), 0, packet, offset + 60, 4);
                Array.Copy(BitConverter.GetBytes(frame.shadowPosition.x), 0, packet, offset + 64, 4);
                Array.Copy(BitConverter.GetBytes(frame.shadowPosition.y), 0, packet, offset + 68, 4);
                Array.Copy(BitConverter.GetBytes(frame.shadowSprite), 0, packet, offset + 72, 4);
                Array.Copy(BitConverter.GetBytes(frame.shadowHeight), 0, packet, offset + 76, 4);
                Array.Copy(BitConverter.GetBytes(frame.zoomTarget), 0, packet, offset + 80, 4);
                Array.Copy(BitConverter.GetBytes(frame.zoomCurrent), 0, packet, offset + 84, 4);
                Array.Copy(BitConverter.GetBytes(frame.color.r), 0, packet, offset + 88, 4);
                Array.Copy(BitConverter.GetBytes(frame.color.g), 0, packet, offset + 92, 4);
                Array.Copy(BitConverter.GetBytes(frame.color.b), 0, packet, offset + 96, 4);
                Array.Copy(BitConverter.GetBytes(frame.color.a), 0, packet, offset + 100, 4);
            }
            BroadcastWorldPacket(packet);
        }

        private void HandleBossState(byte[] packet)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (sequence == 0 || unchecked((int)(sequence - bossSequence)) <= 0) { bossRxStale++; return; }
            Dictionary<int, BossFrame> incoming = new Dictionary<int, BossFrame>();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = 12 + i * BossRecordSize;
                BossFrame frame = new BossFrame();
                frame.id = BitConverter.ToUInt16(packet, offset);
                frame.flags = packet[offset + 2];
                frame.phase = packet[offset + 3];
                frame.room = new IntVector2(BitConverter.ToInt16(packet, offset + 4), BitConverter.ToInt16(packet, offset + 6));
                float[] values = new float[8];
                for (int n = 0; n < values.Length; n++)
                {
                    values[n] = BitConverter.ToSingle(packet, offset + 8 + n * 4);
                    if (!IsFinite(values[n])) return;
                }
                frame.health = values[0]; frame.maximum = values[1];
                frame.camera = new Vector2(values[2], values[3]);
                frame.height = values[4]; frame.scale = values[5];
                frame.spriteOffset = new Vector2(values[6], values[7]);
                foreach (int n in new int[] { 44, 48, 52, 60, 64, 68, 76, 80, 84, 88, 92, 96, 100 })
                    if (!IsFinite(BitConverter.ToSingle(packet, offset + n))) return;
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
                if ((frame.flags & ~127) != 0 || frame.phase > ((frame.flags & 8) != 0 ? 14 : 6) || frame.health <= 0f
                    || frame.maximum < frame.health || frame.maximum > 1e8f || Mathf.Abs(frame.scale) > 100f
                    || frame.zoomTarget < 0.01f || frame.zoomTarget > 16f
                    || frame.zoomCurrent < 0.01f || frame.zoomCurrent > 16f
                    || frame.introSprite < 0 || frame.gunSprite < 0 || frame.shadowSprite < 0 || incoming.ContainsKey(frame.id))
                {
                    bossRxInvalid++;
                    if (bossRxInvalidLogged < 8)
                    {
                        bossRxInvalidLogged++;
                        LogBoth("BOSS-RX-REJECT id=" + frame.id + " flags=" + frame.flags + " phase=" + frame.phase
                            + " hp=" + frame.health + "/" + frame.maximum + " scale=" + frame.scale
                            + " zoom=" + frame.zoomTarget + "/" + frame.zoomCurrent + " dup=" + (incoming.ContainsKey(frame.id) ? 1 : 0));
                    }
                    return;
                }
                incoming[frame.id] = frame;
            }
            bossRxAccepted++;
            bossFrames.Clear();
            foreach (KeyValuePair<int, BossFrame> frame in incoming) bossFrames[frame.Key] = frame.Value;
            bossSequence = sequence;
            bossReceivedAt = Time.unscaledTime;
        }

        private void TickBossSync(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies())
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
                bossGateClosedFrames++;
                bossGateClosedSeconds += dt;
                if (bossGateClosedSeconds >= BossGateClosedRescueSeconds)
                {
                    // 越过阈值后每帧再调都是空操作（幂等），不额外加闩锁。
                    bossGateClosedRescues++;
                    EndClientBossIntro();
                }
                return;
            }
            bossGateClosedSeconds = 0f;
            if (!IsClient)
            {
                bossPartsSendTimer -= dt;
                if (bossPartsSendTimer <= 0f) { bossPartsSendTimer = 0.05f; BroadcastBossParts(); BroadcastBossChildren(); }
                bossSendTimer -= dt;
                if (bossSendTimer <= 0f) { bossSendTimer = 0.1f; BroadcastBossState(); }
                return;
            }
            GameManager gm = GameManager.Instance;
            PlayerController player = gm.PrimaryPlayer;
            // 性能（v4 F.233）：客户端每帧都走这里；原来每帧 new 一个 List/StringBuilder/HashSet，
            // 外加末尾 `new List<int>(bossIntroSprites.Keys)` ⇒ 每帧 4 次托管分配（与有没有 Boss 无关）。
            // 改为复用本类的暂存容器，语义不变。
            List<HealthHaver> visible = bossScratchVisible; visible.Clear();
            StringBuilder signature = bossScratchSignature; signature.Length = 0;
            BossFrame running = null;
            PortraitSlideSettings runningPortrait = null;
            HashSet<int> extant = bossScratchExtant; extant.Clear();
            if (Time.unscaledTime - bossReceivedAt <= 3f)
                foreach (BossFrame frame in bossFrames.Values)
                {
                    EnemyState state;
                    if (!enemyStates.TryGetValue(frame.id, out state) || state.actor == null) continue;
                    AIActor actor = state.actor;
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
                            local.x = frame.spriteOffset.x; local.y = frame.spriteOffset.y;
                            actor.sprite.transform.localPosition = local;
                        }
                        else bossRootPinsSkipped++;
                        actor.sprite.UpdateZDepth();
                    }
                    actor.transform.localScale = new Vector3(frame.scale, frame.scale, 1f);
                    DrawBossIntroActors(frame, actor);
                    TrackGullFeatherPhase(frame, actor);
                    extant.Add(frame.id);
                    if (player == null || player.CurrentRoom == null || player.CurrentRoom.area.basePosition != frame.room) continue;
                    if ((frame.flags & 1) != 0)
                    {
                        running = frame;
                        runningPortrait = BossPortraitSettings(actor, player.CurrentRoom);
                    }
                    if ((frame.flags & 2) == 0 || actor.healthHaver == null) continue;
                    HealthHaver health = actor.healthHaver;
                    if (health.GetMaxHealth() != frame.maximum) health.SetHealthMaximum(frame.maximum);
                    health.ForceSetCurrentHealth(frame.health);
                    visible.Add(health);
                    signature.Append(frame.id).Append(':').Append(health.GetInstanceID()).Append(';');
                }
            UpdateClientBossBars(visible, player != null ? player.CurrentRoom : null, signature.ToString());
            if (bossIntroSprites.Count > 0)
            {
                List<int> introIds = bossScratchIntroIds; introIds.Clear();
                foreach (int id in bossIntroSprites.Keys) introIds.Add(id);
                for (int i = 0; i < introIds.Count; i++)
                    if (!extant.Contains(introIds[i])) DestroyBossIntroActors(introIds[i]);
            }
            if (running != null)
            {
                BeginClientBossIntro();
                gm.MainCameraController.OverridePosition = running.camera.ToVector3ZUp(-10f);
                // 镜头缩放：演出会推近/拉远，客户端必须逐帧跟（原生 `CameraController.Update` 只在
                // `CurrentZoomScale != OverrideZoomScale` 时改 Pixelator 的宏像素数，所以把两个值都写成
                // 主机的读数就够，像素质感随原生路径自动跟上）。
                gm.MainCameraController.OverrideZoomScale = running.zoomTarget;
                gm.MainCameraController.CurrentZoomScale = running.zoomCurrent;
                int portraitPhase = (running.flags & 8) != 0 ? 12 : 3;
                if (running.phase == portraitPhase && runningPortrait != null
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
                foreach (ParticleSystem system in bossIntroFeathers.Values)
                    if (system != null) system.Simulate(dt, true, false);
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
            if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }
            tk2dSprite sprite;
            if (!bossIntroSprites.TryGetValue(frame.id, out sprite) || sprite == null)
            {
                sprite = CreateRocketSprite(actor.sprite, "EtgmBossIntro_" + frame.id);
                bossIntroSprites[frame.id] = sprite;
            }
            if (frame.introSprite < sprite.Collection.spriteDefinitions.Length) sprite.SetSprite(frame.introSprite);
            sprite.renderer.enabled = (frame.flags & 16) != 0;
            sprite.transform.position = frame.introPosition;
            sprite.HeightOffGround = frame.introHeight;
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

        // The phase is only tracked while the intro actually runs, so a later
        // intro (e.g. after a reconnect) starts from a clean entry.
        private void TrackGullFeatherPhase(BossFrame frame, AIActor actor)
        {
            if ((frame.flags & 9) != 9) { bossIntroPhaseSeen.Remove(frame.id); return; }
            byte seen;
            bool had = bossIntroPhaseSeen.TryGetValue(frame.id, out seen);
            bossIntroPhaseSeen[frame.id] = frame.phase;
            if (!had || seen >= GullFeatherPhase || frame.phase < GullFeatherPhase) return;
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
                bossIntroFeathers[id] = system;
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
            if (!gullFeatherLogged)
            {
                gullFeatherLogged = true;
                LogBoth("gull intro feather burst replayed on this process");
            }
        }

        private void DestroyBossIntroActors(int id)
        {            tk2dSprite sprite;
            if (bossIntroSprites.TryGetValue(id, out sprite) && sprite != null) UnityEngine.Object.Destroy(sprite.gameObject);
            if (bossIntroGuns.TryGetValue(id, out sprite) && sprite != null) UnityEngine.Object.Destroy(sprite.gameObject);
            ParticleSystem feathers;
            if (bossIntroFeathers.TryGetValue(id, out feathers) && feathers != null)
                UnityEngine.Object.Destroy(feathers.gameObject);
            bossIntroSprites.Remove(id);
            bossIntroGuns.Remove(id);
            bossIntroFeathers.Remove(id);
        }

        private void BeginClientBossIntro()
        {
            if (clientBossIntro) return;
            GameManager gm = GameManager.Instance;
            clientBossIntro = true;
            bossSavedPreventPausing = gm.PreventPausing;
            gm.PreventPausing = true;
            // 演出会改镜头缩放：先把本端自己的缩放存下来，演出结束后原样还回去（否则打完 Boss
            // 客户端会一直停在演出镜头的缩放上）。
            bossSavedZoomTarget = gm.MainCameraController.OverrideZoomScale;
            bossSavedZoomCurrent = gm.MainCameraController.CurrentZoomScale;
            GameManager.IsBossIntro = true;
            gm.PrimaryPlayer.SetInputOverride("etgm-boss-intro");
            BraveTime.RegisterTimeScaleMultiplier(0f, gameObject);
            gm.MainCameraController.StopTrackingPlayer();
            gm.MainCameraController.SetManualControl(true, false);
            GameUIRoot.Instance.HideCoreUI("etgm-boss-intro");
            GameUIRoot.Instance.ToggleLowerPanels(false, false, "etgm-boss-intro");
            bossIntroMinimap = Minimap.Instance;
            if (bossIntroMinimap != null)
            {
                bossSavedPreventMinimap = bossIntroMinimap.TemporarilyPreventMinimap;
                bossIntroMinimap.ToggleMinimap(false);
                bossIntroMinimap.TemporarilyPreventMinimap = true;
            }
        }

        private void EndClientBossIntro()
        {
            if (!clientBossIntro) return;
            clientBossIntro = false;
            if (bossIntroMinimap != null)
                bossIntroMinimap.TemporarilyPreventMinimap = bossSavedPreventMinimap;
            bossIntroMinimap = null;
            BraveTime.ClearMultiplier(gameObject);
            GameManager.IsBossIntro = false;
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            gm.PreventPausing = bossSavedPreventPausing;
            if (gm.PrimaryPlayer != null) gm.PrimaryPlayer.ClearInputOverride("etgm-boss-intro");
            if (gm.MainCameraController != null)
            {
                gm.MainCameraController.StartTrackingPlayer();
                gm.MainCameraController.SetManualControl(false);
                // 还回演出前的缩放（见 `BeginClientBossIntro` 的存档）。
                gm.MainCameraController.OverrideZoomScale = bossSavedZoomTarget;
                gm.MainCameraController.CurrentZoomScale = bossSavedZoomCurrent;
            }
            if (GameUIRoot.Instance != null)
            {
                GameUIRoot.Instance.bossController.EndBossPortraitEarly();
                GameUIRoot.Instance.ToggleLowerPanels(true, false, "etgm-boss-intro");
                GameUIRoot.Instance.ShowCoreUI("etgm-boss-intro");
            }
        }

        private void UpdateClientBossBars(List<HealthHaver> visible, RoomHandler room, string signature)
        {
            if (GameUIRoot.Instance == null) return;
            bool removalsOnly = room == bossBarRoom;
            foreach (HealthHaver health in visible)
            {
                GameUIBossHealthController previous;
                if (!bossBarHealth.TryGetValue(health, out previous) || previous != BossController(health))
                    removalsOnly = false;
            }
            if (removalsOnly && signature == bossBarSignature) return;
            // Native deregistration preserves a dead member's empty segment until the encounter ends.
            if (removalsOnly && visible.Count > 0)
            {
                foreach (KeyValuePair<HealthHaver, GameUIBossHealthController> entry in bossBarHealth)
                    if (!visible.Contains(entry.Key) && entry.Value != null)
                        entry.Value.DeregisterBossHealthHaver(entry.Key);
            }
            else
            {
                ClearBossBars();
                foreach (HealthHaver health in visible)
                {
                    GameUIBossHealthController ui = BossController(health);
                    string name = BossHealthBarName(health, room);
                    if (ui != null) ui.RegisterBossHealthHaver(health, name);
                }
            }
            bossBarHealth.Clear();
            foreach (HealthHaver health in visible) bossBarHealth[health] = BossController(health);
            bossBarRoom = room;
            bossBarSignature = signature;
        }

        private static void ClearBossBars()
        {
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null) return;
            ui.bossController.DisableBossHealth();
            ui.bossController2.DisableBossHealth();
            ui.bossControllerSide.DisableBossHealth();
        }

        private void ClearBossState()
        {
            ClearBossDeathView();
            EndClientBossIntro();
            ClearBossChildren();
            foreach (int id in new List<int>(bossIntroSprites.Keys)) DestroyBossIntroActors(id);
            if (IsClient && bossBarSignature != "") ClearBossBars();
            bossBarSignature = "";
            bossBarHealth.Clear();
            bossBarRoom = null;
            bossFrames.Clear();
            shownBossPortraits.Clear();
            bossSequence = 0;
            bossSendTimer = 0f;
            bossReceivedAt = -100f;
        }
    }
}
