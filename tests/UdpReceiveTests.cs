using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace UnityEngine
{
    public static class Time
    {
        public static float realtimeSinceStartup
        {
            get { throw new InvalidOperationException("The fixture must inject its clock."); }
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks;
        private static int failures;

        public static int Main()
        {
            Run("closed-and-empty-results", ClosedAndEmpty);
            Run("packet-lengths-and-held-buffer-ownership", HeldBuffers);
            Run("source-endpoints-and-stable-peer-handles", Endpoints);
            Run("send-offset-and-caller-buffer-ownership", SendOffsets);
            Run("dispose-and-rebind-do-not-reuse-peer-identity", Rebind);
            Console.WriteLine("UDP_RECEIVE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static void Run(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (Exception ex) { failures++; Console.WriteLine("FAIL " + name + ": " + ex); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static UdpTransport Bind()
        {
            UdpTransport transport = new UdpTransport();
            int port;
            SocketError error;
            string log;
            Require(transport.TryBind(0, 1, out port, out error, out log), "Loopback bind failed: " + log);
            transport.Clock = delegate { return 123.25d; };
            Require(transport.State == TransportState.Listening, "Listener state changed.");
            Require(transport.MaxDatagramBytes == 65507, "Maximum datagram contract changed.");
            return transport;
        }

        private static IPEndPoint Address(UdpTransport transport)
        {
            return new IPEndPoint(IPAddress.Loopback, ((IPEndPoint)transport.Client.Client.LocalEndPoint).Port);
        }

        private static ReceivedPacket Read(UdpTransport transport)
        {
            Stopwatch timeout = Stopwatch.StartNew();
            while (timeout.ElapsedMilliseconds < 3000)
            {
                ReceivedPacket packet;
                ReceiveResult result = transport.Receive(out packet);
                if (result == ReceiveResult.Packet) return packet;
                Require(result == ReceiveResult.Empty && packet == null, "Unexpected receive result: " + result);
                Thread.Sleep(1);
            }
            throw new TimeoutException("Loopback packet did not arrive.");
        }

        private static byte[] Payload(int length, int seed)
        {
            byte[] bytes = new byte[length];
            for (int i = 0; i < length; i++) bytes[i] = (byte)((i * 29 + seed) & 255);
            return bytes;
        }

        private static void Equal(byte[] actual, byte[] expected)
        {
            Require(actual.Length == expected.Length, "Payload buffer length differs.");
            for (int i = 0; i < actual.Length; i++)
                if (actual[i] != expected[i]) throw new InvalidOperationException("Payload differs at " + i);
        }

        private static void ClosedAndEmpty()
        {
            using (UdpTransport closed = new UdpTransport())
            {
                ReceivedPacket packet;
                Require(closed.Receive(out packet) == ReceiveResult.Fatal && packet == null, "Unbound result.");
                Require(closed.ReceivesRefusedClosed == 1 && closed.PhysicalReceives == 0, "Unbound counters.");
            }
            using (UdpTransport transport = Bind())
            {
                ReceivedPacket packet;
                for (int i = 0; i < 8; i++)
                    Require(transport.Receive(out packet) == ReceiveResult.Empty && packet == null, "Empty result.");
                Require(transport.PhysicalReceives == 0 && transport.DeferredDrains == 0 &&
                    transport.ReceivesRefusedClosed == 0 && transport.ReceivesConnectionReset == 0, "Empty counters.");
            }
        }

        private static void HeldBuffers()
        {
            using (UdpTransport transport = Bind())
            using (UdpClient source = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                List<ReceivedPacket> held = new List<ReceivedPacket>();
                List<byte[]> expected = new List<byte[]>();
                int[] lengths = { 1, 1200, 65507, 7, 1200, 63, 32768, 2 };
                for (int i = 0; i < 128; i++)
                {
                    byte[] bytes = Payload(lengths[i % lengths.Length], i + 1);
                    source.Send(bytes, bytes.Length, Address(transport));
                    ReceivedPacket packet = Read(transport);
                    Require(packet.count == bytes.Length && packet.Length == bytes.Length &&
                        packet.offset == 0, "Packet slice is not exact.");
                    Require(!packet.synthetic && packet.receivedAt == 123.25d &&
                        packet.connectionToken == 0 && packet.lane == 0, "Packet metadata changed.");
                    foreach (ReceivedPacket previous in held)
                        Require(!Object.ReferenceEquals(previous.buffer, packet.buffer), "Received buffer was reused.");
                    held.Add(packet);
                    expected.Add(bytes);
                }
                for (int i = 0; i < held.Count; i++) Equal(held[i].buffer, expected[i]);
                Require(transport.PhysicalReceives == held.Count && transport.DeferredDrains == 0 &&
                    transport.ReceivesConnectionReset == 0 && transport.ReceivesRefusedClosed == 0, "Physical counters.");
            }
        }

        private static void Endpoints()
        {
            using (UdpTransport transport = Bind())
            using (UdpClient first = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            using (UdpClient second = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                first.Send(new byte[] { 1 }, 1, Address(transport));
                ReceivedPacket a = Read(transport);
                second.Send(new byte[] { 2 }, 1, Address(transport));
                ReceivedPacket b = Read(transport);
                first.Send(new byte[] { 3 }, 1, Address(transport));
                ReceivedPacket c = Read(transport);
                Require(a.sender.Equals(first.Client.LocalEndPoint) && b.sender.Equals(second.Client.LocalEndPoint),
                    "Source endpoint was lost or overwritten.");
                Require(a.peer.IsValid && b.peer.IsValid && a.peer.Equals(c.peer) && !a.peer.Equals(b.peer),
                    "Peer identity does not track the source endpoint.");
                Require(a.peer.endpoint.Equals(a.sender) && b.peer.endpoint.Equals(b.sender), "Peer endpoint differs.");
                transport.Close(a.peer, DisconnectReason.LocalClose);
                first.Send(new byte[] { 4 }, 1, Address(transport));
                ReceivedPacket d = Read(transport);
                Require(!a.peer.Equals(d.peer) && transport.State == TransportState.Listening, "Peer close semantics.");
                Require(transport.PhysicalReceives == 4 && a.sender.Equals(first.Client.LocalEndPoint),
                    "Later receives changed earlier metadata.");
            }
        }

        private static void SendOffsets()
        {
            using (UdpTransport transport = Bind())
            using (UdpClient destination = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                destination.Client.ReceiveTimeout = 3000;
                PeerHandle peer = transport.HandleFor((IPEndPoint)destination.Client.LocalEndPoint);
                TransportSendPolicy policy = new TransportSendPolicy();
                byte[] bytes = { 80, 81, 1, 2, 3, 82 };
                Require(transport.TrySend(peer, policy, bytes, 2, 3) == SendResult.Sent, "Offset send failed.");
                for (int i = 0; i < bytes.Length; i++) bytes[i] = 99;
                IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                Equal(destination.Receive(ref from), new byte[] { 1, 2, 3 });
                Require(transport.TrySend(peer, policy, bytes, 0, 1) == SendResult.Sent, "Zero-offset send failed.");
                bytes[0] = 0;
                Equal(destination.Receive(ref from), new byte[] { 99 });
                Require(transport.TrySend(peer, policy, bytes, -1, 1) == SendResult.InvalidPacket, "Invalid send.");
                Require(transport.TrySend(default(PeerHandle), policy, bytes, 0, 1) == SendResult.NotConnected,
                    "Disconnected send.");
                Require(transport.SendsAttempted == 4 && transport.SendsSent == 2 &&
                    transport.SendsInvalidPackets == 1 && transport.SendsNotConnected == 1 &&
                    transport.SendsFailed == 0, "Send counters changed.");
            }
        }

        private static void Rebind()
        {
            using (UdpTransport transport = Bind())
            using (UdpClient source = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                source.Send(new byte[] { 7 }, 1, Address(transport));
                ReceivedPacket first = Read(transport);
                transport.Dispose();
                ReceivedPacket none;
                Require(transport.Receive(out none) == ReceiveResult.Fatal && none == null, "Disposed result.");
                Require(transport.State == TransportState.Closed && transport.ReceivesRefusedClosed == 1 &&
                    transport.PhysicalReceives == 1, "Disposed counters.");
                int port;
                SocketError error;
                string log;
                Require(transport.TryBind(0, 1, out port, out error, out log), "Rebind failed.");
                source.Send(new byte[] { 8 }, 1, Address(transport));
                ReceivedPacket second = Read(transport);
                Require(!first.peer.Equals(second.peer) && transport.PhysicalReceives == 2, "Rebind identity.");
                Equal(first.buffer, new byte[] { 7 });
            }
        }
    }
}
