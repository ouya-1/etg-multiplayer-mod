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
        private float[] lightingSaved, lightingApplied;
        private bool lightingSavedDark, lightingSavedPlayer, lightingAppliedDark, lightingAppliedPlayer;
        private object lightingLocalGeneration;

        private static float[] ReadLighting(Dungeon dungeon, Pixelator pixelator)
        {
            Color c = dungeon.PlayerLightColor;
            return new float[] { RenderSettings.ambientIntensity, dungeon.PlayerLightRadius,
                dungeon.PlayerLightIntensity, pixelator.pointLightMultiplier, c.r, c.g, c.b, c.a };
        }

        private void TickRoomLightingVisual()
        {
            GameManager gm = GameManager.Instance;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            RoomHandler room = player == null ? null : player.CurrentRoom;
            if (!IsClient || !sessionStarted || gm == null || gm.IsLoadingLevel
                || gm.Dungeon == null || room == null || room.area == null || !Pixelator.HasInstance)
            { ClearRoomLightingVisual(); return; }
            if (lightingRoom != null && (lightingRoom != room || lightingDungeon != gm.Dungeon
                || lightingPixelator != Pixelator.Instance || lightingPlayer != player))
                ClearRoomLightingVisual();
            if (lightingSuppressedRoom != room) lightingSuppressedRoom = null;
            if (lightingLocalGeneration != null) { ClearRoomLightingVisual(); return; }
            RoomLightingStream stream;
            byte[] frame;
            if (!roomLightingStreams.TryGetValue(NetworkRoomKey(room.area.basePosition), out stream)
                || !stream.TryGet(Time.unscaledTime, out frame))
            { ClearRoomLightingVisual(); return; }
            bool active = (frame[5] & RoomLightingWire.Active) != 0;
            if (!active) lightingSuppressedRoom = null;
            if (lightingSuppressedRoom == room) return;
            if (lightingRoom == null)
            {
                if (!active) return;
                lightingDungeon = gm.Dungeon; lightingPixelator = Pixelator.Instance;
                lightingRoom = room; lightingPlayer = player;
                lightingSaved = ReadLighting(lightingDungeon, lightingPixelator);
                lightingSavedDark = room.IsDarkAndTerrifying;
                lightingSavedPlayer = lightingDungeon.PlayerIsLight;
            }
            else
            {
                float[] current = ReadLighting(lightingDungeon, lightingPixelator);
                bool changed = lightingRoom.IsDarkAndTerrifying != lightingAppliedDark
                    || lightingDungeon.PlayerIsLight != lightingAppliedPlayer;
                for (int i = 0; i < current.Length; i++) changed |= current[i] != lightingApplied[i];
                if (changed)
                {
                    ClearRoomLightingVisual();
                    lightingSuppressedRoom = room;
                    return;
                }
            }
            lightingApplied = new float[8];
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
            lightingRoom.IsDarkAndTerrifying = lightingAppliedDark;
            // A terminal carries the native recovered values, not our pre-effect defaults.
            if (!active) ForgetRoomLightingVisual();
        }

        private void ForgetRoomLightingVisual()
        {
            lightingRoom = null; lightingDungeon = null; lightingPixelator = null;
            lightingPlayer = null; lightingSaved = null; lightingApplied = null;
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
                if (lightingRoom != null && lightingRoom.IsDarkAndTerrifying == lightingAppliedDark)
                    lightingRoom.IsDarkAndTerrifying = lightingSavedDark;
            }
            ForgetRoomLightingVisual();
        }
    }
}
