#requires -Version 7.2
# Keep the adapter and receive pool intact. Substitute the socket so runtime-specific
# endpoint creation and kernel traffic do not count towards adapter allocations.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src/Networking'
$transport = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerTransport.cs')
$udp = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerUdpTransport.cs')
$protocol = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerProtocol.cs')
if ($protocol -notmatch 'public const int DatagramBudget = (\d+);') { throw 'Missing wire budget' }
$budget = $Matches[1]
$fixture = @'
using System;
using System.Net;
using System.Net.Sockets;
namespace UnityEngine { static class Time { public static float realtimeSinceStartup; } }
namespace EtgMultiplayer
{
    static class WireProtocol { public const int DatagramBudget = BUDGET; }
    sealed class UdpClient
    {
        public UdpClient(int port) { }
        public UdpClient Client { get { return this; } }
        public int ReceiveBufferSize, SendBufferSize, Available;
        public IPEndPoint LocalEndPoint, Source;
        public byte Value;
        public int ReceiveFrom(byte[] buffer, ref EndPoint from)
        {
            if (from.AddressFamily != AddressFamily.InterNetwork) throw new Exception("expected IPv4 template");
            from = Source;
            buffer[0] = Value;
            return Available;
        }
        public void Send(byte[] data, int count, IPEndPoint target) { throw new Exception("unexpected send"); }
        public void Close() { }
    }
    public static class UdpReceiveTest
    {
        static ReceivedPacket Read(UdpTransport udp, IPEndPoint source, byte value)
        {
            udp.Client.Source = source;
            udp.Client.Value = value;
            ReceivedPacket packet;
            if (udp.Receive(out packet) != ReceiveResult.Packet || packet.count != 64 || packet.buffer[0] != value
                || !packet.sender.Equals(source) || !packet.peer.endpoint.Equals(source)) throw new Exception("wrong datagram");
            return packet;
        }
        public static void Run()
        {
            using (var udp = new UdpTransport())
            {
                int port;
                SocketError error;
                string log;
                if (!udp.TryBind(0, 1, out port, out error, out log)) throw new Exception(log);
                ReceivedPacket empty;
                if (udp.Receive(out empty) != ReceiveResult.Empty || empty != null) throw new Exception("empty receive");
                udp.Client.Available = 64;
                var a = new IPEndPoint(IPAddress.Loopback, 7777);
                var b = new IPEndPoint(IPAddress.Loopback, 7778);
                var held = Read(udp, a, 11);
                var second = Read(udp, b, 22);
                if (held.peer.id == second.peer.id) throw new Exception("mixed peers");
                second.Release();
                var samePeer = Read(udp, new IPEndPoint(a.Address, a.Port), 33);
                if (held.peer.id != samePeer.peer.id) throw new Exception("same source received a new handle");
                samePeer.Release();
                const int count = 16384;
                for (int i = 0; i < count; i++) Read(udp, a, 33).Release();
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < count; i++) Read(udp, (i & 1) == 0 ? a : b, 44).Release();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                Console.WriteLine("UDP adapter: {0} packets, {1} bytes", count, bytes);
                if (held.buffer[0] != 11 || !held.sender.Equals(a) || held.peer.id != udp.HandleFor(a).id
                    || udp.PhysicalReceives != 3 + 2 * count) throw new Exception("retained packet or receive count changed");
                held.Release();
                if (bytes != 0) throw new Exception("steady receive allocated");
            }
        }
    }
}
'@
$units = foreach ($unit in $transport,$udp) { $unit.Substring($unit.IndexOf('namespace EtgMultiplayer')) }
Add-Type -TypeDefinition ((@('using System.Collections.Generic; using UnityEngine;', $fixture.Replace('BUDGET',$budget)) + $units) -join [Environment]::NewLine) -CompilerOptions '/langversion:5','/nowarn:0649,0414','/optimize+'
[EtgMultiplayer.UdpReceiveTest]::Run()
