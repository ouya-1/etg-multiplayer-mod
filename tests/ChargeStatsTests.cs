using System;
using System.Collections.Generic;
using UnityEngine;

public class PlayerStats
{
    public enum StatType { MovementSpeed = 0, EnemyProjectileSpeedMultiplier = 23, ChargeAmountMultiplier = 25 }
    public readonly float[] values = new float[31];
    public readonly List<int> reads = new List<int>();
    public int recalculations;
    public float GetStatValue(StatType type) { reads.Add((int)type); return values[(int)type]; }
    public void RecalculateStats() { recalculations++; }
}

public class StatModifier { public float amount; }

namespace EtgMultiplayer
{
    internal sealed class PlayerShotAfterImage { }

    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class Peer { public bool remoteHollow; }
        private void ApplyRemoteHollowPresentation(RemotePresentation state, tk2dBaseSprite body, bool hollow, bool visible) { }
        private void ReleaseRemoteHollowPresentation(RemotePresentation state) { }
        private void WriteDeathPresentation(byte[] packet, PlayerController player) { }
        private static void IngestDeathPresentation(Peer peer, byte[] packet) { }
        private static readonly System.Reflection.FieldInfo EnemyProjectileTurboModifier =
            typeof(PlayerController).GetField("m_turboEnemyBulletModifier");

        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot == slot) return peer;
            return null;
        }

        private sealed class ChargeRig
        {
            public readonly Rig view = new Rig();
            public readonly EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            public readonly EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            public readonly PlayerStats native = new PlayerStats();
            public readonly Gun gun;
            public readonly VFXPool pool = new VFXPool { type = VFXPoolType.Muzzle,
                effects = new[] { new VFXComplex { effects = new object[] { new GameObject("VFX_Charge_Shot_Charge") } } } };
            public byte[] report, snapshot;
            public float[] collected;
            public ChargeRig()
            {
                view.p.IsClient = true;
                view.p.mySlot = 3;
                Register(328, view.atlas);
                gun = PickupObjectDatabase.Guns[328];
                ProjectileModule module = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Charged };
                module.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile {
                    ChargeTime = 0.6f, UsesVfx = true, VfxPool = pool });
                gun.DefaultModule = module;
                view.p.IngestWeaponDescriptor(view.peer, Descriptor(328, view.atlas, 2));
                SetPhase(PhaseCharge, 7);
            }
            public void Publish(float multiplier, int connectionSlot = 1, int declaredSlot = 1,
                float enemySpeed = 1f, float turbo = 1f)
            {
                for (int position = 0; position < native.values.Length; position++) native.values[position] = 1f;
                native.values[25] = multiplier;
                native.values[23] = enemySpeed;
                PlayerController owner = new GameObject("stats-owner").AddComponent<PlayerController>();
                owner.stats = native;
                if (turbo != 1f) owner.m_turboEnemyBulletModifier = new StatModifier { amount = turbo };
                GameManager.Instance = new GameManager { PrimaryPlayer = owner };
                collected = new float[PlayerStatsWire.StatIndexCount];
                if (!sender.CollectLocalStatValues(collected)) throw new InvalidOperationException("actual collection failed");
                report = sender.BuildPlayerStatsPacket(declaredSlot, collected);
                host.AcceptPlayerStats(connectionSlot, report);
                snapshot = host.BuildPlayerStatsSnapshot();
                view.p.HandlePlayerStatsSnapshot(snapshot);
            }
            public void SetPhase(byte phase, ushort operation)
            {
                byte[] packet = Footer(328, 0, phase);
                BitConverter.GetBytes(operation).CopyTo(packet, WeaponPhaseOffset + 1);
                view.p.IngestWeaponFooter(view.peer, packet);
            }
            public void Draw(float delta)
            {
                Time.unscaledTime += delta;
                BraveTime.DeltaTime = delta;
                view.Draw();
            }
            public RemoteChargeState State { get { return view.p.remoteChargeStates[1]; } }
        }

        private static void ChargeWireCases()
        {
            Case("charge-old-indices-preserved", delegate {
                int[] original = { 0, 1, 2, 3, 4, 5, 6, 8, 9, 10, 11, 12, 15, 16, 17, 18, 21, 22, 28 };
                for (int position = 0; position < original.Length; position++)
                    if (PlayerStatsWire.StatIndexAt(position) != original[position]) return false;
                return true;
            });
            Case("charge-stat25-appended", delegate {
                return PlayerStatsWire.StatIndexAt(19) == 25;
            });
            Case("charge-enemy-speed-appended", delegate {
                return PlayerStatsWire.StatIndexCount == 21 && PlayerStatsWire.StatIndexAt(20) == 23;
            });
            Case("charge-actual-collect-final-value", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                return rig.native.reads.Contains(25) && rig.collected.Length == 21 && rig.collected[19] == 1.2f;
            });
            Case("charge-collect-normalized-enemy-speed", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f, 1, 1, 1.3f * 0.85f, 1.3f);
                return rig.native.reads.Contains(23) && rig.collected.Length == 21
                    && Near(rig.collected[20], 0.85f) && rig.collected[19] == 1.2f
                    && rig.native.values[23] == 1.3f * 0.85f;
            });
            Case("charge-uplink-113-count21", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                return rig.report.Length == 113 && rig.report[6] == 21 && rig.report[103] == 25
                    && BitConverter.ToSingle(rig.report, 104) == 1.2f
                    && rig.report[108] == 23 && BitConverter.ToSingle(rig.report, 109) == 1f;
            });
            Case("charge-host-uses-connection-slot", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f, 1, 2);
                return rig.host.statsSlotMismatch == 1 && rig.host.statsTable.Has(1) && !rig.host.statsTable.Has(2)
                    && rig.view.p.statsTable.Has(1) && !rig.view.p.statsTable.Has(2);
            });
            Case("charge-snapshot-109-per-row", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                return rig.snapshot.Length == 121 && PlayerStatsWire.SnapshotRecordSize == 109
                    && rig.snapshot[13] == 21 && rig.snapshot[111] == 25 && BitConverter.ToSingle(rig.snapshot, 112) == 1.2f
                    && rig.snapshot[116] == 23 && BitConverter.ToSingle(rig.snapshot, 117) == 1f;
            });
            Case("charge-snapshot-mirrors-final-value", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                float[] row = rig.view.p.statsTable.ValuesFor(1);
                return row != null && row.Length == 21 && row[19] == 1.2f && row[20] == 1f;
            });
            Case("charge-rejects-old-uplink-shape", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                byte[] oldPacket = new byte[103]; Array.Copy(rig.report, oldPacket, oldPacket.Length); oldPacket[6] = 19;
                return !PlayerStatsWire.Validate(oldPacket, ProtocolRevision);
            });
            Case("charge-rejects-old-snapshot-shape", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                byte[] oldPacket = new byte[111]; Array.Copy(rig.snapshot, oldPacket, oldPacket.Length); oldPacket[13] = 19;
                return !PlayerStatsWire.ValidateSnapshot(oldPacket, ProtocolRevision);
            });
            Case("charge-rejects-20-stat-uplink", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                byte[] oldPacket = new byte[108]; Array.Copy(rig.report, oldPacket, oldPacket.Length); oldPacket[6] = 20;
                return !PlayerStatsWire.Validate(oldPacket, ProtocolRevision);
            });
            Case("charge-rejects-20-stat-snapshot", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                byte[] oldPacket = new byte[116]; Array.Copy(rig.snapshot, oldPacket, oldPacket.Length); oldPacket[13] = 20;
                return !PlayerStatsWire.ValidateSnapshot(oldPacket, ProtocolRevision);
            });
            Case("charge-nonfinite-boundary-rejected", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f);
                BitConverter.GetBytes(float.NaN).CopyTo(rig.report, 104);
                return !PlayerStatsWire.Validate(rig.report, ProtocolRevision);
            });
            Case("charge-transport-does-not-recalculate", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f); rig.Publish(0f);
                return rig.native.recalculations == 0 && rig.native.values[25] == 0f;
            });
        }
        private static void ChargeConsumerCases()
        {
            Case("charge-enemy-speed-does-not-change-clock", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f, 1, 1, 0.65f); rig.Draw(0f); rig.Draw(0.5f);
                return Near(rig.State.elapsed, 0.6f) && rig.State.level == 0 && rig.view.p.remoteChargeSpawns == 1;
            });
            Case("charge-training-before-threshold", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f); rig.Draw(0f); rig.Draw(0.25f);
                return rig.State.level == -1 && rig.view.p.remoteChargeSpawns == 0 && rig.view.p.remoteChargeErrors == 0;
            });
            Case("charge-training-reaches-at-half-second", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f); rig.Draw(0f); rig.Draw(0.25f); rig.Draw(0.25f);
                return Near(rig.State.elapsed, 0.6f) && rig.State.level == 0 && rig.view.p.remoteChargeSpawns == 1;
            });
            Case("charge-training-uses-resource-pool-clone", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f); rig.Draw(0f); rig.Draw(0.5f);
                return rig.State.levels.Count == 1 && !ReferenceEquals(rig.State.levels[0].clone, rig.pool)
                    && ReferenceEquals(rig.State.levels[0].clone.effects[0].effects, rig.pool.effects[0].effects);
            });
            Case("charge-stable-level-spawns-once", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f); rig.Draw(0f); rig.Draw(0.5f); rig.Draw(0.1f); rig.Draw(0.1f);
                return rig.State.level == 0 && rig.view.p.remoteChargeSpawns == 1;
            });
            Case("charge-no-table-default-one", delegate {
                ChargeRig rig = new ChargeRig(); rig.Draw(0f); rig.Draw(0.5f);
                bool waiting = rig.State.level == -1 && Near(rig.State.elapsed, 0.5f);
                rig.Draw(0.1f);
                return waiting && rig.State.level == 0 && rig.view.p.remoteChargeSpawns == 1;
            });
            Case("charge-zero-keeps-zero-clock", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(0f); rig.Draw(0f); rig.Draw(0.8f);
                return rig.State.elapsed == 0f && rig.State.level == -1 && rig.view.p.remoteChargeSpawns == 0;
            });
            Case("charge-other-slots-do-not-change-primary", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(4f, 0, 0); rig.Publish(2f, 2, 2); rig.Draw(0f); rig.Draw(0.5f);
                return !rig.view.p.statsTable.Has(1) && Near(rig.State.elapsed, 0.5f) && rig.State.level == -1;
            });
            Case("charge-slot-two-uses-own-final-value", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(0f, 1, 1); rig.Publish(2f, 2, 2);
                Peer other = new Peer { assignedSlot = 2, remoteGunId = 328, remotePhase = PhaseCharge, remoteOperationId = 9 };
                GameObject gunObject = new GameObject("slot-two-gun");
                GunVisualResource resource = new GunVisualResource { nativeGun = rig.gun };
                BraveTime.DeltaTime = 0f;
                rig.view.p.UpdateRemoteChargeVisual(2, other, gunObject, resource, null, 0f, false);
                BraveTime.DeltaTime = 0.3f;
                rig.view.p.UpdateRemoteChargeVisual(2, other, gunObject, resource, null, 0f, false);
                RemoteChargeState state = rig.view.p.remoteChargeStates[2];
                return Near(state.elapsed, 0.6f) && state.level == 0 && rig.view.p.remoteChargeSpawns == 1;
            });
            Case("charge-new-mirror-value-updates-live-clock", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(0f); rig.Draw(0f); rig.Draw(0.3f);
                RemoteChargeState original = rig.State;
                rig.Publish(1.2f); rig.Draw(0.5f);
                return ReferenceEquals(original, rig.State) && Near(rig.State.elapsed, 0.6f)
                    && rig.State.level == 0 && rig.view.p.remoteChargeStarts == 1;
            });
            Case("charge-phase-release-retires", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f); rig.Draw(0f); rig.Draw(0.7f);
                RemoteChargeState previous = rig.State; GameObject anchor = previous.anchor;
                rig.SetPhase(PhaseIdle, 7); rig.Draw(0f);
                return !rig.view.p.remoteChargeStates.ContainsKey(1) && anchor.destroyQueued && previous.levels.Count == 0;
            });
            Case("charge-new-operation-starts-zero", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(1.2f); rig.Draw(0f); rig.Draw(0.7f);
                RemoteChargeState previous = rig.State;
                rig.SetPhase(PhaseCharge, 8); rig.Draw(0.1f);
                return !ReferenceEquals(previous, rig.State) && rig.State.elapsed == 0f && rig.State.level == -1
                    && rig.view.p.remoteChargeRetires == 1;
            });
            Case("charge-stats-reset-restores-default", delegate {
                ChargeRig rig = new ChargeRig(); rig.Publish(0f); rig.view.p.ResetPlayerStatsSession();
                rig.Draw(0f); rig.Draw(0.6f);
                return rig.view.p.statsTable.Count == 0 && rig.State.level == 0 && rig.view.p.remoteChargeSpawns == 1;
            });
        }
        public static int ChargeStatsMain()
        {
            ChargeWireCases(); ChargeConsumerCases();
            Console.WriteLine("CHARGE_STATS checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
    public static class ChargeStatsEntry
    {
        public static int Main() { return EtgMultiplayerPlugin.ChargeStatsMain(); }
    }
}
