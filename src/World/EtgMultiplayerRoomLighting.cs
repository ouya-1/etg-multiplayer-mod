using System.Runtime.InteropServices;
using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct RoomLightingNative
        {
            [FieldOffset(0)] public uint Value;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write32(byte[] packet, int offset)
            {
                if (packet == null) throw new ArgumentNullException("destinationArray");
                if (packet.Length - offset < 4) throw new ArgumentException("Destination array was not long enough.");
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }

        }

        private sealed class RoomLightingObservation
        {
            public byte[] Packet;
            public int TerminalRepeats;
        }

        private uint roomLightingSequence;
        private readonly Dictionary<RoomHandler, RoomLightingObservation> observedRoomLighting =
            new Dictionary<RoomHandler, RoomLightingObservation>();
        private readonly List<RoomHandler> roomLightingFinished = new List<RoomHandler>();
        private float roomLightingSendAt;
        private readonly Dictionary<int, RoomLightingStream> roomLightingStreams =
            new Dictionary<int, RoomLightingStream>();

        private readonly RoomLightingVisual roomLightingVisual = new RoomLightingVisual();

        // Keep role reads live across native visual setters; both frame maps remain private.
        internal bool RoomLightingVisualEnabled { get { return (IsClient || hosting) && sessionStarted; } }
        internal bool RoomLightingVisualIsClient { get { return IsClient; } }

        internal bool TryGetVisualLightingFrame(RoomHandler room, out byte[] frame)
        {
            if (IsClient)
            {
                RoomLightingStream stream;
                if (roomLightingStreams.TryGetValue(NetworkRoomKey(room.area.basePosition), out stream))
                    return stream.TryGet(Time.unscaledTime, out frame);
            }
            else
            {
                RoomLightingObservation observation;
                if (observedRoomLighting.TryGetValue(room, out observation) && observation.Packet != null)
                {
                    frame = observation.Packet;
                    return true;
                }
            }
            frame = null;
            return false;
        }

        private void TickRoomLightingVisual()
        {
            roomLightingVisual.TickRoomLightingVisual(this);
        }

        private void TickRoomLighting()
        {
            TickRoomLightingVisual();
            GameManager gm = GameManager.Instance;
            if (!sessionStarted || gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || gm.Dungeon.data == null) return;
            if (IsClient || !hosting || observedRoomLighting.Count == 0
                || Time.unscaledTime < roomLightingSendAt) return;
            roomLightingSendAt = Time.unscaledTime + 0.1f;
            foreach (KeyValuePair<RoomHandler, RoomLightingObservation> entry in observedRoomLighting)
            {
                RoomLightingObservation observation = entry.Value;
                if (observation.Packet == null) continue;
                byte[] packet = (byte[])observation.Packet.Clone();
                if (++roomLightingSequence == 0) roomLightingSequence++;
                new RoomLightingNative { Value = roomLightingSequence }.Write32(packet, 8);
                if (RoomLightingWire.Valid(packet, ProtocolRevision)) BroadcastWorldPacket(packet);
                if (observation.TerminalRepeats > 0 && --observation.TerminalRepeats == 0)
                    roomLightingFinished.Add(entry.Key);
            }
            foreach (RoomHandler room in roomLightingFinished) observedRoomLighting.Remove(room);
            roomLightingFinished.Clear();
        }

        private void HandleRoomLighting(byte[] packet)
        {
            GameManager gm = GameManager.Instance;
            if (!IsClient || !sessionStarted || !RoomLightingWire.Valid(packet, ProtocolRevision)
                || gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null) return;
            IntVector2 origin = new IntVector2(BitConverter.ToInt32(packet, 12),
                BitConverter.ToInt32(packet, 16));
            bool known = false;
            foreach (RoomHandler room in gm.Dungeon.data.rooms)
                if (room != null && room.area != null && room.area.basePosition == origin)
                { known = true; break; }
            if (!known) return;
            int key = NetworkRoomKey(origin);
            RoomLightingStream stream;
            if (!roomLightingStreams.TryGetValue(key, out stream))
            {
                if (roomLightingStreams.Count >= 128) return;
                stream = new RoomLightingStream(origin.x, origin.y);
                roomLightingStreams.Add(key, stream);
            }
            stream.Accept(packet, ProtocolRevision, Time.unscaledTime);
        }

        private void InstallRoomLightingHooks(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(RoomHandler), "HandleBecomeTerrifyingDarkRoom"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                        .GetMethod("ObserveRoomLightingCoroutine")));
            }
            catch (Exception error) { LogBoth("Room lighting observer hook failed: " + error); }
        }

        public static void ObserveRoomLightingCoroutine(RoomHandler __instance, bool reverse,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.Instance;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && __result != null)
            {
                __result = SkipClientRoomLighting();
                return;
            }
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || __result == null || __instance == null || __instance.area == null
                || gm == null || gm.IsLoadingLevel || gm.Dungeon == null) return;
            var dungeon = gm.Dungeon;
            RoomHandler room = __instance;
            var observation = new RoomLightingObservation();
            plugin.observedRoomLighting[room] = observation;
            float[] visibleLighting = new float[8];
            bool visiblePlayerLight = false;
            Pixelator visiblePixelator = null;
            __result = new LightingEnumerator(__result, delegate(bool completed)
            {
                RoomLightingObservation current;
                if (!plugin.observedRoomLighting.TryGetValue(room, out current) || current != observation) return;
                if (plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                    || GameManager.Instance != gm || gm.IsLoadingLevel || gm.Dungeon != dungeon
                    || !Pixelator.HasInstance)
                {
                    if (reverse && completed) plugin.observedRoomLighting.Remove(room);
                    return;
                }
                Pixelator pixelator = Pixelator.Instance;
                Color color = dungeon.PlayerLightColor;
                float[] values = { RenderSettings.ambientIntensity, dungeon.PlayerLightRadius,
                    dungeon.PlayerLightIntensity, pixelator.pointLightMultiplier,
                    color.r, color.g, color.b, color.a };
                if (completed && observation.Packet != null)
                    for (int index = 0; index < values.Length; index++)
                        values[index] = BitConverter.ToSingle(observation.Packet, 20 + index * 4);
                byte flags = (byte)((!reverse || !completed ? RoomLightingWire.Active : 0)
                    | (room.IsDarkAndTerrifying ? RoomLightingWire.Dark : 0)
                    | (dungeon.PlayerIsLight ? RoomLightingWire.PlayerLight : 0));
                if (completed && observation.Packet != null)
                {
                    flags = (byte)((flags & ~RoomLightingWire.PlayerLight)
                        | (observation.Packet[5] & RoomLightingWire.PlayerLight));
                    if (reverse && !dungeon.PreventPlayerLightInDarkTerrifyingRooms)
                        flags = (byte)(flags & ~RoomLightingWire.PlayerLight);
                }
                if (++plugin.roomLightingSequence == 0) plugin.roomLightingSequence++;
                IntVector2 origin = room.area.basePosition;
                observation.Packet = RoomLightingWire.Encode(ProtocolRevision,
                    plugin.roomLightingSequence, origin.x, origin.y, flags, values);
                if (observation.Packet == null)
                    throw new InvalidOperationException("Native room lighting sample rejected by wire bounds");
                if (reverse && completed) observation.TerminalRepeats = 3;
            }, delegate(Exception error)
            {
                RoomLightingObservation current;
                if (plugin.observedRoomLighting.TryGetValue(room, out current) && current == observation)
                    plugin.observedRoomLighting.Remove(room);
                plugin.LogBoth("Room lighting observation failed: " + error);
            }, delegate
            {
                RoomLightingObservation current;
                if (plugin.observedRoomLighting.TryGetValue(room, out current) && current == observation)
                    plugin.observedRoomLighting.Remove(room);
            }, delegate
            {
                visiblePixelator = Pixelator.HasInstance ? Pixelator.Instance : null;
                if (visiblePixelator == null) return;
                RoomLightingVisual.ReadLighting(dungeon, visiblePixelator, visibleLighting);
                visiblePlayerLight = dungeon.PlayerIsLight;
            }, delegate
            {
                if (visiblePixelator == null || GameManager.Instance != gm || gm.Dungeon != dungeon) return;
                RenderSettings.ambientIntensity = visibleLighting[0];
                dungeon.PlayerLightRadius = visibleLighting[1];
                dungeon.PlayerLightIntensity = visibleLighting[2];
                visiblePixelator.pointLightMultiplier = visibleLighting[3];
                dungeon.PlayerLightColor = new Color(visibleLighting[4], visibleLighting[5],
                    visibleLighting[6], visibleLighting[7]);
                dungeon.PlayerIsLight = visiblePlayerLight;
            });
        }

        private static IEnumerator SkipClientRoomLighting()
        {
            yield break;
        }

        private void ClearRoomLightingObservation()
        {
            roomLightingVisual.ClearRoomLightingVisual(this);
            roomLightingVisual.ClearSuppression();
            roomLightingSequence = 0;
            observedRoomLighting.Clear();
            roomLightingFinished.Clear();
            roomLightingSendAt = 0f;
            roomLightingStreams.Clear();
        }
    }
}
