// Offline checks of the shipped helper's actual classifier and receive/drain logic.
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

internal static class PolicyRelayChecks
{
    private static Type relayType;
    private static int checks;
    private static object Call(object target, string method, params object[] args)
    {
        return relayType.GetMethod(method, BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    }
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        checks++; Console.WriteLine("PASS " + name);
    }
    private static void Reject(Action test, string name)
    {
        bool rejected = false;
        try { test(); } catch (TargetInvocationException e) { rejected = e.InnerException is System.IO.InvalidDataException; }
        Check(rejected, name);
    }
    private static byte[] Packet(byte type)
    {
        return new byte[] { 69, 84, 71, 77, type, 0, 0, 0 };
    }
    private static byte[] Finish(int lane, params byte[][] packets)
    {
        byte[] b = new byte[50]; b[0] = 4; b[1] = (byte)lane;
        int length = 0;
        using (HashAlgorithm hash = SHA256.Create())
        {
            foreach (byte[] packet in packets) { hash.TransformBlock(packet, 0, packet.Length, packet, 0); length += packet.Length; }
            hash.TransformFinalBlock(new byte[0], 0, 0); Buffer.BlockCopy(hash.Hash, 0, b, 18, 32);
        }
        Buffer.BlockCopy(BitConverter.GetBytes((long)packets.Length), 0, b, 2, 8);
        Buffer.BlockCopy(BitConverter.GetBytes((long)length), 0, b, 10, 8);
        return b;
    }
    private static object Create(string root, string name)
    {
        string dir = Path.Combine(root, name); Directory.CreateDirectory(dir);
        return Activator.CreateInstance(relayType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { dir }, null);
    }
    private static void Policy(byte type, string channel, string delivery)
    {
        object p = Call(null, "Policy", Packet(type));
        Check(p.GetType().GetField("Channel").GetValue(p).ToString() == channel
            && p.GetType().GetField("Delivery").GetValue(p).ToString() == delivery, "opcode " + type.ToString("X2") + " real policy");
    }
    public static int Main(string[] args)
    {
        try
        {
            relayType = Assembly.LoadFrom(args[0]).GetType("EtgMultiplayer.SteamPair.PolicyGameRelay", true);
            Policy(0x01, "State", "UnreliableNoDelay");
            Policy(0x02, "Control", "UnreliableNoDelay");
            Policy(0x03, "Control", "ReliableNoNagle");
            Policy(0xAE, "Control", "ReliableNoNagle");
            Policy(0x0E, "Bulk", "Reliable");
            Policy(0xFE, "State", "UnreliableNoDelay");
            Reject(delegate { Call(null, "Policy", Packet(0xFF)); }, "unknown opcode rejected");
            byte[] oversized = new byte[1201]; Buffer.BlockCopy(Packet(1), 0, oversized, 0, 8);
            Reject(delegate { Call(null, "Policy", oversized); }, "oversize raw game rejected");
            byte[] envelope = new byte[44]; Buffer.BlockCopy(Packet(15), 0, envelope, 0, 8);
            Buffer.BlockCopy(Packet(3), 0, envelope, 36, 8); envelope[32] = 8;
            object nested = Call(null, "Policy", envelope);
            Check(nested.GetType().GetField("Channel").GetValue(nested).ToString() == "Control", "inner opcode selects lane");
            envelope[32] = 9;
            Reject(delegate { Call(null, "Policy", envelope); }, "bad envelope size rejected");
            using (IDisposable r = (IDisposable)Create(args[1], "ordered"))
            {
                byte[] data = Packet(3); Call(r, "Receive", data, 1);
                Call(r, "ReceiveControl", Finish(1, data), 1);
                Check(true, "reliable lane count/bytes/hash accepted");
                Reject(delegate { Call(r, "Receive", data, 1); }, "reliable message after EOF rejected");
                Reject(delegate { Call(r, "ReceiveControl", Finish(1, data), 1); }, "duplicate EOF rejected");
            }
            using (IDisposable r = (IDisposable)Create(args[1], "bad"))
            {
                Reject(delegate { Call(r, "Receive", Packet(3), 2); }, "wrong lane rejected");
                byte[] proof = Finish(1, Packet(3));
                Reject(delegate { Call(r, "ReceiveControl", proof, 1); }, "missing reliable payload fails drain");
            }
            using (IDisposable r = (IDisposable)Create(args[1], "state"))
            {
                Call(r, "Receive", Packet(1), 0);
                Call(r, "ReceiveControl", Finish(0), 0);
                Call(r, "Receive", Packet(1), 0);
                Check(true, "late unreliable state is not a reliable FIFO failure");
                Call(r, "ReceiveControl", new byte[] { 5 }, 2);
                bool drained = (bool)relayType.GetProperty("Drained", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r, null);
                Check(!drained, "ack alone never proves complete drain");
            }
            Console.WriteLine("POLICY_RELAY_CHECKS " + checks + " PASS launchedSteam=False launchedGame=False");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
