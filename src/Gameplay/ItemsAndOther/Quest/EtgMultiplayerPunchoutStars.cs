using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #231 (Boxing Glove): the client suppresses local enemy damage in
        // BeforeEnemyDamage, so the local Projectile.OnHitEnemy never sees the fatal
        // hit and the native PunchoutGunController never records a star.  The host
        // reports the authoritative result in single or batched hit ACKs. This
        // file rebuilds only that fatal context on this machine, once per accepted
        // ack, by invoking the native private HandleEnemyHit.  Zero wire change:
        // no opcode/footer/descriptor/Revision is touched.  The native controller
        // still enforces the 3-star cap, the charge-animation override and the
        // clear-on-damage/drop paths.
        private const int PunchoutGunId = 539;
        private const int PunchoutAckRingSize = 64;
        private const int PunchoutLogLimit = 40;
        private const float PunchoutLogSeconds = 1f;

        private long punchoutHooked;
        private long punchoutAckDelivered;
        private long punchoutAckMissed;
        private long punchoutAckDedup;
        private long punchoutAckNotFatal;
        private long punchoutAckUnavailable;
        private long punchoutAckErrors;
        private readonly uint[] punchoutAckRingSeq = new uint[PunchoutAckRingSize];
        private readonly uint[] punchoutAckRingEpoch = new uint[PunchoutAckRingSize];
        private int punchoutAckRingCursor;
        private int punchoutLogCount;
        private float punchoutLogAt;
        private MethodInfo punchoutHandleEnemyHit;
        private Action<PunchoutGunController, Projectile, SpeculativeRigidbody, bool> punchoutDeliver;
        private PunchoutGunController punchoutDamageController;

        private void InstallPunchoutStarHooks(Harmony harmony)
        {
            try
            {
                MethodInfo worldPacket = AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleWorldPacket",
                    new Type[] { typeof(byte[]), typeof(PeerHandle) });
                // public static: the install site resolves the prefix by Type.GetMethod(string), which
                // only finds public methods (LifeOrbHitAckPrefix precedent, ActiveEffects.cs).
                punchoutHandleEnemyHit = AccessTools.Method(typeof(PunchoutGunController), "HandleEnemyHit",
                    new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
                if (worldPacket == null || punchoutHandleEnemyHit == null)
                {
                    punchoutHooked = 0;
                    LogBoth("Punchout star hooks PARTIAL: world-packet=" + (worldPacket != null)
                        + " native-handler=" + (punchoutHandleEnemyHit != null)
                        + "; confirmed fatal hits are not rebuilt on this build.");
                    return;
                }
                BindPunchoutHandler();
                harmony.Patch(worldPacket, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("PunchoutHitAckPrefix")));
                harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PunchoutDamageTranspiler"));
                harmony.Patch(AccessTools.Method(typeof(PunchoutGunController), "RemoveAllStars"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PunchoutStarsClearedPostfix"));
                punchoutHooked = 1;
                LogBoth("Punchout star hooks installed (single/batched confirmed hit -> native star).");
            }
            catch (Exception error)
            {
                punchoutHooked = 0;
                LogBoth("Punchout star hooks failed: " + error);
            }
        }

        public static void PunchoutStarsClearedPostfix(PunchoutGunController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            foreach (PendingEnemyHit pending in plugin.pendingEnemyHits.Values)
                if (ReferenceEquals(pending.punchoutController, __instance)) pending.punchoutController = null;
        }

        public static IEnumerable<CodeInstruction> PunchoutDamageTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            Type[] signature = { typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) };
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", signature);
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            int anchor = -1;
            for (int i = 0; i < code.Count; i++)
                if (damage != null && code[i].opcode == OpCodes.Callvirt && Equals(code[i].operand, damage))
                {
                    if (anchor != -1) return code; // changed method: never widen the damage scope
                    anchor = i;
                }
            if (anchor < 0 || damage.ReturnType != typeof(void) || !PunchoutNineAtCall(code, anchor)) return code;

            // Vanilla leaves the receiver on the stack while computing the eight arguments.
            // Spill only evaluated values; exception regions must start with an empty stack.
            LocalBuilder[] slots = new LocalBuilder[9];
            slots[0] = generator.DeclareLocal(typeof(HealthHaver));
            for (int i = 0; i < signature.Length; i++) slots[i + 1] = generator.DeclareLocal(signature[i]);
            LocalBuilder scope = generator.DeclareLocal(typeof(PunchoutDamageScope));
            List<CodeInstruction> pre = new List<CodeInstruction>();
            for (int i = slots.Length - 1; i >= 0; i--) pre.Add(new CodeInstruction(OpCodes.Stloc, slots[i]));
            pre[0].labels.AddRange(code[anchor].labels);
            code[anchor].labels.Clear();
            pre.Add(new CodeInstruction(OpCodes.Ldarg_0));
            pre.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "EnterPunchoutDamage")));
            pre.Add(new CodeInstruction(OpCodes.Stloc, scope));
            for (int i = 0; i < slots.Length; i++)
            {
                CodeInstruction load = new CodeInstruction(OpCodes.Ldloc, slots[i]);
                if (i == 0) load.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                pre.Add(load);
            }
            code.InsertRange(anchor, pre);
            // Preserve the original callvirt and its signature for GC's two single-instruction
            // MatchCallvirt<HealthHaver>("ApplyDamage") probes (before/after the same call).
            int after = anchor + pre.Count + 1;
            CodeInstruction restore = new CodeInstruction(OpCodes.Ldloc, scope);
            restore.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginFinallyBlock));
            CodeInstruction finish = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ExitPunchoutDamage"));
            finish.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
            code.Insert(after, restore);
            code.Insert(after + 1, finish);
            return code;
        }

        // A live evaluation-stack prefix cannot survive a leave/finally. Reject before
        // declaring locals or moving labels. Unknown flow, EH and incompatible joins fail closed.
        private static bool PunchoutNineAtCall(List<CodeInstruction> code, int anchor)
        {
            Dictionary<Label, int> labels = new Dictionary<Label, int>();
            int[] depths = new int[code.Count];
            for (int i = 0; i < code.Count; i++)
            {
                depths[i] = -1;
                if (code[i].blocks.Count != 0 || !PunchoutOperandKnown(code[i])) return false;
                foreach (Label l in code[i].labels)
                {
                    if (labels.ContainsKey(l)) return false;
                    labels.Add(l, i);
                }
            }
            Queue<int> todo = new Queue<int>();
            depths[0] = 0; todo.Enqueue(0);
            while (todo.Count != 0)
            {
                int i = todo.Dequeue(), d = depths[i];
                CodeInstruction ins = code[i]; OpCode op = ins.opcode;
                if (op == OpCodes.Jmp || op.OpCodeType == OpCodeType.Prefix) return false;
                if (op == OpCodes.Ret || op == OpCodes.Throw || op == OpCodes.Rethrow) continue;
                if (op == OpCodes.Endfinally || op == OpCodes.Endfilter) return false;
                int pop, push;
                if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Newobj)
                {
                    MethodBase m = ins.operand as MethodBase;
                    if (m == null || (m.CallingConvention & CallingConventions.VarArgs) != 0) return false;
                    pop = m.GetParameters().Length + (op != OpCodes.Newobj && !m.IsStatic ? 1 : 0);
                    MethodInfo mi = m as MethodInfo;
                    push = op == OpCodes.Newobj || (mi != null && mi.ReturnType != typeof(void)) ? 1 : 0;
                }
                else
                {
                    pop = PunchoutStackCount(op.StackBehaviourPop); push = PunchoutStackCount(op.StackBehaviourPush);
                    if (pop < 0 || push < 0) return false;
                }
                if (d < pop) return false;
                d = op == OpCodes.Leave || op == OpCodes.Leave_S ? 0 : d - pop + push;
                if (op.FlowControl == FlowControl.Branch || op.FlowControl == FlowControl.Cond_Branch)
                {
                    Label[] jumps = op == OpCodes.Switch ? (Label[])ins.operand : new Label[] { (Label)ins.operand };
                    foreach (Label l in jumps)
                    {
                        int dest;
                        if (!labels.TryGetValue(l, out dest) || !PunchoutMergeDepth(depths,todo,dest,d)) return false;
                    }
                    if (op.FlowControl == FlowControl.Branch) continue;
                }
                if (i + 1 >= code.Count || !PunchoutMergeDepth(depths,todo,i+1,d)) return false;
            }
            return depths[anchor] == 9;
        }

        // CodeInstruction exposes object operands. Do not infer control flow from their runtime
        // shape until it agrees with the encoded operand kind; reserved prefix bytes have
        // fixed-looking stack behaviour, but are not executable IL.
        private static bool PunchoutOperandKnown(CodeInstruction ins)
        {
            OpCode op = ins.opcode;
            object v = ins.operand;
            if (op.Size == 0 || (op.OpCodeType != OpCodeType.Macro && op.OpCodeType != OpCodeType.Primitive
                && op.OpCodeType != OpCodeType.Objmodel) || op == OpCodes.Jmp) return false;
            switch (op.OperandType)
            {
                case OperandType.InlineNone: return v == null;
                case OperandType.ShortInlineBrTarget: case OperandType.InlineBrTarget: return v is Label;
                case OperandType.InlineSwitch: return v is Label[];
                case OperandType.InlineMethod:
                    if (op == OpCodes.Newobj) return v is ConstructorInfo && !((ConstructorInfo)v).IsStatic;
                    if (op == OpCodes.Callvirt || op == OpCodes.Ldvirtftn) return v is MethodInfo && !((MethodInfo)v).IsStatic;
                    return v is MethodBase;
                case OperandType.InlineField: return v is FieldInfo;
                case OperandType.InlineType: return v is Type;
                case OperandType.InlineTok: return v is Type || v is FieldInfo || v is MethodBase;
                case OperandType.InlineString: return v is string;
                case OperandType.InlineI: return v is int;
                case OperandType.InlineI8: return v is long;
                case OperandType.ShortInlineI: return v is sbyte || v is byte || (v is int && (int)v >= -128 && (int)v <= 127);
                case OperandType.InlineR: return v is double;
                case OperandType.ShortInlineR: return v is float;
                case OperandType.InlineVar: case OperandType.ShortInlineVar:
                    bool local = op == OpCodes.Ldloc || op == OpCodes.Ldloc_S || op == OpCodes.Stloc
                        || op == OpCodes.Stloc_S || op == OpCodes.Ldloca || op == OpCodes.Ldloca_S;
                    int index;
                    if (v is LocalBuilder && local) index = ((LocalBuilder)v).LocalIndex;
                    else if (v is byte) index = (byte)v;
                    else if (v is ushort) index = (ushort)v;
                    else if (v is short) index = (short)v;
                    else if (v is int) index = (int)v;
                    else return false;
                    return index >= 0 && index <= (op.OperandType == OperandType.ShortInlineVar ? 255 : 65535);
                default: return false; // InlineSig/calli, obsolete or unknown operand categories
            }
        }

        private static bool PunchoutMergeDepth(int[] depths, Queue<int> todo, int index, int depth)
        {
            if (depths[index] >= 0) return depths[index] == depth;
            depths[index] = depth; todo.Enqueue(index); return true;
        }

        private static int PunchoutStackCount(StackBehaviour s)
        {
            switch (s)
            {
                case StackBehaviour.Pop0: case StackBehaviour.Push0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref:
                case StackBehaviour.Push1: case StackBehaviour.Pushi: case StackBehaviour.Pushi8:
                case StackBehaviour.Pushr4: case StackBehaviour.Pushr8: case StackBehaviour.Pushref: return 1;
                case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi:
                case StackBehaviour.Popi_popi8: case StackBehaviour.Popi_popr4: case StackBehaviour.Popi_popr8:
                case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: case StackBehaviour.Push1_push1: return 2;
                case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_pop1:
                case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8:
                case StackBehaviour.Popref_popi_popr4: case StackBehaviour.Popref_popi_popr8:
                case StackBehaviour.Popref_popi_popref: return 3;
                default: return -1;
            }
        }

        public struct PunchoutDamageScope
        {
            internal EtgMultiplayerPlugin plugin;
            internal PunchoutGunController previous;
        }

        public static PunchoutDamageScope EnterPunchoutDamage(Projectile projectile)
        {
            PunchoutDamageScope scope = new PunchoutDamageScope();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted) return scope;
            PunchoutGunController current = null;
            Action<Projectile, SpeculativeRigidbody, bool> onHit = projectile.OnHitEnemy;
            if (onHit != null)
            {
                if (onHit.Target is PunchoutGunController && onHit.Method == plugin.punchoutHandleEnemyHit)
                    current = (PunchoutGunController)onHit.Target;
                else
                {
                    foreach (Delegate callback in onHit.GetInvocationList())
                        if (callback.Target is PunchoutGunController && callback.Method == plugin.punchoutHandleEnemyHit)
                        {
                            current = (PunchoutGunController)callback.Target;
                            break;
                        }
                }
            }
            scope.plugin = plugin;
            scope.previous = plugin.punchoutDamageController;
            plugin.punchoutDamageController = current;
            return scope;
        }

        public static void ExitPunchoutDamage(PunchoutDamageScope scope)
        {
            if (!ReferenceEquals(scope.plugin, null)) scope.plugin.punchoutDamageController = scope.previous;
        }

        // Single ACKs enter through Harmony only. Batches invoke the same observer
        // on each reconstructed record, while its captured ticket is still live.
        public static bool PunchoutHitAckPrefix(byte[] data, PeerHandle from)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.ObservePunchoutAck(data);
            return true;
        }

        private void ObservePunchoutAck(byte[] data)
        {
            try
            {
                if (!sessionStarted || !IsClient || punchoutHooked == 0) return;
                if (data == null || data.Length < 22 || data[4] != MsgEnemyHitAck) return;
                uint sequence = BitConverter.ToUInt32(data, 8);
                PendingEnemyHit pending;
                if (TryGetAckHit(sequence, out pending)) ConfirmPunchoutHit(data, sequence, pending);
            }
            catch (Exception) { punchoutAckErrors++; }
        }

        // Bind once, not one object[] and boxed boolean per confirmed fatal hit.
        // Older runtimes may not allow an open delegate to a private method.
        private void BindPunchoutHandler()
        {
            try
            {
                punchoutDeliver = (Action<PunchoutGunController, Projectile, SpeculativeRigidbody, bool>)
                    Delegate.CreateDelegate(typeof(Action<PunchoutGunController, Projectile, SpeculativeRigidbody, bool>),
                        punchoutHandleEnemyHit);
            }
            catch (Exception) { punchoutDeliver = null; }
        }

        private void ConfirmPunchoutHit(byte[] data, uint sequence, PendingEnemyHit pending)
        {
            float applied = BitConverter.ToSingle(data, 12);
            float remaining = BitConverter.ToSingle(data, 16);
            ushort targetId = BitConverter.ToUInt16(data, 20);
            if (!IsFinite(applied) || !IsFinite(remaining) || applied <= 0f || remaining > 0f)
            {
                punchoutAckNotFatal++;
                return;
            }
            if (pending.punchoutObserved || PunchoutAckSeen(sequence))
            {
                punchoutAckDedup++;
                return;
            }
            pending.punchoutObserved = true;
            PunchoutGunController controller = pending.punchoutController;
            GameManager gameManager = GameManager.Instance;
            PlayerController player = gameManager != null ? gameManager.PrimaryPlayer : null;
            if (player == null || player.inventory == null || punchoutHandleEnemyHit == null
                || !GameUIRoot.HasInstance)
            {
                punchoutAckUnavailable++;
                return;
            }
            if (controller == null)
            {
                punchoutAckMissed++;
                return;
            }
            SpeculativeRigidbody targetBody = null;
            try
            {
                EnemyState enemy;
                if (enemyStates.TryGetValue(targetId, out enemy) && enemy != null
                    && enemy.actor != null)
                {
                    targetBody = enemy.actor.specRigidbody;
                }
            }
            catch (Exception)
            {
            }
            try
            {
                if (punchoutDeliver != null) punchoutDeliver(controller, null, targetBody, true);
                else punchoutHandleEnemyHit.Invoke(controller, new object[] { null, targetBody, true });
                punchoutAckDelivered++;
                PunchoutLog(sequence, applied, remaining, targetId, targetBody != null, null);
            }
            catch (Exception error)
            {
                punchoutAckErrors++;
                PunchoutLog(sequence, applied, remaining, targetId, false, error);
            }
        }

        // ring entry is (sessionEpoch, sequence): ResetCombatSession resets
        // nextHitSequence to 0, so sequence-only dedup would drop the first acks of a
        // new session.  sessionEpoch is only 0 before a session exists; the prefix's
        // sessionStarted gate already rejects that case.
        private bool PunchoutAckSeen(uint sequence)
        {
            uint epoch = sessionEpoch;
            for (int i = 0; i < PunchoutAckRingSize; i++)
            {
                if (punchoutAckRingSeq[i] == sequence && punchoutAckRingEpoch[i] == epoch) return true;
            }
            punchoutAckRingSeq[punchoutAckRingCursor] = sequence;
            punchoutAckRingEpoch[punchoutAckRingCursor] = epoch;
            punchoutAckRingCursor = (punchoutAckRingCursor + 1) % PunchoutAckRingSize;
            return false;
        }

        private void PunchoutLog(uint sequence, float applied, float remaining, ushort targetId,
            bool hasTarget, Exception error)
        {
            try
            {
                float now = Time.unscaledTime;
                if (punchoutLogCount >= PunchoutLogLimit) return;
                if (punchoutLogCount > 0 && now - punchoutLogAt < PunchoutLogSeconds) return;
                punchoutLogAt = now;
                punchoutLogCount++;
                string message = error == null
                    ? "PUNCHOUT-STAR seq=" + sequence + " applied=" + applied
                        + " remaining=" + remaining + " gun=" + PunchoutGunId
                        + " target=" + (hasTarget ? targetId.ToString() : "none")
                    : "PUNCHOUT-STAR-INVOKE-FAIL seq=" + sequence + " " + error.GetType().Name;
                LogBoth(message + (punchoutLogCount == PunchoutLogLimit
                    ? " (punchout log cap reached)" : string.Empty));
            }
            catch (Exception)
            {
            }
        }
    }
}
