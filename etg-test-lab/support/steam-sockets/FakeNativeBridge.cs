using System;
using System.Collections.Generic;

namespace EtgMultiplayer.SteamSocketsTests
{
    public sealed class SendAttempt
    {
        public long Token;
        public int Lane;
        public Delivery Delivery;
        public byte[] Bytes;
        public SendStatus Result;
    }

    // Deterministic external boundary. No Steam process, socket, Unity or sleeps.
    public sealed class FakeNativeBridge : INativeBridge
    {
        private sealed class Message
        {
            public long Id;
            public MessageHeader Header;
            public byte[] Bytes;
            public bool Leased;
            public bool Released;
        }

        private readonly ManualClock clock;
        private readonly Dictionary<long, ConnectionInfo> connections = new Dictionary<long, ConnectionInfo>();
        private readonly Dictionary<int, long> rawOwners = new Dictionary<int, long>();
        private readonly Queue<NativeEvent> events = new Queue<NativeEvent>();
        private readonly Dictionary<long, Message> messages = new Dictionary<long, Message>();
        private readonly Queue<long> incoming = new Queue<long>();
        private readonly Dictionary<long, Queue<SendStatus>> sendScripts = new Dictionary<long, Queue<SendStatus>>();
        private readonly Dictionary<Tuple<long, int>, long> messageNumbers = new Dictionary<Tuple<long, int>, long>();
        private readonly HashSet<long> pollGroups = new HashSet<long>();
        private long nextToken = 10, nextMessage = 1000, listener, listenerOperation;
        private bool closed;

        public int NextRawHandle = 100;
        public bool FailListener;
        public bool FailPollGroup;
        public bool FailLaneConfiguration;
        public int EventCapacity = 256;
        public bool EventOverflow { get; private set; }
        public readonly HashSet<long> ThrowOnHeader = new HashSet<long>();
        public readonly HashSet<long> ThrowOnCopy = new HashSet<long>();
        public readonly List<SendAttempt> Sends = new List<SendAttempt>();
        public int ConnectCalls { get; private set; }
        public int ReleaseCalls { get; private set; }
        public int DequeuedMessages { get; private set; }
        public int HeaderFaultsTriggered { get; private set; }
        public int CopyFaultsTriggered { get; private set; }
        public int DoubleReleaseAttempts { get; private set; }
        public int CloseCalls { get; private set; }
        public int ContextCloseCalls { get; private set; }
        public int PollGroupCount { get { return pollGroups.Count; } }
        public bool HasListener { get { return listener != 0; } }
        public int QueuedEvents { get { return events.Count; } }
        public int OutstandingMessages
        {
            get
            {
                int count = 0;
                foreach (Message m in messages.Values) if (m.Leased && !m.Released) count++;
                return count;
            }
        }
        public int LiveConnections
        {
            get
            {
                int count = 0;
                foreach (ConnectionInfo c in connections.Values) if (!c.Closed) count++;
                return count;
            }
        }

        public FakeNativeBridge(ManualClock clock) { this.clock = clock; }
        private void RequireOpen()
        {
            if (closed) throw new InvalidOperationException("Fake context is closed.");
        }

        public long CreatePollGroup()
        {
            RequireOpen();
            if (FailPollGroup) return 0;
            long group = ++nextToken;
            pollGroups.Add(group);
            return group;
        }

        public long CreateListener(long operation)
        {
            RequireOpen();
            if (FailListener) return 0;
            if (listener != 0) throw new InvalidOperationException("Duplicate listener.");
            listenerOperation = operation;
            listener = ++nextToken;
            return listener;
        }

        public long Connect(ulong remote, long operation, long attempt)
        {
            RequireOpen();
            ConnectCalls++;
            return NewConnection(remote, operation, attempt, false);
        }

        private long NewConnection(ulong remote, long operation, long attempt, bool isIncoming)
        {
            int raw = NextRawHandle++;
            if (rawOwners.ContainsKey(raw)) throw new InvalidOperationException("Raw handle is still live.");
            long token = ++nextToken;
            connections.Add(token, new ConnectionInfo {
                Token = token, RawHandle = raw, RemoteSteamId = remote,
                Operation = operation, Attempt = attempt, Incoming = isIncoming,
                State = NetState.Connecting, LaneCount = 1
            });
            rawOwners.Add(raw, token);
            return token;
        }

        public long OfferIncoming(ulong remote)
        {
            RequireOpen();
            if (listener == 0) throw new InvalidOperationException("No listener.");
            long token = NewConnection(remote, listenerOperation, 0, true);
            QueueState(token, NetState.Connecting, true);
            return token;
        }

        public ConnectionInfo GetInfo(long token)
        {
            ConnectionInfo c;
            return connections.TryGetValue(token, out c) && !c.Closed ? c.Snapshot() : null;
        }

        public void QueueState(long token, NetState state, bool updateCurrent)
        {
            ConnectionInfo c = connections[token];
            if (updateCurrent && !c.Closed) c.State = state;
            if (events.Count >= EventCapacity) { EventOverflow = true; return; }
            events.Enqueue(new NativeEvent {
                Token = token, RawHandle = c.RawHandle, RemoteSteamId = c.RemoteSteamId,
                Operation = c.Operation, Attempt = c.Attempt, State = state, Incoming = c.Incoming
            });
        }

        public bool TryReadEvent(out NativeEvent value)
        {
            value = events.Count == 0 ? null : events.Dequeue();
            return value != null;
        }

        public bool ConfigureLanes(long token, int[] priorities, ushort[] weights)
        {
            ConnectionInfo c;
            if (FailLaneConfiguration || !connections.TryGetValue(token, out c) || c.Closed ||
                priorities == null || weights == null || priorities.Length != 4 || weights.Length != 4)
                return false;
            foreach (ushort weight in weights) if (weight == 0) return false;
            c.LaneCount = weights.Length;
            return true;
        }

        public bool AssignPollGroup(long token, long group)
        {
            ConnectionInfo c;
            if (!connections.TryGetValue(token, out c) || c.Closed || !pollGroups.Contains(group)) return false;
            c.PollGroup = group;
            return true;
        }

        public bool Accept(long token)
        {
            ConnectionInfo c;
            if (!connections.TryGetValue(token, out c) || c.Closed || !c.Incoming ||
                c.State != NetState.Connecting || c.LaneCount != 4 || c.PollGroup == 0)
                return false;
            c.Accepted = true;
            // SDK acceptance deliberately does NOT synthesize Connected.
            return true;
        }

        public void CloseConnection(long token)
        {
            ConnectionInfo c;
            if (!connections.TryGetValue(token, out c) || c.Closed) return;
            c.Closed = true;
            CloseCalls++;
            long owner;
            if (rawOwners.TryGetValue(c.RawHandle, out owner) && owner == token) rawOwners.Remove(c.RawHandle);
        }

        public long QueueMessage(long token, byte[] bytes, int lane, int declaredSize)
        {
            RequireOpen();
            if (!connections.ContainsKey(token)) throw new ArgumentException("Unknown token.");
            long id = ++nextMessage;
            messages.Add(id, new Message {
                Id = id, Bytes = (byte[])bytes.Clone(),
                Header = new MessageHeader {
                    ConnectionToken = token, Lane = lane, Size = declaredSize, ReceivedAt = clock.Seconds
                }
            });
            incoming.Enqueue(id);
            return id;
        }

        public long[] ReceiveBatch(long group, int maximum)
        {
            if (!pollGroups.Contains(group) || maximum < 1) throw new ArgumentException("Invalid poll request.");
            List<long> result = new List<long>();
            int available = incoming.Count;
            for (int i = 0; i < available && result.Count < maximum; i++)
            {
                long id = incoming.Dequeue();
                Message m = messages[id];
                ConnectionInfo c = connections[m.Header.ConnectionToken];
                if (c.Closed) { m.Released = true; continue; }
                if (c.PollGroup != group) { incoming.Enqueue(id); continue; }
                m.Leased = true;
                DequeuedMessages++;
                result.Add(id);
            }
            return result.ToArray();
        }

        private Message RequireLease(long id)
        {
            Message m;
            if (!messages.TryGetValue(id, out m) || !m.Leased || m.Released)
                throw new InvalidOperationException("Message is not a live lease.");
            return m;
        }

        public MessageHeader ReadHeader(long message)
        {
            Message m = RequireLease(message);
            if (ThrowOnHeader.Contains(message))
            {
                HeaderFaultsTriggered++;
                throw new InvalidOperationException("Injected header fault.");
            }
            return new MessageHeader {
                ConnectionToken = m.Header.ConnectionToken, Size = m.Header.Size,
                Lane = m.Header.Lane, ReceivedAt = m.Header.ReceivedAt
            };
        }

        public bool CopyMessage(long message, byte[] destination)
        {
            Message m = RequireLease(message);
            if (ThrowOnCopy.Contains(message))
            {
                CopyFaultsTriggered++;
                throw new InvalidOperationException("Injected copy fault.");
            }
            if (m.Header.Size < 0 || destination == null || destination.Length != m.Header.Size ||
                m.Bytes.Length != m.Header.Size) return false;
            Buffer.BlockCopy(m.Bytes, 0, destination, 0, destination.Length);
            return true;
        }

        public void ReleaseMessage(long message)
        {
            Message m;
            if (!messages.TryGetValue(message, out m) || !m.Leased || m.Released)
            {
                DoubleReleaseAttempts++;
                throw new InvalidOperationException("Double release or non-owned message.");
            }
            m.Released = true;
            ReleaseCalls++;
            for (int i = 0; i < m.Bytes.Length; i++) m.Bytes[i] = 0xDD;
        }

        public void ScriptSend(long token, params SendStatus[] outcomes)
        {
            sendScripts[token] = new Queue<SendStatus>(outcomes);
        }

        public SendReceipt SendCopy(long token, int lane, Delivery delivery,
            byte[] buffer, int offset, int count)
        {
            ConnectionInfo c;
            SendStatus status;
            if (buffer == null || offset < 0 || count <= 0 || count > 1200 ||
                count > buffer.Length || offset > buffer.Length - count ||
                !Enum.IsDefined(typeof(Delivery), delivery))
                status = SendStatus.InvalidPacket;
            else if (!connections.TryGetValue(token, out c) || c.Closed || c.State != NetState.Connected)
                status = SendStatus.NotConnected;
            else if (lane < 0 || lane >= c.LaneCount)
                status = SendStatus.InvalidPacket;
            else
            {
                Queue<SendStatus> script;
                status = sendScripts.TryGetValue(token, out script) && script.Count != 0
                    ? script.Dequeue() : SendStatus.Sent;
            }
            byte[] copy = null;
            if (status != SendStatus.InvalidPacket)
            {
                copy = new byte[count];
                Buffer.BlockCopy(buffer, offset, copy, 0, count);
            }
            Sends.Add(new SendAttempt { Token = token, Lane = lane, Delivery = delivery, Bytes = copy, Result = status });
            long number = 0;
            if (status == SendStatus.Sent)
            {
                Tuple<long, int> key = Tuple.Create(token, lane);
                messageNumbers.TryGetValue(key, out number);
                messageNumbers[key] = ++number;
            }
            return new SendReceipt { Status = status, MessageNumber = number };
        }

        public void CloseContext()
        {
            if (closed) return;
            if (OutstandingMessages != 0) throw new InvalidOperationException("Context closed with outstanding leases.");
            foreach (long token in new List<long>(connections.Keys)) CloseConnection(token);
            incoming.Clear();
            messages.Clear();
            events.Clear();
            pollGroups.Clear();
            listener = 0;
            closed = true;
            ContextCloseCalls++;
        }
    }
}
