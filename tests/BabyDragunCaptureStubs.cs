using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;
using U = UnityEngine.Object;

namespace UnityEngine
{
    public class Component : U
    {
        public GameObject gameObject;
        public Transform transform;
        public Component() { }
        public T GetComponent<T>() where T : Component
        {
            if (transform != null && transform.parent != null)
            {
                T parentComponent = transform.parent.gameObject.GetComponent<T>();
                if (parentComponent != null) return parentComponent;
            }
            foreach (Component item in gameObject.components)
                if (item is T) return (T)item;
            return null;
        }
        public T GetComponentInChildren<T>() where T : Component { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            List<T> result = new List<T>();
            foreach (Component component in gameObject.components)
                if (component is T) result.Add((T)component);
            return result.ToArray();
        }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.gameObject = gameObject;
            component.transform = gameObject.transform;
            gameObject.components.Add(component);
            return component;
        }
    }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour { }
    public class Transform : Component
    {
        public Vector3 position;
        public Vector3 localScale;
        public Quaternion rotation;
        public Vector3 lossyScale = Vector3.one;
        public Transform parent;
        public Transform() { transform = this; }
        public Vector3 eulerAngles
        {
            get { return new Vector3(0f, 0f, rotation.z * 57.29578f); }
            set { rotation = Quaternion.Euler(value.x, value.y, value.z); }
        }
        public void SetParent(Transform value, bool worldPositionStays) { parent = value; }
        public void SetParent(Transform value) { parent = value; }
        public void SetActive(bool value) { gameObject.SetActive(value); }
    }
    public class GameObject : U
    {
        public string name;
        public int layer;
        public bool activeInHierarchy = true;
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public GameObject()
        {
            transform = new Transform();
            transform.gameObject = this;
            components.Add(transform);
        }
        public GameObject(string value) : this() { name = value; }
        public bool activeSelf { get { return activeInHierarchy; } }
        public void SetActive(bool value)
        {
            activeInHierarchy = value;
        }
        public T GetComponent<T>() where T : Component
        {
            foreach (Component component in components)
                if (component is T) return (T)component;
            return null;
        }
        public T GetComponentInParent<T>() where T : Component { return GetComponent<T>(); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : Component { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component { return GetComponents<T>(); }
        public T[] GetComponents<T>() where T : Component
        {
            List<T> result = new List<T>();
            foreach (Component component in components)
                if (component is T) result.Add((T)component);
            return result.ToArray();
        }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.gameObject = this;
            component.transform = transform;
            components.Add(component);
            return component;
        }
    }
    public class Object
    {
        private static int destroyed;
        public static int Destroyed { get { return destroyed; } }
        public static void Destroy(Object value) { if (value != null) destroyed++; }
        public static T FindObjectOfType<T>() where T : Object { return null; }
        public static Object Instantiate(Object value, Vector3 position, Quaternion rotation)
        { throw new NotSupportedException("Native prefab construction is exercised by the game fixture."); }
        public static bool operator ==(Object left, Object right) { return ReferenceEquals(left, right); }
        public static bool operator !=(Object left, Object right) { return !ReferenceEquals(left, right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float valueX, float valueY) { this.x = valueX; this.y = valueY; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float valueX, float valueY, float valueZ) { this.x = valueX; this.y = valueY; this.z = valueZ; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion Euler(float valueX, float valueY, float valueZ)
        {
            return new Quaternion { z = valueZ * 0.0174532924f, w = 1f };
        }
    }
    public static class Time { public static float unscaledTime; }
    public class Material : U { }
    public class MeshRenderer : Renderer { }
    public class Renderer : Component
    {
        public bool enabled = true;
        public int sortingLayerID;
        public int sortingOrder;
        public Material sharedMaterial;
    }
    public class tk2dSpriteDefinition { }
    public class tk2dSpriteCollectionData : U
    {
        public tk2dSpriteDefinition[] spriteDefinitions = new tk2dSpriteDefinition[512];
        public int instantiations;
        public tk2dSpriteCollectionData inst { get { instantiations++; return this; } }
    }
    public class tk2dBaseSprite : BraveBehaviour
    {
        public tk2dSpriteCollectionData Collection;
        public int spriteId;
        public bool FlipX, FlipY;
        public float HeightOffGround;
        public bool IsPerpendicular;
        public bool independentOrientation;
        public bool ignoresTiltworldDepth;
        public bool depthUsesTrimmedBounds;
        public bool automaticallyManagesDepth = true;
        public float AdditionalFlatForwardPercentage;
        public float AdditionalPerpForwardPercentage;
        public Color color;
        public bool usesOverrideMaterial;
        public Renderer renderer { get { return gameObject != null ? gameObject.GetComponent<MeshRenderer>() : null; } }
        public int zDepthUpdates;
        public void SetSprite(int value) { spriteId = value; }
        public void SetSprite(tk2dSpriteCollectionData collection, int value)
        {
            Collection = collection;
            spriteId = value;
        }
        public void UpdateZDepth() { zDepthUpdates++; }
        public void UpdateZDepthAttached(float parentDepth, float parentWorldY, bool parentPerpendicular)
        {
            zDepthUpdates++;
        }
    }
    public class tk2dSprite : tk2dBaseSprite
    {
        public static tk2dSprite AddComponent(GameObject go, tk2dSpriteCollectionData collection, int id)
        {
            tk2dSprite sprite = go.AddComponent<tk2dSprite>();
            sprite.Collection = collection;
            sprite.spriteId = id;
            if (collection != null && collection.inst != null && id >= collection.inst.spriteDefinitions.Length) id = 0;
            go.AddComponent<MeshRenderer>();
            return sprite;
        }
    }
    public struct Color { public static Color white { get { return new Color(); } } }
}
public class BraveBehaviour : UnityEngine.MonoBehaviour
{
    public Renderer renderer;
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public AIActor aiActor;
}
public class tk2dSpriteAnimator : UnityEngine.MonoBehaviour { }
public class AIAnimator : BraveBehaviour { }
public class PickupObject : UnityEngine.Object { public int PickupObjectId; }
public class PlayerOrbitalItem : PickupObject { public PlayerOrbital OrbitalPrefab; }
public class PlayerOrbital : BraveBehaviour
{
    public PlayerOrbitalItem SourceItem;
    private PlayerController m_owner;
    public PlayerController Owner { get { return m_owner; } set { m_owner = value; } }
    public int decoupleCalls;
    public void DecoupleBabyDragun()
    {
        decoupleCalls++;
        if (SourceItem != null) m_owner.passiveItems.Remove(SourceItem);
        m_owner.orbitals.Remove(this);
        UnityEngine.Object.Destroy(this);
    }
}
public class SpeculativeRigidbody : BraveBehaviour { public bool CollideWithOthers; }
public class DraGunController : BraveBehaviour { public bool isAdvanced, HasConvertedBaby; }
public class AIActor : BraveBehaviour { public Dungeonator.RoomHandler ParentRoom; public bool HasBeenEngaged; }
public class BabyDragunController : UnityEngine.MonoBehaviour
{
    public List<Transform> Segments = new List<Transform>();
    public AIAnimator HeadAnimator;
    public DraGunController Parent;
}
namespace Dungeonator
{
    public class RoomHandler : UnityEngine.Object
    {
        public enum ActiveEnemyType { All }
        public CellArea area = new CellArea();
        public List<AIActor> enemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType kind) { return enemies; }
    }
    public class CellArea { public IntVector2 basePosition; public IntVector2 dimensions; }
    public class Dungeon { public DungeonData data; }
    public class DungeonData
    {
        public List<RoomHandler> rooms = new List<RoomHandler>();
        public IntVector2 lastLookup;
        public int lookups;
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position)
        {
            lookups++;
            lastLookup = position;
            if (position.x < 0 || position.y < 0) return room;
            for (int index = 0; index < rooms.Count; index++)
            {
                CellArea area = rooms[index].area;
                if (position.x >= area.basePosition.x && position.y >= area.basePosition.y
                    && position.x < area.basePosition.x + area.dimensions.x
                    && position.y < area.basePosition.y + area.dimensions.y) return rooms[index];
            }
            return room;
        }
        public RoomHandler room;
    }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int valueX, int valueY) { this.x = valueX; this.y = valueY; }
}
public enum VectorConversions { Floor, Ceil, Round }
public static class Vector3Extensions
{
    public static IntVector2 IntXY(this Vector3 value, VectorConversions conversion)
    {
        return new IntVector2((int)Math.Floor(value.x), (int)Math.Floor(value.y));
    }
}
public class PlayerController : UnityEngine.Object
{
    public Dungeonator.RoomHandler CurrentRoom;
    public bool IsPrimaryPlayer;
    public PlayableCharacters characterIdentity;
    public List<PlayerOrbital> orbitals = new List<PlayerOrbital>();
    public List<PickupObject> passiveItems = new List<PickupObject>();
}
public enum PlayableCharacters
{
    Pilot, Convict, Robot, Ninja, Cosmonaut, Soldier, Guide, CoopCultist, Bullet, Eevee, Gunslinger
}
public class GameManager : UnityEngine.Object
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public Dungeonator.Dungeon Dungeon;
    public PlayerController[] AllPlayers = new PlayerController[0];
    public GameManager() { Instance = this; }
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { PickupObject value; return Items.TryGetValue(id, out value) ? value : null; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool testClient, testHosting = true;
        private bool IsClient { get { return testClient; } }
        private bool hosting { get { return testHosting; } }
        private bool sessionStarted = true;
        private bool spawningDummy;
        private int hostFloorCounter = 1;
        private int myFloor = 1;
        private byte mySlot;
        private const byte CompanionKindOrbital = 2;
        private const int MaxPeers = 3;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private sealed class Peer
        {
            public bool hasIdentity;
            public byte charIdentity;
        }
        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        private readonly List<LocalCompanion> companionLocalPool = new List<LocalCompanion>();
        private readonly List<uint> companionRemovedKeys = new List<uint>();
        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies =
            new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private sealed class LocalCompanion
        {
            public uint key;
            public byte kind;
            public int itemId;
            public UnityEngine.Object target;
        }
        private sealed class CompanionProxy
        {
            public int slot, itemId, appliedFrame;
            public uint key;
            public byte kind;
            public string guid, variant;
            public bool sineMotion, visible;
            public GameObject go;
            public tk2dBaseSprite sprite;
            public List<MonoBehaviour> babyAnimations;
        }
        private bool TryCompanionAnchor(int slot, out Vector2 anchor) { anchor = Vector2.zero; return false; }
        private bool TryResolveCompanionPrefab(byte kind, string guid, int item, string variant, out GameObject prefab)
        { prefab = null; return false; }
        private void ApplyCompanionFrame(CompanionProxy proxy) { }
        private void SetCompanionProxyVisible(CompanionProxy proxy, bool visible) { proxy.visible = visible; }
        private readonly List<byte[]> packets = new List<byte[]>();
        private int logCount;
        private void LogBoth(string message) { logCount++; }
        private bool BroadcastWorldPacket(byte[] packet) { packets.Add(packet); return true; }
        private int CompanionOwnerSlot() { return IsClient ? mySlot : 0; }
        private void DestroyCompanionProxy(Dictionary<uint, CompanionProxy> map, uint key, CompanionProxy proxy,
            string reason)
        {
            // 与真实实现同语义：已提升成原生幼龙的对象归 Boss 生命周期，这里只退表项。
            if (proxy.go != null && proxy.babyAnimations == null) UnityEngine.Object.Destroy(proxy.go);
            proxy.go = null;
            proxy.babyAnimations = null;
            if (map != null) map.Remove(key);
        }
        public List<byte[]> Packets { get { return packets; } }
        public bool Session { get { return sessionStarted; } }
        public int HostFloor { get { return hostFloorCounter; } }
        public int ClientFloor { get { return myFloor; } }
        public void TestCapture(BabyDragunController baby) { CaptureConvertedBabyDragun(baby); }
        public void TestRegister(BabyDragunController baby) { RegisterConvertedBabyDragun(baby); }
        public void TestTick() { TickBabyDragun(); }
        public void TestHandle(byte[] data) { HandleBabyDragun(data); }
        public void TestClear() { ClearBabyDragun(); }
        public void TestRetireProxy(byte slot, uint key) { RetireBabyDragunProxy(slot, key); }
        // 复刻 HandleCompanionEnds 的退休路径（只做 proxy 表这一半，跳过包形状/会话校验）。
        public void TestHandleEnds(uint[] keys)
        {
            List<int> slots = new List<int>(companionProxies.Keys);
            for (int s = 0; s < slots.Count; s++)
            {
                Dictionary<uint, CompanionProxy> map = companionProxies[slots[s]];
                for (int i = 0; i < keys.Length; i++)
                {
                    CompanionProxy proxy;
                    if (!map.TryGetValue(keys[i], out proxy)) continue;
                    if (proxy.babyAnimations != null) RetirePromotedBabyDragun(proxy);
                    DestroyCompanionProxy(map, keys[i], proxy, "owner said gone");
                }
                if (map.Count == 0) companionProxies.Remove(slots[s]);
            }
        }
        // 复刻 ApplyCompanionRecord 的"同 key 换身份"分支。
        public void TestApplyRecordKindChanged(byte slot, uint key, byte kind)
        {
            Dictionary<uint, CompanionProxy> map;
            if (!companionProxies.TryGetValue(slot, out map)) return;
            CompanionProxy proxy;
            if (!map.TryGetValue(key, out proxy) || proxy.kind == kind) return;
            if (proxy.babyAnimations != null) RetirePromotedBabyDragun(proxy);
            DestroyCompanionProxy(null, key, proxy, "identity changed");
        }
        // 等价于真实 ClearCompanionProxies：先按"已提升"退役，再走表项销毁。
        public void TestClearProxies(string reason)
        {
            List<int> slots = new List<int>(companionProxies.Keys);
            for (int s = 0; s < slots.Count; s++)
            {
                Dictionary<uint, CompanionProxy> map = companionProxies[slots[s]];
                List<uint> keys = new List<uint>(map.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    CompanionProxy proxy;
                    if (!map.TryGetValue(keys[i], out proxy)) continue;
                    if (proxy.babyAnimations != null) RetirePromotedBabyDragun(proxy);
                    DestroyCompanionProxy(map, keys[i], proxy, reason);
                }
            }
            companionProxies.Clear();
        }
        public void MoveBabyHead(float valueX, float valueY)
        {
            babyDragunView.sprites[0].transform.position = new Vector3(valueX, valueY, 0f);
        }
        public void SetClient(bool value, byte slot)
        {
            testClient = value;
            mySlot = slot;
        }
        public void SetPeer(byte slot, byte identity)
        {
            remotePlayers[slot] = new Peer { hasIdentity = true, charIdentity = identity };
        }
        public uint HostInstance { get { return babyDragunHost == null ? 0 : babyDragunHost.instanceKey; } }
        public uint HostCompanion { get { return babyDragunHost == null ? 0 : babyDragunHost.companionKey; } }
        public byte HostOwner { get { return babyDragunHost == null ? (byte)255 : babyDragunHost.ownerSlot; } }
        public int HostFloorValue { get { return babyDragunHost == null ? 0 : babyDragunHost.floor; } }
        public int ClientSprites { get { return babyDragunView == null || babyDragunView.sprites == null ? 0 : babyDragunView.sprites.Length; } }
        public GameObject ClientRoot { get { return babyDragunView == null ? null : babyDragunView.root; } }
        public uint ClientSequence { get { return babyDragunView == null ? 0 : babyDragunView.sequence; } }
        public byte ClientOwner { get { return babyDragunView == null ? (byte)255 : babyDragunView.ownerSlot; } }
        public bool ClientHidden { get { return babyDragunView != null && babyDragunView.hidden; } }
        public int ClientDepthUpdates
        {
            get
            {
                if (babyDragunView == null || babyDragunView.sprites == null) return 0;
                int updates = 0;
                for (int index = 0; index < babyDragunView.sprites.Length; index++)
                    if (babyDragunView.sprites[index] != null) updates += babyDragunView.sprites[index].zDepthUpdates;
                return updates;
            }
        }
        public bool ClientPureSpritesOnly
        {
            get
            {
                if (babyDragunView == null || babyDragunView.sprites == null) return false;
                for (int index = 0; index < babyDragunView.sprites.Length; index++)
                {
                    if (babyDragunView.sprites[index] == null) return false;
                    foreach (Component component in babyDragunView.sprites[index].gameObject.components)
                        if (!(component is tk2dSprite) && !(component is MeshRenderer)
                            && !(component is Transform)) return false;
                }
                return true;
            }
        }
        public void AddLocal(uint key, int itemId, UnityEngine.Object target)
        {
            companionLocalLive.Add(new LocalCompanion { key = key, kind = CompanionKindOrbital,
                itemId = itemId, target = target });
        }
        public bool Removed(uint key) { return companionRemovedKeys.Contains(key); }
        public int LocalCount { get { return companionLocalLive.Count; } }
        public void AddProxy(byte slot, uint key)
        {
            Dictionary<uint, CompanionProxy> map;
            if (!companionProxies.TryGetValue(slot, out map))
                companionProxies[slot] = map = new Dictionary<uint, CompanionProxy>();
            map[key] = new CompanionProxy { slot = slot, key = key, go = new GameObject("proxy") };
        }
        public void AddNativeProxy(byte slot, uint key, int itemId, BabyDragunController baby)
        {
            AddProxy(slot, key);
            CompanionProxy proxy = companionProxies[slot][key];
            proxy.go = baby.gameObject;
            proxy.itemId = itemId;
            proxy.kind = CompanionKindOrbital;
            proxy.babyAnimations = new List<MonoBehaviour> { baby.HeadAnimator };
            baby.HeadAnimator.enabled = false;
        }
        public bool HasProxy(byte slot, uint key)
        {
            Dictionary<uint, CompanionProxy> map;
            return companionProxies.TryGetValue(slot, out map) && map.ContainsKey(key);
        }
        public void MakeRoom(GameManager manager, Dungeonator.RoomHandler room)
        {
            room.area.basePosition = new IntVector2(0, 0);
            room.area.dimensions = new IntVector2(40, 40);
            manager.Dungeon = new Dungeonator.Dungeon
                { data = new Dungeonator.DungeonData { room = room, rooms = new List<Dungeonator.RoomHandler> { room } } };
        }
        public void SetRoom(BabyDragunController baby, Dungeonator.RoomHandler room)
        {
            if (baby.Parent == null) return;
            baby.Parent.aiActor = new AIActor { ParentRoom = room };
        }
    }
}
