using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Owns encoded geometry, not borrowed sampler arrays. A send receipt is not
    // remote delivery; the caller owns world authority and CPU admission.
    public sealed class MineFlayerTrailSender
    {
        public const int MaxOwners = 4096, MaxActive = 256, MaxPeers = 3;
        public const int MaxBytes = 4 * 1024 * 1024, MaxDatagramsPerPump = 32;
        public const float SendSeconds = .20f;
        private const int OwnerBytes = 384;
        private sealed class Blob
        {
            public byte[][] Packets;
            public uint Sequence;
            public byte Revision;
            public float Captured;
            public int Charge, References;
        }
        private sealed class Flight { public Blob Blob; public int Chunk; }
        private sealed class Owner
        {
            public uint Sequence;
            public ushort Resource, Template;
            public bool Closed, Active;
            public Blob Latest;
            public readonly Flight[] Flights = new Flight[MaxPeers];
            public readonly uint[] Used = new uint[MaxPeers];
        }
        private readonly Dictionary<uint, Owner> owners = new Dictionary<uint, Owner>();
        private readonly List<Owner> active = new List<Owner>();
        private readonly PeerHandle[] peers = new PeerHandle[MaxPeers];
        private readonly bool[] blocked = new bool[MaxPeers];
        private int bytes, cursor;
        private float clock;
        private bool pumping;
        public int Count { get { return owners.Count; } }
        public int ActiveCount { get { return active.Count; } }
        public int RetainedBytes { get { return bytes; } }
        public bool HasPending
        {
            get
            {
                foreach (Owner owner in active)
                    for (int peer = 0; peer < MaxPeers; peer++)
                        if (peers[peer].IsValid && (owner.Flights[peer] != null
                            || (owner.Latest != null && owner.Used[peer] != owner.Sequence)))
                            return true;
                return false;
            }
        }
        public long AcceptedDatagrams { get; private set; }
        public long AbortedFlights { get; private set; }
        public long BudgetRejects { get; private set; }

        private bool Advance(float now)
        {
            if (!MineFlayerTrailWire.Finite(now) || now < clock) return false;
            clock = now;
            return true;
        }
        private void Retain(Blob blob) { if (blob.References++ == 0) bytes += blob.Charge; }
        private void Release(Blob blob)
        { if (blob != null && --blob.References == 0) bytes -= blob.Charge; }
        private void Drop(Owner owner, int peer)
        {
            if (owner.Flights[peer] == null) return;
            Release(owner.Flights[peer].Blob);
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
            for (int slot = 0; slot < MaxPeers; slot++)
            {
                bool keep = false;
                for (int i = 0; i < current.Count; i++) keep |= peers[slot].Equals(current[i]);
                if (keep || !peers[slot].IsValid) continue;
                foreach (Owner owner in owners.Values) { Drop(owner, slot); owner.Used[slot] = 0; }
                peers[slot] = new PeerHandle();
            }
            for (int i = 0; i < current.Count; i++)
            {
                bool found = false;
                for (int slot = 0; slot < MaxPeers; slot++) found |= peers[slot].Equals(current[i]);
                if (found) continue;
                for (int slot = 0; slot < MaxPeers; slot++)
                    if (!peers[slot].IsValid) { peers[slot] = current[i]; break; }
            }
            return true;
        }
        public void Expire(float now)
        { if (!pumping && Advance(now)) ExpireCore(now); }
        private void ExpireCore(float now)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Owner owner = active[i];
                bool flying = false;
                for (int peer = 0; peer < MaxPeers; peer++)
                {
                    Flight flight = owner.Flights[peer];
                    if (flight != null && now - flight.Blob.Captured >= SendSeconds)
                    { Drop(owner, peer); AbortedFlights++; }
                    flying |= owner.Flights[peer] != null;
                }
                if (owner.Latest != null && now - owner.Latest.Captured >= SendSeconds)
                { Release(owner.Latest); owner.Latest = null; }
                if (owner.Latest == null && !flying)
                { owner.Active = false; active.RemoveAt(i); }
            }
        }
        public bool Queue(MineFlayerTrailWire.Frame frame, byte revision, float now, float capturedAt)
        {
            if (pumping || !MineFlayerTrailWire.Finite(capturedAt) || capturedAt < 0
                || capturedAt > now || now - capturedAt >= SendSeconds || !Advance(now)
                || frame == null || frame.ProjectileId == 0 || frame.Sequence == 0) return false;
            ExpireCore(now);
            bool anyPeer = false;
            for (int i = 0; i < MaxPeers; i++) anyPeer |= peers[i].IsValid;
            if (!anyPeer) return false;
            Owner owner;
            owners.TryGetValue(frame.ProjectileId, out owner);
            if (owner != null && (owner.Closed || owner.Resource != frame.Owner || owner.Template != frame.Template
                || unchecked((int)(frame.Sequence - owner.Sequence)) <= 0)) return false;
            if ((owner == null && owners.Count >= MaxOwners)
                || ((owner == null || !owner.Active) && active.Count >= MaxActive)) return false;
            int count = frame.Ended ? 0 : frame.Mesh == null ? -1 : frame.Mesh.Count;
            if (count < 0 || count > MineFlayerTrailSampler.MaxVertices) return false;
            int charge = count * MineFlayerTrailWire.VertexSize
                + MineFlayerTrailWire.ChunkCount(count) * (MineFlayerTrailWire.HeaderSize + 64) + 256;
            // Includes the new encoding while the old latest/flights still exist.
            if (bytes > MaxBytes - charge - (owner == null ? OwnerBytes : 0))
            { BudgetRejects++; return false; }
            byte[][] packets;
            if (!MineFlayerTrailWire.TryEncode(frame, revision, out packets)) return false;
            if (owner == null)
            {
                owner = new Owner { Resource = frame.Owner, Template = frame.Template };
                owners.Add(frame.ProjectileId, owner);
                bytes += OwnerBytes;
            }
            if (!owner.Active) { owner.Active = true; active.Add(owner); }
            if (frame.Ended) for (int peer = 0; peer < MaxPeers; peer++) Drop(owner, peer);
            Release(owner.Latest);
            owner.Latest = new Blob { Packets = packets, Sequence = frame.Sequence, Revision = revision,
                Captured = capturedAt, Charge = charge };
            Retain(owner.Latest);
            owner.Sequence = frame.Sequence;
            owner.Closed = frame.Ended;
            return true;
        }
        public int Pump(float now, byte revision, int datagramBudget, int byteBudget,
            Func<PeerHandle, byte[], SendResult> send)
        {
            if (pumping || send == null || datagramBudget <= 0 || byteBudget < WireProtocol.MaxInnerPayload
                || !Advance(now)) return 0;
            ExpireCore(now);
            Array.Clear(blocked, 0, blocked.Length);
            int attempts = 0, limit = Math.Min(datagramBudget, MaxDatagramsPerPump);
            pumping = true;
            try
            {
                while (attempts < limit && byteBudget >= WireProtocol.MaxInnerPayload)
                {
                    Owner owner = null;
                    Flight flight = null;
                    int peer = 0, slots = active.Count * MaxPeers;
                    for (int scanned = 0; scanned < slots; scanned++)
                    {
                        int index = cursor++ % slots;
                        if (cursor >= slots) cursor = 0;
                        Owner candidate = active[index / MaxPeers];
                        peer = index % MaxPeers;
                        if (!peers[peer].IsValid || blocked[peer]) continue;
                        flight = candidate.Flights[peer];
                        if (flight == null && candidate.Latest != null && candidate.Used[peer] != candidate.Sequence)
                        {
                            if (candidate.Latest.Revision != revision) continue;
                            candidate.Used[peer] = candidate.Sequence;
                            flight = new Flight { Blob = candidate.Latest };
                            Retain(flight.Blob);
                            candidate.Flights[peer] = flight;
                        }
                        if (flight != null) { owner = candidate; break; }
                    }
                    if (owner == null) break;
                    if (flight.Blob.Revision != revision) { Drop(owner, peer); AbortedFlights++; continue; }
                    byte[] packet = flight.Blob.Packets[flight.Chunk];
                    attempts++;
                    byteBudget -= packet.Length;
                    SendResult result;
                    try { result = send(peers[peer], packet); }
                    catch { Drop(owner, peer); AbortedFlights++; throw; }
                    if (result == SendResult.Sent)
                    {
                        AcceptedDatagrams++;
                        if (++flight.Chunk == flight.Blob.Packets.Length) Drop(owner, peer);
                    }
                    else if (result == SendResult.WouldBlock || result == SendResult.NotConnected)
                        blocked[peer] = true;
                    else { Drop(owner, peer); AbortedFlights++; }
                }
            }
            finally { pumping = false; }
            return attempts;
        }
        public void Clear()
        {
            if (pumping) throw new InvalidOperationException("Trail sender cannot clear during send callback");
            owners.Clear(); active.Clear();
            Array.Clear(peers, 0, peers.Length);
            bytes = cursor = 0;
            clock = 0;
            AcceptedDatagrams = AbortedFlights = BudgetRejects = 0;
        }
    }
}
