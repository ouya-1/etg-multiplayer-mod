using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int handle;
        public bool IsValid() { return handle > 0; }
        public static bool operator ==(Scene left, Scene right) { return left.handle == right.handle; }
        public static bool operator !=(Scene left, Scene right) { return !(left == right); }
        public override bool Equals(object value) { return value is Scene && this == (Scene)value; }
        public override int GetHashCode() { return handle; }
    }
}
namespace UnityEngine
{
    public class Object
    {
        public string name = "fixture";
        public bool destroyed;
        private int instanceIdentity = System.Threading.Interlocked.Increment(ref nextInstanceIdentity);
        private static int nextInstanceIdentity;
        public int GetInstanceID() { return instanceIdentity; }
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            if (ReferenceEquals(left, null)) return ReferenceEquals(right, null) || right.destroyed;
            if (ReferenceEquals(right, null)) return left.destroyed;
            return ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
        public static Object Instantiate(Object original) { return ShopWorld.Clone((GameObject)original); }
        public static GameObject Instantiate(GameObject original) { return ShopWorld.Clone(original); }
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation)
        { GameObject clone = Instantiate(original); clone.transform.position = position; return clone; }
        public static void Destroy(Object target, float delay = 0) { if (target) ShopWorld.Current.pending.Add(target); }
        public static T[] FindObjectsOfType<T>() where T : Object { return Resources.FindObjectsOfTypeAll<T>().Where(value => !(value is Component) || ((Component)(Object)value).gameObject.activeInHierarchy).ToArray(); }
    }
    public partial class GameObject : Object
    {
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public SceneManagement.Scene scene = new SceneManagement.Scene { handle = 1 };
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return this && activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public GameObject(string objectName = "fixture")
        { name = objectName; transform = new Transform { gameObject = this }; ShopWorld.Current.objects.Add(this); }
        public void SetActive(bool value)
        {
            activeSelf = value;
            if (!value) ShopWorld.Current.StopUnder(this);
        }
        public T AddComponent<T>() where T : Component, new() { T component = new T { gameObject = this }; components.Add(component); return component; }
        public T GetComponent<T>() where T : class { return components.FirstOrDefault(value => value && value is T) as T; }
        public T GetComponentInParent<T>() where T : class { return GetComponent<T>() ?? (transform.parent == null ? null : transform.parent.gameObject.GetComponentInParent<T>()); }
        public T GetComponentInChildren<T>() where T : class { return GetComponentsInChildren<T>(true).FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : class
        {
            return ShopWorld.Current.objects.Where(root => root && root.transform.IsUnder(transform) && (includeInactive || root.activeInHierarchy))
                .SelectMany(root => root.components).Where(value => value && value is T).Cast<T>().ToArray();
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponentInChildren<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : class { return gameObject.GetComponentsInChildren<T>(includeInactive); }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public object StartCoroutine(IEnumerator routine) { throw new NotSupportedException("Unselected coroutine boundary"); }
        public void StopCoroutine(object routine) { }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        private Transform parentValue;
        public Transform parent
        {
            get { return parentValue; }
            set { Vector3 worldPosition=position;parentValue=value;position=worldPosition; }
        }
        public Vector3 localPosition;
        public Vector3 position
        {
            get { return parent == null ? localPosition : parent.position + localPosition; }
            set { localPosition=parent == null ? value : value-parent.position; }
        }
        public bool IsUnder(Transform ancestor) { for (Transform current = this; current != null; current = current.parent) if (ReferenceEquals(current, ancestor)) return true; return false; }
        public Transform Find(string child) { return ShopWorld.Current.objects.FirstOrDefault(root => root.transform.parent == this && root.name == child)?.transform; }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 up { get { return new Vector2(0,1); } }
        public static Vector2 down { get { return new Vector2(0,-1); } }
        public float sqrMagnitude { get { return x*x+y*y; } }
        public Vector2 normalized { get { float magnitude=(float)Math.Sqrt(sqrMagnitude); return magnitude == 0 ? zero : this*(1/magnitude); } }
        public Vector3 ToVector3ZUp(float depth = 0) { return new Vector3(x,y,depth); }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x),(int)Math.Floor(y)); }
        public RoomHandler GetAbsoluteRoom() { return ShopWorld.Current.RoomAt(this); }
        public static float Distance(Vector2 left, Vector2 right) { return (float)Math.Sqrt((left-right).sqrMagnitude); }
        public static float Dot(Vector2 left, Vector2 right) { return left.x*right.x+left.y*right.y; }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x+right.x,left.y+right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x-right.x,left.y-right.y); }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x*factor,value.y*factor); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x==right.x && left.y==right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left==right); }
        public override bool Equals(object value) { return value is Vector2 && this==(Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x,value.y,0); }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float horizontal,float vertical,float depth) { x=horizontal;y=vertical;z=depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector2 XY() { return new Vector2(x,y); }
        public Vector3 WithZ(float depth) { return new Vector3(x,y,depth); }
        public Vector3 normalized { get { float magnitude=(float)Math.Sqrt(x*x+y*y+z*z); return magnitude==0?zero:this*(1/magnitude); } }
        public Vector3 Quantize(float step) { return this; }
        public IntVector2 IntXY(VectorConversions conversion=VectorConversions.Floor) { return XY().ToIntVector2(conversion); }
        public RoomHandler GetAbsoluteRoom() { return XY().GetAbsoluteRoom(); }
        public static Vector3 operator +(Vector3 left,Vector3 right) { return new Vector3(left.x+right.x,left.y+right.y,left.z+right.z); }
        public static Vector3 operator -(Vector3 left,Vector3 right) { return new Vector3(left.x-right.x,left.y-right.y,left.z-right.z); }
        public static Vector3 operator *(Vector3 value,float factor) { return new Vector3(value.x*factor,value.y*factor,value.z*factor); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x,value.y); }
    }
    public struct Quaternion { public static Quaternion identity; }
    public struct Bounds { public Vector3 center,min,max; }
    public struct Color { public static Color black,white; }
    public static class Mathf
    {
        public static int Min(int left,int right) { return Math.Min(left,right); }
        public static float Min(float left,float right) { return Math.Min(left,right); }
        public static int Max(int left,int right) { return Math.Max(left,right); }
        public static float Max(float left,float right) { return Math.Max(left,right); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Sign(float value) { return value < 0 ? -1 : 1; }
    }
    public static class Random
    {
        public static float value { get { return ShopWorld.Current.randomValue; } }
        public static int Range(int minimum,int maximum) { return minimum; }
    }
    public class Material : Object { public void SetFloat(string key,float value) { } }
    public class Renderer : Component { public bool enabled=true; public Material material=new Material(); }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        { return ShopWorld.Current.objects.Where(root => root).SelectMany(root => root.components).Where(value => value && value is T).Cast<T>().ToArray(); }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Debug
    {
        public static void Log(object value) { Console.WriteLine("NATIVE "+value); }
        public static void LogWarning(object value) { Console.WriteLine("NATIVE_WARNING "+value); }
        public static void LogError(object value) { Console.WriteLine("NATIVE_ERROR "+value); }
    }
    public class HeaderAttribute : Attribute { public HeaderAttribute(string text) { } }
}
public class LongEnumAttribute : Attribute { }
public class ShopWorld
{
    public static ShopWorld Current;
    public readonly List<GameObject> objects=new List<GameObject>();
    public readonly List<UnityEngine.Object> pending=new List<UnityEngine.Object>();
    public readonly List<ShopStart> starts=new List<ShopStart>();
    public readonly Dictionary<int,PickupObject> prefabs=new Dictionary<int,PickupObject>();
    public readonly List<RoomHandler> rooms=new List<RoomHandler>();
    public readonly List<string> events=new List<string>();
    public readonly List<string> nativeCalls=new List<string>();
    public float randomValue=.5f;
    public int warps,grants,statWrites,flagWrites,setupSelections,differentiators,animationEvents;
    public GameManager manager;
    public GameStatsManager stats;
    public MidGameStaticShopData staticShop=new MidGameStaticShopData();
    public sealed class ShopStart { public BaseShopController shop; public IEnumerator iterator; public bool invoked,ended,cancelled; }
    public ShopWorld()
    {
        Current=this; manager=new GameManager(); stats=new GameStatsManager(); Activate();
        rooms.Add(manager.Dungeon.data.room); manager.PrimaryPlayer=Player();
        prefabs.Add(101,Item<PassiveItem>(101,20)); prefabs.Add(102,Item<PlayerItem>(102,25));
        prefabs.Add(103,Item<PlayerItem>(103,15)); prefabs.Add(104,Item<SpecialKeyItem>(104,115));
        prefabs.Add(105,Item<PassiveItem>(105,5)); prefabs[105].PersistsOnPurchase=true;
        prefabs.Add(106,Item<KeyBulletPickup>(106,10));
        prefabs.Add(107,Item<Gun>(107,30));
        prefabs.Add(108,Item<PlayerItem>(108,30));
        prefabs.Add(109,Item<PassiveItem>(109,35));
    }
    public void Activate() { Current=this; GameManager.Instance=manager; GameStatsManager.Instance=stats; BaseShopController.LoadFromMidGameSave(staticShop); }
    public void Suspend() { staticShop=BaseShopController.GetStaticShopDataForMidGameSave(); }
    public RoomHandler RoomAt(Vector2 position) { return rooms.OrderBy(room => Math.Abs(room.origin.x-position.x)).First(); }
    public static GameObject Visual(string name)
    {
        GameObject root=new GameObject(name); root.AddComponent<Renderer>(); root.AddComponent<tk2dSprite>(); root.AddComponent<SpeculativeRigidbody>(); return root;
    }
    public static T Item<T>(int identity,int price) where T : PickupObject,new()
    {
        GameObject root=Visual("item-"+identity); root.scene=new UnityEngine.SceneManagement.Scene();
        T item=root.AddComponent<T>(); item.PickupObjectId=identity; item.PurchasePrice=price;
        EncounterTrackable encounter=root.AddComponent<EncounterTrackable>(); encounter.EncounterGuid="item-"+identity;
        return item;
    }
    public static PlayerController Player()
    {
        PlayerController player=Visual("player").AddComponent<PlayerController>();
        player.GunPivot=new GameObject("pivot").transform; player.GunPivot.parent=player.transform;
        player.CurrentRoom=GameManager.Instance.Dungeon.data.room; return player;
    }
    public static GameObject Clone(GameObject original)
    {
        GameObject clone=Visual(original.name);
        PickupObject item=original.GetComponent<PickupObject>();
        if (item!=null)
        {
            PickupObject copy=(PickupObject)Activator.CreateInstance(item.GetType()); copy.gameObject=clone; clone.components.Add(copy);
            foreach (FieldInfo field in item.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public))
                if (!field.IsInitOnly && field.DeclaringType!=typeof(Component) && field.DeclaringType!=typeof(UnityEngine.Object)) field.SetValue(copy,field.GetValue(item));
            EncounterTrackable encounter=clone.AddComponent<EncounterTrackable>(); encounter.EncounterGuid=item.encounterTrackable.EncounterGuid;
        }
        return clone;
    }
    public BaseShopController Shop(BaseShopController.AdditionalShopType kind,int[] first,int[] second=null,int[] subsidiary=null,float coordinate=20,bool startFsm=true)
    {
        RoomHandler room=new RoomHandler { origin=new Vector2(coordinate,0) }; rooms.Add(room);
        GameObject roomRoot=new GameObject("room"); roomRoot.transform.position=room.origin; room.root=roomRoot;
        GameObject root=new GameObject("shop"); root.transform.parent=roomRoot.transform; root.transform.localPosition=Vector3.zero;
        BaseShopController shop=root.AddComponent<BaseShopController>(); shop.baseShopType=kind;
        shop.spawnPositions=Anchors(root,first.Length,0); shop.spawnPositionsGroup2=Anchors(root,second==null?0:second.Length,4);
        shop.shopItems=new GenericLootTable(first); shop.shopItemsGroup2=second==null?null:new GenericLootTable(second);
        shop.spawnGroupTwoItem1Chance=shop.spawnGroupTwoItem2Chance=shop.spawnGroupTwoItem3Chance=1;
        manager.RewardManager.queue.Clear(); if (second!=null) foreach(int identity in second) manager.RewardManager.queue.Enqueue(identity);
        if(kind==BaseShopController.AdditionalShopType.RESRAT_SHORTCUT) foreach(int identity in first) manager.RewardManager.queue.Enqueue(identity);
        GameObject keeper=Visual("keeper"); keeper.transform.parent=root.transform; keeper.transform.localPosition=Vector3.zero;
        keeper.AddComponent<AIAnimator>(); keeper.AddComponent<tk2dSpriteAnimator>().Play("idle"); keeper.AddComponent<BehaviorSpeculator>(); keeper.AddComponent<AIBulletBank>();
        TalkDoerLite talk=keeper.AddComponent<TalkDoerLite>(); talk.IsInteractable=true;
        if(kind==BaseShopController.AdditionalShopType.NONE)
        {
            shop.cat=Visual("cat"); shop.cat.transform.parent=root.transform; shop.cat.transform.localPosition=Vector3.zero;
            UltraFortunesFavor fortune=keeper.AddComponent<UltraFortunesFavor>(); fortune.Start();
        }
        shop.shopkeepFSM=keeper.AddComponent<PlayMakerFSM>();
        if(kind==BaseShopController.AdditionalShopType.NONE)
        {
            shop.shopkeepFSM.FsmName="Shopkeeper FSM";
            shop.shopkeepFSM.FsmStates=new[] {new HutongGames.PlayMaker.FsmState {Name="Idlin"},new HutongGames.PlayMaker.FsmState {Name="Idle"}};
            shop.shopkeepFSM.FsmVariables.FindFsmString("IdleAnimName").Value="idle";
        }
        if(startFsm)shop.shopkeepFSM.Start();
        if(subsidiary!=null)
        {
            GameObject zoneRoot=Visual("zone"); zoneRoot.transform.parent=root.transform; zoneRoot.transform.localPosition=Vector3.zero;
            ShopSubsidiaryZone zone=zoneRoot.AddComponent<ShopSubsidiaryZone>(); zone.spawnPositions=Anchors(zoneRoot,subsidiary.Length,8); zone.shopItems=new GenericLootTable(subsidiary);
            room.zones.Add(zone);
        }
        shop.ConfigureOnPlacement(room); starts.Add(new ShopStart { shop=shop }); return shop;
    }
    private static Transform[] Anchors(GameObject root,int count,int offset)
    {
        List<Transform> anchors=new List<Transform>();
        for(int index=0;index<count;index++) { GameObject anchor=new GameObject("anchor-"+offset+"-"+index); anchor.transform.parent=root.transform; anchor.transform.localPosition=new Vector3(offset+index,1,0); anchors.Add(anchor.transform); }
        return anchors.ToArray();
    }
    public void Frame()
    {
        Time.frameCount++;
        foreach(ShopStart start in starts.ToArray())
        {
            if(start.cancelled||start.ended||!start.shop.gameObject.activeInHierarchy) continue;
            if(!start.invoked) { start.invoked=true; start.iterator=(IEnumerator)AccessTools.Method(typeof(BaseShopController),"Start").Invoke(start.shop,null); }
            if(!start.iterator.MoveNext()) start.ended=true;
        }
        FlushDestroy();
    }
    public void FinishLoading()
    {
        manager.IsLoadingLevel=true; Dungeon.IsGenerating=true; Frame(); Frame();
        Dungeon.IsGenerating=false; Frame(); Frame(); manager.IsLoadingLevel=false;
    }
    public void StopUnder(GameObject root)
    { foreach(ShopStart start in starts) if(start.invoked&&!start.ended&&start.shop.transform.IsUnder(root.transform)) start.cancelled=true; }
    public void FlushDestroy()
    {
        while(pending.Count>0)
        {
            UnityEngine.Object value=pending[0]; pending.RemoveAt(0); if(!value) continue;
            GameObject root=value as GameObject;
            if(root!=null)
            {
                StopUnder(root);
                foreach(GameObject child in objects.Where(candidate=>candidate&&candidate!=root&&candidate.transform.parent==root.transform).ToArray()) pending.Add(child);
                foreach(Component component in root.components.ToArray()) Retire(component);
                root.destroyed=true;
            }
            else Retire(value);
        }
    }
    private static void Retire(UnityEngine.Object target)
    {
        if(!target) return;
        MethodInfo method=AccessTools.Method(target.GetType(),"OnDestroy"); if(method!=null) method.Invoke(target,null);
        target.destroyed=true;
    }
    public static List<ShopItemController> Items(BaseShopController shop) { return (List<ShopItemController>)AccessTools.Field(typeof(BaseShopController),"m_itemControllers").GetValue(shop); }
    public static TalkDoerLite Keeper(BaseShopController shop) { return shop.shopkeepFSM.GetComponent<TalkDoerLite>(); }
    public static void UpdateShop(BaseShopController shop) { AccessTools.Method(typeof(BaseShopController),"Update").Invoke(shop,null); }
}

public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x,y;
    public IntVector2(int horizontal,int vertical) { x=horizontal;y=vertical; }
}
public static class FixtureExtensions
{ public static T GetOrAddComponent<T>(this GameObject root) where T : Component,new() { return root.GetComponent<T>()??root.AddComponent<T>(); } }
public interface IPlayerInteractable { }
public interface IPlaceConfigurable { }
public class BraveBehaviour : MonoBehaviour
{
    public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public EncounterTrackable encounterTrackable { get { return GetComponent<EncounterTrackable>(); } }
    public AIAnimator aiAnimator { get { return GetComponent<AIAnimator>(); } }
    public tk2dSpriteAnimator spriteAnimator { get { return GetComponent<tk2dSpriteAnimator>(); } }
    public BehaviorSpeculator behaviorSpeculator { get { return GetComponent<BehaviorSpeculator>(); } }
    public AIBulletBank bulletBank { get { return GetComponent<AIBulletBank>(); } }
    public UltraFortunesFavor ultraFortunesFavor { get { return GetComponent<UltraFortunesFavor>(); } }
    public AIActor aiActor { get { return GetComponent<AIActor>(); } }
    public void RegenerateCache() { }
    protected virtual void OnDestroy() { }
}
public class DungeonPlaceableBehaviour : BraveBehaviour { }
public class tk2dBaseSprite : Component
{
    public enum Anchor { MiddleCenter }
    public bool outlined,depthUsesTrimmedBounds,IsPerpendicular,usesOverrideMaterial;
    public float HeightOffGround;
    public int spriteId;
    public object Collection;
    public Renderer renderer { get { return GetComponent<Renderer>()??gameObject.AddComponent<Renderer>(); } }
    public Vector2 WorldCenter { get { return transform.position; } }
    public Vector2 WorldBottomCenter { get { return transform.position; } }
    public void SetSprite(object collection,int identity) { Collection=collection;spriteId=identity; }
    public void SetSprite(string name) { }
    public void PlaceAtPositionByAnchor(Vector3 position,Anchor anchor) { transform.position=position; }
    public Bounds GetBounds() { return new Bounds { min=new Vector3(-.5f,-.5f,0),max=new Vector3(.5f,.5f,0) }; }
    public void UpdateZDepth() { }
    public void AttachRenderer(tk2dBaseSprite child) { }
    public void ForceBuild() { }
    public void ForceUpdateMaterial() { }
}
public class tk2dSprite : tk2dBaseSprite { }
public static class SpriteOutlineManager
{
    public static void AddOutlineToSprite(tk2dBaseSprite sprite,Color color,float thickness=.1f,float softness=.05f) { sprite.outlined=true; }
    public static void RemoveOutlineFromSprite(tk2dBaseSprite sprite,bool deparent=false) { sprite.outlined=false; }
    public static bool HasOutline(tk2dBaseSprite sprite) { return sprite.outlined; }
}
public enum CollisionLayer { HighObstacle,Projectile,BulletBlocker,BeamBlocker }
public enum ColliderType { HitBox }
public class PixelCollider
{
    public enum PixelColliderGeneration { Circle }
    public PixelColliderGeneration ColliderGenerationMode;
    public CollisionLayer CollisionLayer;
    public int ManualDiameter,ManualOffsetX,ManualOffsetY;
    public bool IsTrigger;
    public Vector2 UnitCenter,UnitDimensions=new Vector2(1,1);
    public void Regenerate(Transform transform) { }
}
public class CollisionData { }
public class SpeculativeRigidbody : MonoBehaviour
{
    public delegate void OnPreRigidbodyCollisionDelegate(SpeculativeRigidbody body,PixelCollider collider,SpeculativeRigidbody other,PixelCollider otherCollider);
    public delegate void OnTriggerDelegate(SpeculativeRigidbody body,SpeculativeRigidbody other,CollisionData collision);
    public OnPreRigidbodyCollisionDelegate OnPreRigidbodyCollision;
    public OnTriggerDelegate OnTriggerCollision;
    public List<PixelCollider> PixelColliders=new List<PixelCollider>();
    public PixelCollider HitboxPixelCollider=new PixelCollider(),PrimaryPixelCollider=new PixelCollider();
    public Vector2 UnitCenter { get { return transform.position; } }
    public bool CollideWithOthers=true;
    public void Initialize() { }
    public Vector2 GetUnitCenter(ColliderType type) { return UnitCenter; }
}
public static class PhysicsEngine
{
    public static bool SkipCollision;
    public static int UnitToPixel(float value) { return (int)(value*16); }
    public static IntVector2 UnitToPixel(Vector2 value) { return new IntVector2(UnitToPixel(value.x),UnitToPixel(value.y)); }
    public static void UpdatePosition(SpeculativeRigidbody body) { }
}
public static class DepthLookupManager { public static void ProcessRenderer(Renderer renderer) { } }
public class PickupObject : BraveBehaviour
{
    public enum ItemQuality { EXCLUDED=-100,SPECIAL=-50,COMMON=0,D=1,C=2,B=3,A=4,S=5 }
    public int PickupObjectId,PurchasePrice;
    public ItemQuality quality=ItemQuality.C;
    public bool PersistsOnPurchase,PreventSaveSerialization,HasBeenStatProcessed,HasProcessedStatMods,ItemSpansBaseQualityTiers,ItemRespectsHeartMagnificence;
    protected bool m_isBeingEyedByRat;
    protected Color m_alienPickupColor;
    public string DisplayName="fixture";
    public virtual void Pickup(PlayerController player) { throw new NotSupportedException("Unselected pickup type"); }
    public virtual void MidGameSerialize(List<object> data) { }
    public virtual void MidGameDeserialize(List<object> data) { }
    public void OnSharedPickup() { }
    public void GetRidOfMinimapIcon() { }
    public bool ShouldBeDestroyedOnExistence() { return false; }
    public void HandleLootMods(PlayerController player) { }
    public void HandleEncounterable(PlayerController player) { }
    public bool CanActuallyBeDropped(PlayerController player) { return true; }
    public static void HandlePickupCurseParticles(tk2dBaseSprite sprite,float rate) { }
}
public partial class PassiveItem : PickupObject,IPlayerInteractable
{
    protected bool m_pickedUp,m_pickedUpThisRun;
    protected PlayerController m_owner;
    public bool suppressPickupVFX;
    public int ArmorToGainOnInitialPickup;
    public StatModifier[] passiveStatModifiers=new StatModifier[0];
    public Action<PlayerController> OnPickedUp;
}
public partial class PlayerItem : PickupObject,IPlayerInteractable
{
    protected bool m_pickedUp,m_pickedUpThisRun;
    public bool ForceAsExtant,canStack;
    public int numberOfUses=1;
    public StatModifier[] passiveStatModifiers=new StatModifier[0];
    public PlayerController LastOwner;
    public Action<PlayerController> OnPickedUp;
    public Action OnPreDropEvent;
    private int remainingRoomCooldown,m_baseSpriteID;
    private float remainingTimeCooldown,remainingDamageCooldown;
    protected void OnPreDrop(PlayerController player) { }
    protected void CopyStateFrom(PlayerItem other) { }
    public void ResetSprite() { }
}
public class RobotUnlockTelevisionItem : PlayerItem { }
public class TeleporterPrototypeItem : PlayerItem { }
public class ChestTeleporterItem : PlayerItem { }
public class MetronomeItem : PassiveItem { }
public class BankMaskItem : PassiveItem { }
public class BankBagItem : PassiveItem { }
public class PaydayDrillItem : PlayerItem { }
public class ItemBlueprintItem : PickupObject
{
    public bool UsesCustomCost;
    public int CustomCost;
    public GungeonFlags SaveFlagToSetOnAcquisition;
    public string HologramIconSpriteName;
}
public class KeyBulletPickup : PickupObject { public int numberKeyBullets=1; }
public class HealthPickup : PickupObject,IPlayerInteractable { public float healAmount;public int armorAmount; }
public class AmmoPickup : PickupObject,IPlayerInteractable { public enum AmmoPickupMode { FULL_AMMO,SPREAD_AMMO } public AmmoPickupMode mode; }
public class CurrencyPickup : PickupObject { public int currencyValue; }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public class BulletThatCanKillThePast : PickupObject { }
public class Gun : PickupObject
{
    public int ammo,ClipShotsRemaining,ClipCapacity=6,AdjustedMaxAmmo=100;
    public bool CanGainAmmo=true,InfiniteAmmo,HasBeenPickedUp,HasEverBeenAcquiredByPlayer,IsMinusOneGun,CanBeDropped=true,CanBeSold=true;
    public List<int> DuctTapeMergedGunIDs=new List<int>();
    public void CeaseAttack(bool value) { }
    public void ForceImmediateReload() { ClipShotsRemaining=ClipCapacity; }
    public DebrisObject DropGun(float force) { throw new NotSupportedException("Gun drop excluded"); }
}
public static class DuctTapeItem { public static void DuctTapeGuns(Gun source,Gun target) { throw new NotSupportedException("Merged guns excluded"); } }
public class JournalData { public string PrimaryDisplayName,NotificationPanelDescription,AmmonomiconFullEntry,AmmonomiconSprite; }
public class DungeonPrerequisite { public enum PrerequisiteType { FLAG } public PrerequisiteType prerequisiteType;public GungeonFlags saveFlagToCheck; }
public class EncounterTrackable : MonoBehaviour
{
    public static bool SuppressNextNotification;
    public bool m_doNotificationOnEncounter,DoNotificationOnEncounter;
    public string EncounterGuid;
    public JournalData journalData=new JournalData();
    public DungeonPrerequisite[] prerequisites=new DungeonPrerequisite[0];
    public bool PrerequisitesMet() { return true; }
    public void HandleEncounter() { }
}
public class SquishyBounceWiggler : MonoBehaviour { }
public static class PileOfDarkSoulsPickup { public static bool IsPileOfDarkSoulsPickup; }
public class Bloodthirst : MonoBehaviour { }
public class GameActor : BraveBehaviour { }
public class AIActor : GameActor { public bool IsBlackPhantom; }
public class HealthHaver
{
    private float health=3;
    public float Armor,CursedMaximum;
    public bool IsDead,PreventAllDamage;
    public bool IsAlive { get { return !IsDead; } }
    public float GetCurrentHealth() { return health; }
    public float GetMaxHealth() { return 3; }
    public float GetCurrentHealthPercentage() { return health/3; }
    public void ForceSetCurrentHealth(float value) { health=value; }
}
public class Consumables { public int Currency,KeyBullets; }
public partial class PlayerStats
{
    public int NumBlanksPerFloor=2,NumBlanksPerFloorCoop=2;
    public float GetStatValue(StatType type) { return type==StatType.GlobalPriceMultiplier?1:0; }
    public void RecalculateStats(PlayerController player,bool first=true,bool second=true) { }
}
public partial class StatModifier
{
    public PlayerStats.StatType statToBoost; public ModifyMethod modifyType; public float amount;public bool ignoredForSaveData;
    public bool isMeatBunBuff;
}
public class GunInventory
{
    public List<Gun> AllGuns=new List<Gun>(); public bool ForceNoGun;
    public Gun AddGunToInventory(Gun original,bool makeActive)
    { throw new NotSupportedException("Gun mounting excluded; item/personal shop cases use passive or active pickups"); }
    public void DestroyAllGuns() { foreach(Gun gun in AllGuns) UnityEngine.Object.Destroy(gun.gameObject); AllGuns.Clear(); }
    public Gun GetTargetGunWithChange(int direction) { return AllGuns.FirstOrDefault(); }
    public void ChangeGun(int amount,bool first,bool second) { }
}
public partial class PlayerController : GameActor
{
    public enum EscapeSealedRoomStyle { TELEPORTER }
    public Transform GunPivot;
    public HealthHaver healthHaver=new HealthHaver();
    public PlayerStats stats=new PlayerStats(); public Consumables carriedConsumables=new Consumables(); public GunInventory inventory=new GunInventory();
    public List<PassiveItem> passiveItems=new List<PassiveItem>(); public List<PlayerItem> activeItems=new List<PlayerItem>();
    public List<PickupObject> additionalItems=new List<PickupObject>();
    public List<StatModifier> ownerlessStatModifiers=new List<StatModifier>(); public List<int> startingActiveItemIds=new List<int>();
    public bool IsThief,IsCapableOfStealing,CharacterUsesRandomGuns,IsUsingAlternateCostume,HasTakenDamageThisRun,HasFiredNonStartingGun,IsTemporaryEeveeForUnlock;
    public bool ForceRefreshInteractable,IsFiring,IsGhost,IsStealthed;
    public bool IsDarkSoulsHollow;
    public int Blanks,MasteryTokensCollectedThisRun,DeathsThisRun;
    public PlayableCharacters characterIdentity;
    public Gun CurrentGun;
    public RoomHandler CurrentRoom;
    public Vector3 unadjustedAimPoint,LockedApproximateSpriteCenter;
    public Vector2 NonZeroLastCommandedDirection=Vector2.up;
    public Vector2 CenterPosition { get { return transform.position; } }
    public PlayerItem CurrentItem { get { return activeItems.Count==0?null:activeItems[Math.Min(m_selectedItemIndex,activeItems.Count-1)]; } }
    private int m_selectedItemIndex;
    private bool m_preventItemSwitching,m_suppressItemSwitchTo;
    private object m_currentActiveItemDestructionCoroutine,m_turboSpeedModifier,m_turboRollSpeedModifier,m_turboEnemyBulletModifier;
    public void RemoveActiveItemAt(int index) { UnityEngine.Object.Destroy(activeItems[index].gameObject); activeItems.RemoveAt(index); }
    public void RemoveAllPassiveItems() { foreach(PassiveItem item in passiveItems) UnityEngine.Object.Destroy(item.gameObject); passiveItems.Clear(); }
    public void RemoveAllActiveItems() { foreach(PlayerItem item in activeItems) UnityEngine.Object.Destroy(item.gameObject); activeItems.Clear(); }
    public void ChangeToRandomGun() { throw new NotSupportedException("Random gun grant excluded"); }
    public void HandleItemPurchased(ShopItemController item) { ShopWorld.Current.events.Add("purchased"); }
    public void HandleItemStolen(ShopItemController item) { ShopWorld.Current.events.Add("stolen"); }
    public void DidUnstealthyAction() { ShopWorld.Current.events.Add("unstealthy"); }
    public void DoVibration(Vibration.Time time,Vibration.Strength strength) { }
    public void SwapToAlternateCostume() { IsUsingAlternateCostume=!IsUsingAlternateCostume; }
    public void WarpToPoint(Vector2 position,bool first,bool second) { ShopWorld.Current.warps++;ShopWorld.Current.nativeCalls.Add("warp");transform.position=position; CurrentRoom=position.GetAbsoluteRoom(); CurrentRoom.Enter(this); }
    public int recoveryMoves;
    public void Reinitialize() { recoveryMoves++; }
    public void ForceChangeRoom(RoomHandler room) { CurrentRoom=room; }
    public void EscapeRoom(EscapeSealedRoomStyle style,bool resetCurrentRoom) { CurrentRoom=GameManager.Instance.Dungeon.data.room; }
    public void ReuniteWithOtherPlayer(PlayerController player) { CurrentRoom=player.CurrentRoom; }
}
public static class Vibration { public enum Time { Quick } public enum Strength { Medium } }
public static class PlatformInterface { public static void SetAlienFXColor(Color color,float duration) { } }
public class DebrisObject : BraveBehaviour
{
    public bool shouldUseSRBMotion,canRotate;public float angularVelocity,additionalHeightBoost;
    public EphemeralObject.EphemeralPriority Priority;
    public Action<DebrisObject> OnGrounded,OnTouchedGround;
    public void Trigger(Vector3 velocity,float height) { }
    public void FlagAsPickup() { }
    public void AssignFinalWorldDepth(float depth) { }
}
public class EphemeralObject { public enum EphemeralPriority { Critical } }
public static partial class LootEngine
{
    private static void PostprocessGunSpawn(Gun gun) { }
    public static void SpawnCurrency(Vector2 position,int amount) { throw new NotSupportedException("Robot bonus excluded"); }
}
public static class GlobalItemIds { public const int UnfinishedGun=251,FinishedGun=602; }
public static class PickupObjectDatabase { public static PickupObject GetById(int identity) { PickupObject item; return ShopWorld.Current.prefabs.TryGetValue(identity,out item)?item:null; } }
public static class AkSoundEngine { public static void PostEvent(string name,GameObject target) { } }
public static class ResourceCache { public static GameObject Acquire(string name) { return (GameObject)BraveResources.Load(name); } }
public static class BraveResources
{
    public static UnityEngine.Object Load(string path)
    { GameObject root=ShopWorld.Visual(path.Split('/').Last()); root.scene=new UnityEngine.SceneManagement.Scene(); return root; }
}
public static class BraveTime { public static float DeltaTime=.1f; }
public static class BraveRandom { public static float GenerationRandomValue() { return UnityEngine.Random.value; } }
public static class StringTableManager { public static string GetEnemiesString(string text) { return text; } }
public class Minimap
{ public static Minimap Instance=new Minimap();public static bool HasInstance=true;public void RegisterRoomIcon(RoomHandler room,GameObject icon) { } }
public class GameUIRoot
{
    public static GameUIRoot Instance=new GameUIRoot();public bool BossHealthBarVisible;
    public NotificationController notificationController=new NotificationController();
    public void DeregisterDefaultLabel(Transform item) { }
    public void UpdatePlayerConsumables(Consumables consumables) { }
    public void AddPassiveItemToDock(PassiveItem item,PlayerController player) { }
    public void InformNeedsReload(PlayerController player,Vector3 offset,float duration,string message) { }
}
public class NotificationController { public void DoNotification(EncounterTrackable item,bool onlyIfSynergy) { } }
public class ShopController : BraveBehaviour
{ public float ItemHeightOffGroundModifier;public GameObject shopItemShadowPrefab;public virtual void PurchaseItem(ShopItemController item,bool actualPurchase=true,bool allowSign=true) { throw new NotSupportedException("Legacy ShopController excluded"); } public void NotifyFailedPurchase(ShopItemController item) { } }
public class MetaShopController : ShopController { }
public partial class ShopItemController : BraveBehaviour,IPlayerInteractable
{ public void OnExitRange(PlayerController player) { } public void OnEnteredRange(PlayerController player) { } }
public partial class BaseShopController : DungeonPlaceableBehaviour,IPlaceConfigurable { public RoomHandler GetAbsoluteParentRoom() { return m_room; } }
public partial class ShopSubsidiaryZone : MonoBehaviour { }
public class OverridableBool
{
    public bool Value; public OverridableBool(bool defaultValue) { Value=defaultValue; }
    public void SetOverride(string reason,bool value,float? duration) { Value=value; }
    public void ClearOverrides() { Value=false; }
    public bool UpdateTimers(float delta) { return false; }
}
public class FakeGameActorEffectHandler : MonoBehaviour { public void RemoveAllEffects() { } }
public class WeightedGameObject { public GameObject gameObject;public float weight=1; }
public class WeightedCollection { public List<WeightedGameObject> elements=new List<WeightedGameObject>(); }
public class GenericLootTable
{
    public WeightedCollection defaultItemDrops=new WeightedCollection();private Queue<int> queue;
    public GenericLootTable(params int[] identities)
    { queue=new Queue<int>(identities);foreach(int identity in identities) defaultItemDrops.elements.Add(new WeightedGameObject { gameObject=identity<0?null:PickupObjectDatabase.GetById(identity).gameObject }); }
    private GameObject Next()
    { ShopWorld.Current.setupSelections++;int identity=queue.Count==0?-1:queue.Dequeue();return identity<0?null:PickupObjectDatabase.GetById(identity).gameObject; }
    public GameObject SubshopSelectByWeightWithoutDuplicatesFullPrereqs(List<GameObject> previous,Func<GameObject,float,float> modifier,int quality,bool seeded) { return Next(); }
    public GameObject SelectByWeightWithoutDuplicatesFullPrereqs(List<GameObject> previous) { return Next(); }
    public GameObject SelectByWeightWithoutDuplicatesFullPrereqs(List<GameObject> previous,bool allowSpice,bool seeded) { return Next(); }
    public GameObject SelectByWeightWithoutDuplicatesFullPrereqs(List<GameObject> previous,Func<GameObject,float,float> modifier,bool seeded) { return Next(); }
    public List<WeightedGameObject> GetCompiledRawItems() { return defaultItemDrops.elements; }
}
public static class SecretHandshakeItem { public static int NumActive; }
public class RewardData { public float ReplaceFirstRewardWithPickup; }
public class RewardManager
{
    public static float AdditionalHeartTierMagnificence;public int RobotMinCurrencyPerHealthItem,RobotMaxCurrencyPerHealthItem;
    public RewardData CurrentRewardData=new RewardData();public Queue<int> queue=new Queue<int>();
    public GenericLootTable ItemsLootTable;
    private GameObject Next() { int identity=queue.Count==0?-1:queue.Dequeue();return identity<0?null:PickupObjectDatabase.GetById(identity).gameObject; }
    public GameObject GetShopItemResourcefulRatStyle(List<GameObject> previous,System.Random random) { return Next(); }
    public GameObject GetRewardObjectShopStyle(PlayerController player,bool forceGun,bool forceItem,List<GameObject> previous) { return Next(); }
}
public static partial class GlobalDungeonData { }
public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId=GlobalDungeonData.ValidTilesets.CATACOMBGEON; }
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL,SPECIAL } }
namespace Dungeonator
{
    public enum CellType { FLOOR,PIT }
    public class CellData { public CellType type;public RoomHandler parentRoom; }
    public class RoomArea { public string PrototypeRoomName="shop";public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
    public class RoomHandler
    {
        public static List<IPlayerInteractable> unassignedInteractableObjects=new List<IPlayerInteractable>();
        public readonly HashSet<IPlayerInteractable> interactables=new HashSet<IPlayerInteractable>();
        public List<RoomHandler> connectedRooms=new List<RoomHandler>();public List<ShopSubsidiaryZone> zones=new List<ShopSubsidiaryZone>();
        public RoomArea area=new RoomArea();public Vector2 origin;public GameObject root;public bool IsShop,IsSealed;
        public event Action<PlayerController> Entered;
        public void Enter(PlayerController player) { if(Entered!=null) Entered(player); }
        public void RegisterInteractable(IPlayerInteractable item) { interactables.Add(item); }
        public void DeregisterInteractable(IPlayerInteractable item) { interactables.Remove(item); }
        public bool IsRegistered(IPlayerInteractable item) { return interactables.Contains(item); }
        public List<T> GetComponentsInRoom<T>() { return zones.OfType<T>().ToList(); }
    }
    public partial class DungeonData
    {
        public RoomHandler room=new RoomHandler();
        public bool CheckInBounds(int horizontal,int vertical) { return true; }
        public bool CheckInBounds(IntVector2 point) { return true; }
        public bool CheckInBoundsAndValid(int horizontal,int vertical) { return true; }
        public CellData this[int horizontal,int vertical] { get { return new CellData { parentRoom=ShopWorld.Current.RoomAt(new Vector2(horizontal,vertical)) }; } }
        public CellData this[IntVector2 point] { get { return this[point.x,point.y]; } }
    }
    public class Dungeon : Component { public static bool IsGenerating;public DungeonData data=new DungeonData();public TileIndices tileIndices=new TileIndices(); }
}
public class LevelDefinition { public float priceMultiplier=1; }
public class GameManager : UnityEngine.Object
{
    public enum LevelOverrideState { NONE,FOYER } public enum GameType { SINGLE_PLAYER,COOP_2_PLAYER } public enum GameMode { NORMAL,SHORTCUT }
    public static GameManager Instance;public static bool HasInstance { get { return Instance!=null; } }
    public static bool IsCoopPast,IsGunslingerPast;
    public bool IsLoadingLevel,IsSelectingCharacter,IsPaused,InTutorial,IsSeeded;
    public LevelOverrideState CurrentLevelOverrideState;public GameType CurrentGameType;public GameMode CurrentGameMode;
    public bool IsFoyer { get { return CurrentLevelOverrideState==LevelOverrideState.FOYER; } }
    public PlayerController PrimaryPlayer,SecondaryPlayer;public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public Dungeon Dungeon=new GameObject("dungeon").AddComponent<Dungeon>();public RewardManager RewardManager=new RewardManager();
    public List<string> ExtantShopTrackableGuids=new List<string>();public int LastShortcutFloorLoaded;public string InjectedFlowPath;
    public RunData RunData=new RunData();
    public readonly CameraController MainCameraController=new CameraController();
    public LevelDefinition GetLastLoadedLevelDefinition() { return new LevelDefinition(); }
    public PlayerController GetOtherPlayer(PlayerController player) { return SecondaryPlayer; }
    public void SetNextLevelIndex(int index) { }
    public static void BroadcastRoomTalkDoerFsmEvent(string name) { }
}
public class CameraController
{
    public int recoveryMoves;
    public void ForceToPlayerPosition(PlayerController player) { recoveryMoves++; }
}
public class RunData { public bool SpawnAngryToadie;public int[] AgdInjectionRunCounts=new int[0]; }
public class SuperReaperController : BraveBehaviour { public static SuperReaperController Instance; }
public static class StaticReferenceManager { public static readonly List<BaseShopController> AllShops=new List<BaseShopController>(); }
public class Chest { public static bool HasDroppedSerJunkanThisSession; }
public enum ChallengeModeType { None }
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
public static class MidGameSaveData { public static bool IsInitializingPlayerData; }
public static class SaveManager { public enum SaveSlot { A,B,C,D } public static SaveSlot CurrentSaveSlot; }
public partial class GameStats
{
    private Dictionary<TrackedStats,float> stats=new Dictionary<TrackedStats,float>();
    private Dictionary<TrackedMaximums,float> maxima=new Dictionary<TrackedMaximums,float>();
    public HashSet<CharacterSpecificGungeonFlags> m_flags=new HashSet<CharacterSpecificGungeonFlags>();
    public void IncrementStat(TrackedStats stat,float value) { SetStat(stat,GetStatValue(stat)+value); }
}
public partial class GameStatsManager
{
    public static GameStatsManager Instance;public static bool HasInstance { get { return Instance!=null; } }
    public HashSet<GungeonFlags> m_flags=new HashSet<GungeonFlags>();
    public Dictionary<PlayableCharacters,GameStats> m_characterStats=new Dictionary<PlayableCharacters,GameStats>();
    private GameStats m_sessionStats=new GameStats(),m_savedSessionStats=new GameStats();
    private HashSet<int> m_sessionSynergies=new HashSet<int>();private int m_numCharacters;
    public GameStats Session { get { return m_sessionStats; } }
    public bool IsRainbowRun,isTurboMode,rainbowRunToggled;
    public int CurrentResRatShopSeed=-1;public float AccumulatedBeetleMerchantChance,AccumulatedUsedBeetleMerchantChance;
    public void SetFlag(GungeonFlags flag,bool value) { ShopWorld.Current.flagWrites++;if(value)m_flags.Add(flag);else m_flags.Remove(flag); }
    public void RegisterStatChange(TrackedStats stat,float value) { ShopWorld.Current.statWrites++;m_sessionStats.IncrementStat(stat,value); }
    public void SingleIncrementDifferentiator(EncounterTrackable item) { ShopWorld.Current.differentiators++; }
    public void ClearStatValueGlobal(TrackedStats stat) { throw new NotSupportedException("Foyer meta payment excluded"); }
    public void SetStat(TrackedStats stat,float value) { m_sessionStats.SetStat(stat,value); }
}

namespace HutongGames.PlayMaker
{
    public class FsmString { public string Value="idle"; }
    public class FsmBool { public bool Value; }
    public class FsmObject { public object Value; }
    public class FsmState { public string Name="Idle"; }
    public class FsmVariables
    {
        public FsmString mode=new FsmString();public FsmBool talked=new FsmBool();public FsmObject item=new FsmObject();
        public readonly Dictionary<string,FsmString> strings=new Dictionary<string,FsmString>();
        public readonly Dictionary<string,FsmBool> bools=new Dictionary<string,FsmBool>();
        private FsmString String(string name) { FsmString value;if(!strings.TryGetValue(name,out value)) { value=new FsmString {Value=""};strings.Add(name,value); }return value; }
        private FsmBool Bool(string name) { FsmBool value;if(!bools.TryGetValue(name,out value)) { value=new FsmBool();bools.Add(name,value); }return value; }
        public FsmString FindFsmString(string name)
        {
            if(name=="currentMode") return mode;
            if(name=="IdleAnimName"||name=="IdleChatKey"||name=="IdleChatStopperKey"
                ||name=="PurchaseAnimName"||name=="PurchaseChatKey"||name=="TalkAnimName") return String(name);
            return null;
        }
        public FsmBool FindFsmBool(string name)
        {
            if(name=="talkedThisTime") return talked;
            if(name=="IsBetrayed") return Bool(name);
            return null;
        }
        public FsmObject FindFsmObject(string name) { return name=="referencedItem"?item:null; }
    }
    public class Fsm
    {
        public bool Started,RestartOnEnable=true;public int resets;public string state="Idle";
        public void SetState(string name) { state=name;resets++; }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    public static class EndConversation
    { public static void ForceEndConversation(TalkDoerLite keeper) { keeper.IsTalking=false;ShopWorld.Current.events.Add("end-conversation"); } }
}
public class PlayMakerFSM : MonoBehaviour
{
    public HutongGames.PlayMaker.Fsm Fsm=new HutongGames.PlayMaker.Fsm();
    public HutongGames.PlayMaker.FsmVariables FsmVariables=new HutongGames.PlayMaker.FsmVariables();
    public HutongGames.PlayMaker.FsmState[] FsmStates={new HutongGames.PlayMaker.FsmState()};
    public string FsmName="";
    public void Start() { Fsm.Started=true; }
    public void OnEnable() { }
    public void SendEvent(string name) { ShopWorld.Current.events.Add(name); }
}
public enum Tribool { Ready,Complete }
public partial class TalkDoerLite : BraveBehaviour
{
    public enum TalkingState { None,Conversation }
    private TalkingState m_talkingState;
    private bool m_isInteractable,m_collidedWithPlayerLastFrame,m_hasZombieTextBox,m_playerInsideApproachDistance,m_coopPlayerInsideApproachDistance,m_playerFacingNPC;
    private float m_setInteractableTimer,m_zombieBoxTimer,m_overheadUIElementDelay;
    private RoomHandler m_parentRoom;
    private FixtureUi m_extantOverheadUIElement;
    public float conversationBreakRadius=5,OverheadUIElementDelay=1,playerApproachRadius=3;
    public bool SuppressReinteractDelay,SuppressRoomEnterExitEvents,ForceNonInteractable,AllowWalkAways,IsPlayerInRange,ForcePlayerLookAt;
    public PlayerController TalkingPlayer,CompletedTalkingPlayer;
    public Tribool ShopStockStatus;
    private void UpdateOutlines() { }
    private void SendPlaymakerEvent(string name) { ShopWorld.Current.events.Add(name); }
    private void CloseTextBox(bool overrideZombieBoxes) { }
    private void CreateOverheadUI() { }
    public void FixtureUpdate() { Update(); }
}
public class FixtureUi : Component { public bool IsVisible; }
public class BehaviorSpeculator : MonoBehaviour { public void InterruptAndDisable() { enabled=false; } }
public class Projectile : MonoBehaviour { public string OwnerName; }
public class AIBulletBank : MonoBehaviour { public Action<Projectile> OnProjectileCreated; }
public class DirectionalAnimation
{
    public enum DirectionType { Single }
    public DirectionType Type;public string Prefix="idle";public string[] AnimNames=new string[2];
}
public class NamedDirectionalAnimation { public DirectionalAnimation anim=new DirectionalAnimation(); }
public class AIAnimator : BraveBehaviour
{
    public DirectionalAnimation IdleAnimation=new DirectionalAnimation(),TalkAnimation=new DirectionalAnimation();
    public List<NamedDirectionalAnimation> OtherAnimations=new List<NamedDirectionalAnimation> {new NamedDirectionalAnimation(),new NamedDirectionalAnimation()};
    private object m_currentActionState;
    public void PlayUntilCancelled(string name)
    { m_currentActionState=name;tk2dSpriteAnimationClip clip=spriteAnimator.GetClipByName(name);spriteAnimator.Stop();spriteAnimator.Play(clip,0,0,false); }
    public bool IsPlaying(string name) { return Equals(m_currentActionState,name)&&spriteAnimator.Playing; }
    public void PlayVfx(string name) { }
    public void StopVfx(string name) { }
}
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Single,Once,Loop,RandomFrame,RandomLoop,LoopFidget,LoopSection,PingPong }
    public string name="idle";public float fps=10;public WrapMode wrapMode=WrapMode.Loop;public int loopStart;
    public tk2dSpriteAnimationFrame[] frames={new tk2dSpriteAnimationFrame(),new tk2dSpriteAnimationFrame { triggerEvent=true },new tk2dSpriteAnimationFrame { triggerEvent=true }};
}
public class tk2dSpriteAnimationFrame
{
    public enum OutlineModifier { None,TurnOn,TurnOff }
    public bool triggerEvent,requiresOffscreenUpdate,eventLerpEmissive,forceMaterialUpdate;
    public float eventLerpEmissiveTime,eventLerpEmissivePower;public object spriteCollection;public int spriteId;
    public OutlineModifier eventOutline;public string eventAudio="",eventVfx="",eventStopVfx="";
}
public partial class tk2dSpriteAnimator : BraveBehaviour
{
    [Flags] private enum State { Playing=1 }
    private State state;private tk2dSpriteAnimationClip currentClip;
    private float clipFps;private int previousFrame;private bool m_forceNextSpriteUpdate;
    public bool ForceSetEveryFrame,IsFrameBlendedAnimation,MuteAudio;
    public bool playAutomatically;
    public float clipTime;
    public tk2dBaseSprite Sprite { get { return sprite; } }
    public GameObject AudioBaseObject { get { return gameObject; } }
    public tk2dSpriteAnimationClip DefaultClip { get { return GetClipByName("idle"); } }
    public tk2dSpriteAnimationClip CurrentClip { get { return currentClip; } }
    public bool Playing { get { return (state&State.Playing)!=0; } }
    public Action<tk2dSpriteAnimator,tk2dSpriteAnimationClip> OnPlayAnimationCalled;
    public Action<tk2dSpriteAnimator,tk2dSpriteAnimationClip,int> AnimationEventTriggered=delegate { ShopWorld.Current.animationEvents++; };
    private readonly Dictionary<string,tk2dSpriteAnimationClip> clips=new Dictionary<string,tk2dSpriteAnimationClip>();
    public tk2dSpriteAnimationClip GetClipByName(string name)
    { tk2dSpriteAnimationClip clip;if(!clips.TryGetValue(name,out clip)) {clip=new tk2dSpriteAnimationClip { name=name };clips.Add(name,clip);}return clip; }
    public void Play(string name) { Play(GetClipByName(name),0,0,false); }
    public void Stop() { state=0; }
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return Playing&&currentClip==clip; }
    private void SetSprite(object collection,int identity) { sprite.SetSprite(collection,identity); }
    private void OnAnimationCompleted() { }
    private IEnumerator HandleEmissivePowerLerp(float duration,float power) { throw new NotSupportedException("Emissive coroutine excluded"); }
}
public partial class UltraFortunesFavor : BraveBehaviour
{
    public GameObject sparkOctantVFX;
    public float vfxOffset,bulletRadius=1,bulletSpeedModifier=1,beamRadius=1,goopRadius;
    private PixelCollider m_bulletBlocker,m_beamReflector;
    private int m_goopExceptionId;private Vector2 m_lastPosition;
    private void OnTriggerCollision(SpeculativeRigidbody body,SpeculativeRigidbody other,CollisionData collision)
    { throw new NotSupportedException("Projectile physics excluded"); }
}
public static class DeadlyDeadlyGoopManager
{
    public static int RegisterUngoopableCircle(Vector2 position,float radius) { return 1; }
    public static void DeregisterUngoopableCircle(int identity) { }
}
