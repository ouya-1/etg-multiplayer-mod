using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// R1 case catalog (plan 4.4/4.2).  A structured, frozen catalog of every test
// dungeon case.  `caseId` is stable across protocol batches (`<ROOM>-<NN>`), so
// a later batch can select a room or a single case without redesigning the map.
// `implemented` is honest: a case whose action script does not exist yet is
// reported NOT-IMPLEMENTED and can never be counted as PASS (plan 3.1/4.6).
public static class TestCaseCatalog
{
    public sealed class PhaseBudgets
    {
        public float Prepare = 45f;
        public float AllReady = 25f;
        public float Execute = 60f;
        public float Observe = 25f;
        public float Quiesce = 15f;
        public float Reset = 25f;

        public string ToTsv()
        {
            return string.Join(",", new[] { Prepare.ToString("R", CultureInfo.InvariantCulture),
                AllReady.ToString("R", CultureInfo.InvariantCulture), Execute.ToString("R", CultureInfo.InvariantCulture),
                Observe.ToString("R", CultureInfo.InvariantCulture), Quiesce.ToString("R", CultureInfo.InvariantCulture),
                Reset.ToString("R", CultureInfo.InvariantCulture) });
        }
    }

    public sealed class CaseEntry
    {
        public string CaseId;
        public string RoomId;
        public string Title;
        public string[] MechanismTags = new string[0];
        public string RelatedFinding = "";
        public string MigratedFrom = "";
        public string[] RequiredAssets = new string[0];
        public string Participants = "A/B/C/D";
        public string InitialState = "";
        public string Actions = "";
        public string ExpectedObservations = "";
        public string FaultProfile = "none";
        public float DeadlineSeconds = 60f;
        public string ResetPolicy = "SameRoomReset";
        public string ObservationSchema = "";
        public bool Implemented;
        // Suite is intent, not a claimed test result. Only run evidence proves PASS.
        public string Suite = "draft";
        public string ImplementationNotes = "Contract reserved for a later feature batch; not a verified reference.";
        public string[] RequiredAnchors = new string[0];
        public string ResetChecks = "release input; cancel case faults; restore owned hooks/settings; no dangerous owned residues";
        public PhaseBudgets Budgets = new PhaseBudgets();

        public string ToTsv()
        {
            StringBuilder text = new StringBuilder();
            text.Append(CaseId).Append('\t').Append(RoomId).Append('\t').Append(Title).Append('\t')
                .Append(string.Join(",", MechanismTags)).Append('\t').Append(RelatedFinding).Append('\t')
                .Append(MigratedFrom).Append('\t').Append(string.Join(",", RequiredAssets)).Append('\t')
                .Append(Participants).Append('\t').Append(InitialState).Append('\t').Append(Actions).Append('\t')
                .Append(ExpectedObservations).Append('\t').Append(FaultProfile).Append('\t')
                .Append(DeadlineSeconds.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                .Append(ResetPolicy).Append('\t').Append(ObservationSchema).Append('\t')
                .Append(Implemented ? "1" : "0").Append('\t').Append(Suite).Append('\t')
                .Append(ImplementationNotes).Append('\t').Append(string.Join(",", RequiredAnchors)).Append('\t')
                .Append(ResetChecks).Append('\t').Append(Budgets.ToTsv());
            return text.ToString();
        }
    }

    private static List<CaseEntry> entries;

    public static List<CaseEntry> All()
    {
        if (entries != null) return entries;
        entries = new List<CaseEntry>();

        // ---------------------------------------------------------- Hub / native
        Add("HUB-01", "T00HUB", "Hub<->T01 native door walk",
            "native-door,navigation", "P1-11", "FourPlayerRoutesScenario formation walk",
            new string[] { "DungeonDoorController", "Pathfinder" },
            "Prepare 将四端放到 Hub 各自出生锚点并单独登记 setup teleport", "全员原生走进 T01，再从同一原生门走回 Hub",
            "每端往返各有真实 CurrentRoom/OnEntered 事件；Execute 内 setupTeleports 增量为 0",
            "none", 120f, "SameRoomReset", "room,sealed,actorRoom,doorEnters,setupTeleports", true);

        Add("HUB-02", "T00HUB", "F1->F2 native elevator exit",
            "native-exit,floor", "P1-11", "FourPlayerRoutesScenario elevator",
            new string[] { "ElevatorDepartureController" },
            "Prepare 放在原生出口平台外的地板；支持单 case 重跑", "客户端先步行登梯，主机最后登梯，等待原生发车",
            "四端步行进入冻结产品的真实 2.5 单位登梯门槛并记录 trigger 包含情况；主机关门/发车动画与四端 floor/tileset 变化；setupTeleports 不参与",
            "none", 150f, "NewSession", "floor,tileset,nativeScene,setupTeleports", true);

        // ------------------------------------------------------------- T01 player
        Add("T01-01", "T01", "pose/body/gun observable separately",
            "player,presentation", "P2-01", "FourPlayerRoutesScenario floor1/floor2",
            new string[] { "tk2dBaseSprite", "PlayerController" },
            "四人分别在 T01 的四个 spawn 锚点", "八向移动 + 停步 + 瞄准；不做任何传送",
            "每端看到三个远端 body 各自移动（位置差 <=0.3），body 可见而 shadow 单独记录；"
                + "拿过 gunId / 影子不能代替 body 移动证据",
            "none", 90f, "SameRoomReset", "slot,character,x,y,bodyVisible,shadowVisible,animClip", false);

        Add("T01-02", "T01", "roll / hurt / weapon switch in place",
            "player,roll,vitals", "P2-02", "FourPlayerVitalsScenario",
            new string[] { "PlayerController.DodgeRoll", "HealthHaver" },
            "四人在 T01 锚点，血量由 fixture 登记的初始值开始",
            "A 翻滚、B 受击、C 切枪、D 保持对照",
            "翻滚有真实位移与无敌区间；受击后原生 HP/护甲变化在四端一致；切枪不改变 HP",
            "none", 90f, "SameRoomReset", "hp,armor,rolled,displacement,gunId", false);

        // ------------------------------------------------------------- T02 weapon
        Add("T02-01", "T02", "single / volley / shotgun muzzle and impact",
            "weapon,projectile,presentation", "P2-01", "FourPlayerShotsScenario",
            new string[] { "Gun", "Projectile", "tk2dBaseSprite" },
            "四人在四条 lane 起点，各自持有 manifest 冻结的枪",
            "单发、三连发、霰弹各一次，其余人保持对照射击",
            "每机制一次 muzzle；弹丸数/命中数与原生一致；远端看到同 sprite 的弹；伤害归属 host 唯一",
            "none", 120f, "SameRoomReset", "gunId,sprite,shots,projectiles,hits,muzzle", false);

        Add("T02-02", "T02", "charge cancel / release / switch while charging",
            "weapon,charge", "P2-01", "", new string[] { "ChargedGun" },
            "指定端持有 charge 枪", "半蓄取消、满蓄释放、蓄力中切枪",
            "start/phase/cancel/release 四类事件各自出现一次；取消后回到 Idle；无残留 charged projectile",
            "none", 120f, "SameRoomReset", "chargeEvents,gunState", false);

        Add("T02-03", "T02", "beam open/close and lost End",
            "weapon,beam,mesh", "P2-04", "FourPlayerMeshesScenario",
            new string[] { "BeamController", "PlayerMesh" },
            "指定端持有 beam 枪", "持续 2s、松开、定向丢弃一个 mesh End 包",
            "远端 mesh 出现并随后停止；无残影；伤害与原生一致；丢失 End 后由后续帧/终态关闭",
            "directed-drop:mesh-end", 150f, "SameRoomReset", "meshType,vertices,active,damage", false);

        Add("T02-04", "T02", "bounce / homing / piercing real trajectories",
            "weapon,projectile,collision", "P1-08", "", new string[] { "Projectile" },
            "lane 内有反弹墙与共线双靶", "反弹两次、追踪移动靶、贯穿双靶",
            "真实轨迹事件（反弹点、命中两次）；不是只统计 spawn 次数",
            "none", 150f, "SameRoomReset", "bounces,hits,trajectory", false);

        Add("T02-05", "T02", "explosion knockback and host displacement",
            "weapon,explosion,enemy", "P1-09", "FourPlayerCombatScenario",
            new string[] { "Explosion", "Knockback" },
            "靶旁有可击退目标", "目标旁爆炸、连锁爆炸、单击",
            "目标与环境各受一次；host 位移权威；cause 归属正确",
            "none", 120f, "SameRoomReset", "damage,displacement,cause", false);

        Add("T02-06", "T02", "fire/poison/ice/electric status lanes",
            "weapon,status,goop", "P2-03", "", new string[] { "Goop", "StatusEffect" },
            "四条 lane 分别对应四种状态", "分 lane 命中并观察地形变性",
            "真状态/DOT/cell/到期时间；仅 VFX 相似不算通过",
            "none", 150f, "SameRoomReset", "status,dot,cell,expiry", false);

        Add("T02-07", "T02", "melee swing and reload-parry",
            "weapon,melee,parry", "P2-01", "", new string[] { "Gun" },
            "指定端持近战/可格挡枪", "Casey 挥击；Fightsabre/军刀 reload 分别测试",
            "melee/parry 归属正确；军刀按自动枪处理；命中只一次",
            "none", 120f, "SameRoomReset", "melee,parry,ammo", false);

        Add("T02-08", "T02", "thrown weapon leaves hand and returns",
            "weapon,thrown", "P2-01", "", new string[] { "Gun" },
            "指定端持投掷枪", "离手、返回、途中死亡、途中切枪",
            "held/world visual 互斥；终态正确；丢枪后远端不再显示手持",
            "none", 120f, "SameRoomReset", "held,world,terminal", false);

        Add("T02-09", "T02", "gun morph before/after reload",
            "weapon,transform", "P2-01", "", new string[] { "Gun" },
            "指定端持变形枪", "reload 前后各开火一次",
            "枪形态/visualRevision 变化；不能用敌人变形代替",
            "none", 120f, "SameRoomReset", "form,visualRevision", false);

        Add("T02-10", "T02", "companion / multi-part / special animation",
            "weapon,companion", "P2-03", "", new string[] { "PlayerItem" },
            "指定端持召唤类武器", "召唤、移动攻击、切入切出",
            "owned entity 有归属与清理；part/anchor/sorting/material 正确",
            "none", 150f, "SameRoomReset", "ownedEntity,anchor,material", false);

        // --------------------------------------------------------- T03 projectile
        Add("T03-01", "T03", "same-frame burst ordering",
            "projectile,ordering", "P1-07", "ProjectileRuntimeTests",
            new string[] { "Projectile" },
            "四端同时在 burst 锚点开火", "同帧多弹齐射",
            "全部弹丸创建且顺序无关；无丢失、无重复命中",
            "none", 120f, "SameRoomReset", "spawns,hits,order", false);

        Add("T03-02", "T03", "owner dies before its first projectile arrives",
            "projectile,terminal", "P1-08", "PlanB0Counterexamples F2",
            new string[] { "AIActor", "Projectile" },
            "host 令 owner 死亡并让首枚该模板弹后到", "owner 墓碑先到，第一枚弹后到，模板缓存为空",
            "真实 projectile renderer/collider 正确创建；不依赖活 owner；不产生不可见危险",
            "directed-drop:spawn-definition", 150f, "SameRoomReset", "projectileCreated,ownerAlive,collider", true);

        Add("T03-03", "T03", "missing template must not become a generic bullet",
            "projectile,template", "P1-08", "", new string[] { "Projectile" },
            "请求一个未缓存模板", "首请求丢失后重发；再注入未知 descriptor",
            "有界 pending + 定向请求；未知描述符显式拒绝；不静默换通用弹",
            "directed-drop:first-request", 120f, "SameRoomReset", "pending,requests,rejectReason", false);

        Add("T03-04", "T03", "Spawn/End out of order",
            "projectile,ordering,terminal", "P1-07", "", new string[] { "Projectile" },
            "定向重排 Spawn/End", "1->3->2 与 2->1 两种交付顺序",
            "终态不被新 Spawn 复活；未见低序事件仍按因果执行一次",
            "reorder:1-3-2,reorder:2-1", 150f, "SameRoomReset", "terminal,spawnRejected", false);

        // ------------------------------------------------------------- T04 enemy
        Add("T04-01", "T04", "real combat room seals and unseals on native clear",
            "enemy,room,door", "P1-09", "FourPlayerExplorationScenario",
            new string[] { "RoomHandler", "DungeonDoorController" },
            "四人从 G1 原生门进入 T04，初始敌人 1 个、清敌后增援 1 个", "全员原生射击，完成两波后步行出门",
            "真封门；主机两次 HealthHaver.OnDeath 与最终 OnEnemiesCleared；各端无活敌、门解封并可穿越；超时不计清房",
            "none", 240f, "SameRoomReset", "sealed,enemies,unsealed,clearSeconds", true);

        Add("T04-02", "T04", "death/state/split/morph coverage",
            "enemy,death,split", "P1-09", "FourPlayerCombatScenario",
            new string[] { "AIActor" },
            "分别生成可分裂/可变形的敌种", "多种死亡与状态变化",
            "首末帧/危险关闭/loot/子实体各自断言；子 Spawn 重放不乱序",
            "none", 240f, "SameRoomReset", "firstFrame,lastFrame,loot,children", false);

        Add("T04-03", "T04", "boss phase and final death separated",
            "enemy,boss,phase", "P1-09", "FourPlayerBossScenario",
            new string[] { "BossHealthHaver" },
            "bossBay 内生成原生 Boss", "打到 phase 切换，再打到 final",
            "阶段结束不写 final tombstone、不提前清房/发奖励；final 才结算",
            "none", 300f, "NewSession", "phase,final,reward", false);

        // ------------------------------------------------------------ T05 pickup
        Add("T05-01", "T05", "one real enemy reward of 10 credits four wallets",
            "pickup,currency,enemy", "P1-01", "FourPlayerCurrencyScenario C-T1..T3",
            new string[] { "CurrencyPickup", "AIActor" },
            "Prepare 记录四端钱包；host 生成真实敌人并锁定 AssignedCurrencyToDrop=10",
            "host 原生击杀 -> 世界币出现 -> B 原生短路线吸取 -> 断言四端钱包",
            "四端各精确 +10；唯一地面副本；零拒绝；不可直接写钱包",
            "none", 150f, "SameRoomReset", "walletDelta,coinPieces,coinRejects,ledger", true);

        Add("T05-02", "T05", "independent spending keeps the difference",
            "pickup,currency,ledger", "P1-01", "plan 4.4 T05 combination case",
            new string[] { "CurrencyPickup" },
            "承接 T05-01 的 +10（同 case 连续观察，不重开进程）",
            "B 原生消费 3；随后重放旧 Grant/Ledger",
            "B 净 +7、其他端 +10；旧包不回滚、不双付",
            "duplicate:grant,reorder:ledger", 150f, "SameRoomReset", "walletDelta,appliedCommit", true);

        Add("T05-03", "T05", "concurrent claim and equipment spots",
            "pickup,claim,equipment", "P1-03", "FourPlayerPickupsScenario",
            new string[] { "PickupObject" },
            "两个真人同时接触同一币/同一装备", "并发 Claim、拒收、分享、箱子/商店位",
            "只有一个 Collected；唯一可见副本；装备 escrow 严格校验",
            "duplicate:claim", 180f, "SameRoomReset", "claims,collected,owner", false);

        Add("T05-04", "T05", "client native mint requires host adoption",
            "pickup,currency,counterexample", "P1-01", "FourPlayerCurrencyScenario source coverage",
            new string[] { "LootEngine.SpawnCurrency", "CurrencyPickup" },
            "四端锁定原生钱包；B 在 coinSource 生成原生币，其他人保持远离",
            "B 原生铸币 5 -> 等待主机采纳 -> B 原生走位吸取",
            "四端唯一地面副本与钱包各 +5；v17 未采纳时保留真实 product FAIL",
            "none", 90f, "SameRoomReset", "nativeCoins,walletDelta,deliveryTrace", false);

        // ------------------------------------------------------------ T06 effects
        Add("T06-01", "T06", "isolated terrain lanes and status expiry",
            "effects,goop,terrain", "P1-04", "FourPlayerEnvironmentScenario",
            new string[] { "Goop" },
            "四个 zone 相互隔离", "分 lane 命中并观察地形变性",
            "真 cell/危险/到期；仅 VFX 相似不能证明同步",
            "none", 180f, "SameRoomReset", "cell,status,expiry", true);

        Add("T06-02", "T06", "table flip, breakable and secret door",
            "effects,room-object", "P2-05", "FourPlayerEnvironmentScenario tables",
            new string[] { "FoldingTable", "MinorBreakable" },
            "tableA/tableB/breakA/breakB 已登记", "原生翻桌、破坏、secret door 触发",
            "四端原生对象状态一致；源死亡不影响已铺地形",
            "none", 180f, "SameRoomReset", "flipped,destroyed,secretOpened", false);

        Add("T06-03", "T06", "blank transaction exactly once (event2/event3/silent)",
            "effects,blank,txn", "P1-07", "FourPlayerEnvironmentScenario BLANK-TXN",
            new string[] { "ForceBlank", "MinorBreakable" },
            "event2/event3 的逐事件基线在四端 Ready 屏障之前锁定",
            "A/B/C/D 轮流发起 event2/event3、silent、TableTech，并重发 100 次",
            "每事务恰好执行一次；VFX 在事件到达后再锁存；旧 oracle 反例保留",
            "duplicate:blank-txn,directed-drop:blank-ack", 330f, "SameRoomReset", "txnExecutions,vfx,nearMismatch", true);

        // ------------------------------------------------------ T10 mini reward room
        // P5-21②d-2（用户裁定「任一人解锁即对全队开启」）：本用例额外驱动一次**客户端**的原生按键，
        // 断言四端各自那扇门都被权威状态打开、且只有开门者扣一把自己的钥匙。这一档环境里没有
        // 锁着且可开的钥匙门时，用例记具名缺口 `R1-DOOR-LOCK-NO-LOCKED-DOOR`（不算通过）。
        Add("T10-01", "T10", "mini reward room contents",
            "effects,reward,room-object", "P5-21", "FourPlayerEnvironmentScenario reward room",
            new string[] { "Chest", "PickupObject" },
            "T10 的 rewardPad/rewardPad2 已在 fixtures 资产里登记",
            "四端各自观察同一间奖励房的宝箱与拾取物，并由一个客户端解锁门锁",
            "四端同房名、同宝箱、同拾取物；门锁：解锁前四端都读到 locked，解锁后四端都读到 open",
            "none", 180f, "SameRoomReset", "chest,pickups,door-lock", true);

        // ------------------------------------------------------ T07 death/revive
        Add("T07-01", "T07", "rotating down and rescue",
            "life,revive", "P1-09", "FourPlayerLifecycleScenario",
            new string[] { "PlayerController", "CoopLife" },
            "downA/downB 固定倒地锚点", "轮流倒地、救援，两人同救",
            "血/输入/碰撞/装备/ordinal 与视觉完整；Alive 标记不足以通过",
            "none", 240f, "SameRoomReset", "downed,ordinal,rescuer,hp", false);

        Add("T07-02", "T07", "cancelled rescue and second death",
            "life,revive,cancel", "P1-09", "", new string[] { "PlayerController" },
            "承接 T07-01 的复活状态", "受伤取消、离开距离取消、再次致死",
            "取消原因记录；同一 ordinal 不重复结算；新 ordinal 优先于旧完成事件",
            "none", 240f, "SameRoomReset", "cancelReason,ordinal,deaths", false);

        // --------------------------------------------------------- T08 reconnect
        Add("T08-01", "T08", "short outage recovery with snapshot state",
            "reconnect,recovery", "P1-02", "FourPlayerReconnectScenario outage",
            new string[] { "RecoveryJournal" },
            "T08 内存在可快照的币/活弹/地形/倒地状态",
            "0.5s/2s 断流后恢复",
            "真实状态恢复；旧包拒绝；仅 ReadyPlayers==4 不通过",
            "outage:0.5s,outage:2s", 300f, "ReloadFloor", "recovered,staleRejected,objects", false);

        Add("T08-02", "T08", "client reload and late join",
            "reconnect,latejoin", "P1-02", "FourPlayerReconnect/HostContinuation",
            new string[] { "RecoveryJournal" },
            "四端开局后加入/重启一端", "client reload、late join、旧 incarnation 迟到",
            "库存/收益/世界币 baseline 安装完成后才 Ready；旧代次无效",
            "restart:client1", 300f, "NewSession", "baselineReady,rejectedOld", false);

        Add("T08-04", "T08", "a new participant joins a running session",
            "reconnect,latejoin", "P1-02", "FourPlayerReconnect/late join",
            new string[] { "RecoveryJournal", "AIActor" },
            "三端已在测试层内运行；第四端进程随后启动", "runner 在会话就绪标记出现后启动第四端",
            "同 epoch（不是新会话）；晚加入者继承加入前的实体与三方枪；三方画出晚加入者本体与枪；不重复参与者",
            "none", 600f, "NewSession", "baseline,epoch,objects,guns", true);
        foreach (CaseEntry lateJoin in entries)
            if (lateJoin.CaseId == "T08-04")
            {
                lateJoin.Budgets.Prepare = 240f;
                lateJoin.Budgets.AllReady = 300f;
                lateJoin.Budgets.Execute = 600f;
                lateJoin.Budgets.Observe = 60f;
                lateJoin.Budgets.Quiesce = 60f;
                lateJoin.Budgets.Reset = 60f;
            }
        Add("T08-03", "T08", "host restart with checkpoint rollback",
            "reconnect,host", "P1-05", "FourPlayerHostContinuationScenario",
            new string[] { "HostCheckpointState" },
            "检查点续局", "host 停启、rollback branch",
            "旧高序号->新低序号被安全接受；恢复中再重启不产生半基线",
            "restart:host", 300f, "NewSession", "floor,seed,stats,rejectedOld", false);

        // ------------------------------------------------------------ T09 stress
        Add("T09-01", "T09", "resident load with real death churn",
            "stress,perf", "P2-10", "FourPlayerStutterScenario",
            new string[] { "AIActor", "Projectile" },
            "驻留目标组 + 真实死亡更替组", "混合负载：弹/mesh/VFX/Goop/pickup",
            "工作量与占空比有记录；空场时间/只看峰值/假 5B 都不通过",
            "none", 300f, "ReloadFloor", "peakEnemies,peakBullets,dutyCycle,frameP95", false);

        Add("T09-02", "T09", "same workload under 80/150ms and directed loss",
            "stress,fault,perf", "P2-10", "",
            new string[] { "AIActor" },
            "同上，网络档由 runner 注入", "80±20ms/3% 丢包、150±50ms/10% 丢包、5% 重复、显式乱序",
            "每端独立结果；交付轨迹证明注入真实发生；非加载 >500ms 为 FAIL",
            "latency:80/20,latency:150/50,loss:3,loss:10,duplicate:5,reorder:explicit", 420f, "ReloadFloor",
            "frameP95,frameP99,netStalls,deliveryTrace", false);

        Add("FIXTURE-01", "T01", "native body oracle positive and shadow-only counterexample",
            "fixture,oracle", "R1-O03", "R1FixtureContractTests body predicates",
            new[] { "PlayerSprite", "tk2dSprite" },
            "Create only fixture-owned sprite copies from the local native body and shadow resources",
            "Observe a complete body; disable only the copied body renderer; keep the copied shadow visible; restore",
            "The exact-body oracle accepts the positive, rejects shadow-only, then accepts the restored copy",
            "none", 30f, "SameRoomReset", "instanceId,path,bodyVisible,shadowVisible,expectedNegative", true);

        Configure("HUB-01", "reference", "Native round trip and independent body reference.",
            "T00HUB/spawn0,T00HUB/spawn1,T00HUB/spawn2,T00HUB/spawn3,T01/center");
        Configure("HUB-02", "reference", "Native F1/F2 exit reference; must be last in a run.", "T01/center");
        Configure("FIXTURE-01", "reference", "Infrastructure self-test; deliberate copied-body mutation is not a product failure.",
            "T01/spawn0,T01/spawn1,T01/spawn2,T01/spawn3");
        Configure("T04-01", "reference", "Native initial wave, reinforcement, death and traversable clear-door reference.", "T04/center");
        Configure("T10-01", "reference", "Mini reward room authored in T10.room.json (one native chest plus one placed pickup).", "T10/chestA");
        Configure("T05-01", "regression", "Standalone preserved currency reference; references suite uses the combined T05-02.",
            "T05/coinSource");
        Configure("T05-02", "reference", "Self-contained reward +10, B spends 3, real Grant/Ledger replay.", "T05/coinSource");
        Configure("T06-03", "reference", "Event-key/slow-role/duplicate native effects reference.", "T06/center");
        // R4: the goop case reads real native cells (not a counter), so it can
        // carry the full contract; it owns the four zone anchors plus the source
        // spawn point.
        Configure("T06-01", "regression", "Host-native goop in four isolated zones; clients must match the host's real cells and their electric/frozen/fire transitions, and terrain must survive the source's death.", "T06/center,T06/waterZone,T06/oilZone,T06/poisonZone,T06/iceZone");
        Configure("T03-02", "baseline", "Current-product defect probe, not a promise of PASS.", "T03/ownerTerminal,T03/burst");
        // T08-04 is a regression case, not part of the references suite: it opens a fresh run for
        // the following case, so it cannot sit inside the reference chain that must end at HUB-02.
        Configure("T08-04", "regression",
            "Runner-started late joiner: same session epoch, pre-join native entity and three guns inherited, joiner drawn by the earlier peers.",
            "T08/lateJoinPad");
        Configure("T01-01", "draft", "Rectangle body sampling exists; full eight-way aim/gun contract is not implemented.", "");
        Configure("T02-01", "draft", "Mechanism sequence exists; full per-muzzle and attribution contract is not implemented.", "");
        Configure("T03-01", "draft", "Three host projectiles exist; four-source ordering/hit contract is incomplete.", "");
        Configure("T07-01", "draft", "Two victim rescue draft exists; full rotating/concurrent-rescuer contract is incomplete.", "");
        Configure("T05-04", "draft", "Unexecuted native-mint draft retained; outside R1 reference work.", "");
        return entries;
    }

    private static void Configure(string id, string suite, string notes, string anchors)
    {
        CaseEntry entry = entries.Find(delegate(CaseEntry candidate) { return candidate.CaseId == id; });
        entry.Suite = suite;
        entry.ImplementationNotes = notes;
        entry.RequiredAnchors = anchors.Length == 0 ? new string[0] : anchors.Split(',');
    }

    public static void ValidateContract(CaseEntry entry)
    {
        foreach (string value in new[] { entry.CaseId, entry.RoomId, entry.Title, entry.Participants, entry.InitialState,
            entry.Actions, entry.ExpectedObservations, entry.FaultProfile, entry.ResetChecks, entry.ObservationSchema,
            entry.ImplementationNotes })
            if (string.IsNullOrEmpty(value) || value.Trim().Length == 0 || value.IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0)
                throw new InvalidDataException(entry.CaseId + ": missing/multiline contract field");
        if (entry.Participants != "A/B/C/D" || entry.MechanismTags == null || entry.MechanismTags.Length == 0
            || entry.RequiredAssets == null || entry.RequiredAssets.Length == 0 || entry.RequiredAnchors == null)
            throw new InvalidDataException(entry.CaseId + ": missing participants/tags/assets/anchors");
        if (entry.Suite != "draft" && entry.Suite != "reference" && entry.Suite != "baseline" && entry.Suite != "regression")
            throw new InvalidDataException(entry.CaseId + ": unknown suite");
        if (entry.Implemented == (entry.Suite == "draft"))
            throw new InvalidDataException(entry.CaseId + ": draft/implemented contract disagreement");
        if (entry.ResetPolicy != "SameRoomReset" && entry.ResetPolicy != "ReloadFloor" && entry.ResetPolicy != "NewSession")
            throw new InvalidDataException(entry.CaseId + ": unknown reset policy");
        if (entry.Budgets == null) throw new InvalidDataException(entry.CaseId + ": missing phase budgets");
        foreach (float seconds in new[] { entry.Budgets.Prepare, entry.Budgets.AllReady, entry.Budgets.Execute,
            entry.Budgets.Observe, entry.Budgets.Quiesce, entry.Budgets.Reset })
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0 || seconds > 7200)
                throw new InvalidDataException(entry.CaseId + ": invalid phase budget");
        if (entry.Budgets.Execute != entry.DeadlineSeconds)
            throw new InvalidDataException(entry.CaseId + ": Execute budget differs from legacy deadline");
    }

    private static void Add(string caseId, string roomId, string title, string tags, string finding,
        string migratedFrom, string[] assets, string initialState, string actions, string expected,
        string faultProfile, float deadline, string resetPolicy, string schema, bool implemented)
    {
        CaseEntry entry = new CaseEntry();
        entry.CaseId = caseId;
        entry.RoomId = roomId;
        entry.Title = title;
        entry.MechanismTags = tags.Split(',');
        entry.RelatedFinding = finding;
        entry.MigratedFrom = migratedFrom;
        entry.RequiredAssets = assets;
        entry.InitialState = initialState;
        entry.Actions = actions;
        entry.ExpectedObservations = expected;
        entry.FaultProfile = faultProfile;
        entry.DeadlineSeconds = deadline;
        entry.ResetPolicy = resetPolicy;
        entry.ObservationSchema = schema;
        entry.Implemented = implemented;
        entry.Budgets.Execute = deadline;
        entries.Add(entry);
    }

    public static string Hash()
    {
        StringBuilder text = new StringBuilder();
        foreach (CaseEntry entry in All()) text.Append(entry.ToTsv()).Append('\n');
        foreach (TestCaseActions.Binding binding in TestCaseActions.All()) text.Append(binding.Fingerprint()).Append('\n');
        return R1PacketFacts.Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }

    public static void WriteCatalog(string path)
    {
        List<string> lines = new List<string>();
        lines.Add("caseId\troomId\ttitle\tmechanismTags\trelatedFinding\tmigratedFrom\trequiredAssets\t"
            + "participants\tinitialState\tactions\texpectedObservations\tfaultProfile\tdeadlineSeconds\t"
            + "resetPolicy\tobservationSchema\timplemented\tsuite\timplementationNotes\trequiredAnchors\tresetChecks\tphaseBudgets");
        foreach (CaseEntry entry in All()) lines.Add(entry.ToTsv());
        lines.Add("#catalogHash\t" + Hash());
        R1Evidence.WriteOnce(path, string.Join("\n", lines.ToArray()) + "\n");
    }

    public static CaseEntry[] Select(string roomSet, string caseSet, string layout, int roleCount, bool requireImplemented)
    {
        if (roleCount < 1 || roleCount > 4) throw new ArgumentException("RoleCount must be 1..4");
        if (layout != "probe" && layout != "groups")
            throw new ArgumentException("Unknown TestLayout " + layout);
        HashSet<string> rooms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> cases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CaseEntry entry in All())
        {
            rooms.Add(entry.RoomId);
            cases.Add(entry.CaseId);
            foreach (string tag in entry.MechanismTags) cases.Add(tag);
        }
        string[] roomTokens = SelectionTokens(roomSet, rooms, "RoomSet");
        if (string.Equals(caseSet, "facility", StringComparison.OrdinalIgnoreCase)) return new CaseEntry[0];
        bool implementedSelector = string.Equals(caseSet, "implemented", StringComparison.OrdinalIgnoreCase);
        string suite = string.Equals(caseSet, "references", StringComparison.OrdinalIgnoreCase) ? "reference"
            : string.Equals(caseSet, "baselines", StringComparison.OrdinalIgnoreCase) ? "baseline" : null;
        string[] caseTokens;
        if (implementedSelector)
        {
            // Ruling (execution-todo F.49 + the decision ledger row 9): `implemented` selects
            // RoomSet ∩ implemented.  Before this, "run every case that exists" was impossible in one
            // command: `all` pulled the drafts in and died on NOT_IMPLEMENTED, and `-AllowDraftCases`
            // turned the same drafts into failures.  The selector's contract is exactly that the
            // intersection is honest, so combining it with case tokens is rejected instead of silently
            // running a narrower set.
            caseTokens = new string[0];
        }
        else
        {
            // The specific rule answers first: "implemented,T10-01" would otherwise die on the generic
            // unknown-token error, which tells the caller nothing about how to spell the selector.
            if (caseSet.IndexOf("implemented", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new ArgumentException("CaseSet 'implemented' is a selector of its own: combine it with "
                    + "RoomSet (e.g. -RoomSet T10 -CaseSet implemented), not with case tokens (got '" + caseSet + "')");
            caseTokens = suite != null ? new string[0] : SelectionTokens(caseSet, cases, "CaseSet");
        }
        List<CaseEntry> result = new List<CaseEntry>();
        foreach (CaseEntry entry in All())
        {
            bool roomMatch = roomTokens.Length == 0, caseMatch = caseTokens.Length == 0;
            foreach (string token in roomTokens) roomMatch |= token.Equals(entry.RoomId, StringComparison.OrdinalIgnoreCase);
            foreach (string token in caseTokens)
            {
                caseMatch |= token.Equals(entry.CaseId, StringComparison.OrdinalIgnoreCase);
                foreach (string tag in entry.MechanismTags) caseMatch |= token.Equals(tag, StringComparison.OrdinalIgnoreCase);
            }
            if (!roomMatch || !caseMatch || (suite != null && entry.Suite != suite)) continue;
            // The `implemented` selector *filters* the drafts out (it does not turn them into the
            // NOT_IMPLEMENTED failure the live gate produces): its whole point is "run everything that
            // exists in one command".
            if (implementedSelector && !entry.Implemented) continue;
            if (layout == "probe" && entry.CaseId != "HUB-01")
                throw new ArgumentException("Probe supports CaseSet=facility or HUB-01 only, not " + entry.CaseId);
            if (roleCount != 4 && entry.CaseId != "HUB-01")
                throw new ArgumentException(entry.CaseId + " requires all four roles");
            if (requireImplemented && !entry.Implemented)
                throw new InvalidOperationException("NOT_IMPLEMENTED full contract: " + entry.CaseId);
            result.Add(entry);
        }
        if (result.Count == 0)
        {
            if (implementedSelector)
                throw new InvalidOperationException("IMPLEMENTED_EMPTY: RoomSet '" + roomSet
                    + "' has no implemented case, so -CaseSet implemented would run nothing");
            throw new ArgumentException("RoomSet/CaseSet intersection is empty");
        }
        // The binding table is also the execution order. A namespace-changing
        // case ends its run; it cannot silently contaminate another case.
        List<CaseEntry> ordered = new List<CaseEntry>();
        foreach (TestCaseActions.Binding binding in TestCaseActions.All())
            foreach (CaseEntry entry in result) if (entry.CaseId == binding.CaseId) ordered.Add(entry);
        foreach (CaseEntry entry in result) if (!ordered.Contains(entry)) ordered.Add(entry);
        if (requireImplemented)
            for (int i = 0; i < ordered.Count - 1; i++)
                if (ordered[i].ResetPolicy != "SameRoomReset")
                    throw new InvalidOperationException(ordered[i].CaseId + ": reset policy requires a fresh run before the next case");
        return ordered.ToArray();
    }

    private static string[] SelectionTokens(string value, HashSet<string> allowed, string parameter)
    {
        if (string.IsNullOrEmpty(value)) throw new ArgumentException(parameter + " cannot be empty");
        if (value.Equals("all", StringComparison.OrdinalIgnoreCase)) return new string[0];
        string[] tokens = value.Split(',');
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tokens.Length; i++)
        {
            tokens[i] = tokens[i].Trim();
            if (!allowed.Contains(tokens[i]) || !seen.Add(tokens[i]))
                throw new ArgumentException(parameter + " unknown/duplicate selector: " + tokens[i]);
        }
        return tokens;
    }

    public static CaseEntry ById(string caseId)
    {
        foreach (CaseEntry entry in All())
            if (string.Equals(entry.CaseId, caseId, StringComparison.Ordinal)) return entry;
        return null;
    }
}
