using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #368：通用「敌人具名 VFX」通道的主机捕获与客机重放（线上契约见 EtgMultiplayerEnemyVfxWire.cs）。
    //
    // 主机是联网敌人（含 Boss）根 AIAnimator 上全部具名 VFX 的唯一来源：
    //   * 行为树（ShootBehavior/SpinAttack/Summon…）、弹幕脚本、死亡控制器的调用：客机副本不跑行为，
    //     一条都不会出现，只能由主机转发。
    //   * 动画帧事件：`tk2dSpriteAnimator.ProcessEvents/WarpClipToLocalTime` 里的
    //     `aiAnimator.PlayVfx(eventVfx)/StopVfx(eventStopVfx)`（decompiled/tk2dSpriteAnimator.cs:963-969,
    //     1027-1033）。非 Boss 副本虽然跑自己的 animator（EtgMultiplayerMod.cs 的 #242 路径），但从剪辑中途
    //     起播会跳过前面帧的事件、循环次数也和主机不同（实测 Met fire_vfx 主机 6 次 / 客机 2 次，LeadMaiden
    //     move_vfx 10 / 15，teleport_in 与 KeybulletMan 死亡帧只在主机出现），所以帧事件也由主机转发。
    //     转译器把这两处调用换成静态包装：主机据此给记录标来源，客机在主机会转发的同一批副本上不调原生，
    //     等主机那一条，避免双播。
    //   * 死亡之后：两端各有一张同结构的死亡表（线上 id → 正在演死亡的身体）：主机在把死者扫出
    //     enemyStates 的同一处登记，客机在收到终止、开始死亡表现之前登记；死亡剪辑帧事件与死亡控制器的
    //     VFX 按这张表落到同一具身体上。id 0 是有效 id（EtgMultiplayerMod.cs 的 nextEnemyId 从 0 起），
    //     所以不能借用把 0 当「无」的 #205 碎片映射。
    // 转发根 AIAnimator（`actor.aiAnimator`）及其 ChildAnimator 链上的调用：根调用原生会自己递归 ChildAnimator，
    // 客机在副本根上重放即得到同样的递归（递归下来的那层不另发）；直接打在链上子动画器的调用（行为引用子动画器、
    // 子精灵自己的帧事件）带上层数，客机在副本同一层上重放。已有专用整通道的 Boss 按 GUID 排除——
    // Meduzi 的 `MeduziVfxPlayPostfix` 转发该 actor 上**任意**名字的 PlayVfx，名字级排除做不干净；
    // 其余 Boss 专用通道（DemonWall 0xBE、Dragun 入场资源、MineFlayer 拖尾、BeholsterCharge、
    // Cannonbalrog 眼、Mimic 入场）都不调 `AIAnimator.PlayVfx`，不冲突。
    // 是否联网两端各按自己的 enemyStates（加上死亡表）判断，同伴也一样。
    // 两端共用同一个判定函数 EnemyVfxClassify。排除都记计数，不静默。
    public partial class EtgMultiplayerPlugin
    {
        private const int EnemyVfxQueueMax = 256;
        private const int EnemyVfxPendingMax = 256;
        private const float EnemyVfxPendingSeconds = 1.5f;
        private const int EnemyVfxChainMax = 8;
        private const int EnemyVfxTraceBudget = 48;
        private const float EnemyVfxSummarySeconds = 10f;
        private const int EnemyVfxDone = 0, EnemyVfxWait = 1, EnemyVfxDrop = 2;
        // 普通死亡剪辑使用短窗口；高级枪龙原生分阶段死亡协程单独保留到末段根 VFX 结束。
        private const float EnemyVfxDyingSeconds = 8f;
        private const float EnemyVfxAdvancedDragunDyingSeconds = 18f;
        private const string AdvancedDraGunEnemyGuid = "05b8afe0b6cc4fffa9dc6036fa24c8ec";
        private const int EnemyVfxDyingMax = 256;

        private sealed class EnemyVfxPending
        {
            public EnemyVfxWire.Record record;
            public float expiresAt;
        }

        private sealed class EnemyVfxDyingBody
        {
            public AIActor actor;
            public float until;
        }

        // PlayVfx 的原始参数：有挂点的池在原生里会把空的 sourceVelocity 改写成挂点朝向
        // （decompiled/AIAnimator.cs:946-948），postfix 读到的是改写后的值，所以在 prefix 里先存一份。
        private struct EnemyVfxCallArgs
        {
            public Vector2? normal;
            public Vector2? velocity;
            public Vector2? position;
        }

        [ThreadStatic] private static int enemyVfxFrameEventDepth;
        [ThreadStatic] private static int enemyVfxCallDepth;
        private static bool enemyVfxReady;
        private static int enemyVfxTraceMode = -1;

        private sealed class EnemyVfxState
        {
            internal int enemyVfxReplayDepth;
            internal uint enemyVfxSequence;
            internal readonly HashSet<ushort> enemyVfxWaitingIds = new HashSet<ushort>();
            internal readonly List<ushort> enemyVfxDyingStale = new List<ushort>();
            internal readonly EnemyVfxWire.Record[] enemyVfxChunk = new EnemyVfxWire.Record[EnemyVfxWire.MaxRecords];
            internal long enemyVfxCaptured, enemyVfxSent, enemyVfxBatches, enemyVfxSendFailed, enemyVfxOverflow;
            internal long enemyVfxCapturedFrame, enemyVfxCapturedDying, enemyVfxSkipChild, enemyVfxSkipNested;
            internal long enemyVfxSkipExcluded, enemyVfxSkipNoName, enemyVfxSkipUnnetworked, enemyVfxCaptureErrors;
            internal long enemyVfxReceived, enemyVfxReplayed, enemyVfxQueued, enemyVfxUnresolved, enemyVfxExpired;
            internal long enemyVfxGone, enemyVfxFailed, enemyVfxInvalid, enemyVfxKilled, enemyVfxPendingOverflow;
            internal long enemyVfxFrameEvents, enemyVfxSuppressed, enemyVfxDyingNoted, enemyVfxDyingReplays;
            internal string enemyVfxLastSummary;
            internal float enemyVfxSummaryAt;
            internal int enemyVfxTraceLines;
        }

        private readonly EnemyVfxState vfxState = new EnemyVfxState();
        private readonly List<EnemyVfxWire.Record> enemyVfxQueue = new List<EnemyVfxWire.Record>();
        private readonly List<EnemyVfxPending> enemyVfxPending = new List<EnemyVfxPending>();
        private readonly Dictionary<ushort, EnemyVfxDyingBody> enemyVfxDying = new Dictionary<ushort, EnemyVfxDyingBody>();

        private static MethodInfo EnemyVfxPlayMethod()
        {
            return AccessTools.Method(typeof(AIAnimator), "PlayVfx",
                new[] { typeof(string), typeof(Vector2?), typeof(Vector2?), typeof(Vector2?) });
        }

        private static MethodInfo EnemyVfxStopMethod()
        {
            return AccessTools.Method(typeof(AIAnimator), "StopVfx", new[] { typeof(string) });
        }

        private void InstallEnemyVfxHooks(Harmony harmony)
        {
            MethodInfo play = EnemyVfxPlayMethod();
            MethodInfo stop = EnemyVfxStopMethod();
            MethodInfo preDeath = AccessTools.Method(typeof(AIAnimator), "OnPreDeath", new[] { typeof(Vector2) });
            MethodInfo events = AccessTools.Method(typeof(tk2dSpriteAnimator), "ProcessEvents",
                new[] { typeof(int), typeof(int), typeof(int) });
            MethodInfo warp = AccessTools.Method(typeof(tk2dSpriteAnimator), "WarpClipToLocalTime",
                new[] { typeof(tk2dSpriteAnimationClip), typeof(float), typeof(bool) });
            if (play == null || stop == null || preDeath == null || events == null || warp == null)
                throw new MissingMemberException("Enemy VFX hook targets");
            // 先装帧事件转译器：任一处形状不符就抛出，捕获 postfix 不装，通道整体不启用（客机认不出帧事件
            // 就没法给主机转发的那一条让位，两端照旧各播各的）。
            HarmonyMethod frames = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyVfxFrameTranspiler");
            harmony.Patch(events, transpiler: frames);
            harmony.Patch(warp, transpiler: frames);
            // 前缀/终结器记嵌套深度：根调用原生递归到 ChildAnimator 的那一层（深度 > 1）在客机根重放时
            // 也会原生递归，不算「行为直接打在子动画器上」的缺口。PlayVfx 的前缀另存原始参数。
            HarmonyMethod leave = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyVfxCallFinalizer");
            harmony.Patch(play, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyVfxPlayPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyVfxPlayPostfix"), finalizer: leave);
            harmony.Patch(stop, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyVfxCallPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyVfxStopPostfix"), finalizer: leave);
            harmony.Patch(preDeath, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyVfxPreDeathPostfix"));
            enemyVfxReady = true;
            LogBoth("[enemy-vfx] hooks ready frameSites=2 frames=host trace=" + (EnemyVfxTraceAll() ? "all" : "budget"));
        }

        public static IEnumerable<CodeInstruction> EnemyVfxFrameTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            MethodInfo play = EnemyVfxPlayMethod();
            MethodInfo stop = EnemyVfxStopMethod();
            List<CodeInstruction> body = new List<CodeInstruction>(instructions);
            int plays = 0, stops = 0;
            for (int i = 0; i < body.Count; i++)
            {
                CodeInstruction instruction = body[i];
                if (instruction.opcode != OpCodes.Callvirt && instruction.opcode != OpCodes.Call) continue;
                // 实例方法换成同栈形状的静态包装（this 作第一个参数），标签/异常块留在原指令上。
                if (Equals(instruction.operand, play))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "EnemyVfxFramePlay");
                    plays++;
                }
                else if (Equals(instruction.operand, stop))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "EnemyVfxFrameStop");
                    stops++;
                }
            }
            if (plays != 1 || stops != 1)
                throw new InvalidOperationException("Enemy VFX frame events in "
                    + (__originalMethod == null ? "?" : __originalMethod.Name)
                    + " expected 1 PlayVfx + 1 StopVfx, found " + plays + "/" + stops);
            return body;
        }

        public static void EnemyVfxFramePlay(AIAnimator animator, string name, Vector2? sourceNormal,
            Vector2? sourceVelocity, Vector2? position)
        {
            if (EnemyVfxYieldFrameEvent(animator, EnemyVfxWire.Play, name)) return;
            enemyVfxFrameEventDepth++;
            try { animator.PlayVfx(name, sourceNormal, sourceVelocity, position); }
            finally { enemyVfxFrameEventDepth--; }
            EnemyVfxNoteFrameEvent(animator, EnemyVfxWire.Play, name);
        }

        public static void EnemyVfxFrameStop(AIAnimator animator, string name)
        {
            if (EnemyVfxYieldFrameEvent(animator, EnemyVfxWire.Stop, name)) return;
            enemyVfxFrameEventDepth++;
            try { animator.StopVfx(name); }
            finally { enemyVfxFrameEventDepth--; }
            EnemyVfxNoteFrameEvent(animator, EnemyVfxWire.Stop, name);
        }

        // 客机：主机会转发的帧事件，本地不调原生，等主机那一条。判据就是主机 CaptureEnemyVfx 用的
        // EnemyVfxClassify；客机在自己调原生之前判断，主机在 PlayVfx 的 postfix 里判断，所以「递归下来」
        // 的门槛这里是调用深度 > 0、主机那边是 > 1（多出来的是它自己这一层）。返回 true 表示已让位。
        private static bool EnemyVfxYieldFrameEvent(AIAnimator animator, byte kind, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !enemyVfxReady || !plugin.IsClient || !plugin.sessionStarted || animator == null
                || String.IsNullOrEmpty(name)) return false;
            try
            {
                AIActor actor;
                int chain;
                bool dying;
                string skip;
                int id = plugin.EnemyVfxClassify(animator, kind, name, enemyVfxCallDepth > 0, out actor, out chain,
                    out dying, out skip);
                if (id < 0) return false;
                plugin.vfxState.enemyVfxSuppressed++;
                if (EnemyVfxTraceAll())
                    plugin.EnemyVfxTrace("frame side=C id=" + id + " guid=" + actor.EnemyGuid
                        + " kind=" + EnemyVfxKindName(kind) + " name=" + EnemyVfxToken(name)
                        + " tc=" + EnemyVfxClock() + " suppressed=1" + (dying ? " dying=1" : "")
                        + (chain > 0 ? " chain=" + chain : ""));
                return true;
            }
            catch (Exception e)
            {
                plugin.EnemyVfxCaptureFailed(e);
                return false;
            }
        }

        // 只读诊断：两端都记联网（含死亡表里）敌人根动画器上实际调了原生的帧事件 VFX；客机让位的那些
        // 另记 suppressed=1。不改变任何播放行为。
        private static void EnemyVfxNoteFrameEvent(AIAnimator animator, byte kind, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !enemyVfxReady || !plugin.sessionStarted || animator == null) return;
            try
            {
                AIActor actor = animator.aiActor;
                int chain = 0;
                if (actor == null || !ReferenceEquals(actor.aiAnimator, animator))
                {
                    if (actor == null) actor = animator.GetComponentInParent<AIActor>();
                    chain = EnemyVfxChainDepth(actor, animator);
                    if (chain <= 0) return;
                }
                bool dying = false;
                int id = plugin.EnemyIdForActor(actor);
                if (id < 0)
                {
                    id = plugin.EnemyVfxDyingIdFor(actor);
                    dying = id >= 0;
                }
                if (id < 0) return;
                plugin.vfxState.enemyVfxFrameEvents++;
                if (EnemyVfxTraceAll())
                    plugin.EnemyVfxTrace("frame side=" + (plugin.IsClient ? "C" : "H") + " id=" + id
                        + " guid=" + actor.EnemyGuid + " kind=" + EnemyVfxKindName(kind)
                        + " name=" + EnemyVfxToken(name) + " tc=" + EnemyVfxClock() + (dying ? " dying=1" : "")
                        + (chain > 0 ? " chain=" + chain : "")
                        + (kind == EnemyVfxWire.Play ? EnemyVfxPoolTrace(animator, name) : ""));
            }
            catch (Exception e) { plugin.EnemyVfxCaptureFailed(e); }
        }

        public static void EnemyVfxCallPrefix()
        {
            enemyVfxCallDepth++;
        }

        private static void EnemyVfxPlayPrefix(Vector2? sourceNormal, Vector2? sourceVelocity, Vector2? position,
            out EnemyVfxCallArgs __state)
        {
            enemyVfxCallDepth++;
            __state = new EnemyVfxCallArgs();
            __state.normal = sourceNormal;
            __state.velocity = sourceVelocity;
            __state.position = position;
        }

        public static Exception EnemyVfxCallFinalizer(Exception __exception)
        {
            if (enemyVfxCallDepth > 0) enemyVfxCallDepth--;
            return __exception;
        }

        private static void EnemyVfxPlayPostfix(AIAnimator __instance, string name, EnemyVfxCallArgs __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !enemyVfxReady || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || __instance == null || String.IsNullOrEmpty(name)) return;
            try
            {
                plugin.CaptureEnemyVfx(__instance, EnemyVfxWire.Play, name, __state.normal, __state.velocity,
                    __state.position);
            }
            catch (Exception e) { plugin.EnemyVfxCaptureFailed(e); }
        }

        public static void EnemyVfxStopPostfix(AIAnimator __instance, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !enemyVfxReady || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || __instance == null || String.IsNullOrEmpty(name)) return;
            try { plugin.CaptureEnemyVfx(__instance, EnemyVfxWire.Stop, name, null, null, null); }
            catch (Exception e) { plugin.EnemyVfxCaptureFailed(e); }
        }

        // 原生 OnPreDeath 只在 ForceKillVfxOnPreDeath 时挂上，并且只清根上的 OtherVFX 池。
        public static void EnemyVfxPreDeathPostfix(AIAnimator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !enemyVfxReady || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || __instance == null || !__instance.ForceKillVfxOnPreDeath) return;
            try { plugin.CaptureEnemyVfx(__instance, EnemyVfxWire.KillAll, null, null, null, null); }
            catch (Exception e) { plugin.EnemyVfxCaptureFailed(e); }
        }

        private void CaptureEnemyVfx(AIAnimator animator, byte kind, string name, Vector2? normal,
            Vector2? velocity, Vector2? position)
        {
            if (vfxState.enemyVfxReplayDepth > 0) return;
            bool frame = enemyVfxFrameEventDepth > 0;
            AIActor actor;
            int chain;
            bool dying;
            string skip;
            int id = EnemyVfxClassify(animator, kind, name, enemyVfxCallDepth > 1, out actor, out chain, out dying,
                out skip);
            if (id < 0)
            {
                EnemyVfxCountSkip(skip, actor, animator, kind, name, frame);
                return;
            }
            EnemyVfxWire.Record record = new EnemyVfxWire.Record();
            record.id = (ushort)id;
            record.kind = kind;
            record.nameHash = kind == EnemyVfxWire.KillAll ? 0u : EnemyVfxWire.HashName(name);
            record.hostMillis = EnemyVfxClock();
            if (kind == EnemyVfxWire.Play)
            {
                if (position.HasValue && EnemyVfxFinite(position.Value))
                {
                    record.flags |= EnemyVfxWire.HasPosition;
                    record.positionX = position.Value.x;
                    record.positionY = position.Value.y;
                }
                else if (!position.HasValue && EnemyVfxRootPoolsUnanchored(animator, name)
                    && animator.specRigidbody != null)
                {
                    // 原生无挂点池落在 `specRigidbody.UnitCenter`（AIAnimator.cs:954）；副本的碰撞体位置
                    // 可能是旧的，所以传「相对根变换的偏移」，客机加到副本自己的根位置上。
                    Vector2 center = animator.specRigidbody.UnitCenter;
                    Vector3 root = animator.transform.position;
                    Vector2 offset = new Vector2(center.x - root.x, center.y - root.y);
                    if (EnemyVfxFinite(offset))
                    {
                        record.flags |= EnemyVfxWire.HasRootOffset;
                        record.positionX = offset.x;
                        record.positionY = offset.y;
                    }
                }
                if (normal.HasValue && EnemyVfxFinite(normal.Value))
                {
                    record.flags |= EnemyVfxWire.HasNormal;
                    record.normalX = normal.Value.x;
                    record.normalY = normal.Value.y;
                }
                if (velocity.HasValue && EnemyVfxFinite(velocity.Value))
                {
                    record.flags |= EnemyVfxWire.HasVelocity;
                    record.velocityX = velocity.Value.x;
                    record.velocityY = velocity.Value.y;
                }
            }
            record.flags = EnemyVfxWire.WithChainDepth(record.flags, chain);
            if (!EnemyVfxWire.ValidRecord(record)) { vfxState.enemyVfxCaptureErrors++; return; }
            if (enemyVfxQueue.Count >= EnemyVfxQueueMax) { vfxState.enemyVfxOverflow++; return; }
            enemyVfxQueue.Add(record);
            vfxState.enemyVfxCaptured++;
            if (frame) vfxState.enemyVfxCapturedFrame++;
            if (dying) vfxState.enemyVfxCapturedDying++;
            if (EnemyVfxTraceAll() || vfxState.enemyVfxTraceLines < EnemyVfxTraceBudget)
                EnemyVfxTrace("tx id=" + id + " guid=" + actor.EnemyGuid + " kind=" + EnemyVfxKindName(kind)
                    + " name=" + EnemyVfxToken(name) + " src=" + (frame ? "f" : "b") + (dying ? " dying=1" : "")
                    + (chain > 0 ? " chain=" + chain : "") + " flags=" + record.flags + " ms=" + record.hostMillis
                    + EnemyVfxVectorTrace(record)
                    + (kind == EnemyVfxWire.Play ? EnemyVfxPoolTrace(animator, name) : ""));
        }

        // 两端共用的判据：这次调用是否属于「主机转发 / 客机让位」的那一类。属于就返回线上 id，并给出所属敌人、
        // 在根 ChildAnimator 链上的层数与是否在死亡表里；不属于返回 -1 并给出原因。nested 表示这层调用是从
        // 外层 PlayVfx/StopVfx 递归下来的（原生根调用递归到 ChildAnimator），对端重放根记录时会同样递归出来。
        private int EnemyVfxClassify(AIAnimator animator, byte kind, string name, bool nested, out AIActor owner,
            out int chain, out bool dying, out string skip)
        {
            owner = animator.aiActor;
            chain = 0;
            dying = false;
            skip = null;
            if (owner == null || !ReferenceEquals(owner.aiAnimator, animator))
            {
                if (kind != EnemyVfxWire.KillAll && nested) { skip = "nested"; return -1; }
                if (owner == null) owner = animator.GetComponentInParent<AIActor>();
                chain = EnemyVfxChainDepth(owner, animator);
                if (chain <= 0) { skip = "child"; return -1; }
            }
            if (kind != EnemyVfxWire.KillAll && EnemyVfxExcluded(owner, name)) { skip = "excluded"; return -1; }
            if (kind != EnemyVfxWire.KillAll && !EnemyVfxNameKnown(animator, name)) { skip = "noName"; return -1; }
            int id = EnemyIdForActor(owner);
            if (id < 0)
            {
                id = EnemyVfxDyingIdFor(owner);
                dying = id >= 0;
            }
            if (id < 0 || id > ushort.MaxValue) { skip = "unnetworked"; return -1; }
            return id;
        }

        private void EnemyVfxCountSkip(string skip, AIActor owner, AIAnimator animator, byte kind, string name, bool frame)
        {
            if (skip == "nested") { vfxState.enemyVfxSkipNested++; return; }
            if (skip == "excluded") { vfxState.enemyVfxSkipExcluded++; return; }
            if (skip == "child") vfxState.enemyVfxSkipChild++;
            else if (skip == "noName") vfxState.enemyVfxSkipNoName++;
            else vfxState.enemyVfxSkipUnnetworked++;
            if (EnemyVfxTraceAll())
                EnemyVfxTrace("skip reason=" + skip + " guid=" + (owner != null ? owner.EnemyGuid : "-")
                    + " kind=" + EnemyVfxKindName(kind) + " name=" + EnemyVfxToken(name) + " src=" + (frame ? "f" : "b")
                    + (skip == "child" ? " path=" + EnemyVfxToken(animator.name) : "") + " tc=" + EnemyVfxClock());
        }

        // animator 在 owner 根动画器 ChildAnimator 链上的层数：0 = 根本身，1..7 = 子层，-1 = 不在链上。
        private static int EnemyVfxChainDepth(AIActor owner, AIAnimator animator)
        {
            if (owner == null || animator == null) return -1;
            AIAnimator node = owner.aiAnimator;
            for (int depth = 0; node != null && depth <= EnemyVfxWire.ChainMax; depth++)
            {
                if (ReferenceEquals(node, animator)) return depth;
                node = node.ChildAnimator;
            }
            return -1;
        }

        private static AIAnimator EnemyVfxChainAt(AIAnimator root, int depth)
        {
            AIAnimator node = root;
            for (int i = 0; node != null && i < depth; i++) node = node.ChildAnimator;
            return node;
        }

        // 副本上的 AIAnimator 都被禁用（EtgMultiplayerMod.cs 的复制体组件循环），原生 Update 末尾每帧的
        // `OtherVFX[i].vfxPool.RemoveDespawnedVfx()`（decompiled/AIAnimator.cs:436-439）不会跑：池里一直留着
        // 已回收对象的引用，SpawnManager 把它们复用给别的特效之后，这里的 StopVfx/DestroyAll 会连别人的特效
        // 一起收掉（实测 Met fire_vfx 主机池里始终 1 个，客机 1→7 个）。客机每帧替副本做同一步：
        // enemyStates 与死亡表里的每具身体，根与 ChildAnimator 链。
        private void PruneReplicaVfxPools()
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (pair.Value != null) PruneVfxPools(pair.Value.actor);
            foreach (KeyValuePair<ushort, EnemyVfxDyingBody> pair in enemyVfxDying)
                PruneVfxPools(pair.Value.actor);
        }

        private static void PruneVfxPools(AIActor actor)
        {
            if (actor == null) return;
            AIAnimator animator = actor.aiAnimator;
            for (int depth = 0; animator != null && depth <= EnemyVfxWire.ChainMax; depth++)
            {
                if (animator.OtherVFX != null)
                    for (int i = 0; i < animator.OtherVFX.Count; i++)
                        if (animator.OtherVFX[i] != null && animator.OtherVFX[i].vfxPool != null
                            && animator.OtherVFX[i].vfxPool.effects != null)
                            animator.OtherVFX[i].vfxPool.RemoveDespawnedVfx();
                animator = animator.ChildAnimator;
            }
        }

        // 死亡表登记：主机在死亡扫描把死者移出 enemyStates 的同一处（EtgMultiplayerMod.cs 的
        // BroadcastEnemySnap），客机在 HandleEnemyRemove 开始死亡表现之前。主机据此继续转发这具身体的 VFX，
        // 客机据此把收到的记录落到它上面、本地帧事件也据此让位。到期或身体销毁即失效；满了先清过期，
        // 再挤掉最早到期的一条，不整表清空（整表清空会让刚死的敌人在一端失去归属）。
        private void NoteEnemyVfxDying(int id, AIActor actor)
        {
            if ((!IsClient && !hosting) || actor == null || id < 0 || id > ushort.MaxValue) return;
            if (enemyVfxDying.Count >= EnemyVfxDyingMax)
            {
                PruneEnemyVfxDying();
                if (enemyVfxDying.Count >= EnemyVfxDyingMax) EvictOldestEnemyVfxDying();
            }
            EnemyVfxDyingBody body = new EnemyVfxDyingBody();
            body.actor = actor;
            float lifetime = actor.EnemyGuid == AdvancedDraGunEnemyGuid
                ? EnemyVfxAdvancedDragunDyingSeconds : EnemyVfxDyingSeconds;
            body.until = BraveTime.ScaledTimeSinceStartup + lifetime;
            enemyVfxDying[(ushort)id] = body;
            vfxState.enemyVfxDyingNoted++;
            BossLightEnemyDying(actor);
        }

        private AIActor EnemyVfxDyingBodyFor(ushort id)
        {
            EnemyVfxDyingBody body;
            if (!enemyVfxDying.TryGetValue(id, out body) || body.actor == null || BraveTime.ScaledTimeSinceStartup > body.until)
                return null;
            return body.actor;
        }

        private int EnemyVfxDyingIdFor(AIActor actor)
        {
            if (actor == null || enemyVfxDying.Count == 0) return -1;
            float now = BraveTime.ScaledTimeSinceStartup;
            foreach (KeyValuePair<ushort, EnemyVfxDyingBody> pair in enemyVfxDying)
                if (ReferenceEquals(pair.Value.actor, actor) && now <= pair.Value.until) return pair.Key;
            return -1;
        }

        private void PruneEnemyVfxDying()
        {
            if (enemyVfxDying.Count == 0) return;
            float now = BraveTime.ScaledTimeSinceStartup;
            vfxState.enemyVfxDyingStale.Clear();
            foreach (KeyValuePair<ushort, EnemyVfxDyingBody> pair in enemyVfxDying)
                if (pair.Value.actor == null || now > pair.Value.until) vfxState.enemyVfxDyingStale.Add(pair.Key);
            for (int i = 0; i < vfxState.enemyVfxDyingStale.Count; i++) enemyVfxDying.Remove(vfxState.enemyVfxDyingStale[i]);
            vfxState.enemyVfxDyingStale.Clear();
        }

        private void EvictOldestEnemyVfxDying()
        {
            bool found = false;
            ushort oldest = 0;
            float oldestUntil = float.MaxValue;
            foreach (KeyValuePair<ushort, EnemyVfxDyingBody> pair in enemyVfxDying)
                if (pair.Value.until < oldestUntil)
                {
                    oldestUntil = pair.Value.until;
                    oldest = pair.Key;
                    found = true;
                }
            if (found) enemyVfxDying.Remove(oldest);
        }

        // 已有专用通道的 (GUID, 名字)：拟态入场枪口焰与 Cannonbalrog 眼睛走 BeholsterCharge 通道
        // （EtgMultiplayerMimicIntro.cs / EtgMultiplayerCannonbalrogEyes.cs），这里再发就是双播。
        // Boss 专用通道按实际搬运的内容排除：
        //   * Meduzi：`EtgMultiplayerMeduziAnimation.cs:47-50` 在 PlayVfx/StopVfx 上转发该 actor 的
        //     **任意**名字（客机 `EtgMultiplayerMeduziBodyAnimation.cs:240-241` 原样重放），名字级做不干净。
        //   * DraGun / AdvancedDraGun：`EtgMultiplayerDragunIntroResources.cs:33-36` 把这个 actor 上
        //     每个 `AIAnimator.OtherVFX` 池都收进 `pools`，`LiveRoots()` 把池里活实例原样交给采样器，
        //     客机 `DragunIntroVisual` 再逐个画成 sprite（`ApplySprite`）。`heart_burst`/`hand_poof_*`/
        //     `heart_heal` 全在这条通道里，走 0xD1 就是同一池再生成一份。高级体死亡四种震屏不属于池；
        //     开场 roar_shake 在死亡表登记前发出，因此这四个名字级例外不依赖 dying 状态。
        private static bool EnemyVfxExcluded(AIActor actor, string name)
        {
            if (actor.EnemyGuid == MeduziMuzzle.Guid) return true;
            if (actor.EnemyGuid == "465da2bb086a4a88a803f79fe3a27677") return true;   // DraGun
            if (actor.EnemyGuid == AdvancedDraGunEnemyGuid)
                return name != "roar_shake" && name != "death_small_shake"
                    && name != "death_big_shake" && name != "death_slow_shake";
            if (name == "intro_shoot" && MimicIntro.HasMimicIntro(actor)) return true;
            if ((name == "eyeflash" || name == "shoot_vfx") && actor.EnemyGuid == CannonbalrogEyeGuid) return true;
            return false;
        }

        private static bool EnemyVfxNameKnown(AIAnimator root, string name)
        {
            AIAnimator animator = root;
            for (int depth = 0; animator != null && depth < EnemyVfxChainMax; depth++)
            {
                if (animator.OtherVFX != null)
                    for (int i = 0; i < animator.OtherVFX.Count; i++)
                        if (animator.OtherVFX[i] != null && animator.OtherVFX[i].name == name) return true;
                if (animator.OtherScreenShake != null)
                    for (int i = 0; i < animator.OtherScreenShake.Count; i++)
                        if (animator.OtherScreenShake[i] != null && animator.OtherScreenShake[i].name == name) return true;
                animator = animator.ChildAnimator;
            }
            return false;
        }

        // 名字只传哈希：在副本自己的根 + 子动画器链里反查；两个不同名字撞同一哈希就判不可解，不猜。
        private static string EnemyVfxResolveName(AIAnimator root, uint hash)
        {
            string found = null;
            AIAnimator animator = root;
            for (int depth = 0; animator != null && depth < EnemyVfxChainMax; depth++)
            {
                if (animator.OtherVFX != null)
                    for (int i = 0; i < animator.OtherVFX.Count; i++)
                    {
                        AIAnimator.NamedVFXPool entry = animator.OtherVFX[i];
                        if (entry == null || String.IsNullOrEmpty(entry.name) || EnemyVfxWire.HashName(entry.name) != hash) continue;
                        if (found != null && found != entry.name) return null;
                        found = entry.name;
                    }
                if (animator.OtherScreenShake != null)
                    for (int i = 0; i < animator.OtherScreenShake.Count; i++)
                    {
                        AIAnimator.NamedScreenShake entry = animator.OtherScreenShake[i];
                        if (entry == null || String.IsNullOrEmpty(entry.name) || EnemyVfxWire.HashName(entry.name) != hash) continue;
                        if (found != null && found != entry.name) return null;
                        found = entry.name;
                    }
                animator = animator.ChildAnimator;
            }
            return found;
        }

        // 根上命中的池全部没有挂点（且至少一个）时，原生落点才是 UnitCenter；有挂点的池给了位置就会被
        // 原生改成按位置生成，所以混合时不传偏移，按原生无位置调用。
        private static bool EnemyVfxRootPoolsUnanchored(AIAnimator animator, string name)
        {
            if (animator == null || animator.OtherVFX == null) return false;
            bool matched = false;
            for (int i = 0; i < animator.OtherVFX.Count; i++)
            {
                AIAnimator.NamedVFXPool entry = animator.OtherVFX[i];
                if (entry == null || entry.name != name) continue;
                if (entry.anchorTransform != null) return false;
                matched = true;
            }
            return matched;
        }

        private static bool EnemyVfxFinite(Vector2 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) && Math.Abs(value.x) <= EnemyVfxWire.VectorBound
                && !float.IsNaN(value.y) && !float.IsInfinity(value.y) && Math.Abs(value.y) <= EnemyVfxWire.VectorBound;
        }

        private static uint EnemyVfxClock()
        {
            // 同机双端共用系统启动毫秒数，客机 `now - ms` 就是捕获到重放的真实间隔（跨机时只作相对值）。
            return unchecked((uint)Environment.TickCount);
        }

        private void FlushEnemyVfx()
        {
            PruneEnemyVfxDying();
            if (enemyVfxQueue.Count == 0) return;
            int start = 0;
            while (start < enemyVfxQueue.Count)
            {
                int count = Math.Min(EnemyVfxWire.MaxRecords, enemyVfxQueue.Count - start);
                for (int i = 0; i < count; i++) vfxState.enemyVfxChunk[i] = enemyVfxQueue[start + i];
                uint sequence = unchecked(++vfxState.enemyVfxSequence);
                if (sequence == 0u) sequence = ++vfxState.enemyVfxSequence;
                byte[] packet = EnemyVfxWire.Build(vfxState.enemyVfxChunk, 0, count, sequence, ProtocolRevision);
                if (packet == null || !BroadcastWorldPacket(packet)) vfxState.enemyVfxSendFailed += count;
                else
                {
                    vfxState.enemyVfxSent += count;
                    vfxState.enemyVfxBatches++;
                }
                start += count;
            }
            enemyVfxQueue.Clear();
        }

        private void HandleEnemyVfx(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemyVfxWire.Valid(data, ProtocolRevision)) { vfxState.enemyVfxInvalid++; return; }
            int count = EnemyVfxWire.Count(data);
            for (int i = 0; i < count; i++)
            {
                EnemyVfxWire.Record record;
                if (!EnemyVfxWire.TryRead(data, i, out record)) { vfxState.enemyVfxInvalid++; continue; }
                vfxState.enemyVfxReceived++;
                // 同一敌人前面还有排队的记录时，后来的也排队：播/停的先后不能被重排。
                if (EnemyVfxHasPending(record.id) || ReplayEnemyVfx(record, false) == EnemyVfxWait)
                    QueueEnemyVfx(record);
            }
        }

        private bool EnemyVfxHasPending(ushort id)
        {
            for (int i = 0; i < enemyVfxPending.Count; i++)
                if (enemyVfxPending[i].record.id == id) return true;
            return false;
        }

        private void QueueEnemyVfx(EnemyVfxWire.Record record)
        {
            if (enemyVfxPending.Count >= EnemyVfxPendingMax)
            {
                // 满了就把这个敌人排着的整条链和新来的一起丢：只丢新来的那条，会让排在前面的「播」
                // 失去它后面的「停」，循环 VFX 就停不下来。
                for (int i = enemyVfxPending.Count - 1; i >= 0; i--)
                {
                    if (enemyVfxPending[i].record.id != record.id) continue;
                    EnemyVfxDropOverflow(enemyVfxPending[i].record);
                    enemyVfxPending.RemoveAt(i);
                }
                EnemyVfxDropOverflow(record);
                return;
            }
            EnemyVfxPending pending = new EnemyVfxPending();
            pending.record = record;
            pending.expiresAt = Time.unscaledTime + EnemyVfxPendingSeconds;
            enemyVfxPending.Add(pending);
            vfxState.enemyVfxQueued++;
        }

        private void EnemyVfxDropOverflow(EnemyVfxWire.Record record)
        {
            vfxState.enemyVfxPendingOverflow++;
            if (EnemyVfxTraceAll())
                EnemyVfxTrace("drop reason=overflow id=" + record.id + " kind=" + EnemyVfxKindName(record.kind)
                    + " ms=" + record.hostMillis);
        }

        private int ReplayEnemyVfx(EnemyVfxWire.Record record, bool late)
        {
            EnemyState state;
            AIActor actor = enemyStates.TryGetValue(record.id, out state) && state != null ? state.actor : null;
            bool dying = false;
            if (actor == null)
            {
                actor = EnemyVfxDyingBodyFor(record.id);
                dying = actor != null;
            }
            AIAnimator root = actor != null ? actor.aiAnimator : null;
            if (root == null)
            {
                if (!IsEnemyTombstoned(record.id)) return EnemyVfxWait;
                vfxState.enemyVfxGone++;
                if (EnemyVfxTraceAll())
                    EnemyVfxTrace("drop reason=gone id=" + record.id + " kind=" + EnemyVfxKindName(record.kind)
                        + " ms=" + record.hostMillis + " tc=" + EnemyVfxClock());
                return EnemyVfxDrop;
            }
            int chain = EnemyVfxWire.ChainDepth(record.flags);
            AIAnimator animator = EnemyVfxChainAt(root, chain);
            if (animator == null)
            {
                vfxState.enemyVfxUnresolved++;
                if (EnemyVfxTraceAll() || vfxState.enemyVfxTraceLines < EnemyVfxTraceBudget)
                    EnemyVfxTrace("drop reason=chain id=" + record.id + " guid=" + actor.EnemyGuid
                        + " kind=" + EnemyVfxKindName(record.kind) + " chain=" + chain + " ms=" + record.hostMillis);
                return EnemyVfxDrop;
            }
            if (record.kind == EnemyVfxWire.KillAll)
            {
                if (animator.OtherVFX != null)
                    for (int i = 0; i < animator.OtherVFX.Count; i++)
                        if (animator.OtherVFX[i] != null && animator.OtherVFX[i].vfxPool != null
                            && animator.OtherVFX[i].vfxPool.effects != null)
                            animator.OtherVFX[i].vfxPool.DestroyAll();
                vfxState.enemyVfxKilled++;
                if (dying) vfxState.enemyVfxDyingReplays++;
                if (EnemyVfxTraceAll() || vfxState.enemyVfxTraceLines < EnemyVfxTraceBudget)
                    EnemyVfxTrace("replay id=" + record.id + " guid=" + actor.EnemyGuid + " kind=kill ms="
                        + record.hostMillis + " tc=" + EnemyVfxClock() + " late=" + (late ? 1 : 0)
                        + (dying ? " dying=1" : "") + (chain > 0 ? " chain=" + chain : ""));
                return EnemyVfxDone;
            }
            string name = EnemyVfxResolveName(animator, record.nameHash);
            if (name == null)
            {
                vfxState.enemyVfxUnresolved++;
                if (EnemyVfxTraceAll() || vfxState.enemyVfxTraceLines < EnemyVfxTraceBudget)
                    EnemyVfxTrace("drop reason=unresolved id=" + record.id + " guid=" + actor.EnemyGuid
                        + " kind=" + EnemyVfxKindName(record.kind) + " hash=" + record.nameHash.ToString("x8"));
                return EnemyVfxDrop;
            }
            Vector2? normal = (record.flags & EnemyVfxWire.HasNormal) != 0
                ? new Vector2(record.normalX, record.normalY) : (Vector2?)null;
            Vector2? velocity = (record.flags & EnemyVfxWire.HasVelocity) != 0
                ? new Vector2(record.velocityX, record.velocityY) : (Vector2?)null;
            Vector2? position = null;
            if ((record.flags & EnemyVfxWire.HasPosition) != 0)
                position = new Vector2(record.positionX, record.positionY);
            else if ((record.flags & EnemyVfxWire.HasRootOffset) != 0 && EnemyVfxRootPoolsUnanchored(animator, name))
            {
                Vector3 origin = animator.transform.position;
                position = new Vector2(origin.x + record.positionX, origin.y + record.positionY);
            }
            vfxState.enemyVfxReplayDepth++;
            try
            {
                if (record.kind == EnemyVfxWire.Play)
                {
                    animator.PlayVfx(name, normal, velocity, position);
                    AIAnimator owner = animator;
                    for (int depth = 0; owner != null && depth <= EnemyVfxWire.ChainMax; depth++)
                    {
                        foreach (AIAnimator.NamedVFXPool entry in owner.OtherVFX)
                        {
                            if (entry.name != name) continue;
                            foreach (VFXComplex effect in entry.vfxPool.effects)
                            {
                                List<GameObject> references = (List<GameObject>)EnemyVfxPoolReference.SpawnedObjects.GetValue(effect);
                                foreach (GameObject instance in references)
                                {
                                    if (instance == null) continue;
                                    EnemyVfxPoolReference reference = instance.GetComponent<EnemyVfxPoolReference>();
                                    if (reference == null) reference = instance.AddComponent<EnemyVfxPoolReference>();
                                    reference.references = references;
                                }
                            }
                        }
                        owner = owner.ChildAnimator;
                    }
                }
                else animator.StopVfx(name);
            }
            catch (Exception e)
            {
                vfxState.enemyVfxFailed++;
                if (EnemyVfxTraceAll() || vfxState.enemyVfxTraceLines < EnemyVfxTraceBudget)
                    EnemyVfxTrace("drop reason=failed id=" + record.id + " name=" + EnemyVfxToken(name)
                        + " error=" + e.GetType().Name + ":" + EnemyVfxToken(e.Message));
                return EnemyVfxDrop;
            }
            finally { vfxState.enemyVfxReplayDepth--; }
            vfxState.enemyVfxReplayed++;
            if (dying) vfxState.enemyVfxDyingReplays++;
            if (EnemyVfxTraceAll() || vfxState.enemyVfxTraceLines < EnemyVfxTraceBudget)
            {
                uint now = EnemyVfxClock();
                EnemyVfxTrace("replay id=" + record.id + " guid=" + actor.EnemyGuid
                    + " kind=" + EnemyVfxKindName(record.kind) + " name=" + EnemyVfxToken(name)
                    + " flags=" + record.flags + " ms=" + record.hostMillis + " tc=" + now
                    + " lat=" + unchecked((int)(now - record.hostMillis)) + " late=" + (late ? 1 : 0)
                    + (dying ? " dying=1" : "") + (chain > 0 ? " chain=" + chain : "")
                    + EnemyVfxVectorTrace(record)
                    + (record.kind == EnemyVfxWire.Play ? EnemyVfxPoolTrace(animator, name) : ""));
            }
            return EnemyVfxDone;
        }

        // 客机：排队记录（实体还没到）按到达顺序重试；同一敌人只要前面一条还在等，后面的都不越过它。
        private void TickEnemyVfx()
        {
            PruneEnemyVfxDying();
            PruneReplicaVfxPools();
            if (enemyVfxPending.Count > 0)
            {
                float now = Time.unscaledTime;
                vfxState.enemyVfxWaitingIds.Clear();
                for (int i = 0; i < enemyVfxPending.Count; )
                {
                    EnemyVfxPending pending = enemyVfxPending[i];
                    if (now > pending.expiresAt)
                    {
                        vfxState.enemyVfxExpired++;
                        if (EnemyVfxTraceAll())
                            EnemyVfxTrace("drop reason=expired id=" + pending.record.id
                                + " kind=" + EnemyVfxKindName(pending.record.kind) + " ms=" + pending.record.hostMillis);
                        enemyVfxPending.RemoveAt(i);
                        continue;
                    }
                    if (vfxState.enemyVfxWaitingIds.Contains(pending.record.id)) { i++; continue; }
                    if (ReplayEnemyVfx(pending.record, true) == EnemyVfxWait)
                    {
                        vfxState.enemyVfxWaitingIds.Add(pending.record.id);
                        i++;
                        continue;
                    }
                    enemyVfxPending.RemoveAt(i);
                }
            }
            LogEnemyVfxSummary();
        }

        private void ClearEnemyVfx()
        {
            enemyVfxQueue.Clear();
            enemyVfxPending.Clear();
            vfxState.enemyVfxWaitingIds.Clear();
            enemyVfxDying.Clear();
        }

        private void LogEnemyVfxSummary()
        {
            if (Time.unscaledTime < vfxState.enemyVfxSummaryAt) return;
            vfxState.enemyVfxSummaryAt = Time.unscaledTime + EnemyVfxSummarySeconds;
            string summary = IsClient
                ? "client rx=" + vfxState.enemyVfxReceived + " replayed=" + vfxState.enemyVfxReplayed + " queued=" + vfxState.enemyVfxQueued
                    + " pending=" + enemyVfxPending.Count + " unresolved=" + vfxState.enemyVfxUnresolved
                    + " expired=" + vfxState.enemyVfxExpired + " gone=" + vfxState.enemyVfxGone + " failed=" + vfxState.enemyVfxFailed
                    + " invalid=" + vfxState.enemyVfxInvalid + " killed=" + vfxState.enemyVfxKilled
                    + " pendingOverflow=" + vfxState.enemyVfxPendingOverflow + " frameEvents=" + vfxState.enemyVfxFrameEvents
                    + " suppressed=" + vfxState.enemyVfxSuppressed + " dyingNoted=" + vfxState.enemyVfxDyingNoted
                    + " dyingReplays=" + vfxState.enemyVfxDyingReplays
                : "host captured=" + vfxState.enemyVfxCaptured + " frame=" + vfxState.enemyVfxCapturedFrame
                    + " dying=" + vfxState.enemyVfxCapturedDying + " sent=" + vfxState.enemyVfxSent + " batches=" + vfxState.enemyVfxBatches
                    + " sendFailed=" + vfxState.enemyVfxSendFailed + " overflow=" + vfxState.enemyVfxOverflow
                    + " skip(child=" + vfxState.enemyVfxSkipChild
                    + " nested=" + vfxState.enemyVfxSkipNested + " excluded=" + vfxState.enemyVfxSkipExcluded
                    + " noName=" + vfxState.enemyVfxSkipNoName + " unnetworked=" + vfxState.enemyVfxSkipUnnetworked + ")"
                    + " errors=" + vfxState.enemyVfxCaptureErrors + " frameEvents=" + vfxState.enemyVfxFrameEvents;
            if (summary == vfxState.enemyVfxLastSummary) return;
            vfxState.enemyVfxLastSummary = summary;
            LogBoth("[enemy-vfx] " + summary);
        }

        private void EnemyVfxCaptureFailed(Exception e)
        {
            vfxState.enemyVfxCaptureErrors++;
            if (vfxState.enemyVfxCaptureErrors <= 3) LogBoth("[enemy-vfx] capture failed: " + e);
        }

        private static bool EnemyVfxTraceAll()
        {
            if (enemyVfxTraceMode < 0)
            {
                string value = null;
                try { value = Environment.GetEnvironmentVariable("ETGM_ENEMY_VFX_TRACE"); }
                catch (Exception) { value = null; }
                enemyVfxTraceMode = value == "1" ? 1 : 0;
            }
            return enemyVfxTraceMode == 1;
        }

        private void EnemyVfxTrace(string line)
        {
            vfxState.enemyVfxTraceLines++;
            LogBoth("[enemy-vfx] " + line);
        }

        private static string EnemyVfxKindName(byte kind)
        {
            return kind == EnemyVfxWire.Play ? "play" : kind == EnemyVfxWire.Stop ? "stop"
                : kind == EnemyVfxWire.KillAll ? "kill" : "k" + kind;
        }

        private static string EnemyVfxToken(string value)
        {
            if (value == null) return "-";
            char[] chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++) if (char.IsWhiteSpace(chars[i]) || chars[i] == '=') chars[i] = '_';
            return chars.Length == 0 ? "-" : new string(chars);
        }

        private static string EnemyVfxNumber(float value)
        {
            return value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string EnemyVfxVectorTrace(EnemyVfxWire.Record record)
        {
            string text = "";
            if ((record.flags & EnemyVfxWire.HasPosition) != 0)
                text += " pos=" + EnemyVfxNumber(record.positionX) + "," + EnemyVfxNumber(record.positionY);
            if ((record.flags & EnemyVfxWire.HasRootOffset) != 0)
                text += " off=" + EnemyVfxNumber(record.positionX) + "," + EnemyVfxNumber(record.positionY);
            if ((record.flags & EnemyVfxWire.HasNormal) != 0)
                text += " n=" + EnemyVfxNumber(record.normalX) + "," + EnemyVfxNumber(record.normalY);
            if ((record.flags & EnemyVfxWire.HasVelocity) != 0)
                text += " v=" + EnemyVfxNumber(record.velocityX) + "," + EnemyVfxNumber(record.velocityY);
            return text;
        }

        // 根上同名池在原生调用之后的实况：池数 / 有挂点的池数 / 在播对象数 / 最新对象相对根的位置。
        private static string EnemyVfxPoolTrace(AIAnimator animator, string name)
        {
            int pools = 0, anchored = 0, live = 0;
            Vector3 newest = Vector3.zero;
            if (animator != null && animator.OtherVFX != null)
                for (int i = 0; i < animator.OtherVFX.Count; i++)
                {
                    AIAnimator.NamedVFXPool entry = animator.OtherVFX[i];
                    if (entry == null || entry.name != name || entry.vfxPool == null) continue;
                    pools++;
                    if (entry.anchorTransform != null) anchored++;
                    if (entry.vfxPool.effects == null) continue;
                    entry.vfxPool.ForEach(delegate(GameObject spawned)
                    {
                        if (spawned == null || !spawned.activeSelf) return;
                        live++;
                        newest = spawned.transform.position;
                    });
                }
            string text = " pools=" + pools + " anchored=" + anchored + " live=" + live;
            if (live > 0 && animator != null)
            {
                Vector3 root = animator.transform.position;
                text += " rel=" + EnemyVfxNumber(newest.x - root.x) + "," + EnemyVfxNumber(newest.y - root.y);
            }
            return text;
        }

        // 只读证据出口（供原生夹具读取通道计数；不改变任何发送/接收行为）。
        public static long EnemyVfxCapturedCount { get { return Instance == null ? 0 : Instance.vfxState.enemyVfxCaptured; } }
        public static long EnemyVfxSentCount { get { return Instance == null ? 0 : Instance.vfxState.enemyVfxSent; } }
        public static long EnemyVfxReceivedCount { get { return Instance == null ? 0 : Instance.vfxState.enemyVfxReceived; } }
        public static long EnemyVfxReplayedCount { get { return Instance == null ? 0 : Instance.vfxState.enemyVfxReplayed; } }
        public static long EnemyVfxSuppressedCount { get { return Instance == null ? 0 : Instance.vfxState.enemyVfxSuppressed; } }
    }
}
