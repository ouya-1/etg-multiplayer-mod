using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class PlayerShotProductionContext : Context { }
        internal sealed class PlayerShotRoute : Route
        {
            internal PlayerShotRoute(Peer peer, Peer identity) : base(peer, identity) { }
        }
        internal sealed class PlayerShotProductionTarget : Target
        {
            internal PlayerShotProductionTarget(PlayerShotRoute route) : base(route) { }
        }
        sealed class FlushEntry : Entry { }

        internal struct Port
        {
            readonly EtgMultiplayerPlugin host;
            internal Port(EtgMultiplayerPlugin host) { this.host = host; }
            internal static Entry CreateEntry() { return new FlushEntry(); }
            internal struct ModelAnchor { }
            internal struct LocalShot
            {
                PlayerShot shot;
                internal static LocalShot Create() { return new LocalShot { shot = new PlayerShot { frame = new NetworkProjectile() } }; }
                internal void Reset() { ResetTeammateShot(shot, null, 0, true); }
                internal object Identity { get { return shot; } }
                internal bool HasValue { get { return shot != null; } }
                internal bool FallbackEligible { get { return false; } }
                internal PlayerShotOwnerLease ownerLease { get { return shot.ownerLease; } }
                internal ulong productionLease { set { shot.productionLease = value; } }
            }
            internal struct LocalBatch
            {
                readonly List<PlayerShot> shots;
                internal LocalBatch(int capacity) { shots = new List<PlayerShot>(capacity); }
                internal void Clear() { shots.Clear(); }
                internal void Add(LocalShot shot) { shots.Add((PlayerShot)shot.Identity); }
                internal byte[] Build(Port port, uint millis, bool shell, byte[] packet)
                { return port.host.BuildPlayerShotPacket(shots, 0, shots.Count, millis, shell, packet); }
            }
            internal const int MaxPeers = EtgMultiplayerPlugin.MaxPeers;
            internal const int PlayerShotHeaderSize = EtgMultiplayerPlugin.PlayerShotHeaderSize;
            internal const int PlayerShotRecordSize = EtgMultiplayerPlugin.PlayerShotRecordSize;
            internal const byte MsgPlayerShots = EtgMultiplayerPlugin.MsgPlayerShots, MsgPlayerShotEnds = EtgMultiplayerPlugin.MsgPlayerShotEnds;
            internal const byte PlayerShotTerminalReplay = EtgMultiplayerPlugin.PlayerShotTerminalReplay;
            internal const float ProjectileSnapshotInterval = EtgMultiplayerPlugin.ProjectileSnapshotInterval;
            internal const float PlayerShotModelKeepaliveSeconds = EtgMultiplayerPlugin.PlayerShotModelKeepaliveSeconds;
            internal const float PlayerShotModelWarmupSeconds = EtgMultiplayerPlugin.PlayerShotModelWarmupSeconds;
            internal const byte None = (byte)PlayerShotSendDecision.None, Warmup = (byte)PlayerShotSendDecision.Warmup,
                Correction = (byte)PlayerShotSendDecision.Correction;
            internal const uint WireMagic = Magic;
            internal const byte Revision = ProtocolRevision;
            internal static bool ModelDiag { get { return PlayerShotModel.Diag; } }
            internal static float NonModelInterval(int count) { return PlayerShotNonModelInterval(count); }
            internal int LocalCount { get { return host.localPlayerShots.Count; } }
            internal PlayerShotOwnerLease LocalOwner { get { return host.localPlayerShotOwner; } }
            internal bool OwnerCurrent(PlayerShotOwnerLease lease) { return host.PlayerShotOwnerCurrent(lease); }
            internal bool TryEntry(ulong key, out Entry entry) { return host.playerShotProduction.TryGetValue(key, out entry); }
            internal void Drop(string channel, string message) { host.ShotDropLog(channel, message); }
            internal void MarkRecovery(PeerHandle handle, Peer peer) { host.pendingTransportRecovery[handle] = peer; }
            internal SendResult Send(byte[] bytes, PeerHandle handle) { return host.TrySendTo(bytes, handle); }
            internal byte[] BuildHeader(byte type, int count, int size, uint millis, byte[] packet)
            { return host.BuildPlayerShotHeader(type, count, size, millis, packet); }
            internal static void WriteHeader(byte[] bytes, byte type, int count, PlayerShotOwnerLease lease, uint sequence, uint millis)
            { WritePlayerShotHeader(bytes, type, count, lease, sequence, millis); }
            internal byte[] BuildEnds(List<uint> ids, PlayerShotOwnerLease lease, byte[] packet)
            { return host.BuildPlayerShotEndsPacket(ids, lease, packet); }
            internal void NoteEndsSent(long amount) { host.playerShotEndsSent += amount; }
            internal void NoteFramesSent(long amount) { host.playerShotFramesSent += amount; }
            internal void NoteReplayFramesSent(long amount) { host.playerShotReplayFramesSent += amount; }
            internal void NoteModelEncodeTicks(long amount) { host.playerShotModelEncodeTicks += amount; }
        }

        bool PlayerShotProductionContextCurrent(Port port, PlayerShotProductionContext context) { return PlayerShotProductionContextCurrent(context); }
        bool PlayerShotProductionEntryCurrent(Port port, Entry entry) { return PlayerShotProductionEntryCurrent(entry); }
        bool PlayerShotTargetIdentityCurrent(Port port, PlayerShotProductionTarget target) { return PlayerShotTargetIdentityCurrent(target); }
        void RemovePlayerShotProduction(Port port, Entry.EntryTicket ticket) { RemovePlayerShotProduction(ticket); }
        void PlayerShotModelNoteBatchSent(Port port, List<Entry> batch, float now, int length) { PlayerShotModelNoteBatchSent(batch, now, length); }
        void PrunePlayerShotEnds(PlayerShotEndQueue queue, float now) { PrunePlayerShotEnds(new Port(this), queue, now); }
        bool UpdatePlayerShotDeliveries(Entry.EntryTicket ticket, float now) { return UpdatePlayerShotDeliveries(new Port(this), ticket, now); }
        void FlushPlayerShotProduction(List<Entry.EntryTicket> window) { FlushPlayerShotProduction(new Port(this), window); }
    }
}
