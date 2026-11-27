using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerShotAfterImage
    {
        internal static PlayerShotAfterImage Create(tk2dBaseSprite template, tk2dSprite visual) { return null; }
        internal void Stop() { }
    }

    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public bool Equals(PeerHandle other) { return id == other.id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3, PlayerShotRecordSize = 52;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision, MsgPlayerShots = 0x77, MsgPlayerShotEnds = 0x78;
        private sealed class Peer
        {
            public int assignedSlot;
            public uint originBinding, highestPlayerShotId;
            public bool recoveryRequired, transportRecoveryPending;
        }

        // These are accepted-session fixtures. The complete lease helper is
        // compiled from product source; envelope/relay coverage is a separate suite.
        private bool IsClient, sessionStarted = true, ClientRecoveryBlocked;
        private byte mySlot;
        private Guid wireSessionId = new Guid("1f1b5324-8522-469e-bf1e-455b0c621103");
        private uint sessionEpoch = 7, currentEnvelopeBinding = 11, playerShotSequence;
        private int myFloor = 4, hostFloorCounter = 4;
        private PeerHandle manualPeer = new PeerHandle { id = 100 };
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> fixtureConnections = new Dictionary<int, Peer>();
        private readonly Dictionary<object, PlayerShot> localPlayerShots = new Dictionary<object, PlayerShot>();
        private readonly Dictionary<uint, PlayerShot> pendingPlayerShotReplays = new Dictionary<uint, PlayerShot>();
        private readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>();
        private readonly float[] lastCasingTime = new float[4];
        private readonly Vector2[] lastCasingPosition = new Vector2[4];
        private float playerShotTimer;
        private long teammateShotsEnded;

        private EtgMultiplayerPlugin()
        {
            for (int slot = 0; slot < 4; slot++)
            {
                Peer peer = new Peer { assignedSlot = slot, originBinding = (uint)(10 + slot) };
                remotePlayers.Add(slot, peer);
                if (slot != 0) fixtureConnections.Add(slot, peer);
            }
        }

        private Peer FindPeerBySlot(int slot)
        {
            Peer peer;
            return fixtureConnections.TryGetValue(slot, out peer) ? peer : null;
        }

        private uint LocalOriginBinding() { return (uint)(10 + (IsClient ? mySlot : 0)); }
        private void RetirePlayerMeshes(int slot) { }

        private PlayerShotOwnerLease FixtureLease()
        {
            byte[] header = new byte[20];
            header[5] = 1;
            Array.Copy(BitConverter.GetBytes(4), 0, header, 12, 4);
            Array.Copy(BitConverter.GetBytes(11u), 0, header, 16, 4);
            PlayerShotOwnerLease lease;
            if (!TryPlayerShotOwner(header, out lease)) throw new InvalidOperationException("Fixture lease rejected.");
            return lease;
        }
    }
}
