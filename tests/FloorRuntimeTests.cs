using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestExplicitFloorProtocol()
    {
        Dictionary<FieldInfo, object> saved = SaveCombatContext();
        IDictionary connections = (IDictionary)GetModField("peers");
        Hashtable oldConnections = new Hashtable(connections);
        GameManager gm = GameManager.Instance;
        FieldInfo indexField = typeof(GameManager).GetField("nextLevelIndex", Hidden);
        int oldIndex = (int)indexField.GetValue(gm);
        using (UdpClient transport = NewTestSocket())
        using (UdpClient host = NewTestSocket())
        {
            try
            {
                SetField(mod, "udp", transport);
                SetField(mod, "manualPeer", host.Client.LocalEndPoint);
                SetField(mod, "hosting", false);
                SetField(mod, "mySlot", (byte)1);
                SetField(mod, "sessionStarted", false);
                Invoke("ResetFloorDescriptors");
                Check(gm.GetLevelDefinitionFromName("tt_sewer") != null
                    && gm.GetLevelDefinitionFromName("tt_cathedral") != null, "native secret-floor definitions are available");
                byte[] sewer = FloorPacket(9911, 7, 123456, 2, "tt_sewer");
                Receive(sewer);
                object descriptor = GetModField("currentFloorDescriptor");
                Check(descriptor != null && (int)GetModField("myFloor") == 7
                    && (string)descriptor.GetType().GetField("scene").GetValue(descriptor) == "tt_sewer",
                    "explicit world generation is independent of the native secret-floor destination");
                SetField(mod, "followLoadTimer", 0.25f);
                Receive(sewer);
                Check((float)GetModField("followLoadTimer") == 0.25f,
                    "duplicate floor descriptor cannot restart a pending load");
                Receive(FloorPacket(9911, 6, 555, 2, "tt_castle"));
                Receive(FloorPacket(9910, 8, 555, 2, "tt_castle"));
                Check((int)GetModField("myFloor") == 7, "older generation and session descriptors cannot roll back a route");
                Receive(FloorPacket(9911, 8, 555, 2, "missing_floor"));
                Receive(FloorPacket(9911, 8, 555, 99, "tt_sewer"));
                Check((int)GetModField("myFloor") == 7, "unknown native scenes and impossible continuation indices are rejected");
                byte[] truncated = new byte[sewer.Length - 1];
                Array.Copy(sewer, truncated, truncated.Length);
                Receive(truncated);
                Check((int)GetModField("myFloor") == 7, "truncated floor descriptors never partially apply");
                bool wasLoading = gm.IsLoadingLevel;
                gm.DelayedLoadCustomLevel(0.1f, "tt_sewer");
                gm.DelayedLoadNextLevel(0.1f);
                gm.LoadCustomLevel("tt_sewer");
                Check(gm.IsLoadingLevel == wasLoading, "client exit calls cannot start or lock a local-only transition");
                byte[] seal = Packet(0x12, 24);
                seal[6] = 1;
                Receive(WorldEnvelope(seal, 9911, 7));
                Check((bool)GetModField("hasPendingRoomSeal") && !(bool)GetModField("currentRoomSealed"),
                    "new-floor room seal waits until the correct native world is ready");
                SetField(mod, "hasPendingRoomSeal", false);
                SetField(mod, "lastFollowedFloor", 7);
                PlayerInputState input = gm.PrimaryPlayer.CurrentInputState;
                long loads = (long)GetModField("nativeDescriptorLoads");
                gm.PrimaryPlayer.CurrentInputState = PlayerInputState.NoInput;
                Invoke("TickExplicitFloor", 0.1f);
                gm.PrimaryPlayer.CurrentInputState = input;
                Check((long)GetModField("nativeDescriptorLoads") == loads && (float)GetModField("followLoadTimer") < 0f,
                    "a completed world never reloads when a menu or interaction locks player input");
                Receive(FloorPacket(9911, 8, 123457, 3, "tt_cathedral"));
                Check((int)GetModField("myFloor") == 8 && !(bool)GetModField("hasPendingRoomSeal"),
                    "a newer destination replaces the queued route and drops the previous room seal");

                SetField(mod, "manualPeer", null);
                SetField(mod, "hosting", true);
                SetField(mod, "hostFloorCounter", 7);
                gm.SetNextLevelIndex(2);
                object secret = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("DescribeNativeDestination", Hidden)
                    .Invoke(mod, new object[] { "tt_sewer", false });
                Check((int)secret.GetType().GetField("nextIndex").GetValue(secret) == 2,
                    "entering a secret floor preserves the native continuation index");
                object normal = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("DescribeNativeDestination", Hidden)
                    .Invoke(mod, new object[] { null, true });
                Check((int)normal.GetType().GetField("nextIndex").GetValue(normal) == 3
                    && (string)normal.GetType().GetField("scene").GetValue(normal) == gm.dungeonFloors[2].dungeonSceneName,
                    "return from a branch resolves the actual next native floor");
                connections.Clear();
                AddAssignedConnection(connections, (IPEndPoint)host.Client.LocalEndPoint, 1);
                byte[] ready = Packet(0x0C, 24);
                Put(ready, 8, BitConverter.GetBytes((uint)9911));
                Put(ready, 12, BitConverter.GetBytes(6));
                SendThroughModSocket(host, ready);
                object connection = connections[(IPEndPoint)host.Client.LocalEndPoint];
                Check((int)connection.GetType().GetField("loadedFloor").GetValue(connection) == 0,
                    "an old ready acknowledgement cannot complete a newer floor");
                Put(ready, 12, BitConverter.GetBytes(7));
                SendThroughModSocket(host, ready);
                Check((int)connection.GetType().GetField("loadedFloor").GetValue(connection) == 7,
                    "host records native readiness for the assigned connection and current world");
            }
            catch (Exception error) { Check(false, "explicit floor fixture: " + error); }
            finally
            {
                gm.SetNextLevelIndex(oldIndex);
                foreach (KeyValuePair<FieldInfo, object> entry in saved) entry.Key.SetValue(mod, entry.Value);
                connections.Clear();
                foreach (DictionaryEntry entry in oldConnections) connections.Add(entry.Key, entry.Value);
            }
        }
    }

    private static byte[] FloorPacket(uint epoch, int generation, int seed, int nextIndex, string scene)
    {
        byte[] name = Encoding.ASCII.GetBytes(scene);
        byte[] packet = Packet(0x0B, 60 + name.Length);
        packet[6] = (byte)name.Length;
        Put(packet, 8, BitConverter.GetBytes(epoch));
        Put(packet, 12, BitConverter.GetBytes(generation));
        Put(packet, 16, BitConverter.GetBytes(seed));
        Put(packet, 20, BitConverter.GetBytes(nextIndex));
        EtgMultiplayer.RunDifficultyRules rules = EtgMultiplayer.RunDifficultyRules.CreateNormal();
        rules.ActiveFloorPlayerCount = 2;
        EtgMultiplayer.DifficultyRulesWire.Write(packet, 28, rules);
        Put(packet, 60, name);
        return packet;
    }
}
