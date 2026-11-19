using System;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int speedChecks, speedFailures;

        private static void Check(bool condition, string name)
        {
            speedChecks++;
            if (!condition) { speedFailures++; Console.WriteLine("FAIL " + name); }
        }

        private static void Equal(float actual, float expected, string name)
        {
            Check(Math.Abs(actual - expected) < 0.00001f, name + " actual=" + actual + " expected=" + expected);
        }

        private sealed class SpeedRig
        {
            public readonly EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            public readonly EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            public readonly GameManager hostGame = new GameManager { PrimaryPlayer = new PlayerController() };
            public readonly GameManager clientGame = new GameManager { PrimaryPlayer = new PlayerController() };

            public SpeedRig(bool turbo)
            {
                GameManager.IsTurboMode = turbo;
                TurboModeController.sEnemyBulletSpeedMultiplier = 1.3f;
                Projectile.SetBase(1f);
                for (int slot = 1; slot <= MaxPeers; slot++) host.peers[slot] = new Peer { assignedSlot = slot };
                UseHost();
                hostGame.PrimaryPlayer.stats.RecalculateStats(hostGame.PrimaryPlayer);
                hostGame.PrimaryPlayer.ApplyTurbo();
                UseClient();
                clientGame.PrimaryPlayer.stats.RecalculateStats(clientGame.PrimaryPlayer);
                clientGame.PrimaryPlayer.ApplyTurbo();
            }

            public void UseHost() { Instance = host; GameManager.Instance = hostGame; }
            public void UseClient() { Instance = client; GameManager.Instance = clientGame; }

            public void Equip(params float[] amounts)
            {
                UseClient();
                clientGame.PrimaryPlayer.passiveItems.Clear();
                foreach (float amount in amounts)
                    clientGame.PrimaryPlayer.passiveItems.Add(new PassiveItem { passiveStatModifiers = new[] {
                        StatModifier.Create(PlayerStats.StatType.EnemyProjectileSpeedMultiplier,
                            StatModifier.ModifyMethod.MULTIPLICATIVE, amount) } });
                clientGame.PrimaryPlayer.stats.RecalculateStats(clientGame.PrimaryPlayer);
            }

            public void Publish(int slot)
            {
                UseClient();
                client.mySlot = slot;
                client.statsBaselineSent = false;
                int previous = client.reports.Count;
                client.TickPlayerStats(0.26f);
                Check(client.reports.Count == previous + 1, "owner actual tick sends report");
                UseHost();
                host.AcceptPlayerStats(slot, client.reports[client.reports.Count - 1]);
            }

            public float Speed()
            {
                UseHost();
                Projectile.UpdateEnemyBulletSpeedMultiplier();
                return Projectile.Speed;
            }
        }

        private static void ContributionCases()
        {
            foreach (bool turbo in new[] { false, true })
            {
                SpeedRig rig = new SpeedRig(turbo);
                float environment = turbo ? 1.3f : 1f;
                Equal(rig.Speed(), environment, "empty remotes keep native total");
                rig.Equip(0.85f); rig.Publish(1);
                Equal(rig.Speed(), environment * 0.85f, "Bloody Eye effective source");
                rig.Equip(0.8f); rig.Publish(2);
                Equal(rig.Speed(), environment * 0.85f * 0.8f, "separate owners multiply once");
                rig.Equip(); rig.Publish(3);
                Equal(rig.Speed(), environment * 0.85f * 0.8f, "four processes do not repeat Turbo");
                rig.Equip(0.85f, 0.8f); rig.Publish(1);
                rig.Equip(); rig.Publish(2);
                Equal(rig.Speed(), environment * 0.85f * 0.8f, "same owner stacks native passives");
                rig.Equip(0.63f); rig.Publish(1);
                Equal(rig.Speed(), environment * 0.63f, "arbitrary effective modifier without pickup IDs");
                rig.Equip(0f); rig.Publish(1);
                Equal(rig.Speed(), 0f, "zero is an effective contribution");
                rig.Equip();
                rig.UseClient();
                Check(rig.client.statsDirty, "native recalc hook marks drop dirty");
                int recalculations = rig.clientGame.PrimaryPlayer.stats.Recalculations;
                float before = rig.clientGame.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.EnemyProjectileSpeedMultiplier);
                rig.client.TickPlayerStats(0.26f);
                rig.UseHost();
                rig.host.AcceptPlayerStats(1, rig.client.reports[rig.client.reports.Count - 1]);
                Equal(rig.Speed(), environment, "drop returns to native total");
                Check(recalculations == rig.clientGame.PrimaryPlayer.stats.Recalculations, "transport does not recalculate");
                Equal(rig.clientGame.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.EnemyProjectileSpeedMultiplier), before,
                    "transport does not rewrite owned stat values");
            }
        }

        private static void NativeCompositionCases()
        {
            SpeedRig rig = new SpeedRig(true);
            rig.Equip(0.8f); rig.Publish(1);
            rig.UseHost();
            rig.hostGame.PrimaryPlayer.passiveItems.Add(new PassiveItem { passiveStatModifiers = new[] {
                StatModifier.Create(PlayerStats.StatType.EnemyProjectileSpeedMultiplier, StatModifier.ModifyMethod.MULTIPLICATIVE, 0.85f) } });
            rig.hostGame.PrimaryPlayer.stats.RecalculateStats(rig.hostGame.PrimaryPlayer);
            rig.hostGame.Dungeon.newPlayerMultiplier = 0.7f;
            Projectile.SetBase(0.75f);
            Equal(rig.Speed(), 0.75f * 0.7f * 1.3f * 0.85f * 0.8f, "base dungeon local and remote compose natively");
            rig.hostGame.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
            rig.hostGame.SecondaryPlayer = new PlayerController();
            rig.hostGame.SecondaryPlayer.stats.BaseStatValues[23] = 0.6f;
            rig.hostGame.SecondaryPlayer.stats.RecalculateStats(rig.hostGame.SecondaryPlayer);
            Equal(rig.Speed(), 0.75f * 0.7f * 1.3f * 0.85f * 0.8f * 0.6f * 0.9f, "native secondary and coop preserved");
            rig.hostGame.Dungeon = null;
            Equal(rig.Speed(), 0.75f, "native no dungeon base branch preserved");
            rig = new SpeedRig(true);
            rig.Equip(0.85f); rig.Publish(1);
            rig.UseClient();
            GameManager.IsTurboMode = false;
            rig.Publish(1);
            Equal(rig.host.statsTable.ValueFor(1, PlayerStatsWire.EnemyProjectileSpeedPosition, -1f), 0.85f,
                "mode flag change before native removal does not distort contribution");
            rig.UseClient();
            rig.clientGame.PrimaryPlayer.ApplyTurbo();
            rig.Publish(1);
            Equal(rig.host.statsTable.ValueFor(1, PlayerStatsWire.EnemyProjectileSpeedPosition, -1f), 0.85f,
                "native Turbo removal converges");
            GameManager.IsTurboMode = true;
            TurboModeController.sEnemyBulletSpeedMultiplier = 1.6f;
            rig.UseClient(); rig.clientGame.PrimaryPlayer.ApplyTurbo(); rig.Publish(1);
            Equal(rig.host.statsTable.ValueFor(1, PlayerStatsWire.EnemyProjectileSpeedPosition, -1f), 0.85f,
                "reads installed Turbo amount instead of literal 1.3");
            rig.UseClient();
            float clientNative = PlayerStats.GetTotalEnemyProjectileSpeedMultiplier();
            Equal(clientNative, 1.6f * 0.85f, "client getter retains local native value");
            rig.UseHost(); rig.host.sessionStarted = false;
            Equal(PlayerStats.GetTotalEnemyProjectileSpeedMultiplier(), 1.3f, "inactive session leaves native total");
            rig.host.sessionStarted = true; rig.host.hosting = false;
            Equal(PlayerStats.GetTotalEnemyProjectileSpeedMultiplier(), 1.3f, "nonhost leaves native total");
            Instance = null;
            Equal(PlayerStats.GetTotalEnemyProjectileSpeedMultiplier(), 1.3f, "absent plugin leaves native total");
        }

        private static void LifecycleCases()
        {
            SpeedRig rig = new SpeedRig(false);
            rig.Equip(0.8f); rig.Publish(1);
            rig.host.peers[1].lastRx = PeerTimeout;
            Equal(rig.Speed(), 1f, "timeout contributes nothing");
            rig.host.peers.Remove(1);
            Equal(rig.Speed(), 1f, "removed connection contributes nothing");
            rig.host.peers[1] = new Peer { assignedSlot = 1 };
            Equal(rig.Speed(), 1f, "replacement connection does not reuse old contribution");
            rig.Publish(1);
            Equal(rig.Speed(), 0.8f, "equal valued new owner report establishes ownership");
            rig.host.peers[1].recoveryRequired = true;
            Equal(rig.Speed(), 1f, "recovering connection excluded");
            rig.host.peers[1].recoveryRequired = false;
            Peer departed = rig.host.peers[1];
            rig.host.peers.Remove(1);
            rig.host.ReleaseDepartedSeat(departed, "fixture");
            Check(!rig.host.statsTable.Has(1), "actual explicit leave removes row");
            rig.host.peers[1] = new Peer { assignedSlot = 1 };
            Equal(rig.Speed(), 1f, "explicit leave seat reuse defaults neutral");
            rig.Publish(1);
            rig.host.hostFloorCounter++;
            Equal(rig.Speed(), 1f, "getter before first new floor tick retires old rows");
            rig.client.myFloor++;
            rig.UseClient();
            int previous = rig.client.reports.Count;
            rig.client.ready = false;
            rig.client.TickPlayerStats(0.26f);
            Check(rig.client.reports.Count == previous && !rig.client.statsBaselineSent, "floor loading defers fresh baseline");
            rig.client.ready = true;
            rig.client.TickPlayerStats(0.26f);
            Check(rig.client.reports.Count == previous + 1, "floor ready forces baseline without another recalc");
            rig.UseHost();
            rig.host.AcceptPlayerStats(1, rig.client.reports[rig.client.reports.Count - 1]);
            Equal(rig.Speed(), 0.8f, "fresh floor baseline rebuilds contribution");
            rig.host.hostFloorCounter++;
            rig.host.AcceptPlayerStats(1, rig.client.reports[rig.client.reports.Count - 1]);
            rig.host.TickPlayerStats(0f);
            Equal(rig.Speed(), 0.8f, "new floor accepted before tick is not discarded by tick");
            rig.host.ResetVitalsSession();
            Check(rig.host.statsTable.Count == 0, "session reset removes rows from future snapshots");
            Equal(rig.Speed(), 1f, "actual vitals session reset retires contributions");
        }

        private static void WireCases()
        {
            SpeedRig rig = new SpeedRig(false);
            rig.Equip(0.85f); rig.Publish(1);
            byte[] report = rig.client.reports[0];
            int[] original = { 0, 1, 2, 3, 4, 5, 6, 8, 9, 10, 11, 12, 15, 16, 17, 18, 21, 22, 28, 25 };
            for (int position = 0; position < original.Length; position++)
                Check(PlayerStatsWire.StatIndexAt(position) == original[position], "old index order " + position);
            Check(report.Length == 113 && report[6] == 21 && report[108] == 23, "new report shape");
            Equal(BitConverter.ToSingle(report, 109), 0.85f, "wire carries effective contribution");
            byte[] snapshot = rig.host.BuildPlayerStatsSnapshot();
            Check(snapshot.Length == 121 && snapshot[13] == 21 && snapshot[116] == 23, "new snapshot shape");
            rig.UseClient(); rig.client.HandlePlayerStatsSnapshot(snapshot);
            Equal(rig.client.statsTable.ValueFor(1, PlayerStatsWire.EnemyProjectileSpeedPosition, -1f), 0.85f,
                "owner snapshot echo agrees");
            byte[] oldReport = new byte[108];
            Array.Copy(report, oldReport, oldReport.Length); oldReport[6] = 20;
            Check(!PlayerStatsWire.Validate(oldReport, ProtocolRevision), "old report shape rejected");
            byte[] oldSnapshot = new byte[116];
            Array.Copy(snapshot, oldSnapshot, oldSnapshot.Length); oldSnapshot[13] = 20;
            Check(!PlayerStatsWire.ValidateSnapshot(oldSnapshot, ProtocolRevision), "old snapshot shape rejected");
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, PlayerStatsWire.MaxAbsValue * 2f })
            {
                byte[] malformed = (byte[])report.Clone();
                BitConverter.GetBytes(invalid).CopyTo(malformed, 109);
                rig.UseHost(); rig.host.AcceptPlayerStats(1, malformed);
                Equal(rig.Speed(), 0.85f, "invalid contribution leaves accepted row unchanged");
            }
            Check(rig.host.statsRejected == 3, "boundary rejected malformed reports");
            report[5] = 2;
            rig.host.AcceptPlayerStats(1, report);
            Check(rig.host.statsSlotMismatch == 1 && !rig.host.statsTable.Has(2), "connection owns declared slot mismatch");
            rig.UseClient(); rig.Equip(0.8f); rig.client.transportResult = SendResult.WouldBlock;
            rig.client.TickPlayerStats(0.26f);
            Check(rig.client.statsDirty, "blocked transport preserves dirty change");
            rig.client.transportResult = SendResult.BufferConsumed;
            rig.client.TickPlayerStats(0.26f);
            rig.UseHost(); rig.host.AcceptPlayerStats(1, rig.client.reports[rig.client.reports.Count - 1]);
            Equal(rig.Speed(), 0.8f, "retry carries newest effective value");
        }

        public static int EnemyProjectileSpeedMain()
        {
            Harmony harmony = new Harmony("etgm.tests.enemy-speed-491");
            new EtgMultiplayerPlugin().InstallEnemyProjectileSpeedHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(PlayerStats), "RecalculateStats"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StatRecalcPostfix"));
            ContributionCases();
            NativeCompositionCases();
            LifecycleCases();
            WireCases();
            Console.WriteLine("ENEMY_PROJECTILE_SPEED checks=" + speedChecks + " failures=" + speedFailures
                + " nativeUnity=false realHarmony=true");
            return speedFailures == 0 ? 0 : 1;
        }
    }
}
