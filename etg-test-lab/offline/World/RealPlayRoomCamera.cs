using System;
using System.Globalization;
using System.IO;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool roomCameraEnabled;
    private CameraController roomCameraApplied;
    private StreamWriter roomCameraTrace;
    private StreamWriter roomCameraGateTrace;
    private StreamWriter roomCameraCaptureTrace;
    private float roomCameraRecordAt;
    private RoomHandler roomCameraRecordedRoom;
    private int roomCameraCaptureFrame;
    private string roomCameraGateReason;
    private int roomCameraGateFrame;
    private int roomCameraGateDenied;
    private int roomCameraCompletedFrame = -1;
    private readonly RoomCameraState roomCameraState = new RoomCameraState();

    public sealed class RoomCameraState
    {
        public Vector3 Position;
        public float Zoom, CurrentZoom;
        public bool Manual, Lerping;
        public RoomHandler Room;
    }

    private void InstallProbeRoomCamera(Harmony harmony)
    {
        roomCameraEnabled = Arg("-etgm-camera-view") == "room";
        if (!roomCameraEnabled) return;
        roomCameraTrace = new StreamWriter(Path.Combine(output, "room-camera.tsv"));
        roomCameraTrace.AutoFlush = true;
        roomCameraTrace.WriteLine("frame\twallClock\tfloor\troomX\troomY\twidth\theight\tcenterX\tcenterY\tzoom\tviewWidth\tviewHeight\tcornersInside");
        // Which frames the fixture yielded the camera (and why) is evidence, not inference: without it a
        // whole-room tsv row cannot be matched against a screenshot taken on a different, possibly-native frame.
        roomCameraGateTrace = new StreamWriter(Path.Combine(output, "room-camera-gate.tsv"));
        roomCameraGateTrace.WriteLine("frame\twallClock\tfloor\tapplied\tdeniedReason\tdensityOwner\tmanualControl\tzoom\tviewWidth\toverridePosition\tphase\tcameraPosition\tviewHeight\tmacroWidth\tmacroHeight\trectWidth\trectHeight");
        // A capture is an async WGC request, not a synchronous read: record the fixture-owned pose at
        // request-frame here so a later window PNG can be checked against the state it claims to show.
        roomCameraCaptureTrace = new StreamWriter(Path.Combine(output, "room-camera-capture.tsv"));
        roomCameraCaptureTrace.AutoFlush = true;
        roomCameraCaptureTrace.WriteLine("request\tframe\twallClock\tfloor\tzoom\tviewWidth\towner\timage\tlastCompletedFrame\tcameraPosition\tviewHeight");
        harmony.Patch(AccessTools.Method(typeof(CameraController), "LateUpdate"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ProbeRoomCameraPrefix"),
            finalizer: new HarmonyMethod(typeof(RealPlayProbe), "ProbeRoomCameraFinalizer"));
        harmony.Patch(AccessTools.Method(typeof(Pixelator), "CheckSize"),
            finalizer: new HarmonyMethod(typeof(RealPlayProbe), "ProbeRoomRenderSizeFinalizer"));
    }

    private static float ProbeRoomZoom(float width, float height, float aspect, float nativeHeight)
    {
        if (width <= 0f || height <= 0f || aspect <= 0f || nativeHeight <= 0f
            || float.IsNaN(width + height + aspect + nativeHeight)
            || float.IsInfinity(width + height + aspect + nativeHeight))
            throw new InvalidOperationException("Invalid room camera dimensions");
        // Four world units include walls, sprite height and macro-pixel rounding.
        float requiredHeight = Mathf.Max(height + 4f, (width + 4f) / aspect);
        return Mathf.Min(1f, nativeHeight / requiredHeight);
    }

    private bool ProbeRoomCameraAllowed(CameraController controller)
    {
        if (!roomCameraEnabled || !GameManager.HasInstance) return false;
        GameManager gm = GameManager.Instance;
        PlayerController player = gm.PrimaryPlayer;
        return gm.MainCameraController == controller && gm.Dungeon != null
            && !gm.IsLoadingLevel && !gm.IsPaused && !GameManager.IsBossIntro && !gm.IsFoyer
            && Pixelator.HasInstance && Time.timeScale > 0f
            && player != null && player.CurrentRoom != null && player.healthHaver != null
            && !player.healthHaver.IsDead && !player.IsInputOverridden
            && !controller.ManualControl && controller.Camera != null && controller.Camera.orthographic;
    }

    // Same gate as ProbeRoomCameraAllowed, reported as the first failing reason so a yield can be
    // attributed (native intro / manual / hitpause / input override / loading) instead of guessed.
    private string ProbeRoomCameraDeniedReason(CameraController controller)
    {
        if (!roomCameraEnabled || !GameManager.HasInstance) return "disabled";
        GameManager gm = GameManager.Instance;
        PlayerController player = gm.PrimaryPlayer;
        if (gm.MainCameraController != controller) return "secondary-camera";
        if (gm.Dungeon == null) return "no-dungeon";
        if (gm.IsLoadingLevel) return "loading";
        if (gm.IsPaused) return "paused";
        if (GameManager.IsBossIntro) return "boss-intro";
        if (gm.IsFoyer) return "foyer";
        if (!Pixelator.HasInstance) return "no-pixelator";
        if (!(Time.timeScale > 0f)) return "frozen";
        if (player == null) return "no-player";
        if (player.CurrentRoom == null) return "no-room";
        if (player.healthHaver == null) return "no-health";
        if (player.healthHaver.IsDead) return "dead";
        if (player.IsInputOverridden) return "input-override";
        if (controller.ManualControl) return "manual-control";
        if (controller.Camera == null) return "no-camera";
        if (!controller.Camera.orthographic) return "not-orthographic";
        return "";
    }

    private static string ProbeCameraPosition(Camera camera)
    {
        if (camera == null) return "";
        Vector3 position = camera.transform.position;
        return position.x.ToString("R", CultureInfo.InvariantCulture) + ","
            + position.y.ToString("R", CultureInfo.InvariantCulture) + ","
            + position.z.ToString("R", CultureInfo.InvariantCulture);
    }

    private void RecordProbeRoomCameraGate(CameraController controller, bool applied, string phase = "prefix")
    {
        if (roomCameraGateTrace == null) return;
        Camera camera = controller != null ? controller.Camera : null;
        roomCameraGateTrace.WriteLine(String.Join("\t", new string[] {
            Time.frameCount.ToString(), DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture),
            ProbeObservationWorld().ToString(), applied.ToString(),
            applied ? "" : roomCameraGateReason,
            roomCameraApplied == controller ? "fixture" : "native",
            controller != null ? controller.ManualControl.ToString() : "",
            controller != null ? controller.CurrentZoomScale.ToString("R", CultureInfo.InvariantCulture) : "",
            camera != null ? (2f * camera.orthographicSize * camera.aspect).ToString("R", CultureInfo.InvariantCulture) : "",
            controller != null ? controller.OverridePosition.x.ToString("R", CultureInfo.InvariantCulture)
                + "," + controller.OverridePosition.y.ToString("R", CultureInfo.InvariantCulture)
                + "," + controller.OverridePosition.z.ToString("R", CultureInfo.InvariantCulture) : "",
            phase, ProbeCameraPosition(camera),
            camera != null ? (2f * camera.orthographicSize).ToString("R", CultureInfo.InvariantCulture) : "",
            Pixelator.HasInstance ? Pixelator.Instance.NUM_MACRO_PIXELS_HORIZONTAL.ToString() : "",
            Pixelator.HasInstance ? Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL.ToString() : "",
            camera != null ? camera.rect.width.ToString("R", CultureInfo.InvariantCulture) : "",
            camera != null ? camera.rect.height.ToString("R", CultureInfo.InvariantCulture) : ""
        }));
        if (Time.frameCount % 60 == 0) roomCameraGateTrace.Flush();
    }

    // Pixelator sets the camera size again while rendering. LateUpdate and request-time traces alone
    // cannot establish which geometry a later window capture actually displayed.
    public static Exception ProbeRoomRenderSizeFinalizer(Pixelator __instance, Exception __exception)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.roomCameraEnabled || !GameManager.HasInstance
            || !Pixelator.HasInstance || __instance != Pixelator.Instance) return __exception;
        try
        {
            CameraController controller = GameManager.Instance.MainCameraController;
            if (controller != null)
                p.RecordProbeRoomCameraGate(controller, p.roomCameraApplied == controller,
                    __exception == null ? "render-size" : "render-size-exception");
        }
        catch (Exception) { } // Observation failure must not replace the native rendering outcome.
        return __exception;
    }

    private void RecordProbeCameraCapture(string path)
    {
        if (roomCameraCaptureTrace == null || !GameManager.HasInstance) return;
        CameraController controller = GameManager.Instance.MainCameraController;
        Camera camera = controller != null ? controller.Camera : null;
        roomCameraCaptureTrace.WriteLine(String.Join("\t", new string[] {
            "request", Time.frameCount.ToString(), DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture),
            ProbeObservationWorld().ToString(),
            controller != null ? controller.CurrentZoomScale.ToString("R", CultureInfo.InvariantCulture) : "",
            camera != null ? (2f * camera.orthographicSize * camera.aspect).ToString("R", CultureInfo.InvariantCulture) : "",
            controller != null && roomCameraApplied == controller ? "fixture" : "native", Path.GetFileName(path),
            roomCameraCompletedFrame.ToString(), ProbeCameraPosition(camera),
            camera != null ? (2f * camera.orthographicSize).ToString("R", CultureInfo.InvariantCulture) : ""
        }));
        if (roomCameraGateTrace != null) roomCameraGateTrace.Flush();
    }

    public static void ProbeRoomCameraPrefix(CameraController __instance,
        ref bool ___m_manualControl, ref bool ___m_isLerpingToManualControl, out RoomCameraState __state)
    {
        __state = null;
        RealPlayProbe p = instance;
        if (p == null) return;
        // Return the prior render size to the native controller before testing cinematic ownership.
        if (p.roomCameraApplied == __instance)
        {
            float nativeTarget = __instance.OverrideZoomScale;
            __instance.SetZoomScaleImmediate(__instance.CurrentZoomScale);
            __instance.OverrideZoomScale = nativeTarget;
            p.roomCameraApplied = null;
        }
        if (!p.ProbeRoomCameraAllowed(__instance))
        {
            p.roomCameraGateReason = p.ProbeRoomCameraDeniedReason(__instance);
            if (p.roomCameraGateFrame != Time.frameCount)
            {
                p.roomCameraGateFrame = Time.frameCount;
                p.roomCameraGateDenied++;
                p.RecordProbeRoomCameraGate(__instance, false);
            }
            return;
        }
        RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
        float zoom = ProbeRoomZoom(room.area.dimensions.x, room.area.dimensions.y,
            __instance.Camera.aspect, BraveCameraUtility.V_PIXELS / 16f);
        if (BraveCameraUtility.V_PIXELS / zoom > 4096f
            || BraveCameraUtility.H_PIXELS / zoom > 4096f)
            throw new InvalidOperationException("Room camera render target exceeds 4096 pixels");
        __state = p.roomCameraState;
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
        p.roomCameraApplied = __instance;
        if (p.roomCameraGateFrame != Time.frameCount)
        {
            p.roomCameraGateFrame = Time.frameCount;
            p.roomCameraGateReason = "";
            p.RecordProbeRoomCameraGate(__instance, true);
        }
    }

    public static Exception ProbeRoomCameraFinalizer(CameraController __instance,
        ref bool ___m_manualControl, ref bool ___m_isLerpingToManualControl,
        RoomCameraState __state, Exception __exception)
    {
        try
        {
            RealPlayProbe p = instance;
            if (p != null && p.roomCameraEnabled && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == __instance)
            {
                p.roomCameraCompletedFrame = Time.frameCount;
                p.RecordProbeRoomCameraGate(__instance, __state != null,
                    __exception == null ? "finalizer" : "exception");
            }
            if (__state == null) return __exception;
            if (__exception == null && instance != null)
                instance.RecordProbeRoomCamera(__instance, __state.Room);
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

    private int ProbeObservationWorld()
    {
        return NativeCombatMode ? Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            : GameManager.Instance.CurrentFloor;
    }

    private void RecordProbeRoomCamera(CameraController controller, RoomHandler room)
    {
        bool changed = roomCameraRecordedRoom != room;
        if (!changed && Time.realtimeSinceStartup < roomCameraRecordAt) return;
        roomCameraRecordAt = Time.realtimeSinceStartup + 1f;
        if (changed) roomCameraCaptureFrame = Time.frameCount + 3;
        roomCameraRecordedRoom = room;
        Camera camera = controller.Camera;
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
        roomCameraTrace.WriteLine(String.Join("\t", new string[] {
            Time.frameCount.ToString(), DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture),
            ProbeObservationWorld().ToString(), room.area.basePosition.x.ToString(),
            room.area.basePosition.y.ToString(), room.area.dimensions.x.ToString(), room.area.dimensions.y.ToString(),
            room.area.UnitCenter.x.ToString("R", CultureInfo.InvariantCulture),
            room.area.UnitCenter.y.ToString("R", CultureInfo.InvariantCulture),
            controller.CurrentZoomScale.ToString("R", CultureInfo.InvariantCulture),
            (2f * camera.orthographicSize * camera.aspect).ToString("R", CultureInfo.InvariantCulture),
            (2f * camera.orthographicSize).ToString("R", CultureInfo.InvariantCulture), inside.ToString()
        }));
        if (!changed && roomCameraCaptureFrame > 0 && Time.frameCount >= roomCameraCaptureFrame)
        {
            roomCameraCaptureFrame = 0;
            CaptureProbeScreenshot(Path.Combine(output, "room-view-f" + ProbeObservationWorld()
                + "-" + room.area.basePosition.x + "-" + room.area.basePosition.y + ".png"));
        }
    }

    private void FinishProbeRoomCamera()
    {
        roomCameraEnabled = false;
        if (roomCameraApplied != null)
        {
            float target = roomCameraApplied.OverrideZoomScale;
            roomCameraApplied.SetZoomScaleImmediate(roomCameraApplied.CurrentZoomScale);
            roomCameraApplied.OverrideZoomScale = target;
        }
        roomCameraApplied = null;
        if (roomCameraTrace != null) { roomCameraTrace.Dispose(); roomCameraTrace = null; }
        if (roomCameraGateTrace != null) { roomCameraGateTrace.Dispose(); roomCameraGateTrace = null; }
        if (roomCameraCaptureTrace != null) { roomCameraCaptureTrace.Dispose(); roomCameraCaptureTrace = null; }
    }
}
