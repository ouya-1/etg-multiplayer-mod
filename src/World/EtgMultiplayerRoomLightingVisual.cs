using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RoomLightingSuppressionAnchorCore
        {
            private RoomHandler lightingSuppressedRoom;

            internal void ObserveRoom(RoomHandler room)
            {
                if (lightingSuppressedRoom != room) lightingSuppressedRoom = null;
            }

            internal bool IsSuppressed(RoomHandler room)
            {
                return lightingSuppressedRoom == room;
            }

            internal void SuppressAfterVisualConflict(RoomHandler room)
            {
                lightingSuppressedRoom = room;
            }

            internal void Clear()
            {
                lightingSuppressedRoom = null;
            }
        }

        private readonly RoomLightingSuppressionAnchorCore lightingSuppressionAnchor = new RoomLightingSuppressionAnchorCore();

        private sealed class RoomLightingVisualState
        {
            internal Dungeon lightingDungeon;
            internal Pixelator lightingPixelator;
            internal RoomHandler lightingRoom;
            internal PlayerController lightingPlayer;
            internal float[] lightingCurrent, lightingSaved, lightingApplied;
            internal bool lightingSavedDark, lightingSavedPlayer, lightingAppliedDark, lightingAppliedPlayer;
        }

        private readonly RoomLightingVisualState lightingState = new RoomLightingVisualState();

        private static void ReadLighting(Dungeon dungeon, Pixelator pixelator, float[] values)
        {
            Color c = dungeon.PlayerLightColor;
            values[0] = RenderSettings.ambientIntensity; values[1] = dungeon.PlayerLightRadius;
            values[2] = dungeon.PlayerLightIntensity; values[3] = pixelator.pointLightMultiplier;
            values[4] = c.r; values[5] = c.g; values[6] = c.b; values[7] = c.a;
        }

        private void TickRoomLightingVisual()
        {
            GameManager gm = GameManager.Instance;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            RoomHandler room = player == null ? null : player.CurrentRoom;
            if ((!IsClient && !hosting) || !sessionStarted || gm == null || gm.IsLoadingLevel
                || gm.Dungeon == null || room == null || room.area == null || !Pixelator.HasInstance)
            { ClearRoomLightingVisual(); return; }
            if (lightingState.lightingRoom != null && (lightingState.lightingRoom != room || lightingState.lightingDungeon != gm.Dungeon
                || lightingState.lightingPixelator != Pixelator.Instance || lightingState.lightingPlayer != player))
                ClearRoomLightingVisual();
            lightingSuppressionAnchor.ObserveRoom(room);
            byte[] frame;
            if (IsClient)
            {
                RoomLightingStream stream;
                if (!roomLightingStreams.TryGetValue(NetworkRoomKey(room.area.basePosition), out stream)
                    || !stream.TryGet(Time.unscaledTime, out frame))
                { ClearRoomLightingVisual(); return; }
            }
            else
            {
                RoomLightingObservation observation;
                if (!observedRoomLighting.TryGetValue(room, out observation) || observation.Packet == null)
                { ClearRoomLightingVisual(); return; }
                frame = observation.Packet;
            }
            bool active = (frame[5] & RoomLightingWire.Active) != 0;
            if (!active)
            {
                lightingSuppressionAnchor.Clear();
                if (lightingState.lightingRoom != null) ClearRoomLightingVisual();
                else if (IsClient && room.IsDarkAndTerrifying) room.IsDarkAndTerrifying = false;
                return;
            }
            if (lightingSuppressionAnchor.IsSuppressed(room)) return;
            if (lightingState.lightingRoom == null)
            {
                if (!active) return;
                lightingState.lightingDungeon = gm.Dungeon; lightingState.lightingPixelator = Pixelator.Instance;
                lightingState.lightingRoom = room; lightingState.lightingPlayer = player;
                lightingState.lightingCurrent = new float[8]; lightingState.lightingSaved = new float[8]; lightingState.lightingApplied = new float[8];
                ReadLighting(lightingState.lightingDungeon, lightingState.lightingPixelator, lightingState.lightingSaved);
                lightingState.lightingSavedDark = room.IsDarkAndTerrifying;
                lightingState.lightingSavedPlayer = lightingState.lightingDungeon.PlayerIsLight;
            }
            else
            {
                ReadLighting(lightingState.lightingDungeon, lightingState.lightingPixelator, lightingState.lightingCurrent);
                bool changed = (IsClient && lightingState.lightingRoom.IsDarkAndTerrifying != lightingState.lightingAppliedDark)
                    || lightingState.lightingDungeon.PlayerIsLight != lightingState.lightingAppliedPlayer;
                for (int i = 0; i < lightingState.lightingCurrent.Length; i++) changed |= lightingState.lightingCurrent[i] != lightingState.lightingApplied[i];
                if (changed)
                {
                    ClearRoomLightingVisual();
                    lightingSuppressionAnchor.SuppressAfterVisualConflict(room);
                    return;
                }
            }
            for (int i = 0; i < 8; i++) lightingState.lightingApplied[i] = BitConverter.ToSingle(frame, 20 + i * 4);
            lightingState.lightingAppliedDark = (frame[5] & RoomLightingWire.Dark) != 0;
            lightingState.lightingAppliedPlayer = (frame[5] & RoomLightingWire.PlayerLight) != 0;
            RenderSettings.ambientIntensity = lightingState.lightingApplied[0];
            lightingState.lightingDungeon.PlayerLightRadius = lightingState.lightingApplied[1];
            lightingState.lightingDungeon.PlayerLightIntensity = lightingState.lightingApplied[2];
            lightingState.lightingPixelator.pointLightMultiplier = lightingState.lightingApplied[3];
            lightingState.lightingDungeon.PlayerLightColor = new Color(lightingState.lightingApplied[4], lightingState.lightingApplied[5],
                lightingState.lightingApplied[6], lightingState.lightingApplied[7]);
            lightingState.lightingDungeon.PlayerIsLight = lightingState.lightingAppliedPlayer;
            if (IsClient) lightingState.lightingRoom.IsDarkAndTerrifying = lightingState.lightingAppliedDark;
        }

        private void ForgetRoomLightingVisual()
        {
            lightingState.lightingRoom = null; lightingState.lightingDungeon = null; lightingState.lightingPixelator = null;
            lightingState.lightingPlayer = null; lightingState.lightingCurrent = null; lightingState.lightingSaved = null; lightingState.lightingApplied = null;
        }

        private void ClearRoomLightingVisual()
        {
            if (lightingState.lightingApplied != null)
            {
                GameManager gm = GameManager.Instance;
                // RenderSettings is global: never restore an old world's ambient into a new one.
                if (gm != null && gm.Dungeon == lightingState.lightingDungeon
                    && RenderSettings.ambientIntensity == lightingState.lightingApplied[0])
                    RenderSettings.ambientIntensity = lightingState.lightingSaved[0];
                if (lightingState.lightingDungeon != null)
                {
                    if (lightingState.lightingDungeon.PlayerLightRadius == lightingState.lightingApplied[1])
                        lightingState.lightingDungeon.PlayerLightRadius = lightingState.lightingSaved[1];
                    if (lightingState.lightingDungeon.PlayerLightIntensity == lightingState.lightingApplied[2])
                        lightingState.lightingDungeon.PlayerLightIntensity = lightingState.lightingSaved[2];
                    Color c = lightingState.lightingDungeon.PlayerLightColor;
                    if (c.r == lightingState.lightingApplied[4] && c.g == lightingState.lightingApplied[5]
                        && c.b == lightingState.lightingApplied[6] && c.a == lightingState.lightingApplied[7])
                        lightingState.lightingDungeon.PlayerLightColor = new Color(lightingState.lightingSaved[4], lightingState.lightingSaved[5],
                            lightingState.lightingSaved[6], lightingState.lightingSaved[7]);
                    if (lightingState.lightingDungeon.PlayerIsLight == lightingState.lightingAppliedPlayer)
                        lightingState.lightingDungeon.PlayerIsLight = lightingState.lightingSavedPlayer;
                }
                if (gm != null && gm.Dungeon == lightingState.lightingDungeon && lightingState.lightingPixelator != null
                    && lightingState.lightingPixelator.pointLightMultiplier == lightingState.lightingApplied[3])
                    lightingState.lightingPixelator.pointLightMultiplier = lightingState.lightingSaved[3];
                if (IsClient && lightingState.lightingRoom != null && lightingState.lightingRoom.IsDarkAndTerrifying == lightingState.lightingAppliedDark)
                    lightingState.lightingRoom.IsDarkAndTerrifying = lightingState.lightingSavedDark;
            }
            ForgetRoomLightingVisual();
        }
    }
}
