using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;
using Dungeonator;

namespace UnityEngine { public static class Time { public static float unscaledTime; } }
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
    public class RoomHandler { public Area area = new Area(); }
    public class Data { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class Dungeon { public Data data = new Data(); }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public Dungeon Dungeon = new Dungeon();
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private object lightingLocalGeneration, lightingSuppressedRoom;
        private void TickRoomLightingVisual() { }
        private void ClearRoomLightingVisual() { }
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
        private static byte[] Frame(int x, int y, byte flags)
        {
            return RoomLightingWire.Encode(ProtocolRevision, 1, x, y, flags,
                new float[] { 0.1f, 7.25f, 4.25f, 0f, 1f, 1f, 1f, 1f });
        }
        public static int Main()
        {
            var host = new EtgMultiplayerPlugin();
            host.TickRoomLighting();
            Check(host.sent.Count == 0, "no invented sample");
            host.observedRoomLighting = Frame(64, 82, 7);
            Time.unscaledTime = 1f;
            host.TickRoomLighting();
            Check(host.sent.Count == 1, "host broadcasts observed sample");
            Time.unscaledTime = 1.05f; host.TickRoomLighting();
            Check(host.sent.Count == 1, "bounded source cadence");
            Time.unscaledTime = 1.11f; host.TickRoomLighting();
            Check(host.sent.Count == 2 && BitConverter.ToUInt32(host.sent[1], 8) >
                BitConverter.ToUInt32(host.sent[0], 8), "plateau repair has fresh sequence");
            Check(BitConverter.ToUInt32(host.observedRoomLighting, 8) == 1,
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
            var room = new RoomHandler();
            room.area.basePosition = new IntVector2(64, 82);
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
            host.observedRoomLighting = Frame(64, 82, 0); host.TickRoomLighting();
            client.HandleRoomLighting(host.sent[2]);
            Check(client.roomLightingStreams[key].TryGet(4f, out read) && read[5] == 0,
                "recovery repairs lost terminal");
            host.HandleRoomLighting(host.sent[2]);
            Check(host.roomLightingStreams.Count == 0, "host never consumes client presentation");
            var oldGeneration = client.roomLightingGeneration;
            client.ClearRoomLightingObservation();
            Check(client.roomLightingStreams.Count == 0 && client.observedRoomLighting == null
                && !object.ReferenceEquals(oldGeneration, client.roomLightingGeneration),
                "world reset clears receipts and invalidates observer");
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
