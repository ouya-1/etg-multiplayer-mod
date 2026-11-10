using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator -(Vector2 v) { return new Vector2(-v.x, -v.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator /(Vector2 v, float d) { return new Vector2(v.x / d, v.y / d); }
    }
    public class Transform { public Vector3 position; }
    public class GameObject { }
    public class Component
    {
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject();
        public int Id;
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
}
namespace HarmonyLib
{
    public class Harmony
    {
        public void Patch(object method, HarmonyMethod postfix = null, HarmonyMethod prefix = null,
            HarmonyMethod finalizer = null) { }
    }
    public class HarmonyMethod { public HarmonyMethod(Type type, string method) { } }
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        }
        public static System.Reflection.FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        }
    }
}
namespace Dungeonator
{
    public partial struct IntVector2 { public int x, y; }
    public class CellArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public CellArea area = new CellArea();
        public bool CanUnseal = true;
        public bool UnsealConditionsMet() { return CanUnseal; }
    }
    public class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class Dungeon { public DungeonData data = new DungeonData(); }
}
public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
    public bool IsFoyer;
    public PlayerController PrimaryPlayer;
}
public static class RoomExtensions
{
    public static RoomHandler Room;
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return Room; }
}
public class HealthHaver { public bool IsDead; }
public class PlayerController : Component
{
    public bool IsGhost, IsDodgeRolling, IsFlying, IsGrounded = true;
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public class SpeculativeRigidbody : Component { public List<PixelCollider> PixelColliders = new List<PixelCollider>(); }
public partial class PixelCollider
{
    public int MinX, MinY, Width = 3, Height = 3, CollisionLayer;
    public bool IsTrigger, Enabled = true, ThrowRead;
    public bool[,] Mask = new bool[64, 64];
    public List<TriggerCollisionData> TriggerCollisions = new List<TriggerCollisionData>();
    public bool this[int x, int y]
    {
        get { if (ThrowRead) throw new Exception("pixel capture substitute failure"); return Mask[x, y]; }
    }
    public bool Overlaps(PixelCollider other)
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int ox = MinX + x - other.MinX, oy = MinY + y - other.MinY;
                if (ox >= 0 && oy >= 0 && ox < other.Width && oy < other.Height
                    && Mask[x, y] && other.Mask[ox, oy]) return true;
            }
        return false;
    }
}
public class TriggerCollisionData { public SpeculativeRigidbody SpecRigidbody; public PixelCollider PixelCollider; }
public partial class CollisionData
{
    public enum CollisionType { Rigidbody, TileMap, PathEnd, MovementRestriction, Pushable }
    public CollisionType collisionType;
    public Vector2 Contact, Normal;
    public float TimeUsed;
    public bool CollidedX, CollidedY, IsPushCollision;
    public SpeculativeRigidbody MyRigidbody, OtherRigidbody;
    public PixelCollider MyPixelCollider, OtherPixelCollider;
    public IntVector2 NewPixelsToMove;
    public bool IsInverse, Overlap;
}
public class tk2dSpriteCollectionData { }
public class tk2dSpriteAnimationFrame
{
    public tk2dSpriteCollectionData spriteCollection;
    public int spriteId;
}
public class tk2dSpriteAnimationClip
{
    public string name;
    public tk2dSpriteAnimationFrame[] frames;
}
public class tk2dBaseSprite
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId, Writes;
    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    {
        Collection = collection;
        spriteId = id;
        Writes++;
    }
}
public class tk2dSpriteAnimator
{
    private readonly tk2dBaseSprite sprite;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame, PlayCalls;
    public bool Playing;
    public tk2dSpriteAnimator(tk2dBaseSprite value) { sprite = value; }
    public tk2dSpriteAnimationClip GetClipByName(string name)
    {
        if (CurrentClip.name != name) throw new ArgumentException("Unknown fake clip", "name");
        return CurrentClip;
    }
    public void Play(string name)
    {
        CurrentClip = GetClipByName(name);
        CurrentFrame = 0;
        Playing = true;
        PlayCalls++;
        sprite.SetSprite(CurrentClip.frames[0].spriteCollection, CurrentClip.frames[0].spriteId);
    }
}
public class PressurePlate : Component
{
    public Action<PressurePlate> OnPressurePlateDepressed;
    public bool PlayersCanTrigger = true, ArbitraryObjectsCanTrigger;
    public bool CanUnpress = true;
    public string depressAnimationName = string.Empty;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dSpriteAnimator spriteAnimator;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    private HashSet<GameObject> m_currentDepressors = new HashSet<GameObject>();
    public PressurePlate() { spriteAnimator = new tk2dSpriteAnimator(sprite); }
    public void Occupy(PlayerController player) { m_currentDepressors.Add(player.gameObject); }
    public void Depress(PlayerController player)
    {
        int before = m_currentDepressors.Count;
        Occupy(player);
        if (before == 0 && OnPressurePlateDepressed != null) OnPressurePlateDepressed(this);
    }
    public void Vacate() { m_currentDepressors.Clear(); }
}
public class DungeonDoorController : Component
{
    public enum DungeonDoorMode { COMPLEX, BOSS_DOOR_ONLY_UNSEALS, SINGLE_DOOR, ONE_WAY_DOOR_ONLY_UNSEALS, FINAL_BOSS_DOOR }
    public DungeonDoorMode Mode;
    public RoomHandler upstreamRoom, downstreamRoom;
    public bool IsSealed = true;
    public DungeonDoorController subsidiaryDoor;
    public DungeonDoorSubsidiaryBlocker subsidiaryBlocker;
    public bool BlockNative, ThrowNative;
    public int Calls;
    public Action<DungeonDoorController, PressurePlate> BeforeTrigger;
    public void AssignPressurePlate(PressurePlate plate) { plate.OnPressurePlateDepressed += OnPressurePlateTriggered; }
    private void OnPressurePlateTriggered(PressurePlate plate)
    {
        if (BeforeTrigger != null) BeforeTrigger(this, plate);
        Calls++;
        plate.OnPressurePlateDepressed -= OnPressurePlateTriggered;
        if (ThrowNative) throw new Exception("native substitute failure");
        if (BlockNative) return;
        IsSealed = false;
        if (subsidiaryDoor != null) subsidiaryDoor.IsSealed = false;
        if (subsidiaryBlocker != null) subsidiaryBlocker.isSealed = false;
    }
}
public class DungeonDoorSubsidiaryBlocker : Component { public bool isSealed = true; }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private static int EnvironmentId(byte kind, Component value)
        {
            if (kind != PressureDoorWire.EnvironmentKind) throw new Exception("Wrong identity namespace");
            return value.Id;
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static int checks;
        private static void Check(bool result, string label)
        {
            checks++;
            if (!result)
            {
                Console.Error.WriteLine("FAIL: " + label);
                Environment.Exit(1);
            }
        }
        public static void Main()
        {
            var plugin = Instance = new EtgMultiplayerPlugin();
            var room = RoomExtensions.Room = new RoomHandler();
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            var door = new DungeonDoorController { Id = 7, upstreamRoom = room };
            var plate = new PressurePlate();
            door.transform.position = new Vector3 { x = 10, y = 20 };
            plate.transform.position = new Vector3 { x = 11, y = 21 };
            var value = new PressureDoorEvent { DoorId = 7, DoorX = 10, DoorY = 20, PlateX = 11, PlateY = 21 };
            DungeonDoorController selectedDoor;
            PressurePlate selectedPlate;
            Check(!plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate), "unassigned rejected");
            PressureDoorAssignedPostfix(door, plate);
            PressureDoorAssignedPostfix(door, plate);
            Check(plugin.pressureDoorBindings.Count == 1, "repeat assignment idempotent");
            Check(plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate)
                && selectedDoor == door && selectedPlate == plate, "exact bound objects");
            plate.OnPressurePlateDepressed = null;
            Check(plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate), "survives native unsubscribe");
            var wrong = value;
            wrong.DoorId++;
            Check(!plugin.TryFindPressureDoorBinding(wrong, out selectedDoor, out selectedPlate), "wrong id");
            wrong = value;
            wrong.DoorX += .1f;
            Check(!plugin.TryFindPressureDoorBinding(wrong, out selectedDoor, out selectedPlate), "wrong door coordinate");
            wrong = value;
            wrong.PlateY += .1f;
            Check(!plugin.TryFindPressureDoorBinding(wrong, out selectedDoor, out selectedPlate), "wrong plate coordinate");
            wrong = value;
            wrong.PlateX = float.NaN;
            Check(!plugin.TryFindPressureDoorBinding(wrong, out selectedDoor, out selectedPlate), "nonfinite coordinate");
            GameManager.Instance.Dungeon.data.rooms.Clear();
            Check(!plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate), "unregistered world");
            GameManager.Instance.Dungeon.data.rooms.Add(new RoomHandler());
            Check(!plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate), "old floor objects");
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            RoomExtensions.Room = null;
            Check(!plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate), "plate outside world");
            RoomExtensions.Room = room;
            GameManager.HasInstance = false;
            Check(!plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate), "absent manager");
            GameManager.HasInstance = true;
            var collision = new DungeonDoorController { Id = 7, upstreamRoom = room };
            collision.transform.position = door.transform.position;
            PressureDoorAssignedPostfix(collision, plate);
            Check(!plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate)
                && selectedDoor == null && selectedPlate == null, "ambiguous identity fails closed");
            plugin.pressureDoorBindings[1].door = null;
            Check(plugin.TryFindPressureDoorBinding(value, out selectedDoor, out selectedPlate)
                && plugin.pressureDoorBindings.Count == 1, "dead binding pruned");
            Check(door.IsSealed && collision.IsSealed && plate.OnPressurePlateDepressed == null, "no native mutation");
#if PRESSURE_STATE_TESTS
            TestPressureDoorState();
            TestPressureDoorContact();
#if PRESSURE_SWEEP_TESTS
            TestPressureNativeSweep();
#endif
            Console.WriteLine("checks=" + checks + " failures=0 nativeUnityExecution=false hostStateAdapter=true clientRequestAdapter=false");
#else
            Console.WriteLine("checks=" + checks + " failures=0 nativeUnityExecution=false networkAdapterInstalled=false");
#endif
        }
    }
}
