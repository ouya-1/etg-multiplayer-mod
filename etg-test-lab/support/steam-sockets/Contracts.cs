using System;

namespace EtgMultiplayer.SteamSocketsTests
{
    // Test-facing DTOs, not Valve ABI structures or replacement product types.
    public enum NetState { Connecting, FindingRoute, Connected, ClosedByPeer, Problem }
    public enum ReadStatus { Empty, Packet, Rejected, Fatal }
    public enum SendStatus { Sent, Dropped, WouldBlock, NotConnected, InvalidPacket, Failed }
    public enum Delivery { Unreliable, UnreliableNoDelay, Reliable, ReliableNoNagle }

    public sealed class ManualClock
    {
        public double Seconds { get; private set; }
        public void Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException("seconds");
            Seconds += seconds;
        }
    }

    public sealed class ConnectionInfo
    {
        public long Token;
        public int RawHandle;
        public ulong RemoteSteamId;
        public long Operation;
        public long Attempt;
        public bool Incoming;
        public bool Accepted;
        public bool Closed;
        public int LaneCount;
        public long PollGroup;
        public NetState State;

        public ConnectionInfo Snapshot() { return (ConnectionInfo)MemberwiseClone(); }
    }

    public sealed class NativeEvent
    {
        public long Token;
        public int RawHandle;
        public ulong RemoteSteamId;
        public long Operation;
        public long Attempt;
        public NetState State;
        public bool Incoming;
    }

    public sealed class MessageHeader
    {
        public long ConnectionToken;
        public int Size;
        public int Lane;
        public double ReceivedAt;
    }

    public sealed class Packet
    {
        public int Peer;
        public byte[] Buffer;
        public int Offset;
        public int Count;
    }

    public sealed class SendReceipt
    {
        public SendStatus Status;
        public long MessageNumber;
    }

    public interface INativeBridge
    {
        long CreatePollGroup();
        long CreateListener(long operation);
        long Connect(ulong remote, long operation, long attempt);
        ConnectionInfo GetInfo(long token);
        bool TryReadEvent(out NativeEvent value);
        bool ConfigureLanes(long token, int[] priorities, ushort[] weights);
        bool AssignPollGroup(long token, long group);
        bool Accept(long token);
        void CloseConnection(long token);
        long[] ReceiveBatch(long group, int maximum);
        MessageHeader ReadHeader(long message);
        bool CopyMessage(long message, byte[] destination);
        void ReleaseMessage(long message);
        SendReceipt SendCopy(long token, int lane, Delivery delivery,
            byte[] buffer, int offset, int count);
        void CloseContext();
    }

    // A driver must delegate to actual product code; it must not implement its
    // own connection state machine, queues, packet copy or retry policy.
    public interface IMigrationDriver : IDisposable
    {
        void Listen(long operation);
        int Connect(ulong remote, long operation, long attempt);
        void PumpEvents();
        int CurrentPeer { get; }
        int ConnectedNotifications { get; }
        bool Listening { get; }
        bool IsConnected(int peer);
        long TokenForPeer(int peer);
        int PeerForToken(long token);
        ReadStatus Receive(out Packet packet);
        SendStatus Send(int peer, int lane, Delivery delivery,
            byte[] bytes, int offset, int count);
        void QueueReliable(int peer, int lane, byte[] bytes);
        void FlushPending(int maximum);
        int PendingCount(int peer);
        void ClosePeer(int peer);
        void Leave();
    }

    public interface ICandidateFactory
    {
        IMigrationDriver Create(FixtureEnvironment environment);
    }

    public sealed class FixtureEnvironment
    {
        public const ulong Host = 76561198000000001UL;
        public const ulong ClientA = 76561198000000002UL;
        public const ulong ClientB = 76561198000000003UL;
        public readonly ManualClock Clock = new ManualClock();
        public readonly FakeNativeBridge Native;
        public readonly System.Collections.Generic.HashSet<ulong> AllowedPeers =
            new System.Collections.Generic.HashSet<ulong>();

        public FixtureEnvironment()
        {
            Native = new FakeNativeBridge(Clock);
            AllowedPeers.Add(Host);
            AllowedPeers.Add(ClientA);
            AllowedPeers.Add(ClientB);
        }

        public bool IsAllowed(ulong steamId) { return AllowedPeers.Contains(steamId); }
    }
}
