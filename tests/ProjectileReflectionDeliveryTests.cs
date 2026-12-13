using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using EtgMultiplayer;

internal static class ProjectileReflectionDeliveryTests
{
    private static int checks, failures, udpDatagrams;
    private static readonly Guid Session = new Guid("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Branch = new Guid("20000000-0000-0000-0000-000000000001");
    private static readonly Guid Stream = new Guid("30000000-0000-0000-0000-000000000001");
    private static readonly ProjectileReflectionParticipant Host = Person(0), Client = Person(1), Old = Person(2);
    private static readonly ProjectileReflectionParticipant Nobody = new ProjectileReflectionParticipant();
    private static readonly ProjectileReflectionLease Lease = new ProjectileReflectionLease(
        Session, Branch, Host.Incarnation, 7, 91, 1);

    // In-memory only. A delivery ACK frees a sequence slot, not a pending
    // business lookup. A hole at the oldest sequence keeps the window closed.
    private static void LeaseQueryAckHole()
    {
        ProjectileReflectionDeliveryRoute route = Route(Client, Host);
        var sender = new ProjectileReflectionMessageDelivery(route);
        var receiver = new ProjectileReflectionMessageDelivery(route.Reverse());
        byte[] oldestAck = null;
        ulong sequence;
        for (uint id = 1; id <= ProjectileReflectionDeliveryChannel.Window; id++)
            Require(sender.TryEnqueue(ProjectileReflectionMessageCodec.CreateLeaseQuery(id, id), out sequence)
                && sequence == id, "Lookup admission order.");
        Require(sender.Flush(0, delegate(byte[] packet) {
            byte[] ack, duplicate, ignored;
            Require(receiver.Receive(packet, Client, out ack) && ack != null, "Lookup storage.");
            Require(receiver.Receive(packet, Client, out duplicate) && duplicate != null, "Duplicate query ACK.");
            if (oldestAck == null) oldestAck = ack;
            else Require(sender.Receive(duplicate, Host, out ignored), "Reentrant ACK.");
            return true;
        }, 16) == 16 && sender.OutboxCount == 1 && receiver.InboxCount == 16, "Window or duplicate storage.");
        ProjectileReflectionMessage extra = ProjectileReflectionMessageCodec.CreateLeaseQuery(17, 17);
        Require(!sender.TryEnqueue(extra, out sequence) && sequence == 0, "Oldest hole was bypassed.");
        for (uint id = 1; id <= 16; id++)
        {
            ProjectileReflectionMessage query;
            Require(receiver.TryPeek(out sequence, out query) && query.Lookup.ProjectileId == id
                && query.Lookup.Nonce == id && query.Request == null && query.Grant() == null
                && receiver.Consume(sequence), "Duplicate or executable lookup.");
        }
        byte[] none;
        Require(sender.Receive(oldestAck, Host, out none) && sender.TryEnqueue(extra, out sequence)
            && sequence == 17, "Closing the oldest gap did not release the window.");
        ProjectileReflectionMessage reply = ProjectileReflectionMessageCodec.CreateLeaseReply(extra.Lookup,
            ProjectileReflectionLeaseStatus.Busy, default(ProjectileReflectionLease), default(ProjectileReflectionParticipant));
        Require(reply.Request == null && reply.Grant() == null, "Lease reply granted execution.");
    }

    private static ProjectileReflectionParticipant Person(byte slot)
    {
        return new ProjectileReflectionParticipant(slot,
            new Guid("00000000-0000-0000-0000-" + (slot + 1).ToString("D12")), 1);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Check(string name, Action test)
    {
        checks++;
        try { test(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
    }

    private static ProjectileReflectionDeliveryRoute Route(ProjectileReflectionParticipant local,
        ProjectileReflectionParticipant remote)
    {
        return new ProjectileReflectionDeliveryRoute(Session, Branch, Host.Incarnation, 7, Stream, local, remote);
    }

    private static byte[] Invocation(ProjectileReflectionLease lease)
    {
        return ProjectileReflectionObservationCodec.EncodeInvocation(lease, new ProjectileReflectionInvocation {
            NewOwner = new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0, Client),
            Retarget = true, MinimumSpeed = 15, Scale = 1.5f, Damage = 2, Spread = 0
        });
    }

    private static ProjectileReflectionRequest Request(ProjectileReflectionLease lease)
    {
        return new ProjectileReflectionRequest(lease, Client, 1, 1,
            ProjectileReflectionObservationCodec.Hash(Invocation(lease)));
    }

    private static ProjectileReflectionMessage Message(ProjectileReflectionMessageKind kind)
    {
        if (kind == ProjectileReflectionMessageKind.LeaseQuery)
            return ProjectileReflectionMessageCodec.CreateLeaseQuery(Lease.ProjectileId, 19);
        if (kind == ProjectileReflectionMessageKind.LeaseReply)
            return ProjectileReflectionMessageCodec.CreateLeaseReply(
                Message(ProjectileReflectionMessageKind.LeaseQuery).Lookup,
                ProjectileReflectionLeaseStatus.Available, Lease, Host);
        if (kind == ProjectileReflectionMessageKind.Snapshot)
        {
            ProjectileReflectionLease lease = Lease.Next();
            byte[] bytes = ProjectileReflectionStateCodec.Encode(lease, new ProjectileReflectionObservation {
                Owner = new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0, Host),
                Shooter = new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0, Host),
                VelocityX = -25, Speed = 25, Damage = 90, ScaleX = 2, ScaleY = 2, ScaleZ = 1,
                AdditionalScale = 2, SpriteId = 3, EnemyCollision = true
            }, null);
            return ProjectileReflectionMessageCodec.CreateSnapshot(
                ProjectileReflectionReplicaState.Create(lease, Host, 7, bytes));
        }
        bool release = kind == ProjectileReflectionMessageKind.Released || kind == ProjectileReflectionMessageKind.Grant;
        bool result = kind == ProjectileReflectionMessageKind.Applied || kind == ProjectileReflectionMessageKind.Result;
        byte[] data = release || result ? new byte[] { 4, 5, 6 } : null;
        return ProjectileReflectionMessageCodec.Create(kind, Request(Lease),
            kind == ProjectileReflectionMessageKind.Request ? Nobody : Old,
            release ? ProjectileReflectionObservationCodec.Hash(data) : result ? 37u : 0u,
            result ? ProjectileReflectionObservationCodec.Hash(data) : 0u,
            result ? TxnState.Executed : TxnState.Unknown, Invocation(Lease), data);
    }

    private sealed class Pair
    {
        public readonly ProjectileReflectionDeliveryChannel A, B;
        public Pair() : this(Host, Client) { }
        public Pair(ProjectileReflectionParticipant a, ProjectileReflectionParticipant b)
        {
            A = new ProjectileReflectionDeliveryChannel(Route(a, b));
            B = new ProjectileReflectionDeliveryChannel(Route(b, a));
        }
        public void Enqueue(byte[] body)
        {
            ulong sequence;
            Require(A.TryEnqueue(body, out sequence), "Enqueue failed.");
        }
        public List<byte[]> Packets(float now)
        {
            var packets = new List<byte[]>();
            A.Flush(now, delegate(byte[] packet) { packets.Add(packet); return true; }, 64);
            return packets;
        }
        public byte[] Receive(byte[] packet, bool deliverAck)
        {
            byte[] ack, ignored;
            Require(B.Receive(packet, A.Route.Local, out ack) && ack != null, "Data was not stored.");
            if (deliverAck)
                Require(A.Receive(ack, B.Route.Local, out ignored) && ignored == null, "ACK was not accepted.");
            return ack;
        }
        public byte[] Consume()
        {
            ulong sequence;
            byte[] payload;
            Require(B.TryPeek(out sequence, out payload) && B.Consume(sequence), "Inbox was not consumable.");
            return payload;
        }
    }

    private static void Delivery()
    {
        Check("delivery-roundtrip-storage-is-not-execution", delegate {
            Pair p = new Pair();
            byte[] body = ProjectileReflectionMessageCodec.Encode(Message(ProjectileReflectionMessageKind.Request));
            p.Enqueue(body);
            byte[] packet = p.Packets(0)[0];
            Require(packet.Length == ProjectileReflectionDeliveryWire.HeaderSize + body.Length, "Header length changed.");
            p.Receive(packet, true);
            Require(p.A.OutboxCount == 0 && p.B.InboxCount == 1, "Storage ACK did not preserve inbox work.");
            Require(ProjectileReflectionDeliveryWire.Equal(p.Consume(), body), "Payload changed.");
        });
        Check("delivery-maximum-datagram-budget", delegate {
            Pair p = new Pair();
            byte[] body = new byte[ProjectileReflectionDeliveryWire.MaximumPayload];
            p.Enqueue(body);
            byte[] packet = p.Packets(0)[0];
            Require(packet.Length + ProjectileReflectionDeliveryWire.WorldHeaderSize + WireProtocol.EnvelopeSize
                == WireProtocol.DatagramBudget, "Datagram overflow.");
            p.Receive(packet, true);
            Require(p.Consume().Length == body.Length, "Maximum payload was truncated.");
            ulong sequence;
            Require(!p.A.TryEnqueue(new byte[body.Length + 1], out sequence), "Oversized payload entered outbox.");
            Require(!p.A.TryEnqueue(null, out sequence) && !p.A.TryEnqueue(new byte[0], out sequence), "Empty payload entered outbox.");
        });
        Check("delivery-input-output-and-peek-are-owned-copies", delegate {
            Pair p = new Pair();
            byte[] body = { 1, 2, 3 };
            p.Enqueue(body); body[0] = 99;
            byte[] first = p.Packets(0)[0];
            byte[] intact = (byte[])first.Clone(); first[first.Length - 1] = 99;
            byte[] retry = p.Packets(0.25f)[0];
            Require(ProjectileReflectionDeliveryWire.Equal(intact, retry), "Caller changed retained packet.");
            p.Receive(retry, true);
            ulong sequence; byte[] peek;
            Require(p.B.TryPeek(out sequence, out peek), "No inbox.");
            peek[0] = 99;
            Require(p.Consume()[0] == 1, "Peek changed retained message.");
        });
        Check("delivery-retry-clock-and-backpressure", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 });
            int calls = 0;
            Require(p.A.Flush(0, delegate { calls++; return false; }, 1) == 0 && p.A.OutboxCount == 1,
                "WouldBlock erased a message.");
            Require(p.Packets(0).Count == 1 && p.Packets(0.24f).Count == 0
                && p.Packets(0.25f).Count == 1, "Retry deadline changed.");
            Require(p.Packets(0.1f).Count == 0 && p.Packets(float.NaN).Count == 0
                && p.Packets(float.PositiveInfinity).Count == 0, "Invalid clock mutated scheduling.");
            Require(calls == 1, "Unexpected callback count.");
        });
        Check("delivery-unsent-ack-is-not-evidence", delegate {
            Pair p = new Pair(); byte[] body = { 1 }; p.Enqueue(body);
            byte[] ack = ProjectileReflectionDeliveryWire.Encode(p.B.Route,
                ProjectileReflectionDeliveryWire.Ack, 1, ProjectileReflectionObservationCodec.Hash(body), null);
            byte[] ignored;
            Require(!p.A.Receive(ack, Client, out ignored) && p.A.OutboxCount == 1, "Unsent entry was acknowledged.");
            byte[] packet = p.Packets(0)[0];
            ack[120] ^= 1;
            Require(!p.A.Receive(ack, Client, out ignored) && p.A.OutboxCount == 1, "Wrong hash ACK erased work.");
            p.Receive(packet, true);
        });
        Check("delivery-source-is-connection-authenticated", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 }); byte[] packet = p.Packets(0)[0], ack;
            Require(!p.B.Receive(packet, Old, out ack), "Other slot authenticated a packet.");
            Require(!p.B.Receive(packet, new ProjectileReflectionParticipant(Host.Slot, Host.Incarnation, 2), out ack),
                "Old binding authenticated a packet.");
            Require(!p.B.Receive(packet, new ProjectileReflectionParticipant(Host.Slot, Guid.NewGuid(), 1), out ack),
                "Old incarnation authenticated a packet.");
            Require(p.B.InboxCount == 0, "Rejected source allocated inbox state.");
            p.Receive(packet, true);
        });
        for (int index = 0; index < 7; index++)
        {
            int identity = index;
            Check("delivery-route-field-" + identity, delegate {
                Pair p = new Pair(); p.Enqueue(new byte[] { 1 }); byte[] packet = p.Packets(0)[0], ack;
                ProjectileReflectionDeliveryRoute r = p.B.Route;
                var changed = new ProjectileReflectionDeliveryRoute(identity == 0 ? Guid.NewGuid() : r.WireSession,
                    identity == 1 ? Guid.NewGuid() : r.Branch, identity == 2 ? Guid.NewGuid() : r.AuthorityIncarnation,
                    identity == 3 ? (ushort)8 : r.Floor, identity == 4 ? Guid.NewGuid() : r.Stream,
                    identity == 5 ? Old : r.Local,
                    identity == 6 ? new ProjectileReflectionParticipant(Host.Slot, Host.Incarnation, 2) : r.Remote);
                var other = new ProjectileReflectionDeliveryChannel(changed);
                Require(!other.Receive(packet, changed.Remote, out ack) && other.InboxCount == 0, "Stale route was accepted.");
            });
        }
        Check("delivery-malformed-packets-fail-without-allocation", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1, 2, 3 }); byte[] good = p.Packets(0)[0], ack;
            for (int length = 0; length < good.Length; length++)
            {
                byte[] shortPacket = new byte[length]; Array.Copy(good, shortPacket, length);
                Require(!p.B.Receive(shortPacket, Host, out ack), "Truncated packet was accepted: " + length);
            }
            foreach (int offset in new int[] { 0, 1, 2, 3, 112, 120, 124, good.Length - 1 })
            {
                byte[] bad = (byte[])good.Clone(); bad[offset] ^= 0x7f;
                Require(!p.B.Receive(bad, Host, out ack), "Malformed byte was accepted: " + offset);
            }
            Require(p.B.InboxCount == 0 && p.B.RetainedCount == 0, "Invalid packets retained state.");
        });
        Check("delivery-window-includes-unacked-hole", delegate {
            Pair p = new Pair();
            for (int i = 0; i < ProjectileReflectionDeliveryChannel.Window; i++) p.Enqueue(new byte[] { (byte)i });
            ulong sequence;
            Require(!p.A.TryEnqueue(new byte[] { 99 }, out sequence), "Window capacity ignored.");
            List<byte[]> packets = p.Packets(0);
            for (int i = 0; i < packets.Count; i++) { p.Receive(packets[i], i != 0); p.Consume(); }
            Require(p.A.OutboxCount == 1 && !p.A.TryEnqueue(new byte[] { 99 }, out sequence),
                "Selective ACKs bypassed the oldest unacknowledged sequence.");
            p.Receive(packets[0], true);
            Require(p.B.InboxCount == 0 && p.A.TryEnqueue(new byte[] { 99 }, out sequence), "Gap closure did not release capacity.");
        });
        Check("delivery-inbox-backpressure-does-not-ack-drop", delegate {
            Pair p = new Pair();
            for (int i = 0; i < ProjectileReflectionDeliveryChannel.Window; i++) p.Enqueue(new byte[] { (byte)i });
            foreach (byte[] packet in p.Packets(0)) p.Receive(packet, true);
            p.Enqueue(new byte[] { 99 }); byte[] blocked = p.Packets(0)[0], ack;
            Require(!p.B.Receive(blocked, Host, out ack) && ack == null && p.A.OutboxCount == 1,
                "Full inbox acknowledged dropped work.");
            p.Consume(); p.Receive(blocked, true);
            Require(p.B.InboxCount == ProjectileReflectionDeliveryChannel.Window, "Freed inbox slot was not reused.");
        });
        Check("delivery-reordered-and-duplicate-packets", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 }); p.Enqueue(new byte[] { 2 });
            List<byte[]> packets = p.Packets(0); byte[] ack;
            Require(!p.B.Receive(packets[1], Host, out ack) && ack == null, "Sequence gap was consumed.");
            p.Receive(packets[0], false); p.Receive(packets[0], true);
            Require(p.B.InboxCount == 1 && p.Consume()[0] == 1, "Duplicate request reached consumer.");
            p.Receive(packets[1], true); p.Consume();
            p.Receive(packets[0], false);
            Require(p.B.InboxCount == 0, "Consumed duplicate was replayed.");
        });
        Check("delivery-retention-is-bounded", delegate {
            Pair p = new Pair(); byte[] first = null;
            for (int i = 0; i < 80; i++)
            {
                p.Enqueue(new byte[] { (byte)i }); byte[] packet = p.Packets(i)[0];
                if (first == null) first = packet;
                p.Receive(packet, true); p.Consume();
                Require(p.B.RetainedCount <= ProjectileReflectionDeliveryChannel.Window, "Retired cache grew unbounded.");
            }
            byte[] ack;
            Require(!p.B.Receive(first, Host, out ack) && p.B.InboxCount == 0, "Evicted history was re-executed.");
        });
        Check("delivery-conflicting-duplicate-is-not-acked", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 }); p.Receive(p.Packets(0)[0], true); p.Consume();
            byte[] changed = { 2 }, ack;
            byte[] conflicting = ProjectileReflectionDeliveryWire.Encode(p.A.Route, ProjectileReflectionDeliveryWire.Data,
                1, ProjectileReflectionObservationCodec.Hash(changed), changed);
            Require(!p.B.Receive(conflicting, Host, out ack) && ack == null, "Same sequence accepted a different payload.");
        });
        Check("delivery-reentrant-ack-after-success", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 });
            Require(p.A.Flush(0, delegate(byte[] packet) { p.Receive(packet, true); return true; }, 1) == 1
                && p.A.OutboxCount == 0, "Successful reentrant ACK was lost.");
        });
        Check("delivery-reentrant-ack-before-would-block", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 });
            p.A.Flush(0, delegate(byte[] packet) { p.Receive(packet, true); return false; }, 1);
            Require(p.A.OutboxCount == 1, "Unconfirmed reentrant send erased work.");
            p.Receive(p.Packets(0)[0], true);
            Require(p.B.InboxCount == 1 && p.A.OutboxCount == 0, "Retry was duplicated or never completed.");
        });
        Check("delivery-reentrant-ack-then-exception", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 }); bool threw = false;
            try { p.A.Flush(0, delegate(byte[] packet) { p.Receive(packet, true); throw new Exception("send-failed"); }, 1); }
            catch (Exception error) { threw = error.Message == "send-failed"; }
            Require(threw && p.A.OutboxCount == 1, "Throwing send was treated as delivered.");
            p.Receive(p.Packets(0)[0], true);
        });
        Check("delivery-reentrant-close-does-not-resurrect", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 });
            p.A.Flush(0, delegate { p.A.Close(); return true; }, 1);
            ulong sequence;
            Require(p.A.Closed && p.A.OutboxCount == 0 && !p.A.TryEnqueue(new byte[] { 2 }, out sequence),
                "Closed route resumed.");
            Require(p.A.Flush(1, delegate { throw new Exception("closed-send"); }, 1) == 0, "Closed route sent.");
        });
        Check("delivery-reentrant-flush-is-bounded", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 }); int calls = 0;
            p.A.Flush(0, delegate {
                calls++;
                Require(p.A.Flush(0, delegate { throw new Exception("nested-send"); }, 16) == 0, "Nested flush entered.");
                return true;
            }, 16);
            Require(calls == 1, "Recursive flush executed transport more than once.");
        });
        Check("delivery-exhaustion-does-not-wrap", delegate {
            Pair p = new Pair();
            typeof(ProjectileReflectionDeliveryChannel).GetField("nextSend", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(p.A, ulong.MaxValue);
            ulong sequence;
            Require(!p.A.TryEnqueue(new byte[] { 1 }, out sequence) && p.A.NextSequence == ulong.MaxValue
                && sequence == 0, "Exhausted route wrapped its sequence.");
        });
        Check("delivery-duplex-streams-are-independent", delegate {
            Pair p = new Pair(); p.Enqueue(new byte[] { 1 }); ulong sequence;
            Require(p.B.TryEnqueue(new byte[] { 2 }, out sequence) && sequence == 1, "Reverse stream reused forward counter.");
            p.Receive(p.Packets(0)[0], true);
            p.B.Flush(0, delegate(byte[] packet) {
                byte[] ack, ignored;
                Require(p.A.Receive(packet, Client, out ack) && p.B.Receive(ack, Host, out ignored), "Reverse delivery failed.");
                return true;
            }, 1);
            Require(p.A.InboxCount == 1 && p.B.InboxCount == 1 && p.B.OutboxCount == 0, "Duplex state crossed directions.");
        });
    }

    private static void Messages()
    {
        foreach (ProjectileReflectionMessageKind value in new[] { ProjectileReflectionMessageKind.Released,
            ProjectileReflectionMessageKind.Grant, ProjectileReflectionMessageKind.Applied,
            ProjectileReflectionMessageKind.Result })
        {
            ProjectileReflectionMessageKind kind = value;
            Check("message-agunim-scalar-envelope-" + kind, delegate {
                bool result = kind == ProjectileReflectionMessageKind.Applied
                    || kind == ProjectileReflectionMessageKind.Result;
                var frame = new ProjectileReflectionObservation { SpriteId = -1 };
                byte[] released = ProjectileReflectionStateCodec.Encode(Lease, frame,
                    new ProjectileReflectionAgunimState(1, 1.5f, 0x12345678u));
                ProjectileReflectionLease stateLease = result ? Lease.Next() : Lease;
                byte[] state = result ? ProjectileReflectionStateCodec.Encode(stateLease, frame,
                    new ProjectileReflectionAgunimState(2, 2.25f, 0x12345678u)) : released;
                ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(kind,
                    Request(Lease), Old, ProjectileReflectionObservationCodec.Hash(released),
                    result ? ProjectileReflectionObservationCodec.Hash(state) : 0u,
                    result ? TxnState.Executed : TxnState.Unknown, Invocation(Lease), state);
                ProjectileReflectionParticipant from = kind == ProjectileReflectionMessageKind.Released
                    ? Old : kind == ProjectileReflectionMessageKind.Applied ? Client : Host;
                ProjectileReflectionParticipant to = kind == ProjectileReflectionMessageKind.Released
                    || kind == ProjectileReflectionMessageKind.Applied ? Host : Client;
                var sender = new ProjectileReflectionMessageDelivery(Route(from, to));
                var receiver = new ProjectileReflectionMessageDelivery(Route(to, from));
                ulong sequence;
                Require(state.Length == 206 && state.Length <= ProjectileReflectionMessageCodec.MaximumStateBytes
                    && sender.TryEnqueue(message, out sequence), "Scalar envelope did not fit its phase.");
                using (var a = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                using (var b = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                {
                    Require(sender.Flush(0, delegate(byte[] packet) {
                        byte[] ack, ignored;
                        Require(packet.Length + ProjectileReflectionDeliveryWire.WorldHeaderSize
                            + WireProtocol.EnvelopeSize <= WireProtocol.DatagramBudget,
                            "Scalar envelope exceeded the datagram budget.");
                        Require(receiver.Receive(ThroughUdp(a, b, packet), from, out ack)
                            && sender.Receive(ThroughUdp(b, a, ack), to, out ignored),
                            "Scalar envelope or storage ACK did not survive loopback UDP.");
                        return true;
                    }, 1) == 1 && sender.OutboxCount == 0 && receiver.InboxCount == 1,
                        "Storage acknowledgement consumed application work.");
                }
                ProjectileReflectionMessage decoded;
                ProjectileReflectionObservation common;
                ProjectileReflectionAgunimState component;
                Require(receiver.TryPeek(out sequence, out decoded) && decoded.Kind == kind
                    && ProjectileReflectionDeliveryWire.Equal(state, decoded.StateBytes)
                    && ProjectileReflectionStateCodec.TryRead(decoded.StateBytes, stateLease,
                        out common, out component)
                    && component.PlayerReflects == (result ? 2 : 1)
                    && component.AnimationTimeScale == (result ? 2.25f : 1.5f)
                    && component.ConfigurationHash == 0x12345678u
                    && !ProjectileReflectionStateCodec.TryRead(decoded.StateBytes, result ? Lease : Lease.Next(),
                        out common, out component) && receiver.Consume(sequence),
                    "Scalar bytes changed or crossed the release/result lease.");
            });
        }
        foreach (ProjectileReflectionMessageKind value in Enum.GetValues(typeof(ProjectileReflectionMessageKind)))
        {
            ProjectileReflectionMessageKind kind = value;
            Check("message-roundtrip-" + kind, delegate {
                ProjectileReflectionMessage message = Message(kind), decoded;
                Require(message != null, "Valid message was rejected.");
                byte[] packet = ProjectileReflectionMessageCodec.Encode(message);
                int header = message.Lookup != null
                    ? message.Lookup.Status == ProjectileReflectionLeaseStatus.Available
                        ? ProjectileReflectionMessageCodec.LeaseReplySize : ProjectileReflectionMessageCodec.LeaseQuerySize
                    : kind == ProjectileReflectionMessageKind.Snapshot
                        ? ProjectileReflectionMessageCodec.SnapshotHeaderSize : ProjectileReflectionMessageCodec.HeaderSize;
                Require(packet.Length == header + message.Invocation.Length
                    + message.StateBytes.Length, "Message length changed.");
                Require(ProjectileReflectionMessageCodec.TryRead(packet, out decoded)
                    && decoded.Kind == kind
                    && (message.Lookup != null
                        ? decoded.Lookup != null && decoded.Lookup.ProjectileId == message.Lookup.ProjectileId
                            && decoded.Lookup.Nonce == message.Lookup.Nonce && decoded.Lookup.Status == message.Lookup.Status
                            && decoded.Lookup.Lease.Equals(message.Lookup.Lease)
                            && decoded.Lookup.Holder.Equals(message.Lookup.Holder) && decoded.Request == null
                        : kind == ProjectileReflectionMessageKind.Snapshot
                            ? decoded.Request == null && decoded.Snapshot.Same(message.Snapshot)
                            : decoded.Request.SameDelivery(message.Request))
                    && decoded.PreviousHolder.Equals(message.PreviousHolder)
                    && ProjectileReflectionDeliveryWire.Equal(packet, ProjectileReflectionMessageCodec.Encode(decoded)),
                    "Canonical message roundtrip failed.");
            });
        }
        Check("message-maximum-state-fits-route-budget", delegate {
            byte[] state = new byte[ProjectileReflectionMessageCodec.MaximumStateBytes];
            ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Grant, Request(Lease), Old,
                ProjectileReflectionObservationCodec.Hash(state), 0, TxnState.Unknown, Invocation(Lease), state);
            Require(message != null, "Maximum state rejected.");
            Pair p = new Pair(); p.Enqueue(ProjectileReflectionMessageCodec.Encode(message));
            Require(p.Packets(0)[0].Length + ProjectileReflectionDeliveryWire.WorldHeaderSize
                + WireProtocol.EnvelopeSize == WireProtocol.DatagramBudget, "State overflowed envelope.");
            byte[] tooBig = new byte[state.Length + 1];
            Require(ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant, Request(Lease), Old,
                ProjectileReflectionObservationCodec.Hash(tooBig), 0, TxnState.Unknown, Invocation(Lease), tooBig) == null,
                "Oversized state accepted.");
        });
        Check("message-invocation-lease-and-hash-are-bound", delegate {
            byte[] changed = Invocation(Lease.Next());
            ProjectileReflectionRequest request = new ProjectileReflectionRequest(Lease, Client, 1, 1,
                ProjectileReflectionObservationCodec.Hash(changed));
            Require(ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Request, request,
                Nobody, 0, 0, TxnState.Unknown, changed, null) == null, "Invocation crossed lease.");
            changed = Invocation(Lease); changed[changed.Length - 1] ^= 1;
            Require(ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Request, Request(Lease),
                Nobody, 0, 0, TxnState.Unknown, changed, null) == null, "Changed command kept old hash.");
        });
        Check("message-malformed-encoding", delegate {
            byte[] good = ProjectileReflectionMessageCodec.Encode(Message(ProjectileReflectionMessageKind.Grant));
            ProjectileReflectionMessage decoded;
            for (int length = 0; length < good.Length; length++)
            {
                byte[] packet = new byte[length]; Array.Copy(good, packet, length);
                Require(!ProjectileReflectionMessageCodec.TryRead(packet, out decoded), "Truncated message accepted: " + length);
            }
            foreach (int offset in new int[] { 0, 1, 2, 3, 103, 128, 136, 138, good.Length - 1 })
            {
                byte[] packet = (byte[])good.Clone(); packet[offset] ^= 0x7f;
                Require(!ProjectileReflectionMessageCodec.TryRead(packet, out decoded), "Malformed field accepted: " + offset);
            }
            byte[] noSequence = (byte[])good.Clone();
            Array.Clear(noSequence, 87, 8);
            Require(!ProjectileReflectionMessageCodec.TryRead(noSequence, out decoded), "Zero delivery sequence accepted.");
            byte[] trailing = new byte[good.Length + 1]; Array.Copy(good, trailing, good.Length);
            Require(!ProjectileReflectionMessageCodec.TryRead(trailing, out decoded), "Trailing bytes accepted.");
        });
        Check("message-business-alias-is-an-authority-decision", delegate {
            ProjectileReflectionRequest original = Request(Lease);
            var authority = new ProjectileReflectionHandoff(Lease, Old);
            Require(authority.Receive(original, Client, 0, true).Outcome == ReceiveOutcome.AcceptedInOrder,
                "Original command was not admitted.");
            var alias = new ProjectileReflectionRequest(Lease, Client, 2, 1, original.PayloadHash);
            ProjectileReflectionMessage encoded = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Request, alias, Nobody, 0, 0, TxnState.Unknown, Invocation(Lease), null), decoded;
            Require(ProjectileReflectionMessageCodec.TryRead(ProjectileReflectionMessageCodec.Encode(encoded), out decoded),
                "Well-formed business alias was mistaken for a malformed packet.");
            TransactionReceiveResult result = authority.Receive(decoded.Request, Client, 1, true);
            Require(result.Outcome == ReceiveOutcome.Duplicate && result.Seq == 1
                && authority.Phase == ProjectileReflectionPhase.AwaitingRelease,
                "Business alias created a second authority transaction.");
        });
        Check("message-phase-specific-state-validation", delegate {
            foreach (ProjectileReflectionMessageKind kind in Enum.GetValues(typeof(ProjectileReflectionMessageKind)))
                Require(ProjectileReflectionMessageCodec.Create(kind, Request(Lease), Nobody,
                    0, 0, TxnState.Executing, Invocation(Lease), null) == null, "Inconsistent phase accepted: " + kind);
            Require(ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Applied, Request(Lease),
                Nobody, 0, 1, TxnState.Aborted, Invocation(Lease), null) == null, "Applied pretended to reject before grant.");
            Require(ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Result, Request(Lease),
                Nobody, 0, 1, TxnState.Aborted, Invocation(Lease), null) != null, "Explicit rejection could not be encoded.");
            Require(ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Result, Request(Lease),
                Old, 37, 0, TxnState.Indeterminate, Invocation(Lease), null) != null, "Indeterminate result was lost.");
        });
        Check("message-immutable-owned-bytes", delegate {
            byte[] invocation = Invocation(Lease), state = { 1, 2, 3 };
            ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant,
                Request(Lease), Old, ProjectileReflectionObservationCodec.Hash(state), 0, TxnState.Unknown, invocation, state);
            byte[] canonical = ProjectileReflectionMessageCodec.Encode(message);
            invocation[0] = 99; state[0] = 99; message.Invocation[0] = 99; message.StateBytes[0] = 99;
            Require(ProjectileReflectionDeliveryWire.Equal(canonical, ProjectileReflectionMessageCodec.Encode(message)),
                "Caller changed an admitted command.");
        });
        Check("message-exhausted-lease-can-only-be-rejected", delegate {
            var exhausted = new ProjectileReflectionLease(Session, Branch, Host.Incarnation, 7, 91, ulong.MaxValue);
            ProjectileReflectionRequest request = Request(exhausted);
            Require(ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Request, request, Nobody,
                0, 0, TxnState.Unknown, Invocation(exhausted), null) != null, "Exhausted request cannot receive explicit rejection.");
            byte[] data = { 1 };
            Require(ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant, request, Old,
                ProjectileReflectionObservationCodec.Hash(data), 0, TxnState.Unknown, Invocation(exhausted), data) == null,
                "Grant wrapped lease version.");
        });
        Check("message-release-report-is-not-a-grant", delegate {
            Require(Message(ProjectileReflectionMessageKind.Released).Grant() == null,
                "A peer's release report was exposed as an authority grant.");
            Require(Message(ProjectileReflectionMessageKind.Grant).Grant() != null, "Authority grant was lost.");
        });
        Check("message-snapshot-has-no-request-or-grant", delegate {
            ProjectileReflectionMessage snapshot = Message(ProjectileReflectionMessageKind.Snapshot);
            Require(snapshot.Request == null && snapshot.Grant() == null && snapshot.Invocation.Length == 0
                && snapshot.Snapshot.Lease.Version == 2 && snapshot.Snapshot.WorldSequence == 7,
                "Replica observation was exposed as an executable transaction.");
        });
        Check("message-snapshot-immutable-state", delegate {
            ProjectileReflectionReplicaState snapshot = Message(ProjectileReflectionMessageKind.Snapshot).Snapshot;
            byte[] bytes = snapshot.StateBytes;
            ProjectileReflectionReplicaState copy = ProjectileReflectionReplicaState.Create(
                snapshot.Lease, snapshot.Holder, snapshot.WorldSequence, bytes);
            bytes[0] ^= 1; copy.StateBytes[0] ^= 1;
            Require(copy.Same(snapshot), "The accepted replica state retained mutable caller storage.");
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            Require(copy.TryRead(out observation, out agunim), "Accepted state cannot be read.");
            observation.Damage = 0;
            Require(copy.TryRead(out observation, out agunim) && observation.Damage == 90,
                "Decoded observation mutated stored state.");
        });
        Check("message-snapshot-malformed-and-truncated", delegate {
            byte[] good = ProjectileReflectionMessageCodec.Encode(Message(ProjectileReflectionMessageKind.Snapshot));
            ProjectileReflectionMessage decoded;
            for (int length = 0; length < good.Length; length++)
            {
                byte[] packet = new byte[length]; Array.Copy(good, packet, length);
                Require(!ProjectileReflectionMessageCodec.TryRead(packet, out decoded),
                    "Truncated snapshot accepted: " + length);
            }
            foreach (int offset in new int[] { 0, 1, 2, 3, 4, 52, 58, 66, 91, 95, good.Length - 1 })
            {
                byte[] packet = (byte[])good.Clone(); packet[offset] ^= 0x7f;
                Require(!ProjectileReflectionMessageCodec.TryRead(packet, out decoded),
                    "Malformed snapshot accepted: " + offset);
            }
            byte[] trailing = new byte[good.Length + 1]; Array.Copy(good, trailing, good.Length);
            Require(!ProjectileReflectionMessageCodec.TryRead(trailing, out decoded), "Snapshot trailing byte accepted.");
        });
        Check("message-snapshot-rejects-unbound-state", delegate {
            ProjectileReflectionReplicaState snapshot = Message(ProjectileReflectionMessageKind.Snapshot).Snapshot;
            Require(ProjectileReflectionReplicaState.Create(Lease, Host, 7, snapshot.StateBytes) == null
                && ProjectileReflectionReplicaState.Create(snapshot.Lease, Nobody, 7, snapshot.StateBytes) == null
                && ProjectileReflectionReplicaState.Create(snapshot.Lease, Host, 7, new byte[] { 1 }) == null
                && ProjectileReflectionMessageCodec.CreateSnapshot(null) == null,
                "Unbound or incomplete replica state accepted.");
        });
        Check("message-snapshot-agunim-extended-state", delegate {
            ProjectileReflectionReplicaState original = Message(ProjectileReflectionMessageKind.Snapshot).Snapshot;
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            Require(original.TryRead(out observation, out agunim), "Missing observation.");
            byte[] state = ProjectileReflectionStateCodec.Encode(original.Lease, observation,
                new ProjectileReflectionAgunimState(2, 2.25f, 0x12345678u));
            ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.CreateSnapshot(
                ProjectileReflectionReplicaState.Create(original.Lease, Host, uint.MaxValue, state)), decoded;
            byte[] packet = ProjectileReflectionMessageCodec.Encode(message);
            Require(packet.Length == ProjectileReflectionMessageCodec.SnapshotHeaderSize + 206
                && ProjectileReflectionMessageCodec.TryRead(packet, out decoded)
                && decoded.Snapshot.TryRead(out observation, out agunim)
                && agunim.PlayerReflects == 2 && agunim.AnimationTimeScale == 2.25f
                && decoded.Snapshot.WorldSequence == uint.MaxValue && decoded.Grant() == null,
                "Extended replica state changed or granted execution.");
        });
        Check("message-snapshot-authority-to-any-replica-only", delegate {
            ProjectileReflectionMessage snapshot = Message(ProjectileReflectionMessageKind.Snapshot);
            Require(ProjectileReflectionMessageCodec.ValidRoute(snapshot, Route(Host, Client))
                && ProjectileReflectionMessageCodec.ValidRoute(snapshot, Route(Host, Old))
                && !ProjectileReflectionMessageCodec.ValidRoute(snapshot, Route(Client, Host))
                && !ProjectileReflectionMessageCodec.ValidRoute(snapshot, Route(Old, Client)),
                "Replica publication escaped its authority-only route.");
        });
        Check("message-lease-ack-hole-in-memory", LeaseQueryAckHole);
        Check("message-lease-wire-revisions", delegate {
            Require(WireProtocol.Revision == 255, "Wire revision drifted.");
            FieldInfo compatibility = typeof(WireProtocol).GetField("CompatibilityRevision",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Require(compatibility != null, "WireProtocol.CompatibilityRevision field is missing.");
            Require(Convert.ToInt32(compatibility.GetValue(null)) == 401, "Compatibility revision drifted.");
        });
        Check("message-lease-lookup-is-never-an-executable-request", delegate {
            foreach (ProjectileReflectionMessageKind kind in new[] {
                ProjectileReflectionMessageKind.LeaseQuery, ProjectileReflectionMessageKind.LeaseReply })
            {
                ProjectileReflectionMessage message = Message(kind);
                Require(message.Lookup != null && message.Request == null && message.Grant() == null
                    && message.Snapshot == null && message.Invocation.Length == 0 && message.StateBytes.Length == 0
                    && message.ReleasedStateHash == 0 && message.ResultHash == 0 && message.State == TxnState.Unknown,
                    "Lease metadata masqueraded as executable authority.");
            }
        });
        Check("message-lease-query-invalid-identifiers", delegate {
            Require(ProjectileReflectionMessageCodec.CreateLeaseQuery(0, 1) == null
                && ProjectileReflectionMessageCodec.CreateLeaseQuery(91, 0) == null
                && ProjectileReflectionMessageCodec.CreateLeaseQuery(91, ulong.MaxValue) == null
                && ProjectileReflectionMessageCodec.CreateLeaseReply(new ProjectileReflectionLeaseLookup(
                    0, 0, ProjectileReflectionLeaseStatus.Query, default(ProjectileReflectionLease), Nobody),
                    ProjectileReflectionLeaseStatus.Available, Lease, Host) == null,
                "Invalid or exhausted lookup identity was accepted.");
        });
        Check("message-lease-reply-status-and-identity-bound", delegate {
            ProjectileReflectionLeaseLookup query = Message(ProjectileReflectionMessageKind.LeaseQuery).Lookup;
            var other = new ProjectileReflectionLease(Session, Branch, Host.Incarnation, 7, 92, 1);
            Require(ProjectileReflectionMessageCodec.CreateLeaseReply(query,
                    ProjectileReflectionLeaseStatus.Available, other, Host) == null
                && ProjectileReflectionMessageCodec.CreateLeaseReply(query,
                    ProjectileReflectionLeaseStatus.Available, Lease, Nobody) == null
                && ProjectileReflectionMessageCodec.CreateLeaseReply(query,
                    ProjectileReflectionLeaseStatus.Busy, Lease, Host) == null
                && ProjectileReflectionMessageCodec.CreateLeaseReply(query,
                    ProjectileReflectionLeaseStatus.Query, default(ProjectileReflectionLease), Nobody) == null
                && ProjectileReflectionMessageCodec.CreateLeaseReply(Message(ProjectileReflectionMessageKind.LeaseReply).Lookup,
                    ProjectileReflectionLeaseStatus.Available, Lease, Host) == null,
                "Reply invented a different projectile, holder or status.");
        });
        foreach (ProjectileReflectionLeaseStatus value in Enum.GetValues(typeof(ProjectileReflectionLeaseStatus)))
        {
            ProjectileReflectionLeaseStatus status = value;
            Check("message-lease-lookup-loopback-and-malformed-" + status, delegate {
                ProjectileReflectionMessage query = Message(ProjectileReflectionMessageKind.LeaseQuery);
                bool isQuery = status == ProjectileReflectionLeaseStatus.Query;
                bool available = status == ProjectileReflectionLeaseStatus.Available;
                ProjectileReflectionMessage message = isQuery ? query
                    : ProjectileReflectionMessageCodec.CreateLeaseReply(query.Lookup, status,
                        available ? Lease : default(ProjectileReflectionLease), available ? Host : Nobody);
                byte[] good = ProjectileReflectionMessageCodec.Encode(message);
                Require(good.Length == (available ? 99 : 16), "Lookup wire size changed.");
                ProjectileReflectionMessage decoded;
                for (int length = 0; length < good.Length; length++)
                {
                    byte[] truncated = new byte[length]; Array.Copy(good, truncated, length);
                    Require(!ProjectileReflectionMessageCodec.TryRead(truncated, out decoded),
                        "Truncated lookup accepted: " + length);
                }
                foreach (int offset in new int[] { 0, 1, 2, 3 })
                {
                    byte[] invalid = (byte[])good.Clone(); invalid[offset] = 255;
                    Require(!ProjectileReflectionMessageCodec.TryRead(invalid, out decoded),
                        "Malformed lookup header accepted: " + offset);
                }
                foreach (int offset in new int[] { 4, 8 })
                {
                    byte[] invalid = (byte[])good.Clone(); Array.Clear(invalid, offset, offset == 4 ? 4 : 8);
                    Require(!ProjectileReflectionMessageCodec.TryRead(invalid, out decoded), "Zero lookup identity accepted.");
                }
                if (available)
                {
                    byte[] mismatched = (byte[])good.Clone(); mismatched[66] ^= 1;
                    Require(!ProjectileReflectionMessageCodec.TryRead(mismatched, out decoded),
                        "Reply's duplicate projectile id disagreed.");
                    byte[] invalidHolder = (byte[])good.Clone(); invalidHolder[78] = 4;
                    Require(!ProjectileReflectionMessageCodec.TryRead(invalidHolder, out decoded), "Invalid reply holder accepted.");
                }
                byte[] trailing = new byte[good.Length + 1]; Array.Copy(good, trailing, good.Length);
                Require(!ProjectileReflectionMessageCodec.TryRead(trailing, out decoded), "Trailing lookup byte accepted.");
                ProjectileReflectionParticipant from = isQuery ? Client : Host, to = isQuery ? Host : Client;
                var sender = new ProjectileReflectionMessageDelivery(Route(from, to));
                var receiver = new ProjectileReflectionMessageDelivery(Route(to, from));
                ulong sequence;
                Require(sender.TryEnqueue(message, out sequence), "Lookup did not enqueue.");
                using (var a = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                using (var b = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                {
                    sender.Flush(0, delegate(byte[] packet) {
                        byte[] ack, ignored;
                        Require(receiver.Receive(ThroughUdp(a, b, packet), from, out ack)
                            && sender.Receive(ThroughUdp(b, a, ack), to, out ignored), "Lookup UDP/ACK roundtrip failed.");
                        return true;
                    }, 1);
                }
                Require(sender.OutboxCount == 0 && receiver.TryPeek(out sequence, out decoded)
                    && decoded.Lookup.Status == status && decoded.Lookup.Nonce == query.Lookup.Nonce
                    && decoded.Grant() == null && receiver.Consume(sequence), "Lookup became executable or lost its identity.");
            });
        }
        foreach (ProjectileReflectionMessageKind value in Enum.GetValues(typeof(ProjectileReflectionMessageKind)))
        {
            ProjectileReflectionMessageKind kind = value;
            Check("message-authenticated-phase-route-" + kind, delegate {
                ProjectileReflectionParticipant from = kind == ProjectileReflectionMessageKind.Request
                    || kind == ProjectileReflectionMessageKind.Applied || kind == ProjectileReflectionMessageKind.LeaseQuery ? Client
                    : kind == ProjectileReflectionMessageKind.Released ? Old : Host;
                ProjectileReflectionParticipant to = kind == ProjectileReflectionMessageKind.Release ? Old
                    : kind == ProjectileReflectionMessageKind.Grant || kind == ProjectileReflectionMessageKind.Result
                        || kind == ProjectileReflectionMessageKind.Snapshot
                        || kind == ProjectileReflectionMessageKind.LeaseReply ? Client : Host;
                var sender = new ProjectileReflectionMessageDelivery(Route(from, to));
                var receiver = new ProjectileReflectionMessageDelivery(Route(to, from));
                ProjectileReflectionMessage message = Message(kind);
                ulong sequence;
                Require(sender.TryEnqueue(message, out sequence), "Legal phase was rejected.");
                sender.Flush(0, delegate(byte[] packet) {
                    byte[] ack, ignored;
                    Require(receiver.Receive(packet, from, out ack) && sender.Receive(ack, to, out ignored),
                        "Legal phase did not receive a storage ACK.");
                    return true;
                }, 1);
                ProjectileReflectionMessage decoded;
                Require(receiver.TryPeek(out sequence, out decoded) && decoded.Kind == kind
                    && receiver.Consume(sequence), "Legal phase did not reach inbox.");
                Require(!receiver.TryEnqueue(message, out sequence), "Reversed phase route was accepted.");
                byte[] payload = ProjectileReflectionMessageCodec.Encode(message);
                byte[] wrongDirection = ProjectileReflectionDeliveryWire.Encode(receiver.Route,
                    ProjectileReflectionDeliveryWire.Data, 1, ProjectileReflectionObservationCodec.Hash(payload), payload), rejected;
                Require(!sender.Receive(wrongDirection, to, out rejected) && rejected == null && sender.InboxCount == 0,
                    "Wire-authenticated but phase-ineligible message earned an ACK.");
            });
        }
        Check("message-route-rejects-forged-requester-holder-and-authority", delegate {
            ProjectileReflectionMessage request = Message(ProjectileReflectionMessageKind.Request);
            Require(!ProjectileReflectionMessageCodec.ValidRoute(request, Route(Old, Host)), "A peer submitted another player's request.");
            Require(!ProjectileReflectionMessageCodec.ValidRoute(Message(ProjectileReflectionMessageKind.Released), Route(Client, Host)),
                "Requester claimed to have stopped the old holder.");
            Require(!ProjectileReflectionMessageCodec.ValidRoute(Message(ProjectileReflectionMessageKind.Grant), Route(Old, Client)),
                "Old holder granted itself authority.");
            var wrongAuthority = new ProjectileReflectionDeliveryRoute(Session, Branch, Old.Incarnation, 7, Stream, Host, Client);
            Require(!ProjectileReflectionMessageCodec.ValidRoute(Message(ProjectileReflectionMessageKind.Grant), wrongAuthority),
                "Authority incarnation was not checked.");
        });
        Check("message-malformed-body-never-earns-storage-ack", delegate {
            var receiver = new ProjectileReflectionMessageDelivery(Route(Host, Client));
            byte[] body = { 1, 2, 3 }, ack;
            byte[] packet = ProjectileReflectionDeliveryWire.Encode(Route(Client, Host),
                ProjectileReflectionDeliveryWire.Data, 1, ProjectileReflectionObservationCodec.Hash(body), body);
            Require(!receiver.Receive(packet, Client, out ack) && ack == null && receiver.InboxCount == 0,
                "Malformed command was acknowledged or stored.");
        });
    }

    private static byte[] ThroughUdp(UdpClient sender, UdpClient receiver, byte[] packet)
    {
        var destination = (IPEndPoint)receiver.Client.LocalEndPoint;
        sender.Send(packet, packet.Length, destination);
        Require(receiver.Client.Poll(500000, SelectMode.SelectRead), "Loopback UDP datagram timed out.");
        IPEndPoint source = null;
        byte[] received = receiver.Receive(ref source);
        Require(source.Equals((IPEndPoint)sender.Client.LocalEndPoint), "Unexpected UDP endpoint.");
        udpDatagrams++;
        return received;
    }

    // Application dispatch remains a fixture. All six messages and transport states
    // below are the compiled product implementations, not a simulated codec.
    private sealed class Exchange
    {
        public float Now;
        public ProjectileReflectionMessage Send(ProjectileReflectionMessageDelivery sender,
            ProjectileReflectionMessageDelivery receiver, ProjectileReflectionMessage message, bool fault, bool udp)
        {
            ulong sequence;
            Require(sender.TryEnqueue(message, out sequence), "Phase enqueue failed.");
            int dropData = fault ? 2 : 0, dropAck = fault ? 2 : 0, consumed = 0;
            ProjectileReflectionMessage delivered = null;
            using (UdpClient a = udp ? new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)) : null)
            using (UdpClient b = udp ? new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)) : null)
            {
                for (int attempt = 0; attempt < 16 && (sender.OutboxCount != 0 || consumed == 0); attempt++)
                {
                    Now += 0.3f;
                    sender.Flush(Now, delegate(byte[] packet) {
                        if (dropData > 0) { dropData--; return true; }
                        byte[] ack, ignored;
                        byte[] input = udp ? ThroughUdp(a, b, packet) : packet;
                        Require(receiver.Receive(input, sender.Route.Local, out ack), "Valid phase was not stored.");
                        if (fault) Require(receiver.Receive(input, sender.Route.Local, out ack), "Duplicate storage failed.");
                        if (dropAck > 0) dropAck--;
                        else
                        {
                            byte[] ackInput = udp ? ThroughUdp(b, a, ack) : ack;
                            Require(sender.Receive(ackInput, receiver.Route.Local, out ignored), "Phase ACK failed.");
                        }
                        return true;
                    }, 16);
                    ulong delivery; ProjectileReflectionMessage pending;
                    while (receiver.TryPeek(out delivery, out pending))
                    {
                        delivered = pending;
                        Require(receiver.Consume(delivery), "Phase consume failed."); consumed++;
                    }
                }
            }
            Require(consumed == 1 && sender.OutboxCount == 0, "Phase was lost or delivered twice.");
            return delivered;
        }
    }

    private sealed class PhasePair
    {
        public readonly ProjectileReflectionMessageDelivery A, B;
        public PhasePair(ProjectileReflectionParticipant a, ProjectileReflectionParticipant b)
        {
            A = new ProjectileReflectionMessageDelivery(Route(a, b));
            B = new ProjectileReflectionMessageDelivery(Route(b, a));
        }
    }

    private static void Round(int faultyPhase, bool udp, bool failApplication)
    {
        PhasePair requester = new PhasePair(Client, Host), previous = new PhasePair(Host, Old);
        var exchange = new Exchange();
        var authority = new ProjectileReflectionHandoff(Lease, Old);
        var oldEnd = new ProjectileReflectionEndpoint(Lease, Old, Old);
        var newEnd = new ProjectileReflectionEndpoint(Lease, Old, Client);
        ProjectileReflectionRequest request = Request(Lease);
        Require(newEnd.Expect(request), "Pending local invocation was not retained.");
        ProjectileReflectionMessage message = exchange.Send(requester.A, requester.B,
            Message(ProjectileReflectionMessageKind.Request), faultyPhase == 1, udp);
        TransactionReceiveResult admission = authority.Receive(message.Request, requester.B.Route.Remote, exchange.Now, true);
        Require(admission.State == TxnState.Accepted && !newEnd.CanSimulate && oldEnd.CanSimulate,
            "Storage/admission ACK authorized execution.");
        message = exchange.Send(previous.A, previous.B, ProjectileReflectionMessageCodec.Create(
            ProjectileReflectionMessageKind.Release, request, Old, 0, 0, TxnState.Unknown, message.Invocation, null),
            faultyPhase == 2, udp);
        byte[] stopped = { 7, 8, 9 }; int captures = 0, calls = 0; uint stoppedHash;
        Require(oldEnd.TryRelease(message.Request, delegate {
            Require(!oldEnd.CanSimulate && !newEnd.CanSimulate, "Capture ran before old holder stopped.");
            captures++;
            return ProjectileReflectionObservationCodec.Hash(stopped);
        }, out stoppedHash), "Old holder could not release.");
        message = exchange.Send(previous.B, previous.A, ProjectileReflectionMessageCodec.Create(
            ProjectileReflectionMessageKind.Released, request, Old, stoppedHash, 0, TxnState.Unknown,
            message.Invocation, stopped), faultyPhase == 3, udp);
        ProjectileReflectionGrant grant;
        Require(authority.ConfirmReleased(message.Request, previous.A.Route.Remote, message.ReleasedStateHash, out grant),
            "Authenticated release failed.");
        message = exchange.Send(requester.B, requester.A, ProjectileReflectionMessageCodec.Create(
            ProjectileReflectionMessageKind.Grant, request, Old, stoppedHash, 0, TxnState.Unknown,
            message.Invocation, message.StateBytes), faultyPhase == 4, udp);
        byte[] result = { 10, 11, 12 };
        byte state = newEnd.Execute(message.Grant(), delegate {
            Require(!oldEnd.CanSimulate && newEnd.CanSimulate, "Native delegate had two simulators.");
            calls++;
            if (failApplication) throw new Exception("native-fixture-failure");
            return ProjectileReflectionObservationCodec.Hash(result);
        });
        Require(newEnd.Execute(message.Grant(), delegate { calls++; return 123; }) == state && calls == 1,
            "Repeated grant ran native delegate twice.");
        uint resultHash = newEnd.ExecutionResultHash;
        message = exchange.Send(requester.A, requester.B, ProjectileReflectionMessageCodec.Create(
            ProjectileReflectionMessageKind.Applied, request, Old, stoppedHash, resultHash, state,
            message.Invocation, failApplication ? null : result), faultyPhase == 5, udp);
        if (failApplication)
            Require(authority.ReportIndeterminate(message.Grant(), requester.B.Route.Remote), "Indeterminate report lost.");
        else
            Require(authority.ReportApplied(message.Grant(), requester.B.Route.Remote, message.ResultHash), "Applied report lost.");
        message = exchange.Send(requester.B, requester.A, ProjectileReflectionMessageCodec.Create(
            ProjectileReflectionMessageKind.Result, request, Old, stoppedHash, resultHash, state,
            message.Invocation, failApplication ? null : result), faultyPhase == 6, udp);
        Require(message.State == authority.StateOf(request) && message.ResultHash == authority.ResultHashOf(request),
            "Semantic final result disagreed with authority.");
        Require(captures == 1 && calls == 1 && !oldEnd.CanSimulate
            && newEnd.CanSimulate != failApplication, "End-to-end ownership or execution count changed.");
        Require(authority.Phase == (failApplication ? ProjectileReflectionPhase.Indeterminate : ProjectileReflectionPhase.Stable),
            "Authority phase did not settle.");
    }

    private static void RepeatedHandoff()
    {
        PhasePair requester = new PhasePair(Client, Host), previous = new PhasePair(Host, Old);
        var exchange = new Exchange();
        var authority = new ProjectileReflectionHandoff(Lease, Old);
        var oldEnd = new ProjectileReflectionEndpoint(Lease, Old, Old);
        var endpoint = new ProjectileReflectionEndpoint(Lease, Old, Client);
        ProjectileReflectionRequest first = null;
        ProjectileReflectionGrant firstGrant = null;
        int captures = 0, calls = 0, count = ReliableTransactionReceiver.RecentResults + 2;
        for (int i = 1; i <= count; i++)
        {
            ProjectileReflectionLease lease = authority.CurrentLease;
            byte[] invocation = Invocation(lease), stopped = BitConverter.GetBytes(i), result = BitConverter.GetBytes(i + count);
            var request = new ProjectileReflectionRequest(lease, Client, (ulong)i, (ulong)i,
                ProjectileReflectionObservationCodec.Hash(invocation));
            if (first == null) first = request;
            Require(endpoint.Expect(request), "Next invocation was not retained.");
            ProjectileReflectionMessage message = exchange.Send(requester.A, requester.B,
                ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Request, request,
                    Nobody, 0, 0, TxnState.Unknown, invocation, null), i % 6 == 0, false);
            Require(authority.Receive(message.Request, Client, exchange.Now, true).State == TxnState.Accepted,
                "Next transaction did not advance the authority stream.");
            ProjectileReflectionParticipant holder = authority.Holder;
            bool initialHolder = holder.Equals(Old);
            ProjectileReflectionMessageDelivery releaseSender = initialHolder ? previous.A : requester.B;
            ProjectileReflectionMessageDelivery releaseReceiver = initialHolder ? previous.B : requester.A;
            ProjectileReflectionEndpoint releasing = initialHolder ? oldEnd : endpoint;
            message = exchange.Send(releaseSender, releaseReceiver, ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Release, request, holder, 0, 0, TxnState.Unknown, invocation, null),
                i % 6 == 1, false);
            uint stoppedHash;
            Require(releasing.TryRelease(message.Request, delegate {
                Require(!oldEnd.CanSimulate && !endpoint.CanSimulate, "Repeated capture ran before release.");
                captures++;
                return ProjectileReflectionObservationCodec.Hash(stopped);
            }, out stoppedHash), "Current holder could not release the next lease.");
            message = exchange.Send(releaseReceiver, releaseSender, ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Released, request, holder, stoppedHash, 0,
                TxnState.Unknown, invocation, stopped), i % 6 == 2, false);
            ProjectileReflectionGrant grant;
            Require(authority.ConfirmReleased(message.Request, holder, message.ReleasedStateHash, out grant),
                "Repeated release did not advance the lease.");
            if (firstGrant == null) firstGrant = grant;
            message = exchange.Send(requester.B, requester.A, ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Grant, request, holder, stoppedHash, 0,
                TxnState.Unknown, invocation, stopped), i % 6 == 3, false);
            Require(endpoint.Execute(message.Grant(), delegate {
                Require(!oldEnd.CanSimulate && endpoint.CanSimulate, "Repeated grant had two simulators.");
                calls++;
                return ProjectileReflectionObservationCodec.Hash(result);
            }) == TxnState.Executed, "Repeated native delegate did not execute.");
            message = exchange.Send(requester.A, requester.B, ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Applied, request, holder, stoppedHash, endpoint.ExecutionResultHash,
                TxnState.Executed, invocation, result), i % 6 == 4, false);
            Require(authority.ReportApplied(message.Grant(), Client, message.ResultHash), "Repeated result was not committed.");
            message = exchange.Send(requester.B, requester.A, ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Result, request, holder, stoppedHash, endpoint.ExecutionResultHash,
                TxnState.Executed, invocation, result), i % 6 == 5, false);
            Require(message.State == authority.StateOf(request) && message.ResultHash == authority.ResultHashOf(request)
                && authority.CurrentLease.Equals(endpoint.CurrentLease), "Repeated result or lease diverged.");
        }
        ProjectileReflectionMessage retired = exchange.Send(requester.A, requester.B,
            ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Request, first,
                Nobody, 0, 0, TxnState.Unknown, Invocation(first.ExpectedLease), null), true, false);
        Require(authority.Receive(retired.Request, Client, exchange.Now, true).Outcome == ReceiveOutcome.CoveredNeedsBaseline
            && authority.Phase == ProjectileReflectionPhase.Stable, "Retired business identity was readmitted.");
        Require(endpoint.Execute(firstGrant, delegate { calls++; return 1; }) == TxnState.Unknown
            && calls == count && captures == count && endpoint.CanSimulate && !oldEnd.CanSimulate
            && authority.CurrentLease.Version == Lease.Version + (ulong)count,
            "Retired grant changed current simulation or repeated a native delegate.");
    }

    private static void HandoffDelivery()
    {
        Check("handoff-repeated-transactions-and-retired-business", RepeatedHandoff);
        Check("handoff-shared-route-preserves-projectile-identity", delegate {
            PhasePair pair = new PhasePair(Client, Host);
            var exchange = new Exchange();
            var other = new ProjectileReflectionLease(Session, Branch, Host.Incarnation, 7, 92, 1);
            var first = new ProjectileReflectionHandoff(Lease, Old);
            var second = new ProjectileReflectionHandoff(other, Old);
            foreach (ProjectileReflectionLease lease in new[] { Lease, other })
            {
                ProjectileReflectionMessage message = exchange.Send(pair.A, pair.B,
                    ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Request,
                        Request(lease), Nobody, 0, 0, TxnState.Unknown, Invocation(lease), null), true, false);
                Require(message.Request.ExpectedLease.Equals(lease), "Shared route changed projectile identity.");
                ProjectileReflectionHandoff target = lease.Equals(Lease) ? first : second;
                Require(target.Receive(message.Request, Client, exchange.Now, true).State == TxnState.Accepted,
                    "Independent projectile authority could not admit its request.");
            }
            Require(first.Phase == ProjectileReflectionPhase.AwaitingRelease
                && second.Phase == ProjectileReflectionPhase.AwaitingRelease,
                "Two projectiles on one route shared transaction state.");
        });
        Check("handoff-shared-route-cannot-authorize-another-projectile", delegate {
            var other = new ProjectileReflectionLease(Session, Branch, Host.Incarnation, 7, 92, 1);
            var authority = new ProjectileReflectionHandoff(Lease, Old);
            var endpoint = new ProjectileReflectionEndpoint(Lease, Old, Client);
            Require(endpoint.Expect(Request(Lease)), "Expected invocation was not retained.");
            PhasePair pair = new PhasePair(Host, Client);
            byte[] stopped = { 7, 8, 9 };
            ProjectileReflectionMessage message = new Exchange().Send(pair.A, pair.B,
                ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant,
                    Request(other), Old, ProjectileReflectionObservationCodec.Hash(stopped),
                    0, TxnState.Unknown, Invocation(other), stopped), true, false);
            TransactionReceiveResult rejected = authority.Receive(message.Request, Client, 0, true);
            Require(rejected.Outcome == ReceiveOutcome.RejectInvalid
                && rejected.Reason == "stale-reflection-namespace", "Foreign projectile request was not rejected.");
            Require(authority.Phase == ProjectileReflectionPhase.Stable,
                "Misrouted request changed another projectile's authority.");
            Require(!endpoint.TryBeginExecution(message.Grant()) && !endpoint.CanSimulate,
                "A valid grant on a shared route authorized the wrong native object.");
            Require(authority.Receive(Request(Lease), Client, 1, true).State == TxnState.Accepted,
                "Rejected foreign request poisoned the correct projectile stream.");
        });
        Check("handoff-six-encoded-phases", delegate { Round(0, false, false); });
        for (int phase = 1; phase <= 6; phase++)
        {
            int current = phase;
            Check("handoff-loss-duplicates-and-lost-ack-phase-" + phase, delegate { Round(current, false, false); });
        }
        Check("handoff-indeterminate-result-is-not-reexecution", delegate { Round(6, false, true); });
        for (int phase = 1; phase <= 6; phase++)
        {
            int current = phase;
            Check("handoff-real-loopback-udp-loss-phase-" + phase, delegate { Round(current, true, false); });
        }
        Check("handoff-rejection-keeps-old-native-authority", delegate {
            PhasePair p = new PhasePair(Client, Host); var exchange = new Exchange();
            var authority = new ProjectileReflectionHandoff(Lease, Old);
            var endpoint = new ProjectileReflectionEndpoint(Lease, Old, Client);
            ProjectileReflectionRequest request = Request(Lease);
            Require(endpoint.Expect(request), "Request was not retained.");
            ProjectileReflectionMessage message = exchange.Send(p.A, p.B, Message(ProjectileReflectionMessageKind.Request), true, false);
            Require(authority.Receive(message.Request, p.B.Route.Remote, exchange.Now, false).State == TxnState.Aborted,
                "Ineligible request was not rejected.");
            message = exchange.Send(p.B, p.A, ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Result,
                request, Nobody, 0, authority.ResultHashOf(request), TxnState.Aborted, message.Invocation, null), true, false);
            Require(endpoint.ObserveRejection(message.Request, message.State, message.ResultHash)
                && !endpoint.CanSimulate && authority.CanSimulate(Lease, Old), "Rejection changed native owner.");
        });
    }

    public static int Main()
    {
        Delivery();
        Messages();
        HandoffDelivery();
        Console.WriteLine("REFLECTION_DELIVERY_CHECKS=" + checks + " FAIL=" + failures
            + " UNITY=0 NATIVE_REFLECTION=0 PLUGIN_DISPATCH=0 UDP_DATAGRAMS=" + udpDatagrams);
        return failures == 0 && udpDatagrams > 0 ? 0 : 1;
    }
}
