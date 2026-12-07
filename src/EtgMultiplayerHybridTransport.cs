using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public enum PeerTransportOrigin
    {
        Unknown = 0,
        Lan = 1,
        Steam = 2,
    }

    // Dual-stack host transport: polls both UDP (LAN/direct IP) and Steam (Sockets/P2P)
    // simultaneously under a single ITransport contract. PeerHandle IDs are process-wide
    // unique (PeerHandleAllocator), so each handle unambiguously routes to its owning backend.
    // Ownership of underlying transports remains with EtgMultiplayerPlugin; Dispose() only
    // clears routing state without disposing the child adapters.
    public sealed class CompositeHostTransport : ITransport, IReadySendBatch, IPeerConnectionProbe, IPeerCongestionProbe, IPacketRecycler, ILanDrainReceive, IReceiveBacklogProbe
    {
        private readonly ITransport udpBackend;
        private readonly ITransport steamBackend;
        private readonly Dictionary<int, PeerTransportOrigin> origins = new Dictionary<int, PeerTransportOrigin>();
        private bool preferSteamNext;
        private SteamSocketSend[] steamBatchScratch = new SteamSocketSend[16];
        private int[] steamBatchIndices = new int[16];

        public CompositeHostTransport(ITransport udp, ITransport steam)
        {
            udpBackend = udp;
            steamBackend = steam;
        }

        public bool HasUdp { get { return IsBackendAlive(udpBackend); } }
        public bool HasSteam { get { return IsBackendAlive(steamBackend); } }

        public bool HasPendingReceive
        {
            get
            {
                IReceiveBacklogProbe udp = udpBackend as IReceiveBacklogProbe;
                IReceiveBacklogProbe steam = steamBackend as IReceiveBacklogProbe;
                return (HasUdp && udp != null && udp.HasPendingReceive) || (HasSteam && steam != null && steam.HasPendingReceive);
            }
        }

        private static bool IsBackendAlive(ITransport backend)
        {
            return backend != null
                && backend.State != TransportState.Closed
                && backend.State != TransportState.Failed;
        }

        public TransportState State
        {
            get
            {
                if (IsBackendAlive(udpBackend) || IsBackendAlive(steamBackend))
                    return TransportState.Listening;
                if (udpBackend != null) return udpBackend.State;
                if (steamBackend != null) return steamBackend.State;
                return TransportState.Closed;
            }
        }

        public int MaxDatagramBytes
        {
            get
            {
                int u = IsBackendAlive(udpBackend) ? udpBackend.MaxDatagramBytes : 0;
                int s = IsBackendAlive(steamBackend) ? steamBackend.MaxDatagramBytes : 0;
                if (u > 0 && s > 0) return Math.Min(u, s);
                return u > 0 ? u : s;
            }
        }

        public PeerTransportOrigin GetPeerOrigin(PeerHandle peer)
        {
            if (!peer.IsValid) return PeerTransportOrigin.Unknown;
            PeerTransportOrigin origin;
            if (origins.TryGetValue(peer.id, out origin)) return origin;
            if (peer.endpoint != null) return PeerTransportOrigin.Lan;
            if (steamBackend != null) return PeerTransportOrigin.Steam;
            return PeerTransportOrigin.Unknown;
        }

        public void SetPeerOrigin(PeerHandle peer, PeerTransportOrigin origin)
        {
            if (!peer.IsValid || origin == PeerTransportOrigin.Unknown) return;
            origins[peer.id] = origin;
        }

        public void ForgetPeer(PeerHandle peer)
        {
            if (peer.IsValid) origins.Remove(peer.id);
        }

        public bool IsPeerConnected(PeerHandle peer)
        {
            if (!peer.IsValid) return false;
            PeerTransportOrigin origin = GetPeerOrigin(peer);
            if (origin == PeerTransportOrigin.Lan) return IsBackendAlive(udpBackend);
            if (origin == PeerTransportOrigin.Steam)
            {
                if (!IsBackendAlive(steamBackend)) return false;
                IPeerConnectionProbe probe = steamBackend as IPeerConnectionProbe;
                return probe == null || probe.IsPeerConnected(peer);
            }
            return false;
        }

        public bool IsPeerCongested(PeerHandle peer)
        {
            if (!peer.IsValid || GetPeerOrigin(peer) != PeerTransportOrigin.Steam || !IsBackendAlive(steamBackend))
                return false;
            IPeerCongestionProbe probe = steamBackend as IPeerCongestionProbe;
            return probe != null && probe.IsPeerCongested(peer);
        }

        internal void TrySendBatch(SteamSocketSend[] entries, int count)
        {
            TrySendBatchInternal(entries, count);
        }

        void IReadySendBatch.TrySendBatch(SteamSocketSend[] entries, int count)
        {
            TrySendBatchInternal(entries, count);
        }

        private void TrySendBatchInternal(SteamSocketSend[] entries, int count)
        {
            if (entries == null) throw new ArgumentNullException("entries");
            if (count < 0 || count > entries.Length) throw new ArgumentOutOfRangeException("count");
            if (count == 0) return;

            IReadySendBatch steamBatch = IsBackendAlive(steamBackend) ? steamBackend as IReadySendBatch : null;
            int steamCount = 0;
            for (int i = 0; i < count; i++)
            {
                PeerHandle peer = entries[i].Peer;
                PeerTransportOrigin origin = GetPeerOrigin(peer);
                if (origin == PeerTransportOrigin.Lan)
                {
                    entries[i].Result = IsBackendAlive(udpBackend)
                        ? udpBackend.TrySend(peer, entries[i].Policy, entries[i].Buffer, entries[i].Offset, entries[i].Count)
                        : SendResult.NotConnected;
                }
                else if (origin == PeerTransportOrigin.Steam)
                {
                    if (!IsBackendAlive(steamBackend))
                    {
                        entries[i].Result = SendResult.NotConnected;
                    }
                    else if (steamBatch != null)
                    {
                        if (steamCount == steamBatchScratch.Length)
                        {
                            int nextSize = steamBatchScratch.Length * 2;
                            Array.Resize(ref steamBatchScratch, nextSize);
                            Array.Resize(ref steamBatchIndices, nextSize);
                        }
                        steamBatchScratch[steamCount] = entries[i];
                        steamBatchIndices[steamCount] = i;
                        steamCount++;
                    }
                    else
                    {
                        entries[i].Result = steamBackend.TrySend(
                            peer, entries[i].Policy, entries[i].Buffer, entries[i].Offset, entries[i].Count);
                    }
                }
                else
                {
                    entries[i].Result = SendResult.NotConnected;
                }
            }

            if (steamCount > 0)
            {
                try
                {
                    steamBatch.TrySendBatch(steamBatchScratch, steamCount);
                    for (int j = 0; j < steamCount; j++)
                        entries[steamBatchIndices[j]].Result = steamBatchScratch[j].Result;
                }
                finally
                {
                    Array.Clear(steamBatchScratch, 0, steamCount);
                }
            }
        }

        public ReceiveResult Receive(out ReceivedPacket packet)
        {
            bool lanDrained = false;
            return Receive(out packet, ref lanDrained);
        }

        ReceiveResult ILanDrainReceive.Receive(out ReceivedPacket packet, ref bool lanDrained)
        {
            return Receive(out packet, ref lanDrained);
        }

        private ReceiveResult Receive(out ReceivedPacket packet, ref bool lanDrained)
        {
            packet = null;
            if (!IsBackendAlive(udpBackend) && !IsBackendAlive(steamBackend))
                return ReceiveResult.Fatal;
            bool steamFirst = preferSteamNext;
            preferSteamNext = !preferSteamNext;

            ReceiveResult first = steamFirst
                ? TryReceiveFrom(steamBackend, PeerTransportOrigin.Steam, out packet)
                : TryReceiveLan(out packet, ref lanDrained);
            if (first == ReceiveResult.Packet) return ReceiveResult.Packet;

            ReceiveResult second = steamFirst
                ? TryReceiveLan(out packet, ref lanDrained)
                : TryReceiveFrom(steamBackend, PeerTransportOrigin.Steam, out packet);
            if (second == ReceiveResult.Packet) return ReceiveResult.Packet;

            if (first == ReceiveResult.Rejected || second == ReceiveResult.Rejected) return ReceiveResult.Rejected;
            if (first == ReceiveResult.Empty || second == ReceiveResult.Empty) return ReceiveResult.Empty;
            return ReceiveResult.Fatal;
        }

        private ReceiveResult TryReceiveLan(out ReceivedPacket packet, ref bool lanDrained)
        {
            if (lanDrained) { packet = null; return ReceiveResult.Empty; }
            ReceiveResult result = TryReceiveFrom(udpBackend, PeerTransportOrigin.Lan, out packet);
            lanDrained = result == ReceiveResult.Empty;
            return result;
        }

        private ReceiveResult TryReceiveFrom(ITransport backend, PeerTransportOrigin origin, out ReceivedPacket packet)
        {
            packet = null;
            if (!IsBackendAlive(backend)) return ReceiveResult.Empty;
            ReceiveResult result = backend.Receive(out packet);
            if (result == ReceiveResult.Packet && packet != null && packet.peer.IsValid)
                origins[packet.peer.id] = origin;
            return result;
        }

        public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
        {
            if (!peer.IsValid) return SendResult.NotConnected;
            PeerTransportOrigin origin = GetPeerOrigin(peer);
            if (origin == PeerTransportOrigin.Lan)
            {
                if (!IsBackendAlive(udpBackend)) return SendResult.NotConnected;
                return udpBackend.TrySend(peer, policy, buffer, offset, count);
            }
            if (origin == PeerTransportOrigin.Steam)
            {
                if (!IsBackendAlive(steamBackend)) return SendResult.NotConnected;
                return steamBackend.TrySend(peer, policy, buffer, offset, count);
            }
            return SendResult.NotConnected;
        }

        public void Close(PeerHandle peer, DisconnectReason reason)
        {
            if (!peer.IsValid) return;
            PeerTransportOrigin origin = GetPeerOrigin(peer);
            origins.Remove(peer.id);
            if (origin == PeerTransportOrigin.Lan && udpBackend != null)
                udpBackend.Close(peer, reason);
            else if (origin == PeerTransportOrigin.Steam && steamBackend != null)
                steamBackend.Close(peer, reason);
        }

        public void Dispose()
        {
            origins.Clear();
        }

        public void RecycleReceivedPacket(ReceivedPacket packet)
        {
            if (packet != null) packet.Release();
        }
    }
}
