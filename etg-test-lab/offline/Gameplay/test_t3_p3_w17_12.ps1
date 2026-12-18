#requires -Version 7
# Compiles the changed files as separate C# 5 units with the real eyes engine, playback
# and wire codecs. Only game/transport/log endpoints are substituted; no file is emitted.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-C5Tree([string]$path) {
    $raw = [IO.File]::ReadAllText((Join-Path $root $path))
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw, $opt, $path)
}
function Get-TestClass($tree, [string]$name) {
    $found = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "Expected one class $name in $($tree.FilePath), found $($found.Count)" }
    $found[0]
}
function Get-TestMethod($type, [string]$name) {
    $found = @($type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "Expected one $($type.Identifier).$name" }
    $found[0]
}
function Get-FieldSources($type, [string[]]$names) {
    foreach ($name in $names) {
        $fields = @($type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $name -cin @($_.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }) })
        if ($fields.Count -ne 1) { throw "Expected one $($type.Identifier).$name" }
        $fields[0].ToString()
    }
}
function Assert-Text([string]$got, [string]$expected, [string]$label) {
    if ($got -cne $expected) { throw "$label : expected [$expected], got [$got]" }
}
$pose = Read-C5Tree 'src/Presentation/EtgMultiplayerEnemyChildPose.cs'
$gun = Read-C5Tree 'src/Gameplay/Combat/EtgMultiplayerEnemyGunPose.cs'
$eyes = Read-C5Tree 'src/Presentation/EtgMultiplayerEnemyChildAnimation.cs'
$life = Read-C5Tree 'src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
$replica = Read-C5Tree 'src/Presentation/EtgMultiplayerModReplicaPlayback.cs'
$protocol = Get-TestClass (Read-C5Tree 'src/Networking/EtgMultiplayerProtocol.cs') WireProtocol
$core = Get-TestClass $pose EnemyChildPosePlayback
$gunType = Get-TestClass $gun EtgMultiplayerPlugin
Assert-Text (($pose.GetRoot().Usings | ForEach-Object ToString) -join '|') 'using System;|using System.Collections.Generic;|using UnityEngine;|using ChildAnimationView = EtgMultiplayer.EnemyChildAnimation.ChildAnimationView;|using PendingChildAnimation = EtgMultiplayer.EnemyChildAnimation.PendingChildAnimation;' 'original pose imports'
Assert-Text (($gun.GetRoot().Usings | ForEach-Object ToString) -join '|') 'using System.Collections.Generic;|using HarmonyLib;|using UnityEngine;' 'original host imports'
Assert-Text (($pose.GetRoot().Members[0].Members | ForEach-Object { $_.Identifier.ValueText }) -join ',') EnemyChildPosePlayback 'no residual plugin partial'
Assert-Text ((Get-TestMethod $gunType EnemyGunFlipPrefix).ParameterList.ToString()) '(Gun __instance, bool flipped)' 'physical flip hook'
Assert-Text ((Get-TestMethod $gunType EnemyGunDestroyed).ParameterList.ToString()) '(Gun __instance)' 'physical destroy hook'
Assert-Text (((Get-TestMethod $core ClearEnemyChildPoseState).Body.Statements | ForEach-Object ToString) -join '|') 'state.enemyChildPoseViews.Clear();|state.enemyChildPoseApplied.Clear();|state.enemyChildPoseAppliedSeq.Clear();|state.enemyChildPoseNudgeAt.Clear();' 'pose clear order'
Assert-Text (((Get-TestMethod (Get-TestClass $eyes EnemyChildAnimation) ResetEnemyChildAnimationState).Body.Statements | ForEach-Object ToString) -join '|') 'childAnimationState.enemyChildAnimationViews.Clear();|childAnimationState.enemyChildAnimationApplied.Clear();|childAnimationState.enemyChildAnimationAppliedSeq.Clear();|childAnimationState.enemyChildAnimationNudgeAt.Clear();|childAnimationState.enemyChildAnimationPending.Clear();|childAnimationState.childAnimationPendingOverflow = 0;' 'eyes clear order'
$lifeType = Get-TestClass $life EtgMultiplayerPlugin
$clears = @((Get-TestMethod $lifeType ClearEnemies).Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -cin @('ClearEnemyChildPoseState','ResetEnemyChildAnimationState') })
Assert-Text (($clears | ForEach-Object { $_.Expression.ToString() }) -join ',') 'ClearEnemyChildPoseState,ResetEnemyChildAnimationState' 'lifecycle clear order'
$direct = 0
foreach ($member in $gunType.Members) {
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and 'static' -cnotin $member.Modifiers.ValueText -and 'const' -cnotin $member.Modifiers.ValueText) {
        $direct += $member.Declaration.Variables.Count
    }
}
Assert-Text $direct '23' 'only the original two owners and 21 diagnostic counters'
$mutableStatics = @($core.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and 'const' -cnotin $_.Modifiers.ValueText })
Assert-Text $mutableStatics.Count '0' 'no cross-instance playback storage'
$units = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($tree in @($pose,$gun,$eyes)) { $units.Add($tree) }
foreach ($path in @(
    'src/Presentation/EtgMultiplayerEnemyChildPlayback.cs',
    'src/Networking/EtgMultiplayerEnemyChildAnimationWire.cs',
    'src/Networking/EtgMultiplayerEnemyChildPoseWire.cs',
    'src/Networking/EtgMultiplayerEnemyGunPoseWire.cs',
    'src/Networking/EtgMultiplayerProjectileWire.cs'
)) { $units.Add((Read-C5Tree $path)) }
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace HarmonyLib {
    public static class AccessTools {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance); }
    }
}
namespace UnityEngine {
    public struct Vector3 {
        public float x, y, z;
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector3 && (Vector3)o == this; }
        public override int GetHashCode() { return x.GetHashCode(); }
    }
    public struct Quaternion { public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); } }
    public static class Time { public static float unscaledTime, unscaledDeltaTime; }
    public static class Mathf {
        public static int Clamp(int x, int lo, int hi) { return Math.Min(hi, Math.Max(lo,x)); }
        public static float Min(float x, float y) { return Math.Min(x,y); }
        public static float DeltaAngle(float a, float b) { return b-a; }
        public static int RoundToInt(float x) { return (int)Math.Round(x); }
    }
    public class Component {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public Renderer renderer { get { return GetComponent<Renderer>(); } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public T GetComponentInParent<T>() where T : Component { return null; }
        public Component GetComponent(string key) { return gameObject.ByName(key); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class Renderer : Component { public bool enabled = true; }
    public class Transform : Component {
        public string name { get { return gameObject.name; } }
        public Transform parent;
        public Vector3 localPosition, localEulerAngles, localScale, position;
        public Quaternion localRotation;
        public readonly List<Transform> children = new List<Transform>();
        public Transform Find(string name) {
            foreach (Transform child in children) if (child.name == name) return child;
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component {
            var result = new List<T>();
            T own = GetComponent<T>(); if (own != null) result.Add(own);
            foreach (Transform child in children) result.AddRange(child.GetComponentsInChildren<T>(inactive));
            return result.ToArray();
        }
    }
    public class GameObject {
        public string name;
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf; } }
        public Transform transform;
        private readonly List<Component> components = new List<Component>();
        public GameObject(string name) { this.name = name; transform = Add(new Transform()); }
        public T Add<T>(T c) where T : Component { c.gameObject = this; components.Add(c); return c; }
        public T GetComponent<T>() where T : Component { foreach (Component c in components) if (c is T) return (T)c; return null; }
        public Component ByName(string key) { foreach (Component c in components) if (c.GetType().Name == key) return c; return null; }
        public void SetActive(bool value) { activeSelf = value; }
        public GameObject Child(string name) {
            GameObject child = new GameObject(name);
            child.transform.parent = transform; transform.children.Add(child.transform); return child;
        }
    }
}
public class GunHandController : MonoBehaviour {}
public class Gun : MonoBehaviour {
    public Component CurrentOwner;
    public tk2dBaseSprite GetSprite() { return GetComponent<tk2dBaseSprite>(); }
    public void HandleSpriteFlip(bool flip) {}
}
public class AIShooter : MonoBehaviour {
    public Gun CurrentGun; public Transform gunAttachPoint;
    private Vector3 attachPointCachedPosition, attachPointCachedFlippedPosition;
}
public class PlayerHandController : MonoBehaviour {
    public Transform attachPoint; public tk2dBaseSprite sprite; public float handHeightFromGun;
}
public static class BraveUtility { public static Vector3 QuantizeVector(Vector3 v, float units) { return v; } }
public class AIActor : MonoBehaviour { public AIShooter aiShooter; }
public class AIAnimator : MonoBehaviour { public tk2dSpriteAnimator spriteAnimator; }
public class CoalGuyController : MonoBehaviour { public tk2dSpriteAnimator eyes; }
public class SimpleSparksDoer : MonoBehaviour {}
public class tk2dSpriteAnimationFrame { public object spriteCollection; public int spriteId; }
public class tk2dSpriteAnimationClip {
    public enum WrapMode { Once, Loop, LoopSection, RandomFrame, RandomLoop, LoopFidget, PingPong }
    public string name; public float fps; public int loopStart; public WrapMode wrapMode;
    public tk2dSpriteAnimationFrame[] frames;
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dBaseSprite : MonoBehaviour {
    public float HeightOffGround; public bool FlipY; public object Collection; public int spriteId;
    public void UpdateZDepth() {} public void ForceRotationRebuild() {}
    public void SetSprite(object collection, int id) { Collection = collection; spriteId = id; }
}
public class tk2dSprite : tk2dBaseSprite {}
public class tk2dSpriteAnimator : MonoBehaviour {
    public tk2dSpriteAnimationClip CurrentClip;
    public tk2dSpriteAnimation Library;
    public tk2dBaseSprite sprite;
    public float ClipFps, clipTime;
    public int CurrentFrame { get { return (int)clipTime; } }
    public int seeks, plays;
    public bool Playing, Paused, playAutomatically, deferNextStartClip, MuteAudio, alwaysUpdateOffscreen;
    public static bool g_Paused;
    public Action OnPlayAnimationCalled, AnimationCompleted, AnimationEventTriggered;
    public void SetFrame(int frame, bool trigger) { seeks++; }
    public void Play(tk2dSpriteAnimationClip clip, float time, float fps, bool skipEvents = false) {
        plays++; CurrentClip = clip; ClipFps = fps > 0 ? fps : clip.fps;
        clipTime = time * ClipFps; Playing = true; Paused = false;
    }
    public void Pause() { Paused = true; }
    public void Resume() { Paused = false; }
    public void Stop() { Playing = false; }
    public void ForceClearCurrentClip() { CurrentClip = null; }
    public tk2dSpriteAnimationClip GetClipByName(string name) {
        if (Library != null) foreach (var clip in Library.clips) if (clip.name == name) return clip;
        return null;
    }
}
namespace EtgMultiplayer {
    public static class WireProtocol { __WIRE_CONSTANTS__ }
    public partial class EtgMultiplayerPlugin {
        private sealed class EnemyState { __ENEMY_FIELDS__ }
        __ENEMY_TABLE__
        __SEQ_CHECK__
        __CLIP_CHECK__
        private sealed class ReplicaStackView {
            public AIShooter shooter; public EnemyGunPose lastGunPose;
            public Gun posedGun; public int handCount; public ReplicaHand[] hands;
        }
        private sealed class ReplicaHand {
            public PlayerHandController controller; public Vector3 restPosition;
            public Renderer renderer; public tk2dSprite[] outlines;
        }
        private static List<PlayerHandController> AttachedReplicaHands(AIShooter shooter) { return null; }
        private ReplicaHand[] BuildReplicaHands(List<PlayerHandController> hands, ReplicaStackView view) { return null; }

        // Only these ports impersonate the surrounding session/transport and parent visibility.
        private bool sessionStarted, hosting, IsClient;
        private int hostFloorCounter;
        private bool allowSend;
        private readonly List<byte[]> attempts = new List<byte[]>();
        private void LogBoth(string message) {}
        private bool BroadcastWorldPacket(byte[] packet) { attempts.Add(packet); return allowSend; }
        private void ApplyEnemyChildVisibility(int id, AIActor actor, Renderer renderer, bool visible) {
            renderer.enabled = visible && ChildPoseParentVisible(id,actor);
        }
        private static int checks;
        private static void Check(bool ok, string label) {
            if (!ok) throw new InvalidOperationException(label);
            checks++;
        }
        private static tk2dSpriteAnimator AnimatedChild(GameObject root, string path) {
            GameObject node = root.Child(path);
            node.Add(new Renderer());
            var sprite = node.Add(new tk2dBaseSprite());
            var animator = node.Add(new tk2dSpriteAnimator());
            var clip = new tk2dSpriteAnimationClip { name="phase", fps=10, wrapMode=tk2dSpriteAnimationClip.WrapMode.Loop, frames=new tk2dSpriteAnimationFrame[16] };
            animator.CurrentClip = clip;
            animator.Library = new tk2dSpriteAnimation { clips = new[] { clip } };
            animator.sprite = sprite; animator.ClipFps = clip.fps; animator.Playing = true;
            return animator;
        }
        private static AIActor Actor() {
            var root = new GameObject("enemy");
            var actor = root.Add(new AIActor());
            AnimatedChild(root, "vfx");
            root.Child("spark").Add(new SimpleSparksDoer());
            root.Add(new CoalGuyController()).eyes = AnimatedChild(root, "eyes");
            return actor;
        }
        private void Put(int id, AIActor actor, string guid, int floor) {
            enemyStates[id] = new EnemyState { actor=actor, guid=guid, floor=floor };
        }
        private void SampleBoth() {
            BroadcastEnemyChildPose(new List<KeyValuePair<int, EnemyState>>(enemyStates));
            TickEnemyChildAnimation();
        }
        private static byte[] PosePacket(ushort id, string child, uint seq, ushort frame) {
            var record = new EnemyChildPoseWire.Record {
                id=id, childHash=EnemyChildPoseWire.HashText(child), seq=seq, frame=frame, x=20, y=-8,
                clipHash=child == EnemyChildPoseWire.VfxPath ? EnemyChildPoseWire.HashText("phase") : 0u,
                flags=(byte)(EnemyChildPoseWire.FlagVisible | EnemyChildPoseWire.FlagEnabled), clipFps=10f
            };
            return EnemyChildPoseWire.Build(WireProtocol.Revision, new[] { record }, 0, 1);
        }
        private static byte[] EyesPacket(ushort id, uint seq, ushort frame) {
            var record = new EnemyChildAnimationWire.Record { id=id, slot=EnemyChildAnimationWire.SlotEyes, seq=seq, frame=frame,
                flags=(byte)(EnemyChildAnimationWire.FlagVisible | EnemyChildAnimationWire.FlagClipPresent) };
            if (!EnemyChildAnimationWire.WriteName(record,"phase")) throw new InvalidOperationException("eyes fixture clip");
            return EnemyChildAnimationWire.Build(WireProtocol.Revision, new[] { record }, 0, 1);
        }
        private static void TypeIdentity() {
            var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
            Check(typeof(EnemyChildPosePlayback).IsAbstract && typeof(EnemyChildPosePlayback).IsSealed,"standalone static playback");
            var flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            FieldInfo af = typeof(EtgMultiplayerPlugin).GetField("childAnimationState",flags);
            FieldInfo pf = typeof(EtgMultiplayerPlugin).GetField("childPoseState",flags);
            Check(af.IsPrivate && af.IsInitOnly && af.FieldType.FullName == "EtgMultiplayer.EtgMultiplayerPlugin+EnemyChildAnimationState","exact animation census owner");
            Check(pf.IsPrivate && pf.IsInitOnly && pf.FieldType.FullName == "EtgMultiplayer.EtgMultiplayerPlugin+EnemyChildPoseState","exact pose census owner");
            Check(!ReferenceEquals(af.GetValue(a),af.GetValue(b)) && !ReferenceEquals(pf.GetValue(a),pf.GetValue(b)),"state isolation");
            Check(typeof(EnemyChildAnimation).GetField("childAnimationState",flags).GetValue(a.childAnimationState.Engine) == a.childAnimationState,"real engine bound to real owner");
            Check(a.childAnimationState.enemyChildAnimationViews.GetType() == typeof(Dictionary<int,EnemyChildAnimation.ChildAnimationView>),"view binds to the engine's nested type");
            Check(a.childAnimationState.enemyChildAnimationPending.GetType() == typeof(Dictionary<int,EnemyChildAnimation.PendingChildAnimation>),"pending binds to the engine's nested type");
            Check(a.childAnimationState.enemyChildAnimationApplied.GetType() == typeof(Dictionary<long,EtgMultiplayerPlugin.AppliedChildAnimation>),"animation consumer type");
            Check(a.childPoseState.enemyChildPoseApplied.GetType() == typeof(Dictionary<long,EtgMultiplayerPlugin.AppliedChildPose>),"pose consumer type");
            string[] counters = { "childAnimationSent","childAnimationReceived","childAnimationDrops","childAnimationStale","childAnimationInvalid","childAnimationMissing","childAnimationApplied","childAnimationClipResolved","childAnimationClipUnresolved","childAnimationAnimatorEnabled","childPoseSent","childPoseReceived","childPoseDrops","childPoseStale","childPoseInvalid","childPoseMissing","childPoseApplied","childClipResolved","childClipUnresolved","childAnimatorEnabled","childSparkToggles" };
            foreach (string name in counters) Check(typeof(EtgMultiplayerPlugin).GetField(name,flags).FieldType == typeof(long),"diagnostic field "+name);
        }
        private static void HostSampling() {
            var h = new EtgMultiplayerPlugin { hosting=true, hostFloorCounter=4 };
            var actor = Actor();
            h.Put(1, actor, EnemyChildPoseWire.DynamiteGuid, 4);
            h.Put(2, actor, EnemyChildPoseWire.DynamiteGuid, 5);
            h.Put(3, actor, "not-registered", 4);
            h.Put(4, actor, EnemyChildAnimationWire.CoalGuid, 4);
            h.Put(5, actor, EnemyChildAnimationWire.CoalGuid, 5);
            h.Put(6, null, EnemyChildPoseWire.DynamiteGuid, 4);
            Time.unscaledTime=.1f; h.SampleBoth();
            Check(h.attempts.Count == 0 && h.childPoseState.enemyChildPoseLastSample == 0,"stopped session cannot consume a slot");
            h.sessionStarted = true; Time.unscaledTime=.0999f; h.SampleBoth();
            Check(h.attempts.Count == 0 && h.childAnimationState.enemyChildAnimationLastSample == 0,"strictly before 0.1 no sample");
            Time.unscaledTime=.1f; h.SampleBoth();
            Check(h.attempts.Count == 2,"both channels attempt exactly at 0.1");
            Check(h.childPoseState.enemyChildPoseViews.Count == 1 && h.childPoseState.enemyChildPoseViews.ContainsKey(1),"pose wrong floor, wrong guid and null actor rejected before bind");
            Check(h.childAnimationState.enemyChildAnimationViews.Count == 1 && h.childAnimationState.enemyChildAnimationViews.ContainsKey(4),"eyes wrong floor and guid rejected before bind");
            Check(EnemyChildPoseWire.Validate(h.attempts[0],WireProtocol.Revision) && h.attempts[0][4] == 0xc6 && h.attempts[0][EnemyChildPoseWire.CountOffset] == 2,"real two-track pose packet");
            Check(EnemyChildAnimationWire.Validate(h.attempts[1],WireProtocol.Revision) && h.attempts[1][4] == 0x1d && h.attempts[1][EnemyChildAnimationWire.CountOffset] == 1,"real one-track eyes packet");
            var view=h.childPoseState.enemyChildPoseViews[1]; var eyes=h.childAnimationState.enemyChildAnimationViews[4];
            Check(h.childPoseSent == 0 && view.vfxSeq == 0 && view.sparkSeq == 0,"failed pose send commits neither track");
            Check(h.childAnimationSent == 0 && eyes.seq == 0,"failed eyes send does not commit");
            Check(h.childPoseState.enemyChildPoseQueued == 0 && h.childAnimationState.enemyChildAnimationQueued == 0,"failed batches released");
            h.allowSend=true; h.SampleBoth(); Check(h.attempts.Count==2,"same sample does not retry early");
            Time.unscaledTime=.2f; h.SampleBoth();
            Check(h.attempts.Count == 4 && h.childPoseSent == 2 && h.childAnimationSent == 1,"successful retry at next sample");
            var p=new EnemyChildPoseWire.Record(); var a=new EnemyChildAnimationWire.Record();
            Check(EnemyChildPoseWire.ReadRecord(h.attempts[2],0,p) && p.id==1 && p.seq==1 && p.childHash==EnemyChildPoseWire.HashText("vfx"),"retry did not skip vfx seq");
            Check(EnemyChildPoseWire.ReadRecord(h.attempts[2],1,p) && p.id==1 && p.seq==1 && p.childHash==EnemyChildPoseWire.HashText("spark"),"independent spark track");
            Check(EnemyChildAnimationWire.ReadRecord(h.attempts[3],0,a) && a.id==4 && a.seq==1 && EnemyChildAnimationWire.ReadName(a)=="phase","retry did not skip eyes seq");
            Check(view.vfxSeq == 1 && view.sparkSeq == 1 && eyes.seq == 1,"commit follows successful send");
            Time.unscaledTime=.31f; h.SampleBoth();
            Check(view.vfxSeq == 2 && view.sparkSeq == 2 && eyes.seq == 2,"next sample commits next seq");
        }
        private static void ReceiveAndNudge() {
            var c = new EtgMultiplayerPlugin();
            var actor=Actor(); c.Put(7,actor,EnemyChildPoseWire.DynamiteGuid,4);
            var anim=actor.transform.Find("vfx").GetComponent<tk2dSpriteAnimator>();
            long key=((long)7 << 32) | EnemyChildPoseWire.HashText("vfx");
            Time.unscaledTime=0f;
            c.HandleEnemyChildPose(PosePacket(7,"vfx",10,8));
            Check(c.childPoseReceived == 0 && anim.seeks == 0,"non-client receive is inert");
            c.IsClient=true;
            c.HandleEnemyChildPose(new byte[1]);
            Check(c.childPoseInvalid == 1 && c.childPoseReceived == 0,"invalid packet never reaches native binding");
            c.HandleEnemyChildPose(PosePacket(7,"vfx",10,8));
            Check(c.childPoseApplied == 1 && c.childPoseState.enemyChildPoseAppliedSeq[key] == 10 && c.childClipResolved == 1,"first pose applied");
            Check(anim.seeks == 1 && anim.CurrentFrame == 8 && c.childPoseState.enemyChildPoseNudgeAt[key] == 0,"first eligible drift nudge");
            Check(anim.transform.localPosition.x == 1.25f && anim.transform.localPosition.y == -.5f,"wire-to-local position");
            var first = c.childPoseState.enemyChildPoseApplied[key];
            c.HandleEnemyChildPose(PosePacket(7,"vfx",9,2)); c.HandleEnemyChildPose(PosePacket(7,"vfx",10,4));
            Check(c.childPoseStale == 2 && c.childPoseApplied == 1 && first == c.childPoseState.enemyChildPoseApplied[key] && anim.CurrentFrame==8,"older and equal seq cannot roll back playback");
            anim.clipTime=0; Time.unscaledTime=.1999f;
            c.HandleEnemyChildPose(PosePacket(7,"vfx",11,8));
            Check(anim.seeks == 1 && anim.CurrentFrame == 0 && c.childPoseState.enemyChildPoseApplied[key].frame == 8,"received sample is recorded but early nudge suppressed");
            Time.unscaledTime=.2f; c.HandleEnemyChildPose(PosePacket(7,"vfx",12,8));
            Check(anim.seeks == 2 && anim.CurrentFrame == 8 && c.childPoseState.enemyChildPoseNudgeAt[key] == .2f,"nudge allowed exactly at 0.2");
            c.HandleEnemyChildPose(PosePacket(7,"spark",1,0));
            Check(c.childPoseState.enemyChildPoseAppliedSeq.Count == 2 && c.childPoseStale == 2,"track-specific sequence key");
            c.HandleEnemyChildPose(PosePacket(90,"vfx",1,2));
            Check(c.childPoseDrops == 1 && c.childPoseState.enemyChildPoseAppliedSeq.Count == 2,"unknown pose actor drops, no watermark");
            c.childPoseState.enemyChildPoseAppliedSeq[key] = UInt32.MaxValue;
            c.HandleEnemyChildPose(PosePacket(7,"vfx",1,8));
            Check(c.childPoseState.enemyChildPoseAppliedSeq[key] == 1 && c.childPoseStale == 2,"wrap is compared by actual sample ordering");
            c.enemyStates[7].visible=false;
            Check(!c.ChildPoseParentVisible(7,actor) && c.ChildPoseParentVisible(7,Actor()),"only the matching parent actor can suppress a wake");
        }
        private static void PendingAndClear() {
            var c = new EtgMultiplayerPlugin { IsClient=true };
            var actor=Actor();
            Time.unscaledTime=10f; c.HandleEnemyChildAnimation(EyesPacket(11,3,6));
            var pending=c.childAnimationState.enemyChildAnimationPending[11];
            Check(pending.expiresAt == 16f && pending.record.seq==3 && pending.record.frame==6,"six-second pending copy");
            Check(!ReferenceEquals(pending.record,c.childAnimationState.enemyChildAnimationScratch),"pending does not borrow the decode scratch");
            Time.unscaledTime=11f; c.HandleEnemyChildAnimation(EyesPacket(11,2,1));
            Check(c.childAnimationState.enemyChildAnimationPending[11] == pending && pending.expiresAt == 16f && pending.record.frame == 6,"older pending update cannot overwrite or extend TTL");
            c.HandleEnemyChildAnimation(EyesPacket(12,7,3));
            Check(pending.record.id==11 && EnemyChildAnimationWire.ReadName(pending.record)=="phase","other IDs cannot overwrite the pending snapshot");
            Time.unscaledTime=16f; c.TickPendingEnemyChildAnimation(0f);
            Check(c.childAnimationState.enemyChildAnimationPending.Count == 2,"exact expiry still admissible");
            c.Put(11,actor,EnemyChildAnimationWire.CoalGuid,4); c.ApplyPendingEnemyChildAnimation(11,actor);
            long key=(long)11 << 32;
            Check(!c.childAnimationState.enemyChildAnimationPending.ContainsKey(11) && c.childAnimationState.enemyChildAnimationAppliedSeq[key]==3 && c.childAnimationApplied==1,"spawn applies pending at exact expiry");
            c.HandleEnemyChildAnimation(EyesPacket(11,2,0));
            Check(c.childAnimationStale==1 && c.childAnimationState.enemyChildAnimationApplied[key].frame==6,"older bound eyes rejected before playback");
            Time.unscaledTime=17.001f; c.ApplyPendingEnemyChildAnimation(12,actor);
            Check(c.childAnimationDrops==1 && !c.childAnimationState.enemyChildAnimationPending.ContainsKey(12) && c.childAnimationApplied==1,"spawn after expiry drops without apply");
            Time.unscaledTime=20f; c.HandleEnemyChildAnimation(EyesPacket(13,1,1));
            Time.unscaledTime=26.001f; c.TickPendingEnemyChildAnimation(0f);
            Check(c.childAnimationDrops==2 && c.childAnimationState.enemyChildAnimationPending.Count==0,"periodic pruning expires orphan");
            Time.unscaledTime=30f; c.HandleEnemyChildAnimation(EyesPacket(14,1,1));
            Time.unscaledTime=31f; c.HandleEnemyChildAnimation(EyesPacket(14,2,5));
            Check(c.childAnimationState.enemyChildAnimationPending[14].expiresAt==37f && c.childAnimationState.enemyChildAnimationPending[14].record.frame==5,"newer pending replaces and refreshes TTL");

            c.Put(42,actor,EnemyChildPoseWire.DynamiteGuid,4); c.HandleEnemyChildPose(PosePacket(42,"vfx",1,8));
            var a = c.childAnimationState; var p = c.childPoseState;
            var ap = a.enemyChildAnimationApplied; var pp = p.enemyChildPoseApplied;
            var ar = a.enemyChildAnimationScratch; var pr = p.enemyChildPoseScratch;
            var ab = a.enemyChildAnimationBatch; var pb = p.enemyChildPoseBatch;
            a.childAnimationPendingOverflow=2;
            c.ClearEnemyChildPoseState();
            Check(pp.Count==0 && p.enemyChildPoseViews.Count==0 && p.enemyChildPoseAppliedSeq.Count==0 && p.enemyChildPoseNudgeAt.Count==0,"pose reset clears four stores");
            Check(ap.Count==1 && a.enemyChildAnimationPending.Count==1 && c.childPoseApplied==1,"pose clear does not reset eyes or lifetime metrics");
            c.ResetEnemyChildAnimationState();
            Check(ap.Count==0 && a.enemyChildAnimationViews.Count==0 && a.enemyChildAnimationAppliedSeq.Count==0 && a.enemyChildAnimationNudgeAt.Count==0 && a.enemyChildAnimationPending.Count==0 && a.childAnimationPendingOverflow==0,"engine resets its original stores");
            Check(ar==a.enemyChildAnimationScratch && pr==p.enemyChildPoseScratch && ab==a.enemyChildAnimationBatch && pb==p.enemyChildPoseBatch && ap==a.enemyChildAnimationApplied && pp==p.enemyChildPoseApplied,"reset keeps original scratch and collection identities");
        }
        private static void BindAndCap() {
            var h=new EtgMultiplayerPlugin();
            AIActor a=Actor(), b=Actor(); ChildPoseView original,current;
            Check(h.BindEnemyChildPoseView(7,a,out original),"first native bind");
            Check(h.BindEnemyChildPoseView(7,a,out current) && current==original,"same live actor reuses view");
            Check(h.BindEnemyChildPoseView(7,b,out current) && current!=original && current.actor==b && current.vfx==b.transform.Find("vfx") && h.childPoseState.enemyChildPoseViews[7]==current,"reused id resolves the new actor's children");
            current.vfxAnimator=null; ChildPoseView fresh;
            Check(h.BindEnemyChildPoseView(7,b,out fresh) && fresh!=current && fresh.vfxAnimator!=null,"broken cached animator is rebound");
            var missing=new GameObject("empty").Add(new AIActor());
            Check(!h.BindEnemyChildPoseView(5,missing,out current) && !h.childPoseState.enemyChildPoseViews.ContainsKey(5),"no synthetic fallback to actor root");
            var cap=new EtgMultiplayerPlugin(); bool allBound=true;
            for (int i=0;i<512;i++) if (!cap.BindEnemyChildPoseView(i,a,out current)) allBound=false;
            Check(allBound && cap.childPoseState.enemyChildPoseViews.Count==512 && cap.childPoseState.enemyChildPoseViews.ContainsKey(511),"512th live view retained");
            Check(cap.BindEnemyChildPoseView(512,b,out current) && current.actor==b && cap.childPoseState.enemyChildPoseViews.Count==512 && !cap.childPoseState.enemyChildPoseViews.ContainsKey(512),"513th binds without caching");
            original=cap.childPoseState.enemyChildPoseViews[7];
            Check(cap.BindEnemyChildPoseView(7,b,out current) && current.actor==b && original.actor==a && cap.childPoseState.enemyChildPoseViews[7]==original,"at cap a stale slot never supplies the wrong live view, and is not overwritten");
            cap.IsClient=true; cap.TickEnemyChildPoseClient();
            Check(cap.childPoseState.enemyChildPoseViews.Count==0 && cap.childPoseState.enemyChildPoseScratchIds.Count==0,"prune clears stale IDs and reuses scratch");
        }
        public static int RunW1712() {
            checks=0; TypeIdentity(); HostSampling(); ReceiveAndNudge(); PendingAndClear(); BindAndCap();
            return checks;
        }
    }
}
'@
$fixture = $fixture.Replace('__WIRE_CONSTANTS__', ((Get-FieldSources $protocol @('Revision','Magic','DatagramBudget','EnvelopeSize','MaxInnerPayload')) -join [Environment]::NewLine))
$fixture = $fixture.Replace('__ENEMY_FIELDS__', ((Get-FieldSources (Get-TestClass $life EnemyState) @('actor','guid','floor','visible','gunPose')) -join [Environment]::NewLine))
$fixture = $fixture.Replace('__ENEMY_TABLE__', [string](Get-FieldSources $lifeType @('enemyStates')))
$fixture = $fixture.Replace('__SEQ_CHECK__', (Get-TestMethod $lifeType IsEnemySampleNewer).ToString())
$clipMethod = Get-TestMethod (Get-TestClass $replica ReplicaPlaybackFlow) IsReplicaLoopSectionStartValid
$clipHost = Get-TestClass (Read-C5Tree 'src/Presentation/EtgMultiplayerMeduziBodyAnimation.cs') EtgMultiplayerPlugin
$fixture = $fixture.Replace('__CLIP_CHECK__', (Get-TestMethod $clipHost IsReplicaLoopSectionStartValid).ToString())
$clipUnit = 'namespace EtgMultiplayer { internal sealed class ReplicaPlaybackFlow {' + $clipMethod.ToString() + '} }'
$units.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($clipUnit,$opt,'W1712.ReplicaClip.cs'))
$units.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture, $opt, 'W1712.Fixture.cs'))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in [IO.Directory]::GetFiles((Join-Path $PSHOME ref), '*.dll')) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1712Offline', $units, $refs, $options)
$stream = [IO.MemoryStream]::new()
try {
    $result = $comp.Emit($stream)
    if (-not $result.Success) {
        throw (($result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine)
    }
    $a = [Reflection.Assembly]::Load($stream.ToArray())
    $count = $a.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunW1712').Invoke($null, $null)
} finally { $stream.Dispose() }
Write-Output "PASS T3-P3-W17-12: $count runtime checks, 10 structural checks, 8 intact source units plus selected real declarations, C# 5 in memory; native game/transport not run."
