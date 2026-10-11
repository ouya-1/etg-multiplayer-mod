using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-12（同伴/宠物/随从 16 种）+ P5-13（Guon 石 / 环绕体）——**各端本地重建表现**。
    //
    // ── 用户裁定（2026-09-20）────────────────────────────────────────────
    // 不做主机权威模拟、不造远端 `PlayerController` 代理主体；只保证"别人的屏幕上能看到、
    // 行为与动画表现正确"。于是本文件只做一件事：**持有端上报身份 + 动画格 + 相位，其余各端用
    // 同一个原生预制体在本地重建一份纯表现副本**。
    //
    // ── 为什么必须走这条路（源码判据）────────────────────────────────────
    // 原生的同伴只有一条管线（4 个入口都汇到它）：
    //   道具 → `EnemyDatabase.GetOrLoadByGuid(guid)` → Instantiate AIActor(预制体)
    //   → `GetOrAddComponent<CompanionController>()` → `CompanionController.Initialize(PlayerController)`
    //   → `owner.companions.Add(base.aiActor)`（`decompiled/CompanionController.cs:94-153`）
    //   入口：`CompanionItem.cs:46-84`、`MulticompanionItem.cs:30-45`、
    //         `CompanionSynergyProcessor.cs:32-46`、`ActiveSummonItem.cs:48-60`
    // 那个 `PlayerController` 只存在于**持有者自己那一端**：主机对远端玩家只有 ghost
    // （`MakeGhost` 销毁除 tk2d 视觉栈以外的全部 MonoBehaviour，`src/EtgMultiplayerMod.cs:3294-3309`），
    // 而 `CompanionFollowPlayerBehavior` 一旦拿不到 `aiActor.CompanionOwner` 就会**回退跟随
    // `GameManager.Instance.PrimaryPlayer`**（`decompiled/CompanionFollowPlayerBehavior.cs:68-71,129-132`）
    // ⇒ 在别的端用原生逻辑重建，远端玩家的所有同伴都会跟着**本机玩家**跑。
    // 所以本模块自己驱动位置/动画，并把原生预制体上除视觉以外的组件全部销毁：
    //   · `AIActor`/`HealthHaver`/`SpeculativeRigidbody`/`AIBulletBank`/`AIShooter`/
    //     `BehaviorSpeculator`/`CompanionController` 全销毁 ⇒ **不参与权威判定、不产生伤害/掉落、不挡子弹**；
    //   · Collider/Rigidbody 全销毁 ⇒ 与 ghost 同判据：不吃子弹、不推人；
    //   · `tk2dSpriteAnimator` 保留但**禁用**，由本模块按持有端上报的 (clip, frame) 逐帧贴图
    //     —— 原生帧上挂着动画事件（音效/VFX/行为），敌人副本也是同一个判据
    //     （"never replay native AI or animation events"，`src/EtgMultiplayerMod.cs:1920-1924`）；
    //     两次上报之间按 clip 自己的 `fps`/`wrapMode` 本地推进（`decompiled/tk2dSpriteAnimationClip.cs:5-27`），
    //     于是动画观感不取决于采样率。
    //   · 跟随目标的**回退坑**在这里被彻底绕开：副本没有 `CompanionController`、没有行为树，
    //     位置由本模块朝"那名远端玩家的锚点"驱动。
    //
    // ── Guon 石（P5-13）与"挡弹"的判断 ──────────────────────────────────
    // Guon 的代码族是 `IounStoneOrbitalItem : PlayerOrbitalItem`（`decompiled/IounStoneOrbitalItem.cs:5`），
    // 每个物品挂在 `PlayerOrbitalItem.OrbitalPrefab`（`PlayerOrbital`）上，由
    // `PlayerOrbitalItem.CreateOrbital` 实例化并 `Initialize(owner)`（`PlayerOrbitalItem.cs:36-54,164-173`、
    // `PlayerOrbital.cs:127-152`）。"转速 2 倍/距离更远"（Blue）与分层全部是**预制体字段**
    // （`PlayerOrbital.orbitRadius:31`、`orbitDegreesPerSecond:33`；分层判据
    // `CalculateTargetTier:106-124`）⇒ 本模块一律**从预制体读值 / 从持有端上报读相位**，
    // 不硬编码任何一种 Guon。
    //
    // **挡弹属玩法判定，不是表现**：敌方子弹在与 `PlayerHitBox` 层相撞时命中环绕体的
    // `SpeculativeRigidbody`（层矩阵 `decompiled/CollisionLayerMatrix.cs:12`：Projectile 行含
    // PlayerHitBox；环绕体就在该层），弹体侧 `Projectile.OnRigidbodyCollision` 用
    // `otherRigidbody.GetComponent<PlayerOrbital>()` 判出"撞的是石"（`decompiled/Projectile.cs:2026`），
    // 因此**禁止反弹**（:2093）并走 `HandleNormalProjectileDeath(..., allowProjectileSpawns:false)`
    // （:2164、:2337）——弹体是**真的被销毁**，任何观察 projectile 集合的对端都看得见；
    // `BulletScript` 弹同理（`decompiled/Brave.BulletScript/Bullet.cs:277-279`）。
    // 而本 mod 的敌方子弹由**主机**捕获并广播（`src/EtgMultiplayerProjectiles.cs:70-80,203-230`），
    // 客户端副本只是被快照驱动的画像。⇒ 取舍：
    //   · 持有者**本端**的挡弹是原生行为，原样成立（不需要本模块做任何事）；
    //   · 其余端上用一份"没有碰撞体、不参与模拟"的表现副本去挡弹，只会在本地**吃掉权威端仍然
    //     存在的弹体**（下一拍快照又把它建回来 ⇒ 闪烁/跳变），或在主机上凭空造出第二个权威。
    //     ⇒ 本模块**只呈现环绕与动画，不重建挡弹**：这份副本恒有 0 个碰撞体，
    //     诊断行里的 `blocked=0` 就是这条判据的可验证形态。
    //
    // ── 覆盖判据（结构式，不依赖资产名）──────────────────────────────────
    //   kind=1 `AIActor` 同伴：枚举 `PlayerController.companions`（`decompiled/PlayerController.cs:183`；
    //     16 种里所有存在的同伴最终都落在这个列表，`CompanionController.cs:152`），身份取
    //     `AIActor.EnemyGuid`（`AIActor.cs:78`）；接收端用 `EnemyDatabase.GetOrLoadByGuid` 还原
    //     —— 与游戏自己 `CompanionItem.cs:75` 完全同一个入口。
    //   kind=2 环绕体：枚举 `PlayerController.orbitals`（`PlayerController.cs:177`），只接受
    //     `PlayerOrbital` 且 `SourceItem != null`（`PlayerOrbital.cs:83`，由
    //     `PlayerOrbitalItem.CreateOrbital` 回填），身份取物品 id ⇒ 接收端
    //     `PickupObjectDatabase.GetById(id) as PlayerOrbitalItem` 的 `OrbitalPrefab`。
    //     9 种 Guon 全在此族内（含神龛发的 Glass Guon，id 565，走
    //     `ShrineBenefit.cs:156-157` → 物品 `Pickup` ⇒ `SourceItem` 一定非空）。
    // 不在上述两类里的（`PlayerOrbitalFollower`、`HoveringGunController`、`SourceItem == null`
    // 的环绕体、不入 `companions` 的裸召唤物如 MicroCucco）不重建、只计数
    // （`skippedKind`/`skippedId`），原因见各自注释。
    public partial class EtgMultiplayerPlugin
    {
        // ---- 线上布局（真源在 `CompanionsWire`，此处只做别名）----
        private const byte MsgCompanionState = CompanionsWire.MsgState;   // 0x9E 持有端 -> 主机 -> 全体
        private const byte MsgCompanionEnds = CompanionsWire.MsgEnds;     // 0x9F 同上（显式移除）
        private const byte CompanionKindActor = CompanionsWire.KindActor;
        private const byte CompanionKindOrbital = CompanionsWire.KindOrbital;
        private const byte CompanionKindOrbitalUpgrade = CompanionsWire.KindOrbitalUpgrade;

        private static bool IsCompanionOrbital(byte kind)
        {
            return kind == CompanionKindOrbital || kind == CompanionKindOrbitalUpgrade;
        }
        private static readonly System.Reflection.FieldInfo companionOrbitalInstanceField =
            typeof(PlayerOrbitalItem).GetField("m_extantOrbital", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.FieldInfo companionOrbitalUpgradeField =
            typeof(PlayerOrbitalItem).GetField("m_synergyUpgradeActive", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private byte CompanionOrbitalKind(PlayerOrbital orbital)
        {
            for (int i = 0; i < companionLocalLive.Count; i++)
                if (companionLocalLive[i].target == orbital
                    && companionLocalLive[i].itemId == orbital.SourceItem.PickupObjectId)
                    return companionLocalLive[i].kind;
            if (companionOrbitalInstanceField == null || companionOrbitalUpgradeField == null) return 0;
            if (companionOrbitalInstanceField.GetValue(orbital.SourceItem) as GameObject != orbital.gameObject) return 0;
            return (bool)companionOrbitalUpgradeField.GetValue(orbital.SourceItem)
                ? CompanionKindOrbitalUpgrade : CompanionKindOrbital;
        }

        private sealed class CompanionCursor
        {
            public Peer owner;
            public Guid session;
            public uint epoch, binding, sequence;
            public int floor;
        }
        private readonly Dictionary<int, CompanionCursor> companionCursors = new Dictionary<int, CompanionCursor>();

        // 一拍全量表的节拍。条目少（≤ 20）且稳态每条 10 字节 ⇒ ~8 Hz 的最坏带宽远低于姿态通道；
        // 变化（新增/消失）时立即补发，所以"拿到同伴"是当拍可见的。
        private const float CompanionStateInterval = 0.12f;
        // 身份定义在条目出现后的这段时间里随每一拍重发（丢掉一拍不至于让对端永远认不出它）。
        private const float CompanionDefinitionResendSeconds = 2f;
        private const float CompanionIdentityGraceSeconds = 15f;
        private const int CompanionIdentityCapacity = CompanionsWire.MaxRecords * 2;
        // 全量表里某 key 不再出现 ⇒ 宽限期后清理（容忍丢一拍 + 主机中继延迟）。
        private const float CompanionProxyGraceSeconds = 1.6f;
        // 持有端这一拍没上报（链路断了）就整槽清掉，与 ghost 的 3s 判据一致。
        private const float CompanionPeerGoneSeconds = 3f;
        private const float CompanionDiagnosticInterval = 2f;
        // 每收到一拍，环绕相位朝持有端的方位角挪这么多（其余时间本地推进）⇒ 滞后的一拍不会让石头跳。
        private const float CompanionPhaseBlend = 0.3f;
        // `PlayerController.CenterPosition` 相对 `transform.position` 的竖直偏移缺省值；正常情况下用
        // 生命体征通道里那具身体的真实 `hitboxOffset`（`src/EtgMultiplayerVitals.cs:246`）。
        private const float CompanionAnchorFallbackY = 0.5f;
        private const float CompanionMinSpeed = 1f;
        private const float CompanionOrbitQuantum = 0.0625f;

        // ── 持有端（本机玩家）的状态 ────────────────────────────────────────
        private sealed class LocalCompanion
        {
            public uint key;
            public byte kind;
            public UnityEngine.Object target;   // AIActor 或 PlayerOrbital
            public string guid = "";
            public int itemId;
            public long stamp;
            public float spawnedAt;
            public byte clip;
            public byte frame;
            public byte angle;
            public byte flags;
            // 身份定义的字节（每个 key 只算一次：guid/itemId 在这个 key 的寿命里不变）——
            // 发送路径每 0.12s 走两遍（算长度 / 写），不缓存就是每拍两次小数组分配。
            public byte[] definition;
            public int definitionLength;
        }

        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        private readonly List<LocalCompanion> companionLocalPool = new List<LocalCompanion>();
        private readonly List<uint> companionRemovedKeys = new List<uint>();
        private long companionTick;
        private uint nextCompanionKey;
        private uint companionSequence;
        private float companionStateTimer;
        private float companionNextDefinitionAt;
        private float companionDiagnosticTimer;
        private int companionFloor = -1;

        // ── 接收端（其它槽位）的表现副本 ───────────────────────────────────
        private sealed class CompanionProxy
        {
            public int slot;
            public uint key;
            public byte kind;
            public string guid = "";
            public int itemId;
            public bool hasDefinition;
            public float nextBuildAt;
            public GameObject go;
            public tk2dBaseSprite sprite;
            public tk2dSpriteAnimationClip[] clips;
            public tk2dSpriteAnimationClip clip;
            public int frame;
            public float frameClock;
            public int pingPongPosition;
            public int appliedFrame = -1;
            public Vector2 pos;
            public Vector2 orbitAverage;
            public float orbitPhase;
            public bool orbitPhaseSet;
            public bool orbitSamplePending;
            public float orbitSampleTime;
            public byte wireAngle;
            public bool flip;
            public bool visible = true;
            public float lastStateAt;
            public float catchUpTime;
            public byte wireClip;
            public byte wireFrame;
            public float spreadAngle;
            public float lastFacingX;
            public long framesApplied;
            // 预制体上读来的原生参数（kind=1 跟随参数 / kind=2 环绕参数）
            public float idealRadius = 3f;
            public float catchUpRadius = 7f;
            public float walkSpeed = 6f;
            public float catchUpSpeed = 7f;
            public float catchUpMaxSpeed = 10f;
            public float catchUpAccelTime = 5f;
            public float orbitRadius = 3f;
            public float orbitSpeed = 90f;
            public bool shouldRotate = true;
            public float perfectOrbitalFactor;
            public float sinWavelength = 3f;
            public float sinAmplitude = 1f;
            public bool sineMotion;
        }

        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies =
            new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private readonly List<int> companionScratchSlots = new List<int>();
        private readonly List<uint> companionScratchKeys = new List<uint>();
        // 身份 -> 预制体（含"查过但没有"，避免每拍重查数据库并刷日志）。
        private readonly Dictionary<string, GameObject> companionPrefabs = new Dictionary<string, GameObject>();
        private readonly HashSet<string> companionPrefabMissing = new HashSet<string>();

        private long companionStatesSent, companionEntriesSent, companionEndsSent, companionStateReceived,
            companionEndsReceived, companionRelayed, companionSpawned, companionDestroyed, companionStateRejected,
            companionDefinitionPending, companionSkippedKind, companionSkippedUnidentified, companionEntryOverflow,
            companionPrefabUnresolved;
        // 上面两个 skipped* 是**累计观测量**（每拍把同一个跳过的条目再数一次），不是"当前有几个"：
        // 与 `P5-5` 的 `*Ticks` 计数同例。诊断行里的 `local=`/`proxies=` 才是实时量。
        private int companionProxiesLive;
        private string companionLastEvent = "none";
        private long companionStartupLogged;

        // ═══════════════════════════════════════════════════════════════════
        // 每帧入口（由 `EtgMultiplayerMod.cs` 的每帧 tick 调用一次）
        // ═══════════════════════════════════════════════════════════════════
        private void TickCompanions(float dt)
        {
            if (companionStartupLogged == 0)
            {
                companionStartupLogged = 1;
                LogBoth("Companion presentation: native prefabs rebuilt locally per owner report,"
                    + " no gameplay components, no colliders (blocking stays owner-side).");
            }
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (floor != companionFloor)
            {
                // 换层：原生会把每份同伴/环绕体销毁重建（`CompanionItem.cs:171-178`、
                // `PlayerOrbitalItem.cs:175-179`），key 必然全换 ⇒ 两边一起清，不留悬空的旧副本。
                ClearCompanionProxies("floor " + companionFloor + "->" + floor);
                ReleaseLocalCompanions("floor change");
                companionFloor = floor;
            }
            if (!sessionStarted)
            {
                ClearCompanionProxies("session closed");
                ReleaseLocalCompanions("session closed");
                ReportCompanionDiagnostics(dt, false);
                return;
            }
            bool localReady = CompanionLocalReady();
            if (localReady) RefreshLocalCompanions();
            else ReleaseLocalCompanions("local player not in play");
            SendCompanionChannel(dt, localReady);
            TickCompanionProxies(dt);
            ReportCompanionDiagnostics(dt, localReady);
        }

        // 本机玩家此刻是否处在一个"它的同伴值得上报"的状态。这里**不**用 `LocalVitalsReady()`：
        // 它要求 `!GameManager.Instance.IsFoyer`，而同伴在裂隙（大厅）里本来就在（Dog 等），
        // 那条门禁会让大厅里的同伴在其他三端不可见。判据只留"会话已开 + 有本机玩家 + 不在载入中"。
        private bool CompanionLocalReady()
        {
            if (!sessionStarted) return false;
            if (IsClient ? mySlot <= 0 : !hosting) return false;
            if (ClientRecoveryBlocked) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.PrimaryPlayer == null) return false;
            return true;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 持有端：枚举本机玩家的同伴与环绕体，分配稳定 key
        // ═══════════════════════════════════════════════════════════════════
        private void RefreshLocalCompanions()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            companionTick++;
            long stamp = companionTick;
            int previous = companionLocalLive.Count;
            companionRemovedKeys.Clear();

            // 环绕体先枚举：顺序 = `player.orbitals` 的创建顺序。接收端的相位直接来自持有端上报的
            // 实际方位角（含分层与同层均分），所以这里只要求"稳定"，不要求复算原生 tier。
            List<IPlayerOrbital> orbitals = player.orbitals;
            for (int i = 0; i < orbitals.Count; i++)
            {
                IPlayerOrbital entry = orbitals[i];
                PlayerOrbital orbital = entry as PlayerOrbital;
                if (orbital == null)
                {
                    // `HoveringGunController`（`HoveringGunController.cs:5`）也实现 `IPlayerOrbital`
                    // 并把自己塞进 `orbitals`（:92-96），但它的身份（哪件道具/哪把枪）不写在自身
                    // 可读字段里 ⇒ 无法在接收端还原出"同一份预制体"，只计数。
                    // `PlayerOrbitalFollower` 走的是另一张表（`PlayerController.cs:180`），不在本循环。
                    companionSkippedKind++;
                    continue;
                }
                if (orbital.SourceItem == null || orbital.SourceItem.PickupObjectId <= 0)
                {
                    // 没有来源物品就没有可上线的身份（接收端要按物品 id 找 `OrbitalPrefab`）。
                    companionSkippedUnidentified++;
                    continue;
                }
                byte kind = CompanionOrbitalKind(orbital);
                if (kind == 0) { companionSkippedUnidentified++; continue; }
                MarkLocalCompanion(orbital, kind, "", orbital.SourceItem.PickupObjectId, stamp);
            }

            List<AIActor> companions = player.companions;
            for (int i = 0; i < companions.Count; i++)
            {
                AIActor actor = companions[i];
                if (actor == null) continue;
                string guid = actor.EnemyGuid;
                if (string.IsNullOrEmpty(guid))
                {
                    companionSkippedUnidentified++;
                    continue;
                }
                MarkLocalCompanion(actor, CompanionKindActor, guid, 0, stamp);
            }

            // 这一拍没被标到的条目 = 在持有端已经不存在（死亡/丢弃/换同伴/换层重建）。
            for (int i = companionLocalLive.Count - 1; i >= 0; i--)
            {
                LocalCompanion entry = companionLocalLive[i];
                if (entry.stamp == stamp) continue;
                companionRemovedKeys.Add(entry.key);
                companionLocalLive.RemoveAt(i);
                companionLocalPool.Add(entry);
            }
            if (companionLocalLive.Count != previous || companionRemovedKeys.Count > 0)
                companionStateTimer = 0f;   // 变化当拍就发，不等节拍
        }

        private void MarkLocalCompanion(UnityEngine.Object target, byte kind, string guid, int itemId, long stamp)
        {
            for (int i = 0; i < companionLocalLive.Count; i++)
            {
                LocalCompanion existing = companionLocalLive[i];
                if (existing.stamp == stamp) continue;
                // Unity 的 `==` 重载让"已销毁"的比较为真，所以这里能把"销毁"与"换成另一个实例"分开。
                if (existing.target != target || existing.kind != kind || existing.itemId != itemId
                    || !string.Equals(existing.guid, guid ?? "", StringComparison.Ordinal)) continue;
                existing.stamp = stamp;
                ReadLocalCompanionState(existing, kind);
                return;
            }
            if (companionLocalLive.Count >= CompanionsWire.MaxRecords)
            {
                companionEntryOverflow++;
                return;
            }
            LocalCompanion entry;
            if (companionLocalPool.Count > 0)
            {
                entry = companionLocalPool[companionLocalPool.Count - 1];
                companionLocalPool.RemoveAt(companionLocalPool.Count - 1);
            }
            else entry = new LocalCompanion();
            companionLocalLive.Add(entry);
            entry.key = AllocateCompanionKey();
            entry.kind = kind;
            entry.target = target;
            entry.guid = guid != null ? guid : "";
            entry.itemId = itemId;
            entry.stamp = stamp;
            entry.spawnedAt = Time.unscaledTime;
            entry.clip = 0;
            entry.frame = 0;
            entry.angle = 0;
            entry.flags = CompanionsWire.FlagVisible;
            PrepareCompanionDefinition(entry);
            ReadLocalCompanionState(entry, kind);
            companionLastEvent = "spawn owner=" + CompanionOwnerSlot() + " key=" + entry.key
                + " kind=" + CompanionKindName(kind) + " id=" + CompanionIdentity(entry);
            LogCompanionEntry(entry, true);
        }

        private uint AllocateCompanionKey()
        {
            for (;;)
            {
                uint key = ++nextCompanionKey;
                if (key == 0) continue;
                bool used = false;
                for (int i = 0; i < companionLocalLive.Count; i++)
                    if (companionLocalLive[i].key == key) { used = true; break; }
                if (!used && !companionRemovedKeys.Contains(key)) return key;
            }
        }

        // 上报的状态只有"身份 + 这一帧的动画格 + 方向 + 可见性 + 环绕方位角"。
        // 位置**不上线**：跟随/环绕由接收端按同一个原生预制体的参数自己驱动 —— 这正是"本地重建"。
        private void ReadLocalCompanionState(LocalCompanion entry, byte kind)
        {
            tk2dBaseSprite sprite = null;
            tk2dSpriteAnimator animator = null;
            bool moving = false;
            if (kind == CompanionKindActor)
            {
                AIActor actor = entry.target as AIActor;
                if (actor != null)
                {
                    sprite = actor.sprite;
                    animator = actor.spriteAnimator;
                    if (actor.specRigidbody != null) moving = actor.specRigidbody.Velocity.sqrMagnitude > 0.01f;
                }
            }
            else
            {
                PlayerOrbital orbital = entry.target as PlayerOrbital;
                if (orbital != null)
                {
                    sprite = orbital.sprite;
                    animator = orbital.spriteAnimator;
                }
            }
            if (animator != null && animator.Library != null && animator.Library.clips != null
                && animator.CurrentClip != null)
            {
                int index = Array.IndexOf(animator.Library.clips, animator.CurrentClip);
                if (index >= 0 && index <= 255) entry.clip = (byte)index;
                entry.frame = (byte)Mathf.Clamp(animator.CurrentFrame, 0, 255);
            }
            byte flags = 0;
            if (sprite != null)
            {
                if (sprite.FlipX) flags |= CompanionsWire.FlagFlip;
                if (sprite.renderer != null && sprite.renderer.enabled) flags |= CompanionsWire.FlagVisible;
            }
            else
            {
                flags |= CompanionsWire.FlagVisible;
            }
            if (moving) flags |= CompanionsWire.FlagMoving;
            entry.flags = flags;
            if (IsCompanionOrbital(kind))
            {
                PlayerOrbital orbital = entry.target as PlayerOrbital;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (orbital != null && player != null && orbital.transform != null)
                {
                    // 方位角 = 石头相对主人中心的角度（含原生 `360/同层数量*tierIndex + 时间*转速` 两项），
                    // 接收端据此把相位锁定到持有端的同一格，而不必自己复算分层。
                    Vector2 center = player.CenterPosition;
                    Vector2 position = orbital.transform.position;
                    entry.angle = CompanionsWire.AngleToByte(
                        Mathf.Atan2(position.y - center.y, position.x - center.x) * Mathf.Rad2Deg);
                }
            }
        }

        private void ReleaseLocalCompanions(string reason)
        {
            if (companionLocalLive.Count == 0) return;
            for (int i = 0; i < companionLocalLive.Count; i++)
            {
                companionRemovedKeys.Add(companionLocalLive[i].key);
                companionLocalPool.Add(companionLocalLive[i]);
            }
            companionLocalLive.Clear();
            companionStateTimer = 0f;
            companionLastEvent = "release " + reason;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 持有端：发包
        // ═══════════════════════════════════════════════════════════════════
        private void SendCompanionChannel(float dt, bool localReady)
        {
            if (companionRemovedKeys.Count > 0)
            {
                if (localReady) SendCompanionEnds();
                companionRemovedKeys.Clear();
            }
            if (!localReady) return;
            companionStateTimer -= dt;
            if (companionStateTimer > 0f) return;
            companionStateTimer = CompanionStateInterval;
            SendCompanionState();
        }

        // 身份定义的字节：kind=2 是 LE int32 物品 id；kind=1 是 ASCII guid（截到 `ActorGuidMax`）。
        // 只在条目出现/身份变化时算一次，发送路径两遍都读缓存。
        private static void PrepareCompanionDefinition(LocalCompanion entry)
        {
            if (IsCompanionOrbital(entry.kind))
            {
                entry.definition = BitConverter.GetBytes(entry.itemId);
                entry.definitionLength = 4;
                return;
            }
            if (string.IsNullOrEmpty(entry.guid))
            {
                entry.definition = null;
                entry.definitionLength = 0;
                return;
            }
            int count = Math.Min(entry.guid.Length, CompanionsWire.ActorGuidMax);
            byte[] bytes = new byte[count];
            for (int i = 0; i < count; i++) bytes[i] = (byte)entry.guid[i];
            entry.definition = bytes;
            entry.definitionLength = count;
        }

        private void SendCompanionState()
        {
            int count = Math.Min(companionLocalLive.Count, CompanionsWire.MaxRecords);
            if (count < companionLocalLive.Count) companionEntryOverflow++;
            // 首两秒密集定义，此后每两秒补一份，允许迟加入/丢定义/身份过期后恢复。
            bool refreshDefinitions = Time.unscaledTime >= companionNextDefinitionAt;
            int size = CompanionsWire.StateHeader;
            for (int i = 0; i < count; i++)
            {
                LocalCompanion entry = companionLocalLive[i];
                bool wantDefinition = entry.definitionLength > 0
                    && (refreshDefinitions || Time.unscaledTime - entry.spawnedAt < CompanionDefinitionResendSeconds);
                size += CompanionsWire.RecordHeaderSize + (wantDefinition ? entry.definitionLength : 0);
            }
            byte[] packet = new byte[size];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgCompanionState;
            packet[5] = IsClient ? mySlot : (byte)0;   // 主机自己的玩家 = 槽位 0（与 MsgPlayerShots 同约定）
            packet[6] = (byte)count;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(++companionSequence), 0, packet, 8, 4);
            BitConverter.GetBytes(IsClient ? myFloor : hostFloorCounter).CopyTo(packet, 12);
            BitConverter.GetBytes(localOriginBinding).CopyTo(packet, 16);
            int at = CompanionsWire.StateHeader;
            for (int i = 0; i < count; i++)
            {
                LocalCompanion entry = companionLocalLive[i];
                bool wantDefinition = entry.definitionLength > 0
                    && (refreshDefinitions || Time.unscaledTime - entry.spawnedAt < CompanionDefinitionResendSeconds);
                byte flags = entry.flags;
                if (wantDefinition) flags |= CompanionsWire.FlagDefinition;
                at = CompanionsWire.WriteRecord(packet, at, entry.key, flags, entry.kind, entry.clip, entry.frame,
                    entry.angle, entry.definition, wantDefinition ? entry.definitionLength : 0);
                companionEntriesSent++;
            }
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
            if (refreshDefinitions) companionNextDefinitionAt = Time.unscaledTime + CompanionDefinitionResendSeconds;
            companionStatesSent++;
        }

        private void SendCompanionEnds()
        {
            int count = Math.Min(companionRemovedKeys.Count, CompanionsWire.MaxRecords);
            if (count <= 0) return;
            byte[] packet = new byte[CompanionsWire.EndsHeader + count * 4];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgCompanionEnds;
            packet[5] = IsClient ? mySlot : (byte)0;
            packet[6] = (byte)count;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(++companionSequence), 0, packet, 8, 4);
            BitConverter.GetBytes(IsClient ? myFloor : hostFloorCounter).CopyTo(packet, 12);
            BitConverter.GetBytes(localOriginBinding).CopyTo(packet, 16);
            for (int i = 0; i < count; i++)
                Array.Copy(BitConverter.GetBytes(companionRemovedKeys[i]), 0, packet,
                    CompanionsWire.EndsHeader + i * 4, 4);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
            companionEndsSent++;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 接收端：主机中继 / 全端应用
        // ═══════════════════════════════════════════════════════════════════
        // 与 `RelayPlayerShotPacket`（`src/EtgMultiplayerPlayerShots.cs:322-336`）同一个形状：
        // 主机先按连接的分配结果**改写槽位**（不信包内自称），自己应用一次，再转发给其余连接。
        private void RelayCompanionPacket(byte[] packet, PeerHandle source, bool ending)
        {
            Peer peer;
            if (!peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            if (ending ? !CompanionsWire.IsEndsShape(packet, ProtocolRevision)
                : !CompanionsWire.IsStateShape(packet, ProtocolRevision)) return;
            if (BitConverter.ToUInt32(packet, 16) != peer.originBinding
                || BitConverter.ToInt32(packet, 12) != hostFloorCounter) return;
            byte[] canonical = (byte[])packet.Clone();
            canonical[5] = (byte)peer.assignedSlot;
            if (ending) HandleCompanionEnds(canonical);
            else HandleCompanionState(canonical);
            companionRelayed++;
            foreach (Peer recipient in peers.Values)
                if (recipient != peer && recipient.assignedSlot > 0) SendWorldPacket(canonical, recipient.handle);
        }

        private void HandleCompanionState(byte[] data)
        {
            if (!CompanionsWire.IsStateShape(data, ProtocolRevision))
            {
                companionStateRejected++;
                return;
            }
            int slot = data[5];
            if (slot == mySlot) return;   // 本机自己的同伴是原生实体，没有副本
            if (!TryAcceptCompanionPacket(data)) { companionStateRejected++; return; }
            int count = data[6];
            int at = CompanionsWire.StateHeader;
            for (int i = 0; i < count; i++)
            {
                int key, defOffset, defLength, next;
                byte flags, kind;
                int clip, frame, angle;
                if (!CompanionsWire.TryReadRecord(data, at, out key, out flags, out kind, out clip, out frame,
                        out angle, out defOffset, out defLength, out next))
                {
                    companionStateRejected++;
                    return;
                }
                at = next;
                // 已经应用过的那几条保持原样（它们本身是合法的），下一拍整份重来。
                ApplyCompanionRecord(slot, unchecked((uint)key), flags, kind, clip, frame, angle,
                    data, defOffset, defLength);
            }
            companionStateReceived++;
        }

        private void HandleCompanionEnds(byte[] data)
        {
            if (!CompanionsWire.IsEndsShape(data, ProtocolRevision))
            {
                companionStateRejected++;
                return;
            }
            int slot = data[5];
            if (slot == mySlot) return;
            if (!TryAcceptCompanionPacket(data)) { companionStateRejected++; return; }
            Dictionary<uint, CompanionProxy> map;
            if (companionProxies.TryGetValue(slot, out map))
            {
                for (int i = 0; i < data[6]; i++)
                {
                    uint key = unchecked((uint)BitConverter.ToInt32(data, CompanionsWire.EndsHeader + i * 4));
                    CompanionProxy proxy;
                    if (map.TryGetValue(key, out proxy)) DestroyCompanionProxy(map, key, proxy, "owner said gone");
                }
                if (map.Count == 0) companionProxies.Remove(slot);
            }
            companionEndsReceived++;
        }

        private bool TryAcceptCompanionPacket(byte[] data)
        {
            int slot = data[5], floor = BitConverter.ToInt32(data, 12);
            uint binding = BitConverter.ToUInt32(data, 16), sequence = BitConverter.ToUInt32(data, 8);
            Peer owner;
            if (!sessionStarted || wireSessionId == Guid.Empty || sessionEpoch == 0
                || floor != (IsClient ? myFloor : hostFloorCounter)
                || !remotePlayers.TryGetValue(slot, out owner) || owner == null
                || binding == 0 || owner.originBinding != binding) return false;
            CompanionCursor cursor;
            bool same = companionCursors.TryGetValue(slot, out cursor) && ReferenceEquals(cursor.owner, owner)
                && cursor.session == wireSessionId && cursor.epoch == sessionEpoch
                && cursor.floor == floor && cursor.binding == binding;
            if (same && unchecked((int)(sequence - cursor.sequence)) <= 0) return false;
            if (!same)
            {
                Dictionary<uint, CompanionProxy> map;
                if (companionProxies.TryGetValue(slot, out map))
                {
                    foreach (KeyValuePair<uint, CompanionProxy> pair in map)
                        DestroyCompanionProxy(null, pair.Key, pair.Value, "origin namespace replaced");
                    companionProxies.Remove(slot);
                }
                cursor = new CompanionCursor { owner = owner, session = wireSessionId,
                    epoch = sessionEpoch, floor = floor, binding = binding };
                companionCursors[slot] = cursor;
            }
            cursor.sequence = sequence;
            return true;
        }

        private bool CompanionCursorCurrent(int slot)
        {
            CompanionCursor cursor;
            Peer owner;
            return sessionStarted && companionCursors.TryGetValue(slot, out cursor)
                && remotePlayers.TryGetValue(slot, out owner) && ReferenceEquals(cursor.owner, owner)
                && cursor.session == wireSessionId && cursor.epoch == sessionEpoch
                && cursor.binding == owner.originBinding
                && cursor.floor == (IsClient ? myFloor : hostFloorCounter);
        }

        private void ApplyCompanionRecord(int slot, uint key, byte flags, byte kind, int clip, int frame, int angle,
            byte[] data, int defOffset, int defLength)
        {
            Dictionary<uint, CompanionProxy> map;
            if (!companionProxies.TryGetValue(slot, out map))
            {
                map = new Dictionary<uint, CompanionProxy>();
                companionProxies[slot] = map;
            }
            CompanionProxy proxy;
            if (!map.TryGetValue(key, out proxy))
            {
                if (map.Count >= CompanionIdentityCapacity)
                {
                    uint oldestKey = 0;
                    CompanionProxy oldest = null;
                    foreach (KeyValuePair<uint, CompanionProxy> pair in map)
                        if (oldest == null || pair.Value.lastStateAt < oldest.lastStateAt)
                        { oldestKey = pair.Key; oldest = pair.Value; }
                    DestroyCompanionProxy(map, oldestKey, oldest, "identity capacity");
                }
                proxy = new CompanionProxy();
                proxy.slot = slot;
                proxy.key = key;
                proxy.kind = kind;
                // 每具副本的驻留点按 key 散开（互不重叠），同 key 稳定 ⇒ 不抖。
                proxy.spreadAngle = (key % 8u) * (Mathf.PI * 2f / 8f);
                map[key] = proxy;
            }
            else if (proxy.kind != kind)
            {
                // 同一个 key 换了身份：只有持有端的 key 分配重启过才会发生，重建最安全。
                DestroyCompanionProxy(null, key, proxy, "identity changed");
                proxy.kind = kind;
                proxy.hasDefinition = false;
                proxy.guid = "";
                proxy.itemId = 0;
                proxy.nextBuildAt = 0f;
            }
            if ((flags & CompanionsWire.FlagDefinition) != 0)
            {
                string guid = kind == CompanionKindActor ? ReadAscii(data, defOffset, defLength) : "";
                int itemId = kind == CompanionKindActor ? 0 : BitConverter.ToInt32(data, defOffset);
                if (proxy.hasDefinition && (proxy.guid != guid || proxy.itemId != itemId))
                    DestroyCompanionProxy(null, key, proxy, "definition changed");
                proxy.guid = guid;
                proxy.itemId = itemId;
                proxy.hasDefinition = true;
            }
            Vector2 anchor;
            if (proxy.go == null && proxy.hasDefinition && Time.unscaledTime >= proxy.nextBuildAt
                && TryCompanionAnchor(slot, out anchor))
            {
                proxy.nextBuildAt = Time.unscaledTime + 1f;
                GameObject prefab;
                if (TryResolveCompanionPrefab(kind, proxy.guid, proxy.itemId, out prefab)) BuildCompanionProxy(proxy, prefab);
                else companionDefinitionPending++;
            }
            proxy.wireClip = (byte)clip;
            proxy.wireFrame = (byte)frame;
            if (IsCompanionOrbital(kind))
            {
                proxy.wireAngle = (byte)angle;
                proxy.orbitSampleTime = BraveTime.ScaledTimeSinceStartup;
                proxy.orbitSamplePending = true;
            }
            proxy.flip = (flags & CompanionsWire.FlagFlip) != 0;
            bool visible = (flags & CompanionsWire.FlagVisible) != 0;
            if (proxy.visible != visible) SetCompanionProxyVisible(proxy, visible);
            if (proxy.go != null && proxy.clips != null && clip >= 0 && clip < proxy.clips.Length)
            {
                tk2dSpriteAnimationClip next = proxy.clips[clip];
                if (!ReferenceEquals(next, proxy.clip))
                {
                    // 换了 clip：按上报的帧号落地，本地的帧钟从这一帧继续。
                    proxy.clip = next;
                    proxy.frame = frame;
                    proxy.pingPongPosition = frame;
                    proxy.frameClock = 0f;
                    proxy.appliedFrame = -1;
                }
                else if (frame != proxy.frame)
                {
                    // 同一 clip 内只在**漂了 2 帧以上**才硬对齐（与 ghost 的判据一致，
                    // `src/EtgMultiplayerMod.cs:3449-3451`）：每拍都拉会把本地帧钟钉死在上报帧上，
                    // 8 Hz 的采样配 8~15 fps 的 clip 会变成明显的卡顿。环绕 clip 按帧数取环绕距离，
                    // 于是"本地走到了下一循环"不会被当成漂移。
                    if (CompanionFrameDrift(proxy.clip, proxy.frame, frame) > 2)
                    {
                        proxy.frame = frame;
                        proxy.pingPongPosition = frame;
                        proxy.frameClock = 0f;
                    }
                }
            }
            proxy.lastStateAt = Time.unscaledTime;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 接收端：重建表现副本
        // ═══════════════════════════════════════════════════════════════════
        private bool TryResolveCompanionPrefab(byte kind, string guid, int itemId, out GameObject prefab)
        {
            prefab = null;
            string identity = (kind == CompanionKindActor ? "actor:" + guid : "orbital:" + kind + ":" + itemId);
            if (companionPrefabs.TryGetValue(identity, out prefab) && prefab != null) return true;
            if (kind == CompanionKindActor)
            {
                if (string.IsNullOrEmpty(guid)) return false;
                AIActor actor = null;
                try { actor = EnemyDatabase.GetOrLoadByGuid(guid); } catch (Exception) { }
                if (actor != null) prefab = actor.gameObject;
            }
            else
            {
                PlayerOrbitalItem item = null;
                try { item = PickupObjectDatabase.GetById(itemId) as PlayerOrbitalItem; } catch (Exception) { }
                if (item != null)
                    prefab = kind == CompanionKindOrbitalUpgrade ? item.UpgradeOrbitalPrefab
                        : item.OrbitalPrefab != null ? item.OrbitalPrefab.gameObject : null;
            }
            if (prefab == null)
            {
                // 只报一次：同一个身份反复查同一个数据库是纯浪费，而且会把日志刷满。
                if (companionPrefabMissing.Count < CompanionIdentityCapacity && companionPrefabMissing.Add(identity))
                {
                    companionPrefabUnresolved++;
                    LogBoth("COMPANION: identity unresolved " + identity
                        + " (no native prefab on this end; the entry stays invisible)");
                }
                return false;
            }
            if (companionPrefabs.Count >= CompanionIdentityCapacity) companionPrefabs.Clear();
            companionPrefabs[identity] = prefab;
            return true;
        }

        private void BuildCompanionProxy(CompanionProxy proxy, GameObject prefab)
        {
            GameObject go = null;
            // `spawningDummy`：本 mod 自己实例化出来的实体，不能在 `AIActor.OnEnable` 的钩子里被当成
            // 场上敌人（主机侧会把它注册进 enemyStates 并复制出去；客户端侧会把它的渲染器全部关掉、
            // 再挪到 500 单位之外）。这一位就是那个用途（`src/EtgMultiplayerMod.cs:1710,1836-1839`）。
            bool previousSpawningDummy = spawningDummy;
            spawningDummy = true;
            try { go = UnityEngine.Object.Instantiate(prefab); }
            finally { spawningDummy = previousSpawningDummy; }
            if (go == null) return;
            go.name = "EtgmCompanion_" + proxy.slot + "_" + proxy.key;

            // 原生参数在**销毁之前**读：跟随参数来自预制体自己的 `CompanionFollowPlayerBehavior`
            // （`decompiled/CompanionFollowPlayerBehavior.cs:11-17`），环绕参数来自
            // `PlayerOrbital`（`decompiled/PlayerOrbital.cs:21-57`）—— Blue Guon 的"转速 2 倍、
            // 距离更远"就是这两个字段的预制体值，所以这里一律读值，不硬编码任何一种。
            ReadCompanionProxySettings(proxy, go);

            // 先同步禁用玩法与物理，再分两帧拆依赖。AIActor 依赖 SpeculativeRigidbody，
            // 同帧先 Destroy 刚体会被 Unity 拒绝（并非排到帧末后自动重试）。
            SpeculativeRigidbody[] bodies = go.GetComponentsInChildren<SpeculativeRigidbody>(true);
            for (int i = 0; i < bodies.Length; i++)
            {
                SpeculativeRigidbody body = bodies[i];
                body.CollideWithOthers = body.CollideWithTileMap = false;
                body.enabled = false;
                if (PhysicsEngine.HasInstance) PhysicsEngine.Instance.Deregister(body);
            }
            MonoBehaviour[] behaviours = go.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour is tk2dBaseSprite) continue;
                behaviour.enabled = false;
                if (behaviour is tk2dSpriteAnimator) continue;
                if (!(behaviour is SpeculativeRigidbody)) UnityEngine.Object.Destroy(behaviour);
            }
            if (bodies.Length > 0) StartCoroutine(RemoveCompanionBodiesAfterScripts(bodies));
            Collider[] colliders = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                colliders[i].enabled = false;
                UnityEngine.Object.Destroy(colliders[i]);
            }
            Collider2D[] colliders2D = go.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < colliders2D.Length; i++)
            {
                colliders2D[i].enabled = false;
                UnityEngine.Object.Destroy(colliders2D[i]);
            }
            Rigidbody[] rigidbodies = go.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rigidbodies.Length; i++)
            {
                rigidbodies[i].detectCollisions = false;
                rigidbodies[i].isKinematic = true;
                UnityEngine.Object.Destroy(rigidbodies[i]);
            }
            Rigidbody2D[] rigidbodies2D = go.GetComponentsInChildren<Rigidbody2D>(true);
            for (int i = 0; i < rigidbodies2D.Length; i++)
            {
                rigidbodies2D[i].simulated = false;
                rigidbodies2D[i].isKinematic = true;
                UnityEngine.Object.Destroy(rigidbodies2D[i]);
            }

            tk2dBaseSprite sprite = go.GetComponent<tk2dBaseSprite>();
            if (sprite == null) sprite = go.GetComponentInChildren<tk2dBaseSprite>(true);
            tk2dSpriteAnimator animator = go.GetComponent<tk2dSpriteAnimator>();
            if (animator == null) animator = go.GetComponentInChildren<tk2dSpriteAnimator>(true);
            // 动画器保留但禁用：它是本模块的 clip 库来源，**不能**让它自己跑 —— 原生帧上挂着
            // 动画事件（音效/VFX/行为），敌人副本也是同一个判据（`src/EtgMultiplayerMod.cs:1920-1924`）。
            if (animator != null) animator.enabled = false;

            proxy.go = go;
            proxy.sprite = sprite;
            proxy.clips = animator != null && animator.Library != null ? animator.Library.clips : null;
            proxy.clip = null;
            proxy.appliedFrame = -1;
            proxy.lastStateAt = Time.unscaledTime;
            Vector2 anchor;
            if (TryCompanionAnchor(proxy.slot, out anchor))
            {
                proxy.pos = anchor;
                proxy.orbitAverage = anchor;
            }
            else
            {
                proxy.pos = Vector2.zero;
                proxy.orbitAverage = Vector2.zero;
            }
            proxy.lastFacingX = proxy.pos.x;
            proxy.orbitPhaseSet = false;
            proxy.framesApplied = 0;
            go.transform.position = new Vector3(proxy.pos.x, proxy.pos.y, 0f);
            SetCompanionProxyVisible(proxy, proxy.visible);
            companionSpawned++;
            companionLastEvent = "rebuild slot=" + proxy.slot + " key=" + proxy.key
                + " kind=" + CompanionKindName(proxy.kind) + " physics=disabled";
            LogCompanionProxy(proxy);
        }

        private static IEnumerator RemoveCompanionBodiesAfterScripts(SpeculativeRigidbody[] bodies)
        {
            yield return null;
            for (int i = 0; i < bodies.Length; i++)
                if (bodies[i] != null) UnityEngine.Object.Destroy(bodies[i]);
        }

        private void ReadCompanionProxySettings(CompanionProxy proxy, GameObject go)
        {
            if (proxy.kind == CompanionKindActor)
            {
                CompanionFollowPlayerBehavior follow = go.GetComponentInChildren<CompanionFollowPlayerBehavior>(true);
                if (follow != null)
                {
                    if (follow.IdealRadius > 0f) proxy.idealRadius = follow.IdealRadius;
                    if (follow.CatchUpRadius > 0f) proxy.catchUpRadius = follow.CatchUpRadius;
                    if (follow.CatchUpSpeed > 0f) proxy.catchUpSpeed = follow.CatchUpSpeed;
                    if (follow.CatchUpMaxSpeed > 0f) proxy.catchUpMaxSpeed = follow.CatchUpMaxSpeed;
                    if (follow.CatchUpAccelTime > 0f) proxy.catchUpAccelTime = follow.CatchUpAccelTime;
                }
                AIActor actor = go.GetComponent<AIActor>();
                if (actor != null && actor.MovementSpeed > CompanionMinSpeed) proxy.walkSpeed = actor.MovementSpeed;
                if (proxy.catchUpMaxSpeed < proxy.walkSpeed) proxy.catchUpMaxSpeed = proxy.walkSpeed;
                if (proxy.catchUpSpeed < proxy.walkSpeed) proxy.catchUpSpeed = proxy.walkSpeed;
                return;
            }
            PlayerOrbital orbital = go.GetComponent<PlayerOrbital>();
            if (orbital != null)
            {
                if (orbital.orbitRadius > 0f) proxy.orbitRadius = orbital.orbitRadius;
                if (orbital.orbitDegreesPerSecond > 0f) proxy.orbitSpeed = orbital.orbitDegreesPerSecond;
                proxy.shouldRotate = orbital.shouldRotate;
                proxy.perfectOrbitalFactor = orbital.perfectOrbitalFactor;
                proxy.sinWavelength = orbital.SinWavelength;
                proxy.sinAmplitude = orbital.SinAmplitude;
                proxy.sineMotion = orbital.SpecialID == PlayerOrbital.SpecialOrbitalIdentifier.BABY_DRAGUN;
            }
        }

        private void SetCompanionProxyVisible(CompanionProxy proxy, bool visible)
        {
            proxy.visible = visible;
            if (proxy.go == null) return;
            Renderer[] renderers = proxy.go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = visible;
        }

        private void DestroyCompanionProxy(Dictionary<uint, CompanionProxy> map, uint key, CompanionProxy proxy,
            string reason)
        {
            if (proxy == null) return;
            if (proxy.go != null)
            {
                UnityEngine.Object.Destroy(proxy.go);
                companionDestroyed++;
            }
            proxy.go = null;
            proxy.sprite = null;
            proxy.clips = null;
            proxy.clip = null;
            proxy.nextBuildAt = 0f;
            if (map != null) map.Remove(key);
            companionLastEvent = "destroy slot=" + proxy.slot + " key=" + key + " (" + reason + ")";
            LogCompanionProxy(proxy);
        }

        private void ClearCompanionProxies(string reason)
        {
            companionCursors.Clear();
            companionPrefabs.Clear();
            companionPrefabMissing.Clear();
            if (companionProxies.Count == 0) return;
            companionScratchSlots.Clear();
            foreach (KeyValuePair<int, Dictionary<uint, CompanionProxy>> entry in companionProxies)
                companionScratchSlots.Add(entry.Key);
            for (int s = 0; s < companionScratchSlots.Count; s++)
            {
                Dictionary<uint, CompanionProxy> map = companionProxies[companionScratchSlots[s]];
                companionScratchKeys.Clear();
                foreach (KeyValuePair<uint, CompanionProxy> pair in map) companionScratchKeys.Add(pair.Key);
                for (int i = 0; i < companionScratchKeys.Count; i++)
                {
                    CompanionProxy proxy;
                    if (map.TryGetValue(companionScratchKeys[i], out proxy))
                        DestroyCompanionProxy(map, companionScratchKeys[i], proxy, reason);
                }
            }
            companionProxies.Clear();
            companionProxiesLive = 0;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 接收端：每帧驱动（跟随 / 环绕 / 逐帧贴图 / 深度）
        // ═══════════════════════════════════════════════════════════════════
        private void TickCompanionProxies(float dt)
        {
            companionProxiesLive = 0;
            if (companionProxies.Count == 0) return;
            companionScratchSlots.Clear();
            foreach (KeyValuePair<int, Dictionary<uint, CompanionProxy>> entry in companionProxies)
                companionScratchSlots.Add(entry.Key);
            for (int s = 0; s < companionScratchSlots.Count; s++)
            {
                int slot = companionScratchSlots[s];
                Dictionary<uint, CompanionProxy> map = companionProxies[slot];
                Vector2 center;
                bool anchored = TryCompanionAnchor(slot, out center);
                bool current = CompanionCursorCurrent(slot);
                companionScratchKeys.Clear();
                foreach (KeyValuePair<uint, CompanionProxy> pair in map)
                {
                    CompanionProxy proxy = pair.Value;
                    if (!current || Time.unscaledTime - proxy.lastStateAt > CompanionIdentityGraceSeconds)
                    {
                        companionScratchKeys.Add(pair.Key);
                        continue;
                    }
                    if (!anchored || Time.unscaledTime - proxy.lastStateAt > CompanionProxyGraceSeconds)
                    {
                        // 暂时失去位置/状态只销毁表现，保留有界身份供后续精简包恢复。
                        if (proxy.go != null) DestroyCompanionProxy(null, pair.Key, proxy, "presentation suspended");
                        continue;
                    }
                    DriveCompanionProxy(proxy, center, dt);
                    if (proxy.go != null) companionProxiesLive++;
                }
                for (int i = 0; i < companionScratchKeys.Count; i++)
                {
                    uint key = companionScratchKeys[i];
                    CompanionProxy proxy;
                    if (map.TryGetValue(key, out proxy))
                        DestroyCompanionProxy(map, key, proxy,
                            anchored ? "owner stopped reporting" : "owner link gone");
                }
                if (map.Count == 0) companionProxies.Remove(slot);
            }
        }

        // 锚点 = 那名远端玩家**这一帧被画出来的位置**：优先 ghost（各端都有，`TickGhosts` 建的），
        // 否则用姿态通道的插值位置；再加生命体征通道里那具身体的 `hitboxOffset`，
        // 于是锚点与原生 `PlayerController.CenterPosition`（= `specRigidbody.HitBox.UnitCenter`，
        // `decompiled/GameActor.cs:148-161`）是同一个量。
        private bool TryCompanionAnchor(int slot, out Vector2 center)
        {
            center = Vector2.zero;
            Peer peer;
            if (!remotePlayers.TryGetValue(slot, out peer) || peer == null) return false;
            if (!peer.hasPos || !peer.hasIdentity) return false;
            if (Time.unscaledTime - peer.lastPacketTime > CompanionPeerGoneSeconds) return false;
            if (peer.floor != (IsClient ? myFloor : hostFloorCounter)) return false;
            Vector3 position = peer.netPos;
            GameObject ghost;
            if (ghosts.TryGetValue(slot, out ghost) && ghost != null) position = ghost.transform.position;
            Vector2 offset = new Vector2(0f, CompanionAnchorFallbackY);
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null && vitals.hitboxSize.sqrMagnitude > 0.01f)
                offset = vitals.hitboxOffset;
            center = new Vector2(position.x, position.y) + offset;
            return true;
        }

        private void DriveCompanionProxy(CompanionProxy proxy, Vector2 center, float dt)
        {
            if (proxy.go == null) return;
            if (IsCompanionOrbital(proxy.kind)) DriveCompanionOrbital(proxy, center, dt);
            else DriveCompanionFollower(proxy, center, dt);
            AdvanceCompanionFrame(proxy, dt);
            ApplyCompanionFrame(proxy);
            proxy.go.transform.position = new Vector3(proxy.pos.x, proxy.pos.y, 0f);
            if (proxy.sprite != null) proxy.sprite.UpdateZDepth();
        }

        // 跟随：与 `CompanionFollowPlayerBehavior` 同一套判据（理想半径内停、超追半径加速追、
        // 超 30 单位直接瞬移，`decompiled/CompanionFollowPlayerBehavior.cs:11-17,204-232,218`），
        // 只是把"寻路"换成"朝目标点直线走"——纯表现副本没有寻路网格，而远端身体的位置本来就是插值出来的。
        private void DriveCompanionFollower(CompanionProxy proxy, Vector2 center, float dt)
        {
            Vector2 toOwner = center - proxy.pos;
            float ownerDistance = toOwner.magnitude;
            if (CompanionMotion.ShouldWarp(ownerDistance))
            {
                proxy.pos = center;
                proxy.catchUpTime = 0f;
                proxy.lastFacingX = proxy.pos.x;
                return;
            }
            bool far = CompanionMotion.InCatchUp(ownerDistance, proxy.catchUpRadius);
            if (far) proxy.catchUpTime += dt;
            else proxy.catchUpTime = 0f;
            // 驻留点：绕主人一圈里属于这具副本的那一格（key 决定），远处时目标就是主人本人。
            Vector2 rest = far
                ? center
                : center + new Vector2(Mathf.Cos(proxy.spreadAngle), Mathf.Sin(proxy.spreadAngle))
                    * proxy.idealRadius;
            Vector2 toRest = rest - proxy.pos;
            float restDistance = toRest.magnitude;
            bool catchUp;
            float step = CompanionMotion.FollowStep(restDistance, 0.0001f, far ? 0f : proxy.catchUpRadius,
                proxy.walkSpeed, proxy.catchUpSpeed, proxy.catchUpMaxSpeed, proxy.catchUpAccelTime,
                proxy.catchUpTime, dt, out catchUp);
            if (step <= 0f || restDistance <= 0.0001f) return;
            Vector2 direction = toRest / restDistance;
            proxy.pos += direction * step;
            if (Mathf.Abs(direction.x) > 0.05f)
            {
                // 原生的朝向由 `AIActor` 按速度定；副本按本帧位移的方向定（同一观感）。
                proxy.flip = direction.x < 0f;
                proxy.lastFacingX = proxy.pos.x;
            }
        }

        // 环绕：照 `PlayerOrbital.HandleMotion`（`decompiled/PlayerOrbital.cs:351-384`）——
        // 主人中心先按 `Mathf.Lerp(0.1,15,|Δ|/4)` 平滑（石头因此不会硬跟瞬移），
        // 再按"相位 + 本地时间 × 转速"取角度、半径来自预制体，超 20 单位瞬移。
        // 相位来自持有端上报的实际方位角，所以分层/序号/同层均分与持有端一致，
        // 而 `ScaledTimeSinceStartup`（`decompiled/PlayerOrbital.cs:366`）各端不同这件事不再影响观感。
        private void DriveCompanionOrbital(CompanionProxy proxy, Vector2 center, float dt)
        {
            Vector2 fromAverage = center - proxy.orbitAverage;
            float rate = Mathf.Lerp(0.1f, 15f, fromAverage.magnitude / 4f);
            float travel = Mathf.Min(rate * dt, fromAverage.magnitude);
            Vector2 direction = fromAverage.sqrMagnitude > 0.000001f ? fromAverage.normalized : Vector2.zero;
            Vector2 average = proxy.orbitAverage + direction * travel;
            average = Vector2.Lerp(average, center, proxy.perfectOrbitalFactor);
            proxy.orbitAverage = average;
            if (CompanionMotion.ShouldSnapOrbital(Vector2.Distance(center, proxy.pos)))
            {
                proxy.pos = center;
                proxy.orbitPhaseSet = false;
            }
            float localTime = BraveTime.ScaledTimeSinceStartup;
            float targetPhase = CompanionMotion.PhaseOffset(CompanionsWire.AngleFromByte(proxy.wireAngle),
                proxy.orbitSampleTime, proxy.orbitSpeed);
            if (!proxy.orbitPhaseSet)
            {
                proxy.orbitPhase = targetPhase;
                proxy.orbitPhaseSet = true;
            }
            else if (proxy.orbitSamplePending)
            {
                proxy.orbitPhase = CompanionMotion.BlendPhase(proxy.orbitPhase, targetPhase, CompanionPhaseBlend);
            }
            proxy.orbitSamplePending = false;
            float angle = CompanionMotion.AngleAt(proxy.orbitPhase, localTime, proxy.orbitSpeed);
            // 原生是 `Quaternion.Euler(0,0,num3) * Vector3.right * orbitRadius`（绕 z 轴转 270° 的
            // 单位向量），等价于 (cos, sin) —— 直接算，省掉一次四元数乘法与 Vector2/Vector3 混算。
            float radians = angle * Mathf.Deg2Rad;
            Vector2 unit = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
            Vector2 offset = unit * proxy.orbitRadius;
            if (proxy.sineMotion)
                offset += unit * (Mathf.Sin(Time.time * proxy.sinWavelength) * proxy.sinAmplitude);
            Vector2 target = average + offset;
            // 与原生同一步：按 1/16 格量化（`PlayerOrbital.cs:376`）。
            proxy.pos = new Vector2(Mathf.Round(target.x / CompanionOrbitQuantum) * CompanionOrbitQuantum,
                Mathf.Round(target.y / CompanionOrbitQuantum) * CompanionOrbitQuantum);
            // 原生旋转的是环绕体自身的 transform（`base.transform.localRotation`，`PlayerOrbital.cs:379-382`），
            // 精灵通常是它的子物体 —— 副本照此只转根节点。
            if (proxy.shouldRotate && proxy.go != null)
                proxy.go.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        // 两次上报之间按 clip 自己的 `fps`/`wrapMode` 本地推进，所以动画观感与上报频率无关；
        // 同一 clip 的相位由上报里的 frame 对齐。
        private void AdvanceCompanionFrame(CompanionProxy proxy, float dt)
        {
            if (proxy.clip == null || proxy.clip.frames == null || proxy.clip.frames.Length == 0) return;
            int frames = proxy.clip.frames.Length;
            if (frames <= 1)
            {
                proxy.frame = 0;
                return;
            }
            float fps = proxy.clip.fps > 0f ? proxy.clip.fps : 12f;
            tk2dSpriteAnimationClip.WrapMode mode = proxy.clip.wrapMode;
            bool hold = mode == tk2dSpriteAnimationClip.WrapMode.Once
                || mode == tk2dSpriteAnimationClip.WrapMode.Single
                || mode == tk2dSpriteAnimationClip.WrapMode.RandomFrame;
            if (hold && proxy.frame >= frames - 1) return;
            proxy.frameClock += dt * fps;
            if (proxy.frameClock < 1f) return;
            int advance = (int)proxy.frameClock;
            proxy.frameClock -= advance;
            if (hold)
            {
                proxy.frame = Mathf.Min(proxy.frame + advance, frames - 1);
                return;
            }
            if (mode == tk2dSpriteAnimationClip.WrapMode.PingPong)
            {
                int span = Mathf.Max(1, frames - 1);
                int cycle = (proxy.pingPongPosition + advance) % (span * 2);
                proxy.pingPongPosition = cycle;
                proxy.frame = cycle <= span ? cycle : span * 2 - cycle;
                return;
            }
            proxy.frame = (proxy.frame + advance) % frames;
        }

        // 两个帧号在同一个 clip 里的最小距离（环绕 clip 取环形距离，直线/pingpong 取绝对值）。
        private static int CompanionFrameDrift(tk2dSpriteAnimationClip clip, int a, int b)
        {
            int distance = Mathf.Abs(a - b);
            if (clip == null || clip.frames == null) return distance;
            int frames = clip.frames.Length;
            tk2dSpriteAnimationClip.WrapMode mode = clip.wrapMode;
            bool loops = mode != tk2dSpriteAnimationClip.WrapMode.Once
                && mode != tk2dSpriteAnimationClip.WrapMode.Single
                && mode != tk2dSpriteAnimationClip.WrapMode.PingPong
                && mode != tk2dSpriteAnimationClip.WrapMode.RandomFrame;
            if (loops && frames > 2 && frames - distance < distance) distance = frames - distance;
            return distance;
        }

        private void ApplyCompanionFrame(CompanionProxy proxy)
        {
            if (proxy.sprite == null || proxy.clip == null || proxy.clip.frames == null
                || proxy.clip.frames.Length == 0) return;
            int index = Mathf.Clamp(proxy.frame, 0, proxy.clip.frames.Length - 1);
            if (proxy.sprite.FlipX != proxy.flip) proxy.sprite.FlipX = proxy.flip;
            if (index == proxy.appliedFrame) return;
            tk2dSpriteAnimationFrame frame = proxy.clip.frames[index];
            if (frame == null) return;
            tk2dSpriteCollectionData collection = frame.spriteCollection != null
                ? frame.spriteCollection : proxy.sprite.Collection;
            if (collection == null || collection.spriteDefinitions == null) return;
            if (frame.spriteId < 0 || frame.spriteId >= collection.spriteDefinitions.Length) return;
            if (proxy.sprite.spriteId != frame.spriteId || proxy.sprite.Collection != collection)
                proxy.sprite.SetSprite(collection, frame.spriteId);
            proxy.appliedFrame = index;
            proxy.framesApplied++;
        }

        // ═══════════════════════════════════════════════════════════════════
        // 诊断（夹具抓取）：`COMPANION: key=… kind=… owner=… spawned=… ends=…`
        // ═══════════════════════════════════════════════════════════════════
        private void LogCompanionEntry(LocalCompanion entry, bool spawned)
        {
            LogBoth("COMPANION: key=" + entry.key + " kind=" + CompanionKindName(entry.kind)
                + " id=" + CompanionIdentity(entry) + " owner=" + CompanionOwnerSlot()
                + " spawned=" + (spawned ? 1 : 0) + " ends=" + companionRemovedKeys.Count
                + " local=" + companionLocalLive.Count + " clip=" + entry.clip + " frame=" + entry.frame
                + " angle=" + entry.angle + " block=0");
        }

        private void LogCompanionProxy(CompanionProxy proxy)
        {
            if (proxy == null) return;
            LogBoth("COMPANION: key=" + proxy.key + " kind=" + CompanionKindName(proxy.kind)
                + " id=" + (proxy.kind == CompanionKindOrbital ? "orbital" : "actor")
                + " owner=" + proxy.slot + " spawned=" + (proxy.go != null ? 1 : 0)
                + " ends=" + companionDestroyed + " clip=" + proxy.wireClip + " frame=" + proxy.frame
                + " wireFrame=" + proxy.wireFrame + " angle=" + proxy.wireAngle
                + " clipName=" + (proxy.clip != null && !string.IsNullOrEmpty(proxy.clip.name)
                    ? proxy.clip.name : "none")
                + " radius=" + proxy.orbitRadius.ToString("F2") + " dps=" + proxy.orbitSpeed.ToString("F1")
                + " physicsBodies=" + (proxy.go != null
                    ? proxy.go.GetComponentsInChildren<SpeculativeRigidbody>(true).Length : 0)
                + " colliders=" + (proxy.go != null ? proxy.go.GetComponentsInChildren<Collider>(true).Length : 0)
                + " pos=(" + proxy.pos.x.ToString("F2") + "," + proxy.pos.y.ToString("F2") + ")");
        }

        private void ReportCompanionDiagnostics(float dt, bool localReady)
        {
            companionDiagnosticTimer -= dt;
            if (dt > 0f && companionDiagnosticTimer > 0f) return;
            companionDiagnosticTimer = CompanionDiagnosticInterval;
            if (companionLocalLive.Count == 0 && companionProxiesLive == 0
                && companionSpawned == companionDestroyed && companionPrefabUnresolved == 0) return;
            LogBoth("COMPANION: local=" + companionLocalLive.Count + " proxies=" + companionProxiesLive
                + " sent=" + companionStatesSent + "/" + companionEntriesSent + " received=" + companionStateReceived
                + " ends=" + companionEndsSent + "/" + companionEndsReceived + " relayed=" + companionRelayed
                + " spawned=" + companionSpawned + " destroyed=" + companionDestroyed
                + " blocked=0 skippedKind=" + companionSkippedKind + " skippedId=" + companionSkippedUnidentified
                + " unresolved=" + companionPrefabUnresolved + " rejected=" + companionStateRejected
                + " pendingDef=" + companionDefinitionPending + " overflow=" + companionEntryOverflow
                + " ready=" + (localReady ? 1 : 0) + " floor=" + companionFloor + " last=" + companionLastEvent);
        }

        private int CompanionOwnerSlot()
        {
            return IsClient ? mySlot : 0;
        }

        private static string CompanionKindName(byte kind)
        {
            return kind == CompanionKindOrbital ? "orbital" : "actor";
        }

        private static string CompanionIdentity(LocalCompanion entry)
        {
            return entry.kind == CompanionKindOrbital ? entry.itemId.ToString() : entry.guid;
        }

        private static string ReadAscii(byte[] data, int offset, int length)
        {
            if (length <= 0 || offset < 0 || offset + length > data.Length) return "";
            char[] characters = new char[length];
            for (int i = 0; i < length; i++) characters[i] = (char)data[offset + i];
            return new string(characters);
        }
    }
}
