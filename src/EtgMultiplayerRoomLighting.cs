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
        private object roomLightingGeneration = new object();
        private uint roomLightingSequence;
        private byte[] observedRoomLighting;
        private float roomLightingSendAt;
        private readonly Dictionary<int, RoomLightingStream> roomLightingStreams =
            new Dictionary<int, RoomLightingStream>();

        private void TickRoomLighting()
        {
            TickRoomLightingVisual();
            GameManager gm = GameManager.Instance;
            if (!sessionStarted || gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || gm.Dungeon.data == null) return;
            if (IsClient || !hosting || observedRoomLighting == null
                || Time.unscaledTime < roomLightingSendAt) return;
            roomLightingSendAt = Time.unscaledTime + 0.1f;
            byte[] packet = (byte[])observedRoomLighting.Clone();
            // Steady plateaus and recovered values need fresh receipts to repair loss.
            if (++roomLightingSequence == 0) roomLightingSequence++;
            Array.Copy(BitConverter.GetBytes(roomLightingSequence), 0, packet, 8, 4);
            if (RoomLightingWire.Valid(packet, ProtocolRevision)) BroadcastWorldPacket(packet);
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
                plugin.ClearRoomLightingVisual();
                object local = new object();
                plugin.lightingLocalGeneration = local;
                __result = new LightingEnumerator(__result, delegate(bool completed)
                {
                    if (reverse && completed && object.ReferenceEquals(plugin.lightingLocalGeneration, local))
                        plugin.lightingLocalGeneration = null;
                }, delegate(Exception error) { plugin.LogBoth("Local lighting coroutine failed: " + error); },
                delegate
                {
                    if (object.ReferenceEquals(plugin.lightingLocalGeneration, local))
                        plugin.lightingLocalGeneration = null;
                });
                return;
            }
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || __result == null || __instance == null || __instance.area == null
                || gm == null || gm.IsLoadingLevel || gm.Dungeon == null) return;
            var dungeon = gm.Dungeon;
            object generation = new object();
            plugin.roomLightingGeneration = generation;
            plugin.observedRoomLighting = null;
            RoomHandler room = __instance;
            __result = new LightingEnumerator(__result, delegate(bool completed)
            {
                if (!object.ReferenceEquals(plugin.roomLightingGeneration, generation)
                    || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                    || GameManager.Instance != gm || gm.IsLoadingLevel || gm.Dungeon != dungeon
                    || !Pixelator.HasInstance) return;
                Pixelator pixelator = Pixelator.Instance;
                Color color = dungeon.PlayerLightColor;
                float[] values = { RenderSettings.ambientIntensity, dungeon.PlayerLightRadius,
                    dungeon.PlayerLightIntensity, pixelator.pointLightMultiplier,
                    color.r, color.g, color.b, color.a };
                byte flags = (byte)((!reverse || !completed ? RoomLightingWire.Active : 0)
                    | (room.IsDarkAndTerrifying ? RoomLightingWire.Dark : 0)
                    | (dungeon.PlayerIsLight ? RoomLightingWire.PlayerLight : 0));
                if (++plugin.roomLightingSequence == 0) plugin.roomLightingSequence++;
                IntVector2 origin = room.area.basePosition;
                plugin.observedRoomLighting = RoomLightingWire.Encode(ProtocolRevision,
                    plugin.roomLightingSequence, origin.x, origin.y, flags, values);
                if (plugin.observedRoomLighting == null)
                    throw new InvalidOperationException("Native room lighting sample rejected by wire bounds");
            }, delegate(Exception error)
            {
                if (object.ReferenceEquals(plugin.roomLightingGeneration, generation))
                    plugin.observedRoomLighting = null;
                plugin.LogBoth("Room lighting observation failed: " + error);
            }, delegate
            {
                if (object.ReferenceEquals(plugin.roomLightingGeneration, generation))
                    plugin.observedRoomLighting = null;
            });
        }

        private void ClearRoomLightingObservation()
        {
            ClearRoomLightingVisual();
            lightingLocalGeneration = null;
            lightingSuppressedRoom = null;
            roomLightingGeneration = new object();
            roomLightingSequence = 0;
            observedRoomLighting = null;
            roomLightingSendAt = 0f;
            roomLightingStreams.Clear();
        }
    }
}
