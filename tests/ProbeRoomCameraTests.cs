using System;
using System.IO;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float a, float b) { x = a; y = b; } }
    public struct Vector3 { public float x, y, z; public Vector3(float a, float b, float c) { x = a; y = b; z = c; } }
    public struct Rect { public float width, height; }
    public static class Mathf
    {
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
    }
    public static class Time { public static float realtimeSinceStartup, timeScale = 1; public static int frameCount; }
    public class Camera
    {
        public Transform transform = new Transform();
        public Rect rect = new Rect { width = 1, height = 1 };
        public bool orthographic = true;
        public float aspect = 16f / 9f, orthographicSize = 270f / 32f, x, y;
        public Vector3 WorldToViewportPoint(Vector3 point)
        { return new Vector3(0.5f + (point.x - x) / (2f * orthographicSize * aspect),
            0.5f + (point.y - y) / (2f * orthographicSize), 10); }
    }
    public class Transform { public Vector3 position; }
}
namespace Dungeonator
{
    public struct IntVector2 { public int x, y; public IntVector2(int a, int b) { x = a; y = b; } }
    public class Area
    {
        public IntVector2 dimensions = new IntVector2(48, 28), basePosition = new IntVector2(10, 20);
        public Vector2 UnitCenter { get { return new Vector2(basePosition.x + dimensions.x / 2f, basePosition.y + dimensions.y / 2f); } }
    }
    public class RoomHandler { public Area area = new Area(); }
}
namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(Type t, string name) { } }
    public static class AccessTools { public static object Method(Type t, string name) { return new object(); } }
    public class Harmony
    { public void Patch(object method, HarmonyMethod prefix = null, HarmonyMethod finalizer = null) { } }
}
public class Pixelator
{
    public static bool HasInstance = true;
    public static Pixelator Instance = new Pixelator();
    public int NUM_MACRO_PIXELS_VERTICAL = 270;
    public int NUM_MACRO_PIXELS_HORIZONTAL = 480;
}
public static class BraveCameraUtility { public static int H_PIXELS = 480, V_PIXELS = 270; }
public class CameraController
{
    public Vector3 OverridePosition = new Vector3(4, 5, 6);
    public float OverrideZoomScale = 1, CurrentZoomScale = 1;
    public bool ManualControl;
    public Camera Camera = new Camera();
    public void SetZoomScaleImmediate(float value)
    {
        OverrideZoomScale = CurrentZoomScale = value;
        Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL = (int)(270 / value);
    }
}
public class HealthHaver { public bool IsDead; }
public class PlayerController
{
    public RoomHandler CurrentRoom = new RoomHandler();
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsInputOverridden;
}
public class GameManager
{
    public static bool HasInstance = true, IsBossIntro;
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel, IsPaused, IsFoyer;
    public object Dungeon = new object();
    public int CurrentFloor = 1;
    public PlayerController PrimaryPlayer = new PlayerController();
    public CameraController MainCameraController = new CameraController();
}
public sealed partial class RealPlayProbe
{
    private static RealPlayProbe instance;
    private string output = "ignored";
    private int captures;
    private string lastCapture, role = "A";
    private bool NativeCombatMode;
    private int hostWorld, clientWorld;
    private T Field<T>(string name) { return (T)(object)(name == "hostFloorCounter" ? hostWorld : clientWorld); }
    private string Arg(string name) { return "room"; }
    private void CaptureProbeScreenshot(string path) { captures++; lastCapture = path; }
    private static int checks, failures;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
    private static void Blocked(RealPlayProbe p, CameraController c, string name)
    { Check(!p.ProbeRoomCameraAllowed(c), name); }
    public static int Main()
    {
        float height = 270f / 16f;
        float wide = ProbeRoomZoom(90, 12, 16f / 9f, height);
        float tall = ProbeRoomZoom(12, 90, 16f / 9f, height);
        Check(height / wide * 16f / 9f >= 94f - 0.001f, "wide room fits");
        Check(height / tall >= 94f - 0.001f, "tall room fits");
        Check(ProbeRoomZoom(4, 4, 16f / 9f, height) == 1, "never magnify small room");
        foreach (float invalid in new float[] { 0, -1, float.NaN, float.PositiveInfinity })
        {
            bool threw = false;
            try { ProbeRoomZoom(invalid, 10, 1, height); } catch (InvalidOperationException) { threw = true; }
            Check(threw, "invalid geometry rejected");
        }
        RealPlayProbe p = new RealPlayProbe(); instance = p;
        GameManager gm = GameManager.Instance;
        CameraController c = gm.MainCameraController;
        Blocked(p, c, "off by default");
        p.roomCameraEnabled = true;
        p.roomCameraTrace = new StreamWriter(new MemoryStream());
        Check(p.ProbeRoomCameraAllowed(c), "normal gameplay allowed");
        gm.IsLoadingLevel = true; Blocked(p, c, "loading owns camera"); gm.IsLoadingLevel = false;
        gm.IsPaused = true; Blocked(p, c, "pause owns camera"); gm.IsPaused = false;
        gm.IsFoyer = true; Blocked(p, c, "foyer owns camera"); gm.IsFoyer = false;
        GameManager.IsBossIntro = true; Blocked(p, c, "intro owns camera"); GameManager.IsBossIntro = false;
        gm.PrimaryPlayer.healthHaver.IsDead = true; Blocked(p, c, "death owns camera"); gm.PrimaryPlayer.healthHaver.IsDead = false;
        gm.PrimaryPlayer.IsInputOverridden = true; Blocked(p, c, "native input override owns camera"); gm.PrimaryPlayer.IsInputOverridden = false;
        c.ManualControl = true; Blocked(p, c, "native manual camera retained"); c.ManualControl = false;
        Time.timeScale = 0; Blocked(p, c, "frozen native frame retained"); Time.timeScale = 1;
        Blocked(p, new CameraController(), "secondary camera untouched");
        bool manual = false, lerping = true; RoomCameraState state;
        c.OverrideZoomScale = 0.8f; c.CurrentZoomScale = 0.9f;
        ProbeRoomCameraPrefix(c, ref manual, ref lerping, out state);
        Check(state != null && manual && !lerping, "temporary room ownership");
        Check(c.OverridePosition.x == 34 && c.OverridePosition.y == 34 && c.OverridePosition.z == 6, "canonical room center");
        Check(c.Camera.orthographicSize * 2 >= 32, "full render height");
        c.Camera.x = c.OverridePosition.x; c.Camera.y = c.OverridePosition.y;
        Check(ProbeRoomCameraFinalizer(c, ref manual, ref lerping, state, null) == null, "normal exception result");
        Check(!manual && lerping && c.OverridePosition.x == 4 && c.OverridePosition.y == 5, "native ownership restored");
        Check(c.OverrideZoomScale == 0.8f && c.CurrentZoomScale == 0.9f, "native zoom restored");
        Check(p.roomCameraRecordedRoom == gm.PrimaryPlayer.CurrentRoom && p.captures == 0, "frame evidence before delayed capture");
        Time.frameCount = 10; Time.realtimeSinceStartup = 2;
        ProbeRoomCameraPrefix(c, ref manual, ref lerping, out state);
        ProbeRoomCameraFinalizer(c, ref manual, ref lerping, state, null);
        Check(p.captures == 1, "settled room captured");
        Exception native = new InvalidOperationException("native camera failure");
        ProbeRoomCameraPrefix(c, ref manual, ref lerping, out state);
        Check(ReferenceEquals(ProbeRoomCameraFinalizer(c, ref manual, ref lerping, state, native), native),
            "native exception preserved");
        Check(!manual && lerping && c.OverrideZoomScale == 0.8f, "exception restores ownership");
        gm.IsLoadingLevel = true;
        ProbeRoomCameraPrefix(c, ref manual, ref lerping, out state);
        Check(state == null && c.OverrideZoomScale == 0.8f && c.CurrentZoomScale == 0.9f,
            "release preserves native zoom target");
        Check(Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL == 300, "release restores native render size");
        gm.CurrentFloor = -1;
        Check(p.ProbeObservationWorld() == -1, "legacy native identity retained");
        p.NativeCombatMode = true;
        p.hostWorld = 5; p.clientWorld = 3;
        Check(p.ProbeObservationWorld() == 5, "host uses synchronized world");
        foreach (string peer in new[] { "B", "C", "D" })
        {
            p.role = peer;
            Check(p.ProbeObservationWorld() == 3, "client uses synchronized world");
        }
        p.roomCameraTrace.Dispose();
        MemoryStream rows = new MemoryStream();
        p.roomCameraTrace = new StreamWriter(rows);
        p.roomCameraRecordedRoom = null;
        Time.frameCount = 20; Time.realtimeSinceStartup = 4;
        p.RecordProbeRoomCamera(c, gm.PrimaryPlayer.CurrentRoom);
        Time.frameCount = 24; Time.realtimeSinceStartup = 6;
        p.RecordProbeRoomCamera(c, gm.PrimaryPlayer.CurrentRoom);
        p.roomCameraTrace.Flush();
        string[] lines = System.Text.Encoding.UTF8.GetString(rows.ToArray()).Trim().Split('\n');
        Check(lines.Length == 2 && lines[0].Split('\t')[2] == "3" && lines[1].Split('\t')[2] == "3",
            "trace uses synchronized world");
        Check(Path.GetFileName(p.lastCapture).StartsWith("room-view-f3-"), "capture uses synchronized world");
        p.FinishProbeRoomCamera();
        Check(!p.roomCameraEnabled && p.roomCameraTrace == null && p.roomCameraApplied == null
            && p.roomCameraGateTrace == null && p.roomCameraCaptureTrace == null, "finish releases observation");
        // Regression: the deny reason must agree with the boolean gate for every single-condition flip,
        // so a yield can be attributed (intro/manual/input-override/loading) instead of guessed.
        string[] reasons = new string[] { "", "loading", "paused", "boss-intro", "foyer", "frozen",
            "dead", "input-override", "manual-control", "secondary-camera", "off" };
        bool reasonsConsistent = true;
        for (int i = 0; i < reasons.Length; i++)
        {
            RealPlayProbe q = new RealPlayProbe(); instance = q;
            q.roomCameraEnabled = reasons[i] != "off";
            GameManager g = GameManager.Instance;
            CameraController cc = g.MainCameraController;
            if (reasons[i] == "loading") g.IsLoadingLevel = true;
            if (reasons[i] == "paused") g.IsPaused = true;
            if (reasons[i] == "boss-intro") GameManager.IsBossIntro = true;
            if (reasons[i] == "foyer") g.IsFoyer = true;
            if (reasons[i] == "frozen") Time.timeScale = 0;
            if (reasons[i] == "dead") g.PrimaryPlayer.healthHaver.IsDead = true;
            if (reasons[i] == "input-override") g.PrimaryPlayer.IsInputOverridden = true;
            if (reasons[i] == "manual-control") cc.ManualControl = true;
            if (reasons[i] == "secondary-camera") cc = new CameraController();
            bool allowed = q.ProbeRoomCameraAllowed(cc);
            string reason = q.ProbeRoomCameraDeniedReason(cc);
            // allowed <=> empty reason; denied <=> non-empty reason whose exact class matches.
            reasonsConsistent &= allowed == (reason.Length == 0);
            if (reasons[i] == "boss-intro") reasonsConsistent &= reason == "boss-intro";
            if (reasons[i] == "manual-control") reasonsConsistent &= reason == "manual-control";
            if (reasons[i] == "input-override") reasonsConsistent &= reason == "input-override";
            if (reasons[i] == "secondary-camera") reasonsConsistent &= reason == "secondary-camera";
            if (reasons[i] == "off") reasonsConsistent &= reason == "disabled";
            g.IsLoadingLevel = false; g.IsPaused = false; GameManager.IsBossIntro = false;
            g.IsFoyer = false; Time.timeScale = 1;
            g.PrimaryPlayer.healthHaver.IsDead = false; g.PrimaryPlayer.IsInputOverridden = false;
            cc.ManualControl = false;
        }
        Check(reasonsConsistent, "deny reason agrees with gate");
        // Negative: a frame the fixture cannot own must still be recorded as denied, not silently dropped.
        RealPlayProbe r = new RealPlayProbe(); instance = r;
        r.roomCameraEnabled = true;
        GameManager.IsBossIntro = true;
        r.roomCameraGateTrace = new StreamWriter(new MemoryStream());
        Time.frameCount = 50;
        bool rmanual = false, rlerping = true; RoomCameraState rstate;
        ProbeRoomCameraPrefix(gm.MainCameraController, ref rmanual, ref rlerping, out rstate);
        Check(rstate == null, "denied frame applies no room camera");
        Check(r.roomCameraGateDenied == 1, "denied frame counted");
        r.roomCameraGateTrace.Flush();
        string gateRow = System.Text.Encoding.UTF8.GetString(((MemoryStream)r.roomCameraGateTrace.BaseStream).ToArray());
        Check(gateRow.Length > 0 && gateRow.Contains("boss-intro") && gateRow.Contains("False"),
            "denied frame logged with reason");
        Check(gateRow.Trim().Split('\t').Length == 17, "denied gate row has full shape");
        ProbeRoomCameraFinalizer(gm.MainCameraController, ref rmanual, ref rlerping, rstate, native);
        r.roomCameraGateTrace.Flush();
        gateRow = System.Text.Encoding.UTF8.GetString(((MemoryStream)r.roomCameraGateTrace.BaseStream).ToArray());
        Check(gateRow.Contains("\texception\t") && r.roomCameraCompletedFrame == 50,
            "native yielded finalizer observed");
        r.roomCameraCaptureTrace = new StreamWriter(new MemoryStream());
        Time.frameCount = 51;
        gm.MainCameraController.Camera.transform.position = new Vector3(21, 34, -10);
        r.RecordProbeCameraCapture("bossrush-frame-w1-r0-041.png");
        r.roomCameraCaptureTrace.Flush();
        string captureRow = System.Text.Encoding.UTF8.GetString(((MemoryStream)r.roomCameraCaptureTrace.BaseStream).ToArray());
        string[] captureColumns = captureRow.Trim().Split('\t');
        Check(captureColumns.Length == 11 && captureColumns[7] == "bossrush-frame-w1-r0-041.png"
            && captureColumns[8] == "50" && captureColumns[9] == "21,34,-10",
            "boss capture records completed frame and actual position");
        r.roomCameraApplied = c;
        c.Camera.orthographicSize = 17;
        c.Camera.rect = new Rect { width = 0.8f, height = 0.75f };
        Pixelator.Instance.NUM_MACRO_PIXELS_HORIZONTAL = 966;
        Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL = 544;
        int completedBefore = r.roomCameraCompletedFrame;
        Check(ReferenceEquals(ProbeRoomRenderSizeFinalizer(Pixelator.Instance, native), native),
            "render observation preserves native exception");
        r.roomCameraGateTrace.Flush();
        gateRow = System.Text.Encoding.UTF8.GetString(((MemoryStream)r.roomCameraGateTrace.BaseStream).ToArray());
        string[] renderLines = gateRow.Trim().Split('\n');
        string[] renderColumns = renderLines[renderLines.Length - 1].Trim().Split('\t');
        Check(renderColumns[10] == "render-size-exception" && renderColumns[12] == "34"
            && renderColumns[13] == "966" && renderColumns[14] == "544"
            && renderColumns[15] == "0.8" && renderColumns[16] == "0.75",
            "render observation records post-size geometry");
        Check(c.Camera.orthographicSize == 17 && c.OverrideZoomScale == 0.8f
            && c.CurrentZoomScale == 0.9f && r.roomCameraCompletedFrame == completedBefore,
            "render observation does not modify camera or completed update");
        long observedBytes = ((MemoryStream)r.roomCameraGateTrace.BaseStream).Length;
        ProbeRoomRenderSizeFinalizer(new Pixelator(), null);
        r.roomCameraEnabled = false;
        ProbeRoomRenderSizeFinalizer(Pixelator.Instance, null);
        r.roomCameraEnabled = true;
        GameManager.HasInstance = false;
        ProbeRoomRenderSizeFinalizer(Pixelator.Instance, null);
        GameManager.HasInstance = true;
        r.roomCameraGateTrace.Flush();
        Check(((MemoryStream)r.roomCameraGateTrace.BaseStream).Length == observedBytes,
            "render observation ignores secondary disabled and missing world");
        r.roomCameraCaptureTrace.Dispose();
        r.roomCameraGateTrace.Dispose();
        Check(ReferenceEquals(ProbeRoomRenderSizeFinalizer(Pixelator.Instance, native), native),
            "render observer error preserves native exception");
        GameManager.IsBossIntro = false;
        Console.WriteLine("ROOM-CAMERA checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
