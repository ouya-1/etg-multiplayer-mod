using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public static class EnemyStatusAllocationEntry
    {
        public static int Main() { return EtgMultiplayerPlugin.RunStatusAllocations(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static readonly Func<long> StatusAllocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        private static byte[] statusPacketSink;

        private static long MeasureStatusAllocation(Action action)
        {
            for (int iteration = 0; iteration < 64; iteration++) action();
            long before = StatusAllocated();
            for (int iteration = 0; iteration < 4096; iteration++) action();
            return StatusAllocated() - before;
        }

        internal static int RunStatusAllocations()
        {
            RunStatusRegressions();
            EtgMultiplayerPlugin host = New(true), client = New(false);
            Color clear = new Color(1, 1, 1, 0);
            for (int identifier = 0; identifier < 60; identifier++)
            {
                AIActor actor = new AIActor();
                client.enemyStates[identifier] = new EnemyState { actor = actor };
                client.ApplyEnemyStatusToActor(identifier, actor, 0, clear);
                client.ApplyEnemyStatusToActor(identifier, actor, StatusOtherTintBit, Color.white);
            }
            Check("unaffected-and-tint-only-enemies-have-no-vfx-tick-registration", client.enemyStatusVfxByEntity.Count == 0);
            AIActor receiver = client.enemyStates[10].actor;
            long receive = MeasureStatusAllocation(delegate { client.ApplyEnemyStatusToActor(10, receiver, 0, clear); });
            Check("steady-status-receive-allocates-no-temporary-arrays", receive == 0);

            long required = MeasureStatusAllocation(delegate {
                statusPacketSink = new byte[8 + 60 * EnemyStatusRecordSize];
                statusPacketSink = new byte[8 + EnemyStatusRecordSize];
            });
            long send = MeasureStatusAllocation(delegate { host.sent.Clear(); host.TickEnemyStatus(1f); });
            Check("steady-status-send-allocates-only-existing-packet-buffers", send == required);
            byte[] packet = host.sent[0];
            Check("status-packet-keeps-magic-id-and-record-length", BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic
                && BitConverter.ToUInt16(packet, 8) == 10 && packet.Length == 8 + EnemyStatusRecordSize);

            foreach (byte flags in new[] { EnemyDeathProfiles.StatusBurning, StatusGreenFireBit,
                (byte)(EnemyDeathProfiles.StatusBurning | StatusGreenFireBit) })
            {
                client = New(false);
                client.SyncEnemyStatusVfx(10, client.enemyStates[10].actor, flags);
                long burning = MeasureStatusAllocation(delegate { client.TickBurningSparks(.01f); });
                Check("steady-burning-has-no-per-frame-params-array-" + flags, burning == 0);
                Console.WriteLine("ALLOC burning=" + flags + " iterations=4096 actual=" + burning);
                client.SyncEnemyStatusVfx(10, client.enemyStates[10].actor, 0);
                int before = GlobalSparksDoer.calls;
                client.TickBurningSparks(1f);
                Check("cleared-fire-stops-emission-" + flags, GlobalSparksDoer.calls == before);
            }
            Console.WriteLine("ALLOC status-send iterations=4096 actual=" + send + " packetBuffers=" + required);
            Console.WriteLine("ALLOC status-receive iterations=4096 actual=" + receive);
            Console.WriteLine("STATUS1311 checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
