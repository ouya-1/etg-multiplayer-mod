using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly StatusDamageAttributionScopeCore statusDamageScope = new StatusDamageAttributionScopeCore();
        private readonly Dictionary<RuntimeGameActorEffectData, Guid> healthEffectOwners =
            new Dictionary<RuntimeGameActorEffectData, Guid>();

        private Guid CaptureStatusParticipant(int slot)
        {
            if (slot < 0)
            {
                if (statusDamageScope.DamageParticipant.HasValue) return statusDamageScope.DamageParticipant.Value;
                slot = applyingHitSlot >= 0 ? applyingHitSlot
                    : applyingEffectAttributionSlot >= 0 ? applyingEffectAttributionSlot
                    : applyingEffectSlot >= 0 ? applyingEffectSlot
                    : devolverScope != null ? 0 : -1;
            }
            if (slot < 0 || ParticipantForSlot(slot) == Guid.Empty) return Guid.Empty;
            // Ensure even a status-only hit has a ledger before the seat can turn over.
            return GetRunStats(slot).participantId;
        }

        private void InstallHealthEffectHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectAppliedTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "RemoveEffect", new[] { typeof(int), typeof(bool) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectRemovedTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(GameActorHealthEffect), "EffectTick"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectTickPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectTickFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HealthEffectActorDestroyedPrefix"));
        }

        private static IEnumerable<CodeInstruction> HealthEffectAppliedTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo applied = AccessTools.Method(typeof(GameActorEffect), "OnEffectApplied");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(applied))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyOwnedHealthEffect");
                }
                yield return instruction;
            }
        }

        private static void ApplyOwnedHealthEffect(GameActorEffect effect, GameActor actor,
            RuntimeGameActorEffectData effectData, float partialAmount)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.hosting && plugin.sessionStarted && actor is AIActor
                && (effect.GetType() == typeof(GameActorHealthEffect) || effect.GetType() == typeof(GameActorFireEffect)))
            {
                Guid owner = plugin.CaptureStatusParticipant(plugin.statusDamageScope.HealthHitSlot);
                if (owner != Guid.Empty) plugin.healthEffectOwners.Add(effectData, owner);
            }
            effect.OnEffectApplied(actor, effectData, partialAmount);
        }

        private static IEnumerable<CodeInstruction> HealthEffectRemovedTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo removed = AccessTools.Method(typeof(GameActorEffect), "OnEffectRemoved");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(removed))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RemoveOwnedHealthEffect");
                }
                yield return instruction;
            }
        }

        private static void RemoveOwnedHealthEffect(GameActorEffect effect, GameActor actor,
            RuntimeGameActorEffectData effectData)
        {
            if (Instance != null) Instance.healthEffectOwners.Remove(effectData);
            effect.OnEffectRemoved(actor, effectData);
        }

        private static void HealthEffectTickPrefix(GameActor actor, RuntimeGameActorEffectData effectData, ref Guid? __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            __state = plugin.statusDamageScope.DamageParticipant;
            if (!plugin.hosting || !plugin.sessionStarted || !(actor is AIActor)) return;
            Guid owner;
            plugin.healthEffectOwners.TryGetValue(effectData, out owner);
            plugin.statusDamageScope.EnterStatusDamage(owner);
        }

        private static void HealthEffectTickFinalizer(Guid? __state)
        {
            if (Instance != null) Instance.statusDamageScope.RestoreStatusDamage(__state);
        }

        private static void HealthEffectActorDestroyedPrefix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.healthEffectOwners.Count == 0) return;
            List<RuntimeGameActorEffectData> remove = new List<RuntimeGameActorEffectData>();
            foreach (RuntimeGameActorEffectData effect in plugin.healthEffectOwners.Keys)
                if (effect.actor == __instance) remove.Add(effect);
            foreach (RuntimeGameActorEffectData effect in remove) plugin.healthEffectOwners.Remove(effect);
        }

        // 插件诊断按字段名读取每个实例的 meter 表、火花及末次采样。
        private readonly MeterTable meterTable = new MeterTable(MaxPeers);
        private sealed class MetersTailState
        {
            public readonly List<int> meterSlotsScratch = new List<int>();
            public long meterCollectFailed, meterUpdates, meterVfxMissing;
            public long meterPresentFrames, meterPresentSlots;
        }

        private readonly MetersTailState metersTailState = new MetersTailState();
        private readonly Dictionary<int, PlayerMeterPresentation.MeterSparkState> meterSparks =
            new Dictionary<int, PlayerMeterPresentation.MeterSparkState>();

        private byte meterLastBits;
        private long meterReads, meterBursts;

        private byte CollectLocalMeterBits()
        {
            return PlayerMeterPresentation.CollectLocalMeterBits(ref meterLastBits, ref meterReads,
                ref metersTailState.meterCollectFailed);
        }

        private void NotePlayerMeters(int slot, byte bits)
        {
            PlayerMeterPresentation.NotePlayerMeters(meterTable, slot, bits, ref metersTailState.meterUpdates);
        }

        private void TickMeterPresentation(float dt)
        {
            if (dt <= 0f || !sessionStarted) return;
            metersTailState.meterPresentFrames++;
            PlayerMeterPresentation.TickMeterPresentation(this, dt, meterTable, meterSparks, metersTailState.meterSlotsScratch,
                ref metersTailState.meterPresentSlots, ref meterBursts, ref metersTailState.meterVfxMissing);
        }

        internal bool TryGetMeterBody(int slot, out UnityEngine.GameObject ghost, out PlayerMeterPresentation.Hitbox hitbox)
        {
            PlayerVitals vitals;
            if (ghosts.TryGetValue(slot, out ghost) && ghost != null
                && playerVitals.TryGetValue(slot, out vitals) && vitals != null)
            {
                hitbox.offset = vitals.hitboxOffset;
                hitbox.size = vitals.hitboxSize;
                return true;
            }
            hitbox = default(PlayerMeterPresentation.Hitbox);
            return false;
        }

        internal bool MeterSlotVisible(int slot) { return PresentationFor(slot).visible; }
        internal GameActorEffect MeterFireEffect() { return StatusEffectFor("fire"); }

        private void ResetMeterSession()
        {
            meterTable.Clear();
            meterSparks.Clear();
            meterLastBits = 0;
            meterReads = metersTailState.meterUpdates = meterBursts = metersTailState.meterVfxMissing = 0;
            metersTailState.meterPresentFrames = metersTailState.meterPresentSlots = 0;
        }

        private string DescribeMeterAuthority()
        {
            return PlayerMeterPresentation.DescribeMeterAuthority(meterTable, metersTailState.meterUpdates, meterReads,
                metersTailState.meterCollectFailed, meterBursts, metersTailState.meterVfxMissing, metersTailState.meterPresentSlots,
                metersTailState.meterPresentFrames, remotePlayers);
        }

        private int MeterDiagnosticState(out long faults, out int stealthSlots)
        {
            return PlayerMeterPresentation.MeterDiagnosticState(meterTable, metersTailState.meterCollectFailed,
                metersTailState.meterVfxMissing, remotePlayers, out faults, out stealthSlots);
        }

        // ---------------------------------------------------------------------------------------
        // 离线自检入口（`build/probe-stats-*` 反射驱动；**产品行为零改动**）。
        // ---------------------------------------------------------------------------------------

        // 从**产品自己那条上报路径**产出的字节里取状态位并落进权威表：偏移用的是
        // `MeterWire.StatusOffsetInCore`（与 `WriteVitalsCore`/`ReadVitalsCore` 同一个常量），
        // 所以"写进去的那一位"和"读出来的那一位"不可能各写一个 3。
        public string MeterAuthorityForTest(int slot, byte[] reportPacket)
        {
            if (reportPacket == null || reportPacket.Length < 8 + MeterWire.StatusOffsetInCore + 1) return "";
            byte raw = reportPacket[8 + MeterWire.StatusOffsetInCore];
            NotePlayerMeters(slot, raw);
            return DescribeMeterAuthority();
        }

        public string MeterAuthorityForTest()
        {
            return DescribeMeterAuthority();
        }

        // 位表本体（夹具不必自己写一份掩码）。
        public bool MeterBitForTest(int position)
        {
            return MeterWire.BitAt(position) != 0;
        }
    }
}
