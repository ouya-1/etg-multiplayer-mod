using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static bool ShadowSourcedKnockbackPrefix(KnockbackDoer __instance,
            ref ActiveKnockbackData __result)
        {
            if (shadowActionDepth == 0 && shadowEffectDepth == 0) return true;
            EtgMultiplayerPlugin plugin = Instance;
            AIActor actor = __instance != null ? __instance.aiActor : null;
            if (plugin != null && plugin.hosting && !plugin.IsClient && shadowEffectDepth > 0
                && actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead)
                return true;
            __result = null;
            return false;
        }

        private const byte MsgEnemyHit = 0x20;
        private const byte MsgEnemyHitAck = 0x21;
        private const byte MsgRunStats = 0x22;
        // R11（计划 14.3.1）：快照节奏、全量刷新周期、单条记录宽度与每包上限。
        private const float StatsSnapshotSeconds = 1f;
        private const int StatsFullRefreshEvery = 5;
        // R12（计划 14.3.2 参与者历史）：一条记录 = 36 字节统计 + 16 字节**参与者身份**。
        // 记录的归属是身份，`[0]` 的槽位只是显示位置：座位换了主人时旧记录搬进历史，
        // 新主人从零开始——统计不再跟着槽位走，所以谁都不会继承别人的数字。
        private const int StatsRecordSize = 56 + StatsSharesSize + StatsCardSize;
        // 自检：上面三段的起点必须正好铺满一条记录，多一段少一段都在这里暴露。
        // 整包必须放得进一个数据报：这是**硬**约束，不是风格问题。多一条记录、多一段卡片区
        // 都可能让结算包超预算而被静默拒收，所以在这里用编译期常量把它钉住。
        public const bool SettlementPacketFits = SettlementHeaderSize + 4 * StatsRecordSize
            <= WireProtocol.DatagramBudget - WireProtocol.EnvelopeSize;
        private const bool StatsLayoutOk = StatsSharesOffset == 56
            && StatsCardOffset == StatsSharesOffset + StatsSharesSize
            && StatsRecordSize == StatsCardOffset + StatsCardSize;
        private const int StatsIdentityOffset = 36;
        // R11（计划 14.3.7）：参战时长（秒）跟在 16 字节身份后面。权威端累计、接收端只显示，
        // 所以四个端的"参战时间"按构造就是同一个数。
        private const int StatsParticipationOffset = 52;
        // R11（计划 14.4 的房间/首领页签）：记录末尾是**按房间的份额**——每项 24 字节
        // （8 字节房间名哈希 + 4 字节伤害 float + 4 字节击杀 + 4 字节首领数 + 4 字节首领伤害）。
        // 房间名本身不上线：接收端只需要"同一个房间是同一格"，哈希足够，而且定长。
        private const int StatsShareSize = 24;
        private const int StatsMaxShares = 4;
        private const int StatsSharesSize = StatsMaxShares * StatsShareSize;
        // R11（用户 2026-09-18 的卡片式结算界面）：每张卡还要两样东西——本局装备的 pickup id
        // （2 字节一个，最多 24 个）和底部资源串（UTF-8，最多 32 字节）。两者都是定长区。
        private const int StatsMaxCardItems = 24;
        private const int StatsCardItemsSize = StatsMaxCardItems * 2;
        // 装备 id 串（"12,45,101"）单独一段，与资源串一样是定长区。
        // 36 字节而不是更大：结算包是"头 76 + 4 条记录"的**单包**，必须放进
        // `MaxInnerPayload`（1164）。记录 280 字节时整包 1196 > 1164，被信封闸门整包拒收，
        // 客户端永远收不到结算表（实测 `20260918-153857-205`：A 端已冻结、B/C/D 一直
        // `settlementFinalized=False` 直到超时）。268 字节时整包 1148，留出余量。
        // 24 件装备的 id 串在真实局里远不到 36 字节（实测每人 3~5 件）；
        // 真被截断时 `statsCardItemsTextTruncated` 会记一笔，不静默丢。
        private const int StatsCardItemsTextBytes = 36;
        private const int StatsCardResourceBytes = 32;
        private const int StatsCardSize = StatsCardItemsSize + StatsCardItemsTextBytes
            + StatsCardResourceBytes;
        // 三段并排放在记录里，**每一段的位置都从记录起点算**。以前是"从末尾往前数"，
        // 一旦有新的段加进来（本例：卡片段），往前数的那些就全部错位：份额会被当成垃圾读出来、
        // `ReadRunStatsRecord` 于是返回 null、接收端**整包丢弃**，表现得像"一条都没收到"
        // （实测 `20260918-142123-003`：客户端 `rs=pkt6:hwp6:disp6` 而 `app=try0`）。
        private const int StatsSharesOffset = 56;
        private const int StatsCardOffset = StatsSharesOffset + StatsSharesSize;
        private const int StatsMaxRecordsPerPacket = (WireProtocol.MaxInnerPayload - 12) / StatsRecordSize;
        private const byte StatsFlagFull = 1;
        private const byte StatsFlagDeparted = 1;
        private const byte StatsFlagRetired = 2;
        // 历史里保留多少条**已经不在场上**的记录。它和 4 个座位无关：一局里来过又走掉的
        // 参与者比座位多，>4 是正常情形，只是要有个上限免得包无限长。
        private const int StatsMaxHistoryRecords = 8;
        private readonly Dictionary<uint, PendingEnemyHit> pendingEnemyHits = new Dictionary<uint, PendingEnemyHit>(HitCapacity);
        private long pendingEnemyHitsDroppedNoSession;
        // 主机侧命中请求的可见账（收到多少、因为什么没落地）。见 `HandleEnemyHit` 里的注释。
        private long hostHitRequestsReceived, hostHitNoSuchEnemy, hostHitWrongFloor, hostHitActorGone;
        private string hostHitUnexplainedLast = "none";
        private sealed class CombatState
        {
            public float preHitHealth, postHitHealth;
            // 正在替客户端落地一发命中。这个窗口里的嵌套 `ApplyDamage`（就是落地本身）
            // 不能再被观察一次，否则记账归属会被内层覆盖。见 `NetworkDamagePrefix`。
            public bool landingRemoteHit;
            public long effectAttributedDamageEvents;
            public long worldUnknownDamageEvents;
            public long statsRetainedRecords, statsRetiredRecordsSent, statsRetiredRecordsApplied;
            // 只在“版本没前进、但离局标志翻转了”这条路径上计数：它是权威端状态压过本端累计
            // 版本号的证据（客户端上那一份读数就是靠这一条路才跟得上）。
            public long statsDepartureFlagUpdates;
            public readonly Dictionary<Guid, uint> statsLastSentEquipRevision = new Dictionary<Guid, uint>();
            public long hostHitsInlineOverflow;
            public readonly List<CollectedHitAck> hitReplies = new List<CollectedHitAck>(32);
            // 历史里**已经不在现役表**上的记录（座位被别的人接了，或者座位已经没了）。它们要跟着
            // 快照一起走，否则接收端只会看到 4 张椅子，历史里多出来的人就永远是本机的私事。
            public readonly List<PlayerRunStats> statsRetiredScratch = new List<PlayerRunStats>();
            // R11（计划 14.3.7）：参战时长只有**权威端**在算，客户端收到的就是权威端那一刻的数——四端
            // 因此按构造一致，客户端也不需要自己维护一套时钟。只在"这一拍这个人真的在场"时累加：
            // 座位没有活连接的那几拍不加（离场不算参战），所以一个中途离开再回来的人拿到的是**在场上
            // 的那部分时间**，而不是"从加入到现在的墙上时间"。
            public float participationTickUnscaled = -1f;
            public long statsParticipationTicks;
            public readonly List<int> statsSendScratch = new List<int>();
            public readonly List<PlayerRunStats> statsRecordScratch = new List<PlayerRunStats>();
            public int statsSnapshotTick;
            public int lastStatsSlots = -1;
            public int lastStatsHistory = -1;
            public readonly List<RoomLedgerShare> statsShareScratch = new List<RoomLedgerShare>();
        }

        private readonly CombatState combatState = new CombatState();
        private long hostHitEnemyDead, hostHitNoCollider, hostHitUnexplained;
        private readonly Dictionary<Peer, HitHistory> hitHistories = new Dictionary<Peer, HitHistory>();
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private bool? godModeOverride;
        private readonly CombatReplicationProgressCore combatProgress = new CombatReplicationProgressCore();
        private uint nextHitSequence { get { return combatProgress.HitSequence; } }
        private readonly CombatHitScopeCore combatHitScope = new CombatHitScopeCore();
        private int applyingHitSlot { get { return combatHitScope.HitSlot; } }
        private readonly string[] hitSourceBySlot = new string[MaxPeers + 1];
        // Attribution-only channel for native effects that must not lift the
        // settlement damage gate (Big Shotgun erasure).
        private readonly EtgMultiplayerEffectAttributionState effectAttributionState = new EtgMultiplayerEffectAttributionState();
        private int applyingEffectAttributionSlot { get { return effectAttributionState.CurrentSlot; } }

        private int BeginEffectAttributionScope(int slot)
        {
            return effectAttributionState.BeginScope(slot);
        }

        private void EndEffectAttributionScope(int previousSlot)
        {
            effectAttributionState.EndScope(previousSlot);
        }

        private void ResetEffectAttributionScope()
        {
            effectAttributionState.Reset();
        }

        [ThreadStatic] private static NativeCombatOwner nativeCombatOwner;
        private readonly Dictionary<HealthHaver, Guid> nativeCombatDeathOwners = new Dictionary<HealthHaver, Guid>();

        private sealed class NativeCombatOwner
        {
            public EtgMultiplayerPlugin plugin;
            public int slot, floor;
            public uint epoch;
            public Guid session, participant;
            public bool relayOnClient;
            public uint effectOrigin;
            public Guid effectIncarnation;
        }

        private int LocalCombatOwnerSlot(GameActor owner)
        {
            return owner is PlayerController && GameManager.HasInstance && owner == GameManager.Instance.PrimaryPlayer ? 0 : -1;
        }

        private NativeCombatOwner CaptureNativeCombatOwner(int slot, bool relayOnClient)
        {
            return new NativeCombatOwner { plugin = this, slot = slot, floor = IsClient ? myFloor : hostFloorCounter,
                session = wireSessionId, epoch = sessionEpoch,
                participant = slot > 0 ? ParticipantForSlot(slot) : Guid.Empty, relayOnClient = relayOnClient };
        }

        private int? NativeCombatOwnerSlot()
        {
            NativeCombatOwner owner = nativeCombatOwner;
            if (owner == null || owner.plugin != this) return null;
            if (owner.session != wireSessionId || owner.epoch != sessionEpoch || owner.floor != (IsClient ? myFloor : hostFloorCounter)
                || (owner.slot > 0 && (owner.participant == Guid.Empty || ParticipantForSlot(owner.slot) != owner.participant))) return -1;
            return owner.slot;
        }

        private int PinballOwnerSlot(SpeculativeRigidbody body, GameActor fallback)
        {
            Guid participant;
            if (!IsClient && body != null && body.healthHaver != null
                && nativeCombatDeathOwners.TryGetValue(body.healthHaver, out participant))
            {
                for (int slot = 0; slot <= MaxPeers; slot++)
                    if (ParticipantForSlot(slot) == participant) return slot;
                return -1;
            }
            return LocalCombatOwnerSlot(fallback);
        }

        private static NativeCombatOwner EnterNativeCombatOwner(GameActor owner, bool relayOnClient)
        {
            NativeCombatOwner previous = nativeCombatOwner;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted)
                nativeCombatOwner = plugin.CaptureNativeCombatOwner(plugin.LocalCombatOwnerSlot(owner), relayOnClient);
            return previous;
        }

        private static void InstallNativeCombatOwnerHooks(Harmony harmony)
        {
            HarmonyMethod dawnDamage = new HarmonyMethod(typeof(DawnCombatOwnerPatch), "Transpiler");
            harmony.Patch(AccessTools.Method(typeof(HammerOfDawnController), "Start"), transpiler: dawnDamage);
            harmony.Patch(AccessTools.Method(typeof(HammerOfDawnController), "Update"), transpiler: dawnDamage);
            harmony.Patch(AccessTools.Method(typeof(Gun), "DealSwordDamageToEnemy"),
                prefix: new HarmonyMethod(typeof(SwordCombatOwnerPatch), "Prefix"),
                finalizer: new HarmonyMethod(typeof(SwordCombatOwnerPatch), "Finalizer"));
            DirectItemDamage.Install(harmony, typeof(HeroSwordItem));
            DirectItemDamage.Install(harmony, typeof(KatanaItem));
            HarmonyMethod pinballFinalizer = new HarmonyMethod(typeof(PinballCombatOwnerPatch), "Finalizer");
            harmony.Patch(AccessTools.Method(typeof(BilliardsStickItem), "HandleHitEnemyHitEnemy"),
                prefix: new HarmonyMethod(typeof(PinballCombatOwnerPatch), "BilliardsPrefix"), finalizer: pinballFinalizer);
            harmony.Patch(AccessTools.Method(typeof(KilledEnemiesBecomeProjectileModifier), "HandleHitEnemyHitEnemy"),
                prefix: new HarmonyMethod(typeof(PinballCombatOwnerPatch), "ProjectilePrefix"), finalizer: pinballFinalizer);
            HarmonyMethod orbitalFinalizer = new HarmonyMethod(typeof(OrbitalCombatOwnerPatch), "Finalizer");
            harmony.Patch(AccessTools.Method(typeof(PlayerOrbital), "HandleRigidbodyCollision"),
                prefix: new HarmonyMethod(typeof(OrbitalCombatOwnerPatch), "Prefix"), finalizer: orbitalFinalizer);
            harmony.Patch(AccessTools.Method(typeof(PlayerOrbital), "HandleTriggerCollisionExplosion"),
                prefix: new HarmonyMethod(typeof(OrbitalCombatOwnerPatch), "Prefix"), finalizer: orbitalFinalizer);
            HarmonyMethod delayedPrefix = new HarmonyMethod(typeof(DelayedCombatOwnerPatch), "Prefix");
            HarmonyMethod delayedFinalizer = new HarmonyMethod(typeof(DelayedCombatOwnerPatch), "Finalizer");
            HarmonyMethod wrap = new HarmonyMethod(typeof(DelayedCombatOwnerPatch), "Wrap");
            harmony.Patch(AccessTools.Method(typeof(DelayedExplosiveBuff), "Initialize"),
                prefix: delayedPrefix, finalizer: delayedFinalizer);
            harmony.Patch(AccessTools.Method(typeof(DelayedExplosiveBuff), "ApplyModification"), postfix: wrap);
            harmony.Patch(AccessTools.Method(typeof(TetrisBuff), "Initialize"),
                prefix: delayedPrefix, finalizer: delayedFinalizer);
            harmony.Patch(AccessTools.Method(typeof(TetrisBuff), "ApplyModification"), postfix: wrap);
            harmony.Patch(AccessTools.Method(typeof(HealthModificationBuff), "Initialize"),
                prefix: delayedPrefix, finalizer: delayedFinalizer);
            harmony.Patch(AccessTools.Method(typeof(HealthModificationBuff), "ApplyModification"), postfix: wrap);
            harmony.Patch(AccessTools.Method(typeof(ThreeWishesBuff), "AddSelfToTarget"),
                prefix: new HarmonyMethod(typeof(DelayedCombatOwnerPatch), "SelfPrefix"), finalizer: delayedFinalizer);
            harmony.Patch(AccessTools.Method(typeof(ThreeWishesBuff), "DelayedDamage"), postfix: wrap);
            HarmonyMethod buffRecord = new HarmonyMethod(typeof(DelayedCombatOwnerPatch), "RecordBuffOwnerPostfix");
            HarmonyMethod buffEnter = new HarmonyMethod(typeof(DelayedCombatOwnerPatch), "EnterBuffOwnerPrefix");
            HarmonyMethod buffForget = new HarmonyMethod(typeof(DelayedCombatOwnerPatch), "ForgetBuffOwnerPostfix");
            harmony.Patch(AccessTools.Method(typeof(StrafeBleedBuff), "Initialize"), postfix: buffRecord);
            harmony.Patch(AccessTools.Method(typeof(StrafeBleedBuff), "DoEffect"), prefix: buffEnter, finalizer: delayedFinalizer);
            harmony.Patch(AccessTools.Method(typeof(StrafeBleedBuff), "OnDestroy"), finalizer: buffForget);
            harmony.Patch(AccessTools.Method(typeof(StickyGrenadeBuff), "Initialize"), postfix: buffRecord);
            harmony.Patch(AccessTools.Method(typeof(StickyGrenadeBuff), "DoEffect"), prefix: buffEnter, finalizer: delayedFinalizer);
            harmony.Patch(AccessTools.Method(typeof(StickyGrenadeBuff), "OnDestroy"), finalizer: buffForget);
            harmony.Patch(AccessTools.Method(typeof(Exploder), "HandleExplosion"), postfix: wrap);
        }

        // Only wrap actual ApplyDamage call sites, not an entire skill, its explosions or
        // its coroutine lifetime. Native builds may move these calls to iterator callbacks.
        private static class DirectItemDamage
        {
            private static readonly MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage",
                new Type[] { typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                    typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });

            internal static void Install(Harmony harmony, Type item)
            {
                PatchCalls(harmony, item);
                foreach (Type nested in item.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                    PatchCalls(harmony, nested);
            }

            private static void PatchCalls(Harmony harmony, Type type)
            {
                foreach (MethodInfo method in AccessTools.GetDeclaredMethods(type))
                {
                    if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
                    foreach (CodeInstruction instruction in PatchProcessor.GetOriginalInstructions(method))
                    {
                        if (!instruction.Calls(damage)) continue;
                        harmony.Patch(method, transpiler: new HarmonyMethod(typeof(DirectItemDamage), "Transpiler"));
                        break;
                    }
                }
            }

            internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> original,
                MethodBase __originalMethod)
            {
                // Prefer a native user argument. Otherwise use this exact item or its captured
                // owner, never the current player as a default for an unknown callback.
                int index = -1;
                foreach (ParameterInfo parameter in __originalMethod.GetParameters())
                    if (parameter.ParameterType == typeof(PlayerController))
                    {
                        index = parameter.Position + (__originalMethod.IsStatic ? 0 : 1);
                        break;
                    }
                FieldInfo captured = null;
                if (index < 0 && !__originalMethod.IsStatic)
                {
                    Type type = __originalMethod.DeclaringType;
                    if (typeof(PlayerItem).IsAssignableFrom(type)) index = 0;
                    else
                    {
                        foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                        {
                            if (field.FieldType == typeof(PlayerController)) { captured = field; break; }
                            if (field.FieldType == typeof(HeroSwordItem) || field.FieldType == typeof(KatanaItem)) captured = field;
                        }
                        if (captured != null) index = 0;
                    }
                }
                foreach (CodeInstruction instruction in original)
                {
                    if (index < 0 || !instruction.Calls(damage)) { yield return instruction; continue; }
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg, (short)index);
                    load.labels.AddRange(instruction.labels);
                    load.blocks.AddRange(instruction.blocks);
                    yield return load;
                    if (captured != null) yield return new CodeInstruction(OpCodes.Ldfld, captured);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(DirectItemDamage), "Apply"));
                }
            }

            internal static void Apply(HealthHaver health, float amount, Vector2 direction, string source,
                CoreDamageTypes types, DamageCategory category, bool ignoreFrames, PixelCollider collider,
                bool ignoreCaps, object sourceOwner)
            {
                PlayerItem item = sourceOwner as PlayerItem;
                PlayerController owner = item != null ? item.LastOwner : sourceOwner as PlayerController;
                NativeCombatOwner previous = EnterNativeCombatOwner(owner, true);
                try { health.ApplyDamage(amount, direction, source, types, category, ignoreFrames, collider, ignoreCaps); }
                finally { nativeCombatOwner = previous; }
            }
        }

        private NativeCombatOwner dawnOwner;

        private static class DawnCombatOwnerPatch
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                MethodInfo radial = AccessTools.Method(typeof(Exploder), "DoRadialDamage");
                foreach (CodeInstruction instruction in instructions)
                {
                    if (!instruction.Calls(radial)) { yield return instruction; continue; }
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction);
                    yield return new CodeInstruction(OpCodes.Ldfld, HammerOwnerField);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldfld, HammerProjectileField);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(DawnCombatOwnerPatch), "Apply"));
                }
            }

            private static void Apply(float damage, Vector3 position, float radius, bool players, bool enemies,
                bool ignoreCaps, VFXPool hitVfx, PlayerController owner, Projectile projectile)
            {
                NativeCombatOwner previous = nativeCombatOwner;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.hosting && plugin.sessionStarted && projectile != null
                    && plugin.LocalCombatOwnerSlot(owner) == 0 && !IsShadowProjectile(projectile))
                {
                    NativeCombatOwner cached = plugin.dawnOwner;
                    if (cached == null || cached.floor != plugin.hostFloorCounter || cached.session != plugin.wireSessionId
                        || cached.epoch != plugin.sessionEpoch) plugin.dawnOwner = plugin.CaptureNativeCombatOwner(0, false);
                    nativeCombatOwner = plugin.dawnOwner;
                }
                try { Exploder.DoRadialDamage(damage, position, radius, players, enemies, ignoreCaps, hitVfx); }
                finally { nativeCombatOwner = previous; }
            }
        }

        private static class SwordCombatOwnerPatch
        {
            private static void Prefix(Gun __instance, out NativeCombatOwner __state)
            { __state = EnterNativeCombatOwner(__instance.CurrentOwner, false); }

            private static void Finalizer(NativeCombatOwner __state) { nativeCombatOwner = __state; }
        }

        // 539: the true branch Instantiates directly (no bank or SpawnManager) and
        // only then assigns the dead actor's sprite. Observe exactly that instance,
        // never an arbitrary ownerless projectile found by a scene scan.
        private static class CorpseConversion
        {
            internal static bool Prefix(KilledEnemiesBecomeProjectileModifier __instance,
                SpeculativeRigidbody __1, bool __2)
            {
                return !__2 || !__instance.CompletelyBecomeProjectile || __1 == null || __1.sprite == null
                    || Instance == null || !Instance.sessionStarted || !Instance.IsClient;
            }

            internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                FieldInfo rotate = AccessTools.Field(typeof(Projectile), "shouldRotate");
                if (rotate == null) throw new MissingFieldException("Projectile.shouldRotate");
                List<CodeInstruction> code = new List<CodeInstruction>(instructions);
                int stores = 0, index = -1;
                for (int i = 0; i < code.Count; i++)
                {
                    CodeInstruction instruction = code[i];
                    if (instruction.opcode == OpCodes.Stfld && rotate.Equals(instruction.operand))
                    { stores++; index = i; }
                }
                if (stores != 1) throw new InvalidOperationException("Expected one corpse shouldRotate store, found " + stores);
                MethodInfo finish = AccessTools.Method(typeof(CorpseConversion), "Finish");
                if (finish == null) throw new MissingMethodException("CorpseConversion.Finish");

                // Native stack: [converted projectile, true], after SetSprite.
                // Keep labels on the replacement and never rewrite a partial match.
                code[index].opcode = OpCodes.Ldarg_2;
                code[index].operand = null;
                code.Insert(index + 1, new CodeInstruction(OpCodes.Call, finish));
                return code;
            }

            internal static void Finish(Projectile shot, bool rotate, SpeculativeRigidbody victim)
            {
                shot.shouldRotate = rotate;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.hosting && !plugin.IsClient && plugin.sessionStarted)
                    plugin.CaptureCorpseProjectile(shot, victim);
            }
        }

        private static KilledEnemiesBecomeProjectileModifier FullStarModifier()
        {
            Gun gun = PickupObjectDatabase.GetById(PunchoutGunId) as Gun;
            PunchoutGunController controller = gun != null ? gun.GetComponent<PunchoutGunController>() : null;
            Projectile full = controller != null ? controller.OverrideProjectile : null;
            KilledEnemiesBecomeProjectileModifier modifier = full != null
                ? full.GetComponent<KilledEnemiesBecomeProjectileModifier>() : null;
            return modifier != null && modifier.CompletelyBecomeProjectile && modifier.BaseProjectile != null
                ? modifier : null;
        }

        // A remote hit arrives as damage, not as a simulating source projectile.
        // Only relay an installed native conversion callback on the exact victim.
        private static class CorpseHit
        {
            [ThreadStatic] private static HealthHaver target;

            internal static void Prefix(Projectile __instance, SpeculativeRigidbody __0, out HealthHaver __state)
            {
                __state = target;
                target = null;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                    || __0 == null || __0.aiActor == null || __0.sprite == null || __instance.OnHitEnemy == null
                    || plugin.LocalCombatOwnerSlot(__instance.Owner) != 0 || plugin.PlayerShotTrackedByWorld(__instance)) return;
                KilledEnemiesBecomeProjectileModifier modifier = __instance.GetComponent<KilledEnemiesBecomeProjectileModifier>();
                if (modifier == null || !modifier.CompletelyBecomeProjectile || modifier.BaseProjectile == null) return;
                foreach (Delegate callback in __instance.OnHitEnemy.GetInvocationList())
                    if (callback.Target == (object)modifier && callback.Method.Name == "HandleHitEnemy")
                    { target = __0.healthHaver; break; }
            }

            internal static bool Matches(HealthHaver health) { return target != null && target == health; }
            internal static void Finalizer(HealthHaver __state) { target = __state; }
        }

        // Mirror just the true native branch for an accepted remote lethal hit.
        // No client-supplied prefab, sprite, damage or owner for the second shot.
        private void ConvertRemoteCorpse(HealthHaver health, float before, Vector2 direction)
        {
            try
            {
                if (!hosting || IsClient || !sessionStarted || before <= 0f || health == null || !health.IsDead
                    || health.IsBoss || health.aiActor == null || !health.aiActor.IsNormalEnemy) return;
                AIActor actor = health.aiActor;
                SpeculativeRigidbody victim = actor.specRigidbody;
                if (victim == null || victim.sprite == null) return;
                tk2dSpriteCollectionData collection = victim.sprite.Collection;
                int spriteId = victim.sprite.spriteId;
                if (spriteId < 0 || spriteId > ushort.MaxValue || !HasValidCorpseSpriteFrame(collection, spriteId)
                    || CorpseCollectionKey(collection) == 0) return;
                KilledEnemiesBecomeProjectileModifier modifier = FullStarModifier();
                if (modifier == null || modifier.BaseProjectile == null || modifier.BaseProjectile.gameObject == null) return;
                Vector3 position = actor.transform.position;
                GameObject clone = UnityEngine.Object.Instantiate(modifier.BaseProjectile.gameObject,
                    position, Quaternion.Euler(0f, 0f, direction.ToAngle()));
                if (clone == null) return;
                Projectile shot = null;
                try
                {
                    shot = clone.GetComponent<Projectile>();
                    if (shot == null || shot.sprite == null) return;
                    shot.sprite.SetSprite(collection, spriteId);
                    shot.shouldRotate = true;
                    if (shot.sprite.Collection != collection || shot.sprite.spriteId != spriteId
                        || !CaptureCorpseProjectile(shot, victim)) return;

                    // Erasure destroys the whole actor, including ExplodeOnDeath.
                    // Commit only after the new shot has a live network identity.
                    bool wasEnabled = victim.enabled;
                    bool wasStealthDeath = actor.StealthDeath;
                    try
                    {
                        victim.enabled = false;
                        actor.EraseFromExistence();
                    }
                    catch
                    {
                        if (actor != null) actor.StealthDeath = wasStealthDeath;
                        if (victim != null) victim.enabled = wasEnabled;
                        throw;
                    }
                    clone = null;
                }
                finally
                {
                    if (clone != null) DiscardCorpseProjectile(clone, shot);
                }
            }
            catch (Exception ex)
            {
                LogBoth("ConvertRemoteCorpse failed: " + ex.Message);
            }
        }

        private static class PinballCombatOwnerPatch
        {
            private static void BilliardsPrefix(BilliardsStickItem __instance, SpeculativeRigidbody __0, out NativeCombatOwner __state)
            { __state = Enter(__0, __instance != null ? __instance.Owner : null); }

            private static void ProjectilePrefix(KilledEnemiesBecomeProjectileModifier __instance, SpeculativeRigidbody __0,
                out NativeCombatOwner __state)
            {
                Projectile projectile = __instance != null ? __instance.projectile : null;
                __state = Enter(__0, projectile != null ? projectile.Owner : null);
            }

            private static NativeCombatOwner Enter(SpeculativeRigidbody body, GameActor fallback)
            {
                NativeCombatOwner previous = nativeCombatOwner;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.sessionStarted)
                    nativeCombatOwner = plugin.CaptureNativeCombatOwner(plugin.PinballOwnerSlot(body, fallback), true);
                return previous;
            }

            private static void Finalizer(NativeCombatOwner __state) { nativeCombatOwner = __state; }
        }

        private static class OrbitalCombatOwnerPatch
        {
            private static void Prefix(PlayerOrbital __instance, out NativeCombatOwner __state)
            { __state = EnterNativeCombatOwner(__instance.Owner, false); }

            private static void Finalizer(NativeCombatOwner __state) { nativeCombatOwner = __state; }
        }

        private static class DelayedCombatOwnerPatch
        {
            private static void Prefix(AppliedEffectBase __0, out NativeCombatOwner __state)
            {
                __state = nativeCombatOwner;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted) return;
                Projectile source = __0 != null ? __0.GetComponent<Projectile>() : null;
                GameActor owner = source != null ? source.Owner : null;
                int slot = owner != null ? plugin.LocalCombatOwnerSlot(owner)
                    : plugin.NativeCombatOwnerSlot() ?? (plugin.applyingHitSlot >= 0 ? plugin.applyingHitSlot
                        : plugin.applyingEffectAttributionSlot >= 0 ? plugin.applyingEffectAttributionSlot : plugin.applyingEffectSlot);
                nativeCombatOwner = plugin.CaptureNativeCombatOwner(slot, true);
            }

            private static readonly Dictionary<AppliedEffectBase, int> recordedBuffOwners =
                new Dictionary<AppliedEffectBase, int>();

            private static void SelfPrefix(AppliedEffectBase __instance, out NativeCombatOwner __state)
            {
                __state = nativeCombatOwner;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted) return;
                Projectile source = __instance != null ? __instance.GetComponent<Projectile>() : null;
                GameActor owner = source != null ? source.Owner : null;
                int slot = owner != null ? plugin.LocalCombatOwnerSlot(owner)
                    : plugin.NativeCombatOwnerSlot() ?? (plugin.applyingHitSlot >= 0 ? plugin.applyingHitSlot
                        : plugin.applyingEffectAttributionSlot >= 0 ? plugin.applyingEffectAttributionSlot : plugin.applyingEffectSlot);
                nativeCombatOwner = plugin.CaptureNativeCombatOwner(slot, true);
            }

            internal static void ClearRecordedBuffOwners()
            {
                recordedBuffOwners.Clear();
            }

            private static void RecordBuffOwnerPostfix(AppliedEffectBase __instance, AppliedEffectBase __0)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted || __instance == null) return;
                Projectile source = __0 != null ? __0.GetComponent<Projectile>() : null;
                GameActor owner = source != null ? source.Owner : null;
                int slot = owner != null ? plugin.LocalCombatOwnerSlot(owner)
                    : plugin.NativeCombatOwnerSlot() ?? (plugin.applyingHitSlot >= 0 ? plugin.applyingHitSlot
                        : plugin.applyingEffectAttributionSlot >= 0 ? plugin.applyingEffectAttributionSlot : plugin.applyingEffectSlot);
                if (slot >= 0) recordedBuffOwners[__instance] = slot;
            }

            private static void EnterBuffOwnerPrefix(AppliedEffectBase __instance, out NativeCombatOwner __state)
            {
                __state = nativeCombatOwner;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted || __instance == null) return;
                int slot;
                if (recordedBuffOwners.TryGetValue(__instance, out slot))
                    nativeCombatOwner = plugin.CaptureNativeCombatOwner(slot, true);
            }

            private static void ForgetBuffOwnerPostfix(AppliedEffectBase __instance)
            {
                if (__instance != null) recordedBuffOwners.Remove(__instance);
            }

            private static void Finalizer(NativeCombatOwner __state) { nativeCombatOwner = __state; }

            private static void Wrap(ref IEnumerator __result)
            {
                if (__result == null) return;
                NativeCombatOwner owner = nativeCombatOwner;
                EtgMultiplayerPlugin plugin = Instance;
                // HandleExplosion yields before applying damage. Only inherit the current
                // activation when the native call chain has no more specific owner.
                if (owner == null && plugin != null && plugin.hosting && !plugin.IsClient
                    && plugin.sessionStarted && plugin.applyingEffectSlot > 0)
                {
                    owner = plugin.CaptureNativeCombatOwner(plugin.applyingEffectSlot, false);
                    Peer peer;
                    if (plugin.TryPeerBySlot(owner.slot, out peer) && peer.originBinding != 0
                        && peer.incarnationId != Guid.Empty)
                    {
                        owner.effectOrigin = peer.originBinding;
                        owner.effectIncarnation = peer.incarnationId;
                    }
                    else owner.slot = -1;
                }
                if (owner != null)
                    __result = new ScopedNativeIterator<NativeCombatOwner>(__result, owner,
                        delegate { return nativeCombatOwner; }, delegate(NativeCombatOwner value) {
                            // A retired owner stays unknown, never a fallback to a newer activation.
                            Peer peer;
                            if (value != null && value.effectOrigin != 0 && value.slot > 0
                                && (!value.plugin.TryPeerBySlot(value.slot, out peer)
                                    || peer.participantId != value.participant || peer.originBinding != value.effectOrigin
                                    || peer.incarnationId != value.effectIncarnation))
                                value.slot = -1;
                            nativeCombatOwner = value;
                        }, null);
            }
        }
        // 权威端最近一次伤害记账的归属（见 `NetworkDamagePostfix`）。
        private int hostAttributionSlot = -1;
        private double hostAttributionTotal;
        private string hostAttributionLast = "none";
        private long damagePostfixCalls, damagePostfixNoState, damagePostfixZeroApplied;
        private string damagePostfixLastSeen = "none";
        // R11（计划 14.1）：权威端正在替哪个参与者跑效果，以及那段因果是什么。它只在
        // `ExecuteAuthoritativeActiveProfile` 的同步执行期间有效（try/finally 复位），
        // 所以它描述的是"这一笔伤害确实由这个参与者的这次激活引起"，而不是时间窗口里的猜测。
        private int applyingEffectSlot { get { return combatHitScope.EffectSlot; } }
        // 显式因果归到参与者账上的伤害（与窗口启发式分开计数，便于逐端对照）。
        private double effectAttributedDamage;
        // 归属不到的伤害：world/unknown。计划 14.2 的恒等式把它算在左边第二项，
        // 因此它必须是**独立可读**的量，而不是"没人记账所以看起来不存在"。
        private double worldUnknownDamage;
        // R11（计划 14.3.1）：快照的带宽与内容要能实测——"目标约 1Hz、不每次 hit 广播全榜"这条
        // 只有在字节数被记下来之后才算做到，所以发送/接收两侧都记。
        private long statsSnapshotsSent, statsSnapshotBytes, statsRecordsSent, statsFullSnapshots;
        private long statsBroadcasts, statsChangedRecordsLast, statsChangedRecordsMax;
        // 客户端落地诊断：收到多少条、被哪一关挡掉。判据读的就是客户端表里的数字，
        // 所以"收到但没落地"必须能一眼看出来（实测 `20260918-141635-053`：主机 `bc/sent` 都在涨，
        // 客户端判据仍读 0）。
        private long statsApplyAttempts, statsApplyNull;
        private long runStatsPacketsReceived, runStatsPacketsAfterFinal;
        private long statsApplyStale;
        private string statsApplyLast = "none";
        private long statsRecordsApplied, statsRecordsStale, statsSnapshotsReceived;
        // R12（计划 14.3.2）：参与者历史。现役表按槽位放当前这张椅子上的人，历史按**身份**留
        // 每一个来过的人（含已经离局的），所以"这一局谁打了多少"不随座位易主而改变。
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, Guid> statsSlotOwners = new Dictionary<int, Guid>();
        private long statsInheritanceBlocked, statsIdentitiesSent, statsIdentitiesApplied;
        private uint statsRevision { get { return combatProgress.StatsRevision; } }
        private uint receivedStatsRevision;
        private bool hasReceivedStats;

        private long enemyHitsReported;
        private long enemyHitsApplied;
        // R12（计划 14.3.3）：会话内单调 tick（每帧 +1，只在一局里递增），冻结结算把它记成
        // `freezeTick`；`appliedHitOrdinal` 是权威端**真正应用过**的命中数（内联与延后都算），
        // 冻结时作为 `commitCut`：它之后被接纳的命中不在这一份冻结表里。
        private uint sessionTick;
        private long appliedHitOrdinal;
        // Fair budget scheduling for host-side hit application (plan B2, section
        // 7.1/7.2): the native ApplyDamage call is the expensive part of a hit
        // request, and four players firing into a full room deliver a burst of
        // them in one frame (2x-load run measured receive p99 4.75ms with the
        // budget already spent).  Validated requests are therefore queued and
        // applied a bounded number per frame; dedup already happened, so a
        // request is still applied exactly once, just no longer all at once.
        private const int HostHitsPerFrameInline = 8;
        private const int HostHitsPerFrameDrain = 4;
        private const int HostHitQueueCapacity = 1024;
        // Plan 7.1/7.2: pending reliable work is capped per connection as well
        // as in total, and the drain rotates between connections, so one client
        // firing into a full room cannot push another client's hits behind its
        // own backlog.
        private const int HostHitQueueCapacityPerConnection = 256;
        private readonly List<DeferredHostHitQueue> deferredHostHitQueues = new List<DeferredHostHitQueue>();
        private int deferredHostHitCount;
        private int deferredHostHitCursor;
        private long hostHitsQueueRejected;
        private long hostHitsDeferred;
        private long hostHitsAppliedDeferred;
        private long hostHitsQueueMax;

        private sealed class DeferredHostHitQueue
        {
            public Peer connection;
            public readonly Queue<DeferredHostHit> hits = new Queue<DeferredHostHit>();
        }

        private DeferredHostHitQueue DeferredHitQueueFor(Peer connection)
        {
            for (int i = 0; i < deferredHostHitQueues.Count; i++)
                if (deferredHostHitQueues[i].connection == connection) return deferredHostHitQueues[i];
            DeferredHostHitQueue queue = new DeferredHostHitQueue();
            queue.connection = connection;
            deferredHostHitQueues.Add(queue);
            return queue;
        }

        // One hit from the connection whose turn it is; empty queues leave the
        // rotation immediately so an idle connection never costs a slot.
        private bool DequeueFairHit(out DeferredHostHit hit)
        {
            int scanned = 0;
            int total = deferredHostHitQueues.Count;
            while (deferredHostHitQueues.Count > 0 && scanned <= total)
            {
                if (deferredHostHitCursor >= deferredHostHitQueues.Count) deferredHostHitCursor = 0;
                DeferredHostHitQueue queue = deferredHostHitQueues[deferredHostHitCursor];
                if (queue.hits.Count > 0)
                {
                    hit = queue.hits.Dequeue();
                    deferredHostHitCount--;
                    deferredHostHitCursor++;
                    if (deferredHostHitCursor >= deferredHostHitQueues.Count) deferredHostHitCursor = 0;
                    return true;
                }
                deferredHostHitQueues.RemoveAt(deferredHostHitCursor);
                if (deferredHostHitCursor >= deferredHostHitQueues.Count) deferredHostHitCursor = 0;
                scanned++;
            }
            hit = default(DeferredHostHit);
            return false;
        }

        private struct DeferredHostHit
        {
            public uint sequence;
            public int id;
            public ushort colliderIndex;
            public byte flags;
            public float damage;
            public Vector2 direction;
            public float swordForce;
            public string[] devolverTargets;
            public FreezeHitAction[] freezeActions;
            public int damageTypes;
            public bool glitter;
            public bool corpse;
            public DamageCategory category;
            public PeerHandle source;
            public Peer connection;
            // Queue-entry time, so the deferred application reports its own
            // received->applied latency (review P1-06).
            public float receivedAt;
        }

        private const int HitCapacity = 512;
        private const int MaxHitAckRecords = EnemyHitBatchAckWire.MaxRecords;
        private const int MaxHitAckDepth = 32;

        // One native collision spans HandleDamage, then HandleHitEffectsEnemy.
        // Bind the published ticket here, never the most recent hit on that enemy.
        private sealed class SharkHitBinding
        {
            public int projectileId, enemyId;
            public HitTicket ticket;
        }
        [ThreadStatic] private static SharkHitBinding currentSharkHit;

        // Main-thread ownership. A slot owns both sizes permanently; its selected
        // packet is never lent to transport or an effect serializer.
        internal sealed class PendingEnemyHit
        {
            public readonly int poolIndex;
            public readonly byte[] payload32, payload36, envelope68, envelope72;
            public uint sequence, origin;
            public ulong lease, generation;
            public bool live, held, punchoutObserved;
            public int initialIndex = -1;
            public PendingEnemyHit previousRetry, nextRetry;
            public Guid session;
            public PeerHandle peer;
            public byte slot;
            public byte[] packet;
            public uint epoch;
            public int floor;
            public float nextSend;
            public float retryInterval;
            public float expires;
            public PunchoutGunController punchoutController;
            // Nested callbacks can evict this sequence from both ACK rings before removal.
            public bool lifeOrbObserved;
            public bool confirmedCallbacksObserved;
            public bool anyDamageObserved;
            public Action<byte[]> confirmSharkImpact;
            internal KillSynergyCollision killSynergy;
            internal bool bossHit;
            internal int heldGun, scopedGun;
            internal byte hitFlags;

            public PendingEnemyHit(int index)
            {
                poolIndex = index;
                if (index < 0) return;
                payload32 = new byte[32];
                payload36 = new byte[36];
                envelope68 = new byte[68];
                envelope72 = new byte[72];
            }
        }

        private sealed class HitSlotPool
        {
            public readonly PendingEnemyHit[] slots = new PendingEnemyHit[HitCapacity];
            public readonly int[] free = new int[HitCapacity];
            public int count = HitCapacity;

            public HitSlotPool()
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    free[i] = i;
                    slots[i] = new PendingEnemyHit(i);
                }
            }
        }

        internal struct HitTicket
        {
            public readonly uint sequence;
            public readonly ulong generation, lease;
            public readonly PendingEnemyHit owner;

            // A missing key at dispatch stays missing even if a prefix enqueues it.
            public HitTicket(uint missing)
            {
                sequence = missing;
                owner = null;
                generation = lease = 0;
            }

            public HitTicket(PendingEnemyHit hit)
            {
                sequence = hit.sequence;
                generation = hit.generation;
                lease = hit.lease;
                owner = hit;
            }
        }

        private readonly HitSlotPool hitPool = new HitSlotPool();
        private ulong hitLease, hitGeneration;
        private readonly List<HitTicket> initialHitOrder = new List<HitTicket>(HitCapacity);
        private readonly List<HitTicket> hitDiscard = new List<HitTicket>(HitCapacity);
        private PendingEnemyHit firstRetry, lastRetry;

        // Dictionary buckets can be reused in the reverse of admission order.
        // Keep retry grouping stable when successive slots are freed and reused.
        private void PublishHit(PendingEnemyHit hit)
        {
            pendingEnemyHits.Add(hit.sequence, hit);
            hit.previousRetry = lastRetry;
            if (lastRetry == null) firstRetry = hit;
            else lastRetry.nextRetry = hit;
            lastRetry = hit;
            hit.live = true;
        }

        private PendingEnemyHit ReserveHit(uint sequence, bool held)
        {
            PendingEnemyHit hit = held ? new PendingEnemyHit(-1) : hitPool.slots[hitPool.free[--hitPool.count]];
            hit.sequence = sequence;
            hit.lease = unchecked(++hitLease);
            hit.generation = hitGeneration;
            hit.held = held;
            return hit;
        }

        private void ReturnHit(PendingEnemyHit hit)
        {
            hit.previousRetry = hit.nextRetry = null;
            hit.packet = null;
            hit.punchoutController = null;
            hit.confirmSharkImpact = null;
            hit.killSynergy = null;
            hit.lifeOrbObserved = hit.confirmedCallbacksObserved = hit.anyDamageObserved = hit.punchoutObserved = false;
            hit.nextSend = hit.retryInterval = hit.expires = 0f;
            hit.sequence = hit.epoch = hit.origin = 0;
            hit.floor = hit.slot = 0;
            hit.generation = hit.lease = 0;
            hit.peer = default(PeerHandle);
            hit.session = Guid.Empty;
            hit.live = hit.held = false;
            hit.initialIndex = -1;
            if (hit.poolIndex >= 0) hitPool.free[hitPool.count++] = hit.poolIndex;
        }

        private bool IsCurrentHit(HitTicket ticket, out PendingEnemyHit hit)
        {
            return pendingEnemyHits.TryGetValue(ticket.sequence, out hit)
                && object.ReferenceEquals(hit, ticket.owner) && hit.live
                && hit.sequence == ticket.sequence && hit.generation == ticket.generation && hit.lease == ticket.lease;
        }

        private bool HitSessionMatches(PendingEnemyHit hit)
        {
            return hit.generation == hitGeneration && IsClient && IsWorldSessionEnvelopeReady()
                && hit.epoch == sessionEpoch && hit.floor == myFloor && hit.session == wireSessionId
                && hit.slot == mySlot && hit.peer.Equals(manualPeer) && hit.origin == LocalOriginBinding();
        }

        private HitTicket CaptureHitAck(uint sequence)
        {
            PendingEnemyHit hit;
            return pendingEnemyHits.TryGetValue(sequence, out hit) && hit.live
                ? new HitTicket(hit) : new HitTicket(sequence);
        }

        private bool TryGetAckHit(uint sequence, out PendingEnemyHit hit)
        {
            if (sequence == combatHitScope.Ack.sequence && IsCurrentHit(combatHitScope.Ack, out hit) && HitSessionMatches(hit))
                return true;
            hit = null;
            return false;
        }

        private void RetireIfCurrent(HitTicket ticket)
        {
            PendingEnemyHit hit;
            if (!IsCurrentHit(ticket, out hit)) return;
            pendingEnemyHits.Remove(ticket.sequence);
            hit.live = false;
            if (hit.previousRetry == null) firstRetry = hit.nextRetry;
            else hit.previousRetry.nextRetry = hit.nextRetry;
            if (hit.nextRetry == null) lastRetry = hit.previousRetry;
            else hit.nextRetry.previousRetry = hit.previousRetry;
            // A pre-flush ACK must also release its order slot. Preserve FIFO.
            int index = hit.initialIndex;
            if (index >= 0)
            {
                initialHitOrder.RemoveAt(index);
                for (int i = index; i < initialHitOrder.Count; ++i)
                    initialHitOrder[i].owner.initialIndex = i;
            }
            ReturnHit(hit);
        }

        private void ClearPendingEnemyHits()
        {
            unchecked { ++hitGeneration; }
            // Never clear the active dispatch snapshot, ACK frame or send guard.
            // Its stale tickets cannot match a replacement, even after sequence reset.
            hitDiscard.Clear();
            foreach (PendingEnemyHit hit in pendingEnemyHits.Values)
            {
                hit.initialIndex = -1;
                hitDiscard.Add(new HitTicket(hit));
            }
            initialHitOrder.Clear();
            for (int i = 0; i < hitDiscard.Count; i++) RetireIfCurrent(hitDiscard[i]);
            hitDiscard.Clear();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct CombatFloatBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public float Value;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Bits;
        }

        private static void WriteCombatUInt16(byte[] dst, int offset, ushort value)
        {
            dst[offset] = (byte)value;
            dst[offset + 1] = (byte)(value >> 8);
        }

        private static void WriteCombatUInt32(byte[] dst, int offset, uint value)
        {
            dst[offset] = (byte)value;
            dst[offset + 1] = (byte)(value >> 8);
            dst[offset + 2] = (byte)(value >> 16);
            dst[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteCombatSingle(byte[] dst, int offset, float value)
        {
            CombatFloatBits fb = default(CombatFloatBits);
            fb.Value = value;
            WriteCombatUInt32(dst, offset, fb.Bits);
        }

        // Allowance for this frame's inline hit applications; refilled each frame.
        private int hostHitBudget = HostHitsPerFrameInline;

        // Called once per frame, before the receive pump, so the allowance covers
        // this frame's burst rather than a stale value from the previous tick.
        private void ResetHostHitBudget()
        {
            hostHitBudget = HostHitsPerFrameInline;
        }

        private sealed class HitHistory
        {
            public bool hasHighest;
            public uint highest;
            public readonly uint[] seen = new uint[2048];
            public readonly Dictionary<uint, byte[]> acknowledgements = new Dictionary<uint, byte[]>();
            public readonly Queue<uint> order = new Queue<uint>();
            // Accepted but not yet applied (deferred under the frame budget).
            // A retry of one of these must not be answered with a zero-damage
            // acknowledgement, or the client would stop retrying before the
            // real application happened.
            public readonly HashSet<uint> queued = new HashSet<uint>();
        }

        private sealed class PlayerRunStats
        {
            public byte character = 255;
            public double damageDealt;
            public int kills;
            public double damageTaken;
            public int deaths;
            public int revives;
            // R11（计划 14.3.1）：这一条记录的**版本**。接收端按它判"这条是不是新的"，
            // 于是"只发变化过的记录"这种合批不会让旧值把新值盖回去，丢一两个快照也只是晚一拍。
            public uint revision;
            // R12（计划 14.3.2）：这一条记录**属于哪个参与者**（身份，不是槽位），
            // 以及它的主人此刻是否已经离局（离局保留，回来接着记）。
            public Guid participantId;
            public bool departed;
            public bool retired;
            public int slot;
            // R11（计划 14.4 的"房间/首领"两个页签）：这一条记录在**各个房间**里落了多少伤害、
            // 拿了多少击杀（含首领）。它是权威端的事实，随记录一起上线，于是客户端的房间页签
            // 说的数与权威端一致（客户端自己不打伤害，本机那一份账是空的）。
            public readonly List<RoomLedgerShare> rooms = new List<RoomLedgerShare>();
            public int bosses;
            // 卡片数据：本局装备 id 列表与底部资源串（权威端抓的，客户端拿它画卡片）。
            public readonly List<int> cardItems = new List<int>();
            public string cardResources = "";
            // 装备 id 列表的字符串形态。**两边都要**：权威端据此判断"变没变"，接收端读到的就是
            // 它，客户端不该自己再拼（id 的权威在主机，客户端只有本机那一份）。
            public string cardItemsText = "";
            public uint equipmentRevision;
            // R11（计划 14.3.7）：这一局里这个人**真的在场上**的累计秒数（权威端每秒加一次，
            // 离场的那几拍不加）。0 表示"没有这一项数据"，显示端要跟 0 秒分开。
            public float participation;
        }

        private sealed class DamageObservation
        {
            public uint hitOrigin, hitSequence;
            public string source;
            public int slot;
            public Guid participantId;
            public EnemyState enemy;
            public float healthBefore;
            public float requestedDamage;
            public bool wasDead;
            public bool devolverErasure;
            // R11（计划 14.1/14.2）：这一笔伤害来自**显式因果**（权威端替某个参与者跑的效果），
            // 而不是"最近 4 秒的环境/Blank 窗口"推测出来的。
            public bool explicitCause;
        }

        // Borrowed until postfix returns, so nested damage has independent state.
        private DamageObservation spareDamageObservation;

        private struct RemoteHitDamage
        {
            internal HealthHaver target;
            internal float personal;
            internal uint origin, sequence;
        }

        private RemoteHitDamage remoteHitDamage;
        private uint nextEnemyDamageEvent;

        private static void RemoteHitDamagePostfix(HealthHaver __instance, float __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.remoteHitDamage.target == __instance)
                plugin.remoteHitDamage.personal = __0;
        }

        private void BroadcastEnemyDamage(DamageObservation observation, float applied, bool fatal)
        {
            if (++nextEnemyDamageEvent == 0) nextEnemyDamageEvent++;
            byte[] packet = NewHitBatch(MsgEnemyHitAck, 0, fatal ? 1 : 0, EnemyHitBatchAckWire.ObserverSize);
            WriteCombatUInt32(packet, 8, 0);
            WriteCombatSingle(packet, 12, applied);
            WriteCombatUInt32(packet, 16, nextEnemyDamageEvent);
            WriteCombatUInt16(packet, 20, (ushort)observation.enemy.wireId);
            WriteCombatUInt32(packet, 22, observation.hitOrigin);
            WriteCombatUInt32(packet, 26, (uint)observation.enemy.floor);
            WriteCombatUInt32(packet, 30, observation.hitSequence);
            try { BroadcastWorldPacket(packet); }
            finally { hitBatchBuffers[packet.Length] = packet; }
        }

        // ShaderProjModifier.Start registers OnHitEnemy, invoked after damage in
        // Projectile.OnRigidbodyCollision. Scope the earlier hit to its exact target;
        // a target's sticky HasBeenGlittered is not evidence about a later shot.
        private static class GlitterProjectileHit
        {
            [ThreadStatic] private static HealthHaver target;

            public static void Prefix(Projectile __instance, SpeculativeRigidbody __0, out HealthHaver __state)
            {
                __state = target;
                target = null;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || plugin.mySlot <= 0
                    || __instance == null || __0 == null || __0.aiActor == null || __instance.OnHitEnemy == null
                    || plugin.LocalCombatOwnerSlot(__instance.Owner) != 0 || plugin.PlayerShotTrackedByWorld(__instance)) return;
                // Only a live, registered hit callback counts. BlackBullet is a damage
                // category, not glitter. OnDeath-only shaders do not run for replica hits.
                if (__instance.GetComponent<ShaderProjModifier>() == null) return;
                foreach (Delegate callback in __instance.OnHitEnemy.GetInvocationList())
                {
                    ShaderProjModifier shader = callback.Target as ShaderProjModifier;
                    if (shader == null || !shader.IsGlitter || shader.OnDeath) continue;
                    if (shader.ColorAttribute && !shader.GlobalSparksRepeat && __0.gameActor != null
                        && __0.gameActor.HasSourcedOverrideColor(shader.ShaderProperty)) continue;
                    target = __0.healthHaver;
                    break;
                }
            }

            public static bool Matches(HealthHaver health) { return target != null && target == health; }
            public static void Finalizer(HealthHaver __state) { target = __state; }
        }

        // Byte 6 has two booleans and a packed kind (including knife/sword);
        // Freeze and Devolver replace the kind. Both copy the +28 effect word.
        // Native CoreDamageTypes uses bits 0..7. Never pass the wire bit to Unity.
        private const int EnemyHitGlitter = 0x40000000;
        private const int EnemyHitCorpse = 0x20000000;

        private static uint EncodeEnemyHitEffects(CoreDamageTypes types, bool glitter)
        {
            return unchecked((uint)(((int)types & ~EnemyHitGlitter) | (glitter ? EnemyHitGlitter : 0)));
        }

        private static bool TryReadEnemyHitEffects(byte[] packet, int assignedSlot, float damage,
            out int damageTypes, out bool glitter)
        {
            int effects = BitConverter.ToInt32(packet, 28);
            damageTypes = effects & ~(EnemyHitGlitter | EnemyHitCorpse);
            glitter = (effects & EnemyHitGlitter) != 0;
            if (!glitter && (effects & EnemyHitCorpse) == 0) return true;
            int kind = packet[6] & 0xFC;
            return assignedSlot > 0 && packet[5] == assignedSlot && damage > 0f
                && (packet[7] == (byte)DamageCategory.Normal || packet[7] == (byte)DamageCategory.BlackBullet)
                && ((kind == 0 && packet.Length == 32) || kind == EnemyHitFreeze || kind == EnemyHitDevolver);
        }

        private static void ApplyRemoteGlitter(AIActor actor, bool glitter)
        {
            // AIActor's boss death handler can run synchronously inside ApplyDamage.
            if (glitter && actor != null) actor.HasBeenGlittered = true;
        }

        private void InstallCombatHooks(Harmony harmony)
        {
            MethodInfo applyDamage = typeof(HealthHaver).GetMethod("ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            harmony.Patch(applyDamage,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkDamagePrefix")),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkDamagePostfix")));
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamageDirectional"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RemoteHitDamagePostfix"));
            LogBoth("HealthHaver damage authority hooks applied.");
            InstallPunchoutStarHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(KilledEnemiesBecomeProjectileModifier), "HandleHitEnemy"),
                prefix: new HarmonyMethod(typeof(CorpseConversion), "Prefix"),
                transpiler: new HarmonyMethod(typeof(CorpseConversion), "Transpiler"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
                prefix: new HarmonyMethod(typeof(CorpseHit), "Prefix"),
                finalizer: new HarmonyMethod(typeof(CorpseHit), "Finalizer"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
                prefix: new HarmonyMethod(typeof(GlitterProjectileHit), "Prefix"),
                finalizer: new HarmonyMethod(typeof(GlitterProjectileHit), "Finalizer"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision"),
                prefix: new HarmonyMethod(typeof(SharkHitScope), "Prefix"),
                finalizer: new HarmonyMethod(typeof(SharkHitScope), "Finalizer"));
            InstallRollDamageHooks(harmony);
            InstallDevolverHooks(harmony);
            InstallWolfHitHooks(harmony);
        }

        // Separate patch owner: Harmony keys __state by the declaring type.
        private static class SharkHitScope
        {
            public static void Prefix(Projectile __instance, CollisionData __0, out SharkHitBinding __state)
            {
                __state = currentSharkHit;
                currentSharkHit = null;
                EtgMultiplayerPlugin plugin = Instance;
                if (!(__instance is SharkProjectile) || plugin == null || !plugin.IsClient || !plugin.sessionStarted
                    || __0 == null || __0.OtherRigidbody == null) return;
                int id;
                EnemyState enemy;
                if (plugin.TryFindEnemy(__0.OtherRigidbody.healthHaver, out id, out enemy))
                    currentSharkHit = new SharkHitBinding { projectileId = __instance.GetInstanceID(), enemyId = id };
            }

            public static void Finalizer(SharkHitBinding __state) { currentSharkHit = __state; }
        }

        private static void SanitizeMissingSecondaryDamageSource(ref string sourceName)
        {
            // ShadowPlayer has PlayerIDX = -1 (IsPrimaryPlayer == false), so vanilla
            // Projectile.Owner setter stamps OwnerName = "secondaryplayer". When
            // GameManager.Instance.SecondaryPlayer is null (online multiplayer),
            // HealthHaver.ApplyDamageDirectional throws NRE on SecondaryPlayer.stats /
            // SecondaryPlayer.OnDidDamage after reducing HP and before Die() and
            // projectile destruction, freezing both enemy and projectile forever.
            if ((sourceName == "secondaryplayer" || sourceName == "Player ID 1")
                && (!GameManager.HasInstance || GameManager.Instance.SecondaryPlayer == null))
            {
                sourceName = "remoteplayer";
            }
        }

        public static bool NetworkDamagePrefix(HealthHaver __instance, float damage, Vector2 direction,
            ref string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps, ref object __state)
        {
            if (Instance == null)
            {
                SanitizeMissingSecondaryDamageSource(ref sourceName);
                return true;
            }
            if (ShadowPlayerSuppressesDamage(__instance, sourceName)) return false;
            if (Instance.ShouldSuppressTrapDamageForRescue(__instance, sourceName, damageCategory)) return false;
            if (Instance.BeforePlayerDamage(__instance, ref __state))
            {
                SanitizeMissingSecondaryDamageSource(ref sourceName);
                return true;
            }
            int? nativeOwner = Instance.NativeCombatOwnerSlot();
            bool proceed = Instance.BeforeEnemyDamage(__instance, damage, direction, sourceName, damageTypes,
                damageCategory, ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                0, ref __state, nativeOwner: nativeOwner, relayNativeOwner: nativeOwner == 0 && nativeCombatOwner.relayOnClient);
            if (proceed) SanitizeMissingSecondaryDamageSource(ref sourceName);
            return proceed;
        }

        public static void NetworkDamagePostfix(HealthHaver __instance, object __state)
        {
            if (Instance == null || __instance == null || Instance.settlementFinalized) return;
            PlayerDamageObservation playerObservation = __state as PlayerDamageObservation;
            if (playerObservation != null)
            {
                Instance.AfterPlayerDamage(__instance, playerObservation);
                return;
            }
            DamageObservation observation = __state as DamageObservation;
            // 诊断：postfix 到底有没有被调到、拿到的是什么。`attr[none tot=0]` 说明记账那次
            // postfix 一次都没进（实测 `20260918-141344-304`）。
            Instance.damagePostfixCalls++;
            if (observation == null) { Instance.damagePostfixNoState++; return; }
            EtgMultiplayerPlugin plugin = Instance;
            try { plugin.AfterEnemyDamage(__instance, observation); }
            finally
            {
                observation.enemy = null;
                observation.source = null;
                plugin.spareDamageObservation = observation;
            }
        }

        private void AfterEnemyDamage(HealthHaver health, DamageObservation observation)
        {
            float applied = Mathf.Max(0f, observation.healthBefore - health.GetCurrentHealth());
            if (verboseLogs)
            {
                damagePostfixLastSeen = "slot=" + observation.slot + " before="
                    + observation.healthBefore.ToString("0.##", CultureInfo.InvariantCulture)
                    + " now=" + health.GetCurrentHealth().ToString("0.##", CultureInfo.InvariantCulture);
            }
            if (applied <= 0f) { damagePostfixZeroApplied++; return; }
            // Status ticks have no live seat claim. Resolve their captured GUID in
            // the current ledger or its retired copy, never through the replacement.
            PlayerRunStats stats = observation.slot >= 0 && ParticipantForSlot(observation.slot) == observation.participantId
                ? GetRunStats(observation.slot) : FindRecordedParticipant(observation.participantId);
            if (stats == null) observation.participantId = Guid.Empty;
            NoteEnemyDeathCredit(health, observation);
            if (observation.devolverErasure) return;
            if (SessionPlayerCount() > 1) BroadcastEnemyDamage(observation, applied, health.IsDead);
            RecordRoomHit(health, applied, stats);
            if (stats == null)
            {
                worldUnknownDamage += applied;
                combatState.worldUnknownDamageEvents++;
                return;
            }
            // 归属诊断：主机把这一发算到了谁的头上、算了多少。判据读的是 `runStats[slot].damageDealt`，
            // 所以"谁"错了比"多少"错了更难看出来（实测 `20260918-141230-282`：伤害落地、
            // `hh` 全绿，`authoritative damage by B` 仍然四端同红）。
            hostAttributionSlot = stats.retired ? -1 : stats.slot;
            hostAttributionTotal += applied;
            if (verboseLogs)
            {
                hostAttributionLast = "slot=" + hostAttributionSlot + " applied="
                    + applied.ToString("0.##", CultureInfo.InvariantCulture)
                    + " explicit=" + (observation.explicitCause ? 1 : 0);
            }
            stats.damageDealt += applied;
            stats.revision++;
            if (stats.retired) statsRetiredDirty = true;
            if (observation.explicitCause)
            {
                effectAttributedDamage += applied;
                combatState.effectAttributedDamageEvents++;
            }
            combatProgress.RecordStatsChange();
            combatProgress.MarkStatsBroadcastDirty();
        }

        private bool BeforeEnemyDamage(HealthHaver health, float damage, Vector2 direction, string source,
            CoreDamageTypes damageTypes, DamageCategory category, bool ignoreFrames, PixelCollider collider,
            bool ignoreCaps, byte nativePlayerDamageFlags, ref object observation, float swordForce = 0f,
            int? nativeOwner = null, bool relayNativeOwner = false)
        {
            if (IsGhostDamage(health, source)) return true;
            int id;
            EnemyState enemy;
            if (!TryFindEnemy(health, out id, out enemy)) return true;
            if (source == "DODGEROLL") nativePlayerDamageFlags = EnemyHitNativePlayerRoll;
            else if (source == "DODGEROLL OF AWESOME") nativePlayerDamageFlags = EnemyHitNativePlayerFrozenRoll;
            // D27 实锤：客户端驾驶者碾敌的伤害今天被这里整包丢掉 —— 原生碾压的来源名是
            // `"Minecart Damage"`（`MineCartController.HandleRigidbodyCollision` → `HealthHaver.cs:550`），
            // 它不在上面那四个"本端玩家造成"的名字里，于是既没进 `QueueEnemyHit`（客户端），
            // 也没算到驾驶者头上（主机）。
            // 判据不是"名字在白名单里"就算数：`LocalCartCrushDamage` 还要当场量一次"本端身体是否正原生
            // 驾驶着一辆车、这具身体是否就在那辆车的碾压半径内"，所以别的伤害冒充不了矿车碾压
            // （见 `MineCartSeats.cs` 里那条判据的三段注释）。
            // `IsClient || SessionPlayerCount() > 1`：**单人会话一字不改**（1P 下碾压仍进 world/unknown，
            // 与加这条之前完全一致）；多人会话里才把碾压归给驾驶者那一端（客户端 → 排队给主机落地，
            // 主机本端 → slot 0），这正是 D27 要补的那条缺口。
            bool localPlayerDamage = nativePlayerDamageFlags != 0 || relayNativeOwner
                || source == "primaryplayer" || source == "Player ID 0"
                || source == "DODGEROLL" || source == "DODGEROLL OF AWESOME"
                || (source == MineCartCrushSource && (IsClient || SessionPlayerCount() > 1)
                    && LocalCartCrushDamage(health));
            if (CheckpointLocalBlocked && localPlayerDamage && applyingHitSlot < 0) return false;
            if (IsClient)
            {
                if (settlementPending || settlementFinalized) return false;
                if (sessionStarted && mySlot > 0 && enemy.floor == myFloor && localPlayerDamage
                    && IsFinite(damage) && (damage > 0f || (damage == 0f && nativePlayerDamageFlags == 0x3C)))
                {
                    if ((nativePlayerDamageFlags == 0 || nativePlayerDamageFlags == EnemyHitNativePlayerSword
                            || nativePlayerDamageFlags == EnemyHitInstantSingle)
                        && (source == "primaryplayer" || source == "secondaryplayer")
                        && health.IsBoss && GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null)
                        damage *= GameManager.Instance.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.DamageToBosses);
                    QueueEnemyHit(id, enemy, damage, direction, damageTypes, category, ignoreFrames, collider, ignoreCaps,
                        nativePlayerDamageFlags, swordForce, nativePlayerDamageFlags == 0
                            && (source == "primaryplayer" || source == "Player ID 0") && GlitterProjectileHit.Matches(health));
                }
                return false;
            }
            if (settlementFinalized || (settlementPending && applyingHitSlot < 0)) return false;
            int slot = statusDamageScope.DamageParticipant.HasValue ? -1 : nativeOwner.HasValue ? nativeOwner.Value
                : applyingHitSlot >= 0 ? applyingHitSlot
                : applyingEffectAttributionSlot >= 0 ? applyingEffectAttributionSlot
                : localPlayerDamage ? 0 : -1;
            // R11（计划 14.1/14.2）：**显式因果优先**。权威端替某个参与者跑的效果（主动道具
            // profile 的同步伤害）在 `applyingEffectSlot` 里带着自己的 slot 与 cause，
            // 这类伤害归到那个参与者——而不是下面那条"最近 4 秒谁按过 Blank / 谁提过环境请求"
            // 的窗口启发式（计划 14.2.4：归属不到就进 world/unknown，不能塞给最近按 Blank 的人）。
            bool explicitCause = nativeOwner.HasValue && slot >= 0;
            if (slot < 0 && !nativeOwner.HasValue && !statusDamageScope.DamageParticipant.HasValue && applyingEffectSlot >= 0)
            {
                slot = applyingEffectSlot;
                explicitCause = true;
            }
            // Unattributed native damage inside a fresh environment window
            // (explosions chained from a player's break or blank request)
            // belongs to that player.
            if (slot < 0 && !nativeOwner.HasValue && !statusDamageScope.DamageParticipant.HasValue) slot = EnvironmentAttributionSlot();
            // 状态伤害只认原参与者，不认座位。无法归属的伤害进 world/unknown 桶。
            // 这正是计划 14.2 那条恒等式的第二项，少了它 sum(participants) 会被当成全部伤害。
            if (hosting && sessionStarted && enemy.floor == hostFloorCounter)
            {
                DamageObservation state = spareDamageObservation ?? new DamageObservation();
                spareDamageObservation = null;
                state.slot = slot;
                state.participantId = statusDamageScope.DamageParticipant
                    ?? (slot >= 0 && slot <= MaxPeers ? ParticipantForSlot(slot) : Guid.Empty);
                state.enemy = enemy;
                state.hitOrigin = state.hitSequence = 0;
                if (remoteHitDamage.target == health)
                {
                    state.hitOrigin = remoteHitDamage.origin;
                    state.hitSequence = remoteHitDamage.sequence;
                    remoteHitDamage.origin = remoteHitDamage.sequence = 0;
                }
                state.source = source;
                state.healthBefore = health.GetCurrentHealth();
                state.requestedDamage = damage;
                state.wasDead = health.IsDead;
                state.devolverErasure = source == "Erasure" && health == devolvingHealth;
                state.explicitCause = explicitCause;
                observation = state;
            }
            return true;
        }

        private bool TryFindEnemy(HealthHaver health, out int id, out EnemyState enemy)
        {
            AIActor actor = health == null ? null : health.aiActor;
            if (actor != null && TryGetEnemyStateByActor(actor, out enemy)
                && enemy.actor != null && enemy.actor.healthHaver == health
                && (!sessionStarted || enemy.floor == (IsClient ? myFloor : hostFloorCounter)))
            {
                id = enemy.wireId;
                return true;
            }

            // Multipart health or a stale actor link can still match another roster entry.
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (pair.Value.actor != null && pair.Value.actor.healthHaver == health
                    && (!sessionStarted || pair.Value.floor == (IsClient ? myFloor : hostFloorCounter)))
                {
                    id = pair.Key;
                    enemy = pair.Value;
                    return true;
                }
            id = -1;
            enemy = null;
            return false;
        }

        private void ConfigureEnemyHitCollider(EnemyState state)
        {
            state.replica.wireId = state.wireId;
            if (state.clientTerminal || pendingDeathDescriptors.ContainsKey(state.wireId))
            {
                ApplyEnemyTerminal(state, 0L);
                return;
            }
            if (state.actor == null || state.actor.specRigidbody == null) return;
            SpeculativeRigidbody body = state.actor.specRigidbody;
            body.enabled = true;
            body.CollideWithOthers = state.hittable;
            body.CollideWithTileMap = false;
            body.Velocity = Vector2.zero;
            body.Reinitialize();
            // 用户实机（2026-09-20）：这一句把副本的 SRB 打开，而 `AIActor.Awake → InitializeCallbacks`
            // 早就把接触伤害回调绑在它身上（组件 `enabled = false` 不解绑 C# 委托）⇒ 不打这一道，
            // 本端玩家贴上去就会被 `AIActor.OnCollision` 扣血。详见 `NeutralizeReplicaTouchDamage`。
            // 顺序**不是**判据：`Reinitialize()` 只重建物理状态（`decompiled/SpeculativeRigidbody.cs:627-642`），
            // 不会重挂 `OnCollision`（唯一的挂点在 `decompiled/AIActor.cs:929/2115-2133`，一辈子一次），
            // 所以这里放在 `Reinitialize()` 之后只是为了"物理态先就位、再摘订阅"读起来顺；摘掉是永久的。
            NeutralizeReplicaTouchDamage(state);
        }

        private void QueueEnemyHit(int id, EnemyState enemy, float damage, Vector2 direction,
            CoreDamageTypes damageTypes, DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps,
            byte nativePlayerDamageFlags, float swordForce = 0f, bool glitter = false)
        {
            if (pendingEnemyHits.Count >= HitCapacity || !IsFinite(damage) || damage < 0f
                || (damage == 0f && nativePlayerDamageFlags != EnemyHitDevolver && nativePlayerDamageFlags != EnemyHitFreeze
                    && nativePlayerDamageFlags != EnemyHitNativePlayerExplosion && nativePlayerDamageFlags != EnemyHitWolf
                    && nativePlayerDamageFlags != EnemyHitNativeBlueGuon && nativePlayerDamageFlags != 0x3C)
                || !IsFinite(direction.x) || !IsFinite(direction.y)) return;
            bool nativePlayerSword = (nativePlayerDamageFlags & EnemyHitNativePlayerSword) != 0;
            bool carriesForce = nativePlayerSword || nativePlayerDamageFlags == 0x3C;
            int colliderIndex = collider != null && enemy.actor.specRigidbody != null
                ? enemy.actor.specRigidbody.PixelColliders.IndexOf(collider) : -1;
            damageTypes = (CoreDamageTypes)((int)damageTypes & ~EnemyHitCorpse);
            if (nativePlayerDamageFlags == 0 && enemy.actor != null && CorpseHit.Matches(enemy.actor.healthHaver))
                damageTypes = (CoreDamageTypes)((int)damageTypes | EnemyHitCorpse);
            int kind = nativePlayerDamageFlags & 0xFC;
            bool held = ShouldHoldPlayerExplosionHit(kind) || ShouldHoldWolfHit(kind) || ShouldHoldDevolverHit(kind);
            uint sequence = combatProgress.AllocateHit(pendingEnemyHits);

            PendingEnemyHit pending = ReserveHit(sequence, held);
            HitTicket ticket = new HitTicket(pending);
            bool published = false;
            try
            {
                byte[] packet = held ? new byte[carriesForce ? 36 : 32]
                    : (carriesForce ? pending.payload36 : pending.payload32);
                WriteCombatUInt32(packet, 0, Magic);
                packet[4] = MsgEnemyHit;
                packet[5] = mySlot;
                packet[6] = (byte)((ignoreFrames ? 1 : 0) | (ignoreCaps ? 2 : 0)
                    | nativePlayerDamageFlags);
                packet[7] = (byte)category;
                WriteCombatUInt16(packet, 8, (ushort)id);
                WriteCombatUInt16(packet, 10, colliderIndex < 0 ? ushort.MaxValue : (ushort)colliderIndex);
                WriteCombatUInt32(packet, 12, sequence);
                WriteCombatSingle(packet, 16, damage);
                WriteCombatSingle(packet, 20, direction.x);
                WriteCombatSingle(packet, 24, direction.y);
                WriteCombatUInt32(packet, 28, EncodeEnemyHitEffects(damageTypes, glitter));
                if (carriesForce) WriteCombatSingle(packet, 32, swordForce);
                if (held) pending.packet = WrapWorldPacket(packet);
                else
                {
                    byte[] destination = carriesForce ? pending.envelope72 : pending.envelope68;
                    if (TryWrapWorldPacketInto(packet, destination)) pending.packet = destination;
                }
                if (pending.packet == null) { pendingEnemyHitsDroppedNoSession++; return; }
                pending.session = wireSessionId;
                pending.origin = LocalOriginBinding();
                pending.peer = manualPeer;
                pending.slot = mySlot;
                pending.epoch = sessionEpoch;
                pending.floor = myFloor;
                // Capture at request time. A weapon switch can precede the final ACK.
                pending.bossHit = enemy.actor != null && enemy.actor.healthHaver != null && enemy.actor.healthHaver.IsBoss;
                if (pending.bossHit)
                {
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    Gun heldGun = player != null ? player.CurrentGun : null;
                    pending.heldGun = heldGun != null ? heldGun.PickupObjectId : -1;
                    Projectile scoped = devolverScope != null ? devolverScope.projectile : null;
                    Gun scopedGun = scoped != null ? scoped.PossibleSourceGun : null;
                    pending.scopedGun = scopedGun != null ? scopedGun.PickupObjectId : -1;
                    pending.hitFlags = packet[6];
                }
                pending.retryInterval = 0.15f;
                pending.nextSend = Time.unscaledTime + 0.15f;
                pending.expires = Time.unscaledTime + 4f;
                pending.punchoutController = nativePlayerDamageFlags == 0 ? punchoutDamageController : null;
                if (held && !HoldPlayerExplosionHit(id, packet, ticket) && !HoldWolfHit(id, packet, ticket)
                    && !HoldDevolverHit(id, packet, ticket)) return;
                PublishHit(pending);
                published = true;
                if (kind == 0) NoteKillSynergyHitPublished(id, ticket);
                if (nativePlayerDamageFlags == 0 && currentSharkHit != null
                    && currentSharkHit.enemyId == id && currentSharkHit.ticket.owner == null)
                    currentSharkHit.ticket = ticket;
            }
            finally
            {
                if (!published) ReturnHit(pending);
            }
            enemyHitsReported++;
            if (!held) DispatchInitialHit(ticket, HitBatchEnabled());
        }

        [System.ThreadStatic] private static byte[] hit32, hit36, hit52;
        private static byte[] ReadBatchHit(byte[] data, int offset, int size)
        {
            byte[] hit;
            if (size == 32) hit = hit32 ?? (hit32 = new byte[32]);
            else if (size == 36) hit = hit36 ?? (hit36 = new byte[36]);
            else hit = hit52 ?? (hit52 = new byte[52]);
            Buffer.BlockCopy(data, offset, hit, 0, size);
            return hit;
        }

        private static bool ValidateEnemyHitBatchAckPacket(byte[] data)
        {
            return data != null && ValidateEnemyHitBatchAckRange(data, 0, data.Length);
        }

        private static bool ValidateEnemyHitBatchAckRange(byte[] data, int offset, int length)
        {
            return EnemyHitBatchAckWire.ValidRange(data, offset, length);
        }

        private readonly byte[] hitAckScratch = new byte[EnemyHitBatchAckWire.SingleSize];
        private readonly List<byte[]> nestedHitAckScratch = new List<byte[]>();
        private int hitAckScratchDepth;
        private readonly List<HitTicket[]> hitAckOwners = new List<HitTicket[]>();
        private byte[] currentHitAckBatch;

        // Each observer may re-enter or scribble on the synthetic single ACK.
        private static void ReadHitAckRecord(byte[] data, int offset, byte[] scratch)
        {
            WriteCombatUInt32(scratch, 0, Magic);
            WriteCombatUInt32(scratch, 4, MsgEnemyHitAck);
            Buffer.BlockCopy(data, offset, scratch, 8, EnemyHitBatchAckWire.RecordSize);
        }

        private void HandleEnemyHitBatchAck(byte[] data)
        {
            // Never look up a new owner here: world prefixes have already run.
            if (hitAckScratchDepth == 0 || !object.ReferenceEquals(data, currentHitAckBatch)
                || !ValidateEnemyHitBatchAckPacket(data)) return;
            int depth = hitAckScratchDepth - 1;
            HitTicket[] owners = hitAckOwners[depth];
            byte[] scratch = depth == 0 ? hitAckScratch : nestedHitAckScratch[depth - 1];
            int count = data[6];
            for (int i = 0; i < count; i++)
            {
                int offset = 8 + EnemyHitBatchAckWire.RecordSize * i;
                if (owners[i].sequence != BitConverter.ToUInt32(data, offset)) continue;
                HitTicket previous = combatHitScope.Ack;
                combatHitScope.BeginAck(owners[i]);
                try
                {
                    ReadHitAckRecord(data, offset, scratch);
                    ObserveLifeOrbAck(scratch);
                    ReadHitAckRecord(data, offset, scratch);
                    ObservePunchoutAck(scratch);
                    ReadHitAckRecord(data, offset, scratch);
                    HandleEnemyHitAck(scratch);
                }
                finally { combatHitScope.RestoreAck(previous); }
            }
        }

        // Only outgoing aggregates: both serializers overwrite every byte. Retry packets stay owned.
        private readonly byte[][] hitBatchBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];
        private byte[] NewHitBatch(byte type, byte slot, int count, int length)
        {
            byte[] data = hitBatchBuffers[length];
            hitBatchBuffers[length] = null;
            if (data == null) data = new byte[length];
            WriteCombatUInt32(data, 0, Magic);
            data[4] = type;
            data[5] = slot;
            data[6] = (byte)count;
            data[7] = ProtocolRevision;
            return data;
        }

        // Never replace reliable singles if the world-envelope whitelist lacks either opcode.
        private static bool HitBatchEnabled()
        {
            return IsWorldPayload(WireProtocol.MsgEnemyHitBatch) && IsWorldPayload(WireProtocol.MsgEnemyHitBatchAck);
        }

        private readonly List<HitTicket> queuedHitTickets = new List<HitTicket>(HitCapacity);
        private readonly byte[] hitSend68 = new byte[68], hitSend72 = new byte[72];
        private bool dispatchingHits;

        private bool ActiveHit(PendingEnemyHit hit)
        {
            return HitSessionMatches(hit) && (settlementPending || Time.unscaledTime < hit.expires);
        }

        private bool TrySendableHit(HitTicket ticket, out PendingEnemyHit hit)
        {
            if (!IsCurrentHit(ticket, out hit) || hit.held) return false;
            if (ActiveHit(hit)) return true;
            RetireIfCurrent(ticket);
            return false;
        }

        private void DispatchInitialHit(HitTicket ticket, bool allowBatch)
        {
            PendingEnemyHit hit;
            if (!TrySendableHit(ticket, out hit)) return;
            if (allowBatch || dispatchingHits)
            {
                hit.initialIndex = initialHitOrder.Count;
                initialHitOrder.Add(ticket);
                return;
            }
            dispatchingHits = true;
            try { SendHitSingle(ticket); }
            finally { dispatchingHits = false; }
        }

        // Called only under dispatchingHits. SendTo may ACK and re-rent all
        // 512 slots before it finishes reading the datagram. Held packets are
        // independently owned and never reused, including after retirement.
        private void SendHitSingle(HitTicket ticket)
        {
            PendingEnemyHit hit;
            if (!TrySendableHit(ticket, out hit)) return;
            byte[] packet = hit.packet;
            if (hit.poolIndex >= 0)
            {
                byte[] scratch = packet.Length == 68 ? hitSend68 : hitSend72;
                Buffer.BlockCopy(packet, 0, scratch, 0, packet.Length);
                packet = scratch;
            }
            SendTo(packet, manualPeer);
        }

        private void FlushQueuedEnemyHitBatch()
        {
            int start = 0;
            while (start < queuedHitTickets.Count)
            {
                int end = start, length = 8;
                while (end < queuedHitTickets.Count && end - start < 32)
                {
                    PendingEnemyHit hit;
                    if (!TrySendableHit(queuedHitTickets[end], out hit)) break;
                    int n = hit.packet.Length - WorldEnvelopeSize;
                    if ((n != 32 && n != 36 && n != 52) || length + n + 1 > WireProtocol.MaxInnerPayload
                        || hit.packet[WorldEnvelopeSize + 5] != mySlot) break;
                    length += 1 + n;
                    end++;
                }
                if (end - start < 2 || !HitBatchEnabled())
                {
                    SendHitSingle(queuedHitTickets[start++]);
                    continue;
                }
                // No callbacks between resolution and the independent copy.
                byte[] data = NewHitBatch(WireProtocol.MsgEnemyHitBatch, mySlot, end - start, length);
                try
                {
                    int p = 8;
                    for (int i = start; i < end; i++)
                    {
                        byte[] wrapped = queuedHitTickets[i].owner.packet;
                        int n = wrapped.Length - WorldEnvelopeSize;
                        data[p++] = (byte)n;
                        Buffer.BlockCopy(wrapped, WorldEnvelopeSize, data, p, n);
                        p += n;
                    }
                    if (CombatPacketRules.ValidateEnemyHitBatchPacket(data)) SendWorldPacket(data, manualPeer);
                    else for (int i = start; i < end; i++) SendHitSingle(queuedHitTickets[i]);
                }
                finally { hitBatchBuffers[length] = data; }
                start = end;
            }
        }

        private struct CollectedHitAck
        {
            public Peer peer;
            public PeerHandle source;
            public byte[] bytes;
            public uint waiting, binding;
        }
        private bool collectingHitReplies;
        private void ReplyToEnemyHit(byte[] ack, PeerHandle source, Peer peer, uint waiting = 0)
        {
            if (waiting == 0 && (!collectingHitReplies || peer == null))
            {
                SendWorldPacket(ack, source);
                return;
            }
            combatState.hitReplies.Add(new CollectedHitAck { peer = peer, source = source, bytes = ack,
                waiting = waiting, binding = peer.originBinding });
            if (!collectingHitReplies) FlushHitReplies();
        }

        private void FlushHitReplies()
        {
            collectingHitReplies = false;
            try
            {
                while (combatState.hitReplies.Count > 0)
                {
                    CollectedHitAck first = combatState.hitReplies[0];
                    bool waiting = first.waiting != 0;
                    int count = 0;
                    for (int i = 0; i < combatState.hitReplies.Count; i++)
                        if (combatState.hitReplies[i].peer == first.peer && combatState.hitReplies[i].binding == first.binding
                            && (combatState.hitReplies[i].waiting != 0) == waiting) count++;
                    if (!waiting && (count == 1 || count > 64 || !HitBatchEnabled()))
                    {
                        combatState.hitReplies.RemoveAt(0);
                        SendWorldPacket(first.bytes, first.source);
                        continue;
                    }
                    // A 402 reader retires *every* nonzero ACK, even zero damage.
                    // Use a separate 0x21 with no ticket (seq=0, both floats=0);
                    // its extension carries requester binding, floor and N sequences.
                    // Never put a waiting entry in a terminal 0x3A batch.
                    byte[] data = waiting ? NewHitBatch(MsgEnemyHitAck, 0, count, 28 + 4 * count)
                        : NewHitBatch(WireProtocol.MsgEnemyHitBatchAck, 0, count, 8 + EnemyHitBatchAckWire.RecordSize * count);
                    int p = 8;
                    if (waiting)
                    {
                        Array.Clear(data, 8, 12);
                        WriteCombatUInt32(data, 20, first.binding);
                        WriteCombatUInt32(data, 24, (uint)hostFloorCounter);
                        p = 28;
                    }
                    for (int i = 0; i < combatState.hitReplies.Count; )
                    {
                        CollectedHitAck reply = combatState.hitReplies[i];
                        if (reply.peer != first.peer || reply.binding != first.binding
                            || (reply.waiting != 0) != waiting) { i++; continue; }
                        if (waiting) WriteCombatUInt32(data, p, reply.waiting);
                        else Buffer.BlockCopy(reply.bytes, 8, data, p, EnemyHitBatchAckWire.RecordSize);
                        p += waiting ? 4 : EnemyHitBatchAckWire.RecordSize;
                        combatState.hitReplies.RemoveAt(i);
                    }
                    try { SendWorldPacket(data, first.source); }
                    finally { hitBatchBuffers[data.Length] = data; }
                }
            }
            finally { combatState.hitReplies.Clear(); }
        }

        private void HandleEnemyHitBatch(byte[] packet, PeerHandle source, Peer connection)
        {
            if (connection == null || !CombatPacketRules.ValidateEnemyHitBatchPacket(packet) || packet[5] != connection.assignedSlot) return;
            collectingHitReplies = true;
            try
            {
                int p = 8;
                for (int i = 0; i < packet[6]; i++)
                {
                    int n = packet[p++];
                    HandleEnemyHit(ReadBatchHit(packet, p, n), source, connection);
                    p += n;
                }
            }
            finally { FlushHitReplies(); }
        }

        private void FlushInitialHits()
        {
            if (dispatchingHits || initialHitOrder.Count == 0) return;
            dispatchingHits = true;
            try
            {
                // Detach before the first callback; recursive producers use next pass.
                for (int i = 0; i < initialHitOrder.Count; i++)
                {
                    HitTicket ticket = initialHitOrder[i];
                    PendingEnemyHit hit;
                    if (!IsCurrentHit(ticket, out hit)) continue;
                    hit.initialIndex = -1;
                    hit.nextSend = Time.unscaledTime + hit.retryInterval;
                    queuedHitTickets.Add(ticket);
                }
                initialHitOrder.Clear();
                FlushQueuedEnemyHitBatch();
            }
            finally
            {
                queuedHitTickets.Clear();
                dispatchingHits = false;
            }
        }

        private void TickPendingEnemyHits()
        {
            if (dispatchingHits) return;
            FlushInitialHits();
            if (pendingEnemyHits.Count == 0) return;
            dispatchingHits = true;
            try
            {
                const int MaxEnemyHitResendsPerFrame = 32;
                for (PendingEnemyHit hit = firstRetry; hit != null; hit = hit.nextRetry)
                {
                    if (!ActiveHit(hit))
                    {
                        hitDiscard.Add(new HitTicket(hit));
                        continue;
                    }
                    if (hit.held || hit.initialIndex >= 0 || queuedHitTickets.Count >= MaxEnemyHitResendsPerFrame
                        || Time.unscaledTime < hit.nextSend) continue;
                    queuedHitTickets.Add(new HitTicket(hit));
                    float interval = hit.retryInterval > 0f ? hit.retryInterval * 2f : 0.30f;
                    hit.retryInterval = interval > 1f ? 1f : interval;
                    hit.nextSend = Time.unscaledTime + hit.retryInterval;
                }
                for (int i = 0; i < hitDiscard.Count; ++i) RetireIfCurrent(hitDiscard[i]);
                hitDiscard.Clear();
                FlushQueuedEnemyHitBatch();
            }
            finally
            {
                queuedHitTickets.Clear();
                dispatchingHits = false;
            }
        }

        private string RemoteHitSource(int slot)
        {
            if (slot < 0 || slot >= hitSourceBySlot.Length) return "etgm-player-" + slot;
            string source = hitSourceBySlot[slot];
            if (source == null) hitSourceBySlot[slot] = source = "etgm-player-" + slot;
            return source;
        }

        private void HandleEnemyHit(byte[] packet, PeerHandle source, Peer connection)
        {
            // P1-1: this handler runs inline in the receive pump, so its whole cost is real
            // main-thread time.  The native ApplyDamage call is timed separately from the
            // index/query work around it (enemy lookup, dedup, Ack build) so "combat" can be
            // attributed instead of guessed at.
            long combatHitStart = profileClock.ElapsedTicks;
            uint sequence = BitConverter.ToUInt32(packet, 12);
            int id = BitConverter.ToUInt16(packet, 8);
            float damage = BitConverter.ToSingle(packet, 16);
            Vector2 direction = new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24));
            DamageCategory category = (DamageCategory)packet[7];
            bool nativeDevolver = (packet[6] & 0xFC) == EnemyHitDevolver;
            bool nativeFreeze = (packet[6] & 0xFC) == EnemyHitFreeze;
            bool nativeWolf = (packet[6] & 0xFC) == EnemyHitWolf;
            bool nativeBlueGuonOrbital = (packet[6] & 0xFC) == EnemyHitNativeBlueGuon;
            bool nativeNativeRoomDamage = nativeWolf || nativeBlueGuonOrbital;
            bool nativePlayerExplosion = (packet[6] & 0xFC) == EnemyHitNativePlayerExplosion;
            bool nativePlayerChainLightning = (packet[6] & 0xFC) == EnemyHitNativePlayerChainLightning;
            bool nativePlayerLifeOrbBurst = (packet[6] & 0xFC) == EnemyHitNativePlayerLifeOrbBurst;
            bool nativeBlackHoleNova = (packet[6] & 0xFC) == 0x38;
            bool nativeInstantSingle = (packet[6] & 0xFC) == 0x3C;
            bool nativePlayerInstantEffect = (packet[6] & 0xFC) == EnemyHitNativePlayerInstantEffect;
            bool nativePlayerKnife = (packet[6] & EnemyHitNativePlayerKnife) != 0;
            bool nativePlayerSword = (packet[6] & EnemyHitNativePlayerSword) != 0;
            float swordForce = nativePlayerSword || nativeInstantSingle ? BitConverter.ToSingle(packet, 32) : 0f;
            bool explosionFreeze = nativePlayerExplosion && packet.Length == 52;
            if (sequence == 0 || !IsFinite(damage) || damage < 0f
                || (damage == 0f && !nativeDevolver && !nativeFreeze && !explosionFreeze && !nativeNativeRoomDamage && !nativeInstantSingle) || damage > 1000000f
                || !IsFinite(direction.x) || !IsFinite(direction.y)
                || !IsFinite(swordForce)
                || (uint)category > (uint)DamageCategory.Unstoppable) return;
            int damageTypes;
            bool glitter;
            if (!TryReadEnemyHitEffects(packet, connection.assignedSlot, damage, out damageTypes, out glitter)) return;
            bool corpse = (BitConverter.ToInt32(packet, 28) & EnemyHitCorpse) != 0;
            HitHistory history;
            if (!hitHistories.TryGetValue(connection, out history))
            {
                history = new HitHistory();
                hitHistories[connection] = history;
            }
            byte[] oldAck;
            if (history.acknowledgements.TryGetValue(sequence, out oldAck))
            {
                ReplyToEnemyHit(oldAck, source, connection);
                return;
            }
            int age = history.hasHighest ? unchecked((int)(history.highest - sequence)) : -1;
            if ((history.hasHighest && age >= history.seen.Length) || history.seen[sequence % 2048] == sequence)
            {
                if (history.queued.Contains(sequence)) ReplyToEnemyHit(null, source, connection, sequence);
                else ReplyToEnemyHit(BuildHitAck(sequence, id, 0f, 0f), source, connection);
                return;
            }
            float applied = 0f;
            float remaining = 0f;
            string[] devolverTargets = ReadDevolverTargets(packet);
            FreezeHitAction[] freezeActions = ReadFreezeHitActions(packet);
            // 主机**收到的**命中请求与它为什么不能落地，各记一笔。没有这一组计数时，
            // "客户端说打中了、主机说没这回事"只能靠猜（实测 `20260918-140413-641`：
            // 子弹已经到主机了，伤害链一点动静都没有，所有既有计数器都还是 0）。
            hostHitRequestsReceived++;
            EnemyState enemy;
            if (enemyStates.TryGetValue(id, out enemy) && enemy.actor != null && enemy.floor == hostFloorCounter
                && enemy.actor.healthHaver != null && (nativeNativeRoomDamage || nativeBlackHoleNova || nativeInstantSingle || !enemy.actor.healthHaver.IsDead)
                && (nativeNativeRoomDamage || (nativeInstantSingle ? enemy.actor.IsNormalEnemy && enemy.actor.isActiveAndEnabled
                    : nativePlayerInstantEffect || nativePlayerKnife ? enemy.actor.IsNormalEnemy
                    : nativePlayerLifeOrbBurst || nativeBlackHoleNova ? enemy.actor.IsNormalEnemy && !enemy.actor.IsGone
                    : nativePlayerExplosion || nativePlayerChainLightning ? enemy.actor.HasBeenEngaged
                    : !enemy.actor.IsGone && enemy.actor.specRigidbody != null && enemy.actor.specRigidbody.enabled
                        && enemy.actor.specRigidbody.CollideWithOthers)))
            {
                PixelCollider collider = null;
                ushort colliderIndex = BitConverter.ToUInt16(packet, 10);
                if (colliderIndex != ushort.MaxValue)
                {
                    SpeculativeRigidbody body = enemy.actor.specRigidbody;
                    if (body == null || colliderIndex >= body.PixelColliders.Count) return;
                    collider = body.PixelColliders[colliderIndex];
                }
                HealthHaver health = enemy.actor.healthHaver;
                if (hostHitBudget <= 0)
                {
                    DeferredHostHitQueue queue = DeferredHitQueueFor(connection);
                    if (deferredHostHitCount >= HostHitQueueCapacity
                        || queue.hits.Count >= HostHitQueueCapacityPerConnection)
                    {
                        // Do not accept work that cannot be held: no
                        // acknowledgement is sent, the client retries, and the
                        // overload is visible instead of silent (plan 7.2).
                        hostHitsQueueRejected++;
                        return;
                    }
                    // Over this frame's allowance: accept and queue the
                    // validated request; it is applied and acknowledged within
                    // the next frames.
                    DeferredHostHit deferred = new DeferredHostHit();
                    deferred.sequence = sequence;
                    deferred.id = id;
                    deferred.colliderIndex = BitConverter.ToUInt16(packet, 10);
                    deferred.flags = packet[6];
                    deferred.damage = damage;
                    deferred.direction = direction;
                    deferred.swordForce = swordForce;
                    deferred.devolverTargets = devolverTargets;
                    deferred.freezeActions = freezeActions;
                    deferred.damageTypes = damageTypes;
                    deferred.glitter = glitter;
                    deferred.corpse = corpse;
                    deferred.category = category;
                    deferred.source = source;
                    deferred.connection = connection;
                    deferred.receivedAt = Time.unscaledTime;
                    queue.hits.Enqueue(deferred);
                    deferredHostHitCount++;
                    history.seen[sequence % 2048] = sequence;
                    if (!history.hasHighest || unchecked((int)(sequence - history.highest)) > 0)
                        history.highest = sequence;
                    history.hasHighest = true;
                    history.queued.Add(sequence);
                    hostHitsDeferred++;
                    if (deferredHostHitCount > hostHitsQueueMax) hostHitsQueueMax = deferredHostHitCount;
                    ReplyToEnemyHit(null, source, connection, sequence);
                    return;
                }
                history.seen[sequence % 2048] = sequence;
                if (!history.hasHighest || unchecked((int)(sequence - history.highest)) > 0)
                    history.highest = sequence;
                history.hasHighest = true;
                float before = health.GetCurrentHealth();
                combatState.preHitHealth = before;
                float personal;
                RemoteHitDamage previousDamage = remoteHitDamage;
                remoteHitDamage = new RemoteHitDamage { target = health, origin = connection.originBinding, sequence = sequence };
                int previousSlot = applyingHitSlot;
                combatHitScope.BeginHit(connection.assignedSlot);
                long inlineApplyStart = profileClock.ElapsedTicks;
                try
                {
                    ApplyRemoteGlitter(enemy.actor, glitter);
                    if (damage > 0f || (!nativeDevolver && !nativeFreeze && !explosionFreeze && !nativeNativeRoomDamage)) ApplyRemoteEnemyDamage(health, damage, nativeInstantSingle ? Vector2.zero : direction, nativeBlueGuonOrbital ? string.Empty
                        : nativePlayerExplosion ? StringTableManager.GetEnemiesString("#EXPLOSION")
                            : nativePlayerChainLightning ? "Chain Lightning"
                                : nativePlayerInstantEffect || nativeBlackHoleNova ? "projectile"
                                : nativePlayerKnife ? "Knife Shield" : RemoteHitSource(connection.assignedSlot),
                        (CoreDamageTypes)damageTypes, category,
                        (packet[6] & 1) != 0, collider, (packet[6] & 2) != 0, packet[6]);
                    if (nativePlayerSword && enemy.actor.knockbackDoer)
                        enemy.actor.knockbackDoer.ApplyKnockback(direction, swordForce);
                    if (nativeInstantSingle && swordForce != 0f && enemy.actor.knockbackDoer)
                        enemy.actor.knockbackDoer.ApplyKnockback(direction, swordForce);
                }
                finally
                {
                    personal = remoteHitDamage.personal;
                    remoteHitDamage = previousDamage;
                    combatHitScope.RestoreHit(previousSlot);
                }
                remaining = health.GetCurrentHealth();
                combatState.postHitHealth = remaining;
                applied = Mathf.Max(0f, before - remaining);
                if (applied > 0f) enemyHitsApplied++;
                if (corpse && applied > 0f) ConvertRemoteCorpse(health, before, direction);
                ApplyRemoteDevolver(enemy.actor, devolverTargets, connection.assignedSlot);
                if (!nativePlayerExplosion || !enemy.actor.IsGone)
                    ApplyRemoteFreezeHits(enemy.actor, freezeActions, connection.assignedSlot);
                double inlineApplyMs = ProfileSeconds(profileClock.ElapsedTicks - inlineApplyStart) * 1000.0;
                // R12（计划 14.3.3）：权威端应用过的命中序数——冻结表的 `commitCut`。
                appliedHitOrdinal++;
                hostHitBudget--;
                // **必须在这里收尾**：落地过请求就不能再往下走——末尾那段是"主机认得但没法落地"
                // 的兜底，它会再发一个 `applied=0` 的确认并把真实结果覆盖掉（存储槽是同一个
                // sequence）。实测 `20260918-140813-414`：主机血 60→54→48→42，伤害确实落地，
                // 客户端却始终收到"打了 0 点"，`authoritative damage by B (shots=3)` 四端同红。
                ReplyFinalHit(history, sequence, id, applied, remaining, source, connection, personal);
                // P1-1: the index/query half is the whole handler minus the native call.
                double inlineTotalMs = ProfileSeconds(profileClock.ElapsedTicks - combatHitStart) * 1000.0;
                double inlineIndexMs = inlineTotalMs - inlineApplyMs;
                if (inlineIndexMs < 0.0) inlineIndexMs = 0.0;
                ProfileCombatHit(inlineApplyMs, inlineIndexMs);
                return;
            }
            // Reached for a request the host can answer but not apply (no live
            // enemy): it is accepted as a no-op and joins the history so a
            // replay is answered from the stored acknowledgement instead of
            // being re-evaluated.
            // 走到这里说明主机认得这条请求但**没有可落地的活敌人**，或者在落地那一步抛了异常：
            // 把原因细分记下来，下次就能一眼看出是"这个 id 主机根本没有"还是"有但已经不活了/楼层不对"。
            // 注意这一段的语义是"没落地"——落地成功的请求在上面就已经 return 了，
            // 不会走到这里（早先版本会一路走到末尾，于是"落地成功"也被记成"未落地"）。
            if (enemy == null) hostHitNoSuchEnemy++;
            else if (enemy.floor != hostFloorCounter) hostHitWrongFloor++;
            else if (enemy.actor == null || enemy.actor.IsGone) hostHitActorGone++;
            else if (enemy.actor.healthHaver == null || enemy.actor.healthHaver.IsDead) hostHitEnemyDead++;
            else if (enemy.actor.specRigidbody == null || !enemy.actor.specRigidbody.enabled
                || !enemy.actor.specRigidbody.CollideWithOthers) hostHitNoCollider++;
            else
            {
                // 条件全过还是没落地：`ApplyDamage` 抛了异常（被上面 `finally` 吃掉），
                // 于是 `preHitHealth` 还是上一次的值。把前后血量与本次伤害记下来。
                hostHitUnexplained++;
                hostHitUnexplainedLast = "pre=" + combatState.preHitHealth.ToString("0.##", CultureInfo.InvariantCulture)
                    + " post=" + combatState.postHitHealth.ToString("0.##", CultureInfo.InvariantCulture)
                    + " dmg=" + damage.ToString("0.##", CultureInfo.InvariantCulture)
                    + " seq=" + sequence;
            }
            history.seen[sequence % 2048] = sequence;
            if (!history.hasHighest || unchecked((int)(sequence - history.highest)) > 0)
                history.highest = sequence;
            history.hasHighest = true;
            ReplyFinalHit(history, sequence, id, applied, remaining, source, connection);
        }

        // Drains queued hit applications under the same per-frame allowance, so a
        // burst is spread over frames instead of landing in one.  Dedup ran before
        // queueing, so every deferred request is applied exactly once.  The
        // rotation takes one hit per connection per pass (plan 7.1).
        private void DrainDeferredHostHits(int budget)
        {
            if (deferredHostHitCount == 0) return;
            collectingHitReplies = true;
            try { DrainHitRecords(budget); }
            finally { FlushHitReplies(); }
        }

        private void DrainHitRecords(int budget)
        {
            while (budget > 0 && deferredHostHitCount > 0)
            {
                DeferredHostHit hit;
                if (!DequeueFairHit(out hit)) return;
                budget--;
                hostHitsAppliedDeferred++;
                long deferredStart = profileClock.ElapsedTicks;
                double deferredApplyMs = 0.0;
                EnemyState enemy;
                float applied = 0f;
                float remaining = 0f;
                float personal = 0f;
                HitHistory history = null;
                bool nativePlayerExplosion = (hit.flags & 0xFC) == EnemyHitNativePlayerExplosion;
                bool nativePlayerChainLightning = (hit.flags & 0xFC) == EnemyHitNativePlayerChainLightning;
                bool nativePlayerLifeOrbBurst = (hit.flags & 0xFC) == EnemyHitNativePlayerLifeOrbBurst;
                bool nativeBlackHoleNova = (hit.flags & 0xFC) == 0x38;
                bool nativeInstantSingle = (hit.flags & 0xFC) == 0x3C;
                bool nativePlayerInstantEffect = (hit.flags & 0xFC) == EnemyHitNativePlayerInstantEffect;
                bool nativeWolf = (hit.flags & 0xFC) == EnemyHitWolf;
                bool nativeBlueGuonOrbital = (hit.flags & 0xFC) == EnemyHitNativeBlueGuon;
                bool nativeNativeRoomDamage = nativeWolf || nativeBlueGuonOrbital;
                bool nativePlayerKnife = (hit.flags & EnemyHitNativePlayerKnife) != 0;
                if (enemyStates.TryGetValue(hit.id, out enemy) && enemy.actor != null
                    && enemy.floor == hostFloorCounter && enemy.actor.healthHaver != null
                    && (nativeNativeRoomDamage || nativeBlackHoleNova || nativeInstantSingle || !enemy.actor.healthHaver.IsDead)
                    && (nativeNativeRoomDamage || (nativeInstantSingle ? enemy.actor.IsNormalEnemy && enemy.actor.isActiveAndEnabled
                        : nativePlayerInstantEffect || nativePlayerKnife ? enemy.actor.IsNormalEnemy
                        : nativePlayerLifeOrbBurst || nativeBlackHoleNova ? enemy.actor.IsNormalEnemy && !enemy.actor.IsGone
                        : nativePlayerExplosion || nativePlayerChainLightning ? enemy.actor.HasBeenEngaged
                        : !enemy.actor.IsGone && enemy.actor.specRigidbody != null && enemy.actor.specRigidbody.enabled
                            && enemy.actor.specRigidbody.CollideWithOthers)))
                {
                    PixelCollider collider = null;
                    SpeculativeRigidbody body = enemy.actor.specRigidbody;
                    if (hit.colliderIndex != ushort.MaxValue)
                    {
                        if (body == null || hit.colliderIndex >= body.PixelColliders.Count) collider = null;
                        else collider = body.PixelColliders[hit.colliderIndex];
                    }
                    HealthHaver health = enemy.actor.healthHaver;
                    float before = health.GetCurrentHealth();
                    RemoteHitDamage previousDamage = remoteHitDamage;
                    remoteHitDamage = new RemoteHitDamage { target = health, origin = hit.connection != null ? hit.connection.originBinding : 0,
                        sequence = hit.sequence };
                    int previousSlot = applyingHitSlot;
                    combatHitScope.BeginHit(hit.connection != null ? hit.connection.assignedSlot : -1);
                    long deferredApplyStart = profileClock.ElapsedTicks;
                    try
                    {
                        ApplyRemoteGlitter(enemy.actor, hit.glitter);
                        if (hit.damage > 0f || (hit.devolverTargets == null && hit.freezeActions == null)) ApplyRemoteEnemyDamage(health, hit.damage, nativeInstantSingle ? Vector2.zero : hit.direction,
                            nativeBlueGuonOrbital ? string.Empty
                                : nativePlayerExplosion ? StringTableManager.GetEnemiesString("#EXPLOSION")
                                    : nativePlayerChainLightning ? "Chain Lightning"
                                        : nativePlayerInstantEffect || nativeBlackHoleNova ? "projectile"
                                        : nativePlayerKnife ? "Knife Shield"
                                        : RemoteHitSource(hit.connection != null ? hit.connection.assignedSlot : -1),
                            (CoreDamageTypes)hit.damageTypes, hit.category,
                            (hit.flags & 1) != 0, collider, (hit.flags & 2) != 0, hit.flags);
                        if ((hit.flags & EnemyHitNativePlayerSword) != 0 && enemy.actor.knockbackDoer)
                            enemy.actor.knockbackDoer.ApplyKnockback(hit.direction, hit.swordForce);
                        if (nativeInstantSingle && hit.swordForce != 0f && enemy.actor.knockbackDoer)
                            enemy.actor.knockbackDoer.ApplyKnockback(hit.direction, hit.swordForce);
                    }
                    finally
                    {
                        personal = remoteHitDamage.personal;
                        remoteHitDamage = previousDamage;
                        combatHitScope.RestoreHit(previousSlot);
                    }
                    // P1-1: only the native call is the "ApplyDamage" half; the index/query
                    // half is the whole deferred item minus this call.
                    remaining = health.GetCurrentHealth();
                    applied = Mathf.Max(0f, before - remaining);
                    if (applied > 0f) enemyHitsApplied++;
                    if (hit.corpse && applied > 0f) ConvertRemoteCorpse(health, before, hit.direction);
                    ApplyRemoteDevolver(enemy.actor, hit.devolverTargets,
                        hit.connection != null ? hit.connection.assignedSlot : -1);
                    if (!nativePlayerExplosion || !enemy.actor.IsGone)
                        ApplyRemoteFreezeHits(enemy.actor, hit.freezeActions,
                            hit.connection != null ? hit.connection.assignedSlot : -1);
                    deferredApplyMs = ProfileSeconds(profileClock.ElapsedTicks - deferredApplyStart) * 1000.0;
                    // 延后应用的那一批同样算"业已提交"：冻结发生在它们之前就必须标不完整。
                    appliedHitOrdinal++;
                }
                if (hit.connection != null && hitHistories.TryGetValue(hit.connection, out history))
                    history.queued.Remove(hit.sequence);
                ReplyFinalHit(history, hit.sequence, hit.id, applied, remaining, hit.source, hit.connection, personal);
                // ApplyDamage is the expensive part of a hit request and it runs
                // here, outside the pump: its wall time joins the receive
                // distribution and the transaction's own queue latency.
                double deferredTotalMs = ProfileSeconds(profileClock.ElapsedTicks - deferredStart) * 1000.0;
                PerfDeferredWork(deferredTotalMs, "enemy-hit");
                // P1-1: split the item into the native call and everything around it.
                double deferredIndexMs = deferredTotalMs - deferredApplyMs;
                if (deferredIndexMs < 0.0) deferredIndexMs = 0.0;
                ProfileCombatHit(deferredApplyMs, deferredIndexMs);
                PerfBusinessApplied(hit.receivedAt, "enemy-hit");
            }
        }

        // Enemy IDs restart on each floor. Retain the run's dedup and reply
        // history, but no deferred work or outstanding claims on the old IDs.
        private void ClearDeferredHostHits()
        {
            foreach (HitHistory history in hitHistories.Values) history.queued.Clear();
            deferredHostHitQueues.Clear();
            deferredHostHitCount = 0;
            deferredHostHitCursor = 0;
        }

        // Drops a departing connection's deferred hit queue.  The pending hits
        // belong to that peer's authority window; applying them after the peer
        // is gone would damage enemies without a requester (review P1-02).
        private void DiscardHostHitQueue(Peer connection)
        {
            HitHistory history;
            if (hitHistories.TryGetValue(connection, out history)) history.queued.Clear();
            for (int i = deferredHostHitQueues.Count - 1; i >= 0; i--)
            {
                if (deferredHostHitQueues[i].connection != connection) continue;
                deferredHostHitCount -= deferredHostHitQueues[i].hits.Count;
                if (deferredHostHitCount < 0) deferredHostHitCount = 0;
                deferredHostHitQueues.RemoveAt(i);
                if (deferredHostHitCursor >= deferredHostHitQueues.Count)
                    deferredHostHitCursor = 0;
            }
        }

        private void ReplyFinalHit(HitHistory history, uint sequence, int id, float applied, float remaining,
            PeerHandle source, Peer connection, float personal = 0f)
        {
            byte[] packet = null;
            if (history != null && history.order.Count == history.seen.Length)
            {
                uint oldest = history.order.Dequeue();
                packet = history.acknowledgements[oldest];
                history.acknowledgements.Remove(oldest);
                // An earlier retry in this same batch may still own the evicted reply.
                for (int i = 0; i < combatState.hitReplies.Count; i++)
                    if (combatState.hitReplies[i].bytes == packet) { packet = null; break; }
            }
            packet = BuildHitAck(sequence, id, applied, remaining, personal, packet);
            if (history != null)
            {
                history.acknowledgements[sequence] = packet;
                history.order.Enqueue(sequence);
            }
            ReplyToEnemyHit(packet, source, connection);
        }

        private static byte[] BuildHitAck(uint sequence, int id, float applied, float remaining, float personal = 0f, byte[] packet = null)
        {
            if (packet == null) packet = new byte[EnemyHitBatchAckWire.SingleSize];
            WriteCombatUInt32(packet, 0, Magic);
            WriteCombatUInt32(packet, 4, MsgEnemyHitAck);
            WriteCombatUInt32(packet, 8, sequence);
            WriteCombatSingle(packet, 12, applied);
            WriteCombatSingle(packet, 16, remaining);
            WriteCombatUInt16(packet, 20, (ushort)id);
            WriteCombatSingle(packet, 22, applied > 0f ? personal : 0f);
            return packet;
        }

        // The ACK dispatcher removes the pending request by its sequence.  Keep
        // this a named member so the real branch is exercised by the fixture
        // instead of a fixture-side dictionary removal.
        private void HandleEnemyHitAck(byte[] data)
        {
            if (combatHitScope.Ack.sequence != 0)
            {
                PendingEnemyHit owner = combatHitScope.Ack.owner;
                if (owner != null && owner.bossHit && BitConverter.ToSingle(data, 12) > 0f && BitConverter.ToSingle(data, 16) <= 0f)
                    LogBoth("BOSS-HIT-ACK floor=" + owner.floor + " slot=" + owner.slot + " origin=" + owner.origin
                        + " seq=" + owner.sequence + " enemy=" + BitConverter.ToUInt16(data, 20)
                        + " flags=" + owner.hitFlags + " heldGun=" + owner.heldGun + " scopedGun=" + owner.scopedGun);
                if (owner != null && owner.confirmSharkImpact != null) owner.confirmSharkImpact(data);
                RetireIfCurrent(combatHitScope.Ack);
                return;
            }
            // Queue receipts have no terminal owner, including in the three
            // Harmony observers. A retry renews only still-live, sent tickets.
            if (data.Length < 32 || data[4] != MsgEnemyHitAck || data[5] != 0
                || data[6] > 32 || data[7] != ProtocolRevision || data.Length != 28 + 4 * data[6]
                || BitConverter.ToUInt32(data, 8) != 0 || BitConverter.ToUInt32(data, 12) != 0
                || BitConverter.ToUInt32(data, 16) != 0 || BitConverter.ToUInt32(data, 20) != LocalOriginBinding()
                || BitConverter.ToInt32(data, 24) != myFloor) return;
            // 3 x 256 / 4 at 30 Hz = 6.4 s. One receipt covers that tail;
            // slower hosts keep renewing it through the normal retry loop.
            float expires = Time.unscaledTime + 8f;
            for (int p = 28; p < data.Length; p += 4)
            {
                PendingEnemyHit hit;
                if (pendingEnemyHits.TryGetValue(BitConverter.ToUInt32(data, p), out hit)
                    && !hit.held && hit.initialIndex < 0 && HitSessionMatches(hit))
                    hit.expires = expires;
            }
        }

        private void TickCombat(float dt)
        {
            // The backlog keeps its own share so it still makes progress while a
            // burst keeps consuming the inline allowance.
            if (!IsClient) DrainDeferredHostHits(HostHitsPerFrameDrain);
            if (IsClient) TickPendingEnemyHits();
            else if (hosting && sessionStarted && !settlementFinalized)
            {
                if (combatProgress.TakeSnapshotIfDue(dt, StatsSnapshotSeconds))
                {
                    // R11（计划 14.3.1）：目标约 1 Hz，且只发**变化过**的记录（每若干拍来一次全量，
                    // 让丢包只会晚一拍、不会永久留一个旧值）。
                    BroadcastRunStats();
                }
            }
            // 用户实机（2026-09-20）：副本的整套视觉栈（枪 + 枪描边 + 手）跟着权威端开关。
            // 幂等：只在状态真的变了的时候落 renderer（见 `TickReplicaVisualStack`）。
            TickReplicaVisualStack(dt);
        }

        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats))
            {
                stats = new PlayerRunStats();
                runStats[slot] = stats;
                combatProgress.RecordStatsChange();
            }
            // R12（计划 14.3.2）：记录归**身份**所有，槽位只是显示位置。座位换了主人
            // （解析出来的身份和记录自己的身份不一样）时，旧记录搬进历史并保留，新主人拿一条
            // 全新的空记录——"slot 换人不继承旧贡献"就是这一处，别的入口都从这里取记录。
            Guid owner = ParticipantForSlot(slot);
            if (owner != Guid.Empty && stats.participantId != Guid.Empty && stats.participantId != owner)
            {
                RetireParticipantStats(slot, stats);
                stats = new PlayerRunStats();
                runStats[slot] = stats;
                statsInheritanceBlocked++;
                combatProgress.RecordStatsChange();
            }
            if (owner != Guid.Empty && stats.participantId != owner)
            {
                stats.participantId = owner;
                combatProgress.RecordStatsChange();
            }
            stats.slot = slot;
            // 离局保留：身份还认得出、座位不在了，记录照样留着（`departed` 只描述状态，
            // 没有任何一条路径会因为它是 true 就把数字清掉）。标志位是记录**内容**的一部分，
            // 变了也得算一次变化，否则"这个人刚离局"要等到下一次全量刷新才传得出去。
            bool present = CoopSlotConnected(slot);
            if (stats.departed != !present)
            {
                stats.departed = !present;
                combatProgress.RecordStatsChange();
            }
            if (stats.participantId != Guid.Empty)
            {
                Guid known;
                if (!statsSlotOwners.TryGetValue(slot, out known) || known != stats.participantId)
                    statsSlotOwners[slot] = stats.participantId;
            }
            byte character = 255;
            if (slot == 0 && GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null)
                character = (byte)GameManager.Instance.PrimaryPlayer.characterIdentity;
            Peer player;
            if (slot != 0 && remotePlayers.TryGetValue(slot, out player) && player.hasIdentity) character = player.charIdentity;
            if (character != 255 && stats.character != character)
            {
                stats.character = character;
                combatProgress.RecordStatsChange();
            }
            return stats;
        }

        // 一条记录的主人换了人（或者记录要离开现役表）：把它的数字放进历史表，按**身份**存。
        // 独立克隆：座位新主人的改动不影响历史，原身份的延迟伤害仍可入账。
        private void RetireParticipantStats(int slot, PlayerRunStats stats)
        {
            if (stats == null || stats.participantId == Guid.Empty) return;
            PlayerRunStats known;
            if (participantHistory.TryGetValue(stats.participantId, out known) && known != null
                && unchecked((int)(known.revision - stats.revision)) > 0)
                stats = known;
            PlayerRunStats retired = CloneRunStats(stats);
            retired.slot = slot;
            retired.departed = true;
            retired.retired = true;
            participantHistory[stats.participantId] = retired;
            combatState.statsRetainedRecords++;
            statsRetiredDirty = true;
            LogBoth("Participant record retained: " + stats.participantId.ToString("N") + " slot=" + slot
                + " damage=" + stats.damageDealt.ToString("F1", CultureInfo.InvariantCulture)
                + " kills=" + stats.kills + " taken=" + stats.damageTaken.ToString("F1", CultureInfo.InvariantCulture));
        }

        // 现役表 → 历史表：每一拍的现役记录都按身份镜像一份，于是"这个参与者这一局一共打了多少"
        // 和它此刻坐哪张椅子无关；座位空掉之后现役记录仍在那里（保留），历史里那一份也不会被抹掉。
        private void MirrorParticipantHistory()
        {
            foreach (KeyValuePair<int, PlayerRunStats> pair in runStats)
            {
                PlayerRunStats stats = pair.Value;
                if (stats == null || stats.participantId == Guid.Empty) continue;
                PlayerRunStats mirror = CloneRunStats(stats);
                mirror.slot = pair.Key;
                participantHistory[stats.participantId] = mirror;
            }
        }

        private List<PlayerRunStats> RetiredParticipantRecords()
        {
            combatState.statsRetiredScratch.Clear();
            foreach (KeyValuePair<Guid, PlayerRunStats> pair in participantHistory)
            {
                PlayerRunStats live;
                if (runStats.TryGetValue(pair.Value.slot, out live) && live != null
                    && live.participantId == pair.Key) continue;
                combatState.statsRetiredScratch.Add(pair.Value);
            }
            return combatState.statsRetiredScratch;
        }

        // R11（计划 14.4 的"房间"页签）：按房间记账。加害的那一具身体在**哪个房间**由它自己的
        // `ParentRoom` 决定（`GetRoomName()` 是原生给房间起的名字，夹具和 boss assembly 的日志
        // 用的都是它），所以"这笔伤害算哪个房间"不需要另造一套坐标。只统计有实际伤害/击杀的
        // 房间——走过的空房间不进表（那是"访问记录"，不是账）。
        // 一条记录里的"某个房间那一份"：房间名 + 该房间的伤害/击杀/首领数。
        private sealed class RoomLedgerShare
        {
            public string room = "";
            // 原生份额保留房名；读回的份额另外保留线上身份（0 就是“其它房间”）。
            public ulong? wireRoom;
            public double damage;
            public double bossDamage;
            public int kills;
            public int bosses;
        }

        private sealed class RoomLedgerEntry
        {
            public string room = "";
            public double damage;
            public int kills;
            public int bosses;
        }

        private readonly Dictionary<string, RoomLedgerEntry> roomLedger =
            new Dictionary<string, RoomLedgerEntry>(StringComparer.Ordinal);
        private readonly List<string> roomLedgerOrder = new List<string>();
        private long roomLedgerEvents;
        private Dictionary<string, RoomLedgerEntry> frozenRoomLedger;
        private List<string> frozenRoomOrder;

        private static string RoomLedgerKey(HealthHaver health)
        {
            if (health == null) return "";
            AIActor actor = health.aiActor;
            if (actor == null) return "";
            RoomHandler room = actor.ParentRoom;
            if (room == null) return "";
            string name = room.GetRoomName();
            return string.IsNullOrEmpty(name) ? "" : name;
        }

        private RoomLedgerEntry RoomLedgerFor(string room)
        {
            RoomLedgerEntry entry;
            if (!roomLedger.TryGetValue(room, out entry))
            {
                entry = new RoomLedgerEntry();
                entry.room = room;
                roomLedger[room] = entry;
                roomLedgerOrder.Add(room);
            }
            return entry;
        }

        // 一笔落地的伤害：记在那个房间的账上。0 伤害（被完全挡住/免疫）不进账，也不给房间开户。
        // 诊断线（只在权威端冻结时打一次）：每个槽位带了几项房间份额、总伤害多少。房间页签在
        // 客户端上一旦对不上，第一个要看的就是"记录里到底有没有东西"。
        private void LogRunStatsShares()
        {
            if (!hosting || IsClient) return;
            StringBuilder text = new StringBuilder("Run stats shares at freeze:");
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats stats;
                if (!runStats.TryGetValue(slot, out stats) || stats == null) continue;
                double total = 0d, bossDamage = 0d;
                int kills = 0;
                for (int i = 0; i < stats.rooms.Count; i++)
                {
                    total += stats.rooms[i].damage;
                    bossDamage += stats.rooms[i].bossDamage;
                    kills += stats.rooms[i].kills;
                }
                text.Append(" [s").Append(slot).Append(" rooms=").Append(stats.rooms.Count)
                    .Append(" dmg=").Append(total.ToString("F1", CultureInfo.InvariantCulture))
                    .Append(" kills=").Append(kills).Append(" bosses=").Append(stats.bosses)
                    .Append(" dealt=").Append(stats.damageDealt.ToString("F1", CultureInfo.InvariantCulture))
                    .Append(" bossDamage=").Append(bossDamage.ToString("F1", CultureInfo.InvariantCulture))
                    .Append("]");
            }
            LogBoth(text.ToString());
        }

        private void RecordRoomHit(HealthHaver health, float applied, PlayerRunStats stats)
        {
            if (applied <= 0f) return;
            string room = RoomLedgerKey(health);
            if (room.Length == 0) return;
            RoomLedgerFor(room).damage += applied;
            // The caller owns this hit's attribution; ambient slots may already
            // belong to a nested hit or have been restored by the remote handler.
            if (stats != null)
            {
                RoomLedgerShare share = RoomShareFor(stats, room);
                share.damage += applied;
                if (health.IsBoss) share.bossDamage += applied;
            }
            roomLedgerEvents++;
            combatProgress.RecordStatsChange();
        }

        private static RoomLedgerShare RoomShareFor(PlayerRunStats stats, string room)
        {
            ulong? lookup = null;
            for (int i = 0; i < stats.rooms.Count; i++)
            {
                RoomLedgerShare existing = stats.rooms[i];
                if (existing.wireRoom.HasValue)
                {
                    if (!lookup.HasValue) lookup = RoomShareHash(room);
                    if (existing.wireRoom == lookup) return existing;
                }
                else if (existing.room == room) return existing;
            }
            RoomLedgerShare share = new RoomLedgerShare();
            share.room = room;
            stats.rooms.Add(share);
            return share;
        }

        private void NoteEnemyDeathCredit(HealthHaver health, DamageObservation observation)
        {
            if (!hosting || !sessionStarted || settlementFinalized || health == null
                || observation == null || observation.wasDead || !health.IsDead) return;
            EnemyState enemy;
            int id;
            if (!TryFindEnemy(health, out id, out enemy) || enemy != observation.enemy
                || enemy.floor != hostFloorCounter || enemy.deathObserved) return;
            // A later sweep must not consult another enemy's hit or a reused seat.
            // Empty identity is a confirmed but unattributed death, not a fallback.
            enemy.deathObserved = true;
            enemy.deathParticipant = observation.participantId;
            if (enemy.deathParticipant != Guid.Empty) nativeCombatDeathOwners[health] = enemy.deathParticipant;
            PlayerRunStats killer = FindRecordedParticipant(enemy.deathParticipant);
            if (killer == null && enemy.deathParticipant != Guid.Empty
                && observation.slot >= 0 && observation.slot <= MaxPeers
                && ParticipantForSlot(observation.slot) == enemy.deathParticipant)
                killer = GetRunStats(observation.slot);
            if (killer != null)
            {
                killer.kills++;
                killer.revision++;
                if (killer.retired) statsRetiredDirty = true;
                combatProgress.RecordStatsChange();
                combatProgress.MarkStatsBroadcastDirty();
            }
            if (verboseLogs || killer == null || health.IsBoss)
                LogBoth("STATS-DEATH floor=" + enemy.floor + " native=" + health.GetInstanceID()
                    + " participant=" + enemy.deathParticipant.ToString("N")
                    + " totalCredited=" + (killer != null) + " room=" + RoomLedgerKey(health) + " source=" + observation.source
                    + (health.IsBoss ? " enemy=" + id + " guid=" + enemy.guid + " slot=" + observation.slot
                        + " origin=" + observation.hitOrigin + " seq=" + observation.hitSequence
                        + " requested=" + observation.requestedDamage + " hpBefore=" + observation.healthBefore
                        + " hpAfter=" + health.GetCurrentHealth() + " max=" + health.GetMaxHealth() : ""));
            // The native body may disappear before the next host sweep.
            RecordEnemyRoomDeath(enemy, health, health.IsBoss);
        }

        private PlayerRunStats FindRecordedParticipant(Guid participant)
        {
            if (participant == Guid.Empty) return null;
            foreach (PlayerRunStats stats in runStats.Values)
                if (stats != null && stats.participantId == participant) return stats;
            PlayerRunStats retired;
            return participantHistory.TryGetValue(participant, out retired)
                && retired != null && retired.participantId == participant ? retired : null;
        }

        private readonly Dictionary<int, HealthHaver> recordedRoomDeathBodies = new Dictionary<int, HealthHaver>();
        private int recordedRoomDeathFloor = -1;

        private void RecordEnemyRoomDeath(EnemyState enemy, HealthHaver health, bool boss)
        {
            if (!hosting || !sessionStarted || settlementFinalized || enemy == null
                || enemy.floor != hostFloorCounter || enemy.roomDeathRecorded || health == null
                || enemy.actor == null || enemy.actor.healthHaver != health || !health.IsDead) return;
            if (recordedRoomDeathFloor != hostFloorCounter)
            {
                recordedRoomDeathBodies.Clear();
                recordedRoomDeathFloor = hostFloorCounter;
            }
            // EnemyState may be rebuilt after a native corpse is enabled again.
            int nativeId = health.GetInstanceID();
            HealthHaver recordedBody;
            if (recordedRoomDeathBodies.TryGetValue(nativeId, out recordedBody)
                && object.ReferenceEquals(recordedBody, health)) return;
            recordedRoomDeathBodies[nativeId] = health;
            enemy.roomDeathRecorded = true;
            PlayerRunStats killer = enemy.deathObserved ? FindRecordedParticipant(enemy.deathParticipant) : null;
            string room = RoomLedgerKey(health);
            RecordRoomKill(room, boss, killer);
            if (verboseLogs || boss || killer == null || room.Length == 0)
                LogBoth("STATS-ROOM-DEATH floor=" + enemy.floor + " native=" + nativeId
                    + " observed=" + enemy.deathObserved + " participant=" + enemy.deathParticipant.ToString("N")
                    + " room=" + room + " boss=" + boss);
        }

        // 一个敌人真的死了：击杀算它**死时所在**的房间；首领另外记一次（判据与结算的"首领数"
        // 同一处：`HealthHaver.IsBoss`）。
        private void RecordRoomKill(string room, bool boss, PlayerRunStats killer)
        {
            if (room.Length == 0) return;
            RoomLedgerEntry entry = RoomLedgerFor(room);
            entry.kills++;
            if (boss) entry.bosses++;
            // Only a confirmed lethal observation supplies a participant record.
            // Unobserved native deaths remain in the aggregate room ledger.
            if (killer != null)
            {
                RoomLedgerShare share = RoomShareFor(killer, room);
                share.kills++;
                if (boss) share.bosses++;
                killer.revision++;
                if (killer.retired) statsRetiredDirty = true;
            }
            roomLedgerEvents++;
            combatProgress.RecordStatsChange();
        }

        // 冻结：把房间账也拍一张只读快照，冻结之后结算面板读的就是它（和统计表一个纪律）。
        private void FreezeRoomLedger()
        {
            frozenRoomLedger = new Dictionary<string, RoomLedgerEntry>(StringComparer.Ordinal);
            frozenRoomOrder = new List<string>(roomLedgerOrder);
            for (int i = 0; i < roomLedgerOrder.Count; i++)
            {
                RoomLedgerEntry entry = roomLedger[roomLedgerOrder[i]];
                RoomLedgerEntry copy = new RoomLedgerEntry();
                copy.room = entry.room;
                copy.damage = entry.damage;
                copy.kills = entry.kills;
                copy.bosses = entry.bosses;
                frozenRoomLedger[entry.room] = copy;
            }
        }

        private void AccumulateParticipation()
        {
            float now = Time.unscaledTime;
            float previous = combatState.participationTickUnscaled;
            combatState.participationTickUnscaled = now;
            if (previous < 0f || now <= previous) return;
            float delta = now - previous;
            // 一次引擎侧长停顿（实测有过 39 秒的单帧）不能整段算成参战时间：超过几拍就只记几拍。
            float cap = StatsSnapshotSeconds * 4f;
            if (delta > cap) delta = cap;
            combatState.statsParticipationTicks++;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats stats = GetRunStats(slot);
                if (stats == null || stats.participantId == Guid.Empty) continue;
                if (!CoopSlotConnected(slot)) continue;
                stats.participation += delta;
                combatProgress.RecordStatsChange();
            }
        }

        private const int StatsEquipmentCapacity = 12 + StatsRecordSize - StatsEquipmentPageTransfer.Offset;
        private readonly EtgMultiplayerStatsEquipmentPageCore statsEquipmentPage = new EtgMultiplayerStatsEquipmentPageCore();
        // Current seats, the transmitted retired rows, and the frozen seats can coexist.
        // Cache by list content, not row object: each received record and history clone is short-lived.
        private readonly VitalsEquipmentWire.EncodedText[] statsSendEquipment =
            new VitalsEquipmentWire.EncodedText[2 * (MaxPeers + 1) + StatsMaxHistoryRecords];
        private int nextStatsSendEquipment;

        private string StatsWireEquipment(string text)
        {
            return StatsEquipmentPageTransfer.WireText(statsSendEquipment, ref nextStatsSendEquipment, pickupWireMap, text);
        }

        private readonly Dictionary<Guid, StatsEquipmentPageTransfer.Transfer<PlayerRunStats>> statsEquipment =
            new Dictionary<Guid, StatsEquipmentPageTransfer.Transfer<PlayerRunStats>>();
        private readonly Dictionary<int, StatsEquipmentPageTransfer.Transfer<PlayerRunStats>> settlementEquipment =
            new Dictionary<int, StatsEquipmentPageTransfer.Transfer<PlayerRunStats>>();

        private void SendStatsEquipment(PlayerRunStats stats, Guid settlement, uint revision, Action<byte[]> send)
        {
            int page = statsEquipmentPage.BeginPage(stats.participantId, stats.slot, settlement);
            string wireText = StatsWireEquipment(stats.cardItemsText);
            if (wireText == null) return; // Unavailable is not an authoritative empty inventory.
            int pages;
            int count = StatsEquipmentPageTransfer.PagesToSend(wireText, StatsEquipmentCapacity, ref page, out pages);
            for (int sent = 0; sent < count; sent++)
                send(StatsEquipmentPageTransfer.NextPage(MsgRunStats, stats.participantId, stats.slot, settlement,
                    revision, wireText, StatsEquipmentCapacity, pages, ref page));
            statsEquipmentPage.CommitPage(stats.participantId, stats.slot, settlement, page);
        }

        private void WriteRunStatsNetworkRecord(byte[] packet, int offset, int slot, PlayerRunStats stats)
        {
            WriteRunStatsRecord(packet, offset, slot, stats, true);
            StatsEquipmentPageTransfer.StatsEquipmentWrite32(packet, offset + StatsCardOffset + StatsCardItemsSize,
                unchecked((uint)stats.equipmentRevision));
        }

        private static PlayerRunStats ReadRunStatsNetworkRecord(byte[] packet, int offset)
        {
            PlayerRunStats stats = ReadRunStatsRecord(packet, offset, true);
            if (stats != null)
                stats.equipmentRevision = BitConverter.ToUInt32(packet, offset + StatsCardOffset + StatsCardItemsSize);
            return stats;
        }

        private void PreservePendingStatsEquipment(PlayerRunStats stats)
        {
            uint revision = stats.equipmentRevision;
            StatsEquipmentPageTransfer.Transfer<PlayerRunStats> transfer;
            PlayerRunStats previous;
            if (statsEquipment.TryGetValue(stats.participantId, out transfer) && transfer.HasText(revision))
                ApplyCardItemsText(stats, transfer.text);
            else if (runStats.TryGetValue(stats.slot, out previous) && previous.participantId == stats.participantId)
                ApplyCardItemsText(stats, previous.cardItemsText);
            else if (participantHistory.TryGetValue(stats.participantId, out previous))
                ApplyCardItemsText(stats, previous.cardItemsText);
            else ApplyCardItemsText(stats, "");
            stats.equipmentRevision = revision;
        }

        private void HandleStatsEquipment(byte[] packet)
        {
            Guid identity;
            if (StatsEquipmentPageTransfer.Receive(packet, StatsEquipmentCapacity, MaxPeers, pickupWireMap,
                statsEquipment, settlementEquipment, out identity)) ApplyReceivedStatsEquipment(identity);
        }

        private void ApplyReceivedStatsEquipment(Guid identity)
        {
            StatsEquipmentPageTransfer.Transfer<PlayerRunStats> transfer;
            if (!statsEquipment.TryGetValue(identity, out transfer) || transfer.text == null) return;
            bool nonEmpty = transfer.text.Length > 0;
            foreach (PlayerRunStats stats in runStats.Values)
                if (stats.participantId == identity && stats.equipmentRevision == transfer.revision)
                {
                    if (nonEmpty && object.ReferenceEquals(transfer.appliedLiveRow, stats)
                        && string.Equals(stats.cardItemsText, transfer.text, StringComparison.Ordinal))
                        continue;
                    ApplyCardItemsText(stats, transfer.text);
                    stats.equipmentRevision = transfer.revision;
                    transfer.appliedLiveRow = nonEmpty ? stats : null;
                }
            PlayerRunStats history;
            if (participantHistory.TryGetValue(identity, out history) && history.equipmentRevision == transfer.revision)
            {
                if (!nonEmpty || !object.ReferenceEquals(transfer.appliedHistoryRow, history)
                    || !string.Equals(history.cardItemsText, transfer.text, StringComparison.Ordinal))
                {
                    ApplyCardItemsText(history, transfer.text);
                    history.equipmentRevision = transfer.revision;
                    transfer.appliedHistoryRow = nonEmpty ? history : null;
                }
            }
        }

        private bool ApplySettlementEquipment(Guid settlement, uint revision, int slot, PlayerRunStats stats)
        {
            StatsEquipmentPageTransfer.Transfer<PlayerRunStats> transfer =
                StatsEquipmentPageTransfer.ForSettlement(settlementEquipment, slot, settlement);
            if (transfer == null || transfer.identity != stats.participantId || !transfer.HasText(revision)) return false;
            ApplyCardItemsText(stats, transfer.text);
            return true;
        }

        private void SendSettlementWithEquipment(Action<byte[]> send)
        {
            foreach (PlayerRunStats stats in settlementStats.Values)
                SendStatsEquipment(stats, settlementId, settlementRevision, send);
            send(finalSettlementPacket);
        }

        private void BroadcastRunStats()
        {
            if (!hosting || IsClient || !sessionStarted) return;
            AccumulateParticipation();
            RefreshCardData();
            for (int slot = 0; slot <= MaxPeers; slot++) GetRunStats(slot);
            MirrorParticipantHistory();
            // R11（计划 14.3.1）：只发**自上次发送以来变过**的记录；每 `StatsFullRefreshEvery` 拍
            // 或槽位集合变化时来一次全量。变化过的记录一条不落（不然丢包会让某一格永远停在旧值）。
            // R12（计划 14.3.2）：除了 4 张椅子，还要把历史里**已经不在场上的参与者**一起带走。
            // 退场记录也可能因延迟状态伤害再次变更，整拍或有变更时一并发送。
            combatState.statsSnapshotTick++;
            // 诊断：广播真跑了多少次、这一拍判定为"变化过"的记录有几条。
            // `post/attr` 都对而客户端仍读不到，就只可能是这一层没发出去（实测路径：
            // 20260918-141503-250 主机 `attr[slot=1 applied=6 tot=18]` 而四端判据全红）。
            statsBroadcasts++;
            bool full = (combatState.statsSnapshotTick % StatsFullRefreshEvery) == 0
                || combatState.lastStatsSlots != runStats.Count
                || combatState.lastStatsHistory != participantHistory.Count;
            List<int> slots = combatState.statsSendScratch;
            slots.Clear();
            foreach (KeyValuePair<int, PlayerRunStats> pair in runStats)
            {
                if (pair.Key < 0 || pair.Key > MaxPeers) continue;
                uint sent;
                bool changed = pair.Value.participantId == Guid.Empty
                    ? pair.Value.revision != 0
                    : !statsLastSentRevision.TryGetValue(pair.Value.participantId, out sent)
                        || sent != pair.Value.revision;
                if (!full && !changed) continue;
                slots.Add(pair.Key);
            }
            statsChangedRecordsLast += slots.Count;
            if (slots.Count > statsChangedRecordsMax) statsChangedRecordsMax = slots.Count;
            combatState.lastStatsSlots = runStats.Count;
            combatState.lastStatsHistory = participantHistory.Count;
            List<PlayerRunStats> retiredRecords = RetiredParticipantRecords();
            List<PlayerRunStats> retired = full || statsRetiredDirty ? retiredRecords : null;
            if (retired != null && retired.Count > StatsMaxHistoryRecords)
                retired = retired.GetRange(retired.Count - StatsMaxHistoryRecords, StatsMaxHistoryRecords);
            foreach (PlayerRunStats stats in runStats.Values)
            {
                uint sentEquip;
                if (full || stats.participantId == Guid.Empty
                    || !combatState.statsLastSentEquipRevision.TryGetValue(stats.participantId, out sentEquip)
                    || sentEquip != stats.equipmentRevision)
                {
                    SendStatsEquipment(stats, Guid.Empty, stats.equipmentRevision, value => BroadcastWorldPacket(value));
                    if (stats.participantId != Guid.Empty)
                        combatState.statsLastSentEquipRevision[stats.participantId] = stats.equipmentRevision;
                }
            }
            if (retired != null)
                foreach (PlayerRunStats stats in retired)
                {
                    uint sentEquip;
                    if (full || stats.participantId == Guid.Empty
                        || !combatState.statsLastSentEquipRevision.TryGetValue(stats.participantId, out sentEquip)
                        || sentEquip != stats.equipmentRevision)
                    {
                        SendStatsEquipment(stats, Guid.Empty, stats.equipmentRevision, value => BroadcastWorldPacket(value));
                        if (stats.participantId != Guid.Empty)
                            combatState.statsLastSentEquipRevision[stats.participantId] = stats.equipmentRevision;
                    }
                }
            if (slots.Count == 0 && (retired == null || retired.Count == 0)) return;
            // 现役记录先发、退场记录跟在同一包后面：接收端按标志位分流，包内的顺序只是一种约定。
            List<PlayerRunStats> records = combatState.statsRecordScratch;
            records.Clear();
            foreach (int slot in slots) records.Add(runStats[slot]);
            if (retired != null) records.AddRange(retired);
            int start = 0;
            while (start < records.Count)
            {
                int count = Math.Min(StatsMaxRecordsPerPacket, records.Count - start);
                byte[] packet = new byte[12 + count * StatsRecordSize];
                new StatsBytes { U32 = Magic }.Put32(packet, 0);
                packet[4] = MsgRunStats;
                packet[5] = full ? StatsFlagFull : (byte)0;
                packet[6] = (byte)count;
                // [7] 是协议号：接收端的信封闸门按它判版本。旧网关不查这一位，所以老代码从没写过它——
                // 这一版网关加上检查之后，少了它每一份快照都会被静默拒收（实测
                // `r1-20260918-032523-038`：三个客户端 `slots=0 received=0`，四端账本全空）。
                packet[7] = ProtocolRevision;
                new StatsBytes { U32 = statsRevision }.Put32(packet, 8);
                for (int i = 0; i < count; i++)
                {
                    PlayerRunStats record = records[start + i];
                    WriteRunStatsNetworkRecord(packet, 12 + i * StatsRecordSize, record.slot, record);
                    if (record.participantId == Guid.Empty) continue;
                    statsLastSentRevision[record.participantId] = record.revision;
                    if (record.retired) combatState.statsRetiredRecordsSent++;
                }
                BroadcastWorldPacket(packet);
                statsSnapshotsSent++;
                statsSnapshotBytes += packet.Length;
                statsRecordsSent += count;
                statsIdentitiesSent += count;
                if (full) statsFullSnapshots++;
                start += count;
            }
            statsRetiredDirty = false;
        }
        private readonly Dictionary<Guid, uint> statsLastSentRevision = new Dictionary<Guid, uint>();
        private bool statsRetiredDirty;

        private void HandleRunStats(byte[] packet)
        {
            if (packet[5] == StatsEquipmentPageTransfer.Flag)
            {
                HandleStatsEquipment(packet);
                return;
            }
            runStatsPacketsReceived++;
            if (settlementFinalized) { runStatsPacketsAfterFinal++; return; }
            uint revision = BitConverter.ToUInt32(packet, 8);
            // 包级闸门。R12（重启之后那条夹具断言暴露的缺陷）：原来只判"版本有没有前进"，
            // 于是**全量刷新**在接收端重置之后（新一局、重连、晚加入）也进不来——接收端的表会
            // 停在"只有后来变化过的那几条记录"这种半张表上，直到主机那边碰巧有人掉血
            // （实测 `20260918-055207-279`：重启后的新一局里 B/C/D 的 `runStats` 只剩 1 条，
            // 四端表结构不等）。全量包即便版本没变也要收：记录自己的版本闸门保证它只会补齐，
            // 不会把新值盖回旧值。
            if (hasReceivedStats)
            {
                int delta = unchecked((int)(revision - receivedStatsRevision));
                if (delta < 0) return;
            }
            Dictionary<int, PlayerRunStats> incoming = new Dictionary<int, PlayerRunStats>();
            Dictionary<Guid, PlayerRunStats> retiredIncoming = new Dictionary<Guid, PlayerRunStats>();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = 12 + i * StatsRecordSize;
                int slot = packet[offset];
                PlayerRunStats stats = ReadRunStatsNetworkRecord(packet, offset);
                // R12（计划 14.3.2）：退场记录按**身份**去重（它的槽位可能已经被别人坐了，
                // 按槽位判重会把现役的那一条顶掉）；现役记录仍然一槽一条。
                if (slot > MaxPeers || stats == null) return;
                PreservePendingStatsEquipment(stats);
                if (stats.retired)
                {
                    if (stats.participantId == Guid.Empty) return;
                    if (retiredIncoming.ContainsKey(stats.participantId)) return;
                    stats.slot = slot;
                    retiredIncoming[stats.participantId] = stats;
                    continue;
                }
                if (incoming.ContainsKey(slot)) return;
                incoming[slot] = stats;            }
            receivedStatsRevision = revision;
            hasReceivedStats = true;
            statsSnapshotsReceived++;
            // R11（计划 14.3.1）：按**记录自己的版本**收，旧的/重复的丢掉。只发变化的那些之后，
            // 一条没变的记录本来就不在包里，所以这里"没提到"不等于"归零"——保留上一份。
            foreach (KeyValuePair<int, PlayerRunStats> pair in incoming)
            {
                ApplyRunStatsRecord(pair.Value);
                ApplyReceivedStatsEquipment(pair.Value.participantId);
                statsRecordsApplied++;
            }
            foreach (KeyValuePair<Guid, PlayerRunStats> pair in retiredIncoming)
            {
                PlayerRunStats known;
                if (participantHistory.TryGetValue(pair.Key, out known) && known != null
                    && unchecked((int)(pair.Value.revision - known.revision)) <= 0) continue;
                participantHistory[pair.Key] = pair.Value;
                ApplyReceivedStatsEquipment(pair.Key);
                combatState.statsRetiredRecordsApplied++;
            }
        }

        // 现役记录落地。**身份不同就不接收**：座位换了主人时不是把别人的数字搬给新人，而是照
        // 主机说的把旧记录退进历史、给新身份一条空记录——"不继承"在接收端是同一个规则。
        private void ApplyRunStatsRecord(PlayerRunStats record)
        {
            statsApplyAttempts++;
            if (record == null) { statsApplyNull++; return; }
            int slot = record.slot;
            if (slot < 0 || slot > MaxPeers) return;
            PlayerRunStats existing;
            if (runStats.TryGetValue(slot, out existing) && existing != null)
            {
                // 无身份的记录只能落在同样无身份的座位上：它顶不掉一条有主人的记录。
                if (record.participantId == Guid.Empty && existing.participantId != Guid.Empty) return;
                if (record.participantId != Guid.Empty && existing.participantId != Guid.Empty
                    && existing.participantId != record.participantId)
                {
                    RetireParticipantStats(slot, existing);
                    statsInheritanceBlocked++;
                    runStats[slot] = record;
                    if (record.participantId != Guid.Empty)
                        participantHistory[record.participantId] = CloneRunStats(record);
                    statsIdentitiesApplied++;
                    return;
                }
                if (unchecked((int)(record.revision - existing.revision)) <= 0)
                {
                    statsApplyStale++;
                    statsApplyLast = "stale slot=" + slot + " rec=" + record.revision
                        + " have=" + existing.revision + " dmg="
                        + record.damageDealt.ToString("0.##", CultureInfo.InvariantCulture);
                    // 版本没有前进：**数值**保持本端已经更靠前的那些（客户端自己也在替本机记账，
                    // 两边各涨各的版本号，这是既有设计），但**离局标志**是权威端的状态，不是累计量——
                    // 它必须永远跟着权威端走。只按版本号收，客户端就永远看不到"这个人离局了"
                    // （实测 `20260918-044448-657`：B/D 等满 20 秒仍是 departed=False，
                    // 而权威端已经是 True）。
                    if (existing.departed != record.departed)
                    {
                        existing.departed = record.departed;
                        combatState.statsDepartureFlagUpdates++;
                    }
                    statsRecordsStale++;
                    return;
                }
            }
            if (record.participantId != Guid.Empty) statsIdentitiesApplied++;
            statsApplyLast = "ok slot=" + slot + " rev=" + record.revision + " dmg="
                + record.damageDealt.ToString("0.##", CultureInfo.InvariantCulture);
            runStats[slot] = record;
            if (record.participantId != Guid.Empty)
            {
                PlayerRunStats mirror = CloneRunStats(record);
                mirror.retired = false;
                participantHistory[record.participantId] = mirror;
            }
        }

        // Native byte order, like BitConverter and the corresponding stats readers.
        // The caller owns the complete header or has checked the whole record.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct StatsBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort U16;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint U32;
            [System.Runtime.InteropServices.FieldOffset(0)] public int I32;
            [System.Runtime.InteropServices.FieldOffset(0)] public float Single;
            [System.Runtime.InteropServices.FieldOffset(0)] public ulong U64;
            [System.Runtime.InteropServices.FieldOffset(0)] public double Double;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;
            [System.Runtime.InteropServices.FieldOffset(4)] private byte b4;
            [System.Runtime.InteropServices.FieldOffset(5)] private byte b5;
            [System.Runtime.InteropServices.FieldOffset(6)] private byte b6;
            [System.Runtime.InteropServices.FieldOffset(7)] private byte b7;

            public void Put16(byte[] dst, int at)
            {
                dst[at] = b0;
                dst[at + 1] = b1;
            }

            public void Put32(byte[] dst, int at)
            {
                Put16(dst, at);
                dst[at + 2] = b2;
                dst[at + 3] = b3;
            }

            public void Put64(byte[] dst, int at)
            {
                Put32(dst, at);
                dst[at + 4] = b4;
                dst[at + 5] = b5;
                dst[at + 6] = b6;
                dst[at + 7] = b7;
            }
        }

        // Sequential Guid matches ToByteArray on little-endian Mono only.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct StatsIdentityBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public Guid Value;
            [System.Runtime.InteropServices.FieldOffset(0)] public StatsBytes First;
            [System.Runtime.InteropServices.FieldOffset(8)] public StatsBytes Last;
        }

        // 固定头 56 字节：slot、character、标志位、保留一字节、记录自己的版本、四个累计值，
        // 16 字节**参与者身份**（R12 计划 14.3.2），末尾 4 字节**参战时长**（R11 计划 14.3.7）。
        // 容量**在这里**判：这条记录有好几个入口（快照、结算、checkpoint 编码），定宽缓冲漏改一次
        // 就是一次"编译通过、T06-01 也通过、只有 lifecycle 才炸"的静默回归（§11.90 实测两处）。
        private void WriteRunStatsRecord(byte[] packet, int offset, int slot, PlayerRunStats stats, bool network = false,
            string recoveryText = null, Func<int, int> recoveryCardId = null)
        {
            if (packet == null || offset < 0 || offset > packet.Length - StatsRecordSize)
                throw new ArgumentException("run stats record does not fit: length="
                    + (packet == null ? -1 : packet.Length) + " offset=" + offset);
            if (stats == null) throw new ArgumentNullException("stats");
            packet[offset] = (byte)slot;
            packet[offset + 1] = stats.character;
            packet[offset + 2] = (byte)((stats.departed ? StatsFlagDeparted : 0)
                | (stats.retired ? StatsFlagRetired : 0));
            packet[offset + 3] = 0;
            new StatsBytes { U32 = stats.revision }.Put32(packet, offset + 4);
            new StatsBytes { Double = stats.damageDealt }.Put64(packet, offset + 8);
            new StatsBytes { I32 = stats.kills }.Put32(packet, offset + 16);
            new StatsBytes { Double = stats.damageTaken }.Put64(packet, offset + 20);
            new StatsBytes { I32 = stats.deaths }.Put32(packet, offset + 28);
            new StatsBytes { I32 = stats.revives }.Put32(packet, offset + 32);
            if (BitConverter.IsLittleEndian)
            {
                StatsIdentityBytes id = new StatsIdentityBytes { Value = stats.participantId };
                id.First.Put64(packet, offset + StatsIdentityOffset);
                id.Last.Put64(packet, offset + StatsIdentityOffset + 8);
            }
            else Array.Copy(stats.participantId.ToByteArray(), 0, packet, offset + StatsIdentityOffset, 16);
            new StatsBytes { Single = stats.participation }.Put32(packet, offset + StatsParticipationOffset);
            // 按房间的份额：最多 `StatsMaxShares` 项，按伤害降序取前几项（一个房间里打得最多的
            // 那几间才是账；超出的部分并进"其它"这一项，绝不静默丢掉）。
            // 份额区从"参战时长之后"开始，且起点+整块必须仍在**这一条记录**之内——第一次实跑把
            // 起点写成了 `StatsParticipationOffset + 4`（= 56），而记录里的份额区其实从 56 起、
            // 到 `StatsRecordSize`（= 152）为止，于是每一次广播都抛
            // "Destination array was not long enough"（实测 `20260918-093112-343`：主机每拍的
            // 快照都抛，伤害记账整条链跟着断）。起点与容量都从常量算，不写字面量。
            WriteRunStatsShares(packet, offset + StatsSharesOffset, stats);
            WriteRunStatsCard(packet, offset + StatsCardOffset, stats, pickupWireMap, network,
                network ? StatsWireEquipment(stats.cardItemsText) : recoveryText, recoveryCardId);
        }

        // 卡片区：24 个 id（每个 2 字节，0 表示空位）+ 32 字节资源串（UTF-8，不足位补零）。
        private static void WriteRunStatsCard(byte[] packet, int offset, PlayerRunStats stats,
            CompatPickupWireMap map = null, bool network = false, string wireText = null, Func<int, int> recoveryCardId = null)
        {
            for (int i = 0; i < StatsMaxCardItems; i++)
            {
                int id = i < stats.cardItems.Count ? stats.cardItems[i] : 0;
                if (id != 0 && recoveryCardId != null) id = recoveryCardId(id);
                else if (network && id != 0) id = Math.Max(0, CompatEquipmentRefs.MapId(map, id, true));
                new StatsBytes { U16 = (ushort)(id & 0xFFFF) }.Put16(packet, offset + i * 2);
            }
            string items = wireText ?? (network ? "" : stats.cardItemsText) ?? "";
            int length = items.Length < StatsCardItemsTextBytes ? items.Length
                : Math.Max(0, items.LastIndexOf(',', StatsCardItemsTextBytes - 1));
            int textOffset = offset + StatsCardItemsSize;
            if (network)
            {
                // Wire equipment is decimal ASCII. Copy whole IDs directly, even when mapping made them wider.
                Encoding.ASCII.GetBytes(items, 0, length, packet, textOffset);
                Array.Clear(packet, textOffset + length, StatsCardItemsTextBytes - length);
            }
            else WriteCardText(packet, textOffset, StatsCardItemsTextBytes,
                length == items.Length ? items : items.Substring(0, length));
            WriteCardText(packet, offset + StatsCardItemsSize + StatsCardItemsTextBytes,
                StatsCardResourceBytes, stats.cardResources);
        }

        // 定长文本段：写成 UTF-8 + 结尾补零，读回来截到第一个零字节。两处（装备 id 串、资源串）
        // 共用，容量由调用点给，免得两边各写一遍出现"写 32 读 48"这种错位。
        private static void WriteCardText(byte[] packet, int offset, int capacity, string text)
        {
            for (int i = 0; i < capacity; i++) packet[offset + i] = 0;
            if (string.IsNullOrEmpty(text)) return;
            if (Encoding.UTF8.GetByteCount(text) < capacity)
            {
                Encoding.UTF8.GetBytes(text, 0, text.Length, packet, offset);
                return;
            }
            // Preserve the original byte cut even in the middle of a UTF-8 sequence.
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Array.Copy(bytes, 0, packet, offset, Math.Min(bytes.Length, capacity - 1));
        }

        private static string ReadCardText(byte[] packet, int offset, int capacity)
        {
            int length = 0;
            while (length < capacity && packet[offset + length] != 0) length++;
            return length == 0 ? "" : Encoding.UTF8.GetString(packet, offset, length);
        }

        private void WriteRunStatsShares(byte[] packet, int offset, PlayerRunStats stats)
        {
            double other = 0d, otherBossDamage = 0d;
            int otherKills = 0, otherBosses = 0;
            int written = 0;
            // 临时表每一拍都要清：它是 partial class 的常驻字段，上一次调用的份额会留下来
            // （记录一多就会写到记录区外面去——"Destination array was not long enough"）。
            combatState.statsShareScratch.Clear();
            for (int i = 0; i < stats.rooms.Count; i++)
                if (stats.rooms[i] != null) combatState.statsShareScratch.Add(stats.rooms[i]);
            combatState.statsShareScratch.Sort(StatsShareOrder);
            bool hasOverflow = combatState.statsShareScratch.Count > StatsMaxShares;
            for (int i = 0; i < combatState.statsShareScratch.Count; i++)
            {
                RoomLedgerShare share = combatState.statsShareScratch[i];
                // 已有的聚合桶不是独立房间；把它和本次溢出的房间一起写到最后一格。
                if (share.wireRoom == 0UL || (hasOverflow && written >= StatsMaxShares - 1))
                {
                    other += share.damage;
                    otherBossDamage += share.bossDamage;
                    otherKills += share.kills;
                    otherBosses += share.bosses;
                    continue;
                }
                int at = offset + written * StatsShareSize;
                new StatsBytes { U64 = share.wireRoom ?? RoomShareHash(share.room) }.Put64(packet, at);
                new StatsBytes { Single = (float)share.damage }.Put32(packet, at + 8);
                new StatsBytes { I32 = share.kills }.Put32(packet, at + 12);
                new StatsBytes { I32 = share.bosses }.Put32(packet, at + 16);
                new StatsBytes { Single = (float)share.bossDamage }.Put32(packet, at + 20);
                written++;
            }
            if (otherKills > 0 || otherBosses > 0 || other > 0f)
            {
                int at = offset + written * StatsShareSize;
                // 0 = "其它房间"这一格（一个真实的房间名哈希不会是 0，因为名字非空）。
                new StatsBytes { U64 = 0ul }.Put64(packet, at);
                new StatsBytes { Single = (float)other }.Put32(packet, at + 8);
                new StatsBytes { I32 = otherKills }.Put32(packet, at + 12);
                new StatsBytes { I32 = otherBosses }.Put32(packet, at + 16);
                new StatsBytes { Single = (float)otherBossDamage }.Put32(packet, at + 20);
                written++;
            }
            if (written < StatsMaxShares)
                Array.Clear(packet, offset + written * StatsShareSize, (StatsMaxShares - written) * StatsShareSize);
        }
        private static readonly Comparison<RoomLedgerShare> StatsShareOrder = StatsShareCompare;
        private static int StatsShareCompare(RoomLedgerShare a, RoomLedgerShare b)
        {
            return b.damage.CompareTo(a.damage);
        }

        // 房间名 → 8 字节哈希（FNV-1a）：定长、确定、四端一致；0 留给"其它房间"。
        private static ulong RoomShareHash(string room)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < room.Length; i++)
            {
                hash ^= room[i];
                hash *= 1099511628211UL;
            }
            return hash == 0UL ? 1UL : hash;
        }

        private static PlayerRunStats ReadRunStatsRecord(byte[] packet, int offset, bool network = false)
        {
            if (packet == null || offset < 0 || offset + StatsRecordSize > packet.Length) return null;
            PlayerRunStats stats = new PlayerRunStats();
            // 槽位是记录**自己**带的：落地的时候只看这一条记录属于哪个显示位置。
            // 忘了这一行，读回来的记录全都落在 slot 0 上——接收端的表最后只剩一条
            // （实测 `r1-20260918-042108-593`：三个客户端 `slots=1 set=[0:16.9]`）。
            stats.slot = packet[offset];
            stats.character = packet[offset + 1];
            stats.departed = (packet[offset + 2] & StatsFlagDeparted) != 0;
            stats.retired = (packet[offset + 2] & StatsFlagRetired) != 0;
            stats.revision = BitConverter.ToUInt32(packet, offset + 4);
            stats.damageDealt = BitConverter.ToDouble(packet, offset + 8);
            stats.kills = BitConverter.ToInt32(packet, offset + 16);
            stats.damageTaken = BitConverter.ToDouble(packet, offset + 20);
            stats.deaths = BitConverter.ToInt32(packet, offset + 28);
            stats.revives = BitConverter.ToInt32(packet, offset + 32);
            stats.participantId = ReadParticipantId(packet, offset + StatsIdentityOffset);
            stats.participation = BitConverter.ToSingle(packet, offset + StatsParticipationOffset);
            for (int i = 0; i < StatsMaxShares; i++)
            {
                int at = offset + StatsSharesOffset + i * StatsShareSize;
                ulong hash = BitConverter.ToUInt64(packet, at);
                float damage = BitConverter.ToSingle(packet, at + 8);
                int kills = BitConverter.ToInt32(packet, at + 12);
                int bosses = BitConverter.ToInt32(packet, at + 16);
                float bossDamage = BitConverter.ToSingle(packet, at + 20);
                if (hash == 0UL && damage == 0f && kills == 0 && bosses == 0 && bossDamage == 0f) continue;
                if (float.IsNaN(damage) || damage < 0f || damage > 1e12f
                    || float.IsNaN(bossDamage) || bossDamage < 0f || bossDamage > damage
                    || kills < 0 || bosses < 0 || bosses > kills) return null;
                RoomLedgerShare share = new RoomLedgerShare();
                // 冻结、续局和再次编码依靠完整标识，不从短显示名反推房间。
                share.wireRoom = hash;
                share.room = hash == 0UL
                    ? MenuText("Other Rooms", "其它房间")
                    : MenuText("Room #", "房间#") + hash.ToString("x16").Substring(0, 6);
                share.damage = damage;
                share.bossDamage = bossDamage;
                share.kills = kills;
                share.bosses = bosses;
                stats.rooms.Add(share);
            }
            int cardBase = offset + StatsCardOffset;
            // Network cards bind complete equipment pages before use; never install the
            // redundant fixed-size wire IDs as local inventory (including partial text).
            if (!network)
            {
                for (int i = 0; i < StatsMaxCardItems; i++)
                {
                    ushort id = BitConverter.ToUInt16(packet, cardBase + i * 2);
                    if (id != 0) stats.cardItems.Add(id);
                }
                stats.cardItemsText = ReadCardText(packet, cardBase + StatsCardItemsSize, StatsCardItemsTextBytes);
            }
            stats.cardResources = ReadCardText(packet,
                cardBase + StatsCardItemsSize + StatsCardItemsTextBytes, StatsCardResourceBytes);
            if (double.IsNaN(stats.damageDealt) || stats.damageDealt < 0d || stats.damageDealt > 1e12d
                || double.IsNaN(stats.damageTaken) || stats.damageTaken < 0d || stats.damageTaken > 1e12d
                || stats.kills < 0 || stats.deaths < 0 || stats.revives < 0
                || float.IsNaN(stats.participation) || stats.participation < 0f
                || stats.participation > 1e6f) return null;
            return stats;
        }

        private static PlayerRunStats CloneRunStats(PlayerRunStats source)
        {
            PlayerRunStats result = new PlayerRunStats {
                character = source.character, damageDealt = source.damageDealt,
                revision = source.revision,
                kills = source.kills, damageTaken = source.damageTaken,
                deaths = source.deaths, revives = source.revives,
                // 参战时长也要跟着克隆走：冻结表、历史表拿到的都必须是当时的那一刻的值，
                // 漏掉这一项就会看到"离队的人参战 0 秒"。
                participation = source.participation,
                equipmentRevision = source.equipmentRevision,
                bosses = source.bosses,
                participantId = source.participantId, departed = source.departed, slot = source.slot
            };
            // 卡片数据也要克隆（结算卡片读的是冻结那一刻的装备与资源）。
            for (int i = 0; i < source.cardItems.Count; i++) result.cardItems.Add(source.cardItems[i]);
            result.cardResources = source.cardResources;
            result.cardItemsText = source.cardItemsText;
            // 房间份额也要克隆（冻结表/历史表拿到的是当时那一刻的账）。
            for (int i = 0; i < source.rooms.Count; i++)
            {
                RoomLedgerShare share = source.rooms[i];
                if (share == null) continue;
                RoomLedgerShare copy = new RoomLedgerShare();
                copy.room = share.room;
                copy.wireRoom = share.wireRoom;
                copy.damage = share.damage;
                copy.bossDamage = share.bossDamage;
                copy.kills = share.kills;
                copy.bosses = share.bosses;
                result.rooms.Add(copy);
            }
            return result;
        }

        private void ResetCombatSession()
        {
            DelayedCombatOwnerPatch.ClearRecordedBuffOwners();
            healthEffectOwners.Clear();
            freezeHitOwners.Clear();
            statusDamageScope.ResetCombatParticipant();
            ClearPitSweepSessionState();
            ResetLocalWeaponSendState();
            ResetCoopSession();
            ResetPickupSession();
            ResetVitalsSession();
            spiceStageSync.ResetSession();
            foreach (Peer peer in peers.Values) { peer.spiceStage = 0; peer.spiceSequence = 0; }
            cloverGenerationReport.ResetSession();
            foreach (Peer peer in peers.Values)
            {
                peer.hasClover = peer.hasChestFriendship = peer.hasBankBag = false;
                peer.cloverSequence = 0;
            }
            ClearPendingEnemyHits();
            ClearDeferredHostHits();
            hitHistories.Clear();
            runStats.Clear();
            cardRefreshDiag.Length = 0;
            // 计划 14.4：HUD 作用域也要跟着会话走——换局/退出时重新采样原生可见性。
            ResetConsumablesHudSession();
            roomLedger.Clear();
            recordedRoomDeathBodies.Clear();
            recordedRoomDeathFloor = -1;
            roomLedgerOrder.Clear();
            frozenRoomLedger = null;
            frozenRoomOrder = null;
            roomLedgerEvents = 0;
            participantHistory.Clear();
            statsEquipment.Clear();
            settlementEquipment.Clear();
            statsEquipmentPage.ResetPages();
            statsSlotOwners.Clear();
            statsLastSentRevision.Clear();
            combatState.statsLastSentEquipRevision.Clear();
            combatProgress.ResetSessionCounters();
            hasReceivedStats = false;
            combatProgress.ScheduleImmediateSnapshot();
            combatState.statsSendScratch.Clear();
            combatState.statsRecordScratch.Clear();
            combatState.statsSnapshotTick = 0;
            combatState.lastStatsSlots = -1;
            combatState.lastStatsHistory = -1;
            statsRetiredDirty = false;
            combatState.statsDepartureFlagUpdates = 0;
            // R11：因果上下文与两个归属桶都属于这一段会话，不能跨层/跨会话留下。
            ResetEffectAttributionScope();
            combatHitScope.ResetEffect();
            effectAttributedDamage = 0d;
            combatState.effectAttributedDamageEvents = 0;
            worldUnknownDamage = 0d;
            combatState.worldUnknownDamageEvents = 0;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
