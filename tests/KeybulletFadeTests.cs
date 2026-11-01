using System;
using System.Collections.Generic;

// #371 offline narrow regression: compiles the real src/EtgMultiplayerEnemyFormKeybullet.cs.
// The stubs below give only the minimal shape of the members that file calls; they do not
// reproduce Unity rendering, and this harness never starts the game or deploys anything.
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
        private readonly Dictionary<string, float> values = new Dictionary<string, float>();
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
        public float a;
        public Color(float alpha) { a = alpha; }
    }

    public static class Mathf
    {
        public static float Clamp01(float value) { return value < 0f ? 0f : value > 1f ? 1f : value; }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        public static float Abs(float value) { return value < 0f ? -value : value; }
    }

    public static class Time { public static float unscaledDeltaTime; }

    public static class ShaderCache
    {
        public static bool Fail;
        public static Shader Acquire(string name) { return Fail ? null : new Shader(name); }
    }
}

public sealed class tk2dBaseSprite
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
    public float HeightOffGround;
    public int DepthUpdates;
    public void UpdateZDepth() { DepthUpdates++; }
}

public sealed class AIActor
{
    private readonly int id;
    public AIActor(int instanceId) { id = instanceId; }
    public tk2dBaseSprite sprite;
    public bool IsBlackPhantom;
    public int GetInstanceID() { return id; }
}

public sealed class EnemyState { public AIActor actor; }

public static class EnemyFormWire { public const byte AdapterKeybullet = 6; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<string> logs = new List<string>();
        private int enemyFormLogLines;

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
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(material.shader.name == KeybulletBlendShader, "normal enter switches to blend shader");
            Check(material.Writes > 0, "normal enter writes vertex color");
            Check(actor.sprite.usesOverrideMaterial, "normal enter takes override material");
            Check(Near(actor.sprite.HeightOffGround, 1f), "normal enter raises height to 1");
            Check(Near(actor.sprite.color.a, 0.75f), "normal enter applies first fade step");
            KeybulletFade fade = keybulletFades[actor.GetInstanceID()];
            Check(fade.applied, "normal enter records applied fade");
            UnityEngine.Time.unscaledDeltaTime = 0.25f;
            TickKeybulletFades();
            Check(Near(actor.sprite.color.a, 0.375f), "continuous tick advances alpha");
            Check(Near(fade.elapsed, 0.75f), "continuous tick accumulates elapsed");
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
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(material.shader.name == "Brave/LitCutoutUberPhantom", "fresh phantom keeps its shader");
            Check(material.Writes == 0, "fresh phantom never writes vertex color");
            Check(Near(actor.sprite.color.a, 0.5f), "fresh phantom keeps its alpha");
            Check(Near(actor.sprite.HeightOffGround, 1f), "fresh phantom still raises height to 1");
            KeybulletFade fade = keybulletFades[actor.GetInstanceID()];
            Check(!fade.applied, "fresh phantom takes no normal fade state");
            Check(Near(fade.elapsed, 0f), "fresh phantom keeps elapsed at zero");
            for (int frame = 0; frame < 4; frame++)
            {
                UnityEngine.Time.unscaledDeltaTime = 0.5f;
                TickKeybulletFades();
            }
            Check(material.shader.name == "Brave/LitCutoutUberPhantom", "phantom shader survives multiple frames");
            Check(material.Writes == 0, "phantom never writes vertex color across frames");
            Check(Near(actor.sprite.color.a, 0.5f), "phantom alpha stays fixed across frames");
            Check(Near(keybulletFades[actor.GetInstanceID()].elapsed, 0f), "phantom never accumulates elapsed");
            Check(Near(actor.sprite.HeightOffGround, 1f), "phantom height stays raised across frames");
        }

        private void CasePhantomAfterNormalFade()
        {
            Reset();
            AIActor actor = Actor(3, "Brave/LitCutoutUber", 0.3f);
            Register(actor);
            UnityEngine.Material material = actor.sprite.renderer.material;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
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
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            KeybulletFade fade = keybulletFades[actor.GetInstanceID()];
            Check(material.shader == phantom, "phantom after fade keeps phantom shader");
            Check(actor.sprite.renderer.sharedMaterial == phantomShared, "phantom after fade keeps phantom shared material");
            Check(Near(actor.sprite.color.a, 1f), "phantom after fade restores only the branch alpha");
            Check(!fade.applied, "phantom after fade clears applied");
            Check(Near(fade.elapsed, 0f), "phantom after fade clears elapsed");
            Check(fade.originalShader == null && fade.originalMaterial == null, "phantom after fade drops stale restore targets");
            Check(material.Writes == writesBefore, "phantom after fade writes no material values");
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            TickKeybulletFades();
            Check(material.shader == phantom, "phantom after fade keeps shader on tick");
            Check(Near(actor.sprite.color.a, 1f), "phantom after fade does not advance alpha");
            Check(Near(keybulletFades[actor.GetInstanceID()].elapsed, 0f), "phantom after fade never accumulates elapsed");
            Check(Near(actor.sprite.HeightOffGround, 1f), "phantom after fade still raises height");
        }

        private void CasePhantomAllStateEntry()
        {
            Reset();
            AIActor actor = Actor(11, "NormalShader", 0.3f);
            Register(actor);
            UnityEngine.Material material = actor.sprite.renderer.material;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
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
            Check(!keybulletFades[11].applied && Near(keybulletFades[11].elapsed, 0f), "phantom retreat clears normal fade state");
            Check(actor.sprite.renderer.MaterialReads == reads, "phantom retreat avoids material getter");
        }

        private void CasePhantomExternalAlpha()
        {
            Reset();
            AIActor actor = Actor(12, "NormalShader", 0.3f);
            Register(actor);
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            actor.IsBlackPhantom = true;
            actor.sprite.color = new UnityEngine.Color(0.5f);
            int writes = actor.sprite.ColorWrites;
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(Near(actor.sprite.color.a, 0.5f), "phantom transition preserves externally changed alpha");
            Check(actor.sprite.ColorWrites == writes, "phantom transition does not overwrite a newer color value");
            Check(!keybulletFades[12].applied, "phantom external alpha clears applied state");
            Check(Near(keybulletFades[12].elapsed, 0f), "phantom external alpha clears elapsed");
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
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(material.shader != original, "retreat case entered fade");
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(material.shader == original, "normal retreat restores original shader");
            Check(actor.sprite.renderer.sharedMaterial == shared, "normal retreat restores shared material");
            Check(!actor.sprite.usesOverrideMaterial, "normal retreat restores override flag");
            Check(Near(actor.sprite.color.a, 1f), "normal retreat restores alpha");
            Check(Near(actor.sprite.HeightOffGround, 0.3f), "normal retreat restores captured height");
            Check(Near(keybulletFades[actor.GetInstanceID()].elapsed, 0f), "normal retreat clears elapsed");
            Check(!keybulletFades[actor.GetInstanceID()].applied, "normal retreat clears applied");
        }

        private void CaseReplacementActorSameId()
        {
            Reset();
            AIActor first = Actor(5, "FirstShader", 0.3f);
            Register(first);
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            ApplyKeybulletFade(first, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(ReferenceEquals(keybulletFades[5].actor, first), "first actor owns the record");
            AIActor second = Actor(5, "SecondShader", 0.3f);
            Register(second);
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
            ApplyKeybulletFade(second, EnemyFormWire.AdapterKeybullet, (byte)3);
            Check(ReferenceEquals(keybulletFades[5].actor, second), "same instance id rebinds to the new actor");
            Check(Near(second.sprite.color.a, 0.75f), "replacement actor starts its own fade");
            float firstAlpha = first.sprite.color.a;
            UnityEngine.Time.unscaledDeltaTime = 0.5f;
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
            ApplyKeybulletFade(actor, EnemyFormWire.AdapterKeybullet, (byte)0);
            Check(keybulletFades.ContainsKey(6), "non-disappearing still creates a tracking record");
            Check(!keybulletFades[6].applied, "non-disappearing record carries no fade");
            Check(Near(actor.sprite.color.a, 1f), "non-disappearing leaves alpha alone");
            Check(Near(actor.sprite.HeightOffGround, 0.3f), "non-disappearing leaves height alone");
            enemyStates.Remove(6);
            TickKeybulletFades();
            Check(keybulletFades.ContainsKey(6) && keybulletFades[6].misses == 1, "one miss keeps the record");
            TickKeybulletFades();
            Check(!keybulletFades.ContainsKey(6), "two misses recycle the record");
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
            tests.Run("missing shapes", tests.CaseMissingShapes);
            Console.WriteLine("Keybullet fade: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
