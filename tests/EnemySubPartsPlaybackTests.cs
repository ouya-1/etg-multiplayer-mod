using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int Clamp(int value, int lower, int upper) { return Math.Max(lower, Math.Min(upper, value)); }
        public static int Abs(int value) { return Math.Abs(value); }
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
        public Vector3 localPosition, localScale = new Vector3(1f, 1f, 1f);
        public Quaternion localRotation;
        public Transform parent;
    }
    public sealed class Renderer { public bool enabled; }
}
public sealed class AIActor { public UnityEngine.Transform transform = new UnityEngine.Transform(); }
public sealed class tk2dBaseSprite
{
    public int spriteId;
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
}
public sealed class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, PingPong }
    public string name;
    public float fps = 10f;
    public object[] frames = new object[16];
    public WrapMode wrapMode;
}
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip CurrentClip;
    public tk2dSpriteAnimation Library;
    public float clipTime;
    public bool enabled;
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
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps)
    {
        CurrentClip = clip; clipTime = start * (fps > 0f ? fps : clip.fps);
        shownFrame = CurrentFrame; playCalls++;
    }
    public void SetFrame(int frame, bool events) { shownFrame = frame; setCalls++; }
    public void UpdateAnimation(float delta) { clipTime += delta * CurrentClip.fps; shownFrame = CurrentFrame; }
}
namespace EtgMultiplayer
{
    public static class EnemySubPartsWire
    {
        public const byte FlagClipPresent = 1, FlagVisible = 8;
        public static uint Key(string value) { return value == "loop" ? 7u : value == "other" ? 8u : 9u; }
        public static float DequantizePosition(short value) { return value / 16f; }
        public static float DequantizeAngle(short value) { return value / 16f; }
        public static float DequantizeScale(ushort value) { return value / 1000f; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, uint> toadieScepterAppliedSeq = new Dictionary<int, uint>();
        private ToadieScepterView boundView;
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
                clipKey = 7u, frame = frame, spriteId = frame, scaleX = 1000, scaleY = 1000, seq = 1u };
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
            var change = Pending(4); change.clipKey = 8u;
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
            var change = Pending(4); change.clipKey = 8u;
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
        public static int Main()
        {
            new EtgMultiplayerPlugin().Vfx(); new EtgMultiplayerPlugin().Scepter(); new EtgMultiplayerPlugin().Direction();
            Console.WriteLine("SUBPART_PLAYBACK checks=" + checks + " failures=" + failures + " native=not-run window=not-used");
            return failures == 0 ? 0 : 1;
        }
    }
}
