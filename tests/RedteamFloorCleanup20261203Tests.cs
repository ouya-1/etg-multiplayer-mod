using System;
using System.Collections.Generic;
using Dungeonator;

public sealed class AIActor { }
namespace Dungeonator { public sealed class RoomHandler { } }
namespace UnityEngine { internal sealed class FloorCleanupProjection { } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState
        {
            public byte hostSnapShadow = EnemySnapWire.DefaultShadowSprite, hostSnapBeamHold;
            public byte hostSnapFlags, hostSnapClip, hostSnapFrame;
            public short hostSnapQuantX, hostSnapQuantY;
            public float hostSnapHeight, hostSnapClipFps, hostSnapTimeScale = EnemySnapWire.DefaultTimeScale;
            public EnemyGunPose hostSnapGunPose;
            public uint sampleSeq;
        }

        private sealed class ResetPlan
        {
            public bool worldStarted = true;
            public readonly GunSoulResetWire.Frame frame = new GunSoulResetWire.Frame { phase = 1 };
            public readonly List<byte[]> worldPackets = new List<byte[]>();
        }

        private readonly ResetPlan gunSoulReset = new ResetPlan();
        private bool IsClient, sessionStarted = true;
        private uint sessionEpoch = 7;
        private readonly Guid wireSessionId = Guid.NewGuid();
        private int myFloor, hostFloorCounter = 4;
        private readonly List<ushort> deliveredIds = new List<ushort>();
        private bool nestedLeaseDisjoint, outerBytesStable;
        private byte[] borrowedOuter;
        private Action nestedBroadcast;
        private static uint LocalOriginBinding() { return 88; }
        private void EnsureWireSession() { }
        private bool TryCoalesceWorldBroadcast(byte[] inner) { return false; }

        private void BroadcastPacket(byte[] wrapped)
        {
            int inner = WireProtocol.EnvelopeSize;
            ushort id = BitConverter.ToUInt16(wrapped, inner + EnemySnapWire.HeaderSize);
            Action nested = nestedBroadcast;
            if (nested != null)
            {
                nestedBroadcast = null;
                borrowedOuter = wrapped;
                byte[] snapshot = (byte[])wrapped.Clone();
                nested();
                borrowedOuter = null;
                outerBytesStable = SameBytes(wrapped, snapshot);
            }
            else if (borrowedOuter != null)
                nestedLeaseDisjoint = !ReferenceEquals(wrapped, borrowedOuter);
            deliveredIds.Add(id);
        }

        private static bool SameBytes(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            for (int index = 0; index < left.Length; index++)
                if (left[index] != right[index]) return false;
            return true;
        }

        private void SeedOldFloor()
        {
            var actor = new AIActor();
            var room = new RoomHandler();
            playerProjectileTargets.Add(actor);
            playerMeleeTargets.Add(actor);
            companionTargets.Add(actor);
            clientItemReplicaTargets.Add(actor);
            occDiagRoomBlack[room] = 1;
            occDiagRoomMapped[room] = 2;
            occDiagRooms.Add(new OccDiagRoomStat { room = room });
            roomEventsLogged.Add("same-room-name");
            enemyBodyDiagReported.Add(9);
            viewportRejectLogAt["stale-floor"] = 5f;
            viewportGateLogAt["floor"] = 5f;
            environmentLogLast["unknown-reply"] = 5f;
            chestCarryLogLast["announce"] = 5f;
            environmentLogSuppressed = 3;
            chestCarryLogSuppressed = 5;
        }

        private void AssertCleared(string stage)
        {
            Check(playerProjectileTargets.Count == 0, stage + " playerProjectileTargets");
            Check(playerMeleeTargets.Count == 0, stage + " playerMeleeTargets");
            Check(companionTargets.Count == 0, stage + " companionTargets");
            Check(clientItemReplicaTargets.Count == 0, stage + " clientItemReplicaTargets");
            Check(occDiagRoomBlack.Count == 0, stage + " occDiagRoomBlack");
            Check(occDiagRoomMapped.Count == 0, stage + " occDiagRoomMapped");
            Check(occDiagRooms.Count == 0, stage + " occDiagRooms");
            Check(roomEventsLogged.Count == 0, stage + " roomEventsLogged");
            Check(enemyBodyDiagReported.Count == 0, stage + " enemyBodyDiagReported");
            Check(viewportRejectLogAt.Count == 0, stage + " viewportRejectLogAt");
            Check(viewportGateLogAt.Count == 0, stage + " viewportGateLogAt");
            Check(environmentLogLast.Count == 0, stage + " environmentLogLast");
            Check(chestCarryLogLast.Count == 0, stage + " chestCarryLogLast");
            Check(environmentLogSuppressed == 0, stage + " environmentLogSuppressed");
            Check(chestCarryLogSuppressed == 0, stage + " chestCarryLogSuppressed");
        }

        private void SendChunk(int id, List<KeyValuePair<int, EnemyState>> scratch, EnemyState state)
        {
            scratch.Clear();
            scratch.Add(new KeyValuePair<int, EnemyState>(id, state));
            BroadcastEnemySnapshotChunk(scratch, 0, 1);
        }

        private void CheckBroadcastOwnership()
        {
            var scratch = new List<KeyValuePair<int, EnemyState>>();
            var state = new EnemyState();
            SendChunk(42, scratch, state);
            byte[] first = gunSoulReset.worldPackets[0];
            var firstBytes = (byte[])first.Clone();
            state.hostSnapQuantX = 64;
            SendChunk(43, scratch, state);
            byte[] second = gunSoulReset.worldPackets[1];
            Check(!ReferenceEquals(first, second) && first.Length == second.Length, "separate arrays for same-size deferred chunks");
            Check(deliveredIds.Count == 0 && SameBytes(first, firstBytes), "GunSoul defers unmodified inner bytes across scratch reuse");

            gunSoulReset.frame.phase = 3;
            nestedBroadcast = delegate { SendChunk(44, scratch, state); };
            foreach (byte[] packet in gunSoulReset.worldPackets) BroadcastWorldPacket(packet);
            Check(nestedLeaseDisjoint && outerBytesStable, "nested world wrapping does not overwrite the active outer lease");
            Check(deliveredIds.Count == 3 && deliveredIds[0] == 44 && deliveredIds[1] == 42 && deliveredIds[2] == 43,
                "deferred flush keeps distinct identities after nested send");
            Check(SameBytes(first, firstBytes) && BitConverter.ToUInt16(second, EnemySnapWire.HeaderSize) == 43,
                "returning envelope leases never touches the retained inner chunks");
        }

        private static int checks, failures;
        private static void Check(bool ok, string label)
        { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + label); } }

        public static int Main()
        {
            var plugin = new EtgMultiplayerPlugin();
            plugin.SeedOldFloor(); plugin.ClearEnemies(); plugin.AssertCleared("floor");
            plugin.SeedOldFloor(); plugin.ResetLocalSessionState(); plugin.AssertCleared("session");
            plugin.CheckBroadcastOwnership();
            Console.WriteLine("REDTEAM_D checks={0} failures={1} scratch=4 diagCollections=9 native=false", checks, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
