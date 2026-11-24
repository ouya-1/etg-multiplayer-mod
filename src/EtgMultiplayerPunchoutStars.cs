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
        // already reports the authoritative result over 0x21 MsgEnemyHitAck.  This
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
                harmony.Patch(worldPacket, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("PunchoutHitAckPrefix")));
                harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PunchoutDamageTranspiler"));
                harmony.Patch(AccessTools.Method(typeof(PunchoutGunController), "RemoveAllStars"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PunchoutStarsClearedPostfix"));
                punchoutHooked = 1;
                LogBoth("Punchout star hooks installed (0x21 confirmed-hit ack -> native star).");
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

        public static IEnumerable<CodeInstruction> PunchoutDamageTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(damage))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction source = new CodeInstruction(OpCodes.Ldarg_0);
                source.labels.AddRange(instruction.labels);
                source.blocks.AddRange(instruction.blocks);
                yield return source;
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPunchoutProjectileDamage"));
            }
        }

        public static void ApplyPunchoutProjectileDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory category,
            bool ignoreFrames, PixelCollider collider, bool ignoreCaps, Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted)
            {
                health.ApplyDamage(damage, direction, sourceName, damageTypes, category, ignoreFrames, collider, ignoreCaps);
                return;
            }
            PunchoutGunController previous = plugin.punchoutDamageController;
            plugin.punchoutDamageController = null;
            if (projectile.OnHitEnemy != null)
            {
                Action<Projectile, SpeculativeRigidbody, bool> onHit = projectile.OnHitEnemy;
                if (onHit.Target is PunchoutGunController)
                {
                    if (onHit.Method == plugin.punchoutHandleEnemyHit)
                        plugin.punchoutDamageController = (PunchoutGunController)onHit.Target;
                }
                else
                {
                    PlayerController owner = projectile.Owner as PlayerController;
                    if (owner == null || owner.CurrentGun == null || owner.CurrentGun.PickupObjectId == PunchoutGunId)
                    {
                        foreach (Delegate callback in onHit.GetInvocationList())
                            if (callback.Target is PunchoutGunController && callback.Method == plugin.punchoutHandleEnemyHit)
                            {
                                plugin.punchoutDamageController = (PunchoutGunController)callback.Target;
                                break;
                            }
                    }
                }
            }
            try
            {
                health.ApplyDamage(damage, direction, sourceName, damageTypes, category, ignoreFrames, collider, ignoreCaps);
            }
            finally { plugin.punchoutDamageController = previous; }
        }

        // Runs before the dispatcher removes the pending entry.  Never rethrows: a
        // receive-pump prefix must not be able to break packet handling.
        public static bool PunchoutHitAckPrefix(byte[] data, PeerHandle from)
        {
            EtgMultiplayerPlugin plugin = Instance;
            try
            {
                if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
                if (data == null || data.Length < 22 || data[4] != MsgEnemyHitAck) return true;
                if (plugin.punchoutHooked == 0) return true;
                uint sequence = BitConverter.ToUInt32(data, 8);
                if (!plugin.pendingEnemyHits.ContainsKey(sequence)) return true;
                plugin.ConfirmPunchoutHit(data);
            }
            catch (Exception)
            {
                if (plugin != null) plugin.punchoutAckErrors++;
            }
            return true;
        }

        private void ConfirmPunchoutHit(byte[] data)
        {
            float applied = BitConverter.ToSingle(data, 12);
            float remaining = BitConverter.ToSingle(data, 16);
            ushort targetId = BitConverter.ToUInt16(data, 20);
            if (!IsFinite(applied) || !IsFinite(remaining) || applied <= 0f || remaining > 0f)
            {
                punchoutAckNotFatal++;
                return;
            }
            uint sequence = BitConverter.ToUInt32(data, 8);
            if (PunchoutAckSeen(sequence))
            {
                punchoutAckDedup++;
                return;
            }
            GameManager gameManager = GameManager.Instance;
            PlayerController player = gameManager != null ? gameManager.PrimaryPlayer : null;
            if (player == null || player.inventory == null || punchoutHandleEnemyHit == null
                || !GameUIRoot.HasInstance)
            {
                punchoutAckUnavailable++;
                return;
            }
            PendingEnemyHit pending;
            if (!pendingEnemyHits.TryGetValue(sequence, out pending) || pending == null)
            {
                punchoutAckMissed++;
                return;
            }
            PunchoutGunController controller = pending.punchoutController;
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
                punchoutHandleEnemyHit.Invoke(controller, new object[] { null, targetBody, true });
                punchoutAckDelivered++;
                PunchoutLog("PUNCHOUT-STAR seq=" + sequence + " applied=" + applied
                    + " remaining=" + remaining + " gun=" + PunchoutGunId
                    + " target=" + (targetBody != null ? targetId.ToString() : "none"));
            }
            catch (Exception error)
            {
                punchoutAckErrors++;
                PunchoutLog("PUNCHOUT-STAR-INVOKE-FAIL seq=" + sequence + " " + error.GetType().Name);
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

        private void PunchoutLog(string message)
        {
            try
            {
                float now = Time.unscaledTime;
                if (punchoutLogCount >= PunchoutLogLimit) return;
                if (punchoutLogCount > 0 && now - punchoutLogAt < PunchoutLogSeconds) return;
                punchoutLogAt = now;
                punchoutLogCount++;
                LogBoth(message + (punchoutLogCount == PunchoutLogLimit
                    ? " (punchout log cap reached)" : string.Empty));
            }
            catch (Exception)
            {
            }
        }
    }
}
