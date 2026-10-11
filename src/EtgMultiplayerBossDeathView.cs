using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string BossDeathViewReason = "etgm-boss-death-view";
        private uint bossDeathViewSequence;
        private BossDeathViewStream bossDeathView;
        private CameraController bossDeathCamera;
        private Pixelator bossDeathPixelator;
        private PlayerController bossDeathPlayer;
        private GameUIRoot bossDeathUi;
        private GameManager bossDeathManager;
        private bool bossDeathSavedManual, bossDeathSavedPause, bossDeathViewLocked;
        private Vector3 bossDeathSavedPosition, bossDeathAppliedPosition;
        private float bossDeathSavedZoom, bossDeathSavedCurrentZoom, bossDeathSavedFade;
        private float bossDeathAppliedZoom, bossDeathAppliedCurrentZoom, bossDeathAppliedFade;
        private Color bossDeathSavedColor, bossDeathAppliedColor;

        private void BeginBossDeathView(int id, AIActor actor)
        {
            if (bossDeathView != null || actor == null) return;
            var room = actor.ParentRoom;
            if (room == null)
            {
                // Replicas are instantiated without ConfigureOnPlacement: they must not be
                // registered as native enemies just to authorize a display-only death view.
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null) return;
                Vector3 position = actor.transform.position;
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
                // GetAbsoluteRoomFromPosition otherwise selects the nearest room even outside
                // the dungeon. A missing/out-of-bounds replica must not take over that camera.
                if (!gm.Dungeon.data.CheckInBoundsAndValid(cell)) return;
                room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            }
            if (room == null) return;
            IntVector2 origin = room.area.basePosition;
            bossDeathView = new BossDeathViewStream(id, origin.x, origin.y, Time.unscaledTime);
            LogBoth("boss death view authorized id=" + id + " room=" + origin.x + "," + origin.y
                + " roomSource=" + (actor.ParentRoom != null ? "native" : "replica-position"));
        }

        private void BroadcastBossDeathView(int id, BossChildrenRetirement retirement)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.MainCameraController == null || !Pixelator.HasInstance) return;
            CameraController camera = gm.MainCameraController;
            Pixelator pixelator = Pixelator.Instance;
            bool locked = gm.PrimaryPlayer != null
                && gm.PrimaryPlayer.CurrentInputState == PlayerInputState.NoInput;
            // The actor disappears before the native white fade and input lock finish.
            if (retirement.lifetime.Ended && pixelator.fade >= 1f && !locked) retirement.viewEnded = true;
            byte[] packet = new byte[BossDeathViewWire.Size];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = BossDeathViewWire.MsgBossDeathView;
            packet[5] = retirement.viewEnded ? (byte)0
                : (byte)(BossDeathViewWire.Active | (locked ? BossDeathViewWire.Locked : 0));
            packet[7] = ProtocolRevision;
            if (++bossDeathViewSequence == 0) bossDeathViewSequence++;
            Array.Copy(BitConverter.GetBytes(bossDeathViewSequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes((ushort)id), 0, packet, 12, 2);
            Array.Copy(BitConverter.GetBytes(retirement.room.x), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(retirement.room.y), 0, packet, 20, 4);
            Vector3 position = camera.transform.position;
            float[] values = { position.x, position.y, camera.OverrideZoomScale, camera.CurrentZoomScale, pixelator.fade };
            for (int n = 0; n < values.Length; n++)
                Array.Copy(BitConverter.GetBytes(values[n]), 0, packet, 24 + n * 4, 4);
            Color32 color = pixelator.FadeColor;
            packet[44] = color.r; packet[45] = color.g; packet[46] = color.b; packet[47] = color.a;
            if (BossDeathViewWire.Valid(packet, ProtocolRevision)) BroadcastWorldPacket(packet);
        }

        private void HandleBossDeathView(byte[] packet)
        {
            if (!IsClient || bossDeathView == null) return;
            bool first = bossDeathView.Frame == null;
            if (bossDeathView.Accept(packet, ProtocolRevision, Time.unscaledTime) && first)
                LogBoth("boss death view first frame id=" + bossDeathView.Id
                    + " sequence=" + BitConverter.ToUInt32(packet, 8));
        }

        private void SetBossDeathViewLocked(bool locked)
        {
            if (bossDeathViewLocked == locked) return;
            bossDeathViewLocked = locked;
            if (bossDeathPlayer != null)
            {
                if (locked) bossDeathPlayer.SetInputOverride(BossDeathViewReason);
                else bossDeathPlayer.ClearInputOverride(BossDeathViewReason);
            }
            if (bossDeathManager != null) bossDeathManager.PreventPausing = locked || bossDeathSavedPause;
            if (bossDeathUi != null)
            {
                if (locked) bossDeathUi.HideCoreUI(BossDeathViewReason);
                else bossDeathUi.ShowCoreUI(BossDeathViewReason);
                bossDeathUi.ToggleLowerPanels(!locked, false, BossDeathViewReason);
            }
        }

        private void TickBossDeathView()
        {
            if (bossDeathView == null) return;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (!IsClient || !sessionStarted || bossDeathView.Finished(Time.unscaledTime)
                || gm == null || gm.IsLoadingLevel || player == null || player.CurrentRoom == null
                || player.CurrentRoom.area.basePosition != new IntVector2(bossDeathView.RoomX, bossDeathView.RoomY)
                || GameManager.IsBossIntro)
            {
                ClearBossDeathView();
                return;
            }
            byte[] packet = bossDeathView.Frame;
            if (packet == null || gm.MainCameraController == null || !Pixelator.HasInstance) return;
            if (bossDeathCamera == null)
            {
                bossDeathManager = gm; bossDeathPlayer = player; bossDeathUi = GameUIRoot.Instance;
                bossDeathSavedPause = gm.PreventPausing;
                bossDeathCamera = gm.MainCameraController; bossDeathPixelator = Pixelator.Instance;
                bossDeathSavedManual = bossDeathCamera.ManualControl;
                bossDeathSavedPosition = bossDeathCamera.OverridePosition;
                bossDeathSavedZoom = bossDeathCamera.OverrideZoomScale;
                bossDeathSavedCurrentZoom = bossDeathCamera.CurrentZoomScale;
                bossDeathSavedFade = bossDeathPixelator.fade; bossDeathSavedColor = bossDeathPixelator.FadeColor;
            }
            if (bossDeathCamera != gm.MainCameraController || bossDeathPixelator != Pixelator.Instance
                || bossDeathPlayer != player) { ClearBossDeathView(); return; }
            bossDeathAppliedPosition = new Vector3(BitConverter.ToSingle(packet, 24),
                BitConverter.ToSingle(packet, 28), bossDeathCamera.transform.position.z);
            bossDeathAppliedZoom = BitConverter.ToSingle(packet, 32);
            bossDeathAppliedCurrentZoom = BitConverter.ToSingle(packet, 36);
            bossDeathAppliedFade = BitConverter.ToSingle(packet, 40);
            bossDeathAppliedColor = new Color32(packet[44], packet[45], packet[46], packet[47]);
            // Manual control already bypasses tracking; leave its private tracking state untouched.
            bossDeathCamera.SetManualControl(true, false);
            bossDeathCamera.OverridePosition = bossDeathAppliedPosition;
            bossDeathCamera.OverrideZoomScale = bossDeathAppliedZoom;
            bossDeathCamera.CurrentZoomScale = bossDeathAppliedCurrentZoom;
            bossDeathPixelator.fade = bossDeathAppliedFade;
            bossDeathPixelator.FadeColor = bossDeathAppliedColor;
            SetBossDeathViewLocked((packet[5] & BossDeathViewWire.Locked) != 0);
        }

        private void ClearBossDeathView()
        {
            SetBossDeathViewLocked(false);
            // A loading fade or a newer local camera owner must not be overwritten on cleanup.
            if (bossDeathCamera != null && bossDeathCamera.ManualControl
                && bossDeathCamera.OverridePosition == bossDeathAppliedPosition)
            {
                bossDeathCamera.SetManualControl(bossDeathSavedManual, false);
                bossDeathCamera.OverridePosition = bossDeathSavedPosition;
                if (bossDeathCamera.OverrideZoomScale == bossDeathAppliedZoom)
                    bossDeathCamera.OverrideZoomScale = bossDeathSavedZoom;
                if (bossDeathCamera.CurrentZoomScale == bossDeathAppliedCurrentZoom)
                    bossDeathCamera.CurrentZoomScale = bossDeathSavedCurrentZoom;
            }
            if (bossDeathPixelator != null && bossDeathPixelator.fade == bossDeathAppliedFade
                && bossDeathPixelator.FadeColor == bossDeathAppliedColor)
            {
                bossDeathPixelator.fade = bossDeathSavedFade;
                bossDeathPixelator.FadeColor = bossDeathSavedColor;
            }
            bossDeathView = null; bossDeathCamera = null; bossDeathPixelator = null;
            bossDeathPlayer = null; bossDeathUi = null; bossDeathManager = null;
        }
    }
}
