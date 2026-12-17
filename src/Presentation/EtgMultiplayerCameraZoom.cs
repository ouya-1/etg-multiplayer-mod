using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int ZoomLeaseBossIntro = 1 << 0;
        private const int ZoomLeaseBossCombat = 1 << 1;
        private const int ZoomLeaseBossDeath = 1 << 2;
        private const int ZoomLeasePastScene = 1 << 3;
        private const int ZoomLeaseRatMech = 1 << 4;
        private const int ZoomLeaseMinigame = 1 << 5;

        private sealed class CameraZoomState
        {
            internal float hostExternalZoomBaseline = 1f;
            internal float hostExternalZoomCooldownUntil;
            internal float localZoomBaselineTarget = 1f;
            internal float localZoomBaselineCurrent = 1f;
            internal float lastAppliedZoomTarget = 1f;
            internal float lastAppliedZoomCurrent = 1f;
            internal bool hasAppliedZoomLease;
            internal bool hasAppliedCurrentZoomLease;
            internal bool hasValidLocalZoomBaseline;
            internal CameraController lastBaselineCamera;
        }

        private readonly CameraZoomState cameraZoomState = new CameraZoomState();
        private int activeZoomLeases;

        private int SpecialCameraZoomContextMask(GameManager gm)
        {
            int mask = 0;
            if (gm == null) return 1 << 0;
            if (gm.IsLoadingLevel) mask |= 1 << 1;
            if (gm.IsPaused) mask |= 1 << 2;
            if (GameManager.IsBossIntro) mask |= 1 << 3;
            if (activeZoomLeases != 0) mask |= 1 << 4;
            if (clientBossIntro) mask |= 1 << 5;
            if (bossDeathView != null) mask |= 1 << 6;
            if (pastSceneActive) mask |= 1 << 7;
            if (minigameAuthority.IsActive) mask |= 1 << 8;
            if (IsParallelPunchoutActive()) mask |= 1 << 9;
            if (clientMechCameraApplied) mask |= 1 << 10;
            if (bossCombatViewLeaseApplied) mask |= 1 << 11;
            PlayerController player = gm.PrimaryPlayer;
            if (player != null && player.CurrentRoom != null && player.CurrentRoom.area != null
                && player.CurrentRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
                mask |= 1 << 12;
            if (bossChildrenRetirements != null && bossChildrenRetirements.Count > 0)
                mask |= 1 << 13;
            return mask;
        }

        private bool IsSpecialCameraZoomContextActive(GameManager gm)
        {
            return SpecialCameraZoomContextMask(gm) != 0;
        }

        private void TickCameraZoomBaseline()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.MainCameraController == null) return;
            CameraController cam = gm.MainCameraController;
            if (cam != cameraZoomState.lastBaselineCamera)
            {
                cameraZoomState.lastBaselineCamera = cam;
                cameraZoomState.hasValidLocalZoomBaseline = false;
                cameraZoomState.hostExternalZoomCooldownUntil = 0f;
            }
            if (IsSpecialCameraZoomContextActive(gm))
            {
                if (cameraZoomState.hasValidLocalZoomBaseline)
                    cameraZoomState.hostExternalZoomCooldownUntil = Time.unscaledTime + 0.6f;
                return;
            }
            if (cameraZoomState.hasValidLocalZoomBaseline && Time.unscaledTime < cameraZoomState.hostExternalZoomCooldownUntil) return;
            if (cam.ManualControl) return;
            float oz = cam.OverrideZoomScale;
            if (oz >= 0.1f && oz <= 10f && !float.IsNaN(oz) && !float.IsInfinity(oz))
            {
                cameraZoomState.hostExternalZoomBaseline = oz;
                if (activeZoomLeases == 0)
                {
                    cameraZoomState.localZoomBaselineTarget = oz;
                    cameraZoomState.localZoomBaselineCurrent = cam.CurrentZoomScale >= 0.1f && cam.CurrentZoomScale <= 10f
                        ? cam.CurrentZoomScale : oz;
                    cameraZoomState.hasValidLocalZoomBaseline = true;
                }
            }
        }

        private float NormalizeHostZoom(float rawZoom)
        {
            float denom = cameraZoomState.hostExternalZoomBaseline;
            if (denom < 0.1f || denom > 10f || float.IsNaN(denom) || float.IsInfinity(denom)) denom = 1f;
            float ratio = rawZoom / denom;
            if (float.IsNaN(ratio) || float.IsInfinity(ratio)) return 1f;
            return Mathf.Clamp(ratio, 0.05f, 16f);
        }

        private float LocalZoomBaselineTarget()
        {
            return cameraZoomState.localZoomBaselineTarget >= 0.1f && cameraZoomState.localZoomBaselineTarget <= 10f ? cameraZoomState.localZoomBaselineTarget : 1f;
        }

        private void AcquireZoomLease(int leaseBit, CameraController cam)
        {
            if (cam == null) return;
            if (activeZoomLeases == 0)
            {
                if (!cameraZoomState.hasValidLocalZoomBaseline || cam != cameraZoomState.lastBaselineCamera)
                {
                    float oz = cam.OverrideZoomScale;
                    float cz = cam.CurrentZoomScale;
                    cameraZoomState.localZoomBaselineTarget = (oz >= 0.1f && oz <= 10f) ? oz : 1f;
                    cameraZoomState.localZoomBaselineCurrent = (cz >= 0.1f && cz <= 10f) ? cz : cameraZoomState.localZoomBaselineTarget;
                    cameraZoomState.lastBaselineCamera = cam;
                    cameraZoomState.hasValidLocalZoomBaseline = true;
                }
                cameraZoomState.hasAppliedZoomLease = false;
                cameraZoomState.hasAppliedCurrentZoomLease = false;
            }
            activeZoomLeases |= leaseBit;
        }

        private float ApplyZoomLeaseRelative(int leaseBit, CameraController cam, float ratioTarget, float ratioCurrent,
            bool applyCurrent, bool immediate)
        {
            if (cam == null) return 1f;
            AcquireZoomLease(leaseBit, cam);
            float baseTarget = LocalZoomBaselineTarget();
            float baseCurrent = (cameraZoomState.localZoomBaselineCurrent >= 0.1f && cameraZoomState.localZoomBaselineCurrent <= 10f)
                ? cameraZoomState.localZoomBaselineCurrent : baseTarget;
            float minBound = Mathf.Min(0.2f, baseTarget);
            float maxBound = Mathf.Max(4f, baseTarget);
            float appliedTarget = Mathf.Clamp(baseTarget * ratioTarget, minBound, maxBound);
            float appliedCurrent = Mathf.Clamp(baseCurrent * ratioCurrent, minBound, maxBound);
            if (immediate)
            {
                if (Pixelator.HasInstance && Pixelator.Instance != null)
                    cam.SetZoomScaleImmediate(appliedTarget);
                else
                {
                    cam.OverrideZoomScale = appliedTarget;
                    cam.CurrentZoomScale = appliedTarget;
                }
                appliedCurrent = appliedTarget;
                cameraZoomState.hasAppliedCurrentZoomLease = true;
            }
            else
            {
                cam.OverrideZoomScale = appliedTarget;
                if (applyCurrent)
                {
                    cam.CurrentZoomScale = appliedCurrent;
                    cameraZoomState.hasAppliedCurrentZoomLease = true;
                }
            }
            cameraZoomState.lastAppliedZoomTarget = appliedTarget;
            cameraZoomState.lastAppliedZoomCurrent = appliedCurrent;
            cameraZoomState.hasAppliedZoomLease = true;
            return appliedTarget;
        }

        private void ReleaseZoomLease(int leaseBit, CameraController cam, bool immediate, bool yieldedToOtherOwner)
        {
            if ((activeZoomLeases & leaseBit) == 0) return;
            activeZoomLeases &= ~leaseBit;
            if (activeZoomLeases != 0) return;
            cameraZoomState.hostExternalZoomCooldownUntil = Time.unscaledTime + 0.6f;
            bool shouldRestore = !yieldedToOtherOwner && cameraZoomState.hasAppliedZoomLease && cam != null;
            bool restoreCurrentFlag = cameraZoomState.hasAppliedCurrentZoomLease;
            cameraZoomState.hasAppliedZoomLease = false;
            cameraZoomState.hasAppliedCurrentZoomLease = false;
            if (!shouldRestore) return;
            float restoreTarget = LocalZoomBaselineTarget();
            float restoreCurrent = (cameraZoomState.localZoomBaselineCurrent >= 0.1f && cameraZoomState.localZoomBaselineCurrent <= 10f)
                ? cameraZoomState.localZoomBaselineCurrent : restoreTarget;
            bool immediateViaPixelator = immediate && Pixelator.HasInstance && Pixelator.Instance != null;
            if (Mathf.Abs(cam.OverrideZoomScale - cameraZoomState.lastAppliedZoomTarget) <= 0.001f)
            {
                if (immediateViaPixelator)
                    cam.SetZoomScaleImmediate(restoreTarget);
                else
                    cam.OverrideZoomScale = restoreTarget;
            }
            if (!immediateViaPixelator && restoreCurrentFlag && Mathf.Abs(cam.CurrentZoomScale - cameraZoomState.lastAppliedZoomCurrent) <= 0.001f)
                cam.CurrentZoomScale = restoreCurrent;
        }

        private void ResetCameraZoomLeases()
        {
            if (clientMechCameraApplied) ReleaseClientMechCamera();
            if (bossCombatViewLeaseApplied)
                ReleaseBossCombatViewLease(GameManager.HasInstance ? GameManager.Instance : null, false);
            if (cameraZoomState.hasAppliedZoomLease && GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.MainCameraController != null)
            {
                CameraController cam = GameManager.Instance.MainCameraController;
                float restoreTarget = LocalZoomBaselineTarget();
                if (Mathf.Abs(cam.OverrideZoomScale - cameraZoomState.lastAppliedZoomTarget) <= 0.001f)
                    cam.OverrideZoomScale = restoreTarget;
                if ((cameraZoomState.hasAppliedCurrentZoomLease && Mathf.Abs(cam.CurrentZoomScale - cameraZoomState.lastAppliedZoomCurrent) <= 0.001f)
                    || Mathf.Abs(cam.CurrentZoomScale - cameraZoomState.lastAppliedZoomTarget) <= 0.001f)
                {
                    float restoreCurrent = (cameraZoomState.localZoomBaselineCurrent >= 0.1f && cameraZoomState.localZoomBaselineCurrent <= 10f)
                        ? cameraZoomState.localZoomBaselineCurrent : restoreTarget;
                    cam.CurrentZoomScale = restoreCurrent;
                }
            }
            activeZoomLeases = 0;
            bossRoomViewLease.ResetCombatView();
            clientMechCameraApplied = false;
            cameraZoomState.hasAppliedZoomLease = false;
            cameraZoomState.hasAppliedCurrentZoomLease = false;
            cameraZoomState.hasValidLocalZoomBaseline = false;
            cameraZoomState.lastBaselineCamera = null;
            cameraZoomState.hostExternalZoomCooldownUntil = Time.unscaledTime + 0.6f;
        }
    }
}
