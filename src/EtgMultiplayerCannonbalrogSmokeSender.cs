using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Single-threaded, adapter receipts only. World authority and work-governor
    // admission belong to the caller; this queue never claims remote delivery.
    public sealed class CannonbalrogSmokeSender
    {
        public const int MaxOwners = 32, MaxPeers = 3, MaxBytes = 8 * 1024 * 1024;
        public const int MaxDatagramsPerPump = 32;
        public const float SendSeconds = 0.20f;
        private const int BlobOverhead = 256;
        private const int BaseBytes = CannonbalrogSmokeReplay.DecoderBytes + MaxOwners * 1024;
        private sealed class Blob
        {
            public CannonbalrogSmokeWire.Prepared Data;
            public float Queued;
            public int References;
            public int Charge { get { return Data.EncodedBytes + BlobOverhead; } }
        }
        private sealed class Flight
        {
            public Blob Blob;
            public int Chunk;
            public byte[] Packet;
            public byte Revision;
        }
        private sealed class Owner
        {
            public ushort Id;
            public uint Sequence;
            public bool Closed;
            public Blob Latest;
            public readonly Flight[] Flights = new Flight[MaxPeers];
            public readonly uint[] Used = new uint[MaxPeers];
        }
        private readonly CannonbalrogSmokeCodec codec = new CannonbalrogSmokeCodec();
        private readonly List<Owner> owners = new List<Owner>();
        private readonly PeerHandle[] peers = new PeerHandle[MaxPeers];
        private readonly bool[] peerKept = new bool[MaxPeers];
        private readonly bool[] blocked = new bool[MaxPeers];
        private int bytes = BaseBytes, cursor;
        private float clock;
        private bool pumping;
        public int Count { get { return owners.Count; } }
        public int RetainedBytes { get { return bytes; } }
        public bool HasPending
        {
            get
            {
                foreach (Owner owner in owners)
                    for (int peer = 0; peer < MaxPeers; peer++)
                        if (peers[peer].IsValid && (owner.Flights[peer] != null
                            || (owner.Latest != null && owner.Used[peer] != owner.Sequence)))
                            return true;
                return false;
            }
        }
        public long AcceptedDatagrams { get; private set; }
        public long AbortedFlights { get; private set; }
        public long ExpiredBlobs { get; private set; }
        public long BudgetRejects { get; private set; }
        public long QueuedFrames { get; private set; }
        public long QueuedEncodedBytes { get; private set; }
        public int PeakEncodedBytes { get; private set; }
        public int PeakChunks { get; private set; }
        public long AcceptedBytes { get; private set; }
        // All chunks accepted by the adapter, not acknowledged by the receiver.
        public long AdapterCompletedFlights { get; private set; }

        private bool Advance(float now)
        {
            if (!CannonbalrogSmokeWire.Finite(now) || now < clock) return false;
            clock = now;
            return true;
        }
        private void Retain(Blob blob)
        {
            if (blob.References++ == 0) bytes += blob.Charge;
        }
        private void Release(Blob blob)
        {
            if (blob != null && --blob.References == 0) bytes -= blob.Charge;
        }
        private void DropFlight(Owner owner, int peer)
        {
            Flight flight = owner.Flights[peer];
            if (flight == null) return;
            if (flight.Packet != null) bytes -= flight.Packet.Length;
            Release(flight.Blob);
            owner.Flights[peer] = null;
        }
        public bool SetPeers(IList<PeerHandle> current)
        {
            if (pumping || current == null || current.Count > MaxPeers) return false;
            for (int i = 0; i < current.Count; i++)
            {
                if (!current[i].IsValid) return false;
                for (int j = 0; j < i; j++) if (current[i].Equals(current[j])) return false;
            }
            Array.Clear(peerKept, 0, peerKept.Length);
            for (int slot = 0; slot < MaxPeers; slot++)
            {
                for (int i = 0; i < current.Count; i++)
                    if (peers[slot].Equals(current[i])) peerKept[slot] = true;
                if (peerKept[slot]) continue;
                foreach (Owner owner in owners)
                {
                    DropFlight(owner, slot);
                    owner.Used[slot] = 0;
                }
                peers[slot] = new PeerHandle();
            }
            for (int i = 0; i < current.Count; i++)
            {
                bool found = false;
                for (int slot = 0; slot < MaxPeers; slot++)
                    if (peers[slot].Equals(current[i])) found = true;
                if (found) continue;
                for (int slot = 0; slot < MaxPeers; slot++)
                    if (!peers[slot].IsValid) { peers[slot] = current[i]; break; }
            }
            return true;
        }
        public void Expire(float now)
        {
            if (pumping || !Advance(now)) return;
            ExpireCore(now);
        }
        private void ExpireCore(float now)
        {
            foreach (Owner owner in owners)
            {
                for (int peer = 0; peer < MaxPeers; peer++)
                {
                    Flight flight = owner.Flights[peer];
                    if (flight == null || now - flight.Blob.Queued < SendSeconds) continue;
                    DropFlight(owner, peer);
                    AbortedFlights++;
                }
                if (owner.Latest != null && now - owner.Latest.Queued >= SendSeconds)
                {
                    Release(owner.Latest);
                    owner.Latest = null;
                    ExpiredBlobs++;
                }
            }
        }
        public bool Queue(CannonbalrogSmokeCodec.Frame frame, float now)
        {
            return Queue(frame, now, now);
        }
        public bool Queue(CannonbalrogSmokeCodec.Frame frame, float now, float capturedAt)
        {
            if (!CannonbalrogSmokeWire.Finite(capturedAt) || capturedAt < 0 || capturedAt > now
                || now - capturedAt >= SendSeconds) return false;
            if (pumping || !Advance(now) || frame == null || frame.Sequence == 0) return false;
            ExpireCore(now);
            bool anyPeer = false;
            for (int i = 0; i < MaxPeers; i++) anyPeer |= peers[i].IsValid;
            if (!anyPeer) return false;
            Owner owner = null;
            foreach (Owner candidate in owners) if (candidate.Id == frame.EnemyId) owner = candidate;
            if (owner != null && (owner.Closed || unchecked((int)(frame.Sequence - owner.Sequence)) <= 0))
                return false;
            if (owner == null && owners.Count >= MaxOwners) return false;
            // Reserve the worst-case new owned blob before encoding. This is a
            // retained-buffer budget, not a bound on DeflateStream's scratch heap.
            if (bytes > MaxBytes - CannonbalrogSmokeCodec.MaxEncodedSize - BlobOverhead)
            { BudgetRejects++; return false; }
            CannonbalrogSmokeWire.Prepared prepared;
            if (!CannonbalrogSmokeWire.TryPrepare(codec, frame, out prepared)) return false;
            if (owner == null)
            {
                owner = new Owner { Id = frame.EnemyId };
                owners.Add(owner);
            }
            if (frame.Ended)
                for (int peer = 0; peer < MaxPeers; peer++) DropFlight(owner, peer);
            Release(owner.Latest);
            owner.Latest = new Blob { Data = prepared, Queued = capturedAt };
            Retain(owner.Latest);
            owner.Sequence = frame.Sequence;
            owner.Closed = frame.Ended;
            QueuedFrames++;
            QueuedEncodedBytes += prepared.EncodedBytes;
            PeakEncodedBytes = Math.Max(PeakEncodedBytes, prepared.EncodedBytes);
            PeakChunks = Math.Max(PeakChunks, prepared.Chunks);
            return true;
        }

        public int Pump(float now, byte revision, int datagramBudget, int byteBudget,
            Func<PeerHandle, byte[], SendResult> send)
        {
            if (pumping || send == null || datagramBudget <= 0 || byteBudget < WireProtocol.MaxInnerPayload
                || !Advance(now)) return 0;
            ExpireCore(now);
            int attempts = 0;
            Array.Clear(blocked, 0, blocked.Length);
            pumping = true;
            try
            {
                int limit = Math.Min(datagramBudget, MaxDatagramsPerPump);
                while (attempts < limit && byteBudget >= WireProtocol.MaxInnerPayload)
                {
                    Owner owner = null;
                    Flight flight = null;
                    int peer = 0;
                    int slots = owners.Count * MaxPeers;
                    for (int scanned = 0; scanned < slots; scanned++)
                    {
                        int index = cursor++ % slots;
                        // Keep the cursor bounded over arbitrarily long sessions.
                        if (cursor >= slots) cursor = 0;
                        Owner candidate = owners[index / MaxPeers];
                        peer = index % MaxPeers;
                        if (!peers[peer].IsValid || blocked[peer]) continue;
                        flight = candidate.Flights[peer];
                        if (flight == null && candidate.Latest != null
                            && candidate.Used[peer] != candidate.Sequence)
                        {
                            flight = new Flight { Blob = candidate.Latest, Revision = revision };
                            Retain(flight.Blob);
                            candidate.Flights[peer] = flight;
                            candidate.Used[peer] = candidate.Sequence;
                        }
                        if (flight != null) { owner = candidate; break; }
                    }
                    if (owner == null) break;
                    if (flight.Revision != revision)
                    { DropFlight(owner, peer); AbortedFlights++; continue; }
                    if (flight.Packet == null)
                    {
                        if (bytes > MaxBytes - WireProtocol.MaxInnerPayload)
                        { BudgetRejects++; break; }
                        flight.Packet = flight.Blob.Data.Packet(flight.Chunk, revision);
                        bytes += flight.Packet.Length;
                    }
                    attempts++;
                    byteBudget -= flight.Packet.Length;
                    SendResult result;
                    try { result = send(peers[peer], flight.Packet); }
                    catch
                    {
                        DropFlight(owner, peer);
                        AbortedFlights++;
                        throw;
                    }
                    if (result == SendResult.Sent)
                    {
                        AcceptedDatagrams++;
                        AcceptedBytes += flight.Packet.Length;
                        bytes -= flight.Packet.Length;
                        flight.Packet = null;
                        flight.Chunk++;
                        if (flight.Chunk == flight.Blob.Data.Chunks)
                        {
                            AdapterCompletedFlights++;
                            DropFlight(owner, peer);
                        }
                    }
                    else if (result == SendResult.WouldBlock || result == SendResult.NotConnected)
                        blocked[peer] = true;
                    else
                    {
                        DropFlight(owner, peer);
                        AbortedFlights++;
                    }
                }
            }
            finally { pumping = false; }
            return attempts;
        }
        public void Clear()
        {
            if (pumping) throw new InvalidOperationException("Smoke sender cannot clear during a send callback");
            foreach (Owner owner in owners)
            {
                for (int peer = 0; peer < MaxPeers; peer++) DropFlight(owner, peer);
                Release(owner.Latest);
            }
            owners.Clear();
            Array.Clear(peers, 0, peers.Length);
            bytes = BaseBytes;
            cursor = 0; clock = 0;
            AcceptedDatagrams = AbortedFlights = ExpiredBlobs = BudgetRejects = 0;
            QueuedFrames = QueuedEncodedBytes = AcceptedBytes = AdapterCompletedFlights = 0;
            PeakEncodedBytes = PeakChunks = 0;
        }
    }
}
