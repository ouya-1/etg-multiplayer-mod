using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static implicit operator bool(Object value) { return value != null; } }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return null; }
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public bool activeInHierarchy = true, activeSelf = true;
        public Transform transform;
        public GameObject() : this(true) { }
        public GameObject(bool createTransform) { if (createTransform) transform = new Transform { gameObject=this }; }
        private Dictionary<Type, object> components = new Dictionary<Type, object>();
        public T GetComponent<T>() where T : class { object value; return components.TryGetValue(typeof(T), out value) ? value as T : null; }
        public T AddComponent<T>() where T : Component, new() { T value = new T(); value.gameObject = this; components[typeof(T)] = value; return value; }
        public void SetActive(bool active) { activeSelf = activeInHierarchy = active; }
    }
    public class Transform : Object
    {
        public Transform holder;
        public Gun attachedGun;
        public Transform Find(string name) { return holder; }
        public T GetComponentInChildren<T>(bool inactive) where T : class { return attachedGun as T; }
        public GameObject gameObject = new GameObject(false);
        public Transform parent;
        public Vector3 localPosition;
        public Quaternion localRotation;
        public Vector3 localEulerAngles { get { return new Vector3(0, 0, (localRotation.angle + 360) % 360); } }
        private float worldAngle { get { return (parent == null ? 0 : parent.worldAngle) + localRotation.angle; } }
        public Vector3 position
        {
            get { return parent == null ? localPosition : parent.position + Quaternion.Euler(0,0,parent.worldAngle) * localPosition; }
            set { localPosition = parent == null ? value : Quaternion.Euler(0, 0, -parent.worldAngle) * (value - parent.position); }
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 right { get { return new Vector3(1,0,0); } }
        public Vector3 normalized { get { return this * (1f/(float)Math.Sqrt(x*x+y*y+z*z)); } }
        public Vector2 XY() { return new Vector2(x,y); }
        public Vector3 WithX(float value) { return new Vector3(value,y,z); }
        public Vector3 WithY(float value) { return new Vector3(x,value,z); }
        public Vector3 WithZ(float value) { return new Vector3(x,y,value); }
        public static Vector3 Scale(Vector3 first, Vector3 second) { return new Vector3(first.x*second.x,first.y*second.y,first.z*second.z); }
        public static Vector3 Lerp(Vector3 first, Vector3 second, float fraction) { return first+(second-first)*fraction; }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x+second.x,first.y+second.y,first.z+second.z); }
        public static Vector3 operator -(Vector3 first, Vector3 second) { return new Vector3(first.x-second.x,first.y-second.y,first.z-second.z); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x*scale,value.y*scale,value.z*scale); }
        public static bool operator ==(Vector3 first, Vector3 second) { return first.x==second.x && first.y==second.y && first.z==second.z; }
        public static bool operator !=(Vector3 first, Vector3 second) { return !(first==second); }
        public override bool Equals(object value) { return value is Vector3 && this==(Vector3)value; }
        public override int GetHashCode() { return x.GetHashCode(); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x,value.y,0); }
        public static implicit operator Vector2(Vector3 value) { return value.XY(); }
    }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public float magnitude { get { return (float)Math.Sqrt(x*x+y*y); } }
        public Vector2 normalized { get { return this*(1/magnitude); } }
        public static Vector2 operator -(Vector2 first,Vector2 second) { return new Vector2(first.x-second.x,first.y-second.y); }
        public static Vector2 operator +(Vector2 first,Vector2 second) { return new Vector2(first.x+second.x,first.y+second.y); }
        public static Vector2 operator *(Vector2 value,float scale) { return new Vector2(value.x*scale,value.y*scale); }
        public static float Distance(Vector2 first,Vector2 second) { return (first-second).magnitude; }
        public static Vector2 Lerp(Vector2 first,Vector2 second,float fraction) { return first+(second-first)*fraction; }
    }
    public struct Quaternion
    {
        public float angle;
        public float x { get { return 0; } }
        public float y { get { return 0; } }
        public float z { get { return (float)Math.Sin(angle*Math.PI/360); } }
        public static Quaternion Euler(float x,float y,float z) { return new Quaternion { angle=z }; }
        public static Quaternion operator *(Quaternion first,Quaternion second) { return new Quaternion { angle=first.angle+second.angle }; }
        public static Vector3 operator *(Quaternion rotation,Vector3 value)
        {
            double radians=rotation.angle*Math.PI/180;
            return new Vector3((float)(value.x*Math.Cos(radians)-value.y*Math.Sin(radians)),(float)(value.x*Math.Sin(radians)+value.y*Math.Cos(radians)),value.z);
        }
    }
    public static class Mathf
    {
        public static float Round(float value) { return (float)Math.Round(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Atan2(float y,float x) { return (float)Math.Atan2(y,x); }
        public static float Clamp(float value,float min,float max) { return Math.Max(min,Math.Min(max,value)); }
        public static int Clamp(int value,int min,int max) { return Math.Max(min,Math.Min(max,value)); }
        public static float Clamp01(float value) { return Clamp(value,0,1); }
        public static float LerpAngle(float first,float second,float fraction) { return first+(second-first)*fraction; }
        public static float PingPong(float value,float length) { return value%length; }
        public static float DeltaAngle(float first,float second) { return BraveMathCollege.ClampAngle180(second-first); }
    }
    public static class Time { public static float unscaledTime=10; }
    public class Renderer : Object { public bool enabled=true; }
    public struct Bounds { public Vector3 center; }
}
namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo original,HarmonyMethod prefix) { } }
    public class HarmonyMethod { public HarmonyMethod(Type type,string name) { } }
}
public static class AccessTools
{
    public static FieldInfo Field(Type type,string name) { return type.GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic); }
    public static MethodInfo Method(Type type,string name) { return type.GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic); }
}
public class tk2dBaseSprite : Component
{
    public bool FlipX,FlipY,enabled=true;
    public float HeightOffGround;
    public int spriteId,depthUpdates,rotationRebuilds;
    public Renderer renderer=new Renderer();
    public void UpdateZDepth() { depthUpdates++; }
    public void ForceRotationRebuild() { rotationRebuilds++; }
    public void AttachRenderer(tk2dBaseSprite child) { }
    public Bounds GetUntrimmedBounds() { return new Bounds { center=new Vector3(0.2f,0,0) }; }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimationClip { }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator { public tk2dSpriteAnimationClip CurrentClip; public tk2dSpriteAnimation Library; public int CurrentFrame; public float ClipFps; }
public class SpeculativeRigidbody : UnityEngine.Object
{
    public Vector2 GetUnitCenter(ColliderType type) { return UnitCenter; }
    public bool enabled=true,CollideWithOthers=true;
    public Vector2 UnitCenter;
    public PixelCollider HitboxPixelCollider=new PixelCollider();
}
public class PixelCollider { public Vector2 UnitCenter; }
public class BraveBehaviour : Component
{
    public AIActor aiActor;
    public tk2dBaseSprite sprite=new tk2dBaseSprite();
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
}
public class GameActor : BraveBehaviour { }
public enum ColliderType { HitBox }
public class AIAnimator { public float FacingDirection; }
public class GunHandController : Component
{
    public Gun Gun { get { return m_gun; } }
    public Gun m_gun;
    public AIActor m_body;
    public GunHandController GunFlipMaster;
    public PlayerHandController hand;
    public Vector2 m_targetLocation;
    public float m_gunAngle;
    public bool m_gunFlipped, isEightWay;
    public class Layer { public bool behind; public bool IsBehindBody(float facing) { return behind; } }
    public Layer gunBehindBody = new Layer(), gunBehindBodyEight = new Layer();
    public T[] GetComponentsInChildren<T>(bool inactive) { return (T[])(object)new[] {hand}; }
    /* NATIVE CONTROLLER */
}
public class AIBeamShooter { }
public class AIActor : GameActor
{
    public float LocalTimeScale = 1f;
    public GunHandController[] controllers = new GunHandController[0];
    public T[] GetComponentsInChildren<T>(bool inactive) { return (T[])(object)controllers; }
    public AIAnimator aiAnimator = new AIAnimator();
    public SpeculativeRigidbody TargetRigidbody;
    public AIShooter aiShooter;
    public GameObject ShadowObject;
    public bool IsGone,HasBeenEngaged=true;
}
public enum GunHandedness { OneHanded,TwoHanded }
public class GunInventory { public Gun CurrentGun; }
public class Beam : UnityEngine.Object { }
public class ProjectileVolleyData : UnityEngine.Object { public bool UsesBeamRotationLimiter; public float BeamRotationDegreesPerSecond; }
public static class PhysicsEngine { public static Vector2 PixelToUnit(Vector2 value) { return value*(1f/16); } }
public static class BraveTime { public static float DeltaTime=0.1f; }
public static class BraveUtility
{
    public static Vector3 QuantizeVector(Vector3 value,float units) { return new Vector3(Mathf.Round(value.x*units)/units,Mathf.Round(value.y*units)/units,Mathf.Round(value.z*units)/units); }
}
public static class BraveMathCollege
{
    public static float QuantizeFloat(float value,float step) { return Mathf.Round(value/step)*step; }
    public static float ClampAngle180(float value) { return ((value+540)%360)-180; }
    public static int AngleToOctant(float value) { return (int)Math.Round(value/45); }
}
public static class Debug { public static void Log(object value) { } }
public class Gun : BraveBehaviour
{
    public GunHandController controller;
    public T GetComponentInParent<T>() where T : class { return controller as T; }
    public GameActor CurrentOwner;
    public GunHandedness Handedness;
    public bool forceFlat,preventRotation,usesDirectionalIdleAnimations,IgnoresAngleQuantization,LockedHorizontalOnCharge,LockedHorizontalOnReload,IsReloading;
    public bool m_isThrown,m_isPreppedForThrow;
    public float m_prepThrowTime,gunAngle,prevGunAngleUnmodified,LockedHorizontalCachedAngle;
    public float? OverrideAngleSnap;
    public Transform m_transform,m_attachTransform,barrelOffset,muzzleOffset,chargeOffset,reloadOffset;
    public Vector3 m_originalBarrelOffsetPosition,m_originalMuzzleOffsetPosition,m_originalChargeOffsetPosition,m_defaultLocalPosition,ThrowPrepPosition,m_unroundedBarrelPosition;
    public List<Transform> m_childTransformsToFlip=new List<Transform>();
    public List<Beam> m_activeBeams=new List<Beam>();
    public ProjectileVolleyData Volley;
    public GameObject m_currentlyPlayingChargeVFX;
    public GameActor m_owner;
    public Vector2 m_localAimPoint;
    public tk2dBaseSprite m_sprite;
    public tk2dBaseSprite GetSprite() { return m_sprite; }
    public void InitializeFlatHeight(GameActor owner) { /* NATIVE FLAT */ }
    public float GetChargeFraction() { return 0.65f; }
    public void UpdateChargeEffectZDepth(Vector2 direction) { }
    public bool OnlyUsesIdleInWeaponBox,IsFiring;
    public float CurrentAngle { get { return gunAngle; } }
    /* NATIVE AIM */
    /* NATIVE FLIP */
}
public class AIShooter : BraveBehaviour
{
    public GunInventory m_inventory=new GunInventory();
    public Gun CurrentGun { get { return m_inventory.CurrentGun; } }
    public Transform gunAttachPoint;
    public Vector3 attachPointCachedPosition,attachPointCachedFlippedPosition;
    public Vector2 overallGunAttachOffset,flippedGunAttachOffset;
    public List<PlayerHandController> m_attachedHands=new List<PlayerHandController>();
    public Vector2? OverrideAimPoint;
    public bool IsReallyBigBoy,ForceGunOnTop;
    public float GunAngle,AimTimeScale=1;
    public void AimAtOverride() { }
    public void InitializeCache() { /* NATIVE CACHE */ }
    /* NATIVE SHOOTER */
}
public class PlayerController : GameActor { public Gun CurrentGun; }
public class PlayerHandController : BraveBehaviour
{
    public Renderer renderer { get { return sprite.renderer; } }
    public Transform attachPoint;
    public bool ForceRenderersOff,IsPlayerPrimary,m_hasAlteredHeight;
    public PlayerController m_ownerPlayer;
    public Vector3 m_cachedStartPosition;
    public float handHeightFromGun;
    private void ToggleRenderers(bool e) { sprite.renderer.enabled=e; }
    /* NATIVE HAND */
}
public class NetworkEnemyReplica { public bool engaged; }
public class PositionSampleHistory { public PositionSampleHistory(float interval) { } public void Add(float x,float y,float at,uint seq) { } }
public static class WireProtocol { public const int MaxInnerPayload=1164; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool SampleEnemyBeamHoldActive(EnemyState state) { return false; }
        private const uint Magic=0x4D475445;
        private const byte MsgEnemySnap=0x10,ProtocolRevision=255;
        private const int MaxPendingEnemyPoses=4096,MaxMissingEnemyIds=1024;
        private bool listenFailed;
        private long snapChunksSent,snapRxCount,snapInvalidCount,snapUndefinedFlagCount,enemyPoseRejects,enemyMissingClears,enemyStaleRejects,unseenSnapWarnings;
        private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        private readonly Dictionary<int,PendingEnemyPose> pendingEnemyPoses=new Dictionary<int,PendingEnemyPose>();
        private readonly Dictionary<int,byte[]> pendingEnemySpawns=new Dictionary<int,byte[]>();
        private readonly HashSet<int> missingEnemyIds=new HashSet<int>();
        private readonly List<EnemySample> enemySamplePool=new List<EnemySample>();
        private byte[] packet;
        private void BroadcastWorldPacket(byte[] data) { packet=data; }
        private static readonly Renderer[] NoRenderers = new Renderer[0];
        private void ProfileEntityRecords(int count) { }
        private void ProfileInvalidPacket(byte type) { }
        private void ProfileMergedSample() { }
        private void ProfileStaleSample(int count) { }
        private bool IsEnemyTombstoned(int id) { return false; }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private void LogBoth(string text) { }
        private void ApplyEnemyPresence(EnemyState state) { }
        private void ApplyEnemyVisibility(EnemyState state) { state.actor.sprite.HeightOffGround=state.bodyHeight; }
        private sealed class ReplicaStackView { public AIShooter shooter; public ReplicaHand[] hands; public int handCount; public Gun posedGun; public EnemyGunPose lastGunPose; public GunHandController[] gunHands; public ReplicaGunHandStack[] gunHandStacks;
#if OLD_HANDS
            public Renderer[] gunHandsGunDrawn = NoRenderers, gunHandsHandDrawn = NoRenderers;
#endif
        }
        private ReplicaHand[] BuildReplicaHands(List<PlayerHandController> attached,ReplicaStackView view) { return view.hands; }
        /* PRODUCT */
        private void Adopt(int id,EnemyState st)
        {
            PendingEnemyPose pose;
            GameObject go=st.actor.gameObject;
            /* ADOPT */
        }
        private static bool Complete(byte[] data)
        {
            switch (data[4]) { /* COMPLETE */ default: return false; }
        }
        private static int checks,failures;
        private static void Check(bool condition,string label)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL "+label); }
        }
        private static bool Close(float first,float second) { return Math.Abs(first-second)<0.033f; }
        private static bool Close(Vector3 first,Vector3 second) { return Close(first.x,second.x)&&Close(first.y,second.y); }
        private static GunHandController MimicGun(AIActor actor, bool left)
        {
            AIShooter rig = Actor(false,false).aiShooter;
            var controller = new GunHandController { m_body=actor, m_gun=rig.CurrentGun, hand=rig.m_attachedHands[0] };
            controller.transform.parent = actor.transform;
            controller.transform.localPosition = new Vector3(left ? -1 : 1,0,0);
            rig.gunAttachPoint.parent = controller.transform;
            controller.transform.holder = rig.gunAttachPoint;
            rig.gunAttachPoint.attachedGun = controller.m_gun;
            controller.m_gun.controller = controller;
            rig.gunAttachPoint.localPosition = Vector3.zero;
            rig.CurrentGun.CurrentOwner = rig.CurrentGun.m_owner = actor;
            controller.hand.transform.parent = controller.transform;
            controller.gunBehindBody.behind = left;
            return controller;
        }

        private static void Mimic(bool wall)
        {
            AIActor host = new AIActor(), client = new AIActor();
            GunHandController left = MimicGun(host,true), right = MimicGun(host,false);
            left.GunFlipMaster = right;
            host.controllers = wall ? new[] {right,left} : new[] {left,right};
            GunHandController copyLeft = MimicGun(client,true), copyRight = MimicGun(client,false);
            copyLeft.GunFlipMaster = copyRight;
            var view = new ReplicaStackView { gunHands = new[] {copyRight,copyLeft}, gunHandStacks = new ReplicaGunHandStack[2] };
            for (int index=0; index<2; index++)
            {
                GunHandController copy = view.gunHands[index];
                var stack = new ReplicaGunHandStack { gun=copy.Gun, sprite=copy.Gun.sprite, hand=new tk2dSprite(),
                    handTransform=copy.hand.transform, handAnchor=copy.hand.attachPoint, handDrawn=new[] {copy.hand.renderer} };
#if PAIR_HANDS
                stack.controller = copy;
                stack.gunDrawn = new[] {copy.Gun.sprite.renderer};
#endif
                view.gunHandStacks[index] = stack;
            }
            var sender = new EtgMultiplayerPlugin();
            var receiver = new EtgMultiplayerPlugin();
            var state = new EnemyState { actor=client,replica=new NetworkEnemyReplica() };
            float[] rightAngles = {20,120,90,70,90,150,150};
            float[] leftAngles = {20,40,90,110,90,30,30};
            for (int index=0; index<rightAngles.Length; index++)
            {
                bool leftActive = index != 5;
                left.gameObject.SetActive(leftActive);
                right.gameObject.SetActive(index != 6);
                left.Gun.sprite.renderer.enabled = index != 2;
                right.hand.renderer.enabled = index != 2;
                foreach (var control in new[] {right,left})
                {
                    if (!control.gameObject.activeSelf) continue;
                    control.m_targetLocation = (Quaternion.Euler(0,0,control == left ? leftAngles[index] : rightAngles[index]) * new Vector3(1000000,0,0)).XY();
                    control.Update();
                    control.hand.LateUpdate();
                }
                right.hand.renderer.enabled = index != 2;
                if (index == 1) Check(left.m_gunFlipped && left.m_gunAngle < 75,"native slave follows master at a different angle");
                if (index == 2 || index == 4) Check(right.m_gunFlipped == (index == 2),"native 90 degree hysteresis on both sides");
                byte[] packet = sender.Encode(host,(uint)index+1);
#if PAIR_HANDS
                Check(packet[8+22]==0 && packet[8+23]==0,"dual pose leaves beam activity and reserved byte zero");
                foreach (int offset in new[] { 22, 23 })
                {
                    byte[] invalid = (byte[])packet.Clone();
                    invalid[8+offset] = (byte)(offset == 22 ? 2 : 1);
                    long before = receiver.snapUndefinedFlagCount;
                    receiver.HandleEnemySnap(invalid);
                    Check(receiver.snapUndefinedFlagCount == before+1 && state.sampleSeq != (uint)index+1,
                        "dual pose rejects undefined extension at " + offset);
                }
                if (index == 4)
                {
                    client = new AIActor();
                    copyLeft = MimicGun(client,true); copyRight = MimicGun(client,false);
                    copyLeft.GunFlipMaster = copyRight;
                    view.gunHands = new[] {copyRight,copyLeft};
                    for (int stackIndex=0; stackIndex<2; stackIndex++)
                    {
                        var fresh = view.gunHands[stackIndex];
                        view.gunHandStacks[stackIndex] = new ReplicaGunHandStack { controller=fresh, gun=fresh.Gun,
                            sprite=fresh.Gun.sprite, handTransform=fresh.hand.transform, handAnchor=fresh.hand.attachPoint,
                            gunDrawn=new[] {fresh.Gun.sprite.renderer}, handDrawn=new[] {fresh.hand.renderer} };
                    }
                    receiver = new EtgMultiplayerPlugin();
                    state = new EnemyState { actor=client,replica=new NetworkEnemyReplica() };
                }
#endif
                receiver.HandleEnemySnap(packet);
                if (!receiver.enemyStates.ContainsKey(7)) { receiver.Adopt(7,state); receiver.enemyStates[7]=state; }
#if PAIR_HANDS
                receiver.ApplyReplicaGunHandControllers(view,state.gunPose,true,!state.gunHidden,!state.handHidden);
#else
                receiver.ApplyReplicaGunHandControllers(view,!state.gunHidden,!state.handHidden);
#endif
                foreach (var author in new[] {left,right})
                {
                    GunHandController copy = author == left ? copyLeft : copyRight;
                    string label = (wall?"wall":"chest")+" sample="+index+(author == left?" left":" right");
                    Check(copy.gameObject.activeSelf == author.gameObject.activeSelf,label+" node active");
                    Check(copy.Gun.sprite.renderer.enabled == (author.gameObject.activeSelf && author.Gun.sprite.renderer.enabled),label+" gun renderer");
                    Check(copy.hand.renderer.enabled == (author.gameObject.activeSelf && author.hand.renderer.enabled),label+" hand renderer");
                    Check(Close(author.Gun.transform.parent.localEulerAngles.z,copy.Gun.transform.parent.localEulerAngles.z),label+" final rotation");
                    Check(Close(author.Gun.sprite.HeightOffGround,copy.Gun.sprite.HeightOffGround),label+" depth");
                    Check(author.Gun.sprite.FlipY==copy.Gun.sprite.FlipY,label+" flip");
                    Check(Close(author.Gun.transform.localPosition,copy.Gun.transform.localPosition),label+" gun offset");
                    if (author.gameObject.activeSelf) Check(Close(author.hand.transform.position,copy.hand.transform.position),label+" hand follows posed anchor");
                }
            }
        }
        private static AIActor Actor(bool flat,bool twoHands)
        {
            AIActor actor=new AIActor();
            AIShooter shooter=new AIShooter { aiActor=actor,sprite=actor.sprite,specRigidbody=actor.specRigidbody };
            actor.aiShooter=shooter;
            shooter.gunAttachPoint=new Transform { localPosition=new Vector3(0.8125f,0.375f,0),parent=actor.transform };
            shooter.InitializeCache();
            Gun gun=new Gun { forceFlat=flat,Handedness=twoHands?GunHandedness.TwoHanded:GunHandedness.OneHanded };
            gun.m_sprite=gun.sprite;
            shooter.m_inventory.CurrentGun=gun;
            gun.m_transform=gun.transform;
            gun.transform.parent=shooter.gunAttachPoint;
            gun.m_attachTransform=shooter.gunAttachPoint;
            gun.m_owner=gun.CurrentOwner=actor;
            gun.m_defaultLocalPosition=new Vector3(0.25f,-0.3125f,0);
            gun.m_originalBarrelOffsetPosition=new Vector3(0.8125f,0.1875f,0);
            gun.barrelOffset=new Transform { parent=gun.transform,localPosition=gun.m_originalBarrelOffsetPosition };
            gun.m_childTransformsToFlip.Add(new Transform { parent=gun.transform,localPosition=new Vector3(0.1875f,0.3125f,0) });
            gun.m_childTransformsToFlip.Add(new Transform { parent=gun.transform,localPosition=new Vector3(0.5625f,0.1875f,0) });
            for (int index=0;index<(twoHands?2:1);index++)
                shooter.m_attachedHands.Add(new PlayerHandController { attachPoint=gun.m_childTransformsToFlip[index] });
            gun.InitializeFlatHeight(actor);
            return actor;
        }
        private static ReplicaStackView View(AIActor actor)
        {
            List<ReplicaHand> hands=new List<ReplicaHand>();
            foreach (PlayerHandController hand in actor.aiShooter.m_attachedHands)
                hands.Add(new ReplicaHand { renderer=hand.sprite.renderer,controller=hand,restPosition=hand.transform.localPosition });
            return new ReplicaStackView { shooter=actor.aiShooter,hands=hands.ToArray() };
        }
        private static void Aim(AIActor actor,float degrees)
        {
            Vector3 target=Quaternion.Euler(0,0,degrees)*new Vector3(1000000,0,0);
            actor.aiShooter.AimAtPoint(target);
            foreach (PlayerHandController hand in actor.aiShooter.m_attachedHands) hand.LateUpdate();
        }
        private byte[] Encode(AIActor actor,uint seq,int count)
        {
            List<KeyValuePair<int,EnemyState>> alive=new List<KeyValuePair<int,EnemyState>>();
            for (int index=0;index<count;index++) alive.Add(new KeyValuePair<int,EnemyState>(7+index,new EnemyState { actor=actor,sampleSeq=seq-1 }));
            BroadcastEnemySnapshotChunk(alive,0,count);
            return packet;
        }
        private byte[] Encode(AIActor actor,uint seq) { return Encode(actor,seq,1); }
        private static void Compare(AIActor host,AIActor client,string label)
        {
            Gun author=host.aiShooter.CurrentGun,replica=client.aiShooter.CurrentGun;
            Check(Close(Mathf.DeltaAngle(author.transform.parent.localEulerAngles.z,replica.transform.parent.localEulerAngles.z),0),label+" final rotation");
            Check(Close(host.aiShooter.gunAttachPoint.localPosition,client.aiShooter.gunAttachPoint.localPosition),label+" hysteresis side");
            Check(author.sprite.FlipY==replica.sprite.FlipY,label+" sprite flip");
            Check(Close(author.transform.localPosition,replica.transform.localPosition),label+" native gun local offset");
            Check(Close(author.m_childTransformsToFlip[0].localPosition,replica.m_childTransformsToFlip[0].localPosition),label+" native child mirror");
            Check(Close(author.barrelOffset.localPosition,replica.barrelOffset.localPosition),label+" native barrel mirror");
            Check(Close(author.sprite.HeightOffGround,replica.sprite.HeightOffGround),label+" actual gun height");
            for (int index=0;index<host.aiShooter.m_attachedHands.Count;index++)
            {
                PlayerHandController first=host.aiShooter.m_attachedHands[index],second=client.aiShooter.m_attachedHands[index];
                Check(Close(first.sprite.HeightOffGround,second.sprite.HeightOffGround),label+" actual hand height "+index);
                Check(Close(first.transform.position,second.transform.position),label+" continuous hand follow "+index);
                Check(second.sprite.depthUpdates>0,label+" hand depth refreshed "+index);
            }
        }
        public static int Main()
        {
            Mimic(false);
            Mimic(true);
            foreach (bool flat in new[] { false,true })
            foreach (bool twoHands in new[] { false,true })
            {
                AIActor host=Actor(flat,twoHands),client=Actor(flat,twoHands);
                EtgMultiplayerPlugin sender=new EtgMultiplayerPlugin(),receiver=new EtgMultiplayerPlugin();
                EnemyState state=new EnemyState { actor=client,replica=new NetworkEnemyReplica(),lastPacket=-99 };
                ReplicaStackView view=View(client);
                uint seq=1;
                foreach (float degrees in new[] { 23f,120f,105.1f,105f,90f,75f,74.9f,74f,90f,-120f,-90f,-74f,26f,-26f,154f,156f })
                {
                    Aim(host,degrees);
                    byte[] data=sender.Encode(host,seq++);
                    Check(Complete(data),"new packet shape accepted");
                    receiver.HandleEnemySnap(data);
                    if (!receiver.enemyStates.ContainsKey(7)) { receiver.Adopt(7,state); receiver.enemyStates[7]=state; }
                    receiver.ApplyReplicaEnemyGunPose(view,state,true);
                    Compare(host,client,"flat="+flat+" two="+twoHands+" aim="+degrees);
                    Check(!state.gunHidden&&!state.handHidden,"pending/live visibility preserved");
                    receiver.HandleEnemySnap(sender.Encode(host,seq-2));
                    Check(state.sampleSeq==seq-1,"older seq cannot roll gun pose back");
                    if (flat&&degrees==120) Check(!host.aiShooter.CurrentGun.sprite.FlipY&&host.aiShooter.CurrentGun.transform.localPosition.y>0,"flat gun true flip input has false FlipY but mirrored local offset");
                }
                host.aiShooter.CurrentGun.LockedHorizontalOnReload=true;
                host.aiShooter.CurrentGun.IsReloading=true;
                Aim(host,40);
                Check(!Close(host.aiShooter.GunAngle,host.aiShooter.gunAttachPoint.localEulerAngles.z),"logical and final rotation differ");
                receiver.HandleEnemySnap(sender.Encode(host,seq++));
                receiver.ApplyReplicaEnemyGunPose(view,state,true);
                Compare(host,client,"reload final rotation");
                host.aiShooter.ForceGunOnTop=true;
                Aim(host,40);
                receiver.HandleEnemySnap(sender.Encode(host,seq++));
                receiver.ApplyReplicaEnemyGunPose(view,state,true);
                Compare(host,client,"ForceGunOnTop at same aim");
                Check(host.aiShooter.CurrentGun.sprite.HeightOffGround==(flat?0.25f:twoHands?0.875f:-0.075f)
                    &&host.aiShooter.m_attachedHands[0].sprite.HeightOffGround==0.15f,"native forced top height tiers");
                int rebuilds=client.aiShooter.CurrentGun.sprite.rotationRebuilds;
                client.transform.position=new Vector3(1.0625f,2.1875f,0);
                host.transform.position=client.transform.position;
                foreach (PlayerHandController hand in host.aiShooter.m_attachedHands) hand.LateUpdate();
                receiver.ApplyReplicaEnemyGunPose(view,state,true);
                Compare(host,client,"same sample moving body");
                Check(client.aiShooter.CurrentGun.sprite.rotationRebuilds==rebuilds,"moving body alone does not rebuild gun rotation");
                view.hands[0].outlines=new[] { new tk2dSprite() };
                client.aiShooter.m_attachedHands[0].attachPoint.gameObject.activeSelf=false;
                receiver.ApplyReplicaEnemyGunPose(view,state,true);
                Check(!view.hands[0].renderer.enabled&&!view.hands[0].outlines[0].renderer.enabled,"inactive ordinary anchor hides hand and outline");
                Check(Close(client.aiShooter.m_attachedHands[0].transform.localPosition,view.hands[0].restPosition),"inactive anchor restores local start");
                client.aiShooter.m_attachedHands[0].attachPoint.gameObject.activeSelf=true;
                receiver.ApplyReplicaEnemyGunPose(view,state,false);
                Check(!view.hands[0].renderer.enabled&&!view.hands[0].outlines[0].renderer.enabled,"authority hides ordinary hand and outline");
                receiver.ApplyReplicaEnemyGunPose(view,state,true);
                Check(view.hands[0].renderer.enabled&&view.hands[0].outlines[0].renderer.enabled,"ordinary anchor reactivation restores hand and outline");
                byte[] old=new byte[28]; old[4]=MsgEnemySnap; old[6]=1; old[7]=ProtocolRevision;
                Check(!Complete(old),"old 20B packet rejected");
                byte[] superseded=new byte[41]; superseded[4]=MsgEnemySnap; superseded[6]=1; superseded[7]=ProtocolRevision;
                Check(!Complete(superseded),"superseded 33B packet rejected");
                byte[] full=sender.Encode(host,seq,EnemySnapshotChunkSize);
                Check(full.Length<=WireProtocol.MaxInnerPayload,"full gun chunk within datagram budget");
                Check(EnemySnapshotRecordSize==32&&EnemySnapshotChunkSize==36&&full.Length==1160,"32B record yields 36 actors and 1160B inner packet");
                byte[] latest=sender.Encode(host,seq++);
                if (latest.Length<36) continue;
                foreach (int offset in new[] { 19,21 })
                {
                    byte[] invalid=(byte[])latest.Clone();
                    invalid[8+offset]=127;
                    long rejected=receiver.snapInvalidCount;
                    uint before=state.sampleSeq;
                    receiver.HandleEnemySnap(invalid);
                    Check(receiver.snapInvalidCount==rejected+1&&state.sampleSeq==before,"invalid rotation/height tier rejected before application "+offset);
                }
                foreach (int offset in new[] { 20,22,23 })
                {
                    byte[] undefined=(byte[])latest.Clone(); undefined[8+offset]|=128;
                    long previousInvalid=receiver.snapInvalidCount, previousUndefined=receiver.snapUndefinedFlagCount;
                    receiver.HandleEnemySnap(undefined);
                    Check(receiver.snapInvalidCount==previousInvalid+1&&receiver.snapUndefinedFlagCount==previousUndefined+1
                        &&state.sampleSeq==seq-2,"reserved gun bits counted and rejected before application "+offset);
                }
                EtgMultiplayerPlugin pendingReceiver=new EtgMultiplayerPlugin();
                pendingReceiver.HandleEnemySnap(latest);
                Aim(host,-60);
                pendingReceiver.HandleEnemySnap(sender.Encode(host,seq-2));
                EnemyState late=new EnemyState { actor=Actor(flat,twoHands),replica=new NetworkEnemyReplica() };
                pendingReceiver.Adopt(7,late);
                Check(late.sampleSeq==seq-1,"pending stale packet preserves latest gun sequence");
                for (int index=0;index<MaxPendingEnemyPoses;index++) pendingReceiver.pendingEnemyPoses[index]=new PendingEnemyPose();
                byte[] over=(byte[])latest.Clone(); over[8]=255; over[9]=127;
                pendingReceiver.HandleEnemySnap(over);
                Check(pendingReceiver.pendingEnemyPoses.Count==MaxPendingEnemyPoses&&pendingReceiver.enemyPoseRejects==1,"pending gun samples retain existing hard capacity");
                receiver.enemyStates[7].sampleSeq=uint.MaxValue;
                receiver.HandleEnemySnap(sender.Encode(host,0));
                Check(state.sampleSeq==0,"gun ordering accepts uint sequence wrap");
            }
            Console.WriteLine("ENEMY_GUN_POSE checks="+checks+" failures="+failures);
            return failures==0?0:1;
        }
    }
}
