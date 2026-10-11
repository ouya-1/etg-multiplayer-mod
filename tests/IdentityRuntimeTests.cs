using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using EtgMultiplayer;

public sealed partial class RuntimeSmokeTests
{
    private void TestStableParticipantIdentity()
    {
        Dictionary<FieldInfo, object> saved = new Dictionary<FieldInfo, object>();
        foreach (string name in new string[] { "udp", "manualPeer", "hosting", "sessionStarted", "mySlot" })
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
            saved[field] = field.GetValue(mod);
        }
        IDictionary connections = PickupMap("peers");
        IDictionary identities = PickupMap("participants");
        IDictionary players = PickupMap("remotePlayers");
        Hashtable oldConnections = new Hashtable(connections);
        Hashtable oldIdentities = new Hashtable(identities);
        Hashtable oldPlayers = new Hashtable(players);
        using (UdpClient transport = NewTestSocket())
        using (UdpClient original = NewTestSocket())
        using (UdpClient replacementEndpoint = NewTestSocket())
        using (UdpClient newcomer = NewTestSocket())
        {
            try
            {
                connections.Clear(); identities.Clear(); players.Clear();
                SetField(mod, "udp", transport);
                SetField(mod, "manualPeer", null);
                SetField(mod, "hosting", true);
                SetField(mod, "sessionStarted", true);
                Guid identity = new Guid("00000000-0000-0000-0000-000000000071");
                byte[] hello = Packet(0x09, 40);
                hello[6] = (byte)typeof(EtgMultiplayerPlugin).GetField("ProtocolRevision",
                    BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
                Put(hello, 8, identity.ToByteArray());
                Put(hello, 24, Guid.NewGuid().ToByteArray());
                SendThroughModSocket(original, hello);
                IPEndPoint oldEndpoint = (IPEndPoint)original.Client.LocalEndPoint;
                object participant = connections[oldEndpoint];
                Check(participant != null && ContainsPacket(ReadDatagrams(original), 0x03, 1),
                    "a stable identity can acquire a run slot through the real UDP handshake");
                SendThroughModSocket(replacementEndpoint, hello);
                Check(!connections.Contains((IPEndPoint)replacementEndpoint.Client.LocalEndPoint),
                    "a second live endpoint cannot take over an active participant");
                SetField(participant, "lastRx", 9f);
                Invoke("TickPeerMaintenance", 0f);
                Check(!connections.Contains(oldEndpoint) && identities.Contains(identity),
                    "disconnect removes transport state but reserves the run participant");
                byte[] newcomerHello = (byte[])hello.Clone();
                Put(newcomerHello, 8, new Guid("00000000-0000-0000-0000-000000000072").ToByteArray());
                SendThroughModSocket(newcomer, newcomerHello);
                Check(ContainsPacket(ReadDatagrams(newcomer), 0x03, 2),
                    "a different participant cannot inherit the disconnected player's slot");
                SendThroughModSocket(replacementEndpoint, hello);
                Check(connections[(IPEndPoint)replacementEndpoint.Client.LocalEndPoint] == participant
                    && ContainsPacket(ReadDatagrams(replacementEndpoint), 0x03, 1),
                    "the returning identity reuses its original slot and operation history on a new endpoint");
                byte[] invalid = (byte[])hello.Clone();
                invalid[6] = 1;
                int before = connections.Count;
                Invoke("HandlePacket", invalid, new IPEndPoint(IPAddress.Loopback, 59991));
                Check(connections.Count == before, "an incompatible protocol cannot join an active run");
            }
            finally
            {
                connections.Clear(); identities.Clear(); players.Clear();
                foreach (DictionaryEntry pair in oldConnections) connections[pair.Key] = pair.Value;
                foreach (DictionaryEntry pair in oldIdentities) identities[pair.Key] = pair.Value;
                foreach (DictionaryEntry pair in oldPlayers) players[pair.Key] = pair.Value;
                foreach (KeyValuePair<FieldInfo, object> pair in saved) pair.Key.SetValue(mod, pair.Value);
            }
        }
    }
}
