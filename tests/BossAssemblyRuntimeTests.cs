using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private static T GateValue<T>(object gate, string name)
    {
        return (T)gate.GetType().GetField(name).GetValue(gate);
    }

    private void TestBossAssemblyGate()
    {
        RoomHandler room = null;
        foreach (RoomHandler candidate in GameManager.Instance.Dungeon.data.rooms)
            if (candidate.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
            { room = candidate; break; }
        Check(room != null, "boss assembly fixture uses a real generated boss room");
        if (room == null) return;
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 original = player.transform.position;
        using (UdpClient transport = NewTestSocket())
        using (UdpClient receiver = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                Invoke("ClearBossAssemblies");
                object gate = Invoke("GetBossAssembly", room);
                Check(gate != null && GateValue<bool>(gate, "bound") && GateValue<DungeonDoorController>(gate, "door") != null,
                    "a native boss entrance resolves its outside meeting point and door");
                if (gate == null) return;
                Vector2 meeting = GateValue<Vector2>(gate, "meeting");
                IntVector2 cell = meeting.ToIntVector2(VectorConversions.Floor);
                DungeonData data = GameManager.Instance.Dungeon.data;
                Check(data.CheckInBoundsAndValid(cell) && data[cell].type == CellType.FLOOR
                    && data.GetAbsoluteRoomFromPosition(cell) != room,
                    "the waiting point is walkable and outside the boss room");
                player.WarpToPoint(meeting, false, true);
                object[] peers = new object[4];
                for (int slot = 1; slot < 4; slot++)
                    peers[slot] = AddLifePeer(new IPEndPoint(IPAddress.Loopback, 19600 + slot), slot,
                        Guid.NewGuid(), meeting + Vector2.right * 30f);
                Check(!(bool)Invoke("EvaluateBossAssembly", gate) && GateValue<byte>(gate, "present") == 1
                    && GateValue<byte>(gate, "required") == 4, "one of four players cannot start a boss encounter");
                SetField(peers[1], "netPos", (Vector3)meeting);
                SetField(peers[2], "netPos", (Vector3)meeting);
                Check(!(bool)Invoke("EvaluateBossAssembly", gate) && GateValue<byte>(gate, "present") == 3,
                    "three ready players continue waiting for the fourth");
                SetField(peers[3], "netPos", (Vector3)meeting);
                SetField(peers[3], "lastPacketTime", Time.unscaledTime - 2f);
                Check(!(bool)Invoke("EvaluateBossAssembly", gate), "stale remote coordinates cannot satisfy the boss gate");
                SetField(peers[3], "lastPacketTime", Time.unscaledTime);
                Invoke("ObserveCoopVitals", 3, 1, true, meeting, 10f);
                Check(!(bool)Invoke("EvaluateBossAssembly", gate) && GateValue<byte>(gate, "required") == 4,
                    "a connected downed player must be rescued before boss boarding");
                PickupMap("coopLives").Clear();
                Check((bool)Invoke("EvaluateBossAssembly", gate) && GateValue<byte>(gate, "mask") == 15,
                    "four current living participants satisfy the boss gate");
                Check((bool)Invoke("PrepareBossLanding", gate), "the native room provides four safe boss landing positions");
                Vector2[] landing = GateValue<Vector2[]>(gate, "landing");
                bool safe = true;
                for (int slot = 0; slot < 4; slot++)
                {
                    IntVector2 spot = landing[slot].ToIntVector2(VectorConversions.Floor);
                    safe &= data.CheckInBoundsAndValid(spot) && data[spot].type == CellType.FLOOR
                        && !data[spot].containsTrap && data.GetAbsoluteRoomFromPosition(spot) == room;
                    for (int other = 0; other < slot; other++)
                        safe &= (landing[slot] - landing[other]).sqrMagnitude >= 2.25f;
                }
                Check(safe, "the four landing positions are distinct native floor cells without traps");
                SetField(gate, "phase", (byte)1); SetField(gate, "token", 101u);
                Check(!EtgMultiplayerPlugin.BossRoomEntryPrefix(room),
                    "uncommanded native room entry remains blocked during boarding");
                SetField(gate, "localToken", 101u);
                SetField(mod, "localBossBoardingKey", GateValue<int>(gate, "key"));
                Check(EtgMultiplayerPlugin.BossRoomEntryPrefix(room),
                    "a previously commanded landing may initialize native room entry on the next frame");
                SetField(gate, "localToken", 0u); SetField(mod, "localBossBoardingKey", 0);
                byte[] boarding = (byte[])Invoke("BuildBossAssemblyPacket", gate);
                byte[] truncated = new byte[boarding.Length - 1];
                Array.Copy(boarding, truncated, truncated.Length);
                Check(IsComplete(boarding) && !IsComplete(truncated), "boss assembly requires a complete protocol-revision-matched packet");
                byte[] ack = (byte[])PickupStaticCall("BuildPickupControl", (byte)0x76, GateValue<int>(gate, "key"));
                Put(ack, 12, BitConverter.GetBytes(101u));
                IPEndPoint peerEndpoint = new IPEndPoint(IPAddress.Loopback, 19601);
                Invoke("HandleBossAssemblyAck", ack, peerEndpoint);
                Check(GateValue<byte>(gate, "acknowledgements") == 0, "a valid token without actual arrival cannot acknowledge boarding");
                SetField(peers[1], "netPos", (Vector3)landing[1]);
                Invoke("HandleBossAssemblyAck", ack, peerEndpoint);
                Invoke("HandleBossAssemblyAck", ack, peerEndpoint);
                Check(GateValue<byte>(gate, "acknowledgements") == 2, "a correctly positioned identity acknowledges once");
                Put(ack, 12, BitConverter.GetBytes(100u));
                Invoke("HandleBossAssemblyAck", ack, new IPEndPoint(IPAddress.Loopback, 19602));
                Check(GateValue<byte>(gate, "acknowledgements") == 2, "an old boarding token cannot acknowledge another arrival");
                Invoke("ClearBossAssemblies");
                Invoke("HandleBossAssembly", boarding);
                object received = PickupMap("bossAssemblies")[GateValue<int>(gate, "key")];
                Check(received != null && !GateValue<bool>(received, "bound"), "an early boarding packet is retained before room binding");
                object bound = Invoke("GetBossAssembly", room);
                Check(ReferenceEquals(received, bound) && GateValue<bool>(bound, "bound")
                    && GateValue<DungeonDoorController>(bound, "door") != null
                    && GateValue<uint>(bound, "token") == 101u,
                    "late native room binding fills door metadata without losing the pending token");
                byte[] invalid = (byte[])boarding.Clone();
                Put(invalid, 12, BitConverter.GetBytes(2u));
                Put(invalid, 32, BitConverter.GetBytes(float.NaN));
                Invoke("HandleBossAssembly", invalid);
                Check(GateValue<uint>(bound, "sequence") == 1u, "invalid landing coordinates reject an assembly atomically");
                byte[] committed = (byte[])boarding.Clone();
                committed[5] = 2;
                Put(committed, 12, BitConverter.GetBytes(3u));
                Invoke("HandleBossAssembly", committed);
                Invoke("HandleBossAssembly", boarding);
                Check(GateValue<byte>(bound, "phase") == 2 && GateValue<uint>(bound, "sequence") == 3u,
                    "late gathering or boarding packets cannot rewind a committed boss entrance");
                Check((bool)PickupStaticCall("IsWorldPayload", (byte)0x75)
                    && (bool)PickupStaticCall("IsWorldPayload", (byte)0x76),
                    "boss assembly and arrival acknowledgements are session and floor isolated");
            }
            finally
            {
                player.WarpToPoint(original, false, true);
                Invoke("ClearBossAssemblies");
                RestoreLifeFixture(fields, maps);
            }
        }
    }
}
