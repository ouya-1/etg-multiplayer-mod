using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private const BindingFlags PickupStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags PickupAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static object PickupStaticCall(string name, params object[] args)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod(name, PickupStatic);
        ParameterInfo[] parameters = method.GetParameters();
        int supplied = args.Length;
        if (supplied < parameters.Length)
        {
            Array.Resize(ref args, parameters.Length);
            for (int i = supplied; i < parameters.Length; ++i) args[i] = Type.Missing;
        }
        return method.Invoke(null, args);
    }

    private static bool IsComplete(byte[] packet)
    {
        return (bool)PickupStaticCall("IsCompletePacket", packet);
    }

    private static object MakePickupState(int pickupId)
    {
        Type type = typeof(EtgMultiplayerPlugin).GetNestedType("PickupState", BindingFlags.NonPublic);
        object state = Activator.CreateInstance(type, true);
        type.GetField("pickupId").SetValue(state, pickupId);
        type.GetField("kind").SetValue(state, (byte)1);
        type.GetField("flags").SetValue(state, (byte)1);
        type.GetField("ammo").SetValue(state, 17);
        type.GetField("clip").SetValue(state, 2);
        return state;
    }

    private static byte[] PickupMessage(byte type, int id, object state, Guid winner, byte slot)
    {
        return (byte[])PickupStaticCall("BuildPickupMessage", type, id, state,
            new Vector2(11.5f, 22.25f), winner, slot);
    }

    private static object MakeNetPickup(int netId, object state)
    {
        Type type = typeof(EtgMultiplayerPlugin).GetNestedType("NetPickup", BindingFlags.NonPublic);
        object entry = Activator.CreateInstance(type, true);
        type.GetField("netId").SetValue(entry, netId);
        type.GetField("state").SetValue(entry, state);
        type.GetField("pickupObjectId").SetValue(entry, state.GetType().GetField("pickupId").GetValue(state));
        return entry;
    }

    private static object MakeConnection(IPEndPoint endpoint, int assignedSlot, Guid identity)
    {
        Type type = typeof(EtgMultiplayerPlugin).GetNestedType("Peer", BindingFlags.NonPublic);
        object peer = Activator.CreateInstance(type, true);
        type.GetField("ep").SetValue(peer, endpoint);
        type.GetField("assignedSlot").SetValue(peer, assignedSlot);
        type.GetField("participantId").SetValue(peer, identity);
        return peer;
    }

    private IDictionary PickupMap(string name)
    {
        return (IDictionary)typeof(EtgMultiplayerPlugin).GetField(name, PickupAny).GetValue(mod);
    }

    private void TestPickupProtocol()
    {
        Dictionary<FieldInfo, object> saved = new Dictionary<FieldInfo, object>();
        foreach (string name in new string[] { "udp", "manualPeer", "hosting", "sessionStarted",
            "sessionEpoch", "hostFloorCounter", "myFloor", "mySlot", "participantId" })
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, PickupAny);
            saved[field] = field.GetValue(mod);
        }
        IDictionary connections = PickupMap("peers");
        IDictionary identities = PickupMap("participants");
        Hashtable savedConnections = new Hashtable(connections);
        Hashtable savedIdentities = new Hashtable(identities);
        using (UdpClient transport = NewTestSocket())
        using (UdpClient client = NewTestSocket())
        {
            try
            {
                Guid winner = new Guid("00000000-0000-0000-0000-000000000002");
                Guid observer = new Guid("00000000-0000-0000-0000-000000000003");
                IPEndPoint endpoint = (IPEndPoint)client.Client.LocalEndPoint;
                SetField(mod, "udp", transport);
                SetField(mod, "manualPeer", null);
                SetField(mod, "hosting", true);
                SetField(mod, "sessionStarted", true);
                SetField(mod, "sessionEpoch", 123u);
                SetField(mod, "hostFloorCounter", 2);
                SetField(mod, "participantId", observer);
                Invoke("ResetPickupSession");
                connections.Clear();
                identities.Clear();
                object peer = MakeConnection(endpoint, 2, winner);
                connections[endpoint] = peer;
                identities[winner] = peer;
                object state = MakePickupState(38);
                byte[] spawn = PickupMessage(0x51, 77, state, Guid.Empty, 0);

                foreach (byte type in new byte[] { 0x50, 0x51, 0x53 })
                {
                    byte[] complete = PickupMessage(type, 77, state, winner, 2);
                    byte[] truncated = new byte[complete.Length - 1];
                    Array.Copy(complete, truncated, truncated.Length);
                    Check(IsComplete(complete) && !IsComplete(truncated),
                        "equipment state message " + type + " enforces its exact encoded length");
                }
                foreach (byte type in new byte[] { 0x52, 0x55, 0x56, 0x57, 0x58, 0x59 })
                    Check(IsComplete(Packet(type, 24)) && !IsComplete(Packet(type, 23)),
                        "equipment control message " + type + " rejects a truncated request");
                Check(BitConverter.ToInt32(spawn, 8) == 77
                    && BitConverter.ToSingle(spawn, 12) == 11.5f
                    && BitConverter.ToSingle(spawn, 16) == 22.25f
                    && BitConverter.ToUInt16(spawn, 40) == 38,
                    "equipment wire state round-trips identity, position and pickup id");
                object decoded = PickupStaticCall("DecodePickupState", spawn, 40, spawn.Length - 40);
                Check(decoded != null && (int)decoded.GetType().GetField("ammo").GetValue(decoded) == 17
                    && (int)decoded.GetType().GetField("clip").GetValue(decoded) == 2,
                    "native ammunition and clip counts survive the bounded state codec");
                byte[] nan = (byte[])spawn.Clone();
                Put(nan, 52, BitConverter.GetBytes(float.NaN));
                Check(PickupStaticCall("DecodePickupState", nan, 40, nan.Length - 40) == null,
                    "non-finite item cooldowns are rejected before any native mutation");
                byte[] negative = (byte[])spawn.Clone();
                Put(negative, 44, BitConverter.GetBytes(-1));
                Check(PickupStaticCall("DecodePickupState", negative, 40, negative.Length - 40) == null,
                    "negative item ammunition is rejected");
                byte[] excessive = (byte[])spawn.Clone();
                Put(excessive, 20, BitConverter.GetBytes((ushort)901));
                Check(!IsComplete(excessive), "oversized equipment state is rejected at the datagram gate");
                IList extras = (IList)state.GetType().GetField("extra").GetValue(state);
                extras.Add(3); extras.Add(0.25f); extras.Add(true); extras.Add("native-state");
                byte[] primitive = PickupMessage(0x51, 78, state, Guid.Empty, 0);
                object decodedPrimitive = PickupStaticCall("DecodePickupState", primitive, 40, primitive.Length - 40);
                IList decodedExtras = (IList)decodedPrimitive.GetType().GetField("extra").GetValue(decodedPrimitive);
                Check(decodedExtras.Count == 4 && (int)decodedExtras[0] == 3
                    && (float)decodedExtras[1] == 0.25f && (bool)decodedExtras[2]
                    && (string)decodedExtras[3] == "native-state",
                    "native saved-state primitives retain their exact CLR primitive types");
                byte[] unknownTag = (byte[])primitive.Clone();
                unknownTag[70] = 255;
                Check(PickupStaticCall("DecodePickupState", unknownTag, 40, unknownTag.Length - 40) == null,
                    "unknown saved-state type tags never reach the native deserializer");
                extras.Clear();

                IDictionary byId = PickupMap("netPickupsById");
                object entry = MakeNetPickup(300, state);
                byId[300] = entry;
                Invoke("CommitHostPickup", entry, (byte)2);
                List<byte[]> received = ReadDatagrams(client);
                Check(received.Count > 0 && received[0][4] == 0x0F
                    && BitConverter.ToUInt16(received[0], 6) == 0 && IsComplete(received[0]),
                    "pickup outcomes travel in a validated run-scoped envelope over real UDP");
                IDictionary outcomes = PickupMap("pickupOutcomes");
                object outcome = outcomes[300];
                byte[] result = (byte[])outcome.GetType().GetField("packet").GetValue(outcome);
                Check(!byId.Contains(300) && (Guid)outcome.GetType().GetField("winner").GetValue(outcome) == winner,
                    "the first host commit keeps its winning participant after removing ground state");
                Invoke("CommitHostPickup", entry, (byte)3);
                Check(outcomes.Count == 1 && result[22] == 2,
                    "a concurrent second claimant cannot change the immutable first result");
                byte[] claim = (byte[])PickupStaticCall("BuildPickupControl", (byte)0x52, 300);
                Invoke("HandlePickupClaim", claim, endpoint);
                Check(ReadDatagrams(client).Count > 0, "a replayed claim retransmits the saved result");
                Invoke("ClearPickupState");
                Check(outcomes.Contains(300), "a floor transition preserves unacknowledged pickup outcomes");

                SetField(mod, "manualPeer", endpoint);
                SetField(mod, "mySlot", (byte)3);
                SetField(mod, "myFloor", 3);
                outcomes.Clear();
                Invoke("HandlePickupRemove", result);
                byte[] late = PickupMessage(0x51, 300, state, Guid.Empty, 0);
                Invoke("HandlePickupSpawn", late);
                Check(PickupMap("pendingPickupSpawns").Count == 0 && byId.Count == 0,
                    "a late spawn cannot resurrect a committed item even if its first spawn was missed");
                ReadDatagrams(client);
                Invoke("HandlePickupRemove", result);
                Check(ReadDatagrams(client).Count > 0,
                    "duplicate results re-acknowledge without applying any second inventory grant");
                Invoke("ClearPickupState");
                Invoke("HandlePickupSpawn", late);
                Check(PickupMap("pendingPickupSpawns").Count == 0,
                    "client pickup tombstones survive the floor transition");
                byte[] otherFloorOutcome = PickupMessage(0x53, 301, state, winner, 2);
                byte[] runEnvelope = (byte[])Invoke("WrapRunPacket", otherFloorOutcome);
                Invoke("HandlePacket", runEnvelope, endpoint);
                Check(outcomes.Contains(301), "a delayed run-scoped outcome is accepted after changing floors");
                byte[] wrongEpoch = (byte[])Invoke("WrapRunPacket", PickupMessage(0x53, 302, state, winner, 2));
                Put(wrongEpoch, 8, BitConverter.GetBytes(122u));
                Invoke("HandlePacket", wrongEpoch, endpoint);
                Check(!outcomes.Contains(302), "old-session pickup outcomes cannot affect the new run");
                object pendingDrop = NewRecoveryObject("PendingDrop");
                SetField(pendingDrop, "state", state);
                SetField(pendingDrop, "escrow", NewRecoveryObject("LocalDrop"));
                SetField(pendingDrop, "durable", true);
                PickupMap("pendingDrops")[91] = pendingDrop;
                Invoke("ClearPickupState");
                Check(PickupMap("pendingDrops").Contains(91) && PickupMap("pendingDrops")[91] == pendingDrop,
                    "floor cleanup retains unconfirmed drop escrow until the host returns its original receipt or rejection");
                Invoke("ResetPickupSession");
                Check(PickupMap("pendingDrops").Count == 0,
                    "a genuinely new run still retires the previous run's pending drops");
            }
            finally
            {
                Invoke("ResetPickupSession");
                connections.Clear();
                foreach (DictionaryEntry pair in savedConnections) connections.Add(pair.Key, pair.Value);
                identities.Clear();
                foreach (DictionaryEntry pair in savedIdentities) identities.Add(pair.Key, pair.Value);
                foreach (KeyValuePair<FieldInfo, object> pair in saved) pair.Key.SetValue(mod, pair.Value);
            }
        }
    }
}
