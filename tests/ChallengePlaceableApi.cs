using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;

        public Vector3(float horizontal, float vertical, float depth)
        {
            x = horizontal;
            y = vertical;
            z = depth;
        }

        public static Vector3 operator +(Vector3 left, Vector3 right)
        {
            return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z);
        }

        public static Vector3 operator -(Vector3 left, Vector3 right)
        {
            return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z);
        }
    }

    public class Transform
    {
        private readonly GameObject owner;
        private Vector3 localPosition;

        public Transform(GameObject owner)
        {
            this.owner = owner;
        }

        public Vector3 position
        {
            get
            {
                return owner.parent == null ? localPosition : owner.parent.transform.position + localPosition;
            }
            set
            {
                localPosition = owner.parent == null ? value : value - owner.parent.transform.position;
            }
        }

        internal Vector3 LocalPosition
        {
            get { return localPosition; }
            set { localPosition = value; }
        }
    }

    public class FakeComponent
    {
        public GameObject gameObject;
    }

    public class GameObject
    {
        private readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        private readonly List<GameObject> children = new List<GameObject>();
        internal GameObject parent;

        public readonly Transform transform;

        public GameObject()
        {
            transform = new Transform(this);
        }

        public T AddComponent<T>(T component) where T : FakeComponent
        {
            component.gameObject = this;
            components[typeof(T)] = component;
            return component;
        }

        public T GetComponent<T>() where T : class
        {
            object component;
            return components.TryGetValue(typeof(T), out component) ? (T)component : null;
        }

        public T GetComponentInChildren<T>() where T : class
        {
            T component = GetComponent<T>();
            if (component != null) return component;
            foreach (GameObject child in children)
            {
                component = child.GetComponentInChildren<T>();
                if (component != null) return component;
            }
            return null;
        }

        public GameObject AddChild(GameObject child, Vector3 localPosition)
        {
            child.parent = this;
            child.transform.LocalPosition = localPosition;
            children.Add(child);
            return child;
        }
    }

    public static class Object
    {
        public static readonly List<GameObject> Destroyed = new List<GameObject>();

        public static void Destroy(GameObject instance)
        {
            if (instance != null) Destroyed.Add(instance);
        }
    }

    public static class Time
    {
        public static float unscaledTime;
        public static float timeScale = 1f;
        public static float realtimeSinceStartup;
    }

    public static class Random
    {
        public static int RangeCalls;

        public static int Range(int minimum, int maximum)
        {
            RangeCalls++;
            return minimum;
        }
    }
}

public struct IntVector2
{
    public int x, y;

    public IntVector2(int horizontal, int vertical)
    {
        x = horizontal;
        y = vertical;
    }

    public static IntVector2 operator +(IntVector2 left, IntVector2 right)
    {
        return new IntVector2(left.x + right.x, left.y + right.y);
    }
}

public enum TrapState
{
    Idle,
    Armed,
    Active,
    Disabled
}

public class SpriteAnimator
{
    public bool Grounded;

    public bool QueryGroundedFrame()
    {
        return Grounded;
    }
}

public class GameActor
{
    public bool IsFlying;
    public string OwnerTag;
}

public class SpeculativeRigidbody : UnityEngine.FakeComponent
{
    public SpriteAnimator spriteAnimator = new SpriteAnimator();
    public GameActor gameActor;
    public int ReinitializeCalls;
    public Vector3 LastReinitializePosition;

    public void Reinitialize()
    {
        ReinitializeCalls++;
        LastReinitializePosition = gameObject.transform.position;
    }
}

public class MinorBreakable : UnityEngine.FakeComponent
{
    public bool IsBroken;
    public int BreakCalls;

    public void Break()
    {
        IsBroken = true;
        BreakCalls++;
    }
}

public class ProjectileTrapController : BasicTrapController { }
public class BasicTrapController : UnityEngine.FakeComponent
{
    public enum TriggerMethod
    {
        Native, Timer,
        Script
    }

    public enum DamageMethod
    {
        PlaceableFootprint
    }

    public TrapState m_state;
    public float m_stateTimer;
    public float m_triggerTimer;
    public float m_disabledTimer;

    public TriggerMethod triggerMethod;
    public DamageMethod damageMethod;
    public bool damagesFlyingPlayers;
    public SpeculativeRigidbody FootprintBody;
    public int DamageCalls;
    public SpeculativeRigidbody LastDamageBody;

    public TrapState state
    {
        get { return m_state; }
        set { m_state = value; }
    }

    public float StateTimerValue
    {
        get { return m_stateTimer; }
    }

    public float TriggerTimerValue
    {
        get { return m_triggerTimer; }
    }

    public float DisabledTimerValue
    {
        get { return m_disabledTimer; }
    }

    public void Start()
    {
    }

    public void Update()
    {
    }

    public void TriggerTrap()
    {
    }

    public SpeculativeRigidbody GetPlayerRigidbodyInFootprint()
    {
        return FootprintBody;
    }

    public void Damage(SpeculativeRigidbody body)
    {
        DamageCalls++;
        LastDamageBody = body;
    }
}

public class ForgeHammerController : UnityEngine.FakeComponent
{
    public float MinTimeBetweenAttacks;
    public float MaxTimeBetweenAttacks;
    public IntVector2 PlacedPosition;
    public int ActivateCalls;
    public int DeactivateCalls;
    public int ForceStopCalls;

    public void Activate()
    {
        ActivateCalls++;
    }

    public void Deactivate()
    {
        DeactivateCalls++;
    }

    public void ForceStop()
    {
        ForceStopCalls++;
    }

}

public class GoopPlaceable : UnityEngine.FakeComponent
{
}

namespace Dungeonator
{
    public class RoomArea
    {
        public IntVector2 basePosition;
    }

    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public IntVector2 Epicenter;
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public bool AssemblyHolding;
    }

    public class DungeonData
    {
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
    }

    public class Dungeon
    {
        public readonly DungeonData data = new DungeonData();
    }

    public class PlaceableVariant
    {
        public GameObject GetOrLoadPlaceableObject;
    }

    public class DungeonPlaceable
    {
        public readonly List<PlaceableVariant> variantTiers = new List<PlaceableVariant>();
        public int NextVariant;
        public int InstantiateCalls;
        public Func<int, GameObject> Factory;

        public GameObject InstantiateObject(RoomHandler room, IntVector2 location, out int variant)
        {
            InstantiateCalls++;
            variant = NextVariant;
            return Factory != null ? Factory(variant) : new GameObject();
        }
    }

    public class DungeonPlaceableBehaviour : UnityEngine.FakeComponent
    {
        public int VariantTag;
        public int InstantiateCalls;
        public IntVector2 LastLocation;
        public Func<GameObject> Factory;

        public GameObject InstantiateObject(RoomHandler room, IntVector2 location)
        {
            InstantiateCalls++;
            LastLocation = location;
            return Factory != null ? Factory() : new GameObject();
        }
    }

    public static class DungeonPlaceableUtility
    {
        public static Func<GameObject> Factory;

        public static GameObject InstantiateDungeonPlaceable(GameObject source, RoomHandler room,
            IntVector2 location, bool unknown)
        {
            return Factory != null ? Factory() : new GameObject();
        }
    }
}

public enum ChallengeModeType
{
    None,
    ChallengeMode,
    ChallengeMegaMode,
    GunslingKingTemporary
}

public class ChallengeManager : UnityEngine.FakeComponent
{
    public static ChallengeManager Instance;
    public ChallengeModeType ChallengeMode;
}

public class GameManager
{
    public static GameManager Instance;
    public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();

    public bool PlayerIsNearRoom(Dungeonator.RoomHandler room)
    {
        return false;
    }
}

public class ChallengeModifier
{
}

public class FlameTrapChallengeModifier : ChallengeModifier
{
    public Dungeonator.DungeonPlaceable FlameTrap;
}

public class CursePotChallengeModifier : ChallengeModifier
{
    public Dungeonator.DungeonPlaceable CursePot;
}

public class HammerTimeChallengeModifier : ChallengeModifier
{
    public Dungeonator.DungeonPlaceable HammerPlaceable;
    public float MinTimeBetweenAttacks;
    public float MaxTimeBetweenAttacks;

    public void Start()
    {
    }
}

public static class BraveResources
{
    public static UnityEngine.GameObject ManagerObject;

    public static object Load(string path)
    {
        return ManagerObject;
    }
}

namespace HarmonyLib
{
    public static class Priority
    {
        public const int Last = 800;
    }

    public class HarmonyMethod
    {
        public int priority;

        public HarmonyMethod(Type owner, string name)
        {
        }
    }

    public static class AccessTools
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static;

        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, All);
        }

        public static PropertyInfo Property(Type type, string name)
        {
            return type.GetProperty(name, All);
        }

        public static MethodInfo PropertySetter(Type type, string name)
        {
            PropertyInfo property = type.GetProperty(name, All);
            return property == null ? null : property.GetSetMethod(true);
        }

        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, All);
        }
    }

    public class Harmony
    {
        public int PatchCount;

        public void Patch(MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null)
        {
            PatchCount++;
        }
    }

    public class CodeInstruction
    {
        public System.Reflection.Emit.OpCode opcode;
        public object operand;
        public readonly List<object> labels = new List<object>();

        public CodeInstruction(System.Reflection.Emit.OpCode instruction)
        {
            opcode = instruction;
        }

        public bool Calls(MethodInfo method)
        {
            return opcode == System.Reflection.Emit.OpCodes.Call && object.Equals(operand, method);
        }
    }
}

namespace EtgMultiplayer
{
    internal static class WireProtocol
    {
        internal const uint Magic = 0x4D475445;
        internal const int MaxInnerPayload = 1164;
    }

    internal static class ChallengeRoomWire
    {
        internal const byte Message = 0xEC;
    }
}
