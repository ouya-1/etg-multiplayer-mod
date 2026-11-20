using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Shader
    {
        private static readonly List<string> names = new List<string>();
        public static int PropertyToID(string name) { if (!names.Contains(name)) names.Add(name); return names.IndexOf(name); }
        public static string PropertyName(int identifier) { return names[identifier]; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public static Color Lerp(Color first, Color second, float amount) { return new Color(first.r + (second.r - first.r) * amount, first.g + (second.g - first.g) * amount, first.b + (second.b - first.b) * amount, first.a + (second.a - first.a) * amount); }
    }
    public class Material : Object
    {
        public static int copies;
        public bool emissive = true, overrideColor = true, instance;
        public float power;
        public string shader = "BraveLitTk2dUber_Cutout";
        public object mainTexture;
        public Color tint = new Color(1, 1, 1, 0);
        private readonly HashSet<string> keywords = new HashSet<string>();
        public Material() { }
        public Material(Material source) { copies++; instance = true; emissive = source.emissive; overrideColor = source.overrideColor; power = source.power; shader = source.shader; tint = source.tint; mainTexture = source.mainTexture; foreach (string keyword in source.keywords) keywords.Add(keyword); }
        public bool HasProperty(string name) { return name == "_EmissivePower" ? emissive : name == "_OverrideColor" && overrideColor; }
        public bool HasProperty(int identifier) { return HasProperty(Shader.PropertyName(identifier)); }
        public float GetFloat(string name) { return HasProperty(name) ? power : 0f; }
        public float GetFloat(int identifier) { return GetFloat(Shader.PropertyName(identifier)); }
        public void SetFloat(string name, float value) { if (HasProperty(name)) power = value; }
        public void SetFloat(int identifier, float value) { SetFloat(Shader.PropertyName(identifier), value); }
        public Color GetColor(string name) { return tint; }
        public Color GetColor(int identifier) { return GetColor(Shader.PropertyName(identifier)); }
        public void SetColor(string name, Color value) { if (HasProperty(name)) tint = value; }
        public void SetColor(int identifier, Color value) { SetColor(Shader.PropertyName(identifier), value); }
        public bool IsKeywordEnabled(string name) { return keywords.Contains(name); }
        public void EnableKeyword(string name) { keywords.Add(name); }
        public void DisableKeyword(string name) { keywords.Remove(name); }
    }
    public class Renderer
    {
        public bool enabled = true;
        public Material sharedMaterial = new Material();
        public Material material { get { if (!sharedMaterial.instance) sharedMaterial = new Material(sharedMaterial); return sharedMaterial; } set { sharedMaterial = value; } }
        public static implicit operator bool(Renderer renderer) { return renderer != null; }
    }
}
public static class BraveTime { public static float DeltaTime = .01f; }
namespace HarmonyLib { public static partial class AccessTools { public static System.Reflection.FieldInfo Field(Type type, string name) { return type.GetField(name); } } }
public sealed class PixelCollider { }
public sealed class SpeculativeRigidbody { public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>(); }
public partial class AIActor
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public Color CurrentOverrideColor = new Color(1, 1, 1, 0);
    public bool OverrideColorOverridden;
}
public partial class tk2dBaseSprite
{
    private static int m_shaderEmissiveColorID = -1, m_shaderEmissivePowerID, m_shaderEmissiveColorPowerID, m_shaderThresholdID;
    public bool ApplyEmissivePropertyBlock;
    public tk2dSprite[] outlines = new tk2dSprite[0];
}
public class tk2dSprite : tk2dBaseSprite { }
public static class SpriteOutlineManager { public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite sprite) { return sprite.outlines; } }

namespace EtgMultiplayer
{
    public static class StatusChildMaterialEntry { public static int Main() { return EtgMultiplayerPlugin.RunStatusChildMaterials(); } }
    public partial class EtgMultiplayerPlugin
    {
        private static tk2dSpriteAnimationClip MaterialClip(string name, Material[] materials, int[] indices)
        {
            var collection = new tk2dSpriteCollectionData { spriteDefinitions = new tk2dSpriteDefinition[materials.Length] };
            for (int index = 0; index < materials.Length; index++) collection.spriteDefinitions[index] = new tk2dSpriteDefinition { materialInst = materials[index] };
            var clip = Clip(name, indices.Length);
            for (int index = 0; index < indices.Length; index++) clip.frames[index] = new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = indices[index] };
            return clip;
        }
        private static void CultistFlashAndD2()
        {
            var plain = new Material { emissive = false, overrideColor = false, shader = "BraveLitTk2dCustomFalloffTiltedCutout" };
            var glow = new Material { power = 40f, overrideColor = false, shader = "BraveEnemyProjectileEmissive" };
            var blank = MaterialClip("blank", new[] { plain }, new[] { 0 });
            var indices = new int[43];
            for (int frame = 16; frame < 40; frame++) indices[frame] = 1;
            var attack = MaterialClip("kaliber_cultist_attack", new[] { plain, glow }, indices);
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin();
            var source = host.Add(1, blank); var replica = client.Add(1, blank);
            source.animator.Library.clips = replica.animator.Library.clips = new[] { blank, attack };
            source.animator.CurrentClip = replica.animator.CurrentClip = null;
            source.animator.Play(blank, 0f, 0f, true);
            client.HandleEnemyChildAnimator(host.Sample(1, 0));
            AIActor actor = client.enemyStates[1].actor;
            actor.healthHaver.bodySprites.Add(actor.sprite); actor.healthHaver.bodySprites.Add(replica.sprite);
            client.SyncMirrorOverrideMaterial(actor);
            Check(!replica.sprite.usesOverrideMaterial, "Cultist non-color blank retains native material mode before hit");
            client.ReceiveEnemyFlashSequence(1, 0); client.ReceiveEnemyFlashSequence(1, 1); client.TickEnemyFlash(.01f);
            Check(actor.sprite.usesOverrideMaterial && !replica.sprite.usesOverrideMaterial, "native hit only forces root override; child preserves NONE");
            source.animator.Play(attack, 0f, 0f, true); source.animator.SetFrame(16, false); source.animator.clipTime = 16;
            client.HandleEnemyChildAnimator(host.Sample(1, 1));
            Check(replica.sprite.renderer.sharedMaterial.shader == glow.shader && replica.sprite.renderer.sharedMaterial.power == 40f, "Cultist frame16 D2 and native UpdateMaterial reach emissive shader and power40 during flash");
            BraveTime.DeltaTime = .05f; client.TickEnemyFlash(.05f);
            Check(replica.sprite.renderer.sharedMaterial.shader == glow.shader && !replica.sprite.usesOverrideMaterial, "flash completion preserves current frame material and native child mode");
            source.animator.SetFrame(40, false); source.animator.clipTime = 40;
            Time.unscaledTime += .3f;
            client.HandleEnemyChildAnimator(host.Sample(1, 16));
            Check(replica.sprite.renderer.sharedMaterial == plain && !plain.destroyed && !glow.destroyed, "Cultist frame40 returns to borrowed native plain material");
        }
        private static void ShelletonTintAndFlash()
        {
            var bodyMaterial = new Material { power = 5f, shader = "BraveLitTk2dUber_Cutout_ColorEmissive" };
            var clip = MaterialClip("idle_head_front_right", new[] { bodyMaterial }, new[] { 0, 0, 0, 0 });
            var host = new EtgMultiplayerPlugin { hosting = true }; var client = new EtgMultiplayerPlugin();
            var source = host.Add(2, clip); var replica = client.Add(2, clip);
            source.animator.CurrentClip = replica.animator.CurrentClip = null; source.animator.Play(clip, 0f, 0f, true);
            client.HandleEnemyChildAnimator(host.Sample(2, 0));
            AIActor actor = client.enemyStates[2].actor; actor.healthHaver.bodySprites.Add(replica.sprite);
            actor.CurrentOverrideColor = new Color(0, 1, 0, 1); client.SyncMirrorOverrideMaterial(actor);
            Material tinted = replica.sprite.renderer.sharedMaterial;
            source.sprite.usesOverrideMaterial = true;
            client.HandleEnemyChildAnimator(host.Sample(2, 1));
            Check(replica.sprite.renderer.sharedMaterial == tinted && tinted.power == 5f && tinted.tint.g == 1f && tinted.tint.r == 0f, "Shelleton D2 equal-power update retains status material and poison color");
            tinted.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            client.ReceiveEnemyFlashSequence(2, 0); client.ReceiveEnemyFlashSequence(2, 1); client.TickEnemyFlash(.01f);
            client.HandleEnemyChildAnimator(host.Sample(2, 16));
            Check(replica.sprite.renderer.sharedMaterial == tinted && tinted.tint.r == 1f && !tinted.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON"), "D2 heartbeat preserves active body flash and material identity");
            actor.CurrentOverrideColor = new Color(.8f, .3f, .1f, 1); client.SyncMirrorOverrideMaterial(actor);
            BraveTime.DeltaTime = .05f; client.TickEnemyFlash(.05f);
            Check(Math.Abs(tinted.tint.r - .8f) < .0001f && tinted.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON") && tinted.power == 5f, "flash restores updated status color and clamp without changing emission");
            client.ClearEnemyChildAnimator();
            Check(replica.sprite.renderer.sharedMaterial == tinted && !tinted.destroyed && replica.sprite.usesOverrideMaterial, "D2 clear preserves status-owned material and mode");
        }
        private static void MusketballOwnedEmission()
        {
            var material = new Material { power = 0f };
            var clip = MaterialClip("attack_tell_vfx", new[] { material }, new[] { 0, 0, 0, 0, 0 });
            var host = new EtgMultiplayerPlugin { hosting = true }; var client = new EtgMultiplayerPlugin();
            var source = host.Add(3, clip); var replica = client.Add(3, clip);
            source.animator.CurrentClip = replica.animator.CurrentClip = null; source.animator.Play(clip, 0f, 0f, true);
            client.HandleEnemyChildAnimator(host.Sample(3, 0));
            source.sprite.usesOverrideMaterial = true; source.sprite.renderer.material.SetFloat("_EmissivePower", 45f);
            client.HandleEnemyChildAnimator(host.Sample(3, 1));
            Material owned = replica.sprite.renderer.sharedMaterial;
            AIActor actor = client.enemyStates[3].actor; actor.healthHaver.bodySprites.Add(actor.sprite);
            actor.CurrentOverrideColor = new Color(0, 1, 0, 1); client.SyncMirrorOverrideMaterial(actor);
            client.ReceiveEnemyFlashSequence(3, 0); client.ReceiveEnemyFlashSequence(3, 1); client.TickEnemyFlash(.01f);
            Check(replica.sprite.renderer.sharedMaterial == owned && owned.power == 45f && owned.tint.a == 0f, "Musketball non-body emission remains unchanged by status and flash");
            source.sprite.renderer.material.SetFloat("_EmissivePower", 22.5f); client.HandleEnemyChildAnimator(host.Sample(3, 2));
            Check(replica.sprite.renderer.sharedMaterial == owned && owned.power == 22.5f, "D2 gradient updates reuse owned material during root flash");
            client.ClearEnemyChildAnimator();
            Check(owned.destroyed && !material.destroyed && replica.sprite.renderer.sharedMaterial == material && !replica.sprite.usesOverrideMaterial, "D2 releases only its emission clone and returns borrowed frame material");
        }
        internal static int RunStatusChildMaterials()
        {
            enemyChildTraceMode = 0; enemyChildHooksReady = true;
            CultistFlashAndD2(); ShelletonTintAndFlash(); MusketballOwnedEmission();
            Console.WriteLine("STATUS_CHILD_MATERIAL checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
