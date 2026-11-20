using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int Clamp(int value, int lower, int upper) { return Math.Max(lower, Math.Min(upper, value)); }
        public static int Abs(int value) { return Math.Abs(value); }
        public static float Clamp01(float value) { return Math.Min(1f, Math.Max(0f, value)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Quaternion
    {
        public float z;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public sealed class Transform
    {
        public Vector3 localPosition, localEulerAngles, localScale = new Vector3(1f, 1f, 1f);
        public Quaternion localRotation;
        public Transform parent;
    }
    public sealed class Renderer { public bool enabled; }
}
public sealed partial class AIActor
{
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public AIAnimator aiAnimator;
    public float FreezeAmount;
    public bool IsFrozen, IsFalling;
}
public class AnimatorBase { public tk2dSpriteAnimator spriteAnimator; }
public partial class AIAnimator : AnimatorBase
{
    public AIAnimator ChildAnimator;
    private float m_fpsScale = 1f;
    private sealed class ActionState { public float WarpClipDuration; }
    private ActionState m_currentActionState;
    public static implicit operator bool(AIAnimator value) { return value != null; }
}
public sealed class GameObject { public bool activeInHierarchy = true; }
public sealed class tk2dBaseSprite
{
    public int spriteId;
    public GameObject gameObject = new GameObject();
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
}
public sealed class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, PingPong, Once, RandomLoop, LoopFidget, LoopSection }
    public string name;
    public float fps = 10f;
    public object[] frames = new object[16];
    public WrapMode wrapMode;
    public int loopStart;
}
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip CurrentClip;
    public tk2dSpriteAnimation Library;
    public float clipTime;
    public bool enabled;
    public bool Playing = true;
    private float clipFps = 10f;
    public float ClipFps { get { return clipFps; } set { clipFps = value > 0 ? value : CurrentClip.fps; } }
    public int shownFrame, playCalls, setCalls;
    public int CurrentFrame
    {
        get
        {
            int length = CurrentClip.frames.Length;
            int phase = (int)clipTime;
            if (CurrentClip.wrapMode != tk2dSpriteAnimationClip.WrapMode.PingPong) return phase % length;
            phase %= 2 * length - 2;
            return phase < length ? phase : 2 * length - 2 - phase;
        }
    }
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps, bool skipEvents = false)
    {
        CurrentClip = clip; ClipFps = fps; Playing = true; clipTime = start * ClipFps;
        shownFrame = CurrentFrame; playCalls++;
    }
    public void SetFrame(int frame, bool events) { shownFrame = frame; setCalls++; }
    public void UpdateAnimation(float delta) { if (Playing) clipTime += delta * ClipFps; shownFrame = CurrentFrame; }
}
namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1164;
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, uint> toadieScepterAppliedSeq = new Dictionary<int, uint>();
        private ToadieScepterView boundView;
        private const byte ProtocolRevision = 255;
        private const int EnemySubPartsPendingMax = 4096, EnemySubPartsPendingSeconds = 6;
        private readonly Dictionary<long, PendingSubPart> enemySubPartsPending = new Dictionary<long, PendingSubPart>();
        private readonly Dictionary<long, uint> enemySubPartsAppliedSeq = new Dictionary<long, uint>();
        private readonly Dictionary<int, SubPartView> enemySubPartViews = new Dictionary<int, SubPartView>();
        private readonly List<EnemySubPartsWire.Record> enemySubPartsBatch = new List<EnemySubPartsWire.Record>();
        private readonly EnemySubPartsWire.Record enemySubPartsScratch = new EnemySubPartsWire.Record();
        private int enemySubPartsQueued, enemySubPartsSentRecords, enemySubPartsReceived, enemySubPartsInvalid, enemySubPartsPendingDropped, enemySubPartsStaleSeq;
        private bool IsClient;
        private byte[] packet;
        private bool BroadcastWorldPacket(byte[] data) { packet = data; return true; }
        private static bool IsEnemySampleNewer(uint incoming, uint previous) { return (int)(incoming - previous) > 0; }
        private void AcceptToadieScepterRecord(EnemySubPartsWire.Record record) { throw new InvalidOperationException(); }
        private long enemySubPartsClipMissing, enemySubPartsAnimatorEnabled, enemySubPartsSpriteMismatch;
        private long toadieSceptersDetached, toadieSceptersClipMissing, toadieSceptersApplied, enemySubPartsApplied;
        private bool BindToadieScepterView(int id, AIActor actor, out ToadieScepterView view) { view = boundView; return view != null; }
        private static int checks, failures;
        private static void Check(bool value, string name) { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
        private static tk2dSpriteAnimator Animator()
        {
            var clip = new tk2dSpriteAnimationClip { name = "loop" };
            return new tk2dSpriteAnimator { CurrentClip = clip, Library = new tk2dSpriteAnimation { clips = new[] { clip,
                new tk2dSpriteAnimationClip { name = "other" } } }, clipTime = 0f };
        }
        private static PendingSubPart Pending(ushort frame)
        {
            return new PendingSubPart { flags = EnemySubPartsWire.FlagClipPresent | EnemySubPartsWire.FlagVisible,
                clipKey = EnemySubPartsWire.Key("loop"), frame = frame, spriteId = frame, scaleX = 1000, scaleY = 1000, seq = 1u };
        }
        private void Vfx()
        {
            var view = new SubPartView { vfxAnimator = Animator(), vfxSprite = new tk2dBaseSprite(), vfx = new UnityEngine.Transform() };
            ApplyEnemySubPartVfx(view, Pending(2));
            Check(view.vfxAnimator.clipTime == 0f && view.vfxAnimator.setCalls == 0, "vfx drift two remains inside original tolerance");
            ApplyEnemySubPartVfx(view, Pending(3));
            Check(view.vfxAnimator.clipTime == 3f && view.vfxAnimator.shownFrame == 3, "vfx drift three crosses original tolerance");
            ApplyEnemySubPartVfx(view, Pending(7));
            Check(view.vfxAnimator.clipTime == 7f && view.vfxAnimator.shownFrame == 7, "vfx correction moves playback head and sprite");
            view.vfxAnimator.UpdateAnimation(0.1f);
            Check(view.vfxAnimator.CurrentFrame == 8 && view.vfxAnimator.shownFrame == 8, "vfx next Update continues from correction");
            var change = Pending(4); change.clipKey = EnemySubPartsWire.Key("other");
            ApplyEnemySubPartVfx(view, change);
            Check(view.vfxAnimator.playCalls == 1 && view.vfxAnimator.CurrentClip.name == "other" && view.vfxAnimator.CurrentFrame == 4,
                "vfx changed clip keeps existing Play start");
            Check(view.vfxAnimator.enabled && view.vfxSprite.renderer.enabled, "vfx enable and visibility retained");
            var hidden = Pending(4); hidden.clipKey = 8u; hidden.flags &= unchecked((byte)~EnemySubPartsWire.FlagVisible);
            ApplyEnemySubPartVfx(view, hidden);
            Check(!view.vfxSprite.renderer.enabled, "vfx hidden snapshot retained");
        }
        private void Scepter()
        {
            var actor = new AIActor();
            enemyStates[0] = new EnemyState { actor = actor };
            boundView = new ToadieScepterView { actor = actor, animator = Animator(), sprite = new tk2dBaseSprite(),
                scepter = new UnityEngine.Transform { parent = actor.transform } };
            Check(ApplyToadieScepterPart(0, Pending(2)) && boundView.animator.setCalls == 0, "scepter drift two retains tolerance and zero id");
            ApplyToadieScepterPart(0, Pending(3));
            Check(boundView.animator.clipTime == 3f && boundView.animator.shownFrame == 3, "scepter drift three crosses original tolerance");
            ApplyToadieScepterPart(0, Pending(7));
            Check(boundView.animator.clipTime == 7f && boundView.animator.shownFrame == 7, "scepter correction moves playback head and sprite");
            boundView.animator.UpdateAnimation(0.1f);
            Check(boundView.animator.CurrentFrame == 8 && boundView.animator.shownFrame == 8, "scepter next Update continues from correction");
            Check(toadieScepterAppliedSeq[0] == 1u && toadieSceptersApplied == 3, "scepter existing progress bookkeeping retained");
            var change = Pending(4); change.clipKey = EnemySubPartsWire.Key("other");
            ApplyToadieScepterPart(0, change);
            Check(boundView.animator.playCalls == 1 && boundView.animator.CurrentClip.name == "other" && boundView.animator.CurrentFrame == 4,
                "scepter changed clip keeps existing Play start");
            boundView.scepter.parent = new UnityEngine.Transform();
            float detachedTime = boundView.animator.clipTime;
            ApplyToadieScepterPart(0, Pending(1));
            Check(boundView.animator.clipTime == detachedTime && toadieSceptersDetached == 1 && toadieSceptersApplied == 4,
                "detached scepter remains owned by 0xCE");
        }
        private void Direction()
        {
            var view = new SubPartView { vfxAnimator = Animator(), vfxSprite = new tk2dBaseSprite(), vfx = new UnityEngine.Transform() };
            view.vfxAnimator.CurrentClip.wrapMode = tk2dSpriteAnimationClip.WrapMode.PingPong;
            view.vfxAnimator.clipTime = 20f;
            ApplyEnemySubPartVfx(view, Pending(2));
            Check(view.vfxAnimator.clipTime == 28f && view.vfxAnimator.shownFrame == 2, "vfx correction preserves existing reverse direction");
        }
        private void ScepterLoopBoundary()
        {
            var actor = new AIActor();
            enemyStates[0] = new EnemyState { actor = actor };
            boundView = new ToadieScepterView { actor = actor, animator = Animator(), sprite = new tk2dBaseSprite(),
                scepter = new UnityEngine.Transform { parent = actor.transform } };
            var animator = boundView.animator;
            animator.CurrentClip.name = "scepter_idle";
            animator.CurrentClip.frames = new object[4];
            animator.CurrentClip.fps = 6f;
            animator.ClipFps = 6f;
            animator.clipTime = 3.25f;
            var snapshot = Pending(0);
            snapshot.clipKey = EnemySubPartsWire.Key("scepter_idle");
            ApplyToadieScepterPart(0, snapshot);
            Check(animator.clipTime == 3.25f && animator.setCalls == 0,
                "Toadie four-frame scepter loop 3 to 0 preserves fractional phase");
            animator.UpdateAnimation(0.2f);
            Check(animator.CurrentFrame == 0 && animator.clipTime > 4f,
                "Toadie scepter naturally crosses its loop boundary");
            float phase = animator.clipTime;
            snapshot.frame = 3;
            ApplyToadieScepterPart(0, snapshot);
            Check(animator.clipTime == phase && animator.setCalls == 0,
                "Toadie reverse loop boundary does not rewind the playback head");
            animator.CurrentClip.wrapMode = tk2dSpriteAnimationClip.WrapMode.Once;
            animator.clipTime = 0f;
            animator.setCalls = 0;
            ApplyToadieScepterPart(0, snapshot);
            Check(animator.clipTime == 3f && animator.setCalls == 1,
                "nonlooping endpoints still exceed the existing two-frame tolerance");
        }
        private void Freeze()
        {
            IsClient = true;
            var host = new SubPartView { vfxAnimator = Animator(), vfxSprite = new tk2dBaseSprite() };
            var client = new SubPartView { vfxAnimator = Animator(), vfxSprite = new tk2dBaseSprite() };
            var clip = host.vfxAnimator.CurrentClip;
            clip.name = "bite_miss_vfx"; clip.frames = new object[12]; clip.wrapMode = tk2dSpriteAnimationClip.WrapMode.Once;
            client.vfxAnimator.Library.clips = new[] { clip };
            var actor = new AIActor { aiAnimator = new AIAnimator { spriteAnimator = Animator(), ChildAnimator = new AIAnimator { spriteAnimator = host.vfxAnimator } } };
            enemySubPartViews[0] = host;
            host.vfxAnimator.clipTime = 4f;
            foreach (float amount in new[] { 37.5f, 100f, 100f, 0f })
            {
                actor.FreezeAmount = amount; actor.IsFrozen = amount == 100f;
                if (amount == 0f) actor.Thaw(); else actor.Accumulate();
                QueueEnemySubPartRecord(0, EnemySubPartsWire.PartVfx, host, true);
                FlushEnemySubPartsBatch();
                HandleEnemySubParts(packet);
                var animator = client.vfxAnimator;
                if (host.vfxSeq == 2) animator.clipTime = 5f;
                float before = animator.clipTime;
                ApplyEnemySubPartVfx(client, enemySubPartsPending[0]);
                float expected = amount == 100f ? 0.001f : amount == 0f ? 10f : 6.25f;
                Check(host.vfxAnimator.ClipFps == expected && animator.ClipFps == expected, "wire clock seq=" + host.vfxSeq + " expected=" + expected + " actual=" + animator.ClipFps);
                if (host.vfxSeq == 2) Check(animator.CurrentFrame == 4, "freeze aligns one frame drift");
                if (host.vfxSeq == 3) Check(animator.clipTime == before, "steady freeze keeps fractional phase");
                animator.UpdateAnimation(0.12f);
                if (amount == 0f) Check(animator.CurrentFrame == 5, "thaw advances from frozen frame");
            }
            actor.FreezeAmount = 50f;
            actor.Accumulate();
            QueueEnemySubPartRecord(0, EnemySubPartsWire.PartVfx, host, true);
            FlushEnemySubPartsBatch();
            HandleEnemySubParts(packet);
            client.vfxAnimator.Playing = false;
            client.vfxAnimator.clipTime = clip.frames.Length - 1;
            ApplyEnemySubPartVfx(client, enemySubPartsPending[0]);
            client.vfxAnimator.UpdateAnimation(0.21f);
            Check(client.vfxAnimator.Playing && client.vfxAnimator.CurrentFrame == 5, "locally completed Once resumes during partial freeze");
            byte[] oldPacket = packet;
            host.vfxAnimator.Playing = false;
            client.vfxAnimator.Playing = false;
            QueueEnemySubPartRecord(0, EnemySubPartsWire.PartVfx, host, true);
            FlushEnemySubPartsBatch();
            HandleEnemySubParts(packet);
            HandleEnemySubParts(oldPacket);
            ApplyEnemySubPartVfx(client, enemySubPartsPending[0]);
            Check(!client.vfxAnimator.Playing && enemySubPartsStaleSeq == 1, "old playing sample cannot resume locally and natively finished clip");
        }
        public static int Main()
        {
            new EtgMultiplayerPlugin().Vfx(); new EtgMultiplayerPlugin().Scepter(); new EtgMultiplayerPlugin().Direction();
            new EtgMultiplayerPlugin().Freeze();
            new EtgMultiplayerPlugin().ScepterLoopBoundary();
            Console.WriteLine("SUBPART_PLAYBACK checks=" + checks + " failures=" + failures + " native=not-run window=not-used");
            return failures == 0 ? 0 : 1;
        }
    }
}
