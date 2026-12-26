using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace HarmonyLib {
    static class AccessTools {
        public static FieldInfo Field(Type type,string name) { return type.GetField(name, BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic); }
    }
}
namespace UnityEngine {
    class Object {
        public string name;
        public bool destroyed;
        public int destroys;
        public static void Destroy(Object target) { target.destroys++; target.destroyed=true; }
        public static bool operator ==(Object left,Object right) {
            if (ReferenceEquals(left,null)) return ReferenceEquals(right,null)||right.destroyed;
            if (ReferenceEquals(right,null)) return left.destroyed;
            return ReferenceEquals(left,right);
        }
        public static bool operator !=(Object left,Object right) { return !(left==right); }
        public override bool Equals(object other) { return ReferenceEquals(this,other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    struct Vector2 {
        public float x,y; public RoomHandler room;
        public static Vector2 zero {get{return new Vector2();}}
        public static Vector2 one {get{return new Vector2{x=1,y=1};}}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static Vector2 operator -(Vector2 left,Vector2 right) {return new Vector2{x=left.x-right.x,y=left.y-right.y};}
        public RoomHandler GetAbsoluteRoom(){return room;}
    }
    struct Color {
        public int rgb; public float a;
        public static Color white {get{return new Color{rgb=255,a=1};}}
        public static Color black {get{return new Color{rgb=0,a=1};}}
    }
    class Material : Object {
        public int rgb=77,writes; public float cutoff,alpha=1f;
        public Color GetColor(string key){if(key!="_OverrideColor")throw new Exception(key);return new Color{rgb=rgb,a=alpha};}
        public float GetFloat(string key){if(key!="_LuminanceCutoff")throw new Exception(key);return cutoff;}
        public void SetFloat(string key,float value){if(key!="_LuminanceCutoff")throw new Exception(key);cutoff=value;writes++;}
        public void SetColor(string key,Color value){if(key!="_OverrideColor")throw new Exception(key);rgb=value.rgb;alpha=value.a;writes++;}
    }
    static class Time { public static float unscaledTime; }
    static class Mathf { public static float Sqrt(float value){return (float)Math.Sqrt(value);} }
    enum KeyCode { None, V, K }
    static class Input { public static KeyCode down; public static int reads; public static bool GetKeyDown(KeyCode key){reads++;return down==key;} }
    class GameObject : Object { public bool activeInHierarchy=true; }
    class Renderer { public bool enabled=true; public GameObject gameObject=new GameObject(); }
    class MeshRenderer : Renderer {} class SkinnedMeshRenderer : Renderer {}
    class Transform {
        public PickupObject pickup;
        public Transform[] children = new Transform[0];
        public tk2dBaseSprite[] sprites = new tk2dBaseSprite[0];
        public Renderer[] renderers = new Renderer[0];
        public Action afterSprites, afterRenderers;
        public List<tk2dBaseSprite> spriteTarget;
        public List<Renderer> rendererTarget;
        public int childCount {get{return children.Length;}}
        public Transform GetChild(int index){return children[index];}
        public T GetComponent<T>() where T:class {return pickup as T;}
        public T[] GetComponentsInChildren<T>(bool includeInactive) {
            if (includeInactive) throw new Exception("inactive subtree requested");
            bool sprite = typeof(T) == typeof(tk2dBaseSprite);
            var result = (T[])(sprite ? sprites.Clone() : renderers.Clone());
            Action callback = sprite ? afterSprites : afterRenderers;
            if (callback != null) callback();
            return result;
        }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> target) {
            if (includeInactive) throw new Exception("inactive subtree requested");
            target.Clear();
            if (typeof(T) == typeof(tk2dBaseSprite)) {
                spriteTarget = (List<tk2dBaseSprite>)(object)target;
                spriteTarget.AddRange(sprites);
                if (afterSprites != null) afterSprites();
            } else {
                rendererTarget = (List<Renderer>)(object)target;
                rendererTarget.AddRange(renderers);
                if (afterRenderers != null) afterRenderers();
            }
        }
    }
}
namespace Dungeonator {
    class PrototypeDungeonRoom { public enum RoomCategory {NORMAL,SECRET} }
    class Area {public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;}
    class Secret { public bool IsOpen; }
    class RoomHandler {
        public bool WasEverSecretRoom; public Secret secretRoomManager; public Area area;
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects=new List<IPlayerInteractable>();
        public readonly List<IPlayerInteractable> items=new List<IPlayerInteractable>();
        readonly ReadOnlyCollection<IPlayerInteractable> view;
        public RoomHandler(){view=items.AsReadOnly();}
        public ReadOnlyCollection<IPlayerInteractable> GetRoomInteractables(){return view;}
        public bool IsRegistered(IPlayerInteractable item){return items.Contains(item);}
    }
    class DebugSettings { public bool DISABLE_OUTLINES; }
    class Dungeon { public DebugSettings debugSettings=new DebugSettings(); }
}
class tk2dBaseSprite : UnityEngine.Object {
    public Renderer renderer = new Renderer(); public Color color = Color.white; public Vector2 WorldCenter;
    public Transform transform = new Transform(); public Material outline; public int adds,removes;
}
static class SpriteOutlineManager {
    public static Material GetOutlineMaterial(tk2dBaseSprite sprite){return sprite.outline;}
    public static void AddOutlineToSprite(tk2dBaseSprite sprite,Color color,float offset){
        if(sprite.outline!=null || color.rgb!=255 || offset!=0.1f)throw new Exception("bad creation");
        sprite.outline=new Material();sprite.adds++;
    }
    public static void RemoveOutlineFromSprite(tk2dBaseSprite sprite,bool flag){
        if(flag || sprite.outline==null)throw new Exception("bad removal");
        sprite.removes++;sprite.outline=null;
    }
}
interface IPlayerInteractable {float GetOverrideMaxDistance();float GetDistanceToPoint(Vector2 position);}
class Interactable : UnityEngine.Object,IPlayerInteractable {
    public GameObject gameObject=new GameObject(); public int id; public float nativeDistance=2f,maxDistance;
    public int GetInstanceID(){return id;}
    public float GetDistanceToPoint(Vector2 position){return nativeDistance;}
    public float GetOverrideMaxDistance(){return maxDistance;}
}
class PickupObject : Interactable { public tk2dBaseSprite sprite; public Transform transform=new Transform(); public int PickupObjectId {get{return id;}} }
class CurrencyPickup : PickupObject {}
class DebrisObject {
    public bool IsPickupObject=true; public GameObject gameObject=new GameObject(); public Transform transform=new Transform();
    public tk2dBaseSprite sprite; public PickupObject pickup; public int id;
    public int GetInstanceID(){return id;} public T GetComponent<T>() where T:class{return pickup as T;}
}
static class StaticReferenceManager { public static readonly List<DebrisObject> AllDebris=new List<DebrisObject>(); }
class RewardPedestal : Interactable { public bool pickedUp; public PickupObject contents; private tk2dBaseSprite m_itemDisplaySprite; public void Show(tk2dBaseSprite sprite){m_itemDisplaySprite=sprite;} }
class ShopItemController : Interactable { public bool Acquired; public PickupObject item; public tk2dBaseSprite sprite; }
enum PlayerInputState {AllInput,FoyerInputOnly,Other}
class PlayerController { public object specRigidbody=new object(); public RoomHandler CurrentRoom; public Vector2 CenterPosition; public bool IsInputOverridden; public PlayerInputState CurrentInputState; }
class GameManager {
    public static GameManager Instance; public static bool HasInstance {get{return Instance!=null;}}
    public Dungeon Dungeon=new Dungeon(); public PlayerController PrimaryPlayer=new PlayerController(); public bool IsLoadingLevel,IsPaused,IsFoyer;
    public object MainCameraController=new object();
}
