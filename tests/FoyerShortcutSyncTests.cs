using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace UnityEngine
{
    public class Object
    {
        public static T FindObjectOfType<T>() where T : class { return null; }
    }
    public class Component : Object { }
    public class MonoBehaviour : Component
    {
        public int CoroutinesStarted;
        public void StartCoroutine(IEnumerator routine) { CoroutinesStarted++; if (routine != null) routine.MoveNext(); }
    }
    public class Renderer { public bool enabled; }
    public class MeshRenderer : Renderer { }
    public struct Vector3
    {
        public float x, y, z;
        public static readonly Vector3 zero = new Vector3();
    }
    public static class Time { public static float unscaledTime = 10f; }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string name)
        {
            return t == null ? null : t.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
        public static MethodInfo Method(Type t, string name, Type[] args = null)
        {
            if (t == null) return null;
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            return args == null ? t.GetMethod(name, flags) : t.GetMethod(name, flags, null, args, null);
        }
    }
}

public class tk2dSpriteAnimationFrame { }
public class tk2dSpriteAnimationClip
{
    public string name;
    public tk2dSpriteAnimationFrame[] frames;
}

public class tk2dBaseSprite
{
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
    public string LastSprite;
    public void SetSprite(string name) { LastSprite = name; }
}

public class tk2dSprite : tk2dBaseSprite { }

public class tk2dSpriteAnimator
{
    public readonly Dictionary<string, tk2dSpriteAnimationClip> Clips = new Dictionary<string, tk2dSpriteAnimationClip>();
    public readonly List<string> CallLog = new List<string>();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public int LastFrame = -1;
    public bool Stopped;

    public tk2dSpriteAnimationClip GetClipByName(string name)
    {
        tk2dSpriteAnimationClip clip;
        return name != null && Clips.TryGetValue(name, out clip) ? clip : null;
    }
    public void Play(tk2dSpriteAnimationClip clip) { Stopped = false; CallLog.Add("Play:" + clip.name); }
    public void SetFrame(int frame) { LastFrame = frame; CallLog.Add("SetFrame:" + frame); }
    public void Stop() { Stopped = true; CallLog.Add("Stop"); }
}

public class PressurePlate
{
    public Action<PressurePlate> OnPressurePlateDepressed;
}

public class SpeculativeRigidbody
{
    public bool enabled = true;
}

public struct ShortcutDefinition
{
    public string targetLevelName;
    public string elevatorFloorSpriteName;
    public string sherpaTextKey;
    public bool IsBossRush;
    public bool IsSuperBossRush;
}

public class GameOptions
{
    public string lastUsedShortcutTarget = "tt_castle";
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public static GameOptions Options = new GameOptions();
    public bool IsFoyer = true;
}

public class ShortcutElevatorController : UnityEngine.MonoBehaviour
{
    public ShortcutDefinition[] definedShortcuts = new ShortcutDefinition[0];
    public tk2dSprite elevatorFloorSprite = new tk2dSprite();
    public PressurePlate RotateLeftPlate = new PressurePlate();
    public PressurePlate RotateRightPlate = new PressurePlate();
    public SpeculativeRigidbody PlayerBlocker = new SpeculativeRigidbody();
    public tk2dSpriteAnimator RotatorBase = new tk2dSpriteAnimator();
    public tk2dSpriteAnimator RotatorShells = new tk2dSpriteAnimator();
    public tk2dSpriteAnimator Elevator = new tk2dSpriteAnimator();
    public UnityEngine.MeshRenderer ElevatorFloor = new UnityEngine.MeshRenderer();

    private List<ShortcutDefinition> availableShortcuts = new List<ShortcutDefinition>();
    private int m_selectedShortcutIndex = -1;
    private bool m_isDeparting;
    private bool m_isRotating;
    private bool m_bossRushValid;
    private bool m_queuedRotationRight;
    private bool m_queuedRotationLeft;

    public bool PlayersClear = true;
    public string LastFloorSprite;
    public string LastSherpaText;
    public string LastRotateAnim;
    public int LastRotateChange;
    public int LastSpecificIndex = -99;

    public List<ShortcutDefinition> TestAvailable { get { return availableShortcuts; } }
    public int TestSelectedIndex { get { return m_selectedShortcutIndex; } set { m_selectedShortcutIndex = value; } }
    public bool TestRotating { get { return m_isRotating; } set { m_isRotating = value; } }
    public bool TestDeparting { get { return m_isDeparting; } set { m_isDeparting = value; } }
    public bool TestBossRushValid { get { return m_bossRushValid; } set { m_bossRushValid = value; } }
    public bool TestQueuedRight { get { return m_queuedRotationRight; } }
    public bool TestQueuedLeft { get { return m_queuedRotationLeft; } }

    private bool CheckPlayerPositions() { return PlayersClear; }
    private void RotateLeft(PressurePlate obj) { }
    private void RotateRight(PressurePlate obj) { }
    protected void SetSherpaText(string key) { LastSherpaText = key; }
    public void UpdateFloorSprite(ShortcutDefinition def) { LastFloorSprite = def.elevatorFloorSpriteName; }

    public IEnumerator RotateRight(string rotateAnim, string rotateAnimShells, int change, int specificAvailableToUse = -1)
    {
        LastRotateAnim = rotateAnim;
        LastRotateChange = change;
        LastSpecificIndex = specificAvailableToUse;
        yield break;
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte MsgFoyerShortcutSync = 0xC5;
        private const int MaxPeers = 3;
        private const float PeerTimeout = 10f;

        public static EtgMultiplayerPlugin Instance;
        public bool hosting;
        public bool IsClient;
        public bool sessionStarted;
        public int mySlot = 1;
        public bool HasManualPeer = true;
        public PeerHandle manualPeer = new PeerHandle { id = 1 };

        private sealed class Peer
        {
            public int assignedSlot;
            public float lastRx;
            public PeerHandle handle;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly List<byte[]> SentPackets = new List<byte[]>();

        private static void WritePacketHeader(byte[] pkt, byte type, byte slot, UnityEngine.Vector3 pos,
            byte identity, byte anim, ushort floor)
        {
            pkt[0] = (byte)(Magic & 0xFF);
            pkt[1] = (byte)((Magic >> 8) & 0xFF);
            pkt[2] = (byte)((Magic >> 16) & 0xFF);
            pkt[3] = (byte)((Magic >> 24) & 0xFF);
            pkt[4] = type;
            pkt[5] = slot;
        }

        private void SendTo(byte[] packet, PeerHandle target) { SentPackets.Add(packet); }

        private static int checks;
        private static int failures;

        private static void Check(bool cond, string message)
        {
            checks++;
            if (!cond)
            {
                failures++;
                Console.WriteLine("FAIL: " + message);
            }
        }

        private static tk2dSpriteAnimationClip MakeClip(string name, int frameCount)
        {
            tk2dSpriteAnimationClip clip = new tk2dSpriteAnimationClip();
            clip.name = name;
            clip.frames = new tk2dSpriteAnimationFrame[frameCount];
            for (int i = 0; i < frameCount; i++) clip.frames[i] = new tk2dSpriteAnimationFrame();
            return clip;
        }

        public static int Main()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;

            // 1. Packet codec tests
            byte[] reqRight = BuildFoyerShortcutRequestPacket(2, true);
            Check(reqRight.Length == 24 && reqRight[4] == MsgFoyerShortcutSync && reqRight[5] == 2
                && reqRight[6] == FoyerShortcutKindRequest && reqRight[7] == 1,
                "request right packet encodes opcode 0xC5, slot, kind=1, dir=1");

            byte[] reqLeft = BuildFoyerShortcutRequestPacket(1, false);
            Check(reqLeft[6] == FoyerShortcutKindRequest && reqLeft[7] == 2,
                "request left packet encodes dir=2");

            byte[] statePkt = BuildFoyerShortcutStatePacket(42, true, false, true, 4, "tt_bossrush");
            ushort seq; byte flags; int defIdx; string target;
            bool parsed = TryParseFoyerShortcutStatePacket(statePkt, out seq, out flags, out defIdx, out target);
            Check(parsed && seq == 42 && (flags & FoyerShortcutFlagAnimate) != 0
                && (flags & FoyerShortcutFlagDirRight) == 0 && (flags & FoyerShortcutFlagBossRushPaid) != 0
                && (flags & FoyerShortcutFlagHasTarget) != 0 && defIdx == 4 && target == "tt_bossrush",
                "state packet round-trips seq, flags, definedIndex, and targetLevelName");

            byte[] badPkt = new byte[10];
            Check(!TryParseFoyerShortcutStatePacket(badPkt, out seq, out flags, out defIdx, out target),
                "truncated state packet rejected");

            // 2. WriteShortcutLastUsedTarget protects client personal save
            GameOptions opts = new GameOptions { lastUsedShortcutTarget = "tt_castle" };
            plugin.IsClient = true;
            plugin.hosting = false;
            WriteShortcutLastUsedTarget(opts, "tt_bossrush");
            Check(opts.lastUsedShortcutTarget == "tt_castle",
                "client never overwrites GameOptions.lastUsedShortcutTarget");

            plugin.IsClient = false;
            plugin.hosting = false;
            WriteShortcutLastUsedTarget(opts, "tt_bossrush");
            Check(opts.lastUsedShortcutTarget == "tt_bossrush",
                "host/offline updates GameOptions.lastUsedShortcutTarget");

            // 3. SnapAnimatorToEndFrame uses Play -> SetFrame(len-1) -> Stop
            tk2dSpriteAnimator anim = new tk2dSpriteAnimator();
            anim.Clips["bullet_elevator_turn"] = MakeClip("bullet_elevator_turn", 7);
            SnapAnimatorToEndFrame(anim, "bullet_elevator_turn");
            Check(anim.CallLog.Count == 3 && anim.CallLog[0] == "Play:bullet_elevator_turn"
                && anim.CallLog[1] == "SetFrame:6" && anim.CallLog[2] == "Stop"
                && anim.LastFrame == 6 && anim.Stopped,
                "SnapAnimatorToEndFrame plays clip, sets last frame (len-1), and stops");

            // 4. Client Start() initial rotation suppression
            ShortcutElevatorController elev = new ShortcutElevatorController();
            elev.definedShortcuts = new ShortcutDefinition[]
            {
                new ShortcutDefinition { targetLevelName = "tt_gungeon", elevatorFloorSpriteName = "floor_2", sherpaTextKey = "#SHORTCUT_2" },
                new ShortcutDefinition { targetLevelName = "tt_bossrush", elevatorFloorSpriteName = "floor_br", sherpaTextKey = "#BOSSRUSH", IsBossRush = true }
            };
            elev.RotatorBase.Clips["bullet_elevator_turn"] = MakeClip("bullet_elevator_turn", 5);
            elev.RotatorShells.Clips["bullet_elevator_bullet_turn"] = MakeClip("bullet_elevator_bullet_turn", 5);
            elev.Elevator.Clips["bullet_elevator_arrive"] = MakeClip("bullet_elevator_arrive", 4);

            plugin.IsClient = true;
            plugin.hosting = false;
            FoyerShortcutStartPrefix(elev);
            IEnumerator dummyResult = null;
            bool allowStartRotate = FoyerShortcutRotateCoroutinePrefix(elev, 1, ref dummyResult);
            Check(!allowStartRotate && dummyResult != null && !dummyResult.MoveNext(),
                "client Start() initial RotateRight coroutine is suppressed with empty enumerator");
            FoyerShortcutStartFinalizer(elev);
            Check(elev.RotateLeftPlate.OnPressurePlateDepressed != null && elev.RotateRightPlate.OnPressurePlateDepressed != null,
                "client with 0 unlocked shortcuts still binds rotate pressure plates to request host rotation");

            // 5. Client plate press sends request and returns false
            plugin.SentPackets.Clear();
            UnityEngine.Time.unscaledTime = 20f;
            bool allowPlate = FoyerShortcutRotateRightPrefix(elev, elev.RotateRightPlate);
            Check(!allowPlate && plugin.SentPackets.Count == 1 && plugin.SentPackets[0][6] == FoyerShortcutKindRequest
                && plugin.SentPackets[0][7] == 1,
                "client RotateRight plate press blocks native rotation and sends request to host");

            // Cooldown blocks immediate spam
            FoyerShortcutRotateRightPrefix(elev, elev.RotateRightPlate);
            Check(plugin.SentPackets.Count == 1, "client plate press respects 0.35s cooldown");

            // 6. Client static sync aligns even when local availableShortcuts was empty & ignores stale seq
            byte[] staticSync = BuildFoyerShortcutStatePacket(5, false, true, true, 1, "tt_bossrush");
            plugin.HandleFoyerShortcutSyncClient(staticSync);
            Check(elev.TestBossRushValid && elev.LastFloorSprite == "floor_br" && elev.LastSherpaText == "#BOSSRUSH"
                && elev.RotatorBase.LastFrame == 4 && elev.RotatorShells.LastFrame == 4 && elev.Elevator.LastFrame == 3
                && elev.ElevatorFloor.enabled && !elev.PlayerBlocker.enabled && elev.TestAvailable.Count == 1,
                "client static sync aligns visual frames, floor sprite, sherpa text, paid flag, and in-memory shortcut list");

            // Stale seq ignored
            elev.LastFloorSprite = "floor_br";
            byte[] staleSync = BuildFoyerShortcutStatePacket(4, false, true, false, 0, "tt_gungeon");
            plugin.HandleFoyerShortcutSyncClient(staleSync);
            Check(elev.LastFloorSprite == "floor_br" && elev.TestBossRushValid,
                "client ignores out-of-order stale sequence packet");

            // 7. Host unified rotation path (idle vs busy queueing vs departing guard)
            plugin.IsClient = false;
            plugin.hosting = true;
            elev.TestRotating = false;
            elev.TestDeparting = false;
            elev.CoroutinesStarted = 0;
            bool allowHostPlate = FoyerShortcutRotateLeftPrefix(elev, elev.RotateLeftPlate);
            Check(!allowHostPlate && elev.CoroutinesStarted == 1 && elev.LastRotateChange == -1,
                "host RotateLeft plate press routes through unified TryHostRotateShortcut");

            elev.TestRotating = true;
            plugin.TryHostRotateShortcut(elev, true);
            Check(elev.CoroutinesStarted == 1 && elev.TestQueuedRight && !elev.TestQueuedLeft,
                "host queues rotation when elevator is already rotating");

            elev.TestDeparting = true;
            Check(!plugin.TryHostRotateShortcut(elev, false),
                "host refuses rotation while elevator is departing");

            // Offline passes through untouched
            plugin.hosting = false;
            plugin.IsClient = false;
            Check(FoyerShortcutRotateRightPrefix(elev, elev.RotateRightPlate),
                "offline RotateRight passes through to vanilla untouched");

            Console.WriteLine("FOYER-SHORTCUT-SYNC checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
