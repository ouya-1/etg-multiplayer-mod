using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public partial struct Vector2
    {
        public static Vector2 zero { get { return new Vector2(); } }
    }
}

public class tk2dSprite : tk2dBaseSprite { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool ClientRecoveryBlocked;
        private Guid wireSessionId = new Guid("c5f6115f-773f-48c6-b1dd-aa861123cb84");
        private uint sessionEpoch = 1, currentEnvelopeBinding = 10;
        private int myFloor = 4, hostFloorCounter = 4;
        private long teammateShotsEnded;
        private sealed class Peer
        {
            public uint originBinding = 10;
            public bool recoveryRequired, transportRecoveryPending;
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer> { { 0, new Peer() } };
        private Peer FindPeerBySlot(int slot) { return null; }
        private sealed class PlayerShot
        {
            public PlayerShotOwnerLease ownerLease;
            public tk2dSprite visual;
            public AfterImageBoundary afterImage;
        }
        private sealed class AfterImageBoundary { public void Stop() { } }
        private struct OffsetBoundary { public void Reset() { } }
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly float[] lastCasingTime = new float[4];
        private readonly Vector2[] lastCasingPosition = new Vector2[4];
        private readonly OffsetBoundary[] playerShotSourceOffset = new OffsetBoundary[4];

        private bool HandlePlayerMesh(byte[] packet)
        {
            PlayerShotOwnerLease lease;
            return HandlePlayerMesh(packet, out lease);
        }

        private void HandlePlayerMeshEnds(byte[] packet)
        {
            PlayerShotOwnerLease lease;
            HandlePlayerMeshEnds(packet, out lease);
        }
    }
}
