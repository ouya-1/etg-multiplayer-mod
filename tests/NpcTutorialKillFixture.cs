using System;
using System.Collections.Generic;
using System.Linq;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        private static int nextInstanceId = 1;
        private readonly int instanceId = nextInstanceId++;
        internal static readonly List<GameObject> pendingDestroy = new List<GameObject>();
        public int GetInstanceID() { return instanceId; }
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second)
        { return (!(bool)first && !(bool)second) || ReferenceEquals(first, second); }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(GameObject value) { pendingDestroy.Add(value); }
        internal static void FlushDestroy()
        {
            foreach (GameObject target in pendingDestroy)
            {
                target.destroyed = true;
                foreach (Component component in target.components) component.destroyed = true;
            }
            pendingDestroy.Clear();
        }
    }

    public class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        public bool activeInHierarchy = true;
        public GameObject gameObject { get { return this; } }
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponents<T>() { return components.OfType<T>().ToArray(); }
        public void Add(Component value) { value.gameObject = this; components.Add(value); }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public string name;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() { return gameObject.GetComponents<T>(); }
    }

    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour { }
    public class Transform { public Vector3 position; public Transform parent; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static Vector3 operator -(Vector3 first, Vector3 second) { return new Vector3(first.x - second.x, first.y - second.y, first.z - second.z); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public IntVector2 ToIntVector2(VectorConversions conversion = VectorConversions.Floor) { return new IntVector2((int)x, (int)y); }
    }
    public static class Time { public static float unscaledTime, deltaTime; }
}

public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}

public class Body : Behaviour { public Vector2 UnitCenter { get { return transform.position; } } }
public partial class BraveBehaviour : MonoBehaviour
{
    public Body specRigidbody;
    public PlayMakerFSM[] playmakerFsms { get { return GetComponents<PlayMakerFSM>(); } }
}
public partial class TalkDoerLite : BraveBehaviour
{
    public RoomHandler ParentRoom;
    public AIActor HostileObject;
    public void SendPlaymakerEvent(string eventName)
    {
        foreach (PlayMakerFSM machine in playmakerFsms)
        {
            if (!machine.enabled) continue;
            machine.SendEvent(eventName);
        }
    }
}
public partial class PlayerController : BraveBehaviour { public RoomHandler CurrentRoom; }

public partial class GameManager
{
    public static GameManager Instance;
    public PlayerController BestActivePlayer;
    public bool InTutorial;
    public static void BroadcastRoomTalkDoerFsmEvent(string eventName)
    {
        for (int i = 0; i < StaticReferenceManager.AllNpcs.Count; i++)
        {
            TalkDoerLite npc = StaticReferenceManager.AllNpcs[i];
            if ((bool)npc && (bool)Instance.BestActivePlayer && Instance.BestActivePlayer.CurrentRoom == npc.ParentRoom)
                npc.SendPlaymakerEvent(eventName);
        }
    }
}

public static class StaticReferenceManager { public static List<TalkDoerLite> AllNpcs = new List<TalkDoerLite>(); }

public partial class AIActor : BraveBehaviour
{
    public string EnemyGuid;
    public RoomHandler ParentRoom;
}

public partial class HealthHaver : BraveBehaviour
{
    public AIActor aiActor;
    public bool persistsOnDeath;
    public bool isPlayerCharacter;
    public int Finalizations;

    public void FinalizeDeath()
    {
        Finalizations++;
        if (GameManager.Instance.InTutorial && !isPlayerCharacter)
        {
            GameManager.BroadcastRoomTalkDoerFsmEvent("enemyKilled");
        }
    }
}

namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler { public RoomArea area = new RoomArea(); public int ClearedCalls; }
}

namespace HutongGames.PlayMaker
{
    public class FsmEvent
    {
        public string Name;
        public FsmEvent(string name) { Name = name; }
        public static implicit operator FsmEvent(string value) { return new FsmEvent(value); }
    }
    public class Fsm
    {
        public string Name;
        public GameObject Owner;
        public bool Started = true;
        public bool Active { get { return Owner.activeInHierarchy && Started; } }
        public FsmState ActiveState;
        public readonly Dictionary<string, FsmState> States = new Dictionary<string, FsmState>();
        public readonly List<string> Entries = new List<string>();
        public int EnemyKilledEdges;
        public int EnemyKilledRequests;
        public void Event(FsmEvent value) { if (value != null) Event(value.Name); }
        public void Event(string value)
        {
            if (!Active) return;
            if (value == "enemyKilled") EnemyKilledRequests++;
            foreach (FsmTransition transition in ActiveState.Transitions)
                if (transition.Event == value)
                {
                    if (value == "enemyKilled") EnemyKilledEdges++;
                    SetState(transition.To);
                    return;
                }
        }
        public void SetState(string name)
        {
            ActiveState = States[name];
            Entries.Add(name);
        }
        public void SendEvent(string name) { Event(name); }
    }
    public class FsmState
    {
        public string Name;
        public readonly List<FsmTransition> Transitions = new List<FsmTransition>();
    }
    public class FsmTransition { public string Event; public string To; }
}

public class PlayMakerFSM : Behaviour
{
    public HutongGames.PlayMaker.Fsm Fsm;
    public string FsmName { get { return Fsm.Name; } }
    public void SendEvent(string value) { Fsm.Event(value); }
}

public static class FixtureObjects
{
    public static T Body<T>() where T : BraveBehaviour, new()
    {
        GameObject target = new GameObject();
        T value = new T();
        target.Add(value);
        value.specRigidbody = new Body();
        target.Add(value.specRigidbody);
        return value;
    }
    public static AIActor Actor(string guid, RoomHandler room)
    {
        AIActor actor = Body<AIActor>();
        actor.EnemyGuid = guid;
        actor.ParentRoom = room;
        return actor;
    }
    public static HealthHaver Health(AIActor actor)
    {
        HealthHaver health = new HealthHaver();
        actor.gameObject.Add(health);
        health.aiActor = actor;
        return health;
    }
    public static TalkDoerLite TutorialKnight(RoomHandler room, string state)
    {
        TalkDoerLite npc = Body<TalkDoerLite>();
        npc.name = "NPC_Tutorial_Knight_007_boss";
        npc.ParentRoom = room;
        PlayMakerFSM machine = new PlayMakerFSM();
        npc.gameObject.Add(machine);
        HutongGames.PlayMaker.Fsm fsm = new HutongGames.PlayMaker.Fsm { Name = "Tutorial Knight 003 pits", Owner = npc.gameObject };
        machine.Fsm = fsm;
        foreach (string name in new[] { "Wait for Player to Enter", "Begin Fight", "Wait For Fight End", "Success" })
            fsm.States[name] = new HutongGames.PlayMaker.FsmState { Name = name };
        fsm.States["Begin Fight"].Transitions.Add(new HutongGames.PlayMaker.FsmTransition { Event = "FINISHED", To = "Wait For Fight End" });
        fsm.States["Wait For Fight End"].Transitions.Add(new HutongGames.PlayMaker.FsmTransition { Event = "enemyKilled", To = "Success" });
        fsm.SetState(state);
        return npc;
    }
}
