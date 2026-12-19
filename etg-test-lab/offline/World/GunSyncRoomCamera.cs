using System;
using System.Globalization;
using System.IO;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

// gun-sync room-wide screenshot camera (#263 camera addendum).  This is an observation layer
// only: it drives CameraController's position/zoom in LateUpdate and records the resulting
// geometry.  It never touches hits, collision, damage, permission or product state.  The
// behaviour is an adaptation of tests/RealPlayRoomCamera.cs to the GunSyncFixture partial
// class (same formula/gate/restore semantics, no cross-class reference).
public sealed partial class GunSyncFixture
{
    public sealed class GunSyncRoomCameraState
    {
        public Vector3 Position;
        public float Zoom, CurrentZoom;
        public bool Manual, Lerping;
        public RoomHandler Room;
    }

    private bool gunSyncRoomCameraEnabled;
    private CameraController gunSyncRoomCameraApplied;
    private StreamWriter gunSyncRoomCameraTrace;
    private StreamWriter gunSyncRoomCameraGateTrace;
    private StreamWriter gunSyncRoomCameraCaptureTrace;
    private float gunSyncRoomCameraRecordAt;
    private RoomHandler gunSyncRoomCameraRecordedRoom;
    private int gunSyncRoomCameraGateFrame = -1;
    private int gunSyncRoomCameraCompletedFrame = -1;
    private int gunSyncRoomCameraCaptureRows;
    private string gunSyncRoomCameraDeniedReason = "";
    private float gunSyncCameraZoom, gunSyncCameraViewWidth, gunSyncCameraViewHeight;
    private float gunSyncCameraRectWidth = 1f, gunSyncCameraRectHeight = 1f;
    private int gunSyncCameraMacroWidth, gunSyncCameraMacroHeight;
    private int gunSyncCameraAppliedFrames, gunSyncCameraDeniedFrames;
    private bool gunSyncCameraCornersInside, gunSyncCameraBlackBars;
    private string gunSyncCameraPostFx = "";
    private readonly GunSyncRoomCameraState gunSyncRoomCameraState = new GunSyncRoomCameraState();

    private void InstallGunSyncRoomCamera(Harmony harmony)
    {
        gunSyncRoomCameraEnabled = request != null && request.cameraView == "room";
        if (!gunSyncRoomCameraEnabled) return;
        gunSyncRoomCameraTrace = new StreamWriter(Path.Combine(output, "room-camera.tsv"));
        gunSyncRoomCameraTrace.AutoFlush = true;
        gunSyncRoomCameraTrace.WriteLine("frame\tseconds\troomX\troomY\twidth\theight\tcenterX\tcenterY\tzoom\tviewWidth\tviewHeight\tcornersInside");
        gunSyncRoomCameraGateTrace = new StreamWriter(Path.Combine(output, "room-camera-gate.tsv"));
        gunSyncRoomCameraGateTrace.WriteLine("frame\tseconds\tapplied\tdeniedReason\tmanualControl\tzoom\tviewWidth\tviewHeight\toverridePosition\tphase\tcameraPosition\trectWidth\trectHeight\tmacroWidth\tmacroHeight");
        gunSyncRoomCameraCaptureTrace = new StreamWriter(Path.Combine(output, "room-camera-capture.tsv"));
        gunSyncRoomCameraCaptureTrace.AutoFlush = true;
        gunSyncRoomCameraCaptureTrace.WriteLine("request\tframe\tseconds\timage\tzoom\tviewWidth\tviewHeight\trectWidth\trectHeight\tmacroWidth\tmacroHeight\towner\tcornersInside");
        harmony.Patch(AccessTools.Method(typeof(CameraController), "LateUpdate"),
            prefix: new HarmonyMethod(typeof(GunSyncFixture), "GunSyncRoomCameraPrefix"),
            finalizer: new HarmonyMethod(typeof(GunSyncFixture), "GunSyncRoomCameraFinalizer"));
        harmony.Patch(AccessTools.Method(typeof(Pixelator), "CheckSize"),
            finalizer: new HarmonyMethod(typeof(GunSyncFixture), "GunSyncRoomRenderSizeFinalizer"));
        Note("camera-view", "room; whole-room zoom/alignment is observation-only; native letterbox kept");
    }

    private static float GunSyncRoomZoom(float width, float height, float aspect, float nativeHeight)
    {
        if (width <= 0f || height <= 0f || aspect <= 0f || nativeHeight <= 0f
            || float.IsNaN(width + height + aspect + nativeHeight)
            || float.IsInfinity(width + height + aspect + nativeHeight))
            throw new InvalidOperationException("Invalid room camera dimensions");
        // Four world units include walls, sprite height and macro-pixel rounding.
        float requiredHeight = Mathf.Max(height + 4f, (width + 4f) / aspect);
        return Mathf.Min(1f, nativeHeight / requiredHeight);
    }

    private bool GunSyncRoomCameraAllowed(CameraController controller)
    {
        if (!gunSyncRoomCameraEnabled || request == null || !GameManager.HasInstance) return false;
        GameManager gm = GameManager.Instance;
        PlayerController primary = gm.PrimaryPlayer;
        return gm.MainCameraController == controller && gm.Dungeon != null
            && !gm.IsLoadingLevel && !gm.IsPaused && !GameManager.IsBossIntro && !gm.IsFoyer
            && Pixelator.HasInstance && Time.timeScale > 0f
            && primary != null && primary.CurrentRoom != null && primary.healthHaver != null
            && !primary.healthHaver.IsDead && !primary.IsInputOverridden
            && !controller.ManualControl && controller.Camera != null && controller.Camera.orthographic;
    }

    // Same gate as GunSyncRoomCameraAllowed, reported as the first failing reason so a denied
    // screenshot can be attributed instead of guessed.
    private string GunSyncRoomCameraDeniedReason(CameraController controller)
    {
        if (!gunSyncRoomCameraEnabled || !GameManager.HasInstance) return "disabled";
        GameManager gm = GameManager.Instance;
        PlayerController primary = gm.PrimaryPlayer;
        if (gm.MainCameraController != controller) return "secondary-camera";
        if (gm.Dungeon == null) return "no-dungeon";
        if (gm.IsLoadingLevel) return "loading";
        if (gm.IsPaused) return "paused";
        if (GameManager.IsBossIntro) return "boss-intro";
        if (gm.IsFoyer) return "foyer";
        if (!Pixelator.HasInstance) return "no-pixelator";
        if (!(Time.timeScale > 0f)) return "frozen";
        if (primary == null) return "no-player";
        if (primary.CurrentRoom == null) return "no-room";
        if (primary.healthHaver == null) return "no-health";
        if (primary.healthHaver.IsDead) return "dead";
        if (primary.IsInputOverridden) return "input-override";
        if (controller.ManualControl) return "manual-control";
        if (controller.Camera == null) return "no-camera";
        if (!controller.Camera.orthographic) return "not-orthographic";
        return "";
    }

    public static void GunSyncRoomCameraPrefix(CameraController __instance,
        ref bool ___m_manualControl, ref bool ___m_isLerpingToManualControl,
        out GunSyncRoomCameraState __state)
    {
        __state = null;
        GunSyncFixture p = instance;
        if (p == null) return;
        // Return the prior render size to the native controller before testing cinematic ownership.
        if (p.gunSyncRoomCameraApplied == __instance)
        {
            float nativeTarget = __instance.OverrideZoomScale;
            __instance.SetZoomScaleImmediate(__instance.CurrentZoomScale);
            __instance.OverrideZoomScale = nativeTarget;
            p.gunSyncRoomCameraApplied = null;
        }
        if (!p.GunSyncRoomCameraAllowed(__instance))
        {
            p.gunSyncRoomCameraDeniedReason = p.GunSyncRoomCameraDeniedReason(__instance);
            if (p.gunSyncRoomCameraGateFrame != Time.frameCount)
            {
                p.gunSyncRoomCameraGateFrame = Time.frameCount;
                p.gunSyncCameraDeniedFrames++;
                p.RecordGunSyncRoomCameraGate(__instance, false, "prefix");
            }
            return;
        }
        RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
        float zoom = GunSyncRoomZoom(room.area.dimensions.x, room.area.dimensions.y,
            __instance.Camera.aspect, BraveCameraUtility.V_PIXELS / 16f);
        if (BraveCameraUtility.V_PIXELS / zoom > 4096f
            || BraveCameraUtility.H_PIXELS / zoom > 4096f)
            throw new InvalidOperationException("Room camera render target exceeds 4096 pixels");
        __state = p.gunSyncRoomCameraState;
        __state.Position = __instance.OverridePosition;
        __state.Zoom = __instance.OverrideZoomScale;
        __state.CurrentZoom = __instance.CurrentZoomScale;
        __state.Manual = ___m_manualControl;
        __state.Lerping = ___m_isLerpingToManualControl;
        __state.Room = room;
        ___m_manualControl = true;
        ___m_isLerpingToManualControl = false;
        Vector2 center = room.area.UnitCenter;
        __instance.OverridePosition = new Vector3(center.x, center.y, __state.Position.z);
        __instance.SetZoomScaleImmediate(zoom);
        __instance.Camera.orthographicSize = Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL / 32f;
        p.gunSyncRoomCameraApplied = __instance;
        if (p.gunSyncRoomCameraGateFrame != Time.frameCount)
        {
            p.gunSyncRoomCameraGateFrame = Time.frameCount;
            p.gunSyncRoomCameraDeniedReason = "";
            p.gunSyncCameraAppliedFrames++;
            p.RecordGunSyncRoomCameraGate(__instance, true, "prefix");
        }
    }

    public static Exception GunSyncRoomCameraFinalizer(CameraController __instance,
        ref bool ___m_manualControl, ref bool ___m_isLerpingToManualControl,
        GunSyncRoomCameraState __state, Exception __exception)
    {
        try
        {
            GunSyncFixture p = instance;
            if (p != null && p.gunSyncRoomCameraEnabled && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == __instance)
            {
                p.gunSyncRoomCameraCompletedFrame = Time.frameCount;
                p.RecordGunSyncRoomCameraGate(__instance, __state != null,
                    __exception == null ? "finalizer" : "exception");
            }
            if (__state == null) return __exception;
            if (__exception == null && instance != null)
                instance.RecordGunSyncRoomCamera(__instance, __state.Room);
        }
        finally
        {
            // Keep this frame's render pose/size, but never leave a native manual-control lease behind.
            if (__state != null)
            {
                __instance.OverridePosition = __state.Position;
                __instance.OverrideZoomScale = __state.Zoom;
                __instance.CurrentZoomScale = __state.CurrentZoom;
                ___m_manualControl = __state.Manual;
                ___m_isLerpingToManualControl = __state.Lerping;
            }
        }
        return __exception;
    }

    // Pixelator sets the camera size again while rendering.  LateUpdate and request-time traces alone
    // cannot establish which geometry a later window capture actually displayed.
    public static Exception GunSyncRoomRenderSizeFinalizer(Pixelator __instance, Exception __exception)
    {
        GunSyncFixture p = instance;
        if (p == null || !p.gunSyncRoomCameraEnabled || !GameManager.HasInstance
            || !Pixelator.HasInstance || __instance != Pixelator.Instance) return __exception;
        try
        {
            CameraController controller = GameManager.Instance.MainCameraController;
            if (controller != null)
                p.RecordGunSyncRoomCameraGate(controller, p.gunSyncRoomCameraApplied == controller,
                    __exception == null ? "render-size" : "render-size-exception");
        }
        catch (Exception) { } // Observation failure must not replace the native rendering outcome.
        return __exception;
    }

    private void RecordGunSyncRoomCameraGate(CameraController controller, bool applied, string hookPhase)
    {
        if (gunSyncRoomCameraGateTrace == null) return;
        Camera camera = controller != null ? controller.Camera : null;
        string overridePosition = controller != null ? CamVector(controller.OverridePosition) : "";
        string cameraPosition = camera != null ? CamVector(camera.transform.position) : "";
        gunSyncRoomCameraGateTrace.WriteLine(String.Join("\t", new string[] {
            Time.frameCount.ToString(), F(Time.realtimeSinceStartup), applied.ToString(),
            applied ? "" : gunSyncRoomCameraDeniedReason,
            controller != null ? controller.ManualControl.ToString() : "",
            controller != null ? F(controller.CurrentZoomScale) : "",
            camera != null ? F(2f * camera.orthographicSize * camera.aspect) : "",
            camera != null ? F(2f * camera.orthographicSize) : "",
            overridePosition, hookPhase, cameraPosition,
            camera != null ? F(camera.rect.width) : "",
            camera != null ? F(camera.rect.height) : "",
            Pixelator.HasInstance ? Pixelator.Instance.NUM_MACRO_PIXELS_HORIZONTAL.ToString() : "",
            Pixelator.HasInstance ? Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL.ToString() : ""
        }));
        if (Time.frameCount % 60 == 0) gunSyncRoomCameraGateTrace.Flush();
    }

    private void RecordGunSyncRoomCamera(CameraController controller, RoomHandler room)
    {
        if (gunSyncRoomCameraTrace == null || controller == null || room == null) return;
        bool changed = gunSyncRoomCameraRecordedRoom != room;
        if (!changed && Time.realtimeSinceStartup < gunSyncRoomCameraRecordAt) return;
        gunSyncRoomCameraRecordAt = Time.realtimeSinceStartup + 1f;
        gunSyncRoomCameraRecordedRoom = room;
        Camera camera = controller.Camera;
        if (camera == null) return;
        bool inside = GunSyncRoomCornersInside(camera, room);
        gunSyncCameraCornersInside = inside;
        gunSyncRoomCameraTrace.WriteLine(String.Join("\t", new string[] {
            Time.frameCount.ToString(), F(Time.realtimeSinceStartup),
            room.area.basePosition.x.ToString(CultureInfo.InvariantCulture),
            room.area.basePosition.y.ToString(CultureInfo.InvariantCulture),
            room.area.dimensions.x.ToString(CultureInfo.InvariantCulture),
            room.area.dimensions.y.ToString(CultureInfo.InvariantCulture),
            F(room.area.UnitCenter.x), F(room.area.UnitCenter.y),
            F(controller.CurrentZoomScale),
            F(2f * camera.orthographicSize * camera.aspect),
            F(2f * camera.orthographicSize), inside.ToString()
        }));
        UpdateGunSyncCameraSummary(controller, camera, room);
    }

    private void RecordGunSyncCameraCapture(string image)
    {
        CameraController controller = GameManager.HasInstance ? GameManager.Instance.MainCameraController : null;
        Camera camera = controller != null ? controller.Camera : null;
        RoomHandler room = player != null ? player.CurrentRoom : null;
        UpdateGunSyncCameraSummary(controller, camera, room);
        if (gunSyncRoomCameraCaptureTrace == null) return;
        gunSyncRoomCameraCaptureRows++;
        bool inside = camera != null && room != null ? GunSyncRoomCornersInside(camera, room) : false;
        if (camera != null && room != null) gunSyncCameraCornersInside = inside;
        int macroWidth = Pixelator.HasInstance ? Pixelator.Instance.NUM_MACRO_PIXELS_HORIZONTAL : 0;
        int macroHeight = Pixelator.HasInstance ? Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL : 0;
        float zoom = controller != null ? controller.CurrentZoomScale : 0f;
        float viewWidth = camera != null ? 2f * camera.orthographicSize * camera.aspect : 0f;
        float viewHeight = camera != null ? 2f * camera.orthographicSize : 0f;
        float rectWidth = camera != null ? camera.rect.width : 0f;
        float rectHeight = camera != null ? camera.rect.height : 0f;
        gunSyncRoomCameraCaptureTrace.WriteLine(String.Join("\t", new string[] {
            gunSyncRoomCameraCaptureRows.ToString(), Time.frameCount.ToString(), F(Time.realtimeSinceStartup),
            image, F(zoom), F(viewWidth), F(viewHeight), F(rectWidth), F(rectHeight),
            macroWidth.ToString(), macroHeight.ToString(),
            controller != null && gunSyncRoomCameraApplied == controller ? "fixture" : "native",
            inside.ToString()
        }));
        gunSyncRoomCameraCaptureTrace.Flush();
        Note("camera-capture", image + "/cameraView=" + (request != null ? request.cameraView : "native")
            + "/zoom=" + F(zoom) + "/view=" + F(viewWidth) + "x" + F(viewHeight)
            + "/rect=" + F(rectWidth) + "x" + F(rectHeight)
            + "/macro=" + macroWidth + "x" + macroHeight
            + "/cornersInside=" + (inside ? "true" : "false")
            + "/postFx=" + (String.IsNullOrEmpty(gunSyncCameraPostFx) ? "unavailable" : gunSyncCameraPostFx));
    }

    private void UpdateGunSyncCameraSummary(CameraController controller, Camera camera, RoomHandler room)
    {
        if (controller != null) gunSyncCameraZoom = controller.CurrentZoomScale;
        if (camera != null)
        {
            gunSyncCameraViewWidth = 2f * camera.orthographicSize * camera.aspect;
            gunSyncCameraViewHeight = 2f * camera.orthographicSize;
            gunSyncCameraRectWidth = camera.rect.width;
            gunSyncCameraRectHeight = camera.rect.height;
            gunSyncCameraBlackBars = camera.rect.width < 0.999f || camera.rect.height < 0.999f;
            gunSyncCameraPostFx = GunSyncCameraPostFx(camera);
        }
        if (Pixelator.HasInstance)
        {
            gunSyncCameraMacroWidth = Pixelator.Instance.NUM_MACRO_PIXELS_HORIZONTAL;
            gunSyncCameraMacroHeight = Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL;
        }
        if (room != null && camera != null) gunSyncCameraCornersInside = GunSyncRoomCornersInside(camera, room);
    }

    private static bool GunSyncRoomCornersInside(Camera camera, RoomHandler room)
    {
        bool inside = true;
        for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            {
                Vector3 point = new Vector3(room.area.basePosition.x + x * room.area.dimensions.x,
                    room.area.basePosition.y + y * room.area.dimensions.y, 0f);
                Vector3 viewport = camera.WorldToViewportPoint(point);
                inside &= viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
                    && viewport.y >= 0f && viewport.y <= 1f;
            }
        return inside;
    }

    private static string GunSyncCameraPostFx(Camera camera)
    {
        if (camera == null) return "unavailable";
        try
        {
            StringBuilder fx = new StringBuilder();
            Component[] components = camera.GetComponents(typeof(Component)) as Component[];
            if (components == null) return "unavailable";
            foreach (Component component in components)
            {
                if (component == null) continue;
                string name = component.GetType().Name;
                if (name.IndexOf("PostProcess", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("Bloom", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("Vignette", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("Tonemap", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("ColorGrading", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (fx.Length > 0) fx.Append(",");
                Behaviour behaviour = component as Behaviour;
                fx.Append(name).Append(":").Append(behaviour != null && behaviour.enabled ? "true" : "false");
            }
            return fx.Length == 0 ? "none" : fx.ToString();
        }
        catch (Exception) { return "unavailable"; }
    }

    private static string CamVector(Vector3 value)
    {
        return F(value.x) + "," + F(value.y) + "," + F(value.z);
    }

    private void FinishGunSyncRoomCamera()
    {
        try
        {
            if (GameManager.HasInstance)
            {
                CameraController controller = GameManager.Instance.MainCameraController;
                Camera camera = controller != null ? controller.Camera : null;
                RoomHandler room = player != null ? player.CurrentRoom : null;
                UpdateGunSyncCameraSummary(controller, camera, room);
            }
        }
        catch (Exception) { }
        gunSyncRoomCameraEnabled = false;
        try
        {
            if (gunSyncRoomCameraApplied != null)
            {
                float target = gunSyncRoomCameraApplied.OverrideZoomScale;
                gunSyncRoomCameraApplied.SetZoomScaleImmediate(gunSyncRoomCameraApplied.CurrentZoomScale);
                gunSyncRoomCameraApplied.OverrideZoomScale = target;
            }
        }
        catch (Exception) { }
        gunSyncRoomCameraApplied = null;
        if (gunSyncRoomCameraTrace != null) { gunSyncRoomCameraTrace.Dispose(); gunSyncRoomCameraTrace = null; }
        if (gunSyncRoomCameraGateTrace != null) { gunSyncRoomCameraGateTrace.Dispose(); gunSyncRoomCameraGateTrace = null; }
        if (gunSyncRoomCameraCaptureTrace != null) { gunSyncRoomCameraCaptureTrace.Dispose(); gunSyncRoomCameraCaptureTrace = null; }
    }
}
