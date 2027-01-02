using System;
using System.Collections.Generic;
using System.Text;
namespace EtgMultiplayer
{
    // R2 wire protocol v18 (plan section 3.2): one identity envelope for every
    // gameplay datagram, so a bare pose can no longer bypass the world
    // generation, and an explicit origin binding instead of "whoever the socket
    // says".  The whole file is UnityEngine-free on purpose: the same source is
    // compiled into the plugin AND into the offline contract suite, so the
    // tested bytes are the shipped bytes.
    //
    // R3 keeps the same envelope and bumps the revision to 19 because the coin
    // traffic changes shape: a grant carries the cumulative commit instead of a
    // per-grant amount, a claim carries a transaction id, an acknowledgement
    // carries the receiver's durable watermark, and the income baseline is a
    // real snapshot (plan 6.2-6.5).
    //
    //   offset  size  field
    //   0       4     Magic (little endian)
    //   4       1     envelope message type (0x0F = world envelope)
    //   5       1     explicit scope: Control / Run / Floor
    //   6       2     floor; 0 for Run and Control scope
    //   8       4     sessionEpoch
    //   12      16    WireSessionId (fixed Guid byte layout)
    //   28      4     OriginBindingId
    //   32      2     innerPayloadLength
    //   34      2     reserved, must be 0 in this revision
    //   36      N     original message payload (carries its own seq/txn)
    public static class WireProtocol
    {
        // 20: the goop channel moved to the GoopWire contract (per-op definition
        // index, op ids and host ticks, a real request with floor/cut/want, a
        // definition table and the cell baseline).  A protocol-19 peer's goop
        // datagrams are rejected by revision, never half-decoded.
        // 21: the projectile template descriptor has its own contract
        // (ProjectileDescriptorWire): the host answers a directed descriptor
        // request even after the owner entity is gone, and an unresolvable
        // spawn is bounded by PendingProjectilePolicy instead of a window that
        // every snapshot refreshed.
        // 22: the template descriptor is *negotiated* (ProjectileDescriptorCatalog):
        // the terminal answer carries a catalog id + fingerprint instead of an
        // inline guid, and the handshake exchanges a content manifest fingerprint
        // (ContentManifest) so a peer that cannot resolve the session's content is
        // refused at join time instead of dropping unknown entities later.
        // 23: a blank relay carries the slot that authored the event (byte 5) and
        // is delivered back to that slot too.  The author already ran the effect
        // natively when it used the item, so it commits the relay sequence without
        // executing the replay.  Before this its own sequence was a permanent hole
        // in its relay stream, and every later relay waited out the 1.2s gap grace
        // before it could apply (R6-P02 measured 2.4s commit age on that path).
        // 24: the pose carries a weapon footer (revision byte + gun id + visual revision +
        // quantised aim angle + gun state).  25 widens it to 12 bytes by adding the hand the
        // shooter's own game was drawing at, quantised: without it a receiver can only place a
        // teammate's gun at a hard-coded guess.  26 keeps the 12 bytes but carries the sprite id
        // the shooter is drawing in place of the revision counter: a live gun's sprite changes
        // every few frames, so a revision derived from it rebuilt thousands of objects a minute,
        // while the sprite id is the same two bytes and lets the receiver re-sprite one object.
        // 27 adds the plan's 11.3 descriptor and the phase/operation bytes: the pose carries
        // phase + operation id + operation flags (a 4-byte widening of the footer), and a separate
        // low-frequency weapon descriptor (0x14) carries the equipment revision, the collection and
        // content hashes, the hand and muzzle anchors and the clip map, with 0x15 asking for one.
        // 28 adds the drop retract (0x5A, client -> host): the client that announced a shared drop
        // withdraws it when its own game takes the object back (a thrown gun that returns to its
        // thrower), so the host destroys the shared copy it had already made instead of leaving a
        // duplicate of a gun its owner is holding.  A protocol-27 peer does not know the type and
        // would keep the phantom, so the revision moves with the message.
        // 29 (R9, plan 12.4) widens MsgBlankUsed from 28 to 52 bytes: a blank request now carries the
        // initiator's blank-modification capabilities as a revision digest plus up to four item ids.
        // The host resolves those ids against its own database and recomputes every number, so the
        // wire never carries a strength value; a protocol-28 peer would read the wider datagram as a
        // malformed blank, so the revision moves with the layout.
        // 30 (R9, plan 12.3) adds the first active-item profile's two message types: 0x5B submits a
        // client's targeted strike (item id, monotonic use ordinal, aim point) and 0x5E announces the
        // host's answer with the accepted point.  A protocol-29 peer does not know either type and
        // would silently drop the submission, which is exactly the "item spent, nothing happened in
        // the world" failure this slice removes, so the revision moves with the message.
        // 31 (R9, plan 12.3) widens both to 28 bytes and adds the profile byte at [24], because the
        // goop profiles share the same request/answer pair: the host resolves the item against its own
        // database and runs the strike, the goop circle or the goop line that item actually provides,
        // and the answer names the profile so a receiver only plays the visual that belongs to it.  A
        // protocol-30 peer would read the extra byte as absent and execute every submission as a
        // strike, so the revision moves with the layout.
        // 32 (R9, plan 12.3) adds the control/time-stop profile to the same request/answer pair: the
        // submission now names profile 4, and the host runs the item's own in/hold/out programme on
        // its own enemies around the initiator's replicated position.  The layout is unchanged, but a
        // protocol-31 host does not know that profile and answers it with a refusal, which would spend
        // the initiator's item for nothing - the same failure mode that moved the revision before, so
        // the revision moves with the profile.
        // 33 (R9, plan 12.3) adds the shield/immunity profile to that pair: the submission names
        // profile 5 and the host records the window so its own projectiles stop at the shielded body.
        // A protocol-32 host does not know the profile and answers with a refusal, which would leave
        // the authoritative world ignorant of a shield the owner's own process is really running.
        // 34 (R9, plan 12.3) adds the heal/supply profile and gives the answer's first reserved byte a
        // meaning: profile 6 makes every receiving process apply the item's own "every player" rule to
        // its own body, and that application is keyed by the activation's owner plus ordinal - the
        // request already carries the owner in [5], so the answer carries it in [25].  Two peers can
        // both start their own ordinals at one, which is why the ordinal alone is not an identity and
        // why a protocol-33 receiver (reading [25] as reserved) must not be told this profile either.
        // 35 (R9, plan 12.3) adds the teleport/escape profile: the answer's point fields carry the
        // destination *room's* own base position, and the receiving end resolves that room in its own
        // dungeon and moves the initiator's body there with the item's own native teleport.  A
        // protocol-34 receiver would read those fields as a world point and skip the profile entirely,
        // which would leave a client's press unanswered - the same "spent for nothing" failure that
        // moved the revision for every profile before it.
        // A wire-layout change advances the revision instead of letting two incompatible builds
        // both claim the same number.
        // 39 (R9, plan 12.3, the escape family's own item) adds the escape-rope profile: the item is
        // not a `TeleporterPrototypeItem`, and its destination is *deterministic* - the floor's shop
        // under the entrance hierarchy, and otherwise the room the user came from - so the answer's
        // point fields carry the resolved room's own base position and the authority owns the reset of
        // the room the escape leaves.  A protocol-38 host does not know profile 10 and refuses the use
        // (the item spent for nothing, the body never moves anywhere), and a protocol-38 receiver would
        // skip the answer entirely - the same failure that moved the revision for every profile before.
        // 38 (R9, plan 12.3, the room-object category's second half) adds the flip *transaction*: the
        // environment packet grows a client->host status for "my own trigger flipped this table", so a
        // client's roll or native call is decided by the authority instead of being dropped.  A
        // protocol-37 host reads the status as neither a state nor a damage request and ignores it, so
        // the client's flip would be lost exactly as before.
        // 37 (R9, plan 12.3) adds the room-object profile: a client's folding-table press is submitted
        // and the authority creates the object inside the environment contract, so the item can no
        // longer leave a table only in the presser's own world.  A protocol-36 host refuses the unknown
        // profile (the item spent for nothing) and a protocol-36 receiver would ignore the answer - the
        // same failure that moved the revision for every profile before it.
        // 36 (R9, plan 12.3) adds the spawn-object entity profile: the submission names profile 8 and
        // the answer's point carries the authority's own creation point, while the entity itself
        // arrives at every peer through the ordinary actor replication.  A protocol-35 host does not
        // know profile 8 and refuses the use, so the client's item would be consumed with nothing
        // created anywhere, and a protocol-35 receiver would treat the answer as a profile it has no
        // handling for - the same "spent for nothing" failure that moved the revision for every
        // profile before it.
        // 41 (R9, plan 12.5, the damage half's second slice) widens that same damage-credit message
        // into a *ledger*: the total it carries is now cumulative for the whole generation rather than
        // for one activation, and the byte that used to be reserved carries the ledger's generation.
        // The width and the identity offset do not change, which is exactly why the revision has to:
        // a protocol-40 receiver would read a cumulative total as a second activation's amount and
        // apply the whole ledger again on every update, moving cooldowns it had already moved.  The
        // slice exists because the native rule credits every player for *any* enemy damage in the
        // process, so a client's items also owe their recharge to damage nobody in its own world
        // applied - the authority's gunfire, its environment, its goop, its turret, another client's
        // weapon damage - none of which has an activation to scope a window to.
        // 40 (R9, plan 12.5, the damage half of the item's own cooldown rule) adds the damage-credit
        // message: the native chain that recharges a damage cooldown runs inside the authoritative
        // damage path, so it only ever credits the players of *that* process - a client's own copy of
        // an item never recharged from the effect it paid for (measured as the client's own
        // `CurrentDamageCooldown` standing still while the authority's copy of the same item went
        // 600->400).  A protocol-39 host sends nothing, so a client's item keeps standing still, and a
        // protocol-39 receiver would read 0x5F as a message it has no handling for and drop the
        // credit - which is why the revision moves with the feature instead of beside it.
        // Revision 42 adds the death descriptor (0x1A): the authority's own `Die(finalDamageDirection)`
        // is the only place the killing direction and the killing damage's types exist, and without them
        // a receiving process can only guess which of the enemy's eight `die_*` buckets was the death -
        // measured as every peer playing the same bucket for two opposite kills while the authority played
        // two different ones, and holding the body for a fixed 1.2s instead of the clip's own length.
        // 43: `MsgCoopLife` widened from 36 to 56 bytes per slot (phase machine: phase/reason/
        // profile/lifeRevision/anchor/phaseTicks) - R10.1, plan 13.2.
        // 44: `MsgEnemyDeath` records carry a seventh byte, the corpse policy of the authority's own
        // chain (None for the native erase path, VisualOnly for the corpse the game really registers)
        // - R10.3, plan 13.4.6.
        // 45: R10.3 cause branch - the terminal death descriptor carries the victim's own status byte and
        // the native death variant the authority's chain ran, so a receiver can present the same timeline
        // (the record's own layout is documented at `MsgEnemyDeath`).
        // 46: R10.3 fire/status timeline - the pose footer carries both colours the shooter's own body
        // material is showing: the override stack (`_OverrideColor`, what poison/curse/ammo-drain write,
        // i.e. `GameActor.CurrentOverrideColor`) and the flat colour (`_FlatColor`, what the player's own
        // update writes while `IsOnFire`, i.e. the visible burn).  Measured before the fix: a receiver
        // given only the override stack shows nothing for a burning teammate, because native fire never
        // touches that channel (`PlayerController.cs:2191` writes the flat colour).
        // 47: R10.3 explosion row - the terminal death descriptor's flag byte gains a third meaning
        // (`FlagExplosion`): the victim's own death chain ran an explosion, so a receiving end presents
        // that explosion's visual from its own copy of the same prefab (no damage, force, projectile
        // deletion or goop - the authority keeps those).  The byte's layout is unchanged; the meaning of
        // a bit is a wire change all the same, which is why the revision moves rather than reusing 46.
        // Revision 48 puts the entity's own position into the enemy spawn definition (0x13):
        // the record was [6..7]=id, [8]=guidLen, [9..]=guid (9+guidLen bytes) and now carries
        // three floats of position after the guid (21+guidLen).  The byte layout of every other
        // message is unchanged; the version is bumped because a 47 process would read the payload
        // as it always did and simply ignore the tail - which is exactly the unpositioned replica
        // this increment removes.
        // R10（计划 13.5「延迟销毁/交互尸体」，§13 属 R10）：世界信封新增 `MsgCorpseState`（0x87）——
        // 权威端把"移动中的尸体"的位置广播出去，客户端按死亡实体 id 硬跟随。
        // 51: `MsgCorpseKick`（0x89）——客户端把本地踢动尸体的速度上报权威端，
        // 权威端用同一个原生入口施加到自己那一份上（服务端→客户端的运动广播不变）。
        // 52: `MsgCorpseBlastFx`（0x8A）——主机把"这一炸炸了哪几具尸体"的位置列表广播出去，
        // 其余端只重放表现（特效 + 震屏，不带伤害）。
        // 53: `MsgEnemyStatus`（0x8B）——权威端把敌人身上"哪几种状态 + 当前覆盖色"广播出去，
        // 接收端用同一个原生入口登记/注销覆盖色（不跑 effect，因此没有伤害）。
        // 54: `MsgEnemyDeath`（0x1A）的记录从 9 字节加到 14——多出的 `tintFlags` + RGBA 是
        // **权威端尸体路径写在那具尸体上的颜色**（`AIActor.ForceDeath`：死者身上带
        // `AppliesDeathTint` 的效果时用它的 `DeathTintColor`，燃烧的尸体因此是灰烬色而不是火红）。
        // 镜像身上没有效果在跑，这个事实只能由跑过那条链的一端送出来（反例 `r1-20260917-232420-608`：
        // 权威端尸体 `0.39,0.39,0.39,1`，客户端 `1.00,1.00,1.00,0.00`）。
        // 55: `MsgEnemyStatus`（0x8B）记录里那个"保留"字节改成**闪光序号**——权威端给原生
        // `HealthHaver.FlashOnHit` 装了只计数的 prefix，每次原生闪光把序号加一；接收端看到序号变了
        // 就在**本端**按原生那段 0.04 秒的时间线闪一下（拉白再放回稳态色）。这样闪的时长不再取决于
        // 采样能不能落进那 0.04 秒（§11.82 第 8 节：客户端 20 次对权威端 32 次，差的就是帧率）。
        // 56: `MsgActiveItemUse`（0x5B）的 [26] 从"保留"变成**发起者自己的协同结论**——尸体爆炸
        // （profile 11）的两个协同分支（`CORPSE_EXPLOSHOOT` 补射、`CRISIS_ROCK` 护盾）在原生的
        // 判据是 `user.HasActiveBonusSynergy(...)`，而 `user` 的背包只存在于发起者自己的进程
        // （权威端对远端玩家没有 PlayerController，它那边的 `item` 是数据库模板、`LastOwner` 为空），
        // 所以这两个 bit 只能由发起端算出来随请求上报；权威端仍然自己校验道具/房间/距离，玩法那一半
        // 也仍然只在权威端跑。协议 55 的进程会把这个字节读成 0（=没有协同），因此是"少跑一条分支"
        // 而不是误读，但布局变了就随协议号走。
        // 57: `MsgRunStats`（0x22）从"固定 4 槽的整表"改成**变化的参与者记录集合**——一条 36 字节
        // （slot、character、记录自己的版本、四个累计值），[5] 是"这一包是不是全量"的标志，
        // 节奏从 2 Hz 收到约 1 Hz 并每 5 拍来一次全量（计划 14.3.1：战斗中变化合批、目标约 1Hz、
        // 具体带宽实测、不每次 hit 广播全榜）。协议 56 的进程按 32 字节一条读，会读到错位的数据，
        // 所以布局一变就随协议号走。
        // 58: 统计记录长出**参与者身份**——一条 `MsgRunStats`／结算记录从 36 收到 52 字节
        // （末尾 16 字节是参与者的 Guid），`[2]` 变成标志位（离局保留／已退场），并且"一局里来过的人
        // 比座位多"开始上线：快照会带上已经不在场上的参与者记录（计划 14.3.2 参与者历史：统计按
        // 身份归并、slot 只作显示位置、离局保留、slot 换人不继承）。协议 57 的进程按 36 字节一条读，
        // 会读到错位的数据，所以布局一变就随协议号走。
        // 59: 结算的 `Begin` 从"reason + revision + 连接掩码"变成计划 14.3.3 要求的
        // `Begin(settlementId, branch, freezeTick, commitCut, membershipRevision)`：`MsgSettlement`
        // 的表头从 20 字节长到 68（新增冻结 tick、提交切口、成员版本、结算实例 id、分支 id、
        // 完整性标志位），校验和的覆盖面也从"只盖记录"扩到"盖表头（除校验和自身）+ 记录"，
        // 于是这些新字段本身是防篡改的；`MsgSettlementAck` 回带 settlementId/branch/cut，
        // 主机据此判"这一条 ACK 说的是**这一次**结算"。另外冻结前会给已接纳的命中一个**有限**
        // 期限去落地（计划 14.3.4），期限到了就冻结但把"数据不完整"标在表头上，不当成零。
        // 60: 结算表头再长一次（68 → 72）：把"冻结时仍未落地的已接纳事务数"也放上线。只标一位
        // "不完整"是不够的——客户端那一侧就没法显示/比对"到底多少笔没落地"（§11.94 实测：
        // 三个客户端在完整性那一行上只能读到 0，与权威端的 36 不一致）。
        // 61: 统计记录末尾长出**参战时长**（一条记录 52 → 56 字节，float 秒）：权威端每秒给在场的
        // 参与者累加一次，离场的那几拍不加；客户端只显示权威端的数（计划 14.3.7 的"参战时间"，
        // 0 与"未知"分开显示）。协议 60 的进程按 52 字节一条读，会读到错位的数据，所以布局一变
        // 就随协议号走。
        // 62: 结算表头再长一次（72 → 76）：把两张逐端位掩码放上线——"**谁**没确认最终状态"与
        // "**哪几个座位缺端**"（§11.94 只把它们留在主机的字段/日志里，接收端只能读到一位"不完整"，
        // 既说不出缺的是哪一端，也分不清"没确认"和"人不在"）。校验和照样盖表头，所以这两张掩码
        // 本身也是防篡改的。
        // 63: 统计记录末尾长出**按房间的份额**（一条记录 56 → 56 + 4×24 = 152 字节）：每个参与者
        // 在各房间里落了多少伤害、拿了多少击杀（含首领）。客户端自己不打伤害，房间/首领两个页签
        // 在它那边只能是空的（实测 `20260918-091309-500`：三个客户端的房间页签读到"伤害 0"），
        // 所以这份账必须跟着记录走。房间名不上线，只带 8 字节 FNV-1a 哈希（定长、四端一致），
        // 0 留给"其它房间"这一格；超出的房间按伤害降序并进"其它"，不静默丢掉。协议 62 的进程按
        // 56 字节一条读，会读到错位的数据，所以布局一变就随协议号走。
        // 64: 统计记录的卡片区长出**装备 id 串**（48 字节定长文本，记录 152 → 200 字节）：
        // 结算卡片上的图标网格与资源条要"真实来源"，而 id 的权威在主机（客户端只有本机那一份，
        // 实测 `20260918-135758-829`：客户端卡片 `items=0`）。ids 由主机每拍从真实原生状态读
        // （本机读 `PlayerController`，远端读 checkpoint 屏障里的 `RecoveryInventory`），
        // 写进记录随快照上线；接收端直接用，不再自己拼。布局一变就随协议号走。
        // 64 同版追加（**不动 `Revision`**，与 0x8C/0x8D 的矿车契约同例）：`MsgMagnificenceState`（0x8E，
        // 主机→全体，整份权威状态）与 `MsgMagnificencePickup`（0x8F，客户端→主机，累计量上报）是
        // P5-10 Magnificence 全局掉落调控器的加法型通道。旧端不认识这两个类型，
        // `IsCompletePacket` 与 `IsWorldPayload` 两处都会把它们丢掉（静默、不报错），
        // 于是新旧混跑时本机制只在新端之间成立，不会把旧端拖进半懂的状态。
        // 64 同版追加（**不动 `Revision`**，与 0x8C/0x8D 的矿车契约同例）：`MsgJammedAssign`（0x90，
        // 主机→全体，一具敌人的 Jam 判定）与 `MsgJammedState`（0x91，主机→全体，整层 Jam 集合的分块心跳）
        // 是 P5-26 Jammed 系统的加法型通道：判定改由主机用四人 Curse 均值掷一次并广播，客户端**不重掷**。
        // 旧端不认识这两个类型，`IsCompletePacket` 与 `IsWorldPayload` 两处都会把它们丢掉（静默、不报错），
        // 于是新旧混跑时本机制只在新端之间成立，不会把旧端拖进半懂的状态。
        // 64 同版追加（**不动 `Revision`**，与 0x8C/0x8D 的矿车契约同例）：`MsgLotJState`（0x93，
        // 主机→全体，本层"有没有 Lord of the Jammed"的裁决 + 四人均值）与 `MsgLotJPulse`（0x92，
        // 客户端→主机，"本端原生触发点被走到"的上报）是 P5-5 的加法型通道：原生触发点唯一
        // （`PlayerStats.RecalculateStatsInternal` → `Dungeon.SpawnCurseReaper`），触发权仍归原生，
        // 但**裁决**改由主机按四人 Curse 均值（`AverageCurse()`）做，四端据此在**同一时刻**生/灭
        // 各自的本地实体。旧端不认识这两个类型，`IsCompletePacket` 与 `IsWorldPayload` 两处都会把
        // 它们丢掉（静默、不报错），于是新旧混跑时本机制只在新端之间成立，不会把旧端拖进半懂的状态。
        // 64 同版追加（**本批整批不动 `Revision`**，与 0x8C/0x8D 的矿车契约同例；本段是本批新消息的
        // **人读唯一真源**——每条的长度/偏移以各自 `*Wire` 类里的常量为准，本段照抄它们）：
        //
        // 本批（2026-09-20）共 6 项 + 2 条裁定，**全部走加法型/同版追加**，一条都不改既有报文的既有字节、
        // 也不扩任何共享枚举空间。之所以不做 `Revision 64→65`：本批唯一"改动落在共享枚举空间"的候选是
        // `P5-7` 的**路线 A**（把 `0x7D` 的 `[24]` 状态字扩出 `EnvironmentShrineRequest = 7`，命中
        // 判据 J2，`Rev 38` 就是为同类改动升的版），改走**路线 B**（独立的 `0x96/0x97`）之后整批零升版：
        // 旧对端在 `IsCompletePacket` 的 `default: return false` 与 `IsWorldPayload` 白名单两处
        // 静默丢掉不认识的新类型，行为退回到今天，不会错读、不会把旧端拖进半懂的状态。
        // ⇒ `EtgMultiplayerEnvironment.cs` 的 status 白名单与 `0x7D` 的 case **一行未改**，
        //   `EnvironmentShrine*` 常量**不落地**（本批不扩共享枚举空间）。
        //
        // V-1② 内核丢弃计数器（**无新 opcode**）：`MsgHeartbeat`（0x02，控制域、裸包、双向）尾部
        //   [24..27] = u32 小端，本端**在这一条连接上**累计成功发送的数据报数；长度 24 → 28。
        //   判据仍是 `data.Length >= PacketSize`（**禁止**收紧成 `==`，否则新旧心跳互相拒收、对端被判
        //   离线），旧端只读 [0..23]、从不看尾部；`MsgPlayerState` 的长度是精确判据、不能加尾，
        //   `MsgIdentity` 的尾部已被 origin binding 用掉——同 `MsgIdentity` 的尾字段先例。
        //   接收端按 (sessionEpoch, origin binding) 取**两个计数器的快照**作基线，差值
        //   lost = (自报 − 自报基线) − (解出 − 解出基线) 钳 0，诊断串读作 `lost=slot:N/...`。
        //
        // P5-25② 玩家 6 种 meter（**无新 opcode、长度不变**）：`MsgVitalsReport`（0x34）与
        //   `MsgVitalsSnapshot`（0x35）每条核心记录的 **`offset+3`** 从"保留恒 0"变成状态位
        //   （`MeterWire.StatusOffsetInCore = 3`，长度 `VitalsCoreSize = 56`/`VitalsRecordSize = 104` 不变）：
        //   bit0 fire(0x01)、bit1 poison(0x02)、bit2 curseAura(0x04)、bit3 petrified(0x08)、
        //   bit4 rage(0x10)；`KnownMask = 0x1F`，**bit5..7 必须写 0**（`ReservedMask = 0xE0`，
        //   读写两侧都掩码）。旧包那一字节本来就是 0 ⇒ 读作"无状态"；潜行**不占**这一位
        //   （它早已在 `PLAYER_STATE[6] & 0x04 = FlagStealthed` 上）。纯表现层，不参与任何判定。
        //
        // P5-6 属性：`MsgPlayerStats`（0x94，client→host，floor，**113** 字节）
        //   与 `MsgPlayerStatsSnapshot`（0x95，host→all，floor，`12 + 109×count`，count ≤ 4）。
        //   0x94 = `[0..3] magic | [4] 0x94 | [5] slot | [6] count(=21) | [7] ProtocolRevision |
        //   [8+5i..12+5i] {statIndex u8, value f32}`；21 个索引固定为
        //   {0,1,2,3,4,5,6,8,9,10,11,12,15,16,17,18,21,22,28,25,23}（末项为去Turbo敌弹贡献，Curse=14 不发
        //   ——它的权威仍在 vitals `offset+2`）。0x95 每条记录 109 字节 = {slot u8, count u8, reserved u16,
        //   21×{idx u8, f32}}。真源 `PlayerStatsWire`。
        //
        // P5-7 神龛框架（**路线 B**，从而零升版）：`MsgShrineUse`（0x96，client→host，floor，**28** 字节）
        //   `[0..3] magic | [4] 0x96 | [5] slot | [6] flags | [7] ProtocolRevision | [8..11] shrineId u32 |
        //   [12..15] txn u32 | [16..19] x f32 | [20..23] y f32 | [24..27] 复写位 u32（低 2 位=决策请求，
        //   其余 0）`；`MsgShrineState`（0x97，host→all，floor，**18** 字节）
        //   `[0..3] magic | [4] 0x97 | [5] slot | [6] state | [7] ProtocolRevision | [8..11] shrineId u32 |
        //   [12] state（权威状态/裁决）| [13..16] txn u32 | [17] requesterSlot`。
        //   0x97 **兼作 ACK**：发起端按 (shrineId, txn) 停止重试，主机按同一对幂等登记（重复提交不再扣成本）。
        //   `AdvancedShrineController` 的加权抽签因此落在主机（否则四端会抽到不同的 cost/benefit）。
        //
        // P5-9 神龛持久状态（**无线格式变更**）：状态进主机 checkpoint 的**不透明 blob**
        //   （`MsgCheckpoint` 0x0E 的分块与表头不变），涨的是**独立的** `RecoveryFormat` **5 → 6**
        //   （`src/EtgMultiplayerRecoveryState.cs`）⇒ 旧恢复文件被**明确拒绝**（不是错读）。`Revision` 不动。
        //
        // P5-11 生命分配器：`MsgHeartStorage`（0x98，host→all，floor）头部 12 字节
        //   `[0..3] magic | [4] 0x98 | [5] flags（bit0 = 全量对账）| [6] count u8（1..4）|
        //   [7] ProtocolRevision | [8..11] revision u32`，逐槽 `[12+2i] slot u8 | [13+2i] halfHearts u8`
        //   （**这一条没有 `[5]=slot`，`[6]` 是 count 而不是 revision**，与下面
        //   0x96/0x97/0x99/0x9A/0xA0/0xA1 的 `[5]=slot / [6]=flags / [7]=revision` 排法不同）
        //   ⇒ 总长 = `12 + 2×count`：全量 count=4 ⇒ **20**，单槽变化 count=1 ⇒ **14**。（`MsgHeartDeposit`（0x99，client→host，floor，
        //   **17** 字节：`[0..3] magic | [4] 0x99 | [5] slot | [6] flags(=0) | [7] ProtocolRevision |
        //   [8] heartKind（1=半心，2=整心）| [9..12] txn u32 | [13..16] pickupNetId u32`
        //   ——**比设计包 §5.2 多 3 字节**：设计包表里没有 `pickupNetId`，而复用既有
        //   `MsgPickupRemove` 权威移除必须有它，故以其 Wire 类为准）／`MsgHeartWithdraw`（0x9A，
        //   client→host，floor，**12** 字节：`[0..3] magic | [4] 0x9A | [5] slot | [6] flags(=0) |
        //   [7] ProtocolRevision | [8..11] txn u32`）。真源 `EtgMultiplayerHeartStorageWire`。
        //
        // P5-19 宝箱传送器：`MsgChestCarry`（0x9B，client→host，floor，`12 + 11×count`，count 1..4 ⇒ 56；
        //   记录 11 字节 `quality i8 @0 | flags u8 @1（bit0 glitch、bit1 rainbow、bit2 locked、
        //   bit3 synergy，bit4..7 恒 0）| pad u8 @2（bit0 = DOUBLE_TELEPORTERS 协同，其余 0）|
        //   x f32 @3..6 | y f32 @7..10`，x/y 是**格坐标**不是世界坐标）／`MsgChestCarryAck`（0x9C，
        //   host→client，floor，**14** 字节：`[8..11] token u32 | [12] status u8（1 登记/2 重复/3 拒绝）|
        //   [13] reason u8`）／`MsgChestCarryRemove`（0x9D，host→all，floor，`13 + 14×count`；
        //   记录 14 字节 `chestOrdinal u16 @0..1 | x f32 @2..5 | y f32 @6..9 | quality i8 @10 |
        //   flags u8 @11 | pad u8 @12 | reserved u8 @13`）。
        //   **与设计包 §6.2 的两处偏差**（以其 Wire 类为准）：① 每条记录从 `chestOrdinal u16`
        //   扩成"主机裁决出来的落点 + 外观"（`Chest` 是 `DungeonPlaceableBehaviour`、不是 `PickupObject`，
        //   设计包 §6.3 说的 `RegisterHostPickup`（现为 `RegisterOwnedHostPickup`）用不上）；② 50% 的 Boss 前厅判定因此移进主机，
        //   四端不再各掷一次。真源 `ChestCarryWire`。
        //
        // P5-12/P5-13 同伴与 Guon（各端本地重建）：`MsgCompanionState`（0x9E）／`MsgCompanionEnds`（0x9F），
        //   两者都归 **run 作用域**（"这一局里的东西"，`RunScopedTypes` 已列；会话闸门要求 run）。
        //   0x9E（持有端→主机→全体，**变长**）`total = 26 + Σ(18 + defLen)`，每轮实体≤20，按1164字节分包，
        //   `defLen ∈ {0} ∪ [1..40]`（kind=1 是 AIActor guid 的 ASCII 长度；kind=2/3 的环绕体基数是
        //   4 = LE int32 物品 id，Revision 132 起可带 creator-slot ASCII 后缀；**kind=4 = 悬浮召唤枪**
        //   的 12B 姿态载荷 `gunId u16 | spriteId u16 | aim u16 | relX/relY i16 | creatorIndex u8 |
        //   creatorKind u8`，见 Revision 136）；表头含sequence、floor、binding、2字节保留和sourceTick，记录从
        //   `[26]` 起 `key u32 | flags u8（bit0 带定义、bit1 FlipX、bit2 moving、bit3 visible、
        //   **bit4 = kind4 专用垂直 FlipY**；kind=1..3 仍逐字拒该位）| kind u8 | clip u8 | frame u8 |
        //   angle u8 | defLen u8 | worldX f32 | worldY f32 | def`。20个最大定义分19+1条发送。
        //   0x9F（定长形态、变条数）`total = 12 + 4×count`，`[8..11] sequence u32`，`[12..]` 每 4 字节一个
        //   `key u32`。挡弹是玩法级物理碰撞（`PlayerOrbital` 必须真的进 `owner.orbitals` 并带 rigidbody），
        //   而接收端没有 `PlayerController`，**绝不**调用 `PlayerOrbitalItem.CreateOrbital` /
        //   `PlayerOrbital.Initialize`（那条路径要求真 owner、且会把自己塞进 `owner.orbitals`）——
        //   接收端只重建**表现**：kind=1..3 是 Instantiate 原生预制体后销毁除 tk2d 视觉栈以外的全部
        //   MonoBehaviour（AI/血量/碰撞/弹幕/行为树一次性消失）；kind=4 因 `HoveringGunController.OnDestroy`
        //   （`decompiled/HoveringGunController.cs:433-459`）会无条件 `DoDefaultSynergyPoof` + 收尾音频，
        //   拆组件本身即副作用，改走 R2 预留的等价退路：裸 `GameObject + tk2dSprite`，`SetSprite` 目标
        //   枪图集 + 上报 spriteId、`PlaceAtLocalPositionByAnchor(MiddleCenter)`，不跑 Initialize/Fire/扣弹，
        //   恒 0 碰撞体（momus §③ addendum 记录）。跟随/环绕/逐帧贴图/悬浮姿态由
        //   `EtgMultiplayerCompanions.cs` 自己驱动，**不重建挡弹**（副本恒 0 碰撞体，诊断行 `blocked=0` 即该判据）。
        //   真源 `CompanionsWire`（常量若再调整请同步本段）。
        //
        // 门锁（本批判定④"任一人解锁即对全队开启"）：两条都定长 **32** 字节、floor 作用域。
        //   `MsgDoorLockRequest`（0xA0，client→host）`[0..3] magic | [4] 0xA0 | [5] slot |
        //   [6] doorClass（0=DungeonDoorController、1=InteractableLock）| [7] ProtocolRevision |
        //   [8..11] txn u32 | [12..15] doorId u32（≥1）| [16..19] x f32 | [20..23] y f32 |
        //   [24] lockMode（门类一律 0）| [25] want（0=WantKey（说服主机解锁，钥匙由发起者自己扣）/
        //   1=WantUnlocked（本端已开过，主机只开门）/ 2=WantBusted（本端撬坏了锁），域 0..2）|
        //   [26..31] 保留 0`；
        //   `MsgDoorLockState`（0xA1，host→all）`[5] doorClass | [6] state（0=LOCKED、1=UNLOCKED_BY_KEY、
        //   2=BUSTED）| [7] ProtocolRevision | [8..11] doorId | [12..15] txn（0=非请求触发的快照）|
        //   [16..19] x | [20..23] y | [24] unlockedBy（255=无、0=主机、1..3=客户端槽位）|
        //   [25] lockMode | [26] doorRevision u8（每门单调，接收端用 wrap-safe 有符号差比较，
        //   同 `HandleEnvironmentState` 的口径）| [27..31] 保留 0`。
        //   0xA1 **兼作 ACK**（没有独立 ACK：主机拒绝时回一条"当前权威状态"给请求者，即"以权威为准"）。
        //   0xA0 的 txn 与 `0x7D` 共用同一本 `connection.environmentLedger`。
        //   真源 `DoorLockWire`（`RequestSize`/`StateSize`/偏移常量），文件头有逐字段清单。
        //
        // 作用域：上面**除 0x9E/0x9F 外全部是 floor**（`ScopeOf` 未列出的类型默认 `ScopeFloor`）
        //   ⇒ 只有 `0x9E/0x9F` 两行进 `RunScopedTypes`，其余**不要**加进 run 表（塞进去会破
        //   `tests/test_r2_contracts.ps1` 的两条不变式：run ⇒ 必在世界载荷白名单内、
        //   世界载荷 ⇒ 作用域必为 floor 或 run）。
        //   与协议无关但同批的记录：`P5-28`（倒地开 ESC 菜单）**不新增任何 opcode / 长度 / 作用域**，
        //   沿用既有 `0x60` 生命周期记录。
        // 65: Revision 64 → 65 批次（2026-09-22 用户裁定"开 Revision 64 → 65 批次"）。本批的升版理由
        //   是下面两处**改既有消息语义/布局**的变更（J1/J2 成立 ⇒ 随版本号走）；其余新增均为加法型
        //   （N1+N2，旧端静默丢）：
        //   ① `MsgEnemyStatus`（0x8B）的状态位集从 0x0F 扩到 0x1F（批次⑦）：新增 bit4
        //      `StatusOtherTintBit` 覆盖"四个原生 effectIdentifier（poison/fire/freeze/charm）之外的
        //      染色源"——cheese、`BroController` 的 "BroEnrage"、`ShaderProjModifier` 的 shader 属性名
        //      ……这是一个**开放字符串集合**，位集逐名穷举不可行；判据是"无四位但覆盖色有效"，接收端
        //      用合成 key `etgm-other-tint` 登记同一份终值色（接收端不跑 effect，不需要原始 key 名）。
        //      记录长度/偏移不变（仍 8 字节）；旧端对未知位本就按 `StatusIdentifiers` 数组长度忽略，
        //      不会错读，但语义已属"已冻结消息的原地扩展" ⇒ 按裁定升版。
        //   ② `MsgEnemyDeath`（0x1A）**迁可靠流（W-1）**：包尾 +4 字节 `streamSeq u32`
        //      （`IsCompletePacket` 判长同步改为 `8 + 14×count + 4`，仍精确防截断）；每层一条流，
        //      命名空间进 `ReliableStreamRegistry`（`TransactionDomains.Death = 4`），接收端按前缀提交、
        //      空洞整包挂起；客户端经 `MsgEnemyDeathAck`（0xA4，12 字节，`[8..11] = terminal u32`）
        //      回报本层水位，主机按 (peer, 环内 seq > terminal) **定向补发**，取代 P3-1 的 6 次盲重发
        //      （`PendingDeathResend` 的死亡半边退役、移除包半边保留；代价 = 洞后面的敌人消失会晚到
        //      一个补发窗口，即裁定接受的"敌人消失会晚一点"）。
        //   ③ `P5-19①` 地图点选传送两条新消息（加法型 N1+N2，本批一并落地并接线）：
        //      `MsgMapTeleportRequest`（0xA2，client→host，floor，32 字节）与 `MsgMapTeleportVerdict`
        //      （0xA3，host→client，floor，16 字节）。授权语义（裁定原文）：**只允许跳到本端已访问
        //      房间** —— 发起端在 `MinimapUIController.AttemptTeleport` 的 prefix 里断言
        //      `RoomHandler.RevealedOnMap`（本端已访问凭证），主机侧只校验"目标格在同层房间表里
        //      解析得出同一房间"；放行后才执行原生 `AttemptTeleportToRoom`（每进程只传本端玩家）。
        // 65→66（2026-09-23，goal v2「四端视觉一致性」）：`MsgEnemySnap` 的**位置分辨率**从 1/8 单位
        //   （`(short)Mathf.Clamp(p * 8f, …)`，向零截断）提到 **1/16 单位 + 四舍五入**。
        //   动的是既有报文的既有字节语义（不是新增字段），所以按 J2 升版；混跑时旧端按 `/8f` 解出的
        //   坐标会**大 2 倍**（明显错位），因此这一版必须四端同版 —— 与 R11 起的"必须同版"口径一致。
        //   证据：`run=20260923-004555-059`（paritysweep，6 具静止实体）主机 `posX=159.8125`、
        //   B/C/D `159.749985`（截断到 2556/8）⇒ 客户端每具敌人整体偏左上 1 像素（1/16 单位）。
        //   改后同一跑批的 `posOK` 由 0 变 1（见矩阵 `docs/boss-enemy-visual-parity-2026-09-23.md`）。
        // 67→68（2026-09-23，goal v3「四端视觉一致性」）：`MsgEnemySnap` 记录里那个**保留字节**
        //   （`[off+9]`，revision 55 起一直是 0）改成**权威端影子的精灵 id**（`ShadowObject.spriteId`，
        //   255 = 权威端这一刻没有影子对象）。这是 55→56 把 `MsgEnemyStatus` 的保留字节改成闪光序号
        //   之后的同一种改法（**动既有字节语义** ⇒ 按 J2 升版；混跑时旧端把这一字节当保留、读到的
        //   非 0 值会被 `EnemySnapDefinedFlags` 之外的检查放行，不影响坐标/姿态，只是影子贴片不跟）。
        //   背景：主机上有一类敌人的影子由**行为脚本**驱动动画（`AttackMoveBehavior.shadowInAnim/
        //   shadowOutAnim`、`GripMasterBehavior`、`GatlingGullIntroDoer`、`BloodbulonController`，
        //   `decompiled/AttackMoveBehavior.cs:231/482`），复制体不跑行为 ⇒ 只跟着 prefab 的默认贴片。
        //   证据：`run=20260923-192633-621`（paritysweep，Bullet Shark，小怪通道）主机
        //   `shadowSid=14`（`shadow_east`）而 B/C/D 恒 `4` ⇒ 判据 `shadowSid 14!=4` 三端全红；
        //   Boss 通道本来就有 `BossFrame.shadowSprite`（`EtgMultiplayerBosses.cs:44` 起的 `shadowSprite`），
        //   小怪通道缺同一件事。
        //   **同一次升版还改了 `MsgEnemySnap` 的 `frameIdx` 语义**（同样是"动既有字节语义"）：
        //   主机**没有当前 clip** 时不再发 `clip=0/frame=0`，而是 `frame=255` 哨兵（= "这一刻没有帧"）。
        //   那对旧值在线上与"clip 0 第 0 帧"不可区分，接收端照单施加 ⇒ Kill Pillars 复制体被摆到
        //   `shadow_in` 第 0 帧（`sid=278`）而主机是 77（恒定 `77!=278`，见台账 F.202）；新接收端见到
        //   255 直接不施加（保持 prefab 默认）。真 clip 帧数 ≤32 ⇒ 255 取不到；旧接收端把它 clamp 到
        //   最后一帧 = 改动前的行为，混跑不炸。
        // 66→67（2026-09-23，goal v2「四端视觉一致性」）：敌人**定义/生成包**（`MsgEnemySpawn`）末尾
        //   **新增 1 字节**（加法型）：bit0 = "主机这一具是 dummy 条目的 `realPrefab` 本体"。
        //   背景：`EnemyDatabase` 里有一类条目是 `AIActorDummy`（占位/雕像 prefab，例如 Kill Pillars 的
        //   条目 `BossStatuesDummy`），主机的**雕像**与雕像里出来的 **Boss 本体**共用同一个 guid
        //   （`decompiled/AIActor.cs:825-827` 用 `realPrefab` 生成、guid 不变）⇒ 客户端只看 guid 分不出
        //   该立雕像还是该立本体：立雕像 ⇒ Boss 战时客户端只有石像（用户报的"客户端看不到 Boss"）；
        //   立本体 ⇒ 开战前客户端多一个 Boss。旧端读不到这一字节时按"立条目 prefab"（= 现状）处理。
        //   证据：`run=20260923-031012-507`（paritysweep，`BossStatuesDummy`）主机 `active=1/sprite=AK47/sid=77`、
        //   客户端 `active=0/sprite=-/sid=-`（整具不可见）。
        // 69: the shared IP/Steam foyer lobby adds authoritative ready, names,
        // snapshots and prepare acknowledgements; older clients must rejoin
        // with the matching DLL rather than silently skip the lobby gate.
        // 73: slot assignment carries the host's explicit permission to leave
        // the team screen for native character selection.
        // Revision 74 adds bounded, host-authored Ammoconda body snapshots (0xAC).
        // 75 binds removal/rejection acknowledgements to a fresh admission attempt.
        // 76 adds atomic, host-authored king/Dragun child presentation (0xAD).
        // 77 freezes table identities across movement.
        // 78 transmits table rigidbody world positions, not the stationary cover root;
        // MsgTableFlip byte 26 names the accepted pusher (0 = host, 1..3 = client).
        // 79 requires the host's resolved dungeon layout in the generation snapshot.
        // 80 identifies the 2026-09-29 SteamNetworkingSockets test distribution
        // (revision 79 plus the S2/S3/V01-V05 and S4 fixes); peers with a
        // different revision refuse to mix instead of silently tolerating a
        // build mismatch.
        // Revision 81 adds the host-authored Dragun bridge terminal environment state.
        // 82: boss child poses carry native Dragun char/crack material state.
        // 83 marks streamed boss death terminals and adds their floor-scoped camera/fade state.
        // 84 adds host-authored enemy gun warning sights (0xB0); old builds must not
        // join fights without the corresponding pre-fire presentation channel.
        // 85 adds the sender's primary collider pixel corners to each pose. Older
        // builds cannot safely distinguish doorway visibility from room admission.
        // 86 adds complete host-authored Rat/Dragun knife reticle sets (0xB1).
        // 87 adds native Beholster charge sprite sets (0xB2).
        // 88: host pressure-door terminal snapshots use environment kind 8.
        // 91 identifies the v0.9.5 distribution; reject older builds at admission.
        // 92: CheckpointPlayer includes NPC contributions; raw upload/restore payloads
        // are incompatible even though the chunk envelope itself is unchanged.
        // 94 adds durable NPC reservations/results/claims and recoverable recipient receipts.
        // 95 identifies the v0.9.6 test distribution, including Meduzi's native
        // crawl sprite mapping and full-width Goop validation. Reject older
        // presentation/validation contracts at admission; recovery formats stay unchanged.
        // 96: actual native explosion visual stream replaces inferred death-flag VFX.
        // Both peers must agree: old peers would silently miss PreDeath/chain events.
        // 97: adds observed intro eye sprites (0xB6); never starts native client intro.
        // 98: native fireplace state/replay and queued switch requests use environment kind 9.
        // 103: enemy snapshot bit 5 carries native IsGone independently of collision/visibility.
        // 105: floor descriptor byte 27 selects native Boss Rush flow (0/2/3).
        // 106: enemy snapshot bit 6 preserves inactive authority objects without retiring their ids.
        // 107: host-observed Gull corpse and crow presentation uses floor-scoped 0xB7.
        // 108: enemy removal flag 0x04 silently retires a companion's obsolete enemy replica.
        // 109: Gull presentation accepts enemy id zero, matching the shared enemy allocator.
        // 112: B9 particle/clipped-sprite records, B6 combat trail geometry,
        // BA native Mimic beam mesh, BB Dragun effects and column environment kind 12.
        // 113: BC native Mine Flayer trail meshes, BD Cannonbalrog smoke frames,
        // and B2 Meduzi muzzle / Cannonbalrog eye kinds require matching peers.
        // 114: BE host-observed DemonWall death replaces native client death.
        // 115: B9 material descriptors, BE runtime shadow (seven parts),
        // and BA independent native vertex/index capacities require matching peers.
        // 116: goop definition tables distinguish same-name resources by content fingerprint.
        // Older readers reject those tables, so mixed-version sessions must not negotiate.
        // 117: immutable goop snapshot operation cutoff.
        // 118: empty authoritative goop snapshots; decoded counts are cells, not bytes.
        // 119: layered goop rasters preserve overlapping definitions.
        // 120: companion state/end bind floor and origin; explicit upgraded orbital kind.
        // 121: charge presentation kind 6 is the audited Mimic intro muzzle flash.
        // 122: weapon descriptors bind floor and owner incarnation in bytes 32..39.
        // 123: bounded, digest-checked complete coin snapshots replace truncated single packets.
        // 124: grants and coin ledger repairs carry the authoritative terminal revision.
        // 126: authored audio uses connection streams with explicit receiver-storage ACKs.
        // 127: ordered authored audio emitter position and lease termination frames.
        // 128: player shot frames/ends bind floor and accepted origin; relay preserves origin.
        // 129: identity announcements bind wire/epoch/sequence and authoritative roster;
        // roster controls also carry their wire session.
        // 130: shrine reservations and completions carry the exact requester binding.
        // 131: recovery handshakes echo a per-attempt nonce, not only a process identity.
        // 132: companion orbital definitions may carry an exact creator-slot suffix after the
        //      4-byte item id (4..4+OrbitalVariantMax bytes).  A 131 peer rejects any defLength != 4
        //      and drops the whole companion state packet when one record fails to parse, so the
        //      two generations must never share a revision.
        // #240（2026-10-18，**本批不动 `Revision`**，与 0x8E/0x8F、0x90/0x91 的加法型通道同例）：
        //   `MsgEnemyHealth`（0xC2，主机 → 全体，floor，`8 + 14×count`，count ≤ 82）把每个敌人的
        //   `HealthHaver` 的当前值与上限按**实例级线上 id**镜像给对端（mode = delta/snapshot/spawn，
        //   逐实体 `seq` 防乱序）。既有报文一个字节都不改，旧端在 `IsCompletePacket` 的
        //   `default: return false` 与 `IsWorldPayload` 白名单两处静默丢掉它（= 今天的行为），
        //   所以不需要升版。长度/偏移的真源是 `EnemyHealthWire`，本段照抄它。
        // 133（2026-10-20，本批唯一一次升版；#207 是本批最先落地票）：新增 0xC4 = MsgEnemyChildAnim，
        // SnakeGuy 的 vfx 子物体独立相位通道（子物体路径 hash + clip 名 hash + frame + 可见位 +
        // 局部变换量化 + 逐实体 seq，主机 → 全体，State 线上可丢、30 帧心跳覆盖）。既有报文一个
        // 字节都不改；旧端在 IsCompletePacket 的 default 与 IsWorldPayload 白名单两处静默丢掉 0xC4
        // （= 今天的行为）。opcode 分配：#203=0xC3、#207=0xC4、#205=0x1B、#208=0x1C、#196=0x1D；
        // 0xC5 作废、任何票不得使用。形状真源是 `EtgMultiplayerEnemyChildAnimWire`。
        // #203（加法型，不改既有报文；本批 Revision 已由 #207 一次性升到 133，本票不再升版）：
        //   MsgEnemySubParts（0xC3，主机 → 全体，floor，`8 + 30×count`，count ≤ 38）按实例级线上 id
        //   镜像 Tarnisher/vfx、Tarnisher/shadow 的路径/挂点 + clip 名 + frame + 局部变换；旧端在
        //   `IsCompletePacket` 的 `default` 与 `IsWorldPayload` 白名单两处静默丢。形状真源是
        //   `EtgMultiplayerEnemySubPartsWire`。
        // #193：DynamiteGuy vfx/spark 独立子物体相位（0xC6，主机 → 全体，floor，8 + 24×count，count ≤ 48）。
        // 加法型：既有报文一个字节都不变；旧端在 IsCompletePacket/IsWorldPayload/TransportPolicy 三处静默丢弃。
        // 本票不自升 Revision：本批 132→133 已由最先落地的 #207 一次性完成，本行保持 133。
        // #196（加法型，不改既有报文；本批 Revision 已由 #207 一次性升到 133，本票不再升版）：
        //   MsgEnemyChildAnimation（0x1D，主机 → 全体，floor，8 + 55×count，count ≤ 21）按实例级
        //   线上 id 镜像 CoalGuy/eyes 的 clip 名（ASCII ≤24 + NUL 补齐）+ frame + 可见位 + 局部
        //   position/rotation/scale + 逐实体 seq；旧端在 IsCompletePacket 的 default 与
        //   IsWorldPayload 白名单两处静默丢。形状真源是 EtgMultiplayerEnemyChildAnimationWire。
        //   计划文字写 53B 时漏算了 frame u16，实际记录 55B；详见交付说明（不改变 0x1D 分配）。
        // #205（加法型，不改既有报文；本批 Revision 已由 #207 一次性升到 133，本票不再升版）：
        //   MsgEnemyShardBurst（0x1B，主机 → 全体，floor，Event/ReliableNoNagle，8 + 24×count，
        //   count ≤ 48）按实例级线上 id 携带主机原生 SpawnShardsOnDeath 实际产生的碎片事实：
        //   clusterIndex/objectIndex + 量化触发力/位置 + 主机帧/UTC；不携带对象引用、不收/不放伤害、
        //   物理或死亡权威。客机用本端同 prefab 原生 SpawnManager.SpawnDebris + DebrisObject.Trigger 重放。
        //   形状真源是 EtgMultiplayerEnemyShardFx.cs（Wire 段 Unity-free）；旧端在 IsCompletePacket 的
        //   default、IsWorldPayload 白名单与 TransportPolicy 表三处静默丢弃（加法型的正常表现）。
        // 134（2026-10-20：#225 本批升至 134；同批 #226 后续 rebase 时升至 135）：pose weapon
        // footer 在原有 24 字节主枪块之后追加 14 字节副枪 per-sample 块（原 32..55 字节/语义/量化
        // 不变，56..69 新增；RoomFootprint Offset 56→70、pose 73→87）；weapon descriptor 由 40B
        // 扩到 58B（40..57 副枪身份块）。旧端按 pose 精确长度 / footer revision 与 descriptor
        // 长度 / revision 拒绝，不会误读。
        // 135（2026-10-21：#246 hybrid-source-clock）：0x77 头 20→24B，尾部追加 [20..23]
        // sourceMillis u32 = 发送端 Time.unscaledTime 毫秒量化（中继缓存头原样携带，重发不重打）；
        // 0x30 头 12→16B，启用 [5]=ProtocolRevision、[7] 保留 0、[12..15] sourceMillis，精确长度门
        // 在 HandleProjectileSnapshot 自防卫（不改 Mod.cs/World.cs）。旧端按各自门/revision 拒绝，
        // 不会误读。
        // 136（2026-10-21：#226 hover）：0x9E 全量表新增 **kind=4 悬浮召唤枪** 记录 —— 既有 10B 记录头/
        // 长度公式 `total=14+Σ(10+defLen)`/count≤20 与 0x9F 契约逐字不变；新 kind 的 defLen 恒为 12，
        // 载荷是"目标枪 id + 实际 spriteId + 世界姿态 + 创建点"（composers 见 `CompanionsWire`）。
        // flags bit4 `FlagHoverYFlip` 仅 kind=4 允许（kind=1..3 仍按原掩码逐字拒）；kind=1..3 的
        // 收发语义/长度门槛一律不变。旧端在 `CompanionsWire.TryReadRecord` 的 kind 白名单处拒绝整包
        // （不会误读半条），所以必须升版。形状真源 `CompanionsWire`（本段与它同步）。
        // 137（2026-10-21：#247 hybrid-player-linear）：0x77 稀疏保活/显式断代（24B 头/52B 记录/精确门形状逐字不变，仅记录 cadence 与收端续算语义；旧 136 端整包拒收；#250 后续再抬 138）。
        // 138（2026-10-21：#250 玩家弹 impact 音事件）：新增 0xC9（State/UnreliableNoDelay，12B 头/72B 记录/≤15 条）；#247 已 137，本票独立 138；旧 137 端握手/字节拒收。
        // 139（2026-10-22：#254 Goop 捕获盲区）：0x48 GoopOps 的 kind 枚举由 0..10 扩到 0..14
        // （11 AddCell / 12 RemoveCell / 13 IgniteCell / 14 ForceClearCell，44B 记录与 baseline 布局
        // 逐字不变，新 kind 恒带 eternal 哨兵）；旧 138 端在 hello 分配席位前被 MsgReject 拒绝
        // （Identity WireProtocol 门），不静默混跑。
        // 140（2026-10-25：#332/#236 公共 Boss 音乐权威）：新增 0xCF（State/UnreliableNoDelay，
        // 48B 定长，当前曲目名+起停+owner/房间，周期重发当前状态）。主机 GenericIntroDoer 选曲，
        // 客机不跑原生入场，此前没有任何通用 Boss 音乐通道；旧 139 端握手/字节拒收，不静默混跑。
        // 141（2026-10-26：#79 Bro 狂暴 VFX）：新增 0xD0 当前状态帧。
        // 142（2026-10-26：#347/#85 Bashellisk 逐节死亡）：0xB9 记录新增 Flags bit5「运行时表现」，
        // 复用 +52..+76 中普通精灵未使用的字节携带 layer/sortingLayerID/sortingOrder/ignoreTilt；
        // 旧 141 端在 Flags 掩码处拒收，故升版，不静默混跑。
        // 143（2026-10-26：#347 后续，提交 7eef03ef 升版时未留注，此处补记）：0xB9 运行时表现扩展在 +53 增加
        // Layer（0..31）字节，旧 142 端不会写/读它，故升版。
        // 144（2026-10-29：#368 通用敌人具名 VFX）：新增 0xD1（Event/ReliableNoNagle，12B 头/36B 记录/≤32 条），
        // 主机转发联网非 Boss 敌人根 AIAnimator 及其 ChildAnimator 链上的 PlayVfx/StopVfx（行为与动画帧事件）
        // 与 OnPreDeath 清空；
        // 旧 143 端握手/字节拒收，不静默混跑。
        // 145（2026-10-30：#369 通用敌人子动画器）：新增 0xD2（State/UnreliableNoDelay，8B 头/32B 记录/≤36 条），
        // 主机按预制体槽位同步联网非 Boss 敌人根以外的 tk2dSpriteAnimator（clip/帧/播放/可见/翻转/局部变换）；
        // 旧 144 端握手/字节拒收，不静默混跑。
        // 146（2026-10-30：#370 通用敌人死亡附属物）：新增 0xD3（Event/ReliableNoNagle，8B 头/24B 记录/≤48 条），
        // 主机把原生 HelmetController.OnPreDeath 与 ExplosionDebrisLauncher.Launch 真的产生的 debris 作为事实发出，
        // 客机用本端同一 prefab 重放原生 SpawnManager.SpawnDebris + DebrisObject.Trigger；
        // 旧 145 端握手/字节拒收，不静默混跑。
        // 147（2026-10-30：#371 通用敌人形态状态）：新增 0xD4（State/UnreliableNoDelay，8B 头/8B 记录/≤144 条），
        // 主机低频采样各形态控制器（Bloodbulon/T-Bulon/Shelleton/GripMaster/TransformBehavior/KeybulletFlee）
        // 的 (adapter, state, flags) 并只在变化时发送；客机只贴「隐藏/无碰撞」这两个原生动画事件本身的结果，
        // 不写控制器私有状态。旧 146 端握手/字节拒收，不静默混跑。
        // 148（2026-10-30：#318/dragun-spawnbones-debris）：0xD3 死亡附属物通道新增第三类 kind
        // （`KindSpawnBones = 2`），记录布局、长度与上限全部不变；Dragun 的骨屑由
        // `DraGunDeathController.SpawnBones` 自己投放，既不经过 HelmetController 也不经过
        // ExplosionDebrisLauncher，此前主机甩了、客机什么都没有。旧 147 端在 kind 白名单处整包拒收，
        // 不静默混跑。
        // 149（2026-10-30：#318/room-customAmbient）：0xBB 记录里 +6 这 2 个保留位中的第一个改为
        // 承载**源对象 Unity layer**（`0xFF` = 未携带，向后语义不变）。同一个集合里可能装着
        // 仅以 layer 区分的多个作者特效（`VFX_Enemy_Collection` 里 layer 0 的手部 poof 与
        // layer 22 的枪口闪光），此前客机按「集合 + override 位」必然判歧义、把整帧（含
        // KindAmbient/KindFade）一起拒掉。旧 148 端在 +6 处要求全零，所以必须升版本，不静默混跑。
        // 150: #318 新增独立 0xD5 Treadnaught 原生排气与飞舱盖/pop 事实，不改已有通道。
        // 151: #318 蛇王死亡材质描述新增幻影类型及其渐变、对比度和淡出参数。
        // 152: #639 新增独立 0xD7 玩家着火跨阈值红径向爆点事件，不改已有通道。
        // 153: #640/#647 新增独立 0xD8 玩家道具一次性 poof（翻滚起止 / 潜入与解除）。
        // 154: #642 新增独立 0xDA 可踢物 Interact 的那一声 table_flip。
        // 155: #643 新增独立 0xDB 玩家围巾（ID 436）的持续网格；旧 154 端在 IsCompletePacket/IsWorldPayload/
        //      策略表三处静默丢弃（加法型的正常表现），但它读到的是完全不同的报文形状，故随版本号走。
        // 208: #332 五个独立候选的整合点（此前各候选各自占用 201–204/207，互不兼容）：
        //   0x10 普通敌人记录 16→20B（+14 承载 bodyHeight，末 2B 保留）——#612；
        //   0xB5 EnemyExplosion kind=5 MechDeath——#609；
        //   0xF3 FuselierTraps（Event/ReliableNoNagle）——#610；
        //   0xF4 BabyDragun（Birth/Terminal：Event/ReliableNoNagle）与 0x6F MsgBabyDragunPose（Pose：State/UnreliableNoDelay）——#613/#1458；
        //   AddCell 半径分数允许原生 0（#611）。旧 151 端在 0x10 长度、kind 白名单和
        //   0xF3/0xF4 未注册处各自拒收，不静默混跑。
        // 214: #614/#615/#616/#619–#622 主机驱动 Past 场景、准星与结局（0xF5 State/UnreliableNoDelay / 0xFA Event/ReliableNoNagle，#1458）。
        // 215: #625 主机权威邪教徒决斗（0xFB Event）。
        // 216: #625 主机唯一 Punchout（0xF9 State）。
        // 210: #617 Door Lord 真门眼火与 blocker（0xF6 Event）。
        // 211: #618 Helicopter 死亡下沉/末段 VFX（0xF7 Event）。
        // 212: #616 双巫妖第二体宇宙材质（0xF8 State）。
        // 213: #623 RoarDummy 材质 alpha（复用 0xAD 末片，无新消息号）。
        //   220 是这一批七分支的统一整合点：它们原本各自占用 210–216，互不兼容；合并后旧端
        //   在 0xF5–0xFB 未注册处与 Revision 门各自拒收，不静默混跑。
        // 231: #332 合入155主线的玩家表现通道；LichCosmic由0xF8移到0xFC，避免与钻头候选重号。
        // 232: #513 默认增援红圈/appear实际相位与位置快照改用0xFD，保留玩家着火0xD7。
        // 233: #423 Vitals flags新增0x02坠落位，立方体冲撞沿现有远端目标判定。
        // 234: #456 现有0x8B状态增加0x20实际眩晕星环位，记录长度不变。
        // 235: #432 绿火独立活动位使用0x40，保留眩晕星环0x20，0x8B长度不变。
        // 236: #434 新增0xDE冻结/奶酪晶体实例与脱落生命周期，保留既有状态位和通道。
        // 237: #425 0x30记录48→52B，停止拖尾lifeTime/emit，每包最多22条，出生组同形状。
        // 238: #430 0xDD普通锻造锤六态/表现与impact逐弹身份，保留0x30的52B记录。
        // 239: #452 0xE0抓手掌命中/owner确认/原生遣返事务，保留既有状态通道。
        // 240: #465 既有0x7D环境包kind13承载诅咒罐共享占用，报告账本独立。
        // 241: #448 既有0x9E同伴记录flag32仅用于普通actor的实际鲁特增益标。
        // 242: #442 新增0xDF普通Bello开枪事实/警告/商店反应，保已有通道。
        // 243: #450 既有40B/0x7D的major请求携带原生伤害方向与enemy/explosion/force标志。
        // 244: #436 0x54结算表头76→84，携带主机冻结的64位首领身体计数。
        // 245: #560 既有40B/0x7D的kind14承载普通弹Torch命中与熄灭/重燃状态。
        // 246: #565 新增0xDC/48B原玩家扬尘、翻滚与落地结果事件。
        // 247: #440 0x54结算表头84→88，追加主机首次冻结的本局用时。
        // 248: #548 0x60记录+51由保留零改为满血复活类型0/1。
        // 249: #474 0x9B记录19B源身份、0x9D记录18B实际放置楼层；
        //      0x7D宝箱kind5/status7退休结果携owner/token，保留既有通道。
        // 250: #745 0x5D确认kind3表示普通拒绝，0x5E[26]回带拒绝请求flags。
        // 251: #579 Vitals flags增加8/16，
        //   0x60记录+51增加原生英雄豁免类型2；保留坠落位与友情饼类型1。
        // 252: #588 0x60记录+51增加宝箱复活类型3/4，header5携箱模式、header12携楼层；
        //   0x7D[27] bit0/bit1分别携实际coop箱外形与原复活分支，保留249–251语义。
        // 253: #604 0x60记录+51增加Boss首台落地/Forge原点同房复活类型5，保留249–252语义。
        // 254: #521 Vitals flags增加Clone等待位4，floor[5]/checkpoint控制header[72]携选中席位+1；保留249–253语义。
        // 255: #418 新增0xFE移动/有效手表上报及0xD9全楼层共享合成项，保留254及既有时间源。
        // #564: admission compatibility 257 adds GunSoul F0/F1/F2 and Vitals wait bit32;
        // gameplay headers retain the byte layout introduced through revision255.
        // #529: compatibility 258 adds run-scoped Spice state 0xEB and generation key P:Spice.
        // #572: compatibility 259 adds 0x1E/14B selected consumable pickup VFX events;
        // Superhot state retains 0xD9 and gameplay headers retain wire byte255.
        // #628: compatibility 260 adds floor-scoped Marine armor-drop events 0xE1/32B;
        // gameplay headers retain wire byte255 and existing channels keep their contracts.
        // #608: compatibility 261 adds Fusing bit4 to the existing Kickable flags;
        // host captures actual timerVFX activity; gameplay headers retain wire byte255.
        // #555: compatibility 262 adds DemonFace water reward transactions as Environment kind15;
        // CursePot13, Torch14 and gameplay wire byte255 retain their existing contracts.
        // #473: compatibility 263 appends the owner's downed HitBox anchor to 0x34 reports
        // and adds the floor's living exploration union as 0x74 bit16; wire byte255 stays unchanged.
        // #481: compatibility 264 appends frozen ghost speed to 0x34 and 0x60 life records;
        // core56, VitalsRecord104 and gameplay wire byte255 retain their existing contracts.
        // #487: compatibility 265 adds ghost-shot intent/state/end as 0xE2/0xE3/0xE4;
        // existing packet layouts, frozen ghost speed and gameplay wire byte255 stay unchanged.
        // #464: compatibility 266 extends existing Shrine state 0x97 from 22 to 31 bytes
        // with shared recipe and completion revisions; S4/S5 and gameplay wire byte255 stay unchanged.
        // #887: compatibility 267 appends the original transaction to 0x98 single-slot state (14→18B);
        // full20 and gameplay wire byte255 retain their existing contracts.
        // #492: compatibility 268 adds run-scoped hunt qualification and ACK as 0xE5/0xE6;
        // gameplay headers retain wire byte255 and existing channels keep their contracts.
        // #583: compatibility 269 adds current-floor map knowledge as 0x74 bit32;
        // living exploration bit16 and gameplay wire byte255 stay unchanged.
        // #512: compatibility 270 adds statue-group qualification as 0xE5[6] kind1/16B;
        // ordinary kind0/48B, ACK 0xE6 kind0/12B and gameplay wire byte255 stay unchanged.
        // #506: compatibility 271 adds run-scoped native kill increments and ACK as 0xE7/0xE8;
        // existing hunt/map/audio contracts and gameplay wire byte255 stay unchanged.
        // #504: compatibility 272 adds run-scoped native boss flags and ACK as 0xE9/0xEA;
        // existing hunt/kill/map/audio contracts and gameplay wire byte255 stay unchanged.
        // #1459: additive floor-scoped enemy transmogrify event 0x1F (Event/ReliableNoNagle,
        // 25+guidLen+vfxLen exact length; gameplay wire byte 255 unchanged).
        public const byte Revision = 255;
        // #505: compatibility 273 adds own-character flags to qualified Dragun E9 consumption.
        // #508/#515/#543/#547: compatibility 274 extends E7 to 20B with finite stats and own Master run.
        // 275: 八项原终点/本人模式与平台成就内容融合，wire byte255不变。
        // #457/#458/#488/#493: compatibility 277 adds room/adrenaline/circle/friendly-fire as EC/ED/EE/EF;
        // Marine E1, Ghost E2/E3/E4 and gameplay wire byte255 retain their existing contracts.
        // #480: compatibility 279 adds each participant's native save slot to recovery payloads;
        // current channels and gameplay wire byte255 stay unchanged.
        // 八项原终点/本人模式与平台成就内容融合，wire byte255不变。
        // #476: compatibility 280 adds DrillRoomWire 0xF8/80B for shared runtime rooms,
        // participants and current-state recovery; Drill profile13 leaves Revive profile12 intact,
        // and gameplay wire byte255 stays unchanged.
        // #921/#923: compatibility 276 preserves coin terminal state and separates intro dummy/shadow flags.
        // 十一Past/Super进度kind2..10；Day仍kind1，消息号不变。
        // #940: compatibility 281 carries actual Trigger forceZ, height and signed launcher boost;
        // shard records 24→28B and death-drop records 28→32B; gameplay wire byte255 stays unchanged.
        // #1153: compatibility 314 adds the narrow 0x23 radial-slow event used by
        // InstantlyDamageAllProjectile (618 and the same native component elsewhere).
        // #1258: compatibility 322 appends the host's six resourceful-rat directions to the
        // floor descriptor for ss_resourcefulrat; every other destination keeps 28+scene bytes,
        // and gameplay wire byte255 stays unchanged.
        // #1472: compatibility 347 adds the native Blue Guon orbital hit flag; wire255 remains unchanged.
        // #1503: compatibility 348 repurposes 0xC6 record @22..23 from reserved 0 to quantized clipFps; wire255 remains unchanged.
        // #1517: compatibility 349 adds 0x7D kind=21 for Resourceful Rat boss room transitions and camera/trap sync; wire255 remains unchanged.
        // Parallel Punch-Out: compatibility 350 adds 0xF9 parallel frames 4..7 (start/report/status/terminal) for local zero-latency co-op Punch-Out; wire255 remains unchanged.
        // #1531: compatibility 351 adds MsgBossState (0x70) header flags LockToRoom (bit1) and PitTilesBlocked (bit2) with client combat zoom/lock lease; wire255 and BossRecordSize remain unchanged.
        // #1535: compatibility 352 adds MsgBossState (0x70) header flag HostSpotlight (bit3) carrying DraGun SpotlightPos/SpotlightShrink in idle introPosition; wire255 and BossRecordSize remain unchanged.
        // #1537: compatibility 353 adds MimicBeamWire.Damaging (bit4) + BossFinalRobot 360-beam capture and client beam damage tick for Beholster/Mimic/Rat/RobotPast; wire255 unchanged.
        // #1541: compatibility 354 adds MsgBossState (0x70) header flag HostBlankLimited (bit4) plus client Marine fog particles, DraGun/Agunim/HighPriest bounds and Agunim torches/focus; wire255 unchanged.
        // #1545: compatibility 355 adds MsgMovingHazard (0x7F) room-scoped phase sync for PathingTrapController, MovingPlatform and SpinningTrapController; wire255 unchanged.
        // #1547: compatibility 356 adds regular BasicTrapController TriggerTrap/timer authority, Chest fuse/ExplodeInSadness sync (0x7D status 9..11) and MineCartSwitch track toggle sync; wire255 unchanged.
        // #1550: compatibility 357 adds ForgeFlamePipeController & BrazierController sync plus WarpWingPortalController & BossFinalMarineLavaController ghost/null guards; wire255 unchanged.
        // #1556: compatibility 358 adds AlarmMushroom, BabyDragunJailController, SimpleSecretRoomTrigger sync plus WarpPointHandler/PortalGun/SlideSurface guards; wire255 unchanged.
        // #1564: compatibility 359 adds deterministic InvisibleBridgeMaker seeding/regen sync, TrapEnemyConfigurator remote-room authority and GungeonEggItem sync; wire255 unchanged.
        // #1570: compatibility 360 converts dropped meta currency (Hegemony Credits) to per-player personal pickups without global removal and blocks ghost/remote-attract interference; wire255 unchanged.
        // #2166: compatibility 390 adds MsgFoyerShortcutSync (0xC5) bidirectional foyer shortcut/Boss Rush elevator state sync; wire byte 255 unchanged.
        // Cultist Past FFA: compatibility 391 upgrades CoopPastDuelWire (0xFB) to 2-4 player FFA aliveMask + dialogue/attack uplinks and adds MsgBossFlagProgress (0xE9) kind 12 directed Cultist past reward + Save ACK; wire byte 255 unchanged.
        // Inter-Past transition & custom victory settlement: compatibility 392 adds PastSceneWire.SequentialTransition (20) synchronized custom transition between queued Pasts; wire byte 255 unchanged.
        // RecoveryInventory CRS1 tail: compatibility 393 appends optional ratKeys & spiceCount tail (0x31535243) to RecoveryInventory for full reconnect/continuation parity; wire byte 255 unchanged.
        // v0.396.0: #20261210 Batch 1-3 backwards-compatible extensions (PastSceneWire Kind=20 SortingLayer/SortingOrder, 0x7D Req[6]/Ack[20..24], ActiveProfileCheeseWheel=14, 0x8D[26..31], 0x4B[34..35]); wire byte 255 unchanged.
        // v0.398.0: #20261211-3 Batch 4 separates Gun Muncher per-player rewards and switches Cultist Past duel hits to victim-authoritative reporting; wire byte 255 unchanged.
        // v0.399.0: #377 Wave 3 protocol upgrades: MsgPlayerPoseBatch (0x0A), MsgEnemyHitBatch (0x39) + MsgEnemyHitBatchAck (0x3A), 0xC8 Downwell same-source batching, and 0x79 StraightBeamKind=4; wire byte 255 unchanged.
        // v0.400.0: #2311 #23 0x30 [7] bit 0 marks birth members; wire byte 255 unchanged.
        // v0.403.0: 40-round full-mod audit & hardening (R1-R40) + 20261214-1 live fixes (#2386-#2389); wire byte 255 unchanged.
        // v0.404.0: #2367 lobby difficulty snapshot and revision-bound ready requests.
        // v0.405.0: A0/A1 also carry 104-byte 'K' frames; FF is a floor-scoped host BBC1 snapshot.
        // v0.406.0: #2400 PlayerMesh flags bit 0x10 marks primary beam mesh; #2401 0xB9 bleed request carries exact amount & source gun id.
        // v0.407.0: #820 companion kind 5 (Shadow Clone); wire byte remains 255.
        // v0.408.0: #820 flags bit 0x40 in 0x77 identifies derived clone projectiles, not gun discharge.
        // Compatibility 409: Iron Key (pickup 147) now settles through the team key ledger.
        // v0.410.0: M6 client goop intents; reject 409 in Hello and SlotAssign before entry.
        // v0.411.0: generic enemy impact 0x3C appends the actual gun projectile selector.
        // 416: Decoy cast flags at +32 and authoritative spawn/break actions with metadata at +36.
        // 417: the host replies to personal chest preview requests via environment kind 26.
        // 420: Rat boss room state adds FlagPhaseTwoEntered (16) to gate client pitfall and pull-down into Phase 2.
        // 421: EnemyStatusWire adds FearVfxFlag (0x80) to EliteKind byte for JK-47 fear VFX sync.
        // 422: generation snapshots require P:Mastery, and host continuations carry the saved floor's mastery input.
        public const int CompatibilityRevision = 422;
        internal const int MaxPeers = 3;
        internal const int BasePacketSize = 24;
        public const int EnvelopeSize = 36;
        public const int DatagramBudget = 1200;
        public const int MaxInnerPayload = DatagramBudget - EnvelopeSize;
        public const uint Magic = 0x4D475445; // "ETGM" LE
        public const ushort ReservedMustBeZero = 0;
        public const byte MsgPlayerPoseBatch = 0x0A;
        public const byte MsgWorldEnvelope = 0x0F;
        public const byte MsgEnemyTransmogrify = 0x1F;
        public const byte MsgEnemyHitBatch = 0x39;
        public const byte MsgEnemyHitBatchAck = 0x3A;
        public const byte MsgBlankBossCap = 0xFF;
        public const int BlankBossCapPacketSize = 8 + 52; // ETGM header + BBC1
        public const int OffsetMagic = 0;
        public const int OffsetEnvelopeType = 4;
        public const int OffsetScope = 5;
        public const int OffsetFloor = 6;
        public const int OffsetSessionEpoch = 8;
        public const int OffsetWireSessionId = 12;
        public const int OffsetOriginBinding = 28;
        public const int OffsetInnerLength = 32;
        public const int OffsetReserved = 34;
        public const byte ScopeControl = 0;
        public const byte ScopeRun = 1;
        public const byte ScopeFloor = 2;
        public const byte ScopeUnknown = 255;
        // ---------------------------------------------------------------
        // Message scope registry (plan 3.4): the single table that decides
        // channel legality.  Values repeat the message ids the plugin encodes;
        // a drift between this table and the plugin's dispatch is caught by the
        // offline contract suite rather than by convention.
        // ---------------------------------------------------------------
        private static readonly byte[] RunScopedTypes = new byte[]
        {
            0x6C,
            0x5C,
            // #614/#615/#616/#619-#622: the Gunon Past scene is a different floor from the one the
            // host is standing on, so both PastScene types are run scoped like 0xCF (boss music).
            0xF5, // PastSceneWire.Message: Past scene state fragments
            0xFA, // PastSceneWire.MsgPastSceneControl: Past scene control frames
            0xEB, // MsgSpiceState: consumed Spice contributes throughout the run
            0x42, // MsgCoinGrant
            0x44, // MsgCoinGrantAck
            0x45, // MsgCoinLedger
            0x4B, // MsgCoinBaseline (R3: income + live-coin install)
            0x1C, // MsgCoinPersonalCredit (owner-only spilled coin return + ACK)
            0x50, // MsgPickupDrop
            0x53, // MsgPickupRemove
            0x54, // MsgSettlement
            0x55, // MsgPickupAck
            0xB3, // NPC durable requests, including cross-floor ACK / unknown-result queries
            0xB4, // NPC immutable authority replies; debit/claim still validate their source floor
            // #332: boss music outlives a floor. The host picks the track during the intro on floor N
            // while a client may still be arriving, and the Gunon Past scene is another floor entirely;
            // a floor envelope silently dropped the start frame (R38: client got only the stop).
            0xCF, // MsgBossMusic: current run-wide music state, re-published until it changes
            0x56, // MsgPickupDropAck
            0x5A, // MsgPickupRetract (protocol 28: the dropping client withdraws its shared drop)
            0x60, // MsgCoopLife
            0x62, // MsgSettlementAck
            0x63, // MsgFinalStatsReady
            // Player shots (0x77/0x78) are transient floor state, not run-scoped.
            // 统计表的**记录集合**与它的确认、命中的落地确认。这三个一直是"这一局里的账"，
            // 但从未列进 run 表，于是按默认归了 floor、被会话闸门 `!runPayload && !sessionStarted`
            // 挡在门外：主机每拍的记录都发出去了（`st=bc21:sent32`），客户端一条都没落地
            // （实测 `20260918-141816-582`：客户端 `app=try0:stale0:ok0`，
            // `authoritative damage by B` 四端同红）。归 run 才是它们本来的作用域。
            // 注意 `MsgEnemyHit`（上行请求）同样归 run，见下。
            0x22, // MsgRunStats
            0x21, // MsgEnemyHitAck
            0x20, // MsgEnemyHit
            // P5-12/P5-13：同伴与 Guon 环绕体是"这一局里的东西"（与 0x77/0x78 同判据），
            // 而且地板作用域的包在 `sessionStarted` 之前会被会话闸门整包丢掉。
            0x9E, // MsgCompanionState（持有端 → 主机 → 全体）
            0x9F, // MsgCompanionEnds（持有端 → 主机 → 全体）
            0xE5,
            0xE6,
            0xE7,
            0xE8,
            0xE9,
            0xEA,
        };
        // Control messages are the ones a peer may send before the session is
        // Ready: hello/version, slot assignment, roster, rejection, recovery.
        // They are legal only OUTSIDE the gameplay envelope.
        private static readonly byte[] ControlScopedTypes = new byte[]
        {
            0x02, // MsgHeartbeat
            0x03, // MsgSlotAssign
            0x06, // MsgIdentity
            0x07, // MsgRoster
            0x08, // MsgReject
            0x09, // MsgHello
            0x0B, // MsgFloorDescriptor
            0x0C, // MsgFloorReady
            0x0D, // MsgRecoveryHandshake
            0x0E, // MsgCheckpoint
            0x7E, // MsgLeaveSession
            0x83, // MsgRestartFoyer
            0xA5, // MsgLobbyReady
            0xA6, // MsgLobbyState
            0xA7, // MsgLobbyAck
            0xA8, // MsgLobbyName
            0xA9, // MsgLobbyFoyerReady
            0xAA, // MsgLobbyGameplayBegin
            0xAB, // MsgLobbyKick
            0xC5, // MsgFoyerShortcutSync
        };
        public static byte ScopeOf(byte innerType)
        {
            // A nested envelope is never a legal inner payload.
            if (innerType == MsgWorldEnvelope) return ScopeUnknown;
            for (int i = 0; i < RunScopedTypes.Length; i++)
                if (RunScopedTypes[i] == innerType) return ScopeRun;
            for (int i = 0; i < ControlScopedTypes.Length; i++)
                if (ControlScopedTypes[i] == innerType) return ScopeControl;
            return ScopeFloor;
        }
        internal static byte WorldEnvelopeScope(byte[] inner)
        {
            return inner.Length > 4 && IsRunScopedType(inner[4]) ? ScopeRun : ScopeFloor;
        }
        public static bool IsKnownScope(byte scope)
        {
            return scope == ScopeControl || scope == ScopeRun || scope == ScopeFloor;
        }
        // A Run-scoped message must not ride a floor envelope and vice versa:
        // the floor field is part of the addressing, not a hint.
        public static bool IsPayloadLegalInScope(byte innerType, byte scope)
        {
            if (!IsKnownScope(scope)) return false;
            byte declared = ScopeOf(innerType);
            if (declared == ScopeUnknown) return false;
            if (declared == ScopeControl) return scope == ScopeControl;
            if (declared == ScopeRun) return scope == ScopeRun;
            return scope == ScopeFloor;
        }
        public static bool IsRunScopedType(byte innerType) { return ScopeOf(innerType) == ScopeRun; }
        // The host hands out a fresh OriginBindingId per accepted connection, so
        // the binding is also the incarnation anchor: no separate 16-byte
        // incarnation needs to ride the wire.  This maps it into the watermark's
        // Guid namespace with a tag so a binding key can never be mistaken for a
        // participant id.
        public static Guid OriginKey(uint binding)
        {
            return new Guid(unchecked((int)binding), 0x524F, 0x4749, 0, 0, 0, 0, 0, 0, 0, 0);
        }
        // ---------------------------------------------------------------
        // Schema fingerprint: the exact set of envelope fields this revision
        // decodes.  Two builds that both claim revision 18 must produce the
        // same fingerprint; the handshake refuses a peer whose fingerprint
        // differs, so an incompatible "18" cannot interop silently.
        // ---------------------------------------------------------------
        private static readonly string[] SchemaFields = new string[]
        {
            "magic:u32", "envelopeType:u8", "scope:u8", "floor:u16", "sessionEpoch:u32",
            "wireSessionId:16B", "originBindingId:u32", "innerPayloadLength:u16", "reserved:u16=0"
        };
        private static readonly string fingerprint;
        private static readonly byte[] fingerprintBytes;
        static WireProtocol()
        {
            StringBuilder text = new StringBuilder();
            text.Append("etgm-wire-v").Append(Revision).Append('|');
            for (int i = 0; i < SchemaFields.Length; i++)
            {
                if (i > 0) text.Append(',');
                text.Append(SchemaFields[i]);
            }
            fingerprint = text.ToString();
            // FNV-1a 64 over the field list: short, stable, and independent of
            // any platform hash implementation.
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < fingerprint.Length; i++)
            {
                hash ^= fingerprint[i];
                hash *= 1099511628211UL;
            }
            fingerprintBytes = BitConverter.GetBytes(hash);
        }
        public static string SchemaFingerprint { get { return fingerprint; } }
        public static byte[] SchemaFingerprintBytes()
        {
            byte[] copy = new byte[fingerprintBytes.Length];
            Array.Copy(fingerprintBytes, copy, copy.Length);
            return copy;
        }
        public static ulong SchemaFingerprintHash
        {
            get { return BitConverter.ToUInt64(fingerprintBytes, 0); }
        }
    }
    // Immutable identity of one host process session.  A client that reconnects
    // into the same host process keeps the same WireSessionId; a new host
    // process (resume, coordinated restart) produces a different one.
    public struct WireSessionKey : IEquatable<WireSessionKey>
    {
        public Guid WireSessionId;
        public uint SessionEpoch;
        public WireSessionKey(Guid wireSessionId, uint sessionEpoch)
        {
            WireSessionId = wireSessionId;
            SessionEpoch = sessionEpoch;
        }
        public bool IsValid
        {
            get { return WireSessionId != Guid.Empty && SessionEpoch != 0u; }
        }
        public bool Equals(WireSessionKey other)
        {
            return WireSessionId.Equals(other.WireSessionId) && SessionEpoch == other.SessionEpoch;
        }
        public override bool Equals(object obj)
        {
            return obj is WireSessionKey && Equals((WireSessionKey)obj);
        }
        public override int GetHashCode()
        {
            return WireSessionId.GetHashCode() ^ (int)SessionEpoch;
        }
        public override string ToString()
        {
            return ShortId(WireSessionId) + "/" + SessionEpoch.ToString();
        }
        public static string ShortId(Guid value)
        {
            string text = value.ToString("N");
            return text.Length >= 8 ? text.Substring(0, 8) : text;
        }
    }
    // Host-assigned short origin map (plan 3.2): OriginBindingId binds
    // Participant + Incarnation inside one WireSession.  Ids are never reused
    // inside a session; running out is an explicit rebuild, not a wraparound.
    public sealed class OriginBindingTable
    {
        private struct Entry
        {
            public Guid Participant;
            public Guid Incarnation;
            public uint Binding;
        }
        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<uint, Entry> byBinding = new Dictionary<uint, Entry>();
        private uint nextBinding = 1;
        private long exhausted;
        public int Count { get { return entries.Count; } }
        public uint NextBinding { get { return nextBinding; } }
        public long ExhaustedCount { get { return exhausted; } }
        public bool IsExhausted { get { return nextBinding == 0; } }
        // Returns 0 when the id space is exhausted; the caller must rebuild the
        // session instead of wrapping around.
        public uint Bind(Guid participant, Guid incarnation)
        {
            if (participant == Guid.Empty || incarnation == Guid.Empty) return 0;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Participant == participant && entries[i].Incarnation == incarnation)
                    return entries[i].Binding;
            if (nextBinding == 0) { exhausted++; return 0; }
            Entry entry = new Entry();
            entry.Participant = participant;
            entry.Incarnation = incarnation;
            entry.Binding = nextBinding;
            entries.Add(entry);
            byBinding[entry.Binding] = entry;
            // Incrementing past 0xFFFFFFFF yields 0, which is the explicit
            // "space exhausted" terminator: ids are never reused.
            nextBinding++;
            return entry.Binding;
        }
        public bool TryResolve(uint binding, out Guid participant, out Guid incarnation)
        {
            participant = Guid.Empty;
            incarnation = Guid.Empty;
            Entry entry;
            if (binding == 0 || !byBinding.TryGetValue(binding, out entry)) return false;
            participant = entry.Participant;
            incarnation = entry.Incarnation;
            return true;
        }
        public uint BindingOf(Guid participant, Guid incarnation)
        {
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Participant == participant && entries[i].Incarnation == incarnation)
                    return entries[i].Binding;
            return 0;
        }
        // Released with the connection that owned it: a late datagram carrying
        // this binding can no longer be resolved and is refused.
        public bool Release(uint binding)
        {
            if (binding == 0u || !byBinding.ContainsKey(binding)) return false;
            byBinding.Remove(binding);
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Binding == binding) { entries.RemoveAt(i); break; }
            return true;
        }
        public void Clear()
        {
            entries.Clear();
            byBinding.Clear();
            nextBinding = 1;
        }
    }
    // Source time (plan 3.2 / P2-09): a monotonic millisecond tick owned by the
    // sender.  The receiver keeps an unwrap state so a 32-bit wrap cannot look
    // like a trip back in time, and the render clock advances by the *source*
    // delta instead of the local arrival frame.
    public struct SourceTickCodec
    {
        public const uint MaxPlausibleGapMs = 60000u; // one minute without a sample is a stall, not a delta
        // Wrap-safe ordering inside one unwrapped half-space.
        public static bool IsNewer(uint candidate, uint reference)
        {
            unchecked { return candidate != reference && (int)(candidate - reference) > 0; }
        }
        public static uint ForwardDistance(uint newer, uint older)
        {
            unchecked { return newer - older; }
        }
        // Unwrapped monotonic milliseconds for one sender.  Returns the
        // previous value (so the caller can detect "no progress") when the tick
        // is not newer.
        public static bool Advance(ref ulong unwrappedMs, ref bool hasUnwrapped, uint tick)
        {
            if (!hasUnwrapped)
            {
                unwrappedMs = tick;
                hasUnwrapped = true;
                return true;
            }
            uint previous = (uint)(unwrappedMs & 0xFFFFFFFFu);
            if (!IsNewer(tick, previous)) return false;
            unwrappedMs += ForwardDistance(tick, previous);
            return true;
        }
    }
    // One decoded v18 envelope.
    public struct WireEnvelope
    {
        public byte EnvelopeType;
        public byte Scope;
        public ushort Floor;
        public uint SessionEpoch;
        public Guid WireSessionId;
        public uint OriginBindingId;
        public int InnerOffset;
        public int InnerLength;
    }
    // Packet-local short records are recognized only inside a valid world envelope. Raw/bare
    // payloads, the zero-count birth seal, different opcodes and the original shape gates stay raw.
    internal static class ShotRecordLayout
    {
        private const int Inner = WireProtocol.EnvelopeSize;
        internal const byte BirthMemberPacket = 0x01;

        // A sample time can be zero, a group key cannot.
        private static bool ValidProjectileHeader(byte[] packet, int offset, int count)
        {
            if (packet[offset + 4] != 0x30 || packet[offset + 5] != WireProtocol.Revision) return false;
            byte flags = packet[offset + 7];
            if (count != 0)
                return flags == 0 || (flags == BirthMemberPacket && BitConverter.ToUInt32(packet, offset + 12) != 0);
            uint total = BitConverter.ToUInt32(packet, offset + 8);
            return flags == 0 && total >= 1 && total <= 512 && BitConverter.ToUInt32(packet, offset + 12) != 0;
        }

        // Raw or already expanded. Packed counts are legal only via IsCompleteAt in a world envelope.
        internal static bool IsCompleteProjectileAt(byte[] packet, int offset, int length)
        {
            if (packet == null || length < 16 || offset < 0 || offset > packet.Length - length
                || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic) return false;
            int count = packet[offset + 6];
            return count <= 22 && length == 16 + count * 52 && ValidProjectileHeader(packet, offset, count);
        }

        internal static bool IsPacked(byte[] packet, byte type)
        {
            return IsPackedAt(packet, Inner, packet.Length - Inner, type);
        }

        internal static bool IsPackedAt(byte[] packet, int offset, int length, byte type)
        {
            return (type == 0x30 || type == 0x77) && length > 6 && (packet[offset + 6] & 0x80) != 0;
        }

        // Validate on the existing datagram-completeness gate before peer decoded statistics.
        internal static bool IsComplete(byte[] packet, byte type)
        {
            return IsCompleteAt(packet, Inner, packet.Length - Inner, type);
        }

        internal static bool IsCompleteAt(byte[] packet, int offset, int length, byte type)
        {
            bool player = type == 0x77;
            int head = player ? 24 : 16;
            int maskAt = head + 52;
            if (length < maskAt + 2 || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic) return false;
            int count = packet[offset + 6] & 0x7f;
            if (count < 2 || count > (player ? 20 : 22)) return false;
            if (player)
            {
                if (packet[offset + 5] > 3 || packet[offset + 7] != WireProtocol.Revision
                    || BitConverter.ToUInt32(packet, offset + 8) == 0 || BitConverter.ToInt32(packet, offset + 12) < 0
                    || BitConverter.ToUInt32(packet, offset + 16) == 0) return false;
            }
            else if ((packet[offset + 6] & 0x80) == 0 || !ValidProjectileHeader(packet, offset, count)) return false;
            int mask = BitConverter.ToUInt16(packet, offset + maskAt), stride = 0;
            if (mask >= 0x1fff) return false; // reserved bits, or larger than raw
            for (; mask != 0; mask &= mask - 1) stride += 4;
            return length == maskAt + 2 + (count - 1) * stride;
        }

        // Called after the completeness gate; the stride is exact by construction there.
        internal static int ExpandedLength(byte[] packet, byte type)
        {
            return ExpandedLengthAt(packet, Inner, type);
        }

        internal static int ExpandedLengthAt(byte[] packet, int offset, byte type)
        {
            int head = type == 0x77 ? 24 : 16;
            int count = packet[offset + 6] & 0x7f;
            return head + count * 52;
        }

        internal static byte[] Expand(byte[] packet, byte type)
        {
            byte[] full = new byte[ExpandedLength(packet, type)];
            ExpandInto(packet, type, full);
            return full;
        }

        internal static void ExpandInto(byte[] packet, byte type, byte[] full)
        {
            ExpandIntoAt(packet, Inner, packet.Length - Inner, type, full);
        }

        internal static void ExpandIntoAt(byte[] packet, int offset, int length, byte type, byte[] full)
        {
            int head = type == 0x77 ? 24 : 16, count = packet[offset + 6] & 0x7f;
            int prefix = head + 52;
            int stride = (length - prefix - 2) / (count - 1);
            Buffer.BlockCopy(packet, offset, full, 0, prefix);
            full[6] = (byte)count;
            int mask = BitConverter.ToUInt16(packet, offset + prefix);
            int source = offset + prefix + 2;
            // Reconstruct each run from the absolute first row or this row's packed fields.
            for (int column = 0; column < 13; )
            {
                int start = column++;
                bool varying = (mask & (1 << start)) != 0;
                while (column < 13 && ((mask & (1 << column)) != 0) == varying) column++;
                int bytes = (column - start) * 4;
                for (int row = 0; row < count - 1; row++)
                    Buffer.BlockCopy(packet, varying ? source + row * stride : offset + head + start * 4,
                        full, prefix + row * 52 + start * 4, bytes);
                if (varying) source += bytes;
            }
        }
    }

    public static class EnvelopeCodec
    {        // Layout is validated strictly: a v17 datagram (12-byte header) must be
        // rejected outright instead of being half-decoded under the new
        // offsets.  The caller reports the reason so a mixed build is visible.
        public static bool TryRead(byte[] data, int length, out WireEnvelope envelope, out string error)
        {
            return TryRead(data, 0, length, out envelope, out error);
        }

        public static bool TryRead(byte[] data, int offset, int length, out WireEnvelope envelope, out string error)
        {
            envelope = new WireEnvelope();
            error = "";
            if (data == null) { error = "null-datagram"; return false; }
            if (length < WireProtocol.EnvelopeSize + 5) { error = "short-datagram"; return false; }
            if (length > WireProtocol.DatagramBudget) { error = "oversize-datagram"; return false; }
            if (offset < 0 || offset > data.Length - length) { error = "datagram-range"; return false; }
            if (BitConverter.ToUInt32(data, offset + WireProtocol.OffsetMagic) != WireProtocol.Magic)
            {
                error = "bad-magic";
                return false;
            }
            if (data[offset + WireProtocol.OffsetEnvelopeType] != WireProtocol.MsgWorldEnvelope)
            {
                error = "not-envelope";
                return false;
            }
            byte scope = data[offset + WireProtocol.OffsetScope];
            if (!WireProtocol.IsKnownScope(scope)) { error = "unknown-scope"; return false; }
            if (BitConverter.ToUInt16(data, offset + WireProtocol.OffsetReserved) != WireProtocol.ReservedMustBeZero)
            {
                error = "reserved-nonzero";
                return false;
            }
            int innerLength = BitConverter.ToUInt16(data, offset + WireProtocol.OffsetInnerLength);
            if (innerLength != length - WireProtocol.EnvelopeSize)
            {
                error = "inner-length-mismatch";
                return false;
            }
            int innerOffset = offset + WireProtocol.EnvelopeSize;
            byte innerType = data[innerOffset + 4];
            if (!WireProtocol.IsPayloadLegalInScope(innerType, scope))
            {
                error = "scope-mismatch";
                return false;
            }
            ushort floor = BitConverter.ToUInt16(data, offset + WireProtocol.OffsetFloor);
            envelope.EnvelopeType = data[offset + WireProtocol.OffsetEnvelopeType];
            envelope.Scope = scope;
            envelope.Floor = floor;
            envelope.SessionEpoch = BitConverter.ToUInt32(data, offset + WireProtocol.OffsetSessionEpoch);
            envelope.WireSessionId = ReadGuid(data, offset + WireProtocol.OffsetWireSessionId);
            envelope.OriginBindingId = BitConverter.ToUInt32(data, offset + WireProtocol.OffsetOriginBinding);
            envelope.InnerOffset = innerOffset;
            envelope.InnerLength = innerLength;
            return true;
        }
        public static Guid ReadGuid(byte[] data, int offset)
        {
            return new Guid(BitConverter.ToInt32(data, offset),
                BitConverter.ToInt16(data, offset + 4), BitConverter.ToInt16(data, offset + 6),
                data[offset + 8], data[offset + 9], data[offset + 10], data[offset + 11],
                data[offset + 12], data[offset + 13], data[offset + 14], data[offset + 15]);
        }
        [ThreadStatic] private static Guid cachedWireSessionId;
        [ThreadStatic] private static byte[] wireSessionIdBytes;
        [ThreadStatic] private static byte[][] sendBuffers;

        internal static byte[] RentForSend(byte[] inner, byte scope, ushort floor, uint sessionEpoch,
            Guid wireSessionId, uint originBindingId)
        {
            return RentForSend(inner, inner.Length, scope, floor, sessionEpoch, wireSessionId, originBindingId);
        }

        internal static byte[] RentForSend(byte[] inner, int innerLength, byte scope, ushort floor, uint sessionEpoch,
            Guid wireSessionId, uint originBindingId)
        {
            if (innerLength > WireProtocol.MaxInnerPayload)
                throw new ArgumentException("inner payload exceeds the v18 datagram budget", "inner");
            if (sendBuffers == null) sendBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];
            byte[] packet = sendBuffers[innerLength];
            sendBuffers[innerLength] = null;
            if (packet == null) packet = new byte[WireProtocol.EnvelopeSize + innerLength];
            WriteInto(packet, inner, scope, floor, sessionEpoch, wireSessionId, originBindingId, innerLength);
            return packet;
        }

        internal static void ReturnAfterSend(byte[] packet)
        {
            sendBuffers[packet.Length - WireProtocol.EnvelopeSize] = packet;
        }
        public static byte[] Write(byte[] inner, byte scope, ushort floor, uint sessionEpoch,
            Guid wireSessionId, uint originBindingId)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            if (inner.Length > WireProtocol.MaxInnerPayload)
                throw new ArgumentException("inner payload exceeds the v18 datagram budget", "inner");
            if (!WireProtocol.IsKnownScope(scope))
                throw new ArgumentException("unknown envelope scope", "scope");
            byte[] packet = new byte[WireProtocol.EnvelopeSize + inner.Length];
            WriteInto(packet, inner, scope, floor, sessionEpoch, wireSessionId, originBindingId);
            return packet;
        }

        // Caller owns the exact-size destination for the whole write and subsequent sends.
        internal static void WriteInto(byte[] packet, byte[] inner, byte scope, ushort floor,
            uint sessionEpoch, Guid wireSessionId, uint originBindingId, int innerLength = -1)
        {
            if (innerLength < 0) innerLength = inner.Length;
            packet[WireProtocol.OffsetMagic] = (byte)(WireProtocol.Magic & 0xFF);
            packet[WireProtocol.OffsetMagic + 1] = (byte)((WireProtocol.Magic >> 8) & 0xFF);
            packet[WireProtocol.OffsetMagic + 2] = (byte)((WireProtocol.Magic >> 16) & 0xFF);
            packet[WireProtocol.OffsetMagic + 3] = (byte)(WireProtocol.Magic >> 24);
            packet[WireProtocol.OffsetEnvelopeType] = WireProtocol.MsgWorldEnvelope;
            packet[WireProtocol.OffsetScope] = scope;
            packet[WireProtocol.OffsetFloor] = (byte)floor;
            packet[WireProtocol.OffsetFloor + 1] = (byte)(floor >> 8);
            packet[WireProtocol.OffsetSessionEpoch] = (byte)sessionEpoch;
            packet[WireProtocol.OffsetSessionEpoch + 1] = (byte)(sessionEpoch >> 8);
            packet[WireProtocol.OffsetSessionEpoch + 2] = (byte)(sessionEpoch >> 16);
            packet[WireProtocol.OffsetSessionEpoch + 3] = (byte)(sessionEpoch >> 24);
            if (wireSessionIdBytes == null || cachedWireSessionId != wireSessionId)
            {
                wireSessionIdBytes = wireSessionId.ToByteArray();
                cachedWireSessionId = wireSessionId;
            }
            Buffer.BlockCopy(wireSessionIdBytes, 0, packet, WireProtocol.OffsetWireSessionId, 16);
            packet[WireProtocol.OffsetOriginBinding] = (byte)originBindingId;
            packet[WireProtocol.OffsetOriginBinding + 1] = (byte)(originBindingId >> 8);
            packet[WireProtocol.OffsetOriginBinding + 2] = (byte)(originBindingId >> 16);
            packet[WireProtocol.OffsetOriginBinding + 3] = (byte)(originBindingId >> 24);
            packet[WireProtocol.OffsetInnerLength] = (byte)innerLength;
            packet[WireProtocol.OffsetInnerLength + 1] = (byte)(innerLength >> 8);
            packet[WireProtocol.OffsetReserved] = (byte)WireProtocol.ReservedMustBeZero;
            packet[WireProtocol.OffsetReserved + 1] = (byte)(WireProtocol.ReservedMustBeZero >> 8);
            Array.Copy(inner, 0, packet, WireProtocol.EnvelopeSize, innerLength);
        }
    }
    // The gate the product actually uses for an incoming remote pose: envelope
    // identity first, then the sequence/source-tick watermark.  Keeping the
    // ordering here (not scattered through the handler) is what makes "a raw
    // pose cannot bypass the world generation" checkable.
    public sealed class RemotePoseGate
    {
        public readonly RemotePoseWatermark Watermark = new RemotePoseWatermark();
        public long SessionRejects;
        public long IncarnationRejects;
        public long BindingRejects;
        // `expectedBinding` 0 means "binding not enforced for this sender"
        // (the host itself authors its own sender entry).
        public PoseAcceptResult Ingest(WireSessionKey session, Guid incarnation, uint originBinding,
            uint expectedBinding, uint poseSeq, uint sourceTick, bool hasSourceTick, uint payloadHash,
            ushort floor, float localNow, out float renderTime)
        {
            PoseAcceptResult result = new PoseAcceptResult();
            renderTime = localNow;
            // The namespace is checked before the sequence: a stale sequence is
            // only meaningful inside a namespace we have already accepted.
            // Only "never bound" is rejected here.  A lobby pose legitimately
            // arrives before a run starts, so the namespace is the wire session
            // plus the origin binding; the epoch is checked by the caller.
            if (Watermark.Incarnation == Guid.Empty)
            {
                result.Reject = PoseReject.SessionMismatch;
                SessionRejects++;
                Watermark.NamespaceRejects++;
                Watermark.LastRejectReason = "gate-not-bound";
                return result;
            }
            if (!Watermark.Incarnation.Equals(incarnation))
            {
                result.Reject = PoseReject.IncarnationMismatch;
                IncarnationRejects++;
                Watermark.NamespaceRejects++;
                Watermark.LastRejectReason = "incarnation-mismatch";
                return result;
            }
            if (!Watermark.Session.Equals(session))
            {
                result.Reject = PoseReject.SessionMismatch;
                SessionRejects++;
                Watermark.NamespaceRejects++;
                Watermark.LastRejectReason = "session-mismatch";
                return result;
            }
            if (expectedBinding != 0u && originBinding != expectedBinding)
            {
                result.Reject = PoseReject.IncarnationMismatch;
                BindingRejects++;
                Watermark.NamespaceRejects++;
                Watermark.LastRejectReason = "binding-mismatch";
                return result;
            }
            result = Watermark.Accept(poseSeq, sourceTick, hasSourceTick, payloadHash, floor);
            if (result.Accepted && !result.SameSampleRevision)
                renderTime = Watermark.NextRenderTime(sourceTick, hasSourceTick, localNow);
            else if (result.Accepted) renderTime = Watermark.LastStamp;
            return result;
        }
    }
    // One causal stream per (WireSession, origin incarnation, floor, domain).
    // A floor change inside one session opens a NEW namespace instead of
    // reusing the old counter/ledger, while the session's other domains keep
    // running (plan 5.2 step 8/9).
    public sealed class ReliableStreamRegistry
    {
        public struct NamespaceKey : IEquatable<NamespaceKey>
        {
            public Guid WireSessionId;
            public Guid Incarnation;
            public ushort Floor;
            public byte Domain;
            public NamespaceKey(Guid wireSessionId, Guid incarnation, ushort floor, byte domain)
            {
                WireSessionId = wireSessionId;
                Incarnation = incarnation;
                Floor = floor;
                Domain = domain;
            }
            public bool IsValid { get { return WireSessionId != Guid.Empty && Incarnation != Guid.Empty && Domain != 0; } }
            public bool Equals(NamespaceKey other)
            {
                return WireSessionId.Equals(other.WireSessionId) && Incarnation.Equals(other.Incarnation)
                    && Floor == other.Floor && Domain == other.Domain;
            }
            public override bool Equals(object obj) { return obj is NamespaceKey && Equals((NamespaceKey)obj); }
            public override int GetHashCode()
            {
                int hash = WireSessionId.GetHashCode();
                hash = (hash * 397) ^ Incarnation.GetHashCode();
                hash = (hash * 397) ^ (int)Floor;
                hash = (hash * 397) ^ (int)Domain;
                return hash;
            }
            public override string ToString()
            {
                return "w" + WireSessionKey.ShortId(WireSessionId) + "/i" + WireSessionKey.ShortId(Incarnation)
                    + "/f" + Floor + "/d" + Domain;
            }
        }
        private readonly Dictionary<NamespaceKey, ReliableTransactionReceiver> receivers =
            new Dictionary<NamespaceKey, ReliableTransactionReceiver>();
        private readonly List<NamespaceKey> keys = new List<NamespaceKey>();
        public long NamespacesOpened;
        public long NamespacesDropped;
        public long InFlightZeroedOnFloorChange;
        public int Count { get { return keys.Count; } }
        public ReliableTransactionReceiver ReceiverFor(NamespaceKey key)
        {
            ReliableTransactionReceiver existing;
            if (receivers.TryGetValue(key, out existing)) return existing;
            ReliableTransactionReceiver created = new ReliableTransactionReceiver();
            receivers[key] = created;
            keys.Add(key);
            NamespacesOpened++;
            return created;
        }
        public bool TryGet(NamespaceKey key, out ReliableTransactionReceiver receiver)
        {
            return receivers.TryGetValue(key, out receiver);
        }
        // Sum of non-terminal tracked entries across the matching namespaces:
        // the in-flight gauge a floor/session cleanup must drive to zero.
        public int InFlightFor(Guid wireSessionId, Guid incarnation, byte domain, ushort floor)
        {
            int total = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                NamespaceKey key = keys[i];
                if (domain != 0 && key.Domain != domain) continue;
                if (floor != 0 && key.Floor != floor) continue;
                if (wireSessionId != Guid.Empty && !key.WireSessionId.Equals(wireSessionId)) continue;
                if (incarnation != Guid.Empty && !key.Incarnation.Equals(incarnation)) continue;
                ReliableTransactionReceiver receiver;
                if (receivers.TryGetValue(key, out receiver)) total += receiver.TrackedCount;
            }
            return total;
        }
        public int DropWhere(Guid wireSessionId, Guid incarnation, ushort floor, byte domain)
        {
            List<NamespaceKey> drop = null;
            for (int i = 0; i < keys.Count; i++)
            {
                NamespaceKey key = keys[i];
                if (wireSessionId != Guid.Empty && !key.WireSessionId.Equals(wireSessionId)) continue;
                if (incarnation != Guid.Empty && !key.Incarnation.Equals(incarnation)) continue;
                if (floor != 0 && key.Floor != floor) continue;
                if (domain != 0 && key.Domain != domain) continue;
                if (drop == null) drop = new List<NamespaceKey>();
                drop.Add(key);
            }
            if (drop == null) return 0;
            for (int i = 0; i < drop.Count; i++)
            {
                ReliableTransactionReceiver receiver;
                if (receivers.TryGetValue(drop[i], out receiver))
                    InFlightZeroedOnFloorChange += receiver.TrackedCount;
                receivers.Remove(drop[i]);
                keys.Remove(drop[i]);
                NamespacesDropped++;
            }
            return drop.Count;
        }
        public void Clear()
        {
            receivers.Clear();
            keys.Clear();
        }
        // P2-9 (H8): a reconnect opens a brand-new generation for this peer's reliable
        // transactions.  The receiver namespaces are keyed by (wireSession, incarnation,
        // floor, domain), so a replaced connection would naturally open fresh namespaces -
        // but any half-tracked namespace from the generation being replaced is dropped here
        // so the sequence space can never be left straddling two generations (a sender whose
        // nextSeq had advanced against a receiver whose terminalPrefix had not is exactly the
        // "要恢复必须先恢复" deadlock).  Guarded so it is safe when nothing is tracked.
        public int DropAll()
        {
            int dropped = keys.Count;
            for (int i = 0; i < keys.Count; i++)
            {
                ReliableTransactionReceiver receiver;
                if (receivers.TryGetValue(keys[i], out receiver))
                    InFlightZeroedOnFloorChange += receiver.TrackedCount;
                NamespacesDropped++;
            }
            receivers.Clear();
            keys.Clear();
            return dropped;
        }
        public string Describe()
        {
            return "namespaces=" + keys.Count + " opened=" + NamespacesOpened + " dropped=" + NamespacesDropped
                + " inFlightOnDrop=" + InFlightZeroedOnFloorChange;
        }
    }
    // Why a remote pose was rejected.  Kept as an enum (not a string) so the
    // counters are cheap and the contract suite can assert the exact reason.
    public enum PoseReject
    {
        None = 0,
        IncarnationMismatch = 1,
        SessionMismatch = 2,
        StaleSequence = 3,
        DuplicateSample = 4,
        NonFiniteValue = 5,
        Malformed = 6
    }
    public struct PoseAcceptResult
    {
        public bool Accepted;
        public bool SameSampleRevision;   // same seq, different payload: replace in place
        public bool Discontinuity;        // accepted, but no continuous history behind it
        public PoseReject Reject;
    }
    // Per-remote-player pose watermark (plan 5.2 step 3/4/5).  Owns exactly the
    // state that a session/incarnation/floor transition must reset *together*:
    // the applied sequence, the source-clock unwrap state, the validity of the
    // interpolated position and the "history is continuous" flag.  Heartbeats
    // and roster refreshes never touch it.
    public sealed class RemotePoseWatermark
    {
        public Guid Incarnation;
        public WireSessionKey Session;
        public uint PoseSeq;
        public bool HasPoseSeq;
        public ulong SourceMs;
        public bool HasSourceMs;
        public uint LastPayloadHash;
        // Local render timeline anchor for the source clock (see NextRenderTime).
        public float AnchorLocal;
        public uint AnchorTick;
        public float LastStamp;
        public bool HasAnchor;
        public bool HasPosition;
        public bool Continuous;
        public ushort Floor;
        public bool HasFloor;
        public ulong AppliedSamples;
        public ulong StaleRejects;
        public ulong DuplicateRejects;
        public ulong NamespaceRejects;
        public ulong Resets;
        public ulong Discontinuities;
        public ulong Revisions;
        public string LastResetReason = "initial";
        public string LastRejectReason = "";
        public bool BelongsTo(Guid incarnation, WireSessionKey session)
        {
            return Incarnation == incarnation && Session.Equals(session) && incarnation != Guid.Empty;
        }
        // The whole reset happens in one call: a caller cannot half-clear the
        // namespace and leave the old clock or the old position validity
        // behind (that was exactly the P1-05 double-watermark bug).
        public void Reset(string reason, Guid incarnation, WireSessionKey session)
        {
            Incarnation = incarnation;
            Session = session;
            PoseSeq = 0u;
            HasPoseSeq = false;
            LastPayloadHash = 0u;
            HasAnchor = false;
            AnchorLocal = 0f;
            AnchorTick = 0u;
            LastStamp = 0f;
            SourceMs = 0UL;
            HasSourceMs = false;
            HasPosition = false;
            Continuous = false;
            Floor = 0;
            HasFloor = false;
            Resets++;
            LastResetReason = reason;
        }
        // A same-session floor change keeps the sender's sequence monotonic
        // (plan 5.2 step 4) but drops the spatial history: the old floor's
        // position must never be used to derive a velocity on the new floor.
        public void MarkFloorChange(ushort floor)
        {
            Continuous = false;
            HasPosition = false;
            HasFloor = true;
            Floor = floor;
            Discontinuities++;
        }
        public PoseAcceptResult Accept(uint poseSeq, uint sourceTick, bool hasSourceTick,
            uint payloadHash, ushort floor)
        {
            PoseAcceptResult result = new PoseAcceptResult();
            if (!HasPoseSeq)
            {
                result.Accepted = true;
                result.Discontinuity = true;
            }
            else if (poseSeq == PoseSeq)
            {
                // A revision can change presentation within the same floor, not
                // move the newest sample into another spatial namespace.
                if (HasFloor && floor != Floor)
                {
                    result.Reject = PoseReject.StaleSequence;
                    StaleRejects++;
                    LastRejectReason = "revision-floor-mismatch";
                    return result;
                }
                // Same source sample: an identical payload is a duplicate and is
                // dropped; a *changed* payload is the sender's in-place revision
                // of the newest sample (the F2 behaviour that must survive).
                if (payloadHash == LastPayloadHash)
                {
                    result.Accepted = false;
                    result.Reject = PoseReject.DuplicateSample;
                    DuplicateRejects++;
                    LastRejectReason = "duplicate-sample";
                    return result;
                }
                result.Accepted = true;
                result.SameSampleRevision = true;
                Revisions++;
            }
            else if (!SourceTickCodec.IsNewer(poseSeq, PoseSeq))
            {
                result.Accepted = false;
                result.Reject = PoseReject.StaleSequence;
                StaleRejects++;
                LastRejectReason = "stale-sequence";
                return result;
            }
            else
            {
                result.Accepted = true;
            }
            if (hasSourceTick && HasSourceMs && poseSeq != PoseSeq
                && !SourceTickCodec.IsNewer(sourceTick, (uint)(SourceMs & 0xFFFFFFFFu)))
            {
                // A newer sequence carrying an older source tick is a sender
                // that swapped clocks, not a legal sample.
                result.Accepted = false;
                result.Reject = PoseReject.StaleSequence;
                StaleRejects++;
                LastRejectReason = "stale-source-tick";
                return result;
            }
            if (!result.Accepted) return result;
            if (!result.SameSampleRevision && HasFloor && floor != Floor)
            {
                MarkFloorChange(floor);
                result.Discontinuity = true;
            }
            LastPayloadHash = payloadHash;
            if (result.SameSampleRevision) return result;
            PoseSeq = poseSeq;
            HasPoseSeq = true;
            AppliedSamples++;
            if (hasSourceTick)
            {
                bool progressed = SourceTickCodec.Advance(ref SourceMs, ref HasSourceMs, sourceTick);
                if (!progressed && HasSourceMs) SourceMs += 1UL; // defensive: never rewind
            }
            HasFloor = true;
            Floor = floor;
            HasPosition = true;
            Continuous = !result.Discontinuity;
            return result;
        }
        // Render time derived from the *source* clock.  The local render
        // timeline is never allowed to advance faster than the source actually
        // produced samples: when several samples are drained in one local frame
        // the second one is stamped one real source interval later, not one
        // fixed 50ms later.  Velocity and render share this same stamp.
        public float NextRenderTime(uint sourceTick, bool hasSourceTick, float localNow)
        {
            if (!hasSourceTick)
            {
                AnchorLocal = localNow;
                HasAnchor = true;
                LastStamp = localNow;
                return localNow;
            }
            if (!HasAnchor)
            {
                AnchorLocal = localNow;
                AnchorTick = sourceTick;
                HasAnchor = true;
                LastStamp = localNow;
                return localNow;
            }
            uint forward = unchecked(sourceTick - AnchorTick);
            float sourceDelta = forward * 0.001f;
            if (sourceDelta > (float)SourceTickCodec.MaxPlausibleGapMs * 0.001f)
                sourceDelta = (float)SourceTickCodec.MaxPlausibleGapMs * 0.001f;
            float localDelta = localNow - AnchorLocal;
            float stamp = localDelta >= sourceDelta ? localNow : AnchorLocal + sourceDelta;
            if (stamp <= LastStamp) stamp = LastStamp + (sourceDelta > 0f ? sourceDelta : 0.001f);
            AnchorLocal = stamp;
            AnchorTick = sourceTick;
            LastStamp = stamp;
            return stamp;
        }
        // Milliseconds between the two newest applied samples, from the source
        // ticks themselves.  Used by diagnostics and by the contract suite.
        public float SourceIntervalSeconds(uint newerTick, uint olderTick)
        {
            return unchecked(newerTick - olderTick) * 0.001f;
        }
        public string Describe()
        {
            return "incarnation=" + WireSessionKey.ShortId(Incarnation)
                + " session=" + Session.ToString()
                + " seqApplied=" + AppliedSamples + " stale=" + StaleRejects
                + " dup=" + DuplicateRejects + " revisions=" + Revisions
                + " resets=" + Resets + " discontinuities=" + Discontinuities
                + " lastReset=" + LastResetReason
                + (LastRejectReason.Length == 0 ? "" : " lastReject=" + LastRejectReason);
        }
    }
}
