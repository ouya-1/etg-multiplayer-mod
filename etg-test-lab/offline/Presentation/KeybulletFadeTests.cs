using System;
using System.Collections.Generic;

// #371 / #949 offline narrow regression: compiles the specified real keybullet source.
// The stubs below give the members that file calls, including the native clip-progress
// getter contract; they do not reproduce Unity rendering or start/deploy the game.
namespace HarmonyLib { }

namespace UnityEngine
{
    public sealed class Shader
    {
        public string name;
        public Shader(string value) { name = value; }
        public static int PropertyToID(string property) { return 1; }
    }

    public sealed class Material
    {
        public Shader shader;
        public int Writes;
        public int ColorWrites;
        public bool ExcludeInteriorEnabled, IncludeInteriorEnabled;
        private readonly Dictionary<string, float> values = new Dictionary<string, float>();
        public void SetColor(string property, Color value) { Writes++; ColorWrites++; }
        public void EnableKeyword(string keyword) { if (keyword == "EXCLUDE_INTERIOR") ExcludeInteriorEnabled = true; if (keyword == "INCLUDE_INTERIOR") IncludeInteriorEnabled = true; }
        public void DisableKeyword(string keyword) { if (keyword == "EXCLUDE_INTERIOR") ExcludeInteriorEnabled = false; if (keyword == "INCLUDE_INTERIOR") IncludeInteriorEnabled = false; }
        public bool IsKeywordEnabled(string keyword) { return keyword == "EXCLUDE_INTERIOR" ? ExcludeInteriorEnabled : IncludeInteriorEnabled; }
        public bool HasProperty(string property) { return true; }
        public void SetFloat(string property, float value) { Writes++; values[property] = value; }
        public void SetFloat(int property, float value) { Writes++; values[property.ToString()] = value; }
        public float GetFloat(string property) { float value; return values.TryGetValue(property, out value) ? value : 0f; }
    }

    public sealed class Renderer
    {
        private Material currentMaterial;
        public int MaterialReads;
        public bool RejectMaterialRead;
        public Material material
        {
            get
            {
                MaterialReads++;
                if (RejectMaterialRead) throw new InvalidOperationException("unexpected material getter");
                return currentMaterial;
            }
            set { currentMaterial = value; }
        }
        public Material sharedMaterial;
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float alpha) { r = g = b = 1f; a = alpha; }
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
    }

    public static class Mathf
    {
        public static float Clamp01(float value) { return value < 0f ? 0f : value > 1f ? 1f : value; }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * Clamp01(t); }
        public static float Abs(float value) { return value < 0f ? -value : value; }
        public static float Min(float left, float right) { return left < right ? left : right; }
        public static int RoundToInt(float value) { return (int)Math.Round(value, MidpointRounding.AwayFromZero); }
    }

    public static class Time { public static float unscaledDeltaTime, unscaledTime; public static int frameCount; }

    public sealed class GameObject
    {
        public tk2dSprite Sprite;
        public object Component;
        public T GetComponent<T>() where T : class { return Sprite as T ?? Component as T; }
    }

    public static class ShaderCache
    {
        public static bool Fail;
        public static Shader Acquire(string name) { return Fail ? null : new Shader(name); }
    }
}

public class tk2dBaseSprite
{
    public UnityEngine.Renderer renderer;
    private UnityEngine.Color currentColor = new UnityEngine.Color(1f);
    public int ColorWrites;
    public UnityEngine.Color color
    {
        get { return currentColor; }
        set { currentColor = value; ColorWrites++; }
    }
    public bool usesOverrideMaterial;
    public bool hasOutline;
    public float HeightOffGround;
    public int DepthUpdates;
    public void UpdateZDepth() { DepthUpdates++; }
}

public sealed class tk2dSprite : tk2dBaseSprite { }

public sealed class tk2dSpriteAnimationFrame { }

public sealed class tk2dSpriteAnimationClip
{
    public tk2dSpriteAnimationFrame[] frames;
    public float fps;
}

public sealed class tk2dSpriteAnimator
{
    public bool enabled = true;
    public tk2dSpriteAnimationClip CurrentClip;
    public float clipTime;
    public float ClipFps = -1f;
    // Native tk2d getter: clipTime is frame time; the effective fps converts it to seconds.
    public float ClipTimeSeconds { get { return !(ClipFps > 0f) ? clipTime / CurrentClip.fps : clipTime / ClipFps; } }
}

public sealed class AIAnimator
{
    public bool enabled;
    public tk2dSpriteAnimator spriteAnimator;
    public float CurrentClipLength { get { return (float)spriteAnimator.CurrentClip.frames.Length / spriteAnimator.CurrentClip.fps; } }
    // Native AIAnimator getter does not consult enabled or advance the root playback head.
    public float CurrentClipProgress { get { return UnityEngine.Mathf.Clamp01(spriteAnimator.ClipTimeSeconds / CurrentClipLength); } }
}

public sealed partial class AIActor
{
    private readonly int id;
    public AIActor(int instanceId) { id = instanceId; }
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public int GuidReads;
    public string EnemyGuidValue = "fixture-keybullet";
    public string EnemyGuid { get { GuidReads++; return EnemyGuidValue; } }
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public AIAnimator aiAnimator;
    public UnityEngine.GameObject ShadowObject;
    public bool IsBlackPhantom;
    public bool procedurallyOutlined;
    public UnityEngine.Renderer renderer { get { return sprite == null ? null : sprite.renderer; } }
    public int InstanceIdReads;
    public int GetInstanceID() { InstanceIdReads++; return id; }
    public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    public void SetOutlines(bool value) { if (sprite != null && procedurallyOutlined) sprite.hasOutline = value; }
}

public static class SpriteOutlineManager
{
    public static bool HasOutline(tk2dBaseSprite sprite) { return sprite != null && sprite.hasOutline; }
    public static UnityEngine.Material GetOutlineMaterial(tk2dBaseSprite sprite)
    { return sprite == null || !sprite.hasOutline || sprite.renderer == null ? null : sprite.renderer.sharedMaterial; }
}

public sealed class EnemyState
{
    public AIActor actor;
    public string guid;
    public bool displacerImage;
    public byte wizardSpinPhase;
    public bool wizardSpinCharmed;
#if ENEMY_FORM_RECEIVER
    public AIActor formActor;
    public byte formAdapter;
    public object formSource;
#endif
}

#if !ENEMY_FORM_RECEIVER
public static class EnemyFormWire { public const byte AdapterKeybullet = 6; }
#endif

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void TrackClientGunjurerSpin(int id, EnemyState state) { }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<string> logs = new List<string>();
#if !ENEMY_FORM_RECEIVER
        private int enemyFormLogLines;
#endif

        private void LogBoth(string text) { logs.Add(text); }

        private static int checks;
        private static int failures;

        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }

        private static AIActor Actor(int id, string shaderName, float height)
        {
            UnityEngine.Shader shader = new UnityEngine.Shader(shaderName);
            UnityEngine.Material material = new UnityEngine.Material();
            material.shader = shader;
            UnityEngine.Material shared = new UnityEngine.Material();
            shared.shader = shader;
            tk2dBaseSprite sprite = new tk2dBaseSprite();
            sprite.renderer = new UnityEngine.Renderer();
            sprite.renderer.material = material;
            sprite.renderer.sharedMaterial = shared;
            sprite.color = new UnityEngine.Color(1f);
            sprite.HeightOffGround = height;
            AIActor actor = new AIActor(id);
            actor.sprite = sprite;
            actor.spriteAnimator = new tk2dSpriteAnimator();
            actor.spriteAnimator.CurrentClip = new tk2dSpriteAnimationClip();
            actor.spriteAnimator.CurrentClip.frames = new tk2dSpriteAnimationFrame[20];
            actor.spriteAnimator.CurrentClip.fps = 10f;
            actor.aiAnimator = new AIAnimator();
            actor.aiAnimator.spriteAnimator = actor.spriteAnimator;
            actor.ShadowObject = new UnityEngine.GameObject();
            actor.ShadowObject.Sprite = new tk2dSprite();
            return actor;
        }

        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL: " + label); }
        }

        private void Reset()
        {
            enemyStates.Clear();
            ClearKeybulletFades();
            UnityEngine.Time.unscaledDeltaTime = 0f;
            UnityEngine.ShaderCache.Fail = false;
        }

        private void Register(AIActor actor)
        {
            EnemyState state = new EnemyState();
            state.actor = actor;
            state.guid = actor.EnemyGuid;
            enemyStates[actor.GetInstanceID()] = state;
        }

        private void Run(string name, Action body)
        {
            try { body(); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL: " + name + " threw " + error.GetType().Name + ": " + error.Message); }
        }

        private void CaseColorValueCopy()
        {
            tk2dBaseSprite sprite = new tk2dBaseSprite();
            sprite.color = new UnityEngine.Color(1f);
            int writes = sprite.ColorWrites;
            UnityEngine.Color copy = sprite.color;
            copy.a = 0.75f;
            Check(Near(sprite.color.a, 1f), "color local copy leaves sprite unchanged before assignment");
            Check(sprite.ColorWrites == writes, "color local copy does not call sprite setter");
            sprite.color = copy;
            Check(Near(sprite.color.a, 0.75f), "color assignment updates sprite value");
            Check(sprite.ColorWrites == writes + 1, "color assignment crosses the sprite setter boundary");
        }

        private void CaseNormalEnterAndTicks()
        {
            Reset();
            AIActor actor = Actor(1, "Brave/LitCutoutUber", 0.3f);
            Register(actor);
            UnityEngine.Material material = actor.sprite.renderer.material;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            actor.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(material.shader.name == KeybulletBlendShader, "normal enter switches to blend shader");
            Check(material.Writes > 0, "normal enter writes vertex color");
            Check(actor.sprite.usesOverrideMaterial, "normal enter takes override material");
            Check(Near(actor.sprite.HeightOffGround, 1f), "normal enter raises height to 1");
            Check(Near(actor.sprite.color.a, 0.75f), "normal enter applies first fade step");
            KeybulletFade fade = keybulletFades[actor.GetInstanceID()];
            Check(fade.applied, "normal enter records applied fade");
            UnityEngine.Time.unscaledDeltaTime = 0.25f;
            actor.spriteAnimator.clipTime = 15f;
            TickKeybulletFades();
            Check(Near(actor.sprite.color.a, 0.375f), "continuous tick follows advanced root clip phase");
            Check(Near(actor.aiAnimator.CurrentClipProgress, 0.75f) && Near(actor.spriteAnimator.clipTime, 15f), "continuous tick reads phase without advancing playback");
            Check(fade.misses == 0, "live tick resets misses");
            Check(material.shader.name == KeybulletBlendShader, "continuous tick keeps blend shader");
        }

        private void CaseFreshPhantom()
        {
            Reset();
            AIActor actor = Actor(2, "Brave/LitCutoutUberPhantom", 0.3f);
            actor.IsBlackPhantom = true;
            actor.sprite.usesOverrideMaterial = true;
            actor.sprite.color = new UnityEngine.Color(0.5f);
            Register(actor);
            UnityEngine.Material material = actor.sprite.renderer.material;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            actor.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(material.shader.name == "Brave/LitCutoutUberPhantom", "fresh phantom keeps its shader");
            Check(material.Writes == 0, "fresh phantom never writes vertex color");
            Check(Near(actor.sprite.color.a, 0.5f), "fresh phantom keeps its alpha");
            Check(Near(actor.sprite.HeightOffGround, 1f), "fresh phantom still raises height to 1");
            KeybulletFade fade = keybulletFades[actor.GetInstanceID()];
            Check(!fade.applied, "fresh phantom takes no normal fade state");
            Check(Near(actor.spriteAnimator.clipTime, 10f), "fresh phantom does not advance root playback");
            for (int frame = 0; frame < 4; frame++)
            {
                UnityEngine.Time.unscaledDeltaTime = 0.5f;
                TickKeybulletFades();
            }
            Check(material.shader.name == "Brave/LitCutoutUberPhantom", "phantom shader survives multiple frames");
            Check(material.Writes == 0, "phantom never writes vertex color across frames");
            Check(Near(actor.sprite.color.a, 0.5f), "phantom alpha stays fixed across frames");
            Check(Near(actor.spriteAnimator.clipTime, 10f), "phantom does not advance root playback across frames");
            Check(Near(actor.sprite.HeightOffGround, 1f), "phantom height stays raised across frames");
        }

        private void CasePhantomAfterNormalFade()
        {
            Reset();
            AIActor actor = Actor(3, "Brave/LitCutoutUber", 0.3f);
            Register(actor);
            UnityEngine.Material material = actor.sprite.renderer.material;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            actor.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(Near(actor.sprite.color.a, 0.75f), "normal fade started before phantom");
            UnityEngine.Shader phantom = new UnityEngine.Shader("Brave/LitCutoutUberPhantom");
            material.shader = phantom;
            UnityEngine.Material phantomShared = new UnityEngine.Material();
            phantomShared.shader = phantom;
            actor.sprite.renderer.sharedMaterial = phantomShared;
            actor.IsBlackPhantom = true;
            int writesBefore = material.Writes;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            actor.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            KeybulletFade fade = keybulletFades[actor.GetInstanceID()];
            Check(material.shader == phantom, "phantom after fade keeps phantom shader");
            Check(actor.sprite.renderer.sharedMaterial == phantomShared, "phantom after fade keeps phantom shared material");
            Check(Near(actor.sprite.color.a, 1f), "phantom after fade restores only the branch alpha");
            Check(!fade.applied, "phantom after fade clears applied");
            Check(Near(actor.spriteAnimator.clipTime, 10f), "phantom after fade leaves root playback unchanged");
            Check(fade.originalShader == null && fade.originalMaterial == null, "phantom after fade drops stale restore targets");
            Check(material.Writes == writesBefore, "phantom after fade writes no material values");
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            TickKeybulletFades();
            Check(material.shader == phantom, "phantom after fade keeps shader on tick");
            Check(Near(actor.sprite.color.a, 1f), "phantom after fade does not advance alpha");
            Check(Near(actor.spriteAnimator.clipTime, 10f), "phantom after fade tick does not advance root playback");
            Check(Near(actor.sprite.HeightOffGround, 1f), "phantom after fade still raises height");
        }

        private void CasePhantomAllStateEntry()
        {
            Reset();
            AIActor actor = Actor(11, "NormalShader", 0.3f);
            Register(actor);
            UnityEngine.Material material = actor.sprite.renderer.material;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            actor.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            UnityEngine.Shader phantom = new UnityEngine.Shader("PhantomShader");
            UnityEngine.Material shared = new UnityEngine.Material();
            shared.shader = phantom;
            material.shader = phantom;
            actor.sprite.renderer.sharedMaterial = shared;
            actor.sprite.usesOverrideMaterial = true;
            actor.IsBlackPhantom = true;
            int reads = actor.sprite.renderer.MaterialReads;
            actor.sprite.renderer.RejectMaterialRead = true;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(material.shader == phantom, "phantom retreat never restores stale normal shader");
            Check(actor.sprite.renderer.sharedMaterial == shared, "phantom retreat never restores stale shared material");
            Check(actor.sprite.usesOverrideMaterial, "phantom retreat keeps its override flag");
            Check(Near(actor.sprite.HeightOffGround, 0.3f), "phantom retreat restores captured height");
            Check(!keybulletFades[11].applied && keybulletFades[11].originalShader == null && keybulletFades[11].originalMaterial == null, "phantom retreat clears normal fade state and restore targets");
            Check(actor.sprite.renderer.MaterialReads == reads, "phantom retreat avoids material getter");
        }

        private void CasePhantomExternalAlpha()
        {
            Reset();
            AIActor actor = Actor(12, "NormalShader", 0.3f);
            Register(actor);
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            actor.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            actor.IsBlackPhantom = true;
            actor.sprite.color = new UnityEngine.Color(0.5f);
            int writes = actor.sprite.ColorWrites;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(Near(actor.sprite.color.a, 0.5f), "phantom transition preserves externally changed alpha");
            Check(actor.sprite.ColorWrites == writes, "phantom transition does not overwrite a newer color value");
            Check(!keybulletFades[12].applied, "phantom external alpha clears applied state");
            Check(keybulletFades[12].originalShader == null && keybulletFades[12].originalMaterial == null, "phantom external alpha drops stale restore targets");
        }

        private void CaseFreshPhantomGetterAndRetreat()
        {
            Reset();
            AIActor actor = Actor(13, "PhantomShader", 0.3f);
            actor.IsBlackPhantom = true;
            actor.sprite.renderer.RejectMaterialRead = true;
            Register(actor);
            int reads = actor.sprite.renderer.MaterialReads;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(actor.sprite.renderer.MaterialReads == reads, "fresh phantom avoids material getter");
            Check(Near(actor.sprite.HeightOffGround, 1f), "fresh phantom without material getter still raises height");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(actor.sprite.renderer.MaterialReads == reads, "fresh phantom nonstate3 avoids material getter");
            Check(Near(actor.sprite.HeightOffGround, 0.3f), "fresh phantom nonstate3 restores height");
            enemyStates.Remove(13);
            TickKeybulletFades();
            TickKeybulletFades();
            Check(!keybulletFades.ContainsKey(13), "fresh phantom unapplied record still recycles after two misses");
        }

        private void CaseNormalRetreat()
        {
            Reset();
            AIActor actor = Actor(4, "NormalShader", 0.3f);
            Register(actor);
            UnityEngine.Material material = actor.sprite.renderer.material;
            UnityEngine.Material shared = actor.sprite.renderer.sharedMaterial;
            UnityEngine.Shader original = material.shader;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            actor.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(material.shader != original, "retreat case entered fade");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(material.shader == original, "normal retreat restores original shader");
            Check(actor.sprite.renderer.sharedMaterial == shared, "normal retreat restores shared material");
            Check(!actor.sprite.usesOverrideMaterial, "normal retreat restores override flag");
            Check(Near(actor.sprite.color.a, 1f), "normal retreat restores alpha");
            Check(Near(actor.sprite.HeightOffGround, 0.3f), "normal retreat restores captured height");
            Check(keybulletFades[actor.GetInstanceID()].originalShader == null && keybulletFades[actor.GetInstanceID()].originalMaterial == null, "normal retreat clears restore targets");
            Check(!keybulletFades[actor.GetInstanceID()].applied, "normal retreat clears applied");
        }

        private void CaseReplacementActorSameId()
        {
            Reset();
            AIActor first = Actor(5, "FirstShader", 0.3f);
            Register(first);
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            first.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(first, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(ReferenceEquals(keybulletFades[5].actor, first), "first actor owns the record");
            AIActor second = Actor(5, "SecondShader", 0.3f);
            Register(second);
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            second.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(second, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(ReferenceEquals(keybulletFades[5].actor, second), "same instance id rebinds to the new actor");
            Check(Near(second.sprite.color.a, 0.75f), "replacement actor starts its own fade");
            float firstAlpha = first.sprite.color.a;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            second.spriteAnimator.clipTime = 20f;
            TickKeybulletFades();
            Check(Near(second.sprite.color.a, 0f), "replacement actor keeps fading");
            Check(Near(first.sprite.color.a, firstAlpha), "replacement leaves the old actor alone");
        }

        private void CaseNonDisappearingRecycle()
        {
            Reset();
            AIActor actor = Actor(6, "IdleShader", 0.3f);
            Register(actor);
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            int reads = actor.sprite.renderer.MaterialReads;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(!keybulletFades.ContainsKey(6), "non-disappearing without prior fade creates no tracking record");
            Check(actor.sprite.renderer.MaterialReads == reads, "non-disappearing without prior fade avoids material getter");
            Check(Near(actor.sprite.color.a, 1f), "non-disappearing leaves alpha alone");
            Check(Near(actor.sprite.HeightOffGround, 0.3f), "non-disappearing leaves height alone");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(keybulletFades.ContainsKey(6) && !keybulletFades[6].applied, "previously faded actor retains its inactive record");
            enemyStates.Remove(6);
            TickKeybulletFades();
            Check(keybulletFades.ContainsKey(6) && keybulletFades[6].misses == 1, "one miss keeps the record");
            TickKeybulletFades();
            Check(!keybulletFades.ContainsKey(6), "two misses recycle the record");
        }

        private void CaseUnrelatedForms()
        {
            Reset();
            for (byte adapter = 1; adapter < EnemyFormWire.AdapterKeybullet; adapter++)
            {
                AIActor actor = Actor(100 + adapter, "UnrelatedShader", 0.3f);
                Register(actor);
                int reads = actor.sprite.renderer.MaterialReads;
                for (byte state = 0; state < 4; state++) ApplyKeybulletFade(actor, adapter, state);
                Check(!keybulletFades.ContainsKey(100 + adapter), "unrelated adapter creates no fade record: " + adapter);
                Check(actor.sprite.renderer.MaterialReads == reads, "unrelated adapter avoids material getter: " + adapter);
                int instanceReads = actor.InstanceIdReads;
                TickKeybulletFades();
                Check(actor.InstanceIdReads == instanceReads, "unrelated room avoids per-frame actor scan: " + adapter);
            }
        }

        private void CaseUnrelatedFormRestoresExistingFade()
        {
            Reset();
            AIActor actor = Actor(19, "OriginalShader", 0.3f);
            Register(actor);
            actor.spriteAnimator.clipTime = 15f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            ApplyKeybulletFade(actor, 5, 0);
            Check(actor.sprite.renderer.material.shader.name == "OriginalShader", "adapter change restores prior fade shader");
            Check(Near(actor.sprite.color.a, 1f) && Near(actor.ShadowObject.Sprite.color.a, 1f), "adapter change restores body and shadow alpha");
            Check(Near(actor.sprite.HeightOffGround, 0.3f), "adapter change restores prior height");
            Check(!keybulletFades[19].applied, "adapter change ends prior fade");
            AIActor replacement = Actor(19, "ReplacementShader", 0.6f);
            Register(replacement);
            int reads = replacement.sprite.renderer.MaterialReads;
            ApplyKeybulletFade(replacement, 5, 0);
            Check(replacement.sprite.renderer.MaterialReads == reads, "unrelated replacement avoids material getter");
            Check(Near(replacement.sprite.HeightOffGround, 0.6f), "unrelated replacement does not inherit old height");
            TickKeybulletFades();
            TickKeybulletFades();
            Check(!keybulletFades.ContainsKey(19), "unrelated replacement does not retain old actor fade record");
        }

        private void CaseMissingShapes()
        {
            Reset();
            ApplyKeybulletFade(null, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(true, "null actor does not throw");
            AIActor noSprite = new AIActor(7);
            Register(noSprite);
            ApplyKeybulletFade(noSprite, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(!keybulletFades.ContainsKey(7), "missing sprite creates no record");
            AIActor noRenderer = new AIActor(8);
            noRenderer.sprite = new tk2dBaseSprite();
            Register(noRenderer);
            ApplyKeybulletFade(noRenderer, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(!keybulletFades.ContainsKey(8), "missing renderer creates no record");
            TickKeybulletFades();
            AIActor actor = Actor(9, "LiveShader", 0.3f);
            Register(actor);
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            actor.spriteAnimator.clipTime = 10f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            actor.sprite = null;
            TickKeybulletFades();
            Check(keybulletFades.ContainsKey(9), "applied record survives a missing sprite on tick");
            UnityEngine.ShaderCache.Fail = true;
            AIActor failing = Actor(10, "NullShader", 0.3f);
            Register(failing);
            ApplyKeybulletFade(failing, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(Near(failing.sprite.HeightOffGround, 1f), "null blend shader still raises height");
            Check(failing.sprite.renderer.material.shader.name == "NullShader", "null blend shader leaves material");
            UnityEngine.ShaderCache.Fail = false;
        }

        private void CaseNativeClipProgressContract()
        {
            Reset();
            AIActor actor = Actor(14, "NormalShader", 0.3f);
            actor.spriteAnimator.clipTime = 15f;
            Check(actor.spriteAnimator.enabled && !actor.aiAnimator.enabled, "root animator enabled while AIAnimator disabled");
            Check(Near(actor.aiAnimator.CurrentClipLength, 2f), "native clip length derives from frame count and asset fps");
            Check(Near(actor.spriteAnimator.ClipTimeSeconds, 1.5f), "native root clip time converts frames to seconds");
            Check(Near(actor.aiAnimator.CurrentClipProgress, 0.75f), "disabled AIAnimator getter reads the root playback head");
            actor.spriteAnimator.ClipFps = 20f;
            Check(Near(actor.aiAnimator.CurrentClipProgress, 0.375f), "native getter retains effective ClipFps and asset-fps length contract");
            actor.spriteAnimator.clipTime = 80f;
            Check(Near(actor.aiAnimator.CurrentClipProgress, 1f), "native progress clamps after clip end");
            Check(Near(UnityEngine.Mathf.Lerp(1.5f, 0f, -1f), 1.5f) && Near(UnityEngine.Mathf.Lerp(1.5f, 0f, 2f), 0f), "Unity Lerp clamps its input phase");
        }

        private void CaseLatePhaseAndRepeatedApply()
        {
            Reset();
            AIActor actor = Actor(15, "NormalShader", 0.3f);
            Register(actor);
            actor.spriteAnimator.clipTime = 15f;
            UnityEngine.Time.unscaledDeltaTime = 0.01f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(Near(actor.sprite.color.a, 0.375f), "late state3 immediately uses existing 75 percent root phase");
            Check(Near(actor.ShadowObject.Sprite.color.a, 0.375f), "late state3 shadow immediately matches body phase");
            float firstAlpha = actor.sprite.color.a;
            float firstShadowAlpha = actor.ShadowObject.Sprite.color.a;
            UnityEngine.Time.unscaledDeltaTime = 0.25f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(Near(actor.sprite.color.a, firstAlpha), "two Apply calls at unchanged clip phase do not advance body fade");
            Check(Near(actor.ShadowObject.Sprite.color.a, firstShadowAlpha), "two Apply calls at unchanged clip phase do not advance shadow fade");
            TickKeybulletFades();
            Check(Near(actor.sprite.color.a, 0.375f) && Near(actor.ShadowObject.Sprite.color.a, 0.375f), "receive plus tick at unchanged phase is idempotent");
            Check(Near(actor.spriteAnimator.clipTime, 15f), "Apply and tick never write root playback head");
            actor.spriteAnimator.clipTime = 20f;
            UnityEngine.Time.unscaledDeltaTime = 0f;
            TickKeybulletFades();
            Check(Near(actor.sprite.color.a, 0f) && Near(actor.ShadowObject.Sprite.color.a, 0f), "root clip end fades body and shadow without delta time");
            Check(enemyStates.ContainsKey(15), "fade end does not erase authority-owned actor");
        }

        private void CaseShadowRestoreAndExternalAlpha()
        {
            Reset();
            AIActor actor = Actor(16, "NormalShader", 0.3f);
            Register(actor);
            actor.sprite.color = new UnityEngine.Color(0.85f);
            actor.ShadowObject.Sprite.color = new UnityEngine.Color(0.35f);
            actor.spriteAnimator.clipTime = 15f;
            UnityEngine.Time.unscaledDeltaTime = 0.75f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(Near(actor.sprite.color.a, 0.375f) && Near(actor.ShadowObject.Sprite.color.a, 0.375f), "fade curve applies same alpha to body and shadow");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(Near(actor.sprite.color.a, 0.85f), "normal retreat restores captured body alpha");
            Check(Near(actor.ShadowObject.Sprite.color.a, 0.35f), "normal retreat restores independent original shadow alpha");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            actor.ShadowObject.Sprite.color = new UnityEngine.Color(0.2f);
            int writes = actor.ShadowObject.Sprite.ColorWrites;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(Near(actor.ShadowObject.Sprite.color.a, 0.2f), "normal retreat preserves externally changed shadow alpha");
            Check(actor.ShadowObject.Sprite.ColorWrites == writes, "normal retreat does not overwrite newer shadow color");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            actor.IsBlackPhantom = true;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(Near(actor.sprite.color.a, 0.85f), "blackening restores branch-owned body alpha");
            Check(Near(actor.ShadowObject.Sprite.color.a, 0.2f), "blackening restores latest captured shadow alpha independently");
            actor.IsBlackPhantom = false;
            actor.ShadowObject.Sprite.color = new UnityEngine.Color(0.4f);
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            actor.IsBlackPhantom = true;
            actor.ShadowObject.Sprite.color = new UnityEngine.Color(0.15f);
            writes = actor.ShadowObject.Sprite.ColorWrites;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(Near(actor.ShadowObject.Sprite.color.a, 0.15f), "blackening retreat preserves external shadow alpha");
            Check(actor.ShadowObject.Sprite.ColorWrites == writes, "blackening retreat does not overwrite newer shadow color");
        }

        private void CaseShadowWithoutBodyWrite()
        {
            Reset();
            AIActor actor = Actor(17, "NormalShader", 0.3f);
            Register(actor);
            actor.spriteAnimator.clipTime = 10f;
            actor.sprite.color = new UnityEngine.Color(0.75f);
            actor.ShadowObject.Sprite.color = new UnityEngine.Color(0.2f);
            int bodyWrites = actor.sprite.ColorWrites;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(actor.sprite.ColorWrites == bodyWrites, "matching body alpha keeps existing write threshold");
            Check(Near(actor.ShadowObject.Sprite.color.a, 0.75f), "shadow still fades when body already matches alpha");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(Near(actor.ShadowObject.Sprite.color.a, 0.2f), "shadow-only write restores its own original alpha");
            actor.ShadowObject = null;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(keybulletFades[17].applied && Near(actor.sprite.color.a, 0.75f), "no ShadowObject still applies body fade");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            actor.ShadowObject = new UnityEngine.GameObject();
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(keybulletFades[17].applied && Near(actor.sprite.color.a, 0.75f), "ShadowObject without sprite still applies body fade");
        }

        private void CaseShadowReplacement()
        {
            Reset();
            AIActor actor = Actor(18, "NormalShader", 0.3f);
            Register(actor);
            actor.ShadowObject.Sprite.color = new UnityEngine.Color(0.6f);
            actor.spriteAnimator.clipTime = 15f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            tk2dSprite first = actor.ShadowObject.Sprite;
            Check(Near(first.color.a, 0.375f), "first shadow follows initial clip phase");
            UnityEngine.GameObject replacement = new UnityEngine.GameObject();
            replacement.Sprite = new tk2dSprite();
            replacement.Sprite.color = new UnityEngine.Color(0.4f);
            actor.ShadowObject = replacement;
            actor.spriteAnimator.clipTime = 20f;
            TickKeybulletFades();
            Check(Near(first.color.a, 0.6f), "replaced shadow stops receiving fade and restores own alpha");
            Check(Near(replacement.Sprite.color.a, 0f), "replacement shadow uses the current clip phase immediately");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(Near(replacement.Sprite.color.a, 0.4f), "retreat restores the replacement shadow original alpha");
        }

        public static int Main()
        {
            EtgMultiplayerPlugin tests = new EtgMultiplayerPlugin();
            tests.Run("color value copy", tests.CaseColorValueCopy);
            tests.Run("normal enter and ticks", tests.CaseNormalEnterAndTicks);
            tests.Run("fresh phantom", tests.CaseFreshPhantom);
            tests.Run("phantom after normal fade", tests.CasePhantomAfterNormalFade);
            tests.Run("phantom all state entry", tests.CasePhantomAllStateEntry);
            tests.Run("phantom external alpha", tests.CasePhantomExternalAlpha);
            tests.Run("fresh phantom getter and retreat", tests.CaseFreshPhantomGetterAndRetreat);
            tests.Run("normal retreat", tests.CaseNormalRetreat);
            tests.Run("replacement actor same id", tests.CaseReplacementActorSameId);
            tests.Run("non-disappearing recycle", tests.CaseNonDisappearingRecycle);
            tests.Run("unrelated forms", tests.CaseUnrelatedForms);
            tests.Run("unrelated form restores existing fade", tests.CaseUnrelatedFormRestoresExistingFade);
            tests.Run("missing shapes", tests.CaseMissingShapes);
            tests.Run("native clip progress contract", tests.CaseNativeClipProgressContract);
            tests.Run("late phase and repeated Apply", tests.CaseLatePhaseAndRepeatedApply);
            tests.Run("shadow restore and external alpha", tests.CaseShadowRestoreAndExternalAlpha);
            tests.Run("shadow without body write", tests.CaseShadowWithoutBodyWrite);
            tests.Run("shadow replacement", tests.CaseShadowReplacement);
            Console.WriteLine("Keybullet fade: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
