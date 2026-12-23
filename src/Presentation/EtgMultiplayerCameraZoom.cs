using UnityEngine;

namespace EtgMultiplayer
{
    internal static class CameraZoom
    {
        private static float BaselineOr(float value, float fallback)
        {
            return value >= 0.1f && value <= 10f ? value : fallback;
        }

        internal static float Normalize(float rawZoom, float hostBaseline)
        {
            float ratio = rawZoom / BaselineOr(hostBaseline, 1f);
            if (float.IsNaN(ratio) || float.IsInfinity(ratio)) return 1f;
            return Mathf.Clamp(ratio, 0.05f, 16f);
        }

        internal static bool MatchesApplied(float value, float applied)
        {
            return Mathf.Abs(value - applied) <= 0.001f;
        }

        // Each plugin owns one service. No camera, baseline or lease survives in static storage.
        internal sealed class Service
        {
            private int activeZoomLeases;
            private float hostExternalZoomBaseline = 1f;
            private float hostExternalZoomCooldownUntil;
            private float localZoomBaselineTarget = 1f;
            private float localZoomBaselineCurrent = 1f;
            private float lastAppliedZoomTarget = 1f;
            private float lastAppliedZoomCurrent = 1f;
            private bool hasAppliedZoomLease;
            private bool hasAppliedCurrentZoomLease;
            private bool hasValidLocalZoomBaseline;
            private CameraController lastBaselineCamera;

            internal int ActiveLeases { get { return activeZoomLeases; } }
            internal float NormalizeHostZoom(float rawZoom) { return Normalize(rawZoom, hostExternalZoomBaseline); }
            internal float LocalZoomBaselineTarget() { return BaselineOr(localZoomBaselineTarget, 1f); }

            internal void ObserveCamera(CameraController cam)
            {
                if (cam != lastBaselineCamera)
                {
                    lastBaselineCamera = cam;
                    hasValidLocalZoomBaseline = false;
                    hostExternalZoomCooldownUntil = 0f;
                }
            }

            internal void SampleBaseline(CameraController cam, bool specialContext)
            {
                if (specialContext)
                {
                    if (hasValidLocalZoomBaseline)
                        hostExternalZoomCooldownUntil = Time.unscaledTime + 0.6f;
                    return;
                }
                if (hasValidLocalZoomBaseline && Time.unscaledTime < hostExternalZoomCooldownUntil) return;
                if (cam.ManualControl) return;
                float oz = cam.OverrideZoomScale;
                if (oz >= 0.1f && oz <= 10f && !float.IsNaN(oz) && !float.IsInfinity(oz))
                {
                    hostExternalZoomBaseline = oz;
                    if (activeZoomLeases == 0)
                    {
                        localZoomBaselineTarget = oz;
                        localZoomBaselineCurrent = cam.CurrentZoomScale >= 0.1f && cam.CurrentZoomScale <= 10f
                            ? cam.CurrentZoomScale : oz;
                        hasValidLocalZoomBaseline = true;
                    }
                }
            }

            internal void Acquire(int leaseBit, CameraController cam)
            {
                if (cam == null) return;
                if (activeZoomLeases == 0)
                {
                    if (!hasValidLocalZoomBaseline || cam != lastBaselineCamera)
                    {
                        float oz = cam.OverrideZoomScale;
                        float cz = cam.CurrentZoomScale;
                        localZoomBaselineTarget = BaselineOr(oz, 1f);
                        localZoomBaselineCurrent = BaselineOr(cz, localZoomBaselineTarget);
                        lastBaselineCamera = cam;
                        hasValidLocalZoomBaseline = true;
                    }
                    hasAppliedZoomLease = false;
                    hasAppliedCurrentZoomLease = false;
                }
                activeZoomLeases |= leaseBit;
            }

            internal float Apply(int leaseBit, CameraController cam, float ratioTarget, float ratioCurrent,
                bool applyCurrent, bool immediate)
            {
                if (cam == null) return 1f;
                Acquire(leaseBit, cam);
                float baseTarget = LocalZoomBaselineTarget();
                float baseCurrent = BaselineOr(localZoomBaselineCurrent, baseTarget);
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
                    hasAppliedCurrentZoomLease = true;
                }
                else
                {
                    cam.OverrideZoomScale = appliedTarget;
                    if (applyCurrent)
                    {
                        cam.CurrentZoomScale = appliedCurrent;
                        hasAppliedCurrentZoomLease = true;
                    }
                }
                lastAppliedZoomTarget = appliedTarget;
                lastAppliedZoomCurrent = appliedCurrent;
                hasAppliedZoomLease = true;
                return appliedTarget;
            }

            internal void Release(int leaseBit, CameraController cam, bool immediate, bool yieldedToOtherOwner)
            {
                if ((activeZoomLeases & leaseBit) == 0) return;
                activeZoomLeases &= ~leaseBit;
                if (activeZoomLeases != 0) return;
                hostExternalZoomCooldownUntil = Time.unscaledTime + 0.6f;
                bool shouldRestore = !yieldedToOtherOwner && hasAppliedZoomLease && cam != null;
                bool restoreCurrentFlag = hasAppliedCurrentZoomLease;
                hasAppliedZoomLease = false;
                hasAppliedCurrentZoomLease = false;
                if (!shouldRestore) return;
                float restoreTarget = LocalZoomBaselineTarget();
                float restoreCurrent = BaselineOr(localZoomBaselineCurrent, restoreTarget);
                bool immediateViaPixelator = immediate && Pixelator.HasInstance && Pixelator.Instance != null;
                if (MatchesApplied(cam.OverrideZoomScale, lastAppliedZoomTarget))
                {
                    if (immediateViaPixelator)
                        cam.SetZoomScaleImmediate(restoreTarget);
                    else
                        cam.OverrideZoomScale = restoreTarget;
                }
                if (!immediateViaPixelator && restoreCurrentFlag && MatchesApplied(cam.CurrentZoomScale, lastAppliedZoomCurrent))
                    cam.CurrentZoomScale = restoreCurrent;
            }

            internal void RestoreAndClearLeases()
            {
                if (hasAppliedZoomLease && GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.MainCameraController != null)
                {
                    CameraController cam = GameManager.Instance.MainCameraController;
                    float restoreTarget = LocalZoomBaselineTarget();
                    if (MatchesApplied(cam.OverrideZoomScale, lastAppliedZoomTarget))
                        cam.OverrideZoomScale = restoreTarget;
                    if ((hasAppliedCurrentZoomLease && MatchesApplied(cam.CurrentZoomScale, lastAppliedZoomCurrent))
                        || MatchesApplied(cam.CurrentZoomScale, lastAppliedZoomTarget))
                        cam.CurrentZoomScale = BaselineOr(localZoomBaselineCurrent, restoreTarget);
                }
                activeZoomLeases = 0;
            }

            // Called after the other camera owners' resets, not before them.
            internal void FinishReset()
            {
                hasAppliedZoomLease = false;
                hasAppliedCurrentZoomLease = false;
                hasValidLocalZoomBaseline = false;
                lastBaselineCamera = null;
                hostExternalZoomCooldownUntil = Time.unscaledTime + 0.6f;
            }
        }
    }
}
