using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgProjectileContact = 0x32;
        private const byte MsgProjectileContactAck = 0x33;
        private const byte MsgVitalsReport = 0x34;
        private const byte MsgVitalsSnapshot = 0x35;
        // 不是一个真 `PlayerController`，主机**读不到**他们的背包——实测四个槽位里只有主机
        // 自己有装备（`20260918-152827-493` 的 `per=[0:4,1:0,2:0,3:0]`），远端那三张卡永远是空的。
        private const int VitalsEquipBytes = 48;
        private const int VitalsRecordSize = 56 + VitalsEquipBytes;
        // 56 字节的**核心**记录：槽位、标志、版本、生命/护甲、受伤累计、死亡数、命中盒。
        // 恢复握手（`MsgRecoveryHandshake`）只用得到这一段——客户端在握手回包里应用的正是
        // 生命/护甲/flags/累计值，**装备 id 串它读了也不用**（那一路是 `MsgVitalsSnapshot`
        // 与恢复日志在带）。协议 64 把 `VitalsRecordSize` 从 56 加长到 104 时，握手回包
        // 仍是 108 字节的定长包（vitals 从偏移 40 起，40+104=144），于是主机对客户端握手的
        // 回包在 `WriteVitalsRecord` 里直接抛 `IndexOutOfRangeException`、回包发不出去，
        // 幸存客户端永远收不到确认（实测 `20260919-012639-664`：主机续局后 B/D 卡在
        // `host-down-observed`，`clientHostResumeRequired` 一直为真）。
        // 所以握手走**自己的**核心记录：这正是协议 64 之前那段握手的布局，线格式没有变化。
        private const int VitalsCoreSize = 56;
        // 握手的 vitals 区必须装得下核心记录，且不能压到握手自己的尾部字段（96/100/104）。
        // 布局自检在 `InitializeRecovery()` 里跑，改坏了下一次开局就会在日志里点名。
        private const int RecoveryHandshakeVitalsOffset = 40;
        private const int RecoveryHandshakeTailOffset = 96;
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, PlayerVitals> vitalsSnapshotIncoming = new Dictionary<int, PlayerVitals>(MaxPeers + 1);
        private readonly Dictionary<int, VitalsEquipmentWire.Assembly> vitalsEquipment =
            new Dictionary<int, VitalsEquipmentWire.Assembly>();
        private readonly Dictionary<uint, PendingProjectileContact> pendingProjectileContacts =
            new Dictionary<uint, PendingProjectileContact>();
        private sealed class VitalsLocalState
        {
            public readonly List<uint> expiredProjectileContacts = new List<uint>();
            // 因为"会话还没开"而没排队的接触包（裸包对端不认）。
            public long pendingContactsDroppedNoSession;
            public readonly List<int> selfEquipScratch = new List<int>();
            public readonly List<int> selfEquipIds = new List<int>();
            public string selfEquipCachedText = "";
            public uint contactProjectileId;
            public readonly VitalsEquipmentWire.EncodedText[] vitalsSendEquipment = new VitalsEquipmentWire.EncodedText[MaxPeers + 1];
            public int vitalsReportPage, vitalsSnapshotPage;
        }
        private readonly VitalsLocalState vitalsLocalState = new VitalsLocalState();
        private const float ProjectileContactLifetime = 5f;
        private const float ProjectileContactRetrySeconds = 0.15f;
        private readonly HashSet<uint> localProjectileContacts = new HashSet<uint>();
        private readonly LocalVitalsCheckpointCore localVitalsCheckpoint = new LocalVitalsCheckpointCore();
        private PlayerVitals localVitals { get { return localVitalsCheckpoint.Snapshot; } }
        private uint vitalsRevision { get { return localVitalsCheckpoint.Revision; } }
        private readonly LocalRecoveryVitalsCore localRecoveryVitals = new LocalRecoveryVitalsCore();
        private float vitalsSendTimer { get { return localRecoveryVitals.ReportCountdown; } }
        private float vitalsBroadcastTimer;
        private uint receivedVitalsRevision;
        private bool hasReceivedVitals;
        private long projectileContactsAccepted;
        private const int VitalsPagesPerTick = 2;

        private sealed class LocalRecoveryVitalsCore
        {
            private float vitalsSendTimer;
            private float localGhostSpeed;
            private bool localGunSoulWaiting;

            public float ReportCountdown { get { return vitalsSendTimer; } }
            public float GhostSpeed { get { return localGhostSpeed; } }
            public bool GunSoulWaiting { get { return localGunSoulWaiting; } }

            public void SampleGhostSpeed(PlayerController player) { localGhostSpeed = ComputeLocalGhostSpeed(player); }

            public void RestoreGhostSpeed(float reportedSpeed, PlayerController player)
            {
                localGhostSpeed = ResolveValidGhostSpeed(reportedSpeed, player);
            }

            public float MovementSpeed(PlayerController player)
            {
                if (!IsFinite(localGhostSpeed) || localGhostSpeed <= 0.01f)
                    RestoreGhostSpeed(localGhostSpeed, player);
                return localGhostSpeed;
            }

            public void ClearGhostSpeed() { localGhostSpeed = 0f; }

            public bool TryBeginGunSoulWait()
            {
                if (localGunSoulWaiting) return false;
                localGunSoulWaiting = true;
                return true;
            }

            public void ClearGunSoulWait() { localGunSoulWaiting = false; }
            public void RestoreJournalWait(byte flags) { localGunSoulWaiting = (flags & 32) != 0; }

            public byte ApplyGunSoulWaitFlag(byte flags)
            {
                return (flags & 1) != 0 && localGunSoulWaiting ? (byte)(flags | 32) : flags;
            }

            public void RequestImmediateReport() { vitalsSendTimer = 0f; }

            public bool TakeReportTick(float dt)
            {
                vitalsSendTimer -= dt;
                if (vitalsSendTimer <= 0f)
                {
                    vitalsSendTimer = 0.2f;
                    return true;
                }
                return false;
            }
        }

        private sealed class LocalVitalsCheckpointCore
        {
            private PlayerVitals localVitals = new PlayerVitals();
            private uint vitalsRevision;

            public PlayerVitals Snapshot { get { return localVitals; } }
            public uint Revision { get { return vitalsRevision; } }

            public void BeginFreshSnapshot() { localVitals = new PlayerVitals(); }
            public void InstallCheckpointSnapshot(PlayerVitals snapshot) { localVitals = snapshot; }
            public void ResetSessionRevision() { vitalsRevision = 0; }
            public void BeginHostContinuation() { vitalsRevision = 1; }
            public void RecordAcceptedChange() { vitalsRevision++; }
        }

        private sealed class PlayerVitals
        {
            public uint sequence;
            public byte flags;
            public float health;
            public float maximum;
            public float armor;
            public double damageTaken;
            public double armorLost;
            public int deaths;
            public Vector2 hitboxOffset;
            public Vector2 hitboxSize;
            // 这一端上报的装备 id 串（"12,45,101"）。主机收下后写进这个槽位的统计记录，
            // 随协议 64 的记录格式发回所有端——结算卡片上的图标就是从这儿来的。
            public string equipText = ""; // Always local, including the copy saved in the journal.
            public uint equipmentRevision;
            public VitalsEquipmentWire.Page equipmentPage;
            public bool equipmentComplete;
            // P5-1：这一端玩家自己的 Curse（`PlayerStats.GetTotalCurse()`，本机拓扑下就是
            // 本地玩家自己的值）。主机需要它来算 D34 的四人均值（Mimic 判定）。
            // 它搭在核心记录第 2 个字节——`WriteVitalsCore` 只写 0/1 与 4..55，**偏移 2、3
            // 从未被写过也从未被读过**，是一个真正的线格式空洞；用它承载不改变任何长度，
            // 也就不需要升协议版本（旧包那一字节为 0 → 读作 Curse 0，正是缺省语义）。
            public byte curse;
            // P5-25②：这一端玩家自己的 5 个 meter 状态位（燃烧/中毒/诅咒罐/石化/愤怒，
            // `MeterWire`），搭在核心记录偏移 3 的那个空洞上——`WriteVitalsCore` 从 P5-1 起就
            // 显式写 `packet[offset + 3] = 0`，所以**长度不变**、旧包那一字节为 0 ⇒ 读作"无状态"，
            // 正是缺省语义。写侧必须掩掉保留位（`MeterWire.Mask`）。
            public byte statusBits;
            public byte minorBlankCount;
            public bool hasFiniteAmmoGun; // 0x34 only: the reporting owner's runtime gun eligibility.
            public byte curseHundredths; // 0x34 packet[7] bits 1..7: fractional Curse (0..99).
            public float lastPacket;
        }

        private sealed class PlayerDamageObservation
        {
            public float health;
            public float armor;
            public uint projectile;
        }

        private sealed class ProjectileContactObservation
        {
            public uint id;
            public uint previous;
        }

        private sealed class PendingProjectileContact
        {
            public byte[] packet;
            public PeerHandle host;
            public uint epoch, binding;
            public int floor;
            public float nextSend, expiresAt;
        }

        private void InstallVitalsHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "OnLostArmor"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerArmorDropTranspiler"));
            harmony.Patch(typeof(Projectile).GetMethod("OnRigidbodyCollision",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
                prefix: new HarmonyMethod(typeof(VitalsCollisionHooks), "PlayerProjectileContactPrefix"),
                postfix: new HarmonyMethod(typeof(VitalsCollisionHooks), "PlayerProjectileContactPostfix"),
                finalizer: new HarmonyMethod(typeof(VitalsCollisionHooks), "Finalizer"));
            // P5-4（`D19` 依赖链：神龛 / Curse / Coolness / LotJ）：原版属性**不重算不生效**，
            // 重算才是"某个玩家的属性刚刚变了"的**离散事件**（受伤 / 拾取丢弃 / 换手持枪 / 边缘触发）。
            // 只**观测**，绝不主动调用重算——进新层若不受伤/不拾取/不换枪，原版可以避开重算
            // （也就避开 Lord of the Jammed 的生成），那条语义必须原样保留。
            MethodInfo recalc = AccessTools.Method(typeof(PlayerStats), "RecalculateStats");
            if (recalc != null)
                harmony.Patch(recalc,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("StatRecalcPostfix")));
            LogBoth("Native player damage, projectile contact and stat-recalculation observation enabled"
                + " (recalc hook=" + (recalc != null) + ").");
        }

        // P5-4：本机自己那名玩家的属性重算 = 一次离散事件 ⇒ 立刻把生命/Curse 上报提前（清掉采样计时器），
        // 不再等固定 0.2s 周期或"下一个变化"。主机因此在下一次 `AcceptPlayerVitals` 就拿到新 Curse，
        // `D34` 的均值与后续 Jammed/LotJ 输入随之更新（见 `NotePlayerCurse`/`AverageCurse`）。
        public static void StatRecalcPostfix(PlayerStats __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.NoteLocalStatRecalculation(__instance, __0);
        }

        private long statRecalcObserved;
        private long statRecalcPushes;

        private void NoteLocalStatRecalculation(PlayerStats stats, PlayerController owner)
        {
            if (stats == null || owner == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null) return;
            // 只看本机自己那名玩家（远端玩家的属性由它自己那台机器重算并上报）。
            if (owner != gm.PrimaryPlayer || stats != gm.PrimaryPlayer.stats) return;
            statRecalcObserved++;
            // P5-6：属性重算 = "某个玩家的终值刚变了"的离散事件 ⇒ 标记待发（真正的发包在
            // `TickPlayerStats` 里，要过会话闸门与 0.25s 的有界频率）。
            NoteLocalStatDirty();
            if (!sessionStarted) return;
            if (localVitals.sequence != 0) { localRecoveryVitals.RequestImmediateReport(); statRecalcPushes++; }
        }

        private static class VitalsCollisionHooks
        {
            public static void PlayerProjectileContactPrefix(Projectile __instance, CollisionData rigidbodyCollision,
                ref object __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                GameManager gm = GameManager.Instance;
                if (plugin == null || !plugin.sessionStarted || gm == null || gm.PrimaryPlayer == null
                    || rigidbodyCollision.OtherRigidbody != gm.PrimaryPlayer.specRigidbody) return;
                uint id;
                if (!(plugin.IsClient ? plugin.projectilesState.remoteProjectileIds : plugin.projectilesState.hostProjectileIds).TryGetValue(__instance, out id))
                    return;
                ProjectileContactObservation state = new ProjectileContactObservation();
                state.id = id;
                state.previous = plugin.vitalsLocalState.contactProjectileId;
                __state = state;
                plugin.vitalsLocalState.contactProjectileId = id;
                if (plugin.IsClient) plugin.localProjectileContacts.Add(id);
            }

            public static void PlayerProjectileContactPostfix(Projectile __instance, object __state)
            {
                EtgMultiplayerPlugin plugin = Instance;
                ProjectileContactObservation state = __state as ProjectileContactObservation;
                if (plugin == null || state == null) return;
                if (plugin.IsClient && !plugin.projectilesState.remoteProjectileIds.ContainsKey(__instance))
                    plugin.QueueProjectileContact(state.id);
            }

            public static Exception Finalizer(object __state, Exception __exception)
            {
                ProjectileContactObservation state = __state as ProjectileContactObservation;
                if (state != null && Instance != null) Instance.vitalsLocalState.contactProjectileId = state.previous;
                return __exception;
            }
        }

        private bool BeforePlayerDamage(HealthHaver health, ref object observation)
        {
            GameManager gm = GameManager.Instance;
            if (!sessionStarted || (!IsClient && !hosting) || (IsClient && mySlot == 0)
                || gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null
                || gm.PrimaryPlayer.healthHaver != health) return false;
            PlayerDamageObservation state = new PlayerDamageObservation();
            state.health = health.GetCurrentHealth();
            state.armor = health.Armor;
            state.projectile = vitalsLocalState.contactProjectileId;
            observation = state;
            return true;
        }

        private void AfterPlayerDamage(HealthHaver health, PlayerDamageObservation observation)
        {
            float lostHealth = Mathf.Max(0f, observation.health - health.GetCurrentHealth());
            float lostArmor = Mathf.Max(0f, observation.armor - health.Armor);
            if (lostHealth == 0f && lostArmor == 0f) return;
            // One armor absorbs a normal half-heart hit. Keep armor loss too,
            // so snapshots cannot mistake healing or shield pickups for damage.
            localVitals.damageTaken += lostHealth + lostArmor * 0.5d;
            localVitals.armorLost += lostArmor;
            localVitals.sequence++;
            localRecoveryVitals.RequestImmediateReport();
        }

        private void QueueProjectileContact(uint id, bool killedEarly = false)
        {
            if (id == 0 || pendingProjectileContacts.ContainsKey(id) || pendingProjectileContacts.Count >= 512) return;
            byte[] packet = BuildPacket(MsgProjectileContact, mySlot, Vector3.zero);
            packet[6] = (byte)(killedEarly ? 1 : 0);
            ProjectileWire.WriteUInt32(packet, 8, id);
            PendingProjectileContact pending = new PendingProjectileContact();
            pending.packet = WrapWorldPacket(packet);
            if (pending.packet == null) { vitalsLocalState.pendingContactsDroppedNoSession++; return; }
            float now = Time.unscaledTime;
            pending.host = manualPeer;
            pending.epoch = sessionEpoch;
            pending.floor = myFloor;
            pending.binding = LocalOriginBinding();
            pending.nextSend = now + ProjectileContactRetrySeconds;
            pending.expiresAt = now + ProjectileContactLifetime;
            pendingProjectileContacts[id] = pending;
            SendTo(pending.packet, manualPeer);
        }

        private void TickProjectileContactRetries()
        {
            if (pendingProjectileContacts.Count == 0) return;
            float now = Time.unscaledTime;
            uint binding = LocalOriginBinding();
            foreach (KeyValuePair<uint, PendingProjectileContact> entry in pendingProjectileContacts)
            {
                PendingProjectileContact pending = entry.Value;
                if (!sessionStarted || pending.epoch != sessionEpoch || pending.floor != myFloor
                    || pending.binding != binding || !pending.host.Equals(manualPeer) || now >= pending.expiresAt)
                {
                    vitalsLocalState.expiredProjectileContacts.Add(entry.Key);
                    continue;
                }
                if (now < pending.nextSend || !TransportReady) continue;
                pending.nextSend = now + ProjectileContactRetrySeconds;
                SendTo(pending.packet, pending.host);
            }
            foreach (uint id in vitalsLocalState.expiredProjectileContacts) pendingProjectileContacts.Remove(id);
            vitalsLocalState.expiredProjectileContacts.Clear();
        }

        private void HandleProjectileContact(byte[] packet, PeerHandle source)
        {
            uint id = BitConverter.ToUInt32(packet, 8);
            NetworkProjectile state;
            if (projectilesState.hostProjectiles.TryGetValue(id, out state))
            {
                bool reflectedFriendly = state.projectile != null
                    && !state.projectile.collidesWithPlayer && state.projectile.collidesWithEnemies;
                if (!reflectedFriendly)
                {
                    RetireHostProjectileAfterNativeDeath(id, false, (packet[6] & 1) != 0);
                    projectileContactsAccepted++;
                }
            }
            byte[] ack = BuildPacket(MsgProjectileContactAck, 0, Vector3.zero);
            ProjectileWire.WriteUInt32(ack, 8, id);
            SendWorldPacket(ack, source);
        }

        private bool LocalVitalsReady()
        {
            GameManager gm = GameManager.Instance;
            return sessionStarted && (IsClient ? mySlot > 0 : hosting) && gm != null && !gm.IsLoadingLevel
                && !ClientRecoveryBlocked
                && !gm.IsFoyer && gm.PrimaryPlayer != null && gm.PrimaryPlayer.healthHaver != null
                && gm.PrimaryPlayer.specRigidbody != null && gm.PrimaryPlayer.CurrentRoom != null
                && (!IsClient || (followLoadTimer < 0f && !pendingStartSeen));
        }

        private void TickPlayerVitals(float dt)
        {
            TickCrestOfferings(dt);
            if (IsClient)
            {
                TickProjectileContactRetries();
                PruneClientReflectionReports(Time.unscaledTime, false);
            }
            if (!sessionStarted) return;
            // P5-6：属性上报（事件驱动 + 0.25s 有界频率）与主机的逐槽位快照都在这里推进——
            // 复用同一条 tick，不新增每帧入口（`src/EtgMultiplayerStats.cs`）。
            TickPlayerStats(dt);
            if (LocalVitalsReady())
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                HealthHaver health = player.healthHaver;
                byte flags = (byte)((health.IsDead || player.IsGhost || localDowned ? 1 : 0)
                    | (player.IsFalling ? 2 : 0));
                if ((flags & 1) == 0) localRecoveryVitals.ClearGunSoulWait();
                flags = teamCloneWaitSlot.ApplyLocalVitals(flags);
                flags = localRecoveryVitals.ApplyGunSoulWaitFlag(flags);
                if ((flags & 1) != 0 && localHeroEligible) flags |= 8;
                if ((flags & 1) != 0 && localHeroFinished) flags |= 16;
                PixelCollider hitbox = player.specRigidbody.HitboxPixelCollider;
                Vector2 offset = hitbox.UnitCenter - (Vector2)player.transform.position;
                Vector2 size = hitbox.UnitDimensions;
                // P5-1：本端玩家自己的 Curse（原生 stat；本机拓扑下 GetTotalCurse() 即本地玩家）。
                // 钳到 255：255 表示"≥255"（游戏内极难达到）。0 是缺省，也是旧格式读出的值。
                byte curse = 0;
                byte curseHundredths = 0;
                try
                {
                    int total = PlayerStats.GetTotalCurse();
                    curse = total <= 0 ? (byte)0 : total >= 255 ? (byte)255 : (byte)total;
                    float rawCurse = player.stats != null ? player.stats.GetStatValue(PlayerStats.StatType.Curse) : 0f;
                    if (rawCurse > 0f && IsFinite(rawCurse))
                        curseHundredths = (byte)Mathf.Clamp(Mathf.RoundToInt((rawCurse - Mathf.Floor(rawCurse)) * 100f), 0, 99);
                }
                catch (Exception) { }
                // P5-25②：5 个 meter 状态位（燃烧/中毒/诅咒罐/石化/愤怒）与生命/Curse 走同一次
                // 采集与同一次变更检测。潜行不在其中（它已经在 PLAYER_STATE 的 flags 位上了）。
                byte statusBits = CollectLocalMeterBits();
                byte minorBlankCount = IsClient && (flags & 1) == 0
                    ? (byte)Math.Min(100, player.CountActiveBonusSynergies(CustomSynergyType.MINOR_BLANKABLES)) : (byte)0;
                if (localVitals.sequence == 0 || localVitals.health != health.GetCurrentHealth()
                    || localVitals.maximum != health.GetMaxHealth() || localVitals.armor != health.Armor
                    || localVitals.flags != flags || localVitals.hitboxOffset != offset
                    || localVitals.hitboxSize != size || localVitals.curse != curse
                    || localVitals.curseHundredths != curseHundredths
                    || localVitals.statusBits != statusBits || localVitals.minorBlankCount != minorBlankCount)
                {
                    localVitals.health = health.GetCurrentHealth();
                    localVitals.maximum = health.GetMaxHealth();
                    localVitals.armor = health.Armor;
                    localVitals.flags = flags;
                    localVitals.hitboxOffset = offset;
                    localVitals.hitboxSize = size;
                    localVitals.curse = curse;
                    localVitals.curseHundredths = curseHundredths;
                    // P5-25②：5 个 meter 位与生命/Curse 一起进同一份变更检测 ⇒ 状态一变就把
                    // 上报提前，不需要为表现层再开一条周期通道。
                    localVitals.statusBits = statusBits;
                    localVitals.minorBlankCount = minorBlankCount;
                    localVitals.sequence++;
                    localRecoveryVitals.RequestImmediateReport();
                }
                if (localRecoveryVitals.TakeReportTick(dt))
                {
                    byte[] packet = BuildVitalsReportPacket(mySlot);
                    int pages = VitalsEquipmentWire.PageCount(vitalsLocalState.vitalsSendEquipment[mySlot].Get(pickupWireMap, localVitals.equipText));
                    for (int sent = 0; sent < Math.Min(VitalsPagesPerTick, pages); sent++)
                    {
                        byte[] pagePacket = sent == 0 ? packet : (byte[])packet.Clone();
                        WriteVitalsNetworkRecord(pagePacket, 8, mySlot, localVitals, vitalsLocalState.vitalsReportPage);
                        vitalsLocalState.vitalsReportPage = (vitalsLocalState.vitalsReportPage + 1) % pages;
                        if (IsClient) SendWorldPacket(pagePacket, manualPeer);
                        else AcceptVitalsReport(0, pagePacket);
                    }
                }
            }
            if (!IsClient && hosting)
            {
                vitalsBroadcastTimer -= dt;
                if (vitalsBroadcastTimer <= 0f)
                {
                    vitalsBroadcastTimer = 0.2f;
                    BroadcastPlayerVitals();
                }
            }
        }

        // 生命/Curse 上报包（本机槽位）的**唯一**组包点：`TickPlayerVitals` 每 0.2s 发的那一条，
        // 与离线自检（`VitalsReportForTest`，见 `build/probe-curse-*`）走的是同一段代码 ——
        // 探针逐字节读到的就是线上发出去的，布局不存在第二份拷贝。
        // 包体：`0..3` magic | `4` = 0x34（MsgVitalsReport）| `5` = 槽位 | `6` = 易碎物空白弹协同数 | `7` bit0 = 持有有限弹药枪，bits1..7 = 诅咒小数百分位(0..99) |
        //       `8..` 一条定长记录（`WriteVitalsRecord`，Curse 在记录内偏移 2 的线格式空洞里），
        //       记录尾再携带本次倒地的固定 HitBox 中心 x/y（8 字节）及冻结幽灵速度（4 字节）。
        private byte[] BuildVitalsReportPacket(int slot)
        {
            byte[] packet = new byte[20 + VitalsRecordSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgVitalsReport;
            packet[5] = (byte)slot;
            packet[6] = localVitals.minorBlankCount;
            // 本机自己那一槽：发送前把装备读成当下的真实值（只有本机读得到自己的背包）。
            bool hasFiniteAmmoGun;
            string equipment = SelfEquipText(out hasFiniteAmmoGun);
            if (equipment != null && localVitals.hasFiniteAmmoGun != hasFiniteAmmoGun)
            {
                localVitals.hasFiniteAmmoGun = hasFiniteAmmoGun;
                localVitals.sequence++; // An older inventory report must not revive the previous flag.
            }
            packet[7] = (byte)((localVitals.hasFiniteAmmoGun ? 1 : 0) | ((localVitals.curseHundredths & 0x7f) << 1));
            if (equipment != null && (localVitals.equipmentRevision == 0 || localVitals.equipText != equipment))
            {
                localVitals.equipText = equipment;
                localVitals.equipmentRevision++;
                vitalsLocalState.vitalsReportPage = 0;
            }
            WriteVitalsNetworkRecord(packet, 8, slot, localVitals, 0);
            ProjectileWire.WriteSingle(packet, 8 + VitalsRecordSize, localDownAnchor.x);
            ProjectileWire.WriteSingle(packet, 12 + VitalsRecordSize, localDownAnchor.y);
            ProjectileWire.WriteSingle(packet, 16 + VitalsRecordSize, localGhostSpeed);
            return packet;
        }

        private void AcceptVitalsReport(int slot, byte[] packet)
        {
            Vector2 anchor = new Vector2(BitConverter.ToSingle(packet, 8 + VitalsRecordSize),
                BitConverter.ToSingle(packet, 12 + VitalsRecordSize));
            float ghostSpeed = BitConverter.ToSingle(packet, 16 + VitalsRecordSize);
            if (!IsFinite(anchor.x) || !IsFinite(anchor.y) || anchor.sqrMagnitude > 10000000f) return;
            if (!IsFinite(ghostSpeed) || ghostSpeed < 0f) return;
            PlayerVitals incoming = ReadVitalsNetworkRecord(packet, 8, slot);
            if (incoming == null) return;
            incoming.minorBlankCount = packet[6];
            incoming.hasFiniteAmmoGun = (packet[7] & 1) != 0;
            int rawCurseFrac = (packet[7] >> 1) & 0x7f;
            incoming.curseHundredths = rawCurseFrac <= 99 ? (byte)rawCurseFrac : (byte)0;
            AssembleVitalsEquipment(slot, incoming);
            PlayerVitals previous;
            playerVitals.TryGetValue(slot, out previous);
            incoming.equipmentRevision = previous == null ? 0 : previous.equipmentRevision;
            if (incoming.equipmentComplete && (previous == null || incoming.equipText != previous.equipText))
                incoming.equipmentRevision = vitalsRevision + 1;
            AcceptPlayerVitals(slot, incoming, anchor, ghostSpeed);
        }

        // P5-1 离线自检入口（`build/probe-curse-*` 反射驱动；**产品行为零改动**）：
        // 填好本端 Curse 后返回"客户端下一次心跳会发出去的那串字节"，供夹具/探针逐字节断言
        // "客户端 curse 变化 → 上报字节 → 主机权威表"这条链的中间那一跳。
        public byte[] VitalsReportForTest(int slot, byte curse, float health, float maximum,
            float armor, uint sequence)
        {
            localVitalsCheckpoint.BeginFreshSnapshot();
            localVitals.curse = curse;
            localVitals.health = health;
            localVitals.maximum = maximum;
            localVitals.armor = armor;
            localVitals.sequence = sequence;
            // 命中盒必须有合法尺寸：它是 `ReadVitalsCore` 的校验项之一（>0 且 ≤10），留 0 就等于
            // 造一条**读不出来**的记录，离线断言会退化成"探针自己造的错误"。
            localVitals.hitboxOffset = Vector2.zero;
            localVitals.hitboxSize = new Vector2(0.8f, 0.8f);
            return BuildVitalsReportPacket(slot);
        }

        // P5-25② 的离线自检入口：与 `VitalsReportForTest` 走**同一个组包点**，只是多带 5 个 meter
        // 状态位（`build/probe-stats-*` 反射驱动）。名字另起一个是为了不动既有入口的反射签名——
        // 老探针（`build/probe-curse-*`）仍在按 6 个参数调它。
        public byte[] VitalsStatusReportForTest(int slot, byte curse, byte statusBits, float health,
            float maximum, float armor, uint sequence)
        {
            localVitalsCheckpoint.BeginFreshSnapshot();
            localVitals.curse = curse;
            localVitals.statusBits = statusBits;
            localVitals.health = health;
            localVitals.maximum = maximum;
            localVitals.armor = armor;
            localVitals.sequence = sequence;
            localVitals.hitboxOffset = Vector2.zero;
            localVitals.hitboxSize = new Vector2(0.8f, 0.8f);
            return BuildVitalsReportPacket(slot);
        }

        // P5-25②：离线夹具读回"核心记录偏移 3 那一位"的入口（偏移取自 `MeterWire`，与
        // `WriteVitalsCore`/`ReadVitalsCore` 同一个常量）。
        public byte VitalsStatusBitsForTest(byte[] reportPacket)
        {
            if (reportPacket == null
                || reportPacket.Length < 8 + MeterWire.StatusOffsetInCore + 1) return 0;
            return MeterWire.Read(reportPacket[8 + MeterWire.StatusOffsetInCore]);
        }

        private static void WriteVitalsRecord(byte[] packet, int offset, int slot, PlayerVitals vitals, string equipment = null)
        {
            // 容量在**这里**判（§11.91 给 `WriteRunStatsRecord` 立的同一条规矩）：这条记录有好几个
            // 入口（生命上报、快照广播、checkpoint/恢复日志编码、恢复握手回包），定宽缓冲漏改一次
            // 就是"编译通过、平时也通过、只有恢复那一路才炸"的静默回归——2026-09-19 真的又踩了一次。
            if (packet == null || offset < 0 || offset + VitalsRecordSize > packet.Length)
                throw new ArgumentException("vitals record does not fit: length="
                    + (packet == null ? -1 : packet.Length) + " offset=" + offset);
            WriteVitalsCore(packet, offset, slot, vitals);
            // **写的是这一条记录自己的 `equipText`**，不是现读本机：主机替所有槽位广播快照，
            // 现读本机会把每个人的装备都写成主机自己那一份，还会覆盖掉客户端上报上来的值
            // （实测 `20260918-153558-418`：B/C/D 的最终统计一直收不到）。
            // 本机自己那一槽由调用方在填记录之前保证 `equipText` 是新鲜的。
            Array.Clear(packet, offset + VitalsCoreSize, VitalsEquipBytes);
            string text = equipment ?? vitals.equipText ?? "";
            if (text.Length >= VitalsEquipBytes)
            {
                int end = text.LastIndexOf(',', VitalsEquipBytes - 1);
                text = end < 0 ? "" : text.Substring(0, end);
            }
            Encoding.ASCII.GetBytes(text, 0, text.Length, packet, offset + VitalsCoreSize);
        }

        private void WriteVitalsNetworkRecord(byte[] packet, int offset, int slot, PlayerVitals vitals, int page)
        {
            WriteVitalsCore(packet, offset, slot, vitals);
            string wire = vitalsLocalState.vitalsSendEquipment[slot].Get(pickupWireMap, vitals.equipText);
            VitalsEquipmentWire.Write(packet, offset + VitalsCoreSize, wire,
                wire == null ? 0u : vitals.equipmentRevision, page);
        }

        // 恢复握手用的核心记录：只写 56 字节，不含装备区。布局与 `WriteVitalsRecord` 的前 56 字节
        // **逐字节相同**（同一个 `WriteVitalsCore`），所以两端读到的字段语义完全一致。
        private static void WriteVitalsCoreRecord(byte[] packet, int offset, int slot, PlayerVitals vitals)
        {
            if (packet == null || offset < 0 || offset + VitalsCoreSize > packet.Length)
                throw new ArgumentException("vitals core record does not fit: length="
                    + (packet == null ? -1 : packet.Length) + " offset=" + offset);
            WriteVitalsCore(packet, offset, slot, vitals);
        }

        private static void WriteVitalsCore(byte[] packet, int offset, int slot, PlayerVitals vitals)
        {
            packet[offset] = (byte)slot;
            packet[offset + 1] = vitals.flags;
            // P5-1：核心记录偏移 2 是线格式里从未使用过的字节，承载本端玩家的 Curse
            // （钳到 255；255 表示"≥255"，游戏内实际极难达到）。偏移 3 见下面 P5-25② 的 meter 位。
            packet[offset + 2] = vitals == null ? (byte)0 : vitals.curse;
            // P5-25②：核心记录偏移 3 也是线格式里从未使用过的字节（P5-1 起显式写 0），承载本端
            // 玩家的 5 个 meter 状态位。保留位在写侧就被掩掉（`MeterWire.Mask`），所以线上永远
            // 不会出现非零保留位，那几位可以安全留给未来。长度不变 ⇒ 旧端读作 0 ⇒ 不升版。
            packet[offset + MeterWire.StatusOffsetInCore] =
                MeterWire.Mask(vitals == null ? (byte)0 : vitals.statusBits);
            ProjectileWire.WriteUInt32(packet, offset + 4, vitals.sequence);
            ProjectileWire.WriteSingle(packet, offset + 8, vitals.health);
            ProjectileWire.WriteSingle(packet, offset + 12, vitals.maximum);
            ProjectileWire.WriteSingle(packet, offset + 16, vitals.armor);
            ulong damageBits = unchecked((ulong)BitConverter.DoubleToInt64Bits(vitals.damageTaken));
            ulong armorBits = unchecked((ulong)BitConverter.DoubleToInt64Bits(vitals.armorLost));
            ProjectileWire.WriteUInt32(packet, offset + 20, unchecked((uint)damageBits));
            ProjectileWire.WriteUInt32(packet, offset + 24, (uint)(damageBits >> 32));
            ProjectileWire.WriteUInt32(packet, offset + 28, unchecked((uint)armorBits));
            ProjectileWire.WriteUInt32(packet, offset + 32, (uint)(armorBits >> 32));
            ProjectileWire.WriteUInt32(packet, offset + 36, unchecked((uint)vitals.deaths));
            ProjectileWire.WriteSingle(packet, offset + 40, vitals.hitboxOffset.x);
            ProjectileWire.WriteSingle(packet, offset + 44, vitals.hitboxOffset.y);
            ProjectileWire.WriteSingle(packet, offset + 48, vitals.hitboxSize.x);
            ProjectileWire.WriteSingle(packet, offset + 52, vitals.hitboxSize.y);
        }

        // 核心记录的读法（恢复握手回包）。校验与 `ReadVitalsRecord` 相同，只是不碰装备区：
        // 在 108 字节的握手回包里扫装备区会越界，而那段字节本来就是握手自己的尾部字段。
        private static PlayerVitals ReadVitalsCoreRecord(byte[] packet, int offset)
        {
            if (packet == null || offset < 0 || offset + VitalsCoreSize > packet.Length) return null;
            return ReadVitalsCore(packet, offset, "");
        }

        // 这一端自己那件装备的 id 串。主机上报 slot 0（它自己），客户端上报 `mySlot`。
        // 直接读本机的 `PlayerController`——这是**本端唯一权威的一份**。
        private string SelfEquipText(out bool hasFiniteAmmoGun)
        {
            hasFiniteAmmoGun = false;
            try
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm == null ? null : gm.PrimaryPlayer;
                if (player == null || player.inventory == null) return null;
                List<int> items = vitalsLocalState.selfEquipScratch;
                items.Clear();
                if (player.healthHaver != null && player.healthHaver.HasCrest)
                    items.Add(GlobalItemIds.CathedralCrest);
                for (int i = 0; i < player.inventory.AllGuns.Count; i++)
                {
                    Gun gun = player.inventory.AllGuns[i];
                    if (gun == null) continue;
                    // The prefab ID cannot represent an instance or owner InfiniteAmmo override.
                    if (!gun.InfiniteAmmo) hasFiniteAmmoGun = true;
                    if (gun.PickupObjectId <= 0) continue;
                    if (!items.Contains(gun.PickupObjectId)) items.Add(gun.PickupObjectId);
                }
                for (int i = 0; i < player.activeItems.Count; i++)
                    if (player.activeItems[i] != null && player.activeItems[i].PickupObjectId > 0
                        && !items.Contains(player.activeItems[i].PickupObjectId))
                        items.Add(player.activeItems[i].PickupObjectId);
                for (int i = 0; i < player.passiveItems.Count; i++)
                    if (player.passiveItems[i] != null && player.passiveItems[i].PickupObjectId > 0
                        && !items.Contains(player.passiveItems[i].PickupObjectId))
                        items.Add(player.passiveItems[i].PickupObjectId);
                if (items.Count == vitalsLocalState.selfEquipIds.Count)
                {
                    int index = 0;
                    while (index < items.Count && items[index] == vitalsLocalState.selfEquipIds[index]) index++;
                    if (index == items.Count) return vitalsLocalState.selfEquipCachedText;
                }
                StringBuilder text = new StringBuilder();
                for (int i = 0; i < items.Count; i++)
                {
                    if (text.Length > 0) text.Append(',');
                    text.Append(items[i].ToString(CultureInfo.InvariantCulture));
                }
                vitalsLocalState.selfEquipCachedText = text.ToString();
                vitalsLocalState.selfEquipIds.Clear();
                vitalsLocalState.selfEquipIds.AddRange(items);
                return vitalsLocalState.selfEquipCachedText;
            }
            catch (Exception) { return null; }
        }

        private static PlayerVitals ReadVitalsRecord(byte[] packet, int offset)
        {
            // 读侧同样先判容量：这条记录也来自网络上行/恢复文件，短缓冲必须返回"读不出来"，
            // 而不是把越界异常抛进收包循环（那会连累整个 handler）。
            if (packet == null || offset < 0 || offset + VitalsRecordSize > packet.Length) return null;
            int length = 0;
            while (length < VitalsEquipBytes && packet[offset + VitalsCoreSize + length] != 0) length++;
            return ReadVitalsCore(packet, offset, Encoding.UTF8.GetString(packet, offset + VitalsCoreSize, length));
        }

        private static PlayerVitals ReadRecoveryVitals(byte[] bytes, int offset, RecoveryPickupRefs refs)
        {
            PlayerVitals row = ReadVitalsRecord(bytes, offset);
            if (row != null) RecoveryRecordRefs.ReadEquipment(ref row.equipText, refs);
            return row;
        }

        private static string ReadRecoveryEquipmentText(BinaryReader reader, RecoveryInventory inventory, RecoveryPickupRefs refs)
        {
            return RecoveryRecordRefs.ReadEquipmentSuffix(reader, refs) ?? CardItemsText(RecoveryInventoryItems(inventory));
        }

        private static string ReadRecoveryEquipmentText(BinaryReader reader, RecoveryInventory inventory)
        {
            return reader.BaseStream.Position < reader.BaseStream.Length ? reader.ReadString()
                : CardItemsText(RecoveryInventoryItems(inventory));
        }

        private PlayerVitals ReadVitalsNetworkRecord(byte[] packet, int offset, int slot, PlayerVitals reuse = null)
        {
            if (packet == null || offset < 0 || offset + VitalsRecordSize > packet.Length) return null;
            VitalsEquipmentWire.Assembly cache;
            vitalsEquipment.TryGetValue(slot, out cache);
            VitalsEquipmentWire.Page page = VitalsEquipmentWire.Read(packet, offset + VitalsCoreSize, VitalsEquipmentWire.Size, cache);
            if (page == null) return null;
            PlayerVitals vitals = ReadVitalsCore(packet, offset, "", reuse);
            if (vitals == null) return null;
            vitals.equipmentRevision = page.revision;
            vitals.equipmentPage = page;
            return vitals;
        }

        private void ClearSlotVitalsEquipment(int slot)
        {
            vitalsEquipment.Remove(slot);
            recordedSlotEquipment[slot] = null;
        }

        private void AssembleVitalsEquipment(int slot, PlayerVitals incoming)
        {
            PlayerVitals previous;
            playerVitals.TryGetValue(slot, out previous);
            VitalsEquipmentWire.Assembly assembly;
            if (previous == null || !vitalsEquipment.TryGetValue(slot, out assembly))
                vitalsEquipment[slot] = assembly = new VitalsEquipmentWire.Assembly();
            string complete = incoming.equipmentPage.revision == 0 ? null : assembly.Add(incoming.equipmentPage, pickupWireMap);
            incoming.equipmentComplete = complete != null;
            incoming.equipText = complete ?? (previous == null ? "" : previous.equipText);
            if (complete == null) incoming.equipmentRevision = previous == null ? 0 : previous.equipmentRevision;
        }

        private static PlayerVitals ReadVitalsCore(byte[] packet, int offset, string equipText, PlayerVitals reuse = null)
        {
            PlayerVitals vitals = reuse ?? new PlayerVitals();
            vitals.equipText = equipText;
            vitals.flags = packet[offset + 1];
            // P5-1：偏移 2 是本端玩家的 Curse（见 WriteVitalsCore）。旧格式该字节为 0，
            // 读作 Curse 0，正是缺省语义，所以这一位不破坏向后兼容。
            vitals.curse = packet[offset + 2];
            // P5-25②：偏移 3 是本端玩家的 5 个 meter 状态位（见 `WriteVitalsCore`）。旧格式该字节
            // 为 0 ⇒ 读作"无状态"，正是缺省语义；保留位在这里同样被掩掉（读侧不比写侧宽松）。
            vitals.statusBits = MeterWire.Read(packet[offset + MeterWire.StatusOffsetInCore]);
            vitals.sequence = BitConverter.ToUInt32(packet, offset + 4);
            vitals.health = BitConverter.ToSingle(packet, offset + 8);
            vitals.maximum = BitConverter.ToSingle(packet, offset + 12);
            vitals.armor = BitConverter.ToSingle(packet, offset + 16);
            vitals.damageTaken = BitConverter.ToDouble(packet, offset + 20);
            vitals.armorLost = BitConverter.ToDouble(packet, offset + 28);
            vitals.deaths = BitConverter.ToInt32(packet, offset + 36);
            vitals.hitboxOffset = new Vector2(BitConverter.ToSingle(packet, offset + 40),
                BitConverter.ToSingle(packet, offset + 44));
            vitals.hitboxSize = new Vector2(BitConverter.ToSingle(packet, offset + 48),
                BitConverter.ToSingle(packet, offset + 52));
            int lifeFlags = vitals.flags & ~(2 | 32);
            if (vitals.sequence == 0 || (lifeFlags != 0 && lifeFlags != 1 && lifeFlags != 5
                && lifeFlags != 9 && lifeFlags != 13 && lifeFlags != 17 && lifeFlags != 21)
                || ((vitals.flags & 32) != 0 && (vitals.flags & 1) == 0)
                || !IsFinite(vitals.health) || vitals.health < 0f
                || !IsFinite(vitals.maximum) || vitals.maximum < vitals.health || vitals.maximum > 1000f
                || !IsFinite(vitals.armor) || vitals.armor < 0f || vitals.armor > 1000f
                || double.IsNaN(vitals.damageTaken) || vitals.damageTaken < 0d || vitals.damageTaken > 1e9d
                || double.IsNaN(vitals.armorLost) || vitals.armorLost < 0d || vitals.armorLost > 1e9d
                || vitals.deaths < 0 || !IsFinite(vitals.hitboxOffset.x) || !IsFinite(vitals.hitboxOffset.y)
                || vitals.hitboxOffset.sqrMagnitude > 100f || !IsFinite(vitals.hitboxSize.x)
                || !IsFinite(vitals.hitboxSize.y) || vitals.hitboxSize.x <= 0f || vitals.hitboxSize.y <= 0f
                || vitals.hitboxSize.x > 10f || vitals.hitboxSize.y > 10f) return null;
            vitals.lastPacket = Time.unscaledTime;
            return vitals;
        }

        // P5-1：每槽位的 Curse 权威表（宿主侧）。值来自各端随生命上报的字节（见 PlayerVitals.curse），
        // 本机那一槽（slot 0，或客户端的 mySlot）直接用本机原生 `GetTotalCurse()`。
        // `D34` 的 Mimic 判定用 `AverageCurse()`（四人均值），`D19` 保证它**只**用于 Mimic。
        private readonly Dictionary<int, byte> curseBySlot = new Dictionary<int, byte>();

        private void NotePlayerCurse(int slot, byte curse)
        {
            if (slot < 0 || slot > MaxPeers) return;
            byte previous;
            if (curseBySlot.TryGetValue(slot, out previous) && previous == curse) return;
            curseBySlot[slot] = curse;
            curseRevision++;
        }

        private long curseRevision;

        // 四人均值（D34）。只统计**当前在场**的槽位：一名玩家掉线不应把他先前的 Curse 永久留在
        // 均值里。空表时返回 0（等价于原版的"无 Curse"）。
        private static readonly List<int> curseSlotsScratch = new List<int>();

        private int AverageCurse()
        {
            int sum = 0, count = 0;
            curseSlotsScratch.Clear();
            foreach (KeyValuePair<int, byte> pair in curseBySlot)
            {
                if (!CoopSlotConnected(pair.Key)) continue;
                curseSlotsScratch.Add(pair.Key);
                sum += pair.Value;
                count++;
            }
            if (count == 0) return 0;
            // 四舍五入到最近整数：Curse 判定本身是整数概率表（0/1/3/5/7/9/10+ → 0/1/2/5/10/25/50%），
            // 用浮点均值再往下取整会让 3.5 这种中间值四端读到不同档位。
            return (int)Mathf.Round((float)sum / count);
        }

        private string DescribeCurseAuthority()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("c=[");
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot > 0) sb.Append(',');
                byte value;
                sb.Append(curseBySlot.TryGetValue(slot, out value)
                    ? (CoopSlotConnected(slot) ? value.ToString() : value + "*") : "-");
            }
            sb.Append("]:avg").Append(AverageCurse()).Append(":rev").Append(curseRevision);
            if (sb.Length < 0) return "";
            return sb.ToString();
        }

        partial void ObserveBossFlawlessVitals(int slot, PlayerVitals previous, PlayerVitals incoming);

        private void AcceptPlayerVitals(int slot, PlayerVitals incoming, Vector2? downAnchor = null, float ghostSpeed = 0f)
        {
            if (incoming == null || slot < 0 || slot > MaxPeers || settlementFinalized) return;
            PlayerVitals previous;
            if (playerVitals.TryGetValue(slot, out previous))
            {
                // Unchanged reports are heartbeats, not new stat events. Curse, meters and
                // equipment have separate update semantics; they do not certify life state.
                if (incoming.sequence == previous.sequence)
                {
                    if (incoming.flags == previous.flags && incoming.health == previous.health
                        && incoming.maximum == previous.maximum && incoming.armor == previous.armor
                        && incoming.damageTaken == previous.damageTaken && incoming.armorLost == previous.armorLost
                        && incoming.deaths == previous.deaths
                        && incoming.hitboxOffset.Equals(previous.hitboxOffset) && incoming.hitboxSize.Equals(previous.hitboxSize)
                        && incoming.lastPacket >= previous.lastPacket && incoming.lastPacket <= Time.unscaledTime)
                    {
                        NotePlayerCurse(slot, incoming.curse);
                        NotePlayerMeters(slot, incoming.statusBits);
                        previous.minorBlankCount = incoming.minorBlankCount;
                        previous.hasFiniteAmmoGun = incoming.hasFiniteAmmoGun;
                        previous.curseHundredths = incoming.curseHundredths;
                        previous.lastPacket = incoming.lastPacket;
                        if (incoming.equipmentComplete || !string.IsNullOrEmpty(incoming.equipText))
                        {
                            previous.equipText = incoming.equipText;
                            previous.equipmentRevision = incoming.equipmentRevision;
                            if (incoming.equipmentComplete || incoming.equipmentPage == null)
                                RecordPersonalSlotEquipmentText(slot, incoming.equipText);
                            PlayerRunStats equipmentStats = GetRunStats(slot);
                            if (equipmentStats.cardItemsText != incoming.equipText)
                            {
                                ApplyCardItemsText(equipmentStats, incoming.equipText);
                                equipmentStats.revision++;
                                combatProgress.RecordStatsChange();
                                combatProgress.MarkStatsBroadcastDirty();
                                localVitalsCheckpoint.RecordAcceptedChange();
                                vitalsBroadcastTimer = 0f;
                            }
                        }
                        if (downAnchor.HasValue && !CoopPastDuelActive())
                            ObserveCoopVitals(slot, incoming.deaths, (incoming.flags & 1) != 0, downAnchor, ghostSpeed);
            ObserveBossFlawlessVitals(slot, previous, incoming);
                    }
                    return;
                }
                if (unchecked((int)(incoming.sequence - previous.sequence)) <= 0) return;
                if (incoming.damageTaken < previous.damageTaken || incoming.armorLost < previous.armorLost
                    || incoming.deaths < previous.deaths) return;
            }
            NotePlayerCurse(slot, incoming.curse);
            NotePlayerMeters(slot, incoming.statusBits);
            PlayerRunStats stats = GetRunStats(slot);
            stats.damageTaken += incoming.damageTaken - (previous != null ? previous.damageTaken : 0d);
            // 这一端报上来的装备直接进这个槽位的记录：**它自己的背包只有它自己读得到**
            // （主机看远端是 ghost，不是一个真 `PlayerController`）。
            if ((incoming.equipmentComplete || !string.IsNullOrEmpty(incoming.equipText))
                && stats.cardItemsText != incoming.equipText)
                ApplyCardItemsText(stats, incoming.equipText);
            if (incoming.equipmentComplete || incoming.equipmentPage == null)
                RecordPersonalSlotEquipmentText(slot, incoming.equipText);
            stats.revision++;
            stats.deaths += incoming.deaths - (previous != null ? previous.deaths : 0);
            playerVitals[slot] = incoming;
            if (!CoopPastDuelActive())
                ObserveCoopVitals(slot, incoming.deaths, (incoming.flags & 1) != 0, downAnchor, ghostSpeed);
            ObserveBossFlawlessVitals(slot, previous, incoming);
            CoopLife life = GetCoopLife(slot);
            if (slot == heroSacrificeSlot && incoming.deaths == life.deaths && (incoming.flags & 16) != 0)
            {
                Vector2 position;
                if (TryCoopPosition(slot, out position)) Exploder.DoRadialKnockback(position, 50f, 5f);
                CommitCoopRevival(slot, incoming.deaths, -1, hostFloorCounter, CoopRevivalKind.HeroSacrifice);
                ApplyHeroSacrificePause();
                BroadcastCoopLife();
            }
            if ((incoming.flags & 1) == 0 && (life.revival == CoopRevivalKind.HeroSacrifice
                || life.revival == CoopRevivalKind.Chest || life.revival == CoopRevivalKind.ChestImmediate
                || life.revival == CoopRevivalKind.Boss))
            {
                life.revival = CoopRevivalKind.Ordinary;
                if (!LifeIsDown(life.phase)) SetLifePhase(life, LifePhaseAlive, LifeReasonRecovered);
                coopLifeReplication.RequestBroadcast();
            }
            combatProgress.RecordStatsChange();
            combatProgress.MarkStatsBroadcastDirty();
            localVitalsCheckpoint.RecordAcceptedChange();
            vitalsBroadcastTimer = 0f;
        }

        private void BroadcastPlayerVitals()
        {
            int pages = 1;
            foreach (KeyValuePair<int, PlayerVitals> entry in playerVitals)
                pages = Math.Max(pages, VitalsEquipmentWire.PageCount(vitalsLocalState.vitalsSendEquipment[entry.Key].Get(pickupWireMap, entry.Value.equipText)));
            for (int sent = 0; sent < Math.Min(VitalsPagesPerTick, pages); sent++)
            {
                int page = vitalsLocalState.vitalsSnapshotPage % pages;
                vitalsLocalState.vitalsSnapshotPage = (page + 1) % pages;
                byte[] packet = new byte[12 + playerVitals.Count * VitalsRecordSize];
                ProjectileWire.WriteUInt32(packet, 0, Magic);
                packet[4] = MsgVitalsSnapshot;
                packet[6] = (byte)playerVitals.Count;
                ProjectileWire.WriteUInt32(packet, 8, vitalsRevision);
                int index = 0;
                foreach (KeyValuePair<int, PlayerVitals> entry in playerVitals)
                {
                    PlayerVitals vitals = entry.Value;
                    int count = VitalsEquipmentWire.PageCount(vitalsLocalState.vitalsSendEquipment[entry.Key].Get(pickupWireMap, vitals.equipText));
                    WriteVitalsNetworkRecord(packet, 12 + index++ * VitalsRecordSize, entry.Key, vitals,
                        Math.Min(page, count - 1));
                }
                BroadcastWorldPacket(packet);
            }
        }

        private void HandleVitalsSnapshot(byte[] packet)
        {
            uint revision = BitConverter.ToUInt32(packet, 8);
            if (hasReceivedVitals && unchecked((int)(revision - receivedVitalsRevision)) < 0) return;
            Dictionary<int, PlayerVitals> incoming = vitalsSnapshotIncoming;
            int seenSlots = 0;
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = 12 + i * VitalsRecordSize;
                int slot = packet[offset];
                if (slot > MaxPeers || (seenSlots & (1 << slot)) != 0) return;
                PlayerVitals scratch;
                incoming.TryGetValue(slot, out scratch);
                PlayerVitals vitals = ReadVitalsNetworkRecord(packet, offset, slot, scratch);
                if (vitals == null) return;
                seenSlots |= 1 << slot;
                incoming[slot] = vitals;
            }
            hasReceivedVitals = true;
            receivedVitalsRevision = revision;
            for (int i = 0; i < packet[6]; i++)
            {
                int slot = packet[12 + i * VitalsRecordSize];
                PlayerVitals snapshot = incoming[slot];
                AssembleVitalsEquipment(slot, snapshot);
                if (snapshot.equipmentComplete) RecordPersonalSlotEquipmentText(slot, snapshot.equipText);
                PlayerVitals vitals;
                if (!playerVitals.TryGetValue(slot, out vitals)) playerVitals[slot] = vitals = new PlayerVitals();
                vitals.sequence = snapshot.sequence;
                vitals.flags = snapshot.flags;
                vitals.health = snapshot.health;
                vitals.maximum = snapshot.maximum;
                vitals.armor = snapshot.armor;
                vitals.damageTaken = snapshot.damageTaken;
                vitals.armorLost = snapshot.armorLost;
                vitals.deaths = snapshot.deaths;
                vitals.hitboxOffset = snapshot.hitboxOffset;
                vitals.hitboxSize = snapshot.hitboxSize;
                vitals.equipText = snapshot.equipText;
                vitals.equipmentRevision = snapshot.equipmentRevision;
                vitals.equipmentPage = snapshot.equipmentPage;
                vitals.equipmentComplete = snapshot.equipmentComplete;
                vitals.curse = snapshot.curse;
                vitals.statusBits = snapshot.statusBits;
                vitals.lastPacket = snapshot.lastPacket;
                // P5-25②：快照里的 meter 位与上报同源（同一条 `ReadVitalsCore`），所以客户端
                // 每槽位镜像也在这儿更新一次——他人视图的表现 tick 读的就是这张表。
                NotePlayerMeters(slot, vitals.statusBits);
            }
        }

        private void ResetVitalsSession()
        {
            playerVitals.Clear();
            vitalsSnapshotIncoming.Clear();
            vitalsEquipment.Clear();
            localVitalsCheckpoint.BeginFreshSnapshot();
            vitalsLocalState.selfEquipScratch.Clear();
            vitalsLocalState.selfEquipIds.Clear();
            vitalsLocalState.selfEquipCachedText = "";
            localVitalsCheckpoint.ResetSessionRevision();
            vitalsLocalState.vitalsReportPage = vitalsLocalState.vitalsSnapshotPage = 0;
            hasReceivedVitals = false;
            armorDropSequenceGate.ResetSeen();
            vitalsBroadcastTimer = 0f;
            localRecoveryVitals.RequestImmediateReport();
            pendingProjectileContacts.Clear();
            localProjectileContacts.Clear();
            // P5-6 / P5-25②：换层/新会话把属性镜像与 meter 表一起清掉（权威表在前一层的东西
            // 不该被当成这一层的状态）。
            curseBySlot.Clear();
            curseRevision++;
            ResetPlayerStatsSession();
            ResetMeterSession();
        }
    }
}
