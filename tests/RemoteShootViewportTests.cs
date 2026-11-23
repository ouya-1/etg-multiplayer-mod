using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public enum ColliderType { HitBox }

public enum VectorConversions { Floor, Ceil }

namespace Dungeonator
{
    [Flags]
    public enum CellTypes { FLOOR = 1, PIT = 2 }

    public delegate bool CellValidator(IntVector2 cell);

    public struct IntVector2
    {
        public int x;
        public int y;

        public IntVector2(int valueX, int valueY)
        {
            x = valueX;
            y = valueY;
        }

        public static readonly IntVector2 One = new IntVector2(1, 1);

        public static IntVector2 operator -(IntVector2 left, IntVector2 right)
        {
            return new IntVector2(left.x - right.x, left.y - right.y);
        }
    }

    public sealed class DungeonData
    {
        public bool allTopWall;

        public bool isTopWall(int cellX, int cellY)
        {
            return allTopWall;
        }

        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
        {
            return null;
        }
    }

    public sealed class Dungeon
    {
        public readonly DungeonData data = new DungeonData();
    }

    public sealed class RoomHandler
    {
        public IntVector2? GetRandomAvailableCell(IntVector2 footprint, CellTypes types,
            bool canPassOccupied, CellValidator validator)
        {
            if (RoomSelectionModel.Probe != null) RoomSelectionModel.Probe();
            if (RoomSelectionModel.ThrowOnSelect)
                throw new InvalidOperationException(RoomSelectionModel.FailureText);
            foreach (IntVector2 cell in RoomSelectionModel.Cells)
                if (validator == null || validator(cell)) return cell;
            return null;
        }

        public IntVector2? GetRandomAvailableCell(IntVector2? footprint, CellTypes? types,
            bool canPassOccupied, CellValidator validator)
        {
            return GetRandomAvailableCell(footprint.Value, types.Value, canPassOccupied, validator);
        }
    }
}

namespace UnityEngine
{
    public enum ViewportType { Gameplay, Camera }

    public struct Rect
    {
        public float x;
        public float y;
        public float width;
        public float height;

        public Rect(float left, float bottom, float sizeX, float sizeY)
        {
            x = left;
            y = bottom;
            width = sizeX;
            height = sizeY;
        }

        public float xMin
        {
            get { return x; }
            set { width += x - value; x = value; }
        }

        public float yMin
        {
            get { return y; }
            set { height += y - value; y = value; }
        }

        public float xMax
        {
            get { return x + width; }
            set { width = value - x; }
        }

        public float yMax
        {
            get { return y + height; }
            set { height = value - y; }
        }

        public bool Contains(Vector2 point)
        {
            return point.x >= xMin && point.x <= xMax && point.y >= yMin && point.y <= yMax;
        }
    }

    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float valueX, float valueY)
        {
            x = valueX;
            y = valueY;
        }

        public static Vector2 zero
        {
            get { return new Vector2(0f, 0f); }
        }

        public IntVector2 ToIntVector2(VectorConversions conversion)
        {
            if (conversion == VectorConversions.Ceil)
                return new IntVector2((int)Math.Ceiling(x), (int)Math.Ceiling(y));
            return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y));
        }
    }

    public struct Vector3
    {
        public float x;
        public float y;
        public float z;

        public Vector3(float valueX, float valueY, float valueZ)
        {
            x = valueX;
            y = valueY;
            z = valueZ;
        }

        public static implicit operator Vector2(Vector3 value)
        {
            return new Vector2(value.x, value.y);
        }
    }

    public static class Time
    {
        public static float unscaledTime;
    }

    public static class BraveUtility
    {
        public const float HostLeft = 0f;
        public const float HostBottom = 0f;
        public const float HostRight = 10f;
        public const float HostTop = 8f;
        public const float CameraLeft = 80f;
        public const float CameraBottom = 80f;
        public const float CameraRight = 96f;
        public const float CameraTop = 92f;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Vector3 ViewportToWorldpoint(Vector2 normalized, ViewportType viewport)
        {
            if (viewport == ViewportType.Camera)
                return new Vector3(CameraLeft + normalized.x * (CameraRight - CameraLeft),
                    CameraBottom + normalized.y * (CameraTop - CameraBottom), 0f);
            return new Vector3(HostLeft + normalized.x * (HostRight - HostLeft),
                HostBottom + normalized.y * (HostTop - HostBottom), 0f);
        }
    }
}

public static class RoomSelectionModel
{
    public const string FailureText = "native choose spawn fault";
    public static IntVector2[] Cells = new IntVector2[]
    {
        new IntVector2(4, 4),
        new IntVector2(32, 14),
        new IntVector2(43, 21),
        new IntVector2(32, 22),
        new IntVector2(37, 15),
        new IntVector2(39, 16),
    };
    public static bool ThrowOnSelect;
    public static Action Probe;
}

public sealed class SpeculativeRigidbody
{
    public Vector2 UnitCenter;
    public bool enabled = true;

    public static implicit operator bool(SpeculativeRigidbody value)
    {
        return value != null && value.enabled;
    }

    public Vector2 GetUnitCenter(ColliderType colliderType)
    {
        return UnitCenter;
    }
}

public sealed class PlayerController
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public RoomHandler CurrentRoom = new RoomHandler();
    public bool enabled = true;

    public static implicit operator bool(PlayerController value)
    {
        return value != null && value.enabled;
    }
}

public sealed class AIActor
{
    public SpeculativeRigidbody TargetRigidbody;
    public PlayerController PlayerTarget;
    public IntVector2 Clearance = IntVector2.One;
    public RoomHandler ParentRoom = new RoomHandler();

    public RoomHandler GetAbsoluteParentRoom()
    {
        return ParentRoom;
    }

    public bool HasLineOfSightToRigidbody(SpeculativeRigidbody target)
    {
        return false;
    }
}

public sealed class AIBulletBank
{
    public Vector2 PlayerPosition()
    {
        return new Vector2();
    }
}

public class BasicAttackBehavior
{
    protected AIActor m_aiActor;
}

public sealed class ZeldaChargeBehavior : BasicAttackBehavior
{
    public void Update() { }
}

public sealed class TeleportBehavior : BasicAttackBehavior
{
    public bool AllowCrossRoomTeleportation;
    public float MinDistanceFromPlayer = 4f;
    public float MaxDistanceFromPlayer = -1f;

    public void DoTeleport()
    {
    }

    public bool IsReady()
    {
        return true;
    }
}

public sealed class SpectreTeleportBehavior : BasicAttackBehavior
{
    public void DoTeleport()
    {
    }
}

public sealed class SummonEnemyBehavior : BasicAttackBehavior
{
    public void PrepareSpawn() { }
}

public sealed class KeybulletFleeBehavior : BasicAttackBehavior
{
    public void Update() { }
    public void Flee() { }
    public void GetFleePoint() { }
}

public sealed class ShelletonRespawnController : BasicAttackBehavior
{
    public AIActor aiActor;

    public void Reposition()
    {
    }
}

public sealed class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }

    public static GameManager Instance;
    public GameType CurrentGameType = GameType.SINGLE_PLAYER;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer;

    public PlayerController BestActivePlayer
    {
        get { return PrimaryPlayer; }
    }

    public static bool HasInstance
    {
        get { return Instance != null; }
    }

    public PlayerController GetOtherPlayer(PlayerController player)
    {
        return PrimaryPlayer == player ? null : PrimaryPlayer;
    }
}

public partial class RemoteShootBehavior : BasicAttackBehavior
{
    public bool DefineRadius = true;
    public float MinRadius = 4f;
    public float MaxRadius = 12f;
    public IntVector2 RemoteFootprint = new IntVector2(1, 1);
    private IntVector2? m_spawnCell;
    private readonly List<IntVector2> m_previousSpawnCells = new List<IntVector2>();

    public IntVector2? SpawnCell
    {
        get { return m_spawnCell; }
    }

    public void SetActor(AIActor actor)
    {
        m_aiActor = actor;
    }

    public void RunInitialShot()
    {
        m_previousSpawnCells.Clear();
        ChooseSpawnLocation();
    }

    public void RunFollowingShot()
    {
        ChooseSpawnLocation();
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient;
        public bool hosting = true;
        public int hostFloorCounter = 1;
        public uint sessionEpoch = 7;
        private const float PeerTimeout = 8f;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();

        private sealed class Peer
        {
            public int assignedSlot;
            public float lastRx;
            public bool recoveryRequired;
            public bool hostResumeRequired;
            public Guid processIdentity;
            public PlayerViewport viewport;
        }

        private bool LocalVitalsReady()
        {
            return true;
        }

        private void UpdateNetworkEnemyTarget(AIActor actor)
        {
        }

        private List<SpeculativeRigidbody> RemoteTeleportAdditionalPlayers(AIActor actor,
            SpeculativeRigidbody target, RoomHandler room)
        {
            return null;
        }

        private void LogBoth(string message)
        {
        }

        public static bool RemoteBulletBankPlayerPosition(AIBulletBank __instance, ref Vector2 __result)
        {
            return true;
        }

        public static void RemoteTargetSightPostfix(AIActor __instance, SpeculativeRigidbody target,
            ref bool __result)
        {
        }

        public static bool EnemyTeleportRoomPrefix(RoomHandler __instance, IntVector2? __0,
            CellTypes? __1, bool __2, ref CellValidator __3, ref IntVector2? __result)
        {
            return true;
        }

        public static bool RemoteTeleportReadyPrefix(TeleportBehavior __instance)
        {
            return true;
        }

        public static IEnumerable<CodeInstruction> EnemyTeleportBodyTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            return instructions;
        }

        public void FixtureInstall(Harmony harmony)
        {
            InstallTargetHooks(harmony);
        }

        public void FixtureRemote(SpeculativeRigidbody body, int slot, Guid process, Rect bounds,
            float receivedAt)
        {
            remoteTargetBodies.Clear();
            peers.Clear();
            PlayerViewport view = new PlayerViewport();
            view.bounds = bounds;
            view.process = process;
            view.epoch = sessionEpoch;
            view.floor = hostFloorCounter;
            view.receivedAt = receivedAt;
            Peer peer = new Peer();
            peer.assignedSlot = slot;
            peer.processIdentity = process;
            peer.viewport = view;
            peers.Add(slot, peer);
            remoteTargetBodies.Add(slot, body);
        }

        public void FixtureLocal()
        {
            remoteTargetBodies.Clear();
            peers.Clear();
        }

    }
}

public static class RemoteShootViewportChecks
{
    private static int checks;
    private static int failures;

    public static int Main(string[] args)
    {
        try
        {
            Run();
        }
        finally
        {
            Console.WriteLine("SUMMARY checks=" + checks.ToString()
                + " failures=" + failures.ToString()
                + " nativeExecuted=false usedWindow=false scope=CLR_HARMONY_NATIVE_CHOOSE_MODEL_ROOM");
        }
        return failures == 0 ? 0 : 1;
    }

    private static void Run()
    {
        Vector3 cameraProbe = new Vector3();
        RoomSelectionModel.Probe = delegate
        {
            cameraProbe = BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Camera);
        };
        RoomSelectionModel.ThrowOnSelect = false;
        Time.unscaledTime = 10f;

        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = plugin;
        Harmony harmony = new Harmony("etgm.485.remote-shoot-viewport");
        plugin.FixtureInstall(harmony);

        MethodInfo choose = typeof(RemoteShootBehavior).GetMethod("ChooseSpawnLocation",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Patches patches = choose == null ? null : Harmony.GetPatchInfo(choose);
        Check(patches != null && patches.Prefixes.Count > 0 && patches.Finalizers.Count > 0,
            "registration-exposes-private-choose-spawn-location", "patch-info");

        GameManager game = new GameManager();
        GameManager.Instance = game;
        AIActor actor = new AIActor();
        SpeculativeRigidbody remoteBody = new SpeculativeRigidbody();
        remoteBody.UnitCenter = new Vector2(32.5f, 16.5f);
        actor.TargetRigidbody = remoteBody;
        RemoteShootBehavior shooting = new RemoteShootBehavior();
        shooting.SetActor(actor);

        Rect remoteBounds = new Rect(20f, 10f, 24f, 12f);
        Guid process = Guid.NewGuid();
        plugin.FixtureRemote(remoteBody, 1, process, remoteBounds, Time.unscaledTime);
        shooting.RunInitialShot();
        IntVector2? first = shooting.SpawnCell;
        Check(first.HasValue
                && InView(first.Value, 20f, 10f, 44f, 22f)
                && !InView(first.Value, 0f, 0f, 10f, 8f)
                && InRadius(remoteBody.UnitCenter, first.Value, 4f, 12f),
            "fresh-remote-viewport-selects-legal-radius-cell", CellText(first));

        shooting.RunFollowingShot();
        IntVector2? second = shooting.SpawnCell;
        bool distinct = first.HasValue && second.HasValue
            && (second.Value.x != first.Value.x || second.Value.y != first.Value.y);
        Check(second.HasValue && distinct
                && InView(second.Value, 20f, 10f, 44f, 22f)
                && InRadius(remoteBody.UnitCenter, second.Value, 4f, 12f),
            "multifire-followup-excludes-used-cell", CellText(second));

        Check(Near(cameraProbe,
                new Vector3(BraveUtility.CameraLeft, BraveUtility.CameraBottom, 0f)),
            "non-gameplay-camera-stays-native", "camera-query");

        Vector3 restored = BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay);
        Check(Near(restored, new Vector3(BraveUtility.HostLeft, BraveUtility.HostBottom, 0f)),
            "scope-finalizer-restores-gameplay-view", "post-finalizer");

        plugin.FixtureLocal();
        SpeculativeRigidbody localBody = new SpeculativeRigidbody();
        localBody.UnitCenter = new Vector2(0.5f, 0.5f);
        actor.TargetRigidbody = localBody;
        shooting.RunInitialShot();
        IntVector2? local = shooting.SpawnCell;
        Check(local.HasValue
                && InView(local.Value, 0f, 0f, 10f, 8f)
                && !InView(local.Value, 20f, 10f, 44f, 22f),
            "local-target-keeps-host-view", CellText(local));

        plugin.FixtureRemote(remoteBody, 1, process, remoteBounds, Time.unscaledTime - 2f);
        actor.TargetRigidbody = remoteBody;
        shooting.RunInitialShot();
        Check(!shooting.SpawnCell.HasValue,
            "stale-viewport-cannot-drive-selection", CellText(shooting.SpawnCell));

        plugin.FixtureRemote(remoteBody, 1, process, remoteBounds, Time.unscaledTime);
        RoomSelectionModel.Cells = new IntVector2[]
        {
            new IntVector2(32, 14),
            new IntVector2(43, 21),
        };
        shooting.RunInitialShot();
        Check(!shooting.SpawnCell.HasValue,
            "radius-rejects-no-legal-cell", CellText(shooting.SpawnCell));
        RoomSelectionModel.Cells = new IntVector2[]
        {
            new IntVector2(4, 4),
            new IntVector2(32, 14),
            new IntVector2(43, 21),
            new IntVector2(32, 22),
            new IntVector2(37, 15),
            new IntVector2(39, 16),
        };

        plugin.FixtureRemote(remoteBody, 1, process, remoteBounds, Time.unscaledTime);
        game.Dungeon.data.allTopWall = true;
        shooting.RunInitialShot();
        Check(!shooting.SpawnCell.HasValue,
            "top-wall-rejects-no-legal-cell", CellText(shooting.SpawnCell));
        game.Dungeon.data.allTopWall = false;

        plugin.FixtureRemote(remoteBody, 1, process, remoteBounds, Time.unscaledTime);
        RoomSelectionModel.ThrowOnSelect = true;
        InvalidOperationException caught = null;
        try
        {
            shooting.RunInitialShot();
        }
        catch (InvalidOperationException error)
        {
            caught = error;
        }
        RoomSelectionModel.ThrowOnSelect = false;
        Vector3 afterFault = BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay);
        Check(caught != null && caught.Message == RoomSelectionModel.FailureText
                && Near(afterFault, new Vector3(BraveUtility.HostLeft, BraveUtility.HostBottom, 0f)),
            "native-exception-propagates-and-restores", "fault-cleanup");
    }

    private static bool InView(IntVector2 cell, float left, float bottom, float right, float top)
    {
        float centerX = cell.x + 0.5f;
        float centerY = cell.y + 0.5f;
        return centerX >= left && centerX <= right && centerY >= bottom && centerY <= top;
    }

    private static bool InRadius(Vector2 center, IntVector2 cell, float minimum, float maximum)
    {
        float offsetX = cell.x + 0.5f - center.x;
        float offsetY = cell.y + 0.5f - center.y;
        float squared = offsetX * offsetX + offsetY * offsetY;
        return squared >= minimum * minimum && squared <= maximum * maximum;
    }

    private static bool Near(Vector3 left, Vector3 right)
    {
        return Math.Abs(left.x - right.x) < 0.001f
            && Math.Abs(left.y - right.y) < 0.001f
            && Math.Abs(left.z - right.z) < 0.001f;
    }

    private static string CellText(IntVector2? cell)
    {
        return cell.HasValue ? "cell=" + cell.Value.x.ToString() + "," + cell.Value.y.ToString() : "no-cell";
    }

    private static void Check(bool passed, string name, string detail)
    {
        checks++;
        if (passed)
        {
            Console.WriteLine("PASS " + name);
            return;
        }
        failures++;
        Console.WriteLine("FAIL " + name + " " + detail.Replace("\r", " ").Replace("\n", " "));
    }
}
