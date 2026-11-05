using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class WireProtocol { public const uint Magic = 0x4D475445; }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = 163, TrapBulletKindBank = 0;
        private const int TrapOwnerFamily = 65535;
        private bool sessionStarted, IsClient, hosting;
        private byte mySlot;
        private object manualPeer;
        private sealed class Peer
        {
            public int assignedSlot;
            public bool remoteStealthed;
        }
        private sealed class NetworkProjectile { public int owner; public Projectile projectile; }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<uint, Projectile> trapBulletTemplates = new Dictionary<uint, Projectile>();
        private readonly Dictionary<uint, byte> trapBulletKinds = new Dictionary<uint, byte>();
        private static int EnvironmentId(byte kind, Component component) { throw new NotSupportedException(); }
        private static uint TrapBulletResourceHash(GameObject prefab) { throw new NotSupportedException(); }
        private static uint TrapBulletHash(NetworkProjectile state) { throw new NotSupportedException(); }
        private static bool IsTrapOwner(int owner) { throw new NotSupportedException(); }
        private float SampleArrivalTime() { throw new NotSupportedException(); }
        private bool IsRemoteTargetEligible(int slot, Peer peer) { throw new NotSupportedException(); }
        private RoomHandler ResolveRemoteRoom(Peer peer) { throw new NotSupportedException(); }
        private void SendWorldPacket(byte[] packet, object peer) { throw new NotSupportedException(); }
        private bool BroadcastWorldPacket(byte[] packet) { throw new NotSupportedException(); }
        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template, byte module, byte variant)
        { throw new NotSupportedException(); }
    }
}
