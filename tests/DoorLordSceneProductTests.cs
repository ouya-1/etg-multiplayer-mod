using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public string name;
        public bool destroyed;
        public int GetInstanceID() { return id; }
        public static bool operator ==(Object left, Object right)
        {
            if (ReferenceEquals(left, right)) return true;
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            if (leftNull || rightNull) return leftNull && rightNull;
            return false;
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return value is Object && this == (Object)value; }
        public override int GetHashCode() { return id; }
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null) || value.destroyed) return;
            value.destroyed = true;
            GameObject gameObject = value as GameObject;
            if (ReferenceEquals(gameObject, null)) return;
            for (int index = 0; index < gameObject.components.Count; index++)
                gameObject.components[index].destroyed = true;
        }
        public static T[] FindObjectsOfType<T>() where T : class
        {
            return TestWorld.Find<T>();
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public new string name
        {
            get { return gameObject == null ? base.name : gameObject.name; }
            set { if (gameObject == null) base.name = value; else gameObject.name = value; }
        }
        public Transform transform { get { return gameObject == null ? null : gameObject.transform; } }
        public Renderer renderer { get { return gameObject == null ? null : gameObject.GetComponent<Renderer>(); } }
        public T GetComponent<T>() where T : class { return gameObject == null ? null : gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            return gameObject == null ? null : gameObject.GetComponentInChildren<T>(includeInactive);
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            return gameObject == null ? new T[0] : gameObject.GetComponentsInChildren<T>(includeInactive);
        }
        public T[] GetComponentsInChildren<T>() where T : class
        {
            return GetComponentsInChildren<T>(true);
        }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class Renderer : Component { public bool enabled = true; }
    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 position;
    }
    public class GameObject : Object
    {
        public readonly List<Component> components = new List<Component>();
        public Transform transform;
        public bool activeSelf = true;
        public void SetActive(bool value) { activeSelf = value; }
        public GameObject(string name)
        {
            this.name = name;
            transform = AddComponent<Transform>();
            TestWorld.Add(this);
        }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this };
            components.Add(value);
            return value;
        }
        public T GetComponent<T>() where T : class
        {
            for (int index = 0; index < components.Count; index++)
                if (components[index] is T && !components[index].destroyed) return components[index] as T;
            return null;
        }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            if (destroyed && !includeInactive) return null;
            T local = GetComponent<T>();
            if (local != null) return local;
            for (int index = 0; index < transform.children.Count; index++)
            {
                T child = transform.children[index].gameObject.GetComponentInChildren<T>(includeInactive);
                if (child != null) return child;
            }
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            if (!includeInactive && destroyed) return found.ToArray();
            for (int index = 0; index < components.Count; index++)
                if (components[index] is T && !components[index].destroyed) found.Add(components[index] as T);
            for (int index = 0; index < transform.children.Count; index++)
                found.AddRange(transform.children[index].gameObject.GetComponentsInChildren<T>(includeInactive));
            return found.ToArray();
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
        public static Vector3 operator -(Vector3 left, Vector3 right)
        {
            return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z);
        }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
    }
    public struct Color
    {
        public float r, g, b, a;
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return 0; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int Clamp(int value, int min, int max)
        {
            return value < min ? min : value > max ? max : value;
        }
    }
}

namespace Dungeonator
{
    public class IntVector2
    {
        public int x, y;
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
    }
    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
    }
    public class RoomArea { public IntVector2 basePosition = new IntVector2(0, 0); }
    public class DungeonData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class Dungeon
    {
        public DungeonData data = new DungeonData();
        public DungeonPlaceable phantomBlockerDoorObjects;
    }
    public class DungeonPlaceableVariant
    {
        public AIActor actor;
        public UnityEngine.GameObject nonDatabasePlaceable;
    }
    public class DungeonPlaceable
    {
        public readonly List<DungeonPlaceableVariant> variantTiers =
            new List<DungeonPlaceableVariant>();
        public static int Created;
        public static void Reset()
        {
            Created = 0;
            LastVariant = null;
            LastRoom = null;
            LastLocation = null;
            LastDeferred = false;
            LastResult = null;
        }
        public static DungeonPlaceableVariant LastVariant;
        public static RoomHandler LastRoom;
        public static IntVector2 LastLocation;
        public static bool LastDeferred;
        public static UnityEngine.GameObject LastResult;
        private static UnityEngine.GameObject InstantiateInternal(DungeonPlaceableVariant variant,
            RoomHandler room, IntVector2 location, bool deferConfiguration)
        {
            Created++;
            LastVariant = variant;
            LastRoom = room;
            LastLocation = location;
            LastDeferred = deferConfiguration;
            UnityEngine.GameObject result = new UnityEngine.GameObject("phantom-blocker");
            DungeonDoorSubsidiaryBlocker blocker = result.AddComponent<DungeonDoorSubsidiaryBlocker>();
            blocker.gameObject = result;
            result.transform.position = new UnityEngine.Vector3(location.x, location.y, 0f);
            LastResult = result;
            EtgMultiplayer.EtgMultiplayerPlugin.DoorLordInstantiateCapture(
                GameManager.Instance.Dungeon.phantomBlockerDoorObjects, variant, room, result);
            return result;
        }
        public static UnityEngine.GameObject CreateBlocker(int variantIndex, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            return (UnityEngine.GameObject)typeof(DungeonPlaceable)
                .GetMethod("InstantiateInternal", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { GameManager.Instance.Dungeon.phantomBlockerDoorObjects.variantTiers[variantIndex], room, location, deferConfiguration });
        }
    }
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeonator.Dungeon Dungeon { get; set; }
    public static void Reset()
    {
        HasInstance = true;
        Instance = new GameManager();
    }
    public GameManager() { Dungeon = new Dungeonator.Dungeon(); }
}

    public class AIActor : UnityEngine.Component
{
    public Dungeonator.RoomHandler ParentRoom;
}

public class PlayerController : UnityEngine.Component
{
}

public class tk2dSpriteCollectionData
{
    public object[] spriteDefinitions;
}

public class tk2dBaseSprite : UnityEngine.Component
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public UnityEngine.Color color;
}

public class tk2dSprite : tk2dBaseSprite
{
}

public class tk2dSpriteAnimationClip
{
    public object[] frames;
    public string name;
    public WrapMode wrapMode;
    public float fps = 12f;
    public enum WrapMode { Once, Loop, Single, RandomFrame, RandomLoop }
}

public class tk2dSpriteAnimation
{
    public readonly List<tk2dSpriteAnimationClip> clips = new List<tk2dSpriteAnimationClip>();
    public int GetClipIdByName(tk2dSpriteAnimationClip clip)
    {
        return clips.IndexOf(clip);
    }
    public tk2dSpriteAnimationClip GetClipById(int id)
    {
        return id < 0 || id >= clips.Count ? null : clips[id];
    }
}

public class tk2dSpriteAnimator : UnityEngine.MonoBehaviour
{
    public tk2dBaseSprite Sprite;
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip CurrentClip;
    public float clipTime;
    public bool Playing;
    public bool Paused;
    public bool MuteAudio;
    public bool alwaysUpdateOffscreen;
    public int frame;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> OnPlayAnimationCalled;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> AnimationCompleted;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> AnimationEventTriggered;
    public int played;
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps, bool skipEvents)
    {
        played++;
        CurrentClip = clip;
        Playing = true;
        Paused = false;
        clipTime = start;
    }
    public void SetFrame(int value, bool events) { frame = value; }
    public void Resume() { Playing = true; Paused = false; }
    public void Pause() { Paused = true; }
}

public class DungeonDoorController : UnityEngine.MonoBehaviour
{
    public tk2dSpriteAnimator[] sealAnimators;
}

public class DungeonDoorSubsidiaryBlocker : UnityEngine.MonoBehaviour
{
    public static int SealCalls;
    public static int UnsealCalls;
    public static void Reset()
    {
        SealCalls = 0;
        UnsealCalls = 0;
    }
    public bool northSouth = true;
    public bool isSealed;
    public int sealCalls;
    public int unsealCalls;
    public void Seal()
    {
        isSealed = true;
        sealCalls++;
        SealCalls++;
        EtgMultiplayer.EtgMultiplayerPlugin.DoorLordSealCapture(this);
    }
    public void Unseal()
    {
        if (!isSealed) return;
        isSealed = false;
        unsealCalls++;
        UnsealCalls++;
        EtgMultiplayer.EtgMultiplayerPlugin.DoorLordUnsealCapture(this);
    }
}

public class BossDoorMimicIntroDoer : UnityEngine.MonoBehaviour
{
    private DungeonDoorController m_bossDoor;
    public DungeonDoorSubsidiaryBlocker PhantomDoorBlocker { get; set; }
    public static int WalkedInCalls;
    public static int StartIntroCalls;
    public static int EndIntroCalls;
    public static int NativeVariant;
    public static void Reset()
    {
        WalkedInCalls = 0;
        StartIntroCalls = 0;
        EndIntroCalls = 0;
        NativeVariant = 0;
    }
    public void SetDoor(DungeonDoorController door) { m_bossDoor = door; }
    public void PlayerWalkedIn(PlayerController player, List<tk2dSpriteAnimator> animators)
    {
        WalkedInCalls++;
        EtgMultiplayer.EtgMultiplayerPlugin.DoorLordWalkedInCapture(this);
    }
    public void StartIntro(List<tk2dSpriteAnimator> animators)
    {
        StartIntroCalls++;
        EtgMultiplayer.EtgMultiplayerPlugin.DoorLordIntroCapture(this);
    }
    public void EndIntro()
    {
        EndIntroCalls++;
        Renderer[] renderers = m_bossDoor.sealAnimators[0].Sprite.GetComponentsInChildren<Renderer>();
        for (int index = 0; index < renderers.Length; index++) renderers[index].enabled = false;
        AIActor actor = GetComponent<AIActor>();
        UnityEngine.GameObject result = Dungeonator.DungeonPlaceable.CreateBlocker(
            NativeVariant, actor.ParentRoom, new Dungeonator.IntVector2(22, -5), false);
        PhantomDoorBlocker = result.GetComponent<DungeonDoorSubsidiaryBlocker>();
        PhantomDoorBlocker.Seal();
        EtgMultiplayer.EtgMultiplayerPlugin.DoorLordEndCapture(this);
    }
}

public static class TestWorld
{
    private static readonly List<UnityEngine.Object> Objects = new List<UnityEngine.Object>();
    public static void Add(UnityEngine.Object value)
    {
        Objects.Add(value);
        UnityEngine.GameObject gameObject = value as UnityEngine.GameObject;
        if (gameObject != null) Objects.Add(gameObject.transform);
    }
    public static T[] Find<T>() where T : class
    {
        List<T> found = new List<T>();
        for (int index = 0; index < Objects.Count; index++)
        {
            UnityEngine.Object value = Objects[index];
            if (value.destroyed) continue;
            if (value is T) found.Add(value as T);
            UnityEngine.GameObject gameObject = value as UnityEngine.GameObject;
            if (gameObject == null) continue;
            for (int component = 0; component < gameObject.components.Count; component++)
                if (gameObject.components[component] is T && !gameObject.components[component].destroyed)
                    found.Add(gameObject.components[component] as T);
        }
        return found.ToArray();
    }
    public static void Reset()
    {
        Objects.Clear();
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        }
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
        public static MethodInfo Method(Type type, string name, Type[] parameters)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static
                | BindingFlags.NonPublic | BindingFlags.Public, null, parameters, null);
        }
    }
    public class HarmonyMethod
    {
        public HarmonyMethod(MethodInfo method) { }
    }
    public class Harmony
    {
        public readonly List<MethodInfo> patched = new List<MethodInfo>();
        public void Patch(MethodInfo original, HarmonyMethod postfix)
        {
            patched.Add(original);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : UnityEngine.MonoBehaviour
    {
        private bool verboseLogs;
        private void LogBoth(string text) { Console.WriteLine(text); }
        internal sealed class EnemyState
        {
            public AIActor actor;
        }

        public static EtgMultiplayerPlugin Instance;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private const byte ProtocolRevision = 210;
        private bool sessionStarted = true;
        private bool hosting = true;
        private bool IsClient { get; set; }
        private int myFloor = 2;
        private int hostFloorCounter = 2;
        public readonly List<byte[]> sent = new List<byte[]>();

        public static DungeonDoorController CreateDoor(string name, int rendererCount, int clipCount)
        {
            GameObject go = new GameObject(name);
            DungeonDoorController door = go.AddComponent<DungeonDoorController>();
            door.gameObject = go;
            go.transform.position = new Vector3(11.5f, -7.25f, 0.5f);
            GameObject sealObject = new GameObject("seal");
            sealObject.transform.parent = go.transform;
            go.transform.children.Add(sealObject.transform);
            sealObject.transform.position = go.transform.position;
            tk2dSpriteAnimator seal = sealObject.AddComponent<tk2dSpriteAnimator>();
            seal.gameObject = sealObject;
            tk2dSprite body = sealObject.AddComponent<tk2dSprite>();
            body.gameObject = sealObject;
            body.Collection = new tk2dSpriteCollectionData { spriteDefinitions = new object[8] };
            seal.Sprite = body;
            for (int index = 0; index < rendererCount; index++)
            {
                GameObject rendererObject = index == 0 ? sealObject : new GameObject("seal-renderer-" + index);
                if (index != 0)
                {
                    rendererObject.transform.parent = sealObject.transform;
                    sealObject.transform.children.Add(rendererObject.transform);
                }
                rendererObject.AddComponent<Renderer>();
            }
            tk2dSpriteAnimationClip[] clips = new tk2dSpriteAnimationClip[clipCount];
            tk2dSpriteAnimation animation = new tk2dSpriteAnimation();
            for (int index = 0; index < clipCount; index++)
            {
                clips[index] = new tk2dSpriteAnimationClip { name = "eye-" + index, frames = new object[8] };
                animation.clips.Add(clips[index]);
            }
            GameObject eyeObject = new GameObject("Eye Fire");
            eyeObject.transform.parent = go.transform;
            go.transform.children.Add(eyeObject.transform);
            tk2dSpriteAnimator eye = eyeObject.AddComponent<tk2dSpriteAnimator>();
            eye.gameObject = eyeObject;
            tk2dSprite eyeBody = eyeObject.AddComponent<tk2dSprite>();
            eyeBody.gameObject = eyeObject;
            eyeBody.Collection = new tk2dSpriteCollectionData { spriteDefinitions = new object[8] };
            eyeObject.AddComponent<Renderer>();
            eye.Sprite = eyeBody;
            eye.Library = animation;
            eye.CurrentClip = clips[0];
            door.sealAnimators = new tk2dSpriteAnimator[] { seal };
            return door;
        }

        private int EnemyIdForActor(AIActor actor)
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (pair.Value.actor == actor) return pair.Key;
            return -1;
        }

        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }

        public static void DoorLordInstantiateCapture(Dungeonator.DungeonPlaceable placeable,
            Dungeonator.DungeonPlaceableVariant variant, Dungeonator.RoomHandler room,
            UnityEngine.GameObject result)
        {
            DoorLordInstantiatePostfix(placeable, variant, room, result);
        }

        public static void DoorLordSealCapture(DungeonDoorSubsidiaryBlocker blocker)
        {
            DoorLordBlockerSealedPostfix(blocker);
        }

        public static void DoorLordUnsealCapture(DungeonDoorSubsidiaryBlocker blocker)
        {
            DoorLordBlockerUnsealedPostfix(blocker);
        }

        public static void DoorLordIntroCapture(BossDoorMimicIntroDoer intro)
        {
            DoorLordStartIntroPostfix(intro);
        }

        public static void DoorLordWalkedInCapture(BossDoorMimicIntroDoer intro)
        {
            DoorLordWalkedInPostfix(intro);
        }

        public static void DoorLordEndCapture(BossDoorMimicIntroDoer intro)
        {
            DoorLordEndIntroPostfix(intro);
        }

        public void Handle(byte[] packet) { HandleDoorLordScene(packet); }
        public void Tick() { TickDoorLordScene(); }
        public void Clear() { ClearDoorLordScene(); }

        public void Enroll(int id, AIActor actor) { enemyStates[id] = new EnemyState { actor = actor }; }
        public void RemoveActor(int id) { enemyStates.Remove(id); }
        public void SetClient(bool client) { IsClient = client; hosting = !client; }
        public void SetSession(bool active) { sessionStarted = active; }
        public void SetFloor(int floor) { myFloor = floor; hostFloorCounter = floor; }
        public int SceneCount { get { return doorLordScenes.Count; } }
        public byte[] Last() { return sent.Count == 0 ? null : sent[sent.Count - 1]; }
        public int SentCount { get { return sent.Count; } }
        public int NativeBlockerCreated { get { return Dungeonator.DungeonPlaceable.Created; } }
        public int NativeSealCalls { get { return DungeonDoorSubsidiaryBlocker.SealCalls; } }
        public int NativeUnsealCalls { get { return DungeonDoorSubsidiaryBlocker.UnsealCalls; } }
        public int SceneRoomX(int enemy)
        {
            DoorLordScene scene;
            return doorLordScenes.TryGetValue(enemy, out scene) ? scene.roomX : int.MinValue;
        }
        public int SceneRoomY(int enemy)
        {
            DoorLordScene scene;
            return doorLordScenes.TryGetValue(enemy, out scene) ? scene.roomY : int.MinValue;
        }
        public DungeonDoorSubsidiaryBlocker SceneBlocker(int enemy)
        {
            DoorLordScene scene;
            return doorLordScenes.TryGetValue(enemy, out scene) ? scene.blocker : null;
        }
        public DungeonDoorController SceneDoor(int enemy)
        {
            DoorLordScene scene;
            return doorLordScenes.TryGetValue(enemy, out scene) ? scene.door : null;
        }
        public bool ClientBossAiRan { get { return BossDoorMimicIntroDoer.WalkedInCalls != 0
            || BossDoorMimicIntroDoer.StartIntroCalls != 0 || BossDoorMimicIntroDoer.EndIntroCalls != 0; } }
        public DoorLordSceneWire.Frame ReadLast()
        {
            DoorLordSceneWire.Frame frame;
            if (!DoorLordSceneWire.TryRead(Last(), ProtocolRevision, out frame)) throw new Exception("last packet");
            return frame;
        }
        public void ResetCapture()
        {
            sent.Clear();
            Dungeonator.DungeonPlaceable.Reset();
            DungeonDoorSubsidiaryBlocker.Reset();
            BossDoorMimicIntroDoer.Reset();
        }
        public static void Check(bool value, string name)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        private static int checks;
        private static int failures;
        public static int Main()
        {
            try
            {
                HostCapture();
                ClientReplay();
                ClientPendingAndClear();
                HostClearAndFloor();
                Console.WriteLine("DOORLORD-SCENE-PRODUCT " + (failures == 0 ? "PASS" : "FAIL") + " checks=" + checks);
                return failures == 0 ? 0 : 1;
            }
            catch (Exception error)
            {
                Console.WriteLine("DOORLORD-SCENE-PRODUCT FAIL checks=" + checks
                    + " error=" + error.GetType().Name + ": " + error.Message);
                Console.WriteLine(error.StackTrace);
                return 1;
            }
        }

        private static void ResetWorld()
        {
            EtgMultiplayerPlugin first = new EtgMultiplayerPlugin();
            first.SetSession(false);
            first.Clear();
            TestWorld.Reset();
            GameManager.Reset();
            first.ResetCapture();
            first.SetSession(true);
            Instance = first;
        }

        private static Dungeonator.RoomHandler AddRoom(int roomX, int roomY)
        {
            Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
            room.area.basePosition.x = roomX;
            room.area.basePosition.y = roomY;
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            return room;
        }

        private static void HostCapture()
        {
            ResetWorld();
            EtgMultiplayerPlugin plugin = Instance;
            Dungeonator.RoomHandler room = AddRoom(13, 15);
            Dungeonator.DungeonPlaceable placeable = new Dungeonator.DungeonPlaceable();
            for (int index = 0; index < 4; index++)
                placeable.variantTiers.Add(new Dungeonator.DungeonPlaceableVariant {
                    nonDatabasePlaceable = new GameObject("variant-" + index) });
            GameManager.Instance.Dungeon.phantomBlockerDoorObjects = placeable;
            DungeonDoorController door = CreateDoor("GungeonBossDoorMimic", 3, 4);
            DungeonDoorController ordinary = CreateDoor("OrdinaryDoor", 2, 2);
            GameObject actorObject = new GameObject("door-lord");
            AIActor actor = actorObject.AddComponent<AIActor>();
            actor.ParentRoom = room;
            BossDoorMimicIntroDoer intro = actorObject.AddComponent<BossDoorMimicIntroDoer>();
            intro.SetDoor(door);
            plugin.Enroll(17, actor);
            BossDoorMimicIntroDoer.NativeVariant = 2;
            intro.PlayerWalkedIn(new PlayerController(), new List<tk2dSpriteAnimator>());
            tk2dSpriteAnimator eye = (tk2dSpriteAnimator)DoorLordEye(door);
            eye.CurrentClip = eye.Library.clips[2];
            eye.clipTime = 1.75f;
            eye.Playing = true;
            eye.Sprite.renderer.enabled = true;
            intro.StartIntro(new List<tk2dSpriteAnimator>());
            DoorLordSceneWire.Frame introFrame = plugin.ReadLast();
            Check(introFrame.kind == DoorLordSceneWire.KindIntro, "host publishes actual intro");
            Check(introFrame.doorX == door.transform.position.x
                && introFrame.doorY == door.transform.position.y
                && introFrame.doorZ == door.transform.position.z, "host door position");
            Check(introFrame.eyeClip == 2 && introFrame.eyeTime == 1.75f
                && (introFrame.flags & DoorLordSceneWire.FlagEyePlaying) != 0,
                "host captures actual Eye Fire clip and playhead");
            intro.EndIntro();
            DungeonDoorSubsidiaryBlocker native = intro.PhantomDoorBlocker;
            DoorLordSceneWire.Frame sealedFrame = plugin.ReadLast();
            Check(sealedFrame.kind == DoorLordSceneWire.KindFinished
                && sealedFrame.blockerVariant == 2, "host seals captured actual variant");
            Check(Dungeonator.DungeonPlaceable.LastVariant == placeable.variantTiers[2]
                && Dungeonator.DungeonPlaceable.LastRoom == room
                && Dungeonator.DungeonPlaceable.LastLocation.x == 22
                && Dungeonator.DungeonPlaceable.LastLocation.y == -5
                && !Dungeonator.DungeonPlaceable.LastDeferred,
                "native InstantiateInternal selected the directional variant");
            Check(sealedFrame.roomX == 13 && sealedFrame.roomY == 15
                && (sealedFrame.flags & DoorLordSceneWire.FlagRoomValid) != 0,
                "host binds blocker to actor ParentRoom");
            Check(native.isSealed && plugin.NativeBlockerCreated == 1
                && sealedFrame.blockerX == native.transform.position.x
                && sealedFrame.blockerY == native.transform.position.y,
                "host records real blocker lifecycle and position");
            native.Unseal();
            DoorLordSceneWire.Frame unsealedFrame = plugin.ReadLast();
            Check(unsealedFrame.kind == DoorLordSceneWire.KindBlockerUnsealed
                && !native.isSealed && native.unsealCalls == 1,
                "host unseal comes from real blocker");
            Check(DoorLordRenderers(door).TrueForAll(value => !value.enabled)
                && DoorLordRenderers(ordinary).TrueForAll(value => value.enabled),
                "hidden seal is actual EndIntro result and ordinary door is untouched");
            plugin.RemoveActor(17);
            UnityEngine.Object.Destroy(actorObject);
            plugin.Tick();
            DoorLordSceneWire.Frame clear = plugin.ReadLast();
            Check(clear.kind == DoorLordSceneWire.KindClear && plugin.SceneCount == 0
                && native.gameObject.destroyed == false,
                "host actor removal clears scene without destroying native blocker");
            Check(DoorLordRenderers(door).TrueForAll(value => !value.enabled),
                "host actor removal does not restore native door renderers");
        }

        private static List<Renderer> DoorLordRenderers(DungeonDoorController door)
        {
            Renderer[] renderers = door.sealAnimators[0].Sprite.GetComponentsInChildren<Renderer>();
            return new List<Renderer>(renderers);
        }

        private static tk2dSpriteAnimator DoorLordEye(DungeonDoorController door)
        {
            tk2dSpriteAnimator[] animators = door.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            for (int index = 0; index < animators.Length; index++)
                if (animators[index].name == "Eye Fire") return animators[index];
            return null;
        }

        private static void ClientReplay()
        {
            ResetWorld();
            EtgMultiplayerPlugin plugin = Instance;
            plugin.SetSession(false);
            plugin.SetClient(true);
            plugin.SetSession(true);
            Dungeonator.RoomHandler first = AddRoom(13, 15);
            Dungeonator.RoomHandler second = AddRoom(-8, 24);
            Dungeonator.DungeonPlaceable placeable = new Dungeonator.DungeonPlaceable();
            for (int index = 0; index < 4; index++)
                placeable.variantTiers.Add(new Dungeonator.DungeonPlaceableVariant {
                    nonDatabasePlaceable = new GameObject("client-variant-" + index) });
            GameManager.Instance.Dungeon.phantomBlockerDoorObjects = placeable;
            DungeonDoorController ordinary = CreateDoor("OrdinaryDoor", 2, 2);
            DungeonDoorController door = CreateDoor("GungeonBossDoorMimic", 3, 4);
            tk2dSpriteAnimator eye = DoorLordEye(door);
            DoorLordSceneWire.Frame intro = new DoorLordSceneWire.Frame {
                kind = DoorLordSceneWire.KindIntro,
                flags = DoorLordSceneWire.FlagDoorVisible | DoorLordSceneWire.FlagEyeValid
                    | DoorLordSceneWire.FlagEyePlaying,
                enemy = 21, ordinal = 1, sequence = 1,
                doorX = door.transform.position.x, doorY = door.transform.position.y,
                doorZ = door.transform.position.z,
                eyeClip = 3, eyeTime = 5.5f, blockerVariant = -1,
                roomX = 13, roomY = 15
            };
            plugin.Handle(DoorLordSceneWire.Build(210, intro));
            Check(DoorLordRenderers(door).TrueForAll(value => value.enabled), "client intro frame restores door visibility");
            Check(eye.CurrentClip == eye.Library.clips[3] && eye.clipTime == 5.5f
                && eye.Playing && eye.played == 1, "client replays exact Eye Fire clip and playhead");
            Check(DoorLordRenderers(ordinary).TrueForAll(value => value.enabled), "client leaves ordinary door untouched");
            DoorLordSceneWire.Frame finished = intro;
            finished.kind = DoorLordSceneWire.KindFinished;
            finished.ordinal = 2;
            finished.sequence = 2;
            finished.flags = DoorLordSceneWire.FlagHasBlocker | DoorLordSceneWire.FlagEyeValid
                | DoorLordSceneWire.FlagEyeVisible | DoorLordSceneWire.FlagRoomValid;
            finished.blockerVariant = 2;
            finished.blockerX = 33f;
            finished.blockerY = 44f;
            finished.blockerZ = 0f;
            plugin.Handle(DoorLordSceneWire.Build(210, finished));
            DungeonDoorSubsidiaryBlocker blocker = plugin.SceneBlocker(21);
            Check(blocker != null && blocker.transform.position.x == 33f
                && blocker.transform.position.y == 44f,
                "client uses host blocker position");
            Check(Dungeonator.DungeonPlaceable.LastVariant == placeable.variantTiers[2]
                && Dungeonator.DungeonPlaceable.LastRoom == first
                && Dungeonator.DungeonPlaceable.LastRoom != second
                && Dungeonator.DungeonPlaceable.LastLocation.x == 22
                && Dungeonator.DungeonPlaceable.LastLocation.y == -5,
                "client recreates exact host variant in host room");
            Check(blocker.isSealed && Dungeonator.DungeonPlaceable.Created == 1,
                "client real Seal runs once");
            DoorLordSceneWire.Frame duplicate = finished;
            duplicate.sequence = 1;
            plugin.Handle(DoorLordSceneWire.Build(210, duplicate));
            Check(Dungeonator.DungeonPlaceable.Created == 1 && plugin.SentCount == 0,
                "duplicate older frame is ignored without client publishing");
            Check(DungeonDoorSubsidiaryBlocker.SealCalls == 1, "duplicate does not replay poof or seal");
            DoorLordSceneWire.Frame unsealed = finished;
            unsealed.kind = DoorLordSceneWire.KindBlockerUnsealed;
            unsealed.ordinal = 3;
            unsealed.sequence = 3;
            plugin.Handle(DoorLordSceneWire.Build(210, unsealed));
            Check(!blocker.isSealed && blocker.unsealCalls == 1, "client applies real blocker Unseal");
            Check(!plugin.ClientBossAiRan, "client never invokes Door Lord intro or Boss AI");
        }

        private static void ClientPendingAndClear()
        {
            ResetWorld();
            EtgMultiplayerPlugin plugin = Instance;
            plugin.SetSession(false);
            plugin.SetClient(true);
            plugin.SetSession(true);
            Dungeonator.RoomHandler first = AddRoom(13, 15);
            Dungeonator.RoomHandler second = AddRoom(-8, 24);
            Dungeonator.DungeonPlaceable placeable = new Dungeonator.DungeonPlaceable();
            for (int index = 0; index < 4; index++)
                placeable.variantTiers.Add(new Dungeonator.DungeonPlaceableVariant {
                    nonDatabasePlaceable = new GameObject("pending-variant-" + index) });
            GameManager.Instance.Dungeon.phantomBlockerDoorObjects = placeable;
            DungeonDoorController door = CreateDoor("GungeonBossDoorMimic", 3, 4);
            DoorLordSceneWire.Frame frame = new DoorLordSceneWire.Frame {
                kind = DoorLordSceneWire.KindFinished,
                flags = DoorLordSceneWire.FlagHasBlocker | DoorLordSceneWire.FlagDoorVisible
                    | DoorLordSceneWire.FlagRoomValid,
                enemy = 29, ordinal = 1, sequence = 1,
                doorX = door.transform.position.x, doorY = door.transform.position.y,
                doorZ = door.transform.position.z,
                blockerX = 55f, blockerY = 66f, blockerZ = 0f,
                eyeClip = -1, blockerVariant = 1, roomX = 13, roomY = 15
            };
            GameManager.Instance.Dungeon = null;
            plugin.Handle(DoorLordSceneWire.Build(210, frame));
            Check(plugin.SceneBlocker(29) == null && Dungeonator.DungeonPlaceable.Created == 0,
                "pending keeps known source room while instance absent");
            Check(plugin.SceneRoomX(29) == 13 && plugin.SceneRoomY(29) == 15,
                "pending retains host room coordinates");
            RestoreRealRoomData(placeable);
            first = GameManager.Instance.Dungeon.data.rooms[0];
            plugin.Tick();
            DungeonDoorSubsidiaryBlocker blocker = plugin.SceneBlocker(29);
            Check(blocker != null && Dungeonator.DungeonPlaceable.Created == 1
                && Dungeonator.DungeonPlaceable.LastRoom == first
                && Dungeonator.DungeonPlaceable.LastVariant == placeable.variantTiers[1],
                "pending creates once when host room appears");
            plugin.Tick();
            Check(Dungeonator.DungeonPlaceable.Created == 1, "pending does not recreate blocker");
            plugin.Handle(DoorLordSceneWire.Build(210, frame));
            Check(Dungeonator.DungeonPlaceable.Created == 1, "same frame keeps single owned blocker");
            DoorLordSceneWire.Frame roomTwo = frame;
            roomTwo.enemy = 30;
            roomTwo.ordinal = 1;
            roomTwo.sequence = 2;
            roomTwo.roomX = -8;
            roomTwo.roomY = 24;
            roomTwo.blockerX = 77f;
            plugin.Handle(DoorLordSceneWire.Build(210, roomTwo));
            Check(plugin.SceneRoomX(30) == -8 && plugin.SceneRoomY(30) == 24
                && plugin.SceneBlocker(30).transform.position.x == 77f,
                "second actual room uses its own source binding");
            plugin.Tick();
            Check(plugin.SceneCount == 2 && Dungeonator.DungeonPlaceable.Created == 2,
                "tick preserves both known-room scenes");
            DungeonDoorSubsidiaryBlocker firstBlocker = plugin.SceneBlocker(29);
            DoorLordSceneWire.Frame clear = new DoorLordSceneWire.Frame {
                kind = DoorLordSceneWire.KindClear, enemy = 29, ordinal = 2, sequence = 3
            };
            plugin.Handle(DoorLordSceneWire.Build(210, clear));
            Check(!ReferenceEquals(firstBlocker, null) && firstBlocker.gameObject.destroyed
                && plugin.SceneBlocker(29) == null && plugin.SceneCount == 1,
                "clear destroys only the owned blocker");
            Check(plugin.SceneBlocker(30) != null && !plugin.SceneBlocker(30).gameObject.destroyed,
                "clear does not despawn the other enemy blocker");
            plugin.SetFloor(3);
            plugin.Tick();
            Check(plugin.SceneCount == 0 && plugin.SceneBlocker(30) == null,
                "floor change clears owned scene leftovers");
        }

        private static void RestoreRealRoomData(Dungeonator.DungeonPlaceable placeable)
        {
            GameManager.Instance.Dungeon = new Dungeonator.Dungeon();
            Dungeonator.RoomHandler first = new Dungeonator.RoomHandler();
            first.area.basePosition.x = 13;
            first.area.basePosition.y = 15;
            GameManager.Instance.Dungeon.data.rooms.Add(first);
            Dungeonator.RoomHandler second = new Dungeonator.RoomHandler();
            second.area.basePosition.x = -8;
            second.area.basePosition.y = 24;
            GameManager.Instance.Dungeon.data.rooms.Add(second);
            GameManager.Instance.Dungeon.phantomBlockerDoorObjects = placeable;
        }

        private static void HostClearAndFloor()
        {
            ResetWorld();
            EtgMultiplayerPlugin plugin = Instance;
            Dungeonator.RoomHandler room = AddRoom(4, 9);
            Dungeonator.DungeonPlaceable placeable = new Dungeonator.DungeonPlaceable();
            for (int index = 0; index < 4; index++)
                placeable.variantTiers.Add(new Dungeonator.DungeonPlaceableVariant {
                    nonDatabasePlaceable = new GameObject("host-floor-variant-" + index) });
            GameManager.Instance.Dungeon.phantomBlockerDoorObjects = placeable;
            DungeonDoorController door = CreateDoor("GungeonBossDoorMimic", 2, 2);
            GameObject actorObject = new GameObject("host-floor");
            AIActor actor = actorObject.AddComponent<AIActor>();
            actor.ParentRoom = room;
            BossDoorMimicIntroDoer intro = actorObject.AddComponent<BossDoorMimicIntroDoer>();
            intro.SetDoor(door);
            plugin.Enroll(41, actor);
            intro.PlayerWalkedIn(new PlayerController(), new List<tk2dSpriteAnimator>());
            intro.StartIntro(new List<tk2dSpriteAnimator>());
            intro.EndIntro();
            DungeonDoorSubsidiaryBlocker native = intro.PhantomDoorBlocker;
            plugin.Clear();
            Check(plugin.SceneCount == 0 && !native.gameObject.destroyed
                && native.gameObject != null, "host clear preserves native blocker");
            Check(DoorLordRenderers(door).TrueForAll(value => !value.enabled),
                "host clear does not rewrite native door renderers");
            plugin.Clear();
            Check(plugin.SceneCount == 0, "repeated clear is idempotent");
        }
    }
}
