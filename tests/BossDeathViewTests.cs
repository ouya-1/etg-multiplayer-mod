using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

public static class BraveTime
{
    public static float? gameTime;
    public static float ScaledTimeSinceStartup { get { return gameTime ?? Time.unscaledTime; } }
}

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object other) { return other is Vector3 && this == (Vector3)other; }
        public override int GetHashCode() { return x.GetHashCode(); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public static implicit operator Color(Color32 c)
        { return new Color { r = c.r / 255f, g = c.g / 255f, b = c.b / 255f, a = c.a / 255f }; }
        public static bool operator ==(Color a, Color b) { return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a; }
        public static bool operator !=(Color a, Color b) { return !(a == b); }
        public override bool Equals(object other) { return other is Color && this == (Color)other; }
        public override int GetHashCode() { return r.GetHashCode(); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte red, byte green, byte blue, byte alpha) { r = red; g = green; b = blue; a = alpha; }
        public static implicit operator Color32(Color c)
        { return new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), (byte)(c.a * 255)); }
    }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int a, int b) { x = a; y = b; }
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
    public override bool Equals(object other) { return other is IntVector2 && this == (IntVector2)other; }
    public override int GetHashCode() { return x; }
}
public sealed class Transform { public Vector3 position = new Vector3(5, 6, -10); }
public sealed class RoomArea { public IntVector2 basePosition = new IntVector2(10, 20); }
public sealed class Room { public readonly RoomArea area = new RoomArea(); }
public sealed class AIActor { public Room ParentRoom = new Room(); public Transform transform = new Transform(); }
public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
public sealed class DungeonData
{
    public bool InBounds = true;
    public Room ResolvedRoom = new Room();
    public IntVector2 LastCell;
    public int Queries;
    public bool CheckInBoundsAndValid(IntVector2 cell) { LastCell = cell; return InBounds; }
    public Room GetAbsoluteRoomFromPosition(IntVector2 cell) { Queries++; LastCell = cell; return ResolvedRoom; }
}
public sealed class Dungeon { public DungeonData data = new DungeonData(); }
public enum PlayerInputState { NoInput, AllInput }
public sealed class PlayerController
{
    public Room CurrentRoom = new Room();
    public PlayerInputState CurrentInputState = PlayerInputState.AllInput;
    public readonly HashSet<string> Overrides = new HashSet<string>();
    public void SetInputOverride(string reason) { Overrides.Add(reason); }
    public void ClearInputOverride(string reason) { Overrides.Remove(reason); }
}
public sealed class CameraController
{
    public Transform transform = new Transform();
    public bool ManualControl { get; private set; }
    public Vector3 OverridePosition = new Vector3(1, 2, -10);
    public float OverrideZoomScale = 1, CurrentZoomScale = 1;
    public void SetManualControl(bool manual, bool lerp) { ManualControl = manual; }
}
public sealed class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public static bool HasInstance { get { return Instance != null; } }
    public float fade = 1;
    public Color FadeColor = new Color32(0, 0, 0, 255);
}
public sealed class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public readonly HashSet<string> Hidden = new HashSet<string>(), LowerHidden = new HashSet<string>();
    public void HideCoreUI(string reason) { Hidden.Add(reason); }
    public void ShowCoreUI(string reason) { Hidden.Remove(reason); }
    public void ToggleLowerPanels(bool shown, bool instant, string reason)
    { if (shown) LowerHidden.Remove(reason); else LowerHidden.Add(reason); }
}
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool IsBossIntro;
    public bool IsLoadingLevel, PreventPausing;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
    public CameraController MainCameraController = new CameraController();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BossChildrenRetirement
        {
            public BossPresentationLifetime lifetime;
            public IntVector2 room = new IntVector2(10, 20);
            public bool viewEnded;
        }
        private bool IsClient = true, sessionStarted = true, victorySettlementRequested;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private void LogBoth(string message) { logs.Add(message); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private static int checks;
        private static void Check(bool value, string name)
        { checks++; if (!value) { Console.Error.WriteLine("FAIL " + name); throw new Exception(name); } }
        private static void Put(byte[] packet, int at, float value)
        { Array.Copy(BitConverter.GetBytes(value), 0, packet, at, 4); }
        private static byte[] Frame(uint sequence, byte flags)
        {
            byte[] packet = new byte[BossDeathViewWire.Size];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = BossDeathViewWire.MsgBossDeathView; packet[5] = flags; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            packet[12] = 7; packet[16] = 10; packet[20] = 20;
            Put(packet, 24, 14); Put(packet, 28, 27); Put(packet, 32, 1.5f); Put(packet, 36, 1.25f);
            for (int n = 44; n < 48; n++) packet[n] = 255;
            return packet;
        }
        private static void Reset()
        {
            Time.unscaledTime = 0; GameManager.Instance = new GameManager(); GameManager.IsBossIntro = false;
            Pixelator.Instance = new Pixelator(); GameUIRoot.Instance = new GameUIRoot();
        }
        private static EtgMultiplayerPlugin StartView()
        {
            Reset();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.BeginBossDeathView(7, new AIActor());
            p.HandleBossDeathView(Frame(1, 3)); p.TickBossDeathView();
            return p;
        }
        private static void SlowDeathClocks()
        {
            BraveTime.gameTime = 100f;
            var plugin = StartView();
            for (uint sequence = 2; sequence <= 72; sequence++)
            {
                Time.unscaledTime = sequence - 1;
                BraveTime.gameTime = 100f + sequence * .01f;
                plugin.HandleBossDeathView(Frame(sequence, 3));
                plugin.TickBossDeathView();
            }
            Check(plugin.bossDeathView != null && GameManager.Instance.MainCameraController.ManualControl,
                "slow death camera retains fresh stream beyond 45 wall seconds");
            Time.unscaledTime = 73.99f;
            plugin.TickBossDeathView();
            Check(plugin.bossDeathView != null, "paused camera remains before three-wall-second stale bound");
            Time.unscaledTime = 74f;
            plugin.TickBossDeathView();
            Check(plugin.bossDeathView == null && GameManager.Instance.PrimaryPlayer.Overrides.Count == 0,
                "paused stale camera releases owned input and view in wall time");
            BraveTime.gameTime = null;
        }

        public static void Main()
        {
            Check(!BossDeathViewWire.Valid(null, ProtocolRevision), "null rejected");
            byte[] valid = Frame(1, 3);
            Check(BossDeathViewWire.Valid(valid, ProtocolRevision), "valid frame");
            Check(!BossDeathViewWire.Valid(valid, (byte)(ProtocolRevision - 1)), "revision mismatch");
            for (int length = 0; length <= 49; length++)
                if (length != BossDeathViewWire.Size)
                    Check(!BossDeathViewWire.Valid(new byte[length], ProtocolRevision), "exact size");
            foreach (int at in new[] { 0, 4, 5, 6, 7, 14, 15 })
            {
                byte[] bad = (byte[])valid.Clone(); bad[at] = 254;
                Check(!BossDeathViewWire.Valid(bad, ProtocolRevision), "header rejected");
            }
            byte[] emptySequence = Frame(0, 1);
            Check(!BossDeathViewWire.Valid(emptySequence, ProtocolRevision), "zero sequence rejected");
            foreach (int at in new[] { 24, 28, 32, 36, 40 })
                foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -10001f, 10001f })
                {
                    byte[] bad = (byte[])valid.Clone(); Put(bad, at, value);
                    Check(!BossDeathViewWire.Valid(bad, ProtocolRevision), "nonfinite or unbounded rejected");
                }
            foreach (byte flags in new byte[] { 0, 1, 3 })
                Check(BossDeathViewWire.Valid(Frame(1, flags), ProtocolRevision), "allowed flags");
            Check(!BossDeathViewWire.Valid(Frame(1, 2), ProtocolRevision), "lock without active rejected");
            BossDeathViewStream stream = new BossDeathViewStream(7, 10, 20, 0, 0);
            Check(stream.Accept(valid, ProtocolRevision, 0, 0), "stream accepts");
            Check(!stream.Accept(Frame(1, 0), ProtocolRevision, 1, 1), "stale end rejected");
            byte[] wrong = Frame(2, 3); wrong[12] = 8;
            Check(!stream.Accept(wrong, ProtocolRevision, 1, 1), "different enemy rejected");
            wrong = Frame(2, 3); wrong[16] = 11;
            Check(!stream.Accept(wrong, ProtocolRevision, 1, 1), "different room rejected");
            Check(!stream.Accept(Frame(2, 3), ProtocolRevision, 3, 3), "late frame cannot revive timeout");
            stream = new BossDeathViewStream(7, 10, 20, 0, 0);
            Check(stream.Accept(Frame(1, 0), ProtocolRevision, 0, 0), "end may arrive first");
            Check(!stream.Accept(Frame(2, 3), ProtocolRevision, 1, 1) && stream.Finished(1, 1), "end is terminal");
            stream = new BossDeathViewStream(7, 10, 20, 0, 0);
            for (uint i = 1; i <= 45; i++)
                Check(stream.Accept(Frame(i, 1), ProtocolRevision, i - 1, i - 1), "fresh active stream");
            Check(!stream.Accept(Frame(46, 1), ProtocolRevision, 45, 45), "absolute display watchdog");

            Reset();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.HandleBossDeathView(valid); p.TickBossDeathView();
            Check(p.bossDeathView == null && !GameManager.Instance.MainCameraController.ManualControl,
                "packet cannot authorize view");

            AIActor unplaced = new AIActor { ParentRoom = null };
            unplaced.transform.position = new Vector3(14.75f, 27.25f, -10);
            p.BeginBossDeathView(7, unplaced);
            p.HandleBossDeathView(valid); p.TickBossDeathView();
            Check(p.bossDeathView != null && GameManager.Instance.MainCameraController.ManualControl,
                "unplaced replica resolves display room");
            Check(unplaced.ParentRoom == null && GameManager.Instance.Dungeon.data.Queries == 1
                && GameManager.Instance.Dungeon.data.LastCell == new IntVector2(14, 27),
                "display lookup does not register replica");
            p.HandleBossDeathView(Frame(2, 0)); p.TickBossDeathView();
            Check(p.bossDeathView == null && !GameManager.Instance.MainCameraController.ManualControl,
                "unplaced replica releases view");

            Reset(); p = new EtgMultiplayerPlugin();
            GameManager.Instance.Dungeon.data.InBounds = false;
            p.BeginBossDeathView(7, unplaced); p.HandleBossDeathView(valid); p.TickBossDeathView();
            Check(p.bossDeathView == null && GameManager.Instance.Dungeon.data.Queries == 0,
                "invalid replica cell cannot choose nearest room");
            Reset(); p = new EtgMultiplayerPlugin();
            GameManager.Instance.Dungeon.data.ResolvedRoom = null;
            p.BeginBossDeathView(7, unplaced);
            Check(p.bossDeathView == null, "unresolved replica room rejected");
            Reset(); p = new EtgMultiplayerPlugin();
            GameManager.Instance.Dungeon = null;
            p.BeginBossDeathView(7, unplaced);
            Check(p.bossDeathView == null, "missing dungeon rejects room fallback");
            Reset(); p = new EtgMultiplayerPlugin();
            GameManager.Instance.IsLoadingLevel = true;
            p.BeginBossDeathView(7, unplaced);
            Check(p.bossDeathView == null, "loading rejects room fallback");
            Reset(); p = new EtgMultiplayerPlugin();
            GameManager.Instance.Dungeon.data.ResolvedRoom.area.basePosition = new IntVector2(99, 20);
            p.BeginBossDeathView(7, unplaced);
            byte[] otherRoom = Frame(1, 3); otherRoom[16] = 99;
            p.HandleBossDeathView(otherRoom); p.TickBossDeathView();
            Check(p.bossDeathView == null && !GameManager.Instance.MainCameraController.ManualControl,
                "resolved other room cannot seize local camera");
            p.BeginBossDeathView(7, new AIActor());
            p.HandleBossDeathView(valid); p.TickBossDeathView();
            Check(p.bossDeathView != null && GameManager.Instance.MainCameraController.ManualControl,
                "native parent room takes precedence over position fallback");

            p = StartView();
            CameraController camera = GameManager.Instance.MainCameraController;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(camera.ManualControl && camera.OverridePosition == new Vector3(14, 27, -10), "camera mirrored");
            Check(camera.OverrideZoomScale == 1.5f && camera.CurrentZoomScale == 1.25f, "zoom mirrored");
            Check(Pixelator.Instance.fade == 0 && Pixelator.Instance.FadeColor == (Color)new Color32(255, 255, 255, 255),
                "white fade mirrored");
            Check(player.Overrides.Contains(BossDeathViewReason) && GameManager.Instance.PreventPausing,
                "presentation input locked");
            Check(GameUIRoot.Instance.Hidden.Contains(BossDeathViewReason), "presentation UI hidden");
            player.SetInputOverride("another-owner"); GameUIRoot.Instance.HideCoreUI("another-owner");
            p.HandleBossDeathView(Frame(2, 0)); p.TickBossDeathView();
            Check(!camera.ManualControl && camera.OverridePosition == new Vector3(1, 2, -10)
                && camera.OverrideZoomScale == 1 && camera.CurrentZoomScale == 1, "camera restored");
            Check(Pixelator.Instance.fade == 1 && Pixelator.Instance.FadeColor == (Color)new Color32(0, 0, 0, 255),
                "fade restored");
            Check(!player.Overrides.Contains(BossDeathViewReason) && player.Overrides.Contains("another-owner")
                && !GameManager.Instance.PreventPausing, "only owned input lock released");
            Check(!GameUIRoot.Instance.Hidden.Contains(BossDeathViewReason)
                && GameUIRoot.Instance.Hidden.Contains("another-owner"), "only owned UI released");
            p.HandleBossDeathView(Frame(3, 3)); p.TickBossDeathView();
            Check(p.bossDeathView == null && !camera.ManualControl, "late packet cannot restart view");

            p = StartView(); Time.unscaledTime = 3; p.TickBossDeathView();
            Check(p.bossDeathView == null && !GameManager.Instance.MainCameraController.ManualControl
                && GameManager.Instance.PrimaryPlayer.Overrides.Count == 0, "lost terminal releases all state");
            p = StartView(); GameManager.Instance.PrimaryPlayer.CurrentRoom = new Room();
            GameManager.Instance.PrimaryPlayer.CurrentRoom.area.basePosition = new IntVector2(99, 20);
            p.TickBossDeathView();
            Check(p.bossDeathView == null && Pixelator.Instance.fade == 1, "room change releases view");
            p = StartView(); p.IsClient = false; p.TickBossDeathView();
            Check(p.bossDeathView == null && GameManager.Instance.PrimaryPlayer.Overrides.Count == 0,
                "role change releases owned view");
            p = StartView();
            camera = GameManager.Instance.MainCameraController;
            camera.OverridePosition = new Vector3(77, 88, -10);
            Pixelator.Instance.fade = 0.5f; GameManager.Instance.IsLoadingLevel = true;
            p.TickBossDeathView();
            Check(camera.ManualControl && camera.OverridePosition == new Vector3(77, 88, -10)
                && Pixelator.Instance.fade == 0.5f, "cleanup preserves newer camera and fade");

            Reset(); p = new EtgMultiplayerPlugin { IsClient = false };
            BossChildrenRetirement retirement = new BossChildrenRetirement
                { lifetime = new BossPresentationLifetime(false, 0, 0) };
            GameManager.Instance.PrimaryPlayer.CurrentInputState = PlayerInputState.NoInput;
            Pixelator.Instance.fade = 0.25f;
            p.BroadcastBossDeathView(7, retirement);
            Check(p.sent.Count == 1 && BossDeathViewWire.Valid(p.sent[0], ProtocolRevision)
                && p.sent[0][5] == 3 && BitConverter.ToSingle(p.sent[0], 40) == 0.25f, "host samples native view");
            retirement.lifetime.ObserveSource(1, 1, false);
            p.BroadcastBossDeathView(7, retirement);
            Check(p.sent[1][5] == 3, "actor removal keeps fade tail");
            Pixelator.Instance.fade = 1;
            GameManager.Instance.PrimaryPlayer.CurrentInputState = PlayerInputState.AllInput;
            p.BroadcastBossDeathView(7, retirement);
            Check(p.sent[2][5] == 0 && retirement.viewEnded, "native tail produces end");
            Pixelator.Instance.fade = 0;
            p.BroadcastBossDeathView(7, retirement);
            Check(p.sent[3][5] == 0, "sender end remains terminal");
            SlowDeathClocks();
            Console.WriteLine("BOSS_DEATH_VIEW PASS checks=" + checks);
        }
    }
}
