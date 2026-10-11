using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;

public sealed partial class RuntimeSmokeTests
{
    private static byte[] RoomMessage(RoomHandler first, RoomHandler second, uint sequence,
        byte firstFlags, byte secondFlags, ushort firstCount, ushort secondCount)
    {
        byte[] packet = Packet(0x74, 28);
        packet[6] = 2;
        packet[7] = (byte)typeof(EtgMultiplayerPlugin).GetField("ProtocolRevision", PickupStatic).GetRawConstantValue();
        Put(packet, 8, BitConverter.GetBytes(sequence));
        RoomHandler[] rooms = new RoomHandler[] { first, second };
        for (int i = 0; i < 2; i++)
        {
            int offset = 12 + i * 8;
            Put(packet, offset, BitConverter.GetBytes((short)rooms[i].area.basePosition.x));
            Put(packet, offset + 2, BitConverter.GetBytes((short)rooms[i].area.basePosition.y));
            packet[offset + 4] = i == 0 ? firstFlags : secondFlags;
            Put(packet, offset + 6, BitConverter.GetBytes(i == 0 ? firstCount : secondCount));
        }
        return packet;
    }

    private void TestIndependentRoomState()
    {
        GameManager gm = GameManager.Instance;
        RoomHandler first = gm.PrimaryPlayer.CurrentRoom;
        RoomHandler second = null;
        foreach (RoomHandler candidate in gm.Dungeon.data.rooms)
            if (candidate != first && candidate.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.NORMAL)
            { second = candidate; break; }
        Check(first != null && second != null, "room replication fixture has two actual native rooms");
        if (first == null || second == null) return;
        bool firstSealed = first.IsSealed, secondSealed = second.IsSealed;
        Dictionary<string, object> saved = new Dictionary<string, object>();
        foreach (string name in new string[] { "manualPeer", "sessionStarted", "hosting", "followLoadTimer", "pendingStartSeen" })
            saved[name] = typeof(EtgMultiplayerPlugin).GetField(name, Hidden).GetValue(mod);
        try
        {
            SetField(mod, "manualPeer", new IPEndPoint(IPAddress.Loopback, 17877));
            SetField(mod, "sessionStarted", true); SetField(mod, "hosting", false);
            SetField(mod, "followLoadTimer", -1f); SetField(mod, "pendingStartSeen", false);
            Invoke("ClearNetworkRooms");
            byte[] states = RoomMessage(first, second, 1u, 0, 7, 0, 3);
            byte[] truncated = new byte[states.Length - 1];
            Array.Copy(states, truncated, truncated.Length);
            Check(IsComplete(states) && !IsComplete(truncated), "room snapshots enforce their complete bounded record layout");
            Invoke("HandleRoomState", states);
            Invoke("TickNetworkRooms", 0f);
            Check(!first.IsSealed && !second.IsSealed, "remote sealed summaries never lock any local room");
            Check(!first.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                && second.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear),
                "native client enemy queries use the queried room, not a global combat flag");
            second.UnsealRoom();
            Check(!second.IsSealed, "a local client may open its own room despite a host-only sealed summary");
            Hashtable snapshot = new Hashtable(PickupMap("networkRooms"));
            byte[] malformed = RoomMessage(first, second, 2u, 1, 128, 0, 0);
            Invoke("HandleRoomState", malformed);
            bool unchanged = true;
            foreach (DictionaryEntry entry in snapshot)
                unchanged &= ReferenceEquals(entry.Value, PickupMap("networkRooms")[entry.Key]);
            Check(unchanged, "an invalid second room rejects the entire snapshot without a partial first-room update");
            byte[] clear = RoomMessage(first, second, 3u, 0, 0, 0, 0);
            Invoke("HandleRoomState", clear);
            Invoke("TickNetworkRooms", 0f);
            Invoke("HandleRoomState", states);
            Invoke("TickNetworkRooms", 0f);
            Check(!first.IsSealed && !second.IsSealed, "late room state cannot reseal an already cleared room");
            SetField(mod, "followLoadTimer", 1f);
            Invoke("HandleRoomState", RoomMessage(first, second, 4u, 0, 5, 0, 1));
            Invoke("TickNetworkRooms", 0f);
            Check(!second.IsSealed, "new-floor room state does not mutate the outgoing native world");
            SetField(mod, "followLoadTimer", -1f);
            Invoke("TickNetworkRooms", 0f);
            Check(!second.IsSealed, "queued remote room state never overrides the local door state");
            Invoke("HandleRoomState", RoomMessage(first, second, 5u, 0, 4, 0, 0));
            Invoke("TickNetworkRooms", 0f);
            Check(second.HasActiveEnemies(RoomHandler.ActiveEnemyType.All)
                && !second.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear),
                "ignored-for-clear enemies preserve the native All versus RoomClear distinction");
            Check((bool)PickupStaticCall("IsWorldPayload", (byte)0x74), "room states are isolated by session and floor");
        }
        finally
        {
            SetField(mod, "applyingNetworkRoom", true);
            try
            {
                if (firstSealed) first.SealRoom(); else first.UnsealRoom();
                if (secondSealed) second.SealRoom(); else second.UnsealRoom();
            }
            finally { SetField(mod, "applyingNetworkRoom", false); }
            Invoke("ClearNetworkRooms");
            foreach (KeyValuePair<string, object> field in saved) SetField(mod, field.Key, field.Value);
        }
    }
}
