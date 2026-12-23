using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestFourPlayerSession()
    {
        FieldInfo endpointField = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("manualPeer", Hidden);
        object oldEndpoint = endpointField.GetValue(mod);
        FieldInfo transportField = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("udp", Hidden);
        object oldTransport = transportField.GetValue(mod);
        UdpClient testTransport = NewTestSocket();
        bool oldHosting = (bool)typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("hosting", Hidden).GetValue(mod);
        byte oldSlot = (byte)typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("mySlot", Hidden).GetValue(mod);
        IDictionary connections = (IDictionary)typeof(EtgMultiplayer.EtgMultiplayerPlugin)
            .GetField("peers", Hidden).GetValue(mod);
        Hashtable savedConnections = new Hashtable(connections);
        FieldInfo playersField = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("remotePlayers", Hidden);
        IDictionary players = playersField != null ? (IDictionary)playersField.GetValue(mod) : null;
        Hashtable savedPlayers = players != null ? new Hashtable(players) : null;
        Dictionary<FieldInfo, object> sessionFields = new Dictionary<FieldInfo, object>();
        foreach (string name in new string[] { "sessionStarted", "sessionEpoch", "hasRosterRevision",
            "lastRosterRevision", "lastRosterEpoch", "rosterRevision", "sinceLastRx" })
        {
            FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(name, Hidden);
            if (field != null) sessionFields[field] = field.GetValue(mod);
        }
        try
        {
            connections.Clear();
            if (players != null) players.Clear();
            SetField(mod, "manualPeer", null);
            SetField(mod, "udp", testTransport);
            SetField(mod, "hosting", true);
            SetField(mod, "mySlot", (byte)0);
            SetField(mod, "sessionStarted", false);
            SetField(mod, "sessionEpoch", 0u);
            TestHostRelay(connections, players);
            connections.Clear();
            if (players != null) players.Clear();
            SetField(mod, "manualPeer", oldEndpoint);
            SetField(mod, "hosting", false);
            SetField(mod, "mySlot", (byte)3);
            TestClientPlayerSlots((IPEndPoint)oldEndpoint, players);
            TestRosterEpochIsolation((IPEndPoint)oldEndpoint, players);
        }
        finally
        {
            connections.Clear();
            foreach (DictionaryEntry entry in savedConnections) connections.Add(entry.Key, entry.Value);
            if (players != null)
            {
                players.Clear();
                foreach (DictionaryEntry entry in savedPlayers) players.Add(entry.Key, entry.Value);
            }
            SetField(mod, "manualPeer", oldEndpoint);
            SetField(mod, "hosting", oldHosting);
            SetField(mod, "mySlot", oldSlot);
            SetField(mod, "udp", oldTransport);
            foreach (KeyValuePair<FieldInfo, object> field in sessionFields) field.Key.SetValue(mod, field.Value);
            testTransport.Close();
        }
    }

    private void TestHostRelay(IDictionary connections, IDictionary players)
    {
        using (UdpClient a = NewTestSocket())
        using (UdpClient b = NewTestSocket())
        using (UdpClient c = NewTestSocket())
        using (UdpClient extra = NewTestSocket())
        {
            SendThroughModSocket(a, Packet(0x02, 24));
            Check(ContainsPacket(ReadDatagrams(a), 0x03, 1), "first real UDP client receives slot 1");
            SendThroughModSocket(b, Packet(0x02, 24));
            Check(ContainsPacket(ReadDatagrams(b), 0x03, 2), "second real UDP client receives slot 2");
            SendThroughModSocket(c, Packet(0x02, 24));
            Check(ContainsPacket(ReadDatagrams(c), 0x03, 3), "third real UDP client receives slot 3");
            ReadDatagrams(a);
            ReadDatagrams(b);

            SendThroughModSocket(a, Packet(0x02, 24));
            Check(ContainsPacket(ReadDatagrams(a), 0x03, 1), "lost SLOT_ASSIGN is retried with the same slot");
            ReadDatagrams(b);
            ReadDatagrams(c);

            byte[] position = PlayerPacket(3, 11.25f, 19.5f);
            SendThroughModSocket(a, position);
            List<byte[]> toB = ReadDatagrams(b);
            List<byte[]> toC = ReadDatagrams(c);
            Check(ContainsPosition(toB, 1, 11.25f), "host relays client A position to client B");
            Check(ContainsPosition(toC, 1, 11.25f), "host relays client A position to client C");
            Check(!ContainsPacket(ReadDatagrams(a), 0x01, 1), "host does not echo a client's own position");
            Check(players != null && players.Contains(1)
                && ((Vector3)players[1].GetType().GetField("netPos").GetValue(players[1])).x == 11.25f,
                "host derives player ownership from the endpoint, not the claimed slot");

            byte[] identity = Packet(0x06, 24);
            identity[5] = 2;
            identity[6] = 3;
            SendThroughModSocket(b, identity);
            Check(ContainsPacket(ReadDatagrams(a), 0x06, 2)
                && ContainsPacket(ReadDatagrams(c), 0x06, 2),
                "host relays client character identity to both other clients");

            SendThroughModSocket(extra, Packet(0x02, 24));
            Check(ContainsPacket(ReadDatagrams(extra), 0x08, 0), "a fourth client receives a full-session rejection");
            Check(connections.Count == 3, "full-session rejection does not retain an unassigned extra connection");

            MethodInfo maintenance = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("TickPeerMaintenance", Hidden);
            Check(maintenance != null, "connection lifecycle maintenance is implemented");
            if (maintenance != null)
            {
                object expired = connections[(IPEndPoint)a.Client.LocalEndPoint];
                SetField(expired, "lastRx", 9f);
                maintenance.Invoke(mod, new object[] { 0f });
                Check(!connections.Contains((IPEndPoint)a.Client.LocalEndPoint)
                    && (players == null || !players.Contains(1)), "expired connection releases its player and slot");
                SendThroughModSocket(extra, Packet(0x02, 24));
                Check(ContainsPacket(ReadDatagrams(extra), 0x03, 1), "replacement client can reuse the released slot");
            }
        }
    }

    private void TestClientPlayerSlots(IPEndPoint host, IDictionary players)
    {
        Invoke("HandlePacket", PlayerPacket(0, 21f, 22f), host);
        Invoke("HandlePacket", PlayerPacket(1, 31f, 32f), host);
        Invoke("HandlePacket", PlayerPacket(2, 41f, 42f), host);
        Check(players != null && players.Count == 3, "one host endpoint produces three distinct logical remote players");
        if (players == null) return;
        Check(((Vector3)players[0].GetType().GetField("netPos").GetValue(players[0])).x == 21f,
            "relayed client coordinates do not overwrite the host position");
        Invoke("HandlePacket", PlayerPacket(3, 99f, 99f), host);
        Check(!players.Contains(3), "a client never creates a ghost for its own assigned slot");

        byte[] roster = RosterPacket(13, uint.MaxValue / 2, 0);
        Invoke("HandlePacket", roster, host);
        Check(!players.Contains(1) && players.Contains(0) && players.Contains(2),
            "authoritative roster removes a disconnected remote player");
    }

    private static byte[] RosterPacket(byte mask, uint revision, uint epoch)
    {
        byte[] packet = Packet(0x07, 24);
        packet[6] = mask;
        packet[7] = (byte)typeof(EtgMultiplayer.EtgMultiplayerPlugin)
            .GetField("ProtocolRevision", PickupStatic).GetRawConstantValue();
        Put(packet, 8, BitConverter.GetBytes(revision));
        Put(packet, 12, BitConverter.GetBytes(epoch));
        return packet;
    }

    private void TestRosterEpochIsolation(IPEndPoint host, IDictionary players)
    {
        SetField(mod, "hasRosterRevision", false);
        Invoke("HandlePacket", RosterPacket(15, 4000, 0), host);
        SetField(mod, "sessionStarted", true);
        SetField(mod, "sessionEpoch", 71u);
        Invoke("HandlePacket", RosterPacket(13, 2, 71), host);
        Check((uint)GetModField("lastRosterRevision") == 2 && players.Contains(2) && !players.Contains(1),
            "a new run accepts a low roster revision without a transport timeout or slot reset");
        Invoke("HandlePacket", RosterPacket(11, 4001, 0), host);
        Check((uint)GetModField("lastRosterRevision") == 2 && players.Contains(2) && !players.Contains(1),
            "a late lobby roster cannot replace the accepted run roster");

        SetField(mod, "hasRosterRevision", false);
        Invoke("HandlePacket", RosterPacket(15, 4000, 71), host);
        SetField(mod, "sessionEpoch", 72u);
        Invoke("HandlePacket", RosterPacket(13, 1, 72), host);
        Check((uint)GetModField("lastRosterRevision") == 1 && players.Contains(2) && !players.Contains(1)
            && (byte)GetModField("mySlot") == 3,
            "host continuation accepts a restarted host's low roster revision while retaining the client slot");
        SetField(mod, "sinceLastRx", 3f);
        Invoke("HandlePacket", RosterPacket(11, 4001, 71), host);
        Check((uint)GetModField("lastRosterRevision") == 1 && players.Contains(2) && !players.Contains(1)
            && (float)GetModField("sinceLastRx") == 3f,
            "a crashed host's high-revision roster cannot roll back the new epoch");

        SetField(mod, "hasRosterRevision", false);
        Invoke("HandlePacket", RosterPacket(13, 1, 72), host);
        SetField(mod, "sinceLastRx", 3f);
        Invoke("HandlePacket", RosterPacket(9, 9000, 73), host);
        Check((uint)GetModField("lastRosterRevision") == 1 && players.Contains(2)
            && (float)GetModField("sinceLastRx") == 3f,
            "a future roster cannot establish an epoch before its floor descriptor");
        SetField(mod, "hasRosterRevision", false);
        Invoke("HandlePacket", RosterPacket(13, 1, 72), host);
        Invoke("HandlePacket", RosterPacket(9, 9000, 72), new IPEndPoint(IPAddress.Loopback, host.Port + 1));
        Check((uint)GetModField("lastRosterRevision") == 1 && players.Contains(2),
            "a roster from a different endpoint cannot mutate the current party");

        Invoke("HandlePacket", RosterPacket(14, 9000, 72), host);
        Check((uint)GetModField("lastRosterRevision") == 1 && players.Contains(2),
            "a roster missing the host cannot poison the revision cache");
        SetField(mod, "hasRosterRevision", false);
        Invoke("HandlePacket", RosterPacket(13, 1, 72), host);
        Invoke("HandlePacket", RosterPacket(31, 9000, 72), host);
        Check((uint)GetModField("lastRosterRevision") == 1 && players.Contains(2) && !players.Contains(1),
            "out-of-range roster slots are rejected before caching their revision");

        SetField(mod, "hasRosterRevision", false);
        Invoke("HandlePacket", RosterPacket(15, uint.MaxValue, 72), host);
        Invoke("HandlePacket", RosterPacket(13, 0, 72), host);
        Invoke("HandlePacket", RosterPacket(11, uint.MaxValue, 72), host);
        Check((uint)GetModField("lastRosterRevision") == 0 && players.Contains(2) && !players.Contains(1),
            "within one epoch roster revisions can wrap and still reject older packets");
        byte[] invalid = RosterPacket(15, 2, 72);
        invalid[7] ^= 1;
        Check(!IsComplete(invalid), "rosters require the exact protocol revision");
        invalid = new byte[25];
        Array.Copy(RosterPacket(15, 2, 72), invalid, 24);
        Check(!IsComplete(invalid), "rosters reject trailing bytes instead of accepting another wire layout");

        using (UdpClient observer = NewTestSocket())
        {
            IDictionary connections = (IDictionary)GetModField("peers");
            Hashtable oldConnections = new Hashtable(connections);
            object oldEndpoint = GetModField("manualPeer");
            bool oldHosting = (bool)GetModField("hosting");
            try
            {
                connections.Clear();
                object peer = Activator.CreateInstance(typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                    .GetNestedType("Peer", BindingFlags.NonPublic));
                SetField(peer, "assignedSlot", 1);
                connections[observer.Client.LocalEndPoint] = peer;
                SetField(mod, "manualPeer", null);
                SetField(mod, "hosting", true);
                Invoke("BroadcastRoster");
                List<byte[]> packets = ReadDatagrams(observer);
                byte[] sent = packets.Find(delegate(byte[] packet) { return packet[4] == 0x07; });
                Check(sent != null && IsComplete(sent) && BitConverter.ToUInt32(sent, 12) == 72,
                    "the host broadcasts the active epoch in its actual UDP roster");
                SetField(mod, "sessionStarted", false);
                Invoke("BroadcastRoster");
                packets = ReadDatagrams(observer);
                sent = packets.Find(delegate(byte[] packet) { return packet[4] == 0x07; });
                Check(sent != null && IsComplete(sent) && BitConverter.ToUInt32(sent, 12) == 0,
                    "lobby rosters use epoch zero even when an old run epoch remains in memory");
            }
            finally
            {
                connections.Clear();
                foreach (DictionaryEntry entry in oldConnections) connections.Add(entry.Key, entry.Value);
                SetField(mod, "manualPeer", oldEndpoint);
                SetField(mod, "hosting", oldHosting);
            }
        }
    }

    private void TestConnectTargetParsing()
    {
        MethodInfo parse = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("ParseConnectTarget",
            BindingFlags.Static | BindingFlags.NonPublic);
        Check(parse != null, "panel connect target parser exists");
        if (parse == null) return;
        object[] call = new object[] { "127.0.0.1", 7777, null };
        Check((bool)parse.Invoke(null, call)
            && ((IPEndPoint)call[2]).Port == 7777
            && ((IPEndPoint)call[2]).Address.ToString() == "127.0.0.1",
            "connect targets default to the configured port");
        call = new object[] { " 127.0.0.1:7780 ", 7777, null };
        Check((bool)parse.Invoke(null, call) && ((IPEndPoint)call[2]).Port == 7780,
            "connect targets accept an explicit ip:port");
        call = new object[] { "::1", 7777, null };
        Check((bool)parse.Invoke(null, call) && ((IPEndPoint)call[2]).Port == 7777,
            "bare IPv6 literals keep their colons");
        call = new object[] { "127.0.0.1:0", 7777, null };
        Check(!(bool)parse.Invoke(null, call), "port zero is rejected");
        call = new object[] { "127.0.0.1:99999", 7777, null };
        Check(!(bool)parse.Invoke(null, call), "out-of-range ports are rejected");
        call = new object[] { "not-an-ip", 7777, null };
        Check(!(bool)parse.Invoke(null, call), "invalid hosts are rejected");
        call = new object[] { "", 7777, null };
        Check(!(bool)parse.Invoke(null, call), "empty targets are rejected");
    }

    private void TestSessionControlReplay()
    {
        if (GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null)
        {
            Check(false, "session replay checks require a ready player");
            return;
        }
        string[] names = new string[] { "sessionStarted", "myFloor", "lastFollowedFloor", "followLoadTimer",
            "startLoadTimer", "pendingStartSeen", "sessionSeedCache", "sessionEpoch" };
        Dictionary<FieldInfo, object> saved = new Dictionary<FieldInfo, object>();
        for (int i = 0; i < names.Length; i++)
        {
            FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(names[i], Hidden);
            if (field != null) saved[field] = field.GetValue(mod);
        }
        object host = HostPeer();
        try
        {
            SetField(mod, "sessionStarted", false);
            SetField(mod, "myFloor", 0);
            SetField(mod, "lastFollowedFloor", 0);
            SetField(mod, "followLoadTimer", -1f);
            byte[] start = SessionPacket(0x04, 123456, 1, 17);
            Receive(start);
            SetField(mod, "followLoadTimer", 0.25f);
            SetField(host, "hasPos", true);
            Receive(start);
            float timer = (float)typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                .GetField("followLoadTimer", Hidden).GetValue(mod);
            Check(timer == 0.25f, "duplicate SESSION_START does not restart the client's load countdown");
            Check((bool)host.GetType().GetField("hasPos").GetValue(host),
                "duplicate SESSION_START does not discard fresh host coordinates");

            Receive(SessionPacket(0x05, 123456 + 7919, 2, 17));
            SetField(mod, "followLoadTimer", 0.25f);
            Receive(start);
            int floor = (int)typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("myFloor", Hidden).GetValue(mod);
            Check(floor == 2, "delayed first-floor start cannot roll back a newer floor");
            Receive(SessionPacket(0x04, 987654, 1, 18));
            floor = (int)typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("myFloor", Hidden).GetValue(mod);
            Check(floor == 1, "a new session epoch can start a fresh first floor");
        }
        finally
        {
            foreach (KeyValuePair<FieldInfo, object> entry in saved) entry.Key.SetValue(mod, entry.Value);
            if (host != null) SetField(host, "hasPos", false);
        }
    }

    private static byte[] SessionPacket(byte type, int seed, int floor, uint epoch)
    {
        byte[] packet = Packet(type, 24);
        Put(packet, 8, BitConverter.GetBytes(seed));
        Put(packet, 12, BitConverter.GetBytes(floor));
        Put(packet, 16, BitConverter.GetBytes(epoch));
        return packet;
    }

    private static UdpClient NewTestSocket()
    {
        return new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
    }

    private void SendThroughModSocket(UdpClient client, byte[] packet)
    {
        UdpClient transport = (UdpClient)typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("udp", Hidden).GetValue(mod);
        IPEndPoint bound = (IPEndPoint)transport.Client.LocalEndPoint;
        client.Send(packet, packet.Length, new IPEndPoint(IPAddress.Loopback, bound.Port));
        if (!transport.Client.Poll(500000, SelectMode.SelectRead))
            throw new Exception("The real UDP test datagram did not reach the plugin.");
        Invoke("PumpReceive");
    }

    private static List<byte[]> ReadDatagrams(UdpClient socket)
    {
        List<byte[]> packets = new List<byte[]>();
        if (!socket.Client.Poll(100000, SelectMode.SelectRead)) return packets;
        while (socket.Available > 0)
        {
            IPEndPoint from = null;
            packets.Add(socket.Receive(ref from));
        }
        return packets;
    }

    private static bool ContainsPacket(List<byte[]> packets, byte type, byte slot)
    {
        for (int i = 0; i < packets.Count; i++)
            if (packets[i].Length >= 8 && packets[i][4] == type && packets[i][5] == slot) return true;
        return false;
    }

    private static bool ContainsPosition(List<byte[]> packets, byte slot, float x)
    {
        for (int i = 0; i < packets.Count; i++)
            if (packets[i].Length >= 24 && packets[i][4] == 0x01 && packets[i][5] == slot
                && BitConverter.ToSingle(packets[i], 8) == x) return true;
        return false;
    }

    // Protocol 17: PLAYER_STATE carries a 4-byte monotonic pose sequence at
    // [24..27].  The fixture keeps a per-slot counter so successive packets
    // look like a live source and never trip the stale-sequence guard.
    private static readonly System.Collections.Generic.Dictionary<byte, uint> playerPacketSeq =
        new System.Collections.Generic.Dictionary<byte, uint>();

    private static byte[] PlayerPacket(byte slot, float x, float y)
    {
        byte[] packet = Packet(0x01, 28);
        packet[5] = slot;
        Put(packet, 8, BitConverter.GetBytes(x));
        Put(packet, 12, BitConverter.GetBytes(y));
        Put(packet, 16, BitConverter.GetBytes(y + 0.5f));
        Put(packet, 22, BitConverter.GetBytes((ushort)1));
        uint seq;
        if (!playerPacketSeq.TryGetValue(slot, out seq)) seq = 100;
        playerPacketSeq[slot] = seq + 1;
        Put(packet, 24, BitConverter.GetBytes(seq));
        return packet;
    }
}
