using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private Dungeon lightingDungeon;
        private Pixelator lightingPixelator;
        private RoomHandler lightingRoom, lightingSuppressedRoom;
        private PlayerController lightingPlayer;
        private float[] lightingCurrent, lightingSaved, lightingApplied;
        private bool lightingSavedDark, lightingSavedPlayer, lightingAppliedDark, lightingAppliedPlayer;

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
            if (lightingRoom != null && (lightingRoom != room || lightingDungeon != gm.Dungeon
                || lightingPixelator != Pixelator.Instance || lightingPlayer != player))
                ClearRoomLightingVisual();
            if (lightingSuppressedRoom != room) lightingSuppressedRoom = null;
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
                lightingSuppressedRoom = null;
                if (lightingRoom != null) ClearRoomLightingVisual();
                else if (IsClient && room.IsDarkAndTerrifying) room.IsDarkAndTerrifying = false;
                return;
            }
            if (lightingSuppressedRoom == room) return;
            if (lightingRoom == null)
            {
                if (!active) return;
                lightingDungeon = gm.Dungeon; lightingPixelator = Pixelator.Instance;
                lightingRoom = room; lightingPlayer = player;
                lightingCurrent = new float[8]; lightingSaved = new float[8]; lightingApplied = new float[8];
                ReadLighting(lightingDungeon, lightingPixelator, lightingSaved);
                lightingSavedDark = room.IsDarkAndTerrifying;
                lightingSavedPlayer = lightingDungeon.PlayerIsLight;
            }
            else
            {
                ReadLighting(lightingDungeon, lightingPixelator, lightingCurrent);
                bool changed = (IsClient && lightingRoom.IsDarkAndTerrifying != lightingAppliedDark)
                    || lightingDungeon.PlayerIsLight != lightingAppliedPlayer;
                for (int i = 0; i < lightingCurrent.Length; i++) changed |= lightingCurrent[i] != lightingApplied[i];
                if (changed)
                {
                    ClearRoomLightingVisual();
                    lightingSuppressedRoom = room;
                    return;
                }
            }
            for (int i = 0; i < 8; i++) lightingApplied[i] = BitConverter.ToSingle(frame, 20 + i * 4);
            lightingAppliedDark = (frame[5] & RoomLightingWire.Dark) != 0;
            lightingAppliedPlayer = (frame[5] & RoomLightingWire.PlayerLight) != 0;
            RenderSettings.ambientIntensity = lightingApplied[0];
            lightingDungeon.PlayerLightRadius = lightingApplied[1];
            lightingDungeon.PlayerLightIntensity = lightingApplied[2];
            lightingPixelator.pointLightMultiplier = lightingApplied[3];
            lightingDungeon.PlayerLightColor = new Color(lightingApplied[4], lightingApplied[5],
                lightingApplied[6], lightingApplied[7]);
            lightingDungeon.PlayerIsLight = lightingAppliedPlayer;
            if (IsClient) lightingRoom.IsDarkAndTerrifying = lightingAppliedDark;
        }

        private void ForgetRoomLightingVisual()
        {
            lightingRoom = null; lightingDungeon = null; lightingPixelator = null;
            lightingPlayer = null; lightingCurrent = null; lightingSaved = null; lightingApplied = null;
        }

        private void ClearRoomLightingVisual()
        {
            if (lightingApplied != null)
            {
                GameManager gm = GameManager.Instance;
                // RenderSettings is global: never restore an old world's ambient into a new one.
                if (gm != null && gm.Dungeon == lightingDungeon
                    && RenderSettings.ambientIntensity == lightingApplied[0])
                    RenderSettings.ambientIntensity = lightingSaved[0];
                if (lightingDungeon != null)
                {
                    if (lightingDungeon.PlayerLightRadius == lightingApplied[1])
                        lightingDungeon.PlayerLightRadius = lightingSaved[1];
                    if (lightingDungeon.PlayerLightIntensity == lightingApplied[2])
                        lightingDungeon.PlayerLightIntensity = lightingSaved[2];
                    Color c = lightingDungeon.PlayerLightColor;
                    if (c.r == lightingApplied[4] && c.g == lightingApplied[5]
                        && c.b == lightingApplied[6] && c.a == lightingApplied[7])
                        lightingDungeon.PlayerLightColor = new Color(lightingSaved[4], lightingSaved[5],
                            lightingSaved[6], lightingSaved[7]);
                    if (lightingDungeon.PlayerIsLight == lightingAppliedPlayer)
                        lightingDungeon.PlayerIsLight = lightingSavedPlayer;
                }
                if (gm != null && gm.Dungeon == lightingDungeon && lightingPixelator != null
                    && lightingPixelator.pointLightMultiplier == lightingApplied[3])
                    lightingPixelator.pointLightMultiplier = lightingSaved[3];
                if (IsClient && lightingRoom != null && lightingRoom.IsDarkAndTerrifying == lightingAppliedDark)
                    lightingRoom.IsDarkAndTerrifying = lightingSavedDark;
            }
            ForgetRoomLightingVisual();
        }
    }
}
