using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class RenderSettings { public static float ambientIntensity = 1; }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha)
        { r = red; g = green; b = blue; a = alpha; }
    }
}
namespace HarmonyLib
{
    public class Harmony { public void Patch(object method, HarmonyMethod postfix) { } }
    public class HarmonyMethod { public HarmonyMethod(object method) { } }
    public static class AccessTools { public static object Method(Type type, string name) { return null; } }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
    public override bool Equals(object other) { return other is IntVector2 && this == (IntVector2)other; }
    public override int GetHashCode() { return x ^ y; }
}
namespace Dungeonator
{
    public class Area { public IntVector2 basePosition; }
    public class RoomHandler { public Area area = new Area(); public bool IsDarkAndTerrifying; }
    public class Data { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class Dungeon
    {
        public Data data = new Data();
        public bool PlayerIsLight = true, PreventPlayerLightInDarkTerrifyingRooms;
        public float PlayerLightRadius = 4.5f, PlayerLightIntensity = 3.8f;
        public Color PlayerLightColor = new Color(1, 1, 1, 1);
    }
}
public class PlayerController { public RoomHandler CurrentRoom; }
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public static bool HasInstance { get { return Instance != null; } }
    public float pointLightMultiplier = 1;
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private void LogBoth(string message) { }
        private bool sessionStarted = true, IsClient, hosting = true;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private readonly List<byte[]> sent = new List<byte[]>();
        private static int NetworkRoomKey(IntVector2 p) { return (p.x << 16) | (p.y & 65535); }
        private void BroadcastWorldPacket(byte[] p) { sent.Add(p); }
        private static int checks;
        private static void Check(bool ok, string name)
        {
            checks++; if (!ok) throw new Exception("FAIL " + name);
        }
        private static byte[] Frame(int x, int y, byte flags, float ambient = 0.1f)
        {
            return RoomLightingWire.Encode(ProtocolRevision, 1, x, y, flags,
                new float[] { ambient, 7.25f, 4.25f, 0f, 1f, 1f, 1f, 1f });
        }
        public static int Main()
        {
            var host = new EtgMultiplayerPlugin();
            host.TickRoomLighting();
            Check(host.sent.Count == 0, "no invented sample");
            var room = new RoomHandler();
            room.area.basePosition = new IntVector2(64, 82);
            host.observedRoomLighting[room] = new RoomLightingObservation { Packet = Frame(64, 82, 7) };
            Time.unscaledTime = 1f;
            host.TickRoomLighting();
            Check(host.sent.Count == 1, "host broadcasts observed sample");
            Time.unscaledTime = 1.05f; host.TickRoomLighting();
            Check(host.sent.Count == 1, "bounded source cadence");
            Time.unscaledTime = 1.11f; host.TickRoomLighting();
            Check(host.sent.Count == 2 && BitConverter.ToUInt32(host.sent[1], 8) >
                BitConverter.ToUInt32(host.sent[0], 8), "plateau repair has fresh sequence");
            Check(BitConverter.ToUInt32(host.observedRoomLighting[room].Packet, 8) == 1,
                "publication does not mutate sampled frame");
            host.IsClient = true; Time.unscaledTime = 2f; host.TickRoomLighting();
            host.IsClient = false; host.hosting = false; host.TickRoomLighting();
            host.hosting = true; host.sessionStarted = false; host.TickRoomLighting();
            host.sessionStarted = true; GameManager.Instance.IsLoadingLevel = true; host.TickRoomLighting();
            Check(host.sent.Count == 2, "no client inactive or loading publication");
            GameManager.Instance.IsLoadingLevel = false;
            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            client.HandleRoomLighting(host.sent[0]);
            Check(client.roomLightingStreams.Count == 0, "unknown room rejected");
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            client.HandleRoomLighting(host.sent[1]);
            int key = NetworkRoomKey(room.area.basePosition);
            Check(client.roomLightingStreams.Count == 1, "known room admitted");
            byte[] read;
            Check(client.roomLightingStreams[key].TryGet(2f, out read) && read[5] == 7,
                "native light values reach room stream");
            client.HandleRoomLighting(host.sent[0]);
            Check(client.roomLightingStreams[key].TryGet(2f, out read)
                && BitConverter.ToUInt32(read, 8) == BitConverter.ToUInt32(host.sent[1], 8),
                "old packet cannot replace current sample");
            Time.unscaledTime = 4f;
            Check(!client.roomLightingStreams[key].TryGet(4f, out read), "loss expires snapshot");
            host.observedRoomLighting[room].Packet = Frame(64, 82, 0); host.TickRoomLighting();
            client.HandleRoomLighting(host.sent[2]);
            Check(client.roomLightingStreams[key].TryGet(4f, out read) && read[5] == 0,
                "recovery repairs lost terminal");
            host.HandleRoomLighting(host.sent[2]);
            Check(host.roomLightingStreams.Count == 0, "host never consumes client presentation");
            client.ClearRoomLightingObservation();
            Check(client.roomLightingStreams.Count == 0 && client.observedRoomLighting.Count == 0,
                "world reset clears receipts and observations");
            Instance = host;
            IEnumerator pending = new object[] { "first", "second" }.GetEnumerator();
            ObserveRoomLightingCoroutine(room, false, ref pending);
            pending.MoveNext();
            Check(host.observedRoomLighting[room].Packet != null, "pending observer has a real sample before reset");
            host.ClearRoomLightingObservation();
            pending.MoveNext();
            ((IDisposable)pending).Dispose();
            Check(host.observedRoomLighting.Count == 0 && host.roomLightingSequence == 0,
                "world reset invalidates pending room observer");

            var secondRoom = new RoomHandler();
            secondRoom.area.basePosition = new IntVector2(65, 83);
            GameManager.Instance.Dungeon.data.rooms.Add(secondRoom);
            int secondKey = NetworkRoomKey(secondRoom.area.basePosition);
            var multiHost = new EtgMultiplayerPlugin();
            var multiClient = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            multiHost.observedRoomLighting[room] = new RoomLightingObservation { Packet = Frame(64, 82, 7) };
            multiHost.observedRoomLighting[secondRoom] = new RoomLightingObservation { Packet = Frame(65, 83, 3, 0.3f) };
            Time.unscaledTime = 5f; multiHost.TickRoomLighting();
            Check(multiHost.sent.Count == 2, "host publishes both room observations");
            for (int packetIndex = multiHost.sent.Count - 1; packetIndex >= 0; packetIndex--)
                multiClient.HandleRoomLighting(multiHost.sent[packetIndex]);
            Check(multiClient.roomLightingStreams.Count == 2, "reverse delivery admits separate room streams");
            Check(multiClient.roomLightingStreams[key].TryGet(5f, out read) && read[5] == 7
                && BitConverter.ToSingle(read, 20) == 0.1f, "first room retains its own light values");
            byte[] staleFirst = read;
            Check(multiClient.roomLightingStreams[secondKey].TryGet(5f, out read) && read[5] == 3
                && BitConverter.ToSingle(read, 20) == 0.3f, "second room retains its own light values");
            multiHost.observedRoomLighting[room].Packet = Frame(64, 82, 0, 1f);
            Time.unscaledTime = 5.2f; multiHost.TickRoomLighting();
            for (int packetIndex = 2; packetIndex < multiHost.sent.Count; packetIndex++)
                multiClient.HandleRoomLighting(multiHost.sent[packetIndex]);
            multiClient.HandleRoomLighting(staleFirst);
            Check(multiClient.roomLightingStreams[key].TryGet(5.2f, out read) && read[5] == 0
                && BitConverter.ToSingle(read, 20) == 1f, "first room terminal survives stale dark delivery");
            Check(multiClient.roomLightingStreams[secondKey].TryGet(5.2f, out read) && read[5] == 3
                && BitConverter.ToSingle(read, 20) == 0.3f, "first room terminal leaves second room dark");
            Time.unscaledTime = 7.3f;
            Check(!multiClient.roomLightingStreams[key].TryGet(7.3f, out read)
                && !multiClient.roomLightingStreams[secondKey].TryGet(7.3f, out read), "both room leases expire without repair");
            multiHost.TickRoomLighting();
            for (int packetIndex = 4; packetIndex < multiHost.sent.Count; packetIndex++)
                multiClient.HandleRoomLighting(multiHost.sent[packetIndex]);
            Check(multiClient.roomLightingStreams[key].TryGet(7.3f, out read) && read[5] == 0
                && multiClient.roomLightingStreams[secondKey].TryGet(7.3f, out read) && read[5] == 3,
                "continued publication repairs terminal and dark room after expiry");
            multiHost.ClearRoomLightingObservation(); multiClient.ClearRoomLightingObservation();
            Check(multiHost.observedRoomLighting.Count == 0 && multiClient.roomLightingStreams.Count == 0,
                "world reset clears every room observation and stream");
            for (int i = 0; i < 129; i++)
            {
                var r = new RoomHandler(); r.area.basePosition = new IntVector2(i, 1);
                GameManager.Instance.Dungeon.data.rooms.Add(r);
                client.HandleRoomLighting(Frame(i, 1, 7));
            }
            Check(client.roomLightingStreams.Count == 128, "bounded actual room admission");
            Console.WriteLine("PASS room lighting transport checks=" + checks + " nativeNetworkExecution=False");
            return 0;
        }
    }
}
