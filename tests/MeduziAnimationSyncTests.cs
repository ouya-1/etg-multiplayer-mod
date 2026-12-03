using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public static implicit operator bool(Object value) { return value != null; }
        public int GetInstanceID() { return GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public bool enabled = true;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        public Transform transform = new Transform();
        public bool activeInHierarchy = true;
        public readonly List<object> components = new List<object>();
        public T Add<T>(T component) where T : Component { component.gameObject = this; components.Add(component); return component; }
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T GetComponentInParent<T>() where T : class { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; }
    }
    public class Transform : Object { public Vector3 position, localPosition, localScale, eulerAngles; public Quaternion localRotation; }
    public struct Vector3
    {
        public float x, y, z;
        public static bool operator ==(Vector3 left, Vector3 right) { return left.Equals(right); }
        public static bool operator !=(Vector3 left, Vector3 right) { return !left.Equals(right); }
        public override bool Equals(object other) { return base.Equals(other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public string ToString(string format) { return x.ToString(format); }
    }
    public struct Vector2 { public Vector2(float horizontal, float vertical) { } }
    public struct Quaternion
    {
        public Vector3 eulerAngles;
        public static bool operator ==(Quaternion left, Quaternion right) { return left.Equals(right); }
        public static bool operator !=(Quaternion left, Quaternion right) { return !left.Equals(right); }
        public override bool Equals(object other) { return base.Equals(other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public struct Color { public float a; }
    public class Shader : Object { }
    public class Material { public Shader shader; public void SetFloat(string key, float value) { } }
    public class Renderer : Object { public bool enabled = true; public Material material = new Material(); }
    public static class Time { public static float unscaledTime = 10f; }
    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
        public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static int Abs(int value) { return Math.Abs(value); }
        public static float Lerp(float first, float second, float amount) { return first + (second - first) * amount; }
    }
    public static class Random { public static float value; }
    public class AnimationClip : Object { public int samples; public float sampledAt; public void SampleAnimation(GameObject target, float time) { samples++; sampledAt = time; } }
    public class AnimationState { public AnimationClip clip = new AnimationClip(); }
    public class Animation : Component { public AnimationState state = new AnimationState(); public AnimationState this[string name] { get { return state; } } }
}
public class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[100]; }
public class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public Renderer renderer = new Renderer();
    public int spriteId;
    public Color color;
    public void SetSprite(tk2dSpriteCollectionData collection, int value) { Collection = collection; spriteId = value; }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimationFrame { public bool requiresOffscreenUpdate; public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, RandomLoop, LoopFidget, LoopSection, PingPong, Once, RandomFrame, Single }
    public string name;
    public float fps = 10f, minFidgetDuration, maxFidgetDuration;
    public int loopStart;
    public WrapMode wrapMode = WrapMode.Once;
    public tk2dSpriteAnimationFrame[] frames;
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; public tk2dSpriteAnimationClip GetClipByName(string name) { return Array.Find(clips, clip => clip.name == name); } }
public class SpriteBase : Component { public tk2dBaseSprite sprite; public AIActor aiActor { get { return GetComponent<AIActor>(); } } }
public static class BraveTime { public static float DeltaTime; }
public static class BlackPhantomProperties { public static float LocalTimeScaleMultiplier = 1f; }
public static class GameOptions { public enum GenericHighMedLowOption { LOW, HIGH } }
public static class GameManager
{
    public static bool IsBossIntro;
    public static float INVARIANT_DELTA_TIME;
    public static readonly OptionsState Options = new OptionsState();
    public sealed class OptionsState { public GameOptions.GenericHighMedLowOption ShaderQuality; }
}
public partial class tk2dSpriteAnimator : SpriteBase
{
    [Flags] private enum State { Stopped = 0, Playing = 1 }
    private State state, globalState;
    private tk2dSpriteAnimationClip currentClip;
    private float clipFps = -1f, m_fidgetDuration, m_fidgetElapsed;
    private bool m_forceNextSpriteUpdate;
    private int previousFrame = -1;
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip CurrentClip { get { return currentClip; } }
    public float clipTime;
    public int plays;
    public bool MuteAudio, IsFrameBlendedAnimation;
    public bool AnimateDuringBossIntros, ignoreTimeScale, maximumDeltaOneFrame, deferNextStartClip;
    public float OverrideTimeScale = -1f;
    private void HandleVisibilityCheck() { }
    public bool Playing { get { return state == State.Playing; } }
    public int CurrentFrame { get { return previousFrame; } }
    public float ClipTimeSeconds { get { return clipTime / ClipFps; } }
    public tk2dSpriteAnimationClip GetClipByName(string name) { return Library.GetClipByName(name); }
    public bool IsPlaying(string name) { return Playing && CurrentClip != null && CurrentClip.name == name; }
    public void Stop() { state = State.Stopped; }
    public void Play(string name) { Play(GetClipByName(name), 0f, 0f); }
    public void Play(tk2dSpriteAnimationClip clip, float start, float rate, bool skipEvents = false)
    {
        if (clip == currentClip && Playing) return;
        plays++; currentClip = clip; clipFps = rate > 0f ? rate : clip.fps; clipTime = start * clipFps;
        previousFrame = -1; state = State.Playing; SetFrameInternal((int)clipTime);
    }
    public void SetFrame(int frame, bool triggerEvents) { previousFrame = frame; SetSprite(CurrentClip.frames[frame].spriteCollection, CurrentClip.frames[frame].spriteId); }
    public void SetSprite(tk2dSpriteCollectionData collection, int frame) { sprite.SetSprite(collection, frame); }
    private void ProcessEvents(int start, int end, int direction) { }
    private void OnAnimationCompleted() { AIAnimator animator = GetComponent<AIAnimator>(); if (animator != null) animator.EndAnimation(); }
}
public class DirectionalAnimation
{
    public enum DirectionType { None, Single }
    public DirectionType Type = DirectionType.Single;
    public string name;
    public DirectionalAnimation GetInfo(float angle, bool frameUpdate) { return this; }
}
public class AnimatorBase : Component { public tk2dSpriteAnimator spriteAnimator; }
public partial class AIAnimator : AnimatorBase
{
    private sealed class ActionState { public string Name; public float WarpClipDuration = -1f; }
    private ActionState m_currentActionState;
    private float m_fpsScale = 1f;
    public AIAnimator ChildAnimator;
    public Action<string> OnEndAnimationIf;
    public class NamedDirectionalAnimation { public string name; public DirectionalAnimation anim; }
    public class NamedVFXPool { public string name; public VFXPool vfxPool = new VFXPool(); }
    public List<NamedDirectionalAnimation> OtherAnimations = new List<NamedDirectionalAnimation>();
    public List<NamedVFXPool> OtherVFX = new List<NamedVFXPool>();
    public float FacingDirection { get; set; }
    public bool LockFacingDirection { get; set; }
    public string OverrideIdleAnimation { get; set; }
    public string OverrideMoveAnimation { get; set; }
    public readonly List<string> calls = new List<string>();
    public bool PlayUntilFinished(string name, bool suppressHitStates = false)
    {
        calls.Add(name); m_currentActionState = new ActionState { Name = name };
        string clipName = OtherAnimations.Find(entry => entry.name == name).anim.name;
        tk2dSpriteAnimationClip clip = spriteAnimator.GetClipByName(clipName);
        spriteAnimator.Stop(); spriteAnimator.Play(clip, 0f, GetFps(clip)); return true;
    }
    public bool PlayUntilCancelled(string name, bool suppressHitStates = false) { return PlayUntilFinished(name, suppressHitStates); }
    public bool IsPlaying(string name) { return m_currentActionState != null && m_currentActionState.Name == name && spriteAnimator.Playing; }
    public void PlayVfx(string name) { calls.Add("vfx+" + name); }
    public void StopVfx(string name) { calls.Add("vfx-" + name); }
}
public class HealthHaver { public bool HasHealthBar = true, IsBoss = true, IsDead; }
public partial class AIActor : Component
{
    public string EnemyGuid = "c367f00240a64d5d9f3c26484dc35833";
    public HealthHaver healthHaver = new HealthHaver();
    public tk2dSpriteAnimator spriteAnimator;
    public AIAnimator aiAnimator;
    public tk2dBaseSprite sprite;
    public AIBulletBank bulletBank;
    public BehaviorSpeculator behaviorSpeculator;
    public GameObject ShadowObject;
    public AIShooter aiShooter;
    public float FreezeAmount;
    public bool IsFrozen, IsFalling;
    public bool IsBlackPhantom;
    public float LocalTimeScale = 1f;
    public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
}
public class BehaviorBase { }
public class AttackBehaviorBase : BehaviorBase { }
public interface IAttackBehaviorGroup { int Count { get; } AttackBehaviorBase GetAttackBehavior(int index); }
public class AttackBehaviorGroup : AttackBehaviorBase
{
    public class AttackGroupItem { public AttackBehaviorBase Behavior; }
    public List<AttackGroupItem> AttackBehaviors = new List<AttackGroupItem>();
    public AttackBehaviorBase CurrentBehavior;
}
public class SequentialAttackBehaviorGroup : AttackBehaviorBase { public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>(); }
public class BehaviorSpeculator : Component
{
    public readonly List<AttackBehaviorBase> attacks = new List<AttackBehaviorBase>();
    public int attackReads;
    public List<AttackBehaviorBase> AttackBehaviors { get { attackReads++; return attacks; } }
    public BehaviorBase ActiveContinuousAttackBehavior;
    public Exception failure;
    public Action work;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { if (work != null) work(); if (failure != null) throw failure; }
}
public class MeduziUnderwaterBehavior : AttackBehaviorBase
{
    private int m_state;
    private Shader m_cachedShader;
    public string disappearAnim = "dive", reappearAnim = "surface";
    public GameObject crawlSprite;
    public tk2dSpriteAnimator crawlAnimator;
    public float crawlSpeed;
}
public class MeduziIntroDoer : Component { }
public class AIBulletBank
{
    public class Entry { public bool PlayAudio; public string Name, AudioEvent, AudioSwitch; }
    public bool PlayAudio;
    public List<Entry> Bullets = new List<Entry>();
    public Animation animation = new GameObject().Add(new Animation());
    public Animation GetUnityAnimation() { return animation; }
}
public class AIShooter { public int equippedGunId; public GameObject handObject; public Gun CurrentGun; }
public class Gun { public string name; public tk2dBaseSprite sprite; }
public class VFXPool { }
public static class SpriteOutlineManager { public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite sprite) { return null; } }
public static class Exploder { public static int calls; public static void DoDistortionWave(Vector2 center, float intensity, float thickness, float radius, float duration) { calls++; } }

namespace EtgMultiplayer
{
    public enum ChannelId { Control, State, Event, Bulk }
    public enum DeliveryKind { Unreliable, UnreliableNoDelay, Reliable, ReliableNoNagle }
    public static class WireProtocol { public const uint Magic = 0x4d475445; }
    public static class BossChildrenWire
    {
        public static uint Key(string name) { uint result = 2166136261; foreach (char letter in name) result = (result ^ letter) * 16777619; return result; }
        public static bool IsNewer(uint value, uint previous) { return unchecked((int)(value - previous)) > 0; }
    }
    internal static class CompanionAdmission { public static bool ActorIsCompanion(AIActor actor) { return false; } }
    internal sealed class ReplicaRootPlayback { internal float timeScale = 1f; public ReplicaRootPlayback(tk2dSpriteAnimator animator, AIActor actor) { } public void BeginClip() { } public void RestoreOutlineAt(tk2dSpriteAnimationClip clip, int frame) { } }
    internal sealed class NetworkEnemyReplica { public ReplicaRootPlayback rootPlayback; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private const string MeduziMuzzleGuid = "c367f00240a64d5d9f3c26484dc35833";
        private const byte MedGunHand=1, MedTransparency=2, MedOutline=4, MedShadow=8, MedCrawl=16, MedCrawlSprite=32;
        private bool hosting, clientBossIntro, clientMeduziIntroStarted, sessionStarted = true;
        private int clientMeduziIntroId;
        private AIActor clientMeduziIntroActor;
        private uint meduziSequence;
        private static EtgMultiplayerPlugin Instance;
        private class BossFrame { public int id; public byte flags, phase; }
        private class EnemyState
        {
            public AIActor actor; public tk2dSpriteAnimator animator; public byte clipIndex, frameIndex;
            public string guid = MeduziMuzzleGuid; public float clipFps = 10f, rootTimeScale = 1f, replicaFrameNudgeAt = -1000f;
            public bool bodyFrameRewound; public NetworkEnemyReplica replica;
        }
        private class BossChildView { public string path; public tk2dBaseSprite sprite; }
        private class BossChildren { public AIActor actor; public Dictionary<uint,BossChildView> parts = new Dictionary<uint,BossChildView>(); }
        private readonly Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
        private readonly Dictionary<int,BossChildren> bossChildren = new Dictionary<int,BossChildren>();
        private readonly HashSet<int> tombstones = new HashSet<int>(), meduziProbeLogged = new HashSet<int>(), enemyBodyDiagReported = new HashSet<int>();
        private readonly Dictionary<int,byte> meduziLastCapturedFlags = new Dictionary<int,byte>();
        private static readonly FieldInfo MeduziStateField = AccessTools.Field(typeof(MeduziUnderwaterBehavior), "m_state");
        private static readonly FieldInfo MeduziTransparencyField = AccessTools.Field(typeof(MeduziUnderwaterBehavior), "m_cachedShader");
        private long replicaAnimatorLookups, replicaAnimatorEnabled, replicaFrameNudges, enemyBodyFrameInvalid;
        private float enemyBodyDiagAt;
        private readonly List<byte[]> sent = new List<byte[]>();
        private void LogBoth(string text) { }
        private void TraceMeduziVisualBody(int id, AIActor actor) { }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private bool TryFindEnemyActor(AIActor actor, out int id) { id=1; return enemyStates.ContainsKey(id) && enemyStates[id].actor == actor; }
        private bool TryGetBossChildrenActor(int id, out AIActor actor) { EnemyState entry; actor=enemyStates.TryGetValue(id,out entry)?entry.actor:null; return actor!=null; }
        private static int MeduziVfxLiveCount(VFXPool pool) { return 0; }
        private static int checks, failures;
        private static void Check(bool condition, string label) { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + label); } else Console.WriteLine("PASS " + label); }
        private static EnemyState Actor()
        {
            GameObject root = new GameObject(); AIActor actor=root.Add(new AIActor());
            actor.sprite=root.Add(new tk2dSprite()); actor.spriteAnimator=root.Add(new tk2dSpriteAnimator { sprite=actor.sprite });
            actor.aiAnimator=root.Add(new AIAnimator { spriteAnimator=actor.spriteAnimator });
            actor.behaviorSpeculator=root.Add(new BehaviorSpeculator()); actor.bulletBank=new AIBulletBank(); root.Add(new MeduziIntroDoer());
            string[] names={"idle","intro","spin_charge","spin","spin_out","dive","surface"};
            actor.spriteAnimator.Library=new tk2dSpriteAnimation { clips=names.Select(name=>new tk2dSpriteAnimationClip { name=name,
                frames=Enumerable.Range(0,60).Select(frame=>new tk2dSpriteAnimationFrame { spriteId=frame,spriteCollection=actor.sprite.Collection }).ToArray() }).ToArray() };
            foreach(string name in names) actor.aiAnimator.OtherAnimations.Add(new AIAnimator.NamedDirectionalAnimation { name=name,anim=new DirectionalAnimation { name=name } });
            actor.aiAnimator.OtherVFX.Add(new AIAnimator.NamedVFXPool { name="spin_vfx" });
            return new EnemyState { actor=actor,animator=actor.spriteAnimator };
        }
        private void Deliver(byte[] packet) { if(packet[4]==MeduziPresentationWire.EventMessage) HandleMeduziEvent(packet); else HandleMeduziAnimation(packet); }
        private static void Transport()
        {
            var host=new EtgMultiplayerPlugin(); var client=new EtgMultiplayerPlugin(); EnemyState entry=Actor(); client.enemyStates[1]=entry;
            int[] kinds={1,2,4,5,6,7,8,9,10,11};
            foreach(int kind in kinds) {
                host.SendMeduziAnimation(1,kind,0,0f,kind==7?null:"spin"); byte[] packet=host.sent.Last(); TransportOpcodePolicy policy;
                Check(EtgMultiplayerTransportPolicy.TryGet(packet[4],out policy) && policy.Channel==ChannelId.Event && policy.Delivery==DeliveryKind.ReliableNoNagle,"command kind "+kind+" reliable ordered event policy");
                Check(MeduziPresentationWire.ValidEvent(packet,ProtocolRevision),"command kind "+kind+" event ingress validates");
            }
            host.sent.Clear(); host.SendMeduziAnimation(1,5,0,0f,"spin"); byte[] action=host.sent.Last();
            host.SendMeduziAnimation(1,3,1,.4f,"MeduziFireLeft"); byte[] pose=host.sent.Last();
            TransportOpcodePolicy statePolicy; EtgMultiplayerTransportPolicy.TryGet(pose[4],out statePolicy);
            Check(statePolicy.Delivery==DeliveryKind.UnreliableNoDelay && MeduziPresentationWire.ValidAnimation(pose,ProtocolRevision),"Unity remains state transport");
            client.Deliver(pose); client.Deliver(action);
            Check(entry.actor.aiAnimator.IsPlaying("spin"),"newer Unity sample cannot discard earlier body command");
            client.Deliver(action); Check(entry.actor.aiAnimator.calls.Count==1,"event duplicate does not replay action");
            host.SendMeduziAnimation(1,10,0,0f,"spin_vfx"); byte[] start=host.sent.Last();
            host.SendMeduziAnimation(1,11,0,0f,"spin_vfx"); byte[] stop=host.sent.Last();
            client.Deliver(start); client.Deliver(stop); client.Deliver(start);
            Check(entry.actor.aiAnimator.calls.SequenceEqual(new[]{"spin","vfx+spin_vfx","vfx-spin_vfx"}),"ordered VFX commands execute once and old event is rejected");
            host.SendMeduziAnimation(1,7,1,90f,null); byte[] facing=host.sent.Last(); client.Deliver(facing);
            client.Deliver(pose); Check(entry.actor.bulletBank.animation.state.clip.samples==1,"duplicate Unity pose is rejected independently");
            client.ClearMeduziAnimations(); client.Deliver(action); Check(entry.actor.aiAnimator.calls.Count(name=>name=="spin")==2,"clear resets both animation watermarks");
            byte[] wrongRoute=(byte[])action.Clone(); wrongRoute[4]=MeduziPresentationWire.AnimationMessage;
            Check(!MeduziPresentationWire.ValidAnimation(wrongRoute,ProtocolRevision),"body command on lossy opcode is rejected");
            wrongRoute=(byte[])pose.Clone(); wrongRoute[4]=MeduziPresentationWire.EventMessage;
            Check(!MeduziPresentationWire.ValidEvent(wrongRoute,ProtocolRevision),"Unity sample on command opcode is rejected");
            byte[] stone=new byte[40]; Array.Copy(BitConverter.GetBytes(WireProtocol.Magic),stone,4); stone[4]=0xCB; stone[7]=255; stone[8]=1; stone[12]=1; stone[14]=1;
            foreach(int offset in new[]{16,28,32,36}) Array.Copy(BitConverter.GetBytes(1f),0,stone,offset,4);
            client.HandleMeduziEvent(stone); Check(Exploder.calls==1,"existing stone event remains independently accepted");
        }
        private static void Pending()
        {
            var host=new EtgMultiplayerPlugin(); var client=new EtgMultiplayerPlugin();
            host.SendMeduziAnimation(1,4,0,0f,"spin_charge"); host.SendMeduziAnimation(1,6,0,0f,"spin_charge"); host.SendMeduziAnimation(1,4,0,0f,"spin");
            foreach(byte[] packet in host.sent) client.Deliver(packet);
            EnemyState entry=Actor(); client.enemyStates[1]=entry;
            host.SendMeduziAnimation(1,6,0,0f,"spin"); client.Deliver(host.sent.Last()); client.TickMeduziAnimations();
            Check(entry.actor.aiAnimator.calls.SequenceEqual(new[]{"spin_charge","spin"}) && entry.actor.aiAnimator.IsIdle(),"late bind preserves command order including event arriving before pending drain");
            client=new EtgMultiplayerPlugin(); host.sent.Clear(); host.SendMeduziAnimation(1,4,0,0f,"spin"); client.Deliver(host.sent.Last());
            client.ClearMeduziAnimations(); client.enemyStates[1]=Actor(); client.TickMeduziAnimations();
            Check(client.enemyStates[1].actor.aiAnimator.calls.Count==0,"clear discards unapplied commands");
            client=new EtgMultiplayerPlugin(); host.sent.Clear();
            host.SendMeduziAnimation(1,1,0,0f,"dive"); host.SendMeduziAnimation(1,2,0,0f,"surface"); host.SendMeduziAnimation(1,6,0,0f,"surface");
            foreach(byte[] packet in host.sent) client.Deliver(packet);
            entry=Actor(); client.enemyStates[1]=entry; client.TickMeduziAnimations();
            Check(entry.actor.aiAnimator.calls.SequenceEqual(new[]{"dive","surface"}) && entry.actor.aiAnimator.IsIdle(),"water commands and body end keep one pending order");
            client=new EtgMultiplayerPlugin(); client.Deliver(host.sent[0]); client.DropMeduziRoot(1); client.tombstones.Add(1);
            client.enemyStates[1]=Actor(); client.Deliver(host.sent[1]); client.TickMeduziAnimations();
            Check(client.enemyStates[1].actor.aiAnimator.calls.Count==0,"removed actor drops queued water commands and rejects late event");
            client = new EtgMultiplayerPlugin();
            for (int id = 1; id <= 33; id++)
                client.HandleMeduziBodyAnimation(id, MeduziPresentationWire.BodyEnd, 0, 0f, 0u);
            Check(client.meduziPendingBody.Count == 32, "unresolved Meduzi command owners are bounded");
            float now = Time.unscaledTime;
            Time.unscaledTime = now + 16f;
            client.TickMeduziBodyAnimations();
            Check(client.meduziPendingBody.Count == 28, "expired Meduzi command lists respect tick budget");
            for (int tick = 0; tick < 7; tick++) client.TickMeduziBodyAnimations();
            Check(client.meduziPendingBody.Count == 0, "expired Meduzi commands release queue capacity");
            Time.unscaledTime = now;
        }
        private static void Root()
        {
            var plugin=new EtgMultiplayerPlugin(); EnemyState entry=Actor(); plugin.enemyStates[1]=entry;
            entry.clipIndex=3; entry.frameIndex=4;
            EnemyState author=Actor(); author.actor.aiAnimator.PlayUntilFinished("spin");
            author.actor.FreezeAmount=37.5f; NativeFreeze(author.actor); entry.clipFps=author.animator.ClipFps;
            plugin.ApplyMeduziBodyCommand(1,entry.actor,5,0,0f,BossChildrenWire.Key("spin"));
            plugin.ApplyEnemyBodyFrame(1,entry,entry.actor.sprite);
            Check(entry.animator.ClipFps==6.25f,"dedicated clip consumes actual partial freeze rate");
            float before=entry.animator.clipTime; entry.animator.UpdateAnimation(.4f);
            Check(Math.Abs(entry.animator.clipTime-before-2.5f)<.001f,"native UpdateAnimation advances slowed playback");
            author.actor.FreezeAmount=75f; NativeFreeze(author.actor); entry.clipFps=author.animator.ClipFps;
            plugin.ApplyEnemyBodyFrame(1,entry,entry.actor.sprite); Check(entry.animator.ClipFps==2.5f,"stronger boss accumulation updates rate");
            author.actor.FreezeAmount=0f; NativeFreeze(author.actor); entry.clipFps=author.animator.ClipFps;
            plugin.ApplyEnemyBodyFrame(1,entry,entry.actor.sprite); Check(entry.animator.ClipFps==10f,"thaw restores dedicated rate");
            entry.clipFps=2.5f; plugin.ApplyMeduziBodyCommand(1,entry.actor,5,0,0f,BossChildrenWire.Key("spin_out"));
            plugin.ApplyEnemyBodyFrame(1,entry,entry.actor.sprite); Check(entry.animator.ClipFps==10f,"old clip snapshot cannot slow new action");
            entry.clipIndex=4; plugin.ApplyEnemyBodyFrame(1,entry,entry.actor.sprite); Check(entry.animator.ClipFps==2.5f,"matching next clip applies rate");
            plugin.ApplyMeduziBodyCommand(1,entry.actor,6,0,0f,0); plugin.ApplyEnemyBodyFrame(1,entry,entry.actor.sprite);
            Check(!entry.animator.enabled && !entry.actor.aiAnimator.enabled && entry.actor.sprite.spriteId==4,"BodyEnd restores root ownership");
        }
        private static void Intro()
        {
            var plugin=new EtgMultiplayerPlugin { clientBossIntro=true }; EnemyState entry=Actor(); plugin.enemyStates[1]=entry;
            entry.animator.enabled=false; entry.actor.aiAnimator.enabled=false;
            plugin.TryStartClientMeduziIntro(new BossFrame { id=1,flags=1,phase=0 },entry.actor);
            Check(!plugin.clientMeduziIntroStarted && !entry.animator.enabled,"camera and delay phases do not start intro while authority is idle");
            entry.clipIndex=1; entry.frameIndex=23; entry.clipFps=8f;
            plugin.TryStartClientMeduziIntro(new BossFrame { id=1,flags=1,phase=2 },entry.actor);
            Check(plugin.clientMeduziIntroStarted && entry.animator.CurrentClip.name=="intro" && entry.animator.CurrentFrame==23 && entry.animator.ClipFps==8f,"mid-intro takeover starts at authority frame and rate");
            int plays=entry.animator.plays; entry.animator.UpdateAnimation(.01f); float phase=entry.animator.clipTime;
            plugin.TryStartClientMeduziIntro(new BossFrame { id=1,flags=1,phase=2 },entry.actor); plugin.ApplyEnemyBodyFrame(1,entry,entry.actor.sprite);
            Check(entry.animator.plays==plays && entry.animator.clipTime==phase && entry.animator.MuteAudio,"repeated intro frame preserves fractional clock and mute");
            entry.clipIndex=0; plugin.ApplyEnemyBodyFrame(1,entry,entry.actor.sprite);
            Check(!plugin.clientMeduziIntroStarted && !entry.animator.enabled && !entry.animator.MuteAudio,"authority leaves intro and returns root ownership");
        }
        private static void IntroClock()
        {
            foreach (float gameDelta in new[] { 0f, .0025f, .02f })
            foreach (bool originalIgnore in new[] { false, true })
            foreach (string exit in new[] { "end", "root", "remove", "clear", "action" })
            {
                var plugin = new EtgMultiplayerPlugin { clientBossIntro = true };
                EnemyState entry = Actor(); plugin.enemyStates[1] = entry;
                entry.clipIndex = 1; entry.frameIndex = 23; entry.clipFps = 8f;
                entry.actor.LocalTimeScale = .5f;
                entry.animator.ignoreTimeScale = originalIgnore;
                BraveTime.DeltaTime = gameDelta; GameManager.INVARIANT_DELTA_TIME = .02f;
                GameManager.IsBossIntro = true;
                plugin.TryStartClientMeduziIntro(new BossFrame { id = 1, flags = 1, phase = 2 }, entry.actor);
                float before = entry.animator.clipTime;
                entry.animator.LateUpdate();
                Check(Math.Abs(entry.animator.clipTime - before - .16f) < .0001f,
                    "intro uses invariant LateUpdate delta=" + gameDelta + " prior=" + originalIgnore + " exit=" + exit);
                plugin.TryStartClientMeduziIntro(new BossFrame { id = 1, flags = 1, phase = 2 }, entry.actor);
                if (exit == "action")
                    plugin.ApplyMeduziBodyCommand(1, entry.actor, MeduziPresentationWire.BodyFinished, 0, 0f, BossChildrenWire.Key("spin"));
                if (exit == "root")
                {
                    entry.clipIndex = 0;
                    plugin.ApplyEnemyBodyFrame(1, entry, entry.actor.sprite);
                }
                else if (exit == "remove") plugin.DropMeduziRoot(1);
                else if (exit == "clear")
                {
                    plugin.EndClientMeduziIntro();
                    plugin.ClearMeduziAnimations();
                }
                else if (exit != "action") plugin.EndClientMeduziIntro();
                Check(entry.animator.ignoreTimeScale == originalIgnore && !plugin.clientMeduziIntroStarted,
                    "intro clock restored prior=" + originalIgnore + " exit=" + exit);
                GameManager.IsBossIntro = false;
                entry.animator.Stop();
                entry.animator.Play(entry.animator.Library.clips[3], 0f, 10f, true);
                before = entry.animator.clipTime;
                entry.animator.LateUpdate();
                float expected = originalIgnore ? .2f : gameDelta * .5f * 10f;
                Check(Math.Abs(entry.animator.clipTime - before - expected) < .0001f,
                    "post-intro action keeps native clock delta=" + gameDelta + " prior=" + originalIgnore + " exit=" + exit);
            }
        }
        private static void IntroActionHandoff()
        {
            foreach (float gameDelta in new[] { 0f, .0025f, .02f })
            foreach (bool originalIgnore in new[] { false, true })
            foreach (int kind in new[] { MeduziPresentationWire.BodyFinished, MeduziPresentationWire.BodyCancelled,
                MeduziPresentationWire.UnderwaterDisappear, MeduziPresentationWire.UnderwaterReappear })
            {
                var plugin = new EtgMultiplayerPlugin { clientBossIntro = true };
                EnemyState entry = Actor(); plugin.enemyStates[1] = entry;
                entry.clipIndex = 1; entry.frameIndex = 23; entry.clipFps = 8f;
                entry.actor.LocalTimeScale = .5f;
                entry.animator.ignoreTimeScale = originalIgnore;
                BraveTime.DeltaTime = gameDelta; GameManager.INVARIANT_DELTA_TIME = .02f;
                GameManager.IsBossIntro = true;
                var bossFrame = new BossFrame { id = 1, flags = 1, phase = 2 };
                plugin.TryStartClientMeduziIntro(bossFrame, entry.actor);
                string expectedClip = kind == MeduziPresentationWire.UnderwaterDisappear ? "dive"
                    : kind == MeduziPresentationWire.UnderwaterReappear ? "surface" : "spin";
                plugin.ApplyMeduziBodyCommand(1, entry.actor, kind, 0, 0f, BossChildrenWire.Key(expectedClip));
                Check(!plugin.clientMeduziIntroStarted && entry.animator.ignoreTimeScale == originalIgnore
                    && entry.animator.CurrentClip.name == expectedClip && entry.animator.MuteAudio,
                    "command immediately returns intro clock kind=" + kind + " prior=" + originalIgnore);
                float phase = entry.animator.clipTime;
                entry.animator.LateUpdate();
                float expected = originalIgnore ? .2f : gameDelta * .5f * 10f;
                Check(Math.Abs(entry.animator.clipTime - phase - expected) < .0001f,
                    "command next LateUpdate uses original clock kind=" + kind + " delta=" + gameDelta + " prior=" + originalIgnore);
                phase = entry.animator.clipTime;
                plugin.ApplyEnemyBodyFrame(1, entry, entry.actor.sprite);
                plugin.TryStartClientMeduziIntro(bossFrame, entry.actor);
                Check(!plugin.clientMeduziIntroStarted && entry.animator.ignoreTimeScale == originalIgnore
                    && entry.animator.CurrentClip.name == expectedClip && entry.animator.clipTime == phase,
                    "pending intro snapshots cannot reclaim the new action kind=" + kind + " prior=" + originalIgnore);
            }
            GameManager.IsBossIntro = false;
        }
        private static void Hook()
        {
            var plugin=new EtgMultiplayerPlugin(); Instance=plugin;
            var harmony=new Harmony("etgm.meduzi.sync.fixture"); plugin.InstallMeduziBodyAnimationHooks(harmony);
            var outer=new MeduziBodyBehaviorScope { id=7 }; meduziBodyBehaviorScope=outer;
            var behavior=new GameObject().Add(new BehaviorSpeculator { failure=new InvalidOperationException("native failure") });
            Exception observed=null; try { behavior.Update(); } catch(Exception error) { observed=error; }
            Check(ReferenceEquals(observed,behavior.failure),"Harmony finalizer preserves original exception");
            Check(ReferenceEquals(meduziBodyBehaviorScope,outer),"Harmony finalizer restores outer scope on failure");
            behavior.failure=null; behavior.Update(); Check(ReferenceEquals(meduziBodyBehaviorScope,outer),"normal native update restores scope");
            plugin.hosting=true; EnemyState entry=Actor(); plugin.enemyStates[1]=entry;
            entry.actor.behaviorSpeculator.work=delegate {
                MeduziBodyBehaviorScope active=meduziBodyBehaviorScope;
                Check(active!=null && active.plugin==plugin && active.id==1,"native Meduzi Update establishes capture scope");
                behavior.Update(); Check(ReferenceEquals(meduziBodyBehaviorScope,active),"nested non-Meduzi update restores Meduzi scope");
            };
            entry.actor.behaviorSpeculator.Update(); Check(ReferenceEquals(meduziBodyBehaviorScope,outer),"Meduzi Update restores caller scope");
            harmony.UnpatchSelf();
        }
        private static void Sampling()
        {
            var plugin=new EtgMultiplayerPlugin { hosting=true }; EnemyState entry=Actor();
            entry.actor.behaviorSpeculator.attacks.Add(new MeduziUnderwaterBehavior());
            plugin.BroadcastMeduziVisual(1,entry.actor);
            entry.actor.behaviorSpeculator.attackReads=0;
            plugin.BroadcastMeduziVisual(1,entry.actor);
            Check(entry.actor.behaviorSpeculator.attackReads==2,"one behavior tree traversal per visual capture reads="+entry.actor.behaviorSpeculator.attackReads);
            Check(typeof(EtgMultiplayerPlugin).GetField("meduziPending",BindingFlags.Static|BindingFlags.NonPublic)==null,"unused pending array is absent");
            var common=new GameObject(); var crawl=common.Add(new tk2dSprite());
            var crawlAnimator=common.Add(new tk2dSpriteAnimator { sprite=crawl });
            var nested=new SequentialAttackBehaviorGroup();
            foreach(float seconds in new[]{1.5f,3f,5.6f}) nested.AttackBehaviors.Add(new MeduziUnderwaterBehavior { crawlAnimator=crawlAnimator,crawlSprite=common,crawlSpeed=seconds });
            var group=new AttackBehaviorGroup(); group.AttackBehaviors.Add(new AttackBehaviorGroup.AttackGroupItem { Behavior=nested });
            entry.actor.behaviorSpeculator.attacks.Clear(); entry.actor.behaviorSpeculator.attacks.Add(group);
            Check(FindMeduziUnderwaters(entry.actor).Count==3 && FindMeduziCrawl(entry.actor)==crawl,"nested three variants preserve authored shared crawl identity");
            common.activeInHierarchy=false; Check(FindMeduziCrawl(entry.actor)==crawl,"inactive shared crawl remains resolvable");
            var other=new GameObject(); var otherSprite=other.Add(new tk2dSprite());
            nested.AttackBehaviors.Add(new MeduziUnderwaterBehavior { crawlAnimator=other.Add(new tk2dSpriteAnimator { sprite=otherSprite }),crawlSprite=other });
            Check(FindMeduziCrawl(entry.actor)==otherSprite,"active crawl reference takes precedence over inactive variant");
        }
        private static void Run(string name, Action action) { try { action(); } catch(Exception error) { failures++; Console.WriteLine("ERROR "+name+" "+error); } }
        public static int Main()
        {
            Run("transport",Transport); Run("pending",Pending); Run("root",Root); Run("intro",Intro); Run("intro-clock",IntroClock); Run("intro-action-handoff",IntroActionHandoff); Run("hook",Hook); Run("sampling",Sampling);
            Console.WriteLine("MEDUZI_SYNC checks="+checks+" failures="+failures+" nativeUnityExecution=false"); return failures==0?0:1;
        }
    }
}
