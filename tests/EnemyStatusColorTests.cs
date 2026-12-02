using System;
using System.Collections.Generic;
using System.Reflection;

// #948: execute actual status reader/flash methods. Unity material/color and time
// are explicit boundary models; no native renderer, outline or damage is executed.
namespace UnityEngine
{
    public struct Color
    {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a) { this.r=r;this.g=g;this.b=b;this.a=a; }
        public static Color white { get { return new Color(1,1,1,1); } }
        public static Color Lerp(Color x,Color y,float t)
        { t=Math.Max(0,Math.Min(1,t));return new Color(x.r+(y.r-x.r)*t,x.g+(y.g-x.g)*t,x.b+(y.b-x.b)*t,x.a+(y.a-x.a)*t); }
    }
    public static class Time { public static float unscaledTime; }
    public class Object { public bool Destroyed; public static void Destroy(Object value) { value.Destroyed = true; } }
    public class MonoBehaviour : Object { }
    public class GameObject
    {
        private readonly Dictionary<Type,object> components = new Dictionary<Type,object>();
        public T GetComponent<T>() where T : class { object value; return components.TryGetValue(typeof(T),out value) ? value as T : null; }
        public T AddComponent<T>() where T : class,new() { T value = new T(); components.Add(typeof(T),value); return value; }
        public void Notify(string name)
        {
            foreach (object value in components.Values)
            {
                MethodInfo method = value.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (method != null) method.Invoke(value, null);
            }
        }
    }
    public sealed class Material : Object
    {
        public Color color; public int writes; public object mainTexture;
        private readonly HashSet<string> keywords = new HashSet<string>();
        public Material() { }
        public Material(Material source) { color = source.color; mainTexture = source.mainTexture; keywords.UnionWith(source.keywords); }
        public Color GetColor(string name) { return color; }
        public bool HasProperty(string name) { return name=="_OverrideColor"; }
        public void SetColor(string name,Color value) { color=value; writes++; }
        public bool IsKeywordEnabled(string name) { return keywords.Contains(name); }
        public void EnableKeyword(string name) { keywords.Add(name); }
        public void DisableKeyword(string name) { keywords.Remove(name); }
    }
    public sealed class Renderer
    {
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private int blockWrites;
        public Color VisibleColor { get { Color color; return block.TryRead("_OverrideColor", out color) ? color : sharedMaterial.color; } }
        public int ColorWrites { get { return blockWrites + sharedMaterial.writes; } }
        public Material sharedMaterial = new Material();
        public Material material { get { return sharedMaterial; } }
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public void GetPropertyBlock(MaterialPropertyBlock destination) { destination.CopyFrom(block); }
        public void SetPropertyBlock(MaterialPropertyBlock source) { block.CopyFrom(source); blockWrites++; }
    }
}
namespace HarmonyLib { public static class AccessTools { public static FieldInfo Field(Type t,string n) { return t.GetField(n,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic); } } }
public static class BraveTime { public static float DeltaTime; }
public class tk2dSpriteDefinition { public UnityEngine.Material materialInst; }
public abstract class tk2dBaseSprite
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX }
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public tk2dSpriteDefinition CurrentSprite;
    public tk2dSprite[] outlines = new tk2dSprite[0];
    protected abstract void UpdateMaterial();
    public bool usesOverrideMaterial
    {
        get { return OverrideMaterialMode != SpriteMaterialOverrideMode.NONE; }
        set { if (!value || !usesOverrideMaterial) OverrideMaterialMode = value ? SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE : SpriteMaterialOverrideMode.NONE; }
    }
}
public sealed class tk2dSprite : tk2dBaseSprite
{
    protected override void UpdateMaterial() { renderer.sharedMaterial.mainTexture = CurrentSprite.materialInst.mainTexture; }
}
public static class SpriteOutlineManager { public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite sprite) { return sprite.outlines; } }
public sealed class HealthHaver { public readonly List<tk2dBaseSprite> bodySprites = new List<tk2dBaseSprite>(); }
public sealed class PixelCollider { }
public sealed class SpeculativeRigidbody { public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>(); }
public sealed class tk2dSpriteAnimator { }
public class GameActor {
    public List<string> m_overrideColorSources=new List<string>();
    public UnityEngine.Color CurrentOverrideColor=new UnityEngine.Color(1,1,1,0);
    internal readonly List<GameActorEffect> m_activeEffects = new List<GameActorEffect>();
    internal readonly List<RuntimeGameActorEffectData> m_activeEffectData = new List<RuntimeGameActorEffectData>();
}
public class GameActorEffect { public object OverheadVFX; }
public sealed class GameActorFireEffect : GameActorEffect { }
public sealed class AIActorDebuffEffect : GameActorEffect { }
public sealed class RuntimeGameActorEffectData { public tk2dBaseSprite instanceOverheadVFX; }
public sealed class BehaviorSpeculator { public tk2dSpriteAnimator m_extantStunVFX; }
public sealed class AIActor : GameActor
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dBaseSprite sprite=new tk2dSprite(); public BehaviorSpeculator behaviorSpeculator;
    public readonly HealthHaver healthHaver = new HealthHaver();
    public bool OverrideColorOverridden;
    public bool HasSourcedOverrideColor(string source) { return m_overrideColorSources.Contains(source); }
    public object GetEffect(string name) { return null; }
}
namespace EtgMultiplayer
{
    internal static class EnemyDeathProfiles { public const byte StatusPoisoned=1,StatusBurning=2,StatusFrozen=4; }
    public partial class EtgMultiplayerPlugin
    {
        private static AIActorDebuffEffect WolfDebuffVisualEffect()
        { throw new NotSupportedException("Wolf effects are outside the color regression fixture."); }
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        private readonly Dictionary<int,EnemyFlashState> enemyFlashByEntity=new Dictionary<int,EnemyFlashState>();
        private readonly Dictionary<int,byte> enemyFlashSeqSeen=new Dictionary<int,byte>();
        private readonly List<int> enemyStatusFlashScratch=new List<int>();
        private sealed class EnemyStatusVfx { }
        private readonly Dictionary<int, EnemyStatusVfx> enemyStatusVfxByEntity = new Dictionary<int, EnemyStatusVfx>();
        private readonly Dictionary<int, int> enemyStatusPending = new Dictionary<int, int>(), enemyStatusLastSent = new Dictionary<int, int>(),
            enemyStatusSequenceSeen = new Dictionary<int, int>();
        private readonly List<int> enemyStatusVfxScratch = new List<int>();
        private float enemyStatusPendingTimer, enemyStatusRefreshTimer;
        private uint enemyStatusSequence;
        private void DropEnemyStatusVfx(int id) { }
        private long enemyStatusFlashStarted,enemyStatusFlashFinished;
        private static int checks,failures;
        private static void Check(bool ok,string label) { checks++; if(!ok) { failures++;Console.WriteLine("FAIL "+label); } }
        private static bool Same(UnityEngine.Color a,UnityEngine.Color b)
        { return Math.Abs(a.r-b.r)<0.0001f&&Math.Abs(a.g-b.g)<0.0001f&&Math.Abs(a.b-b.b)<0.0001f&&Math.Abs(a.a-b.a)<0.0001f; }
        private static void ReadStable()
        {
            AIActor actor=new AIActor(); actor.m_overrideColorSources.Add("poison");
            actor.CurrentOverrideColor=new UnityEngine.Color(0,1,0,1);
            actor.sprite.renderer.material.color=UnityEngine.Color.Lerp(actor.CurrentOverrideColor,UnityEngine.Color.white,0.5f);
            byte flags;UnityEngine.Color tint;ReadEnemyStatus(actor,out flags,out tint);
            Check(flags==EnemyDeathProfiles.StatusPoisoned,"native poison source retained");
            Check(Same(tint,actor.CurrentOverrideColor),"flash material midpoint is not sent as steady source tint");
            actor.m_overrideColorSources.Clear();actor.CurrentOverrideColor=new UnityEngine.Color(1,1,1,0);
            actor.sprite.renderer.material.color=UnityEngine.Color.white;ReadEnemyStatus(actor,out flags,out tint);
            Check(flags==0&&Same(tint,actor.CurrentOverrideColor),"plain flash is not an other-tint source");
            actor.m_overrideColorSources.Add("cheese");actor.CurrentOverrideColor=new UnityEngine.Color(1,0.5f,0,1);
            ReadEnemyStatus(actor,out flags,out tint);
            Check(flags==StatusOtherTintBit&&Same(tint,actor.CurrentOverrideColor),"other registered source sends stable color");
            actor.m_overrideColorSources.Add("fire");ReadEnemyStatus(actor,out flags,out tint);
            Check((flags&EnemyDeathProfiles.StatusBurning)!=0,"existing fire source retained");
        }
        private static void FlashTimeline()
        {
            UnityEngine.Time.unscaledTime=10;BraveTime.DeltaTime=0.01f;
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin();AIActor actor=new AIActor();
            actor.healthHaver.bodySprites.Add(actor.sprite);
            actor.CurrentOverrideColor=new UnityEngine.Color(0,1,0,1);actor.sprite.renderer.material.color=actor.CurrentOverrideColor;
            p.enemyStates[1]=new EnemyState { actor=actor };
            p.ReceiveEnemyFlashSequence(1,4);Check(p.enemyStatusFlashStarted==0,"first sequence only establishes baseline");
            p.ReceiveEnemyFlashSequence(1,5);Check(p.enemyStatusFlashStarted==1,"new sequence starts one flash");
            p.TickEnemyFlash(0.01f);Check(Same(actor.sprite.renderer.VisibleColor,UnityEngine.Color.white),"first flash sample is white");
            UnityEngine.Time.unscaledTime+=0.01f;p.TickEnemyFlash(0.01f);
            UnityEngine.Time.unscaledTime+=0.01f;p.TickEnemyFlash(0.01f);
            UnityEngine.Color midpoint=UnityEngine.Color.Lerp(actor.CurrentOverrideColor,UnityEngine.Color.white,0.5f);
            Check(Same(actor.sprite.renderer.VisibleColor,midpoint),"flash midpoint follows native linear fade");
            p.ReceiveEnemyFlashSequence(1,5);Check(p.enemyStatusFlashStarted==1,"duplicate sequence does not restart flash");
            UnityEngine.Color paused=actor.sprite.renderer.VisibleColor;
            BraveTime.DeltaTime=0;UnityEngine.Time.unscaledTime+=2;p.TickEnemyFlash(2);
            Check(Same(actor.sprite.renderer.VisibleColor,paused)&&p.enemyStatusFlashFinished==0,"first paused frame preserves the last visible flash phase");
            UnityEngine.Time.unscaledTime+=2;p.TickEnemyFlash(2);
            Check(Same(actor.sprite.renderer.VisibleColor,paused)&&p.enemyStatusFlashFinished==0,"paused game delta holds flash despite unscaled wall time");
            BraveTime.DeltaTime=0.01f;p.TickEnemyFlash(0.01f);
            int rootWritesBeforeEnd=actor.sprite.renderer.ColorWrites;
            p.TickEnemyFlash(0.01f);
            Check(Same(actor.sprite.renderer.VisibleColor,actor.CurrentOverrideColor)&&p.enemyStatusFlashFinished==1,"flash endpoint restores current source tint exactly once");
            p.TickEnemyFlash(0.01f);Check(p.enemyStatusFlashFinished==1,"finished flash stays inactive");
            Check(actor.sprite.renderer.ColorWrites==rootWritesBeforeEnd+1,"root/body alias restoration writes once and inactive tick adds no writes");
            p.ReceiveEnemyFlashSequence(1,255);p.ReceiveEnemyFlashSequence(1,0);
            Check(p.enemyStatusFlashStarted==3,"byte wrap still starts a new flash");
            p.enemyStates.Remove(1);p.TickEnemyFlash(0.01f);
            Check(!p.enemyFlashByEntity.ContainsKey(1)&&!p.enemyFlashSeqSeen.ContainsKey(1),"removed actor clears flash state and baseline");
        }
        private static void FlashVariableDelta()
        {
            UnityEngine.Time.unscaledTime=10;BraveTime.DeltaTime=0.01f;
            EtgMultiplayerPlugin client=new EtgMultiplayerPlugin();AIActor actor=new AIActor();
            actor.CurrentOverrideColor=new UnityEngine.Color(0,1,0,1);actor.sprite.renderer.material.color=actor.CurrentOverrideColor;
            client.enemyStates[1]=new EnemyState { actor=actor };
            client.ReceiveEnemyFlashSequence(1,0);client.ReceiveEnemyFlashSequence(1,1);
            client.TickEnemyFlash(0.01f);
            Check(Same(actor.sprite.renderer.VisibleColor,UnityEngine.Color.white),"variable-delta flash starts white before consuming any frame delta");
            BraveTime.DeltaTime=0.03f;UnityEngine.Time.unscaledTime+=0.03f;client.TickEnemyFlash(0.03f);
            Check(Same(actor.sprite.renderer.VisibleColor,new UnityEngine.Color(0.25f,1,0.25f,1))&&client.enemyStatusFlashFinished==0,
                "resumed flash uses current 30ms delta rather than previous 10ms delta");
            UnityEngine.Color paused=actor.sprite.renderer.VisibleColor;
            BraveTime.DeltaTime=0;UnityEngine.Time.unscaledTime+=1;client.TickEnemyFlash(1);
            Check(Same(actor.sprite.renderer.VisibleColor,paused)&&client.enemyStatusFlashFinished==0,
                "first paused frame cannot consume the previous 30ms delta or finish flash");
            BraveTime.DeltaTime=0.02f;UnityEngine.Time.unscaledTime+=0.02f;client.TickEnemyFlash(0.02f);
            Check(Same(actor.sprite.renderer.VisibleColor,actor.CurrentOverrideColor)&&client.enemyStatusFlashFinished==1,
                "resumed delta crossing 40ms restores steady color in that same frame");
            client.ReceiveEnemyFlashSequence(1,2);
            BraveTime.DeltaTime=0.05f;UnityEngine.Time.unscaledTime+=0.05f;client.TickEnemyFlash(0.05f);
            Check(Same(actor.sprite.renderer.VisibleColor,UnityEngine.Color.white)&&client.enemyStatusFlashFinished==1,
                "new sequence starts white even when its first frame delta exceeds flash duration");
            BraveTime.DeltaTime=0;UnityEngine.Time.unscaledTime+=1;client.TickEnemyFlash(1);
            Check(Same(actor.sprite.renderer.VisibleColor,UnityEngine.Color.white)&&client.enemyStatusFlashFinished==1,
                "pause after a long first frame preserves white without ending the new flash");
            BraveTime.DeltaTime=0.04f;UnityEngine.Time.unscaledTime+=0.04f;client.TickEnemyFlash(0.04f);
            Check(Same(actor.sprite.renderer.VisibleColor,actor.CurrentOverrideColor)&&client.enemyStatusFlashFinished==2,
                "new flash ends on the resumed 40ms frame");
        }
        private static EtgMultiplayerPlugin StartFlash(AIActor actor)
        {
            var plugin = new EtgMultiplayerPlugin();
            plugin.enemyStates[1] = new EnemyState { actor=actor };
            plugin.ReceiveEnemyFlashSequence(1,0); plugin.ReceiveEnemyFlashSequence(1,1);
            plugin.TickEnemyFlash(.01f);
            return plugin;
        }

#if OWNED_PRESENTATION_MATERIAL
        private static void FlashOwnership()
        {
            var steady = new UnityEngine.Color(0,1,0,1);
            var actor = new AIActor { CurrentOverrideColor = steady };
            var renderer = actor.sprite.renderer;
            var template = renderer.sharedMaterial;
            template.color = steady;
            var originalBlock = new UnityEngine.MaterialPropertyBlock();
            originalBlock.SetColor("_Foreign", steady);
            renderer.SetPropertyBlock(originalBlock);
            var outline = new tk2dSprite();
            var outlineMaterial = outline.renderer.sharedMaterial;
            var edge = new UnityEngine.Color(.1f,.2f,.3f,1);
            outlineMaterial.color = edge;
            actor.sprite.outlines = new[] { outline };
            var plugin = StartFlash(actor);
            Check(renderer.sharedMaterial == template && Same(template.color, steady) && Same(renderer.VisibleColor, UnityEngine.Color.white),
                "color-only flash uses no clone or shared material write");
            BraveTime.DeltaTime = .05f; plugin.TickEnemyFlash(.05f);
            renderer.GetPropertyBlock(originalBlock);
            Check(Same(originalBlock.GetColor("_Foreign"), steady) && Same(renderer.VisibleColor, steady), "restore keeps the prior property block");
            Check(outline.renderer.sharedMaterial == outlineMaterial && Same(outline.renderer.VisibleColor, edge), "outline restoration keeps its exact baseline without a clone");

            template.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            UnityEngine.Material persistent = OwnedPresentationMaterial.Get(renderer);
            actor.sprite.usesOverrideMaterial = true;
            var previousAtlas = new UnityEngine.Material { mainTexture = new object() };
            persistent.mainTexture = previousAtlas.mainTexture;
            actor.sprite.CurrentSprite = new tk2dSpriteDefinition { materialInst = previousAtlas };
            plugin = StartFlash(actor);
            var temporary = renderer.sharedMaterial;
            Check(temporary != persistent && temporary.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF") && persistent.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON"),
                "keyword branch owns only its temporary unclamped clone");
            actor.CurrentOverrideColor = new UnityEngine.Color(0,0,1,1);
            var newAtlas = new UnityEngine.Material { mainTexture = new object() };
            actor.sprite.CurrentSprite.materialInst = newAtlas;
            temporary.mainTexture = newAtlas.mainTexture;
            plugin.TickEnemyFlash(.05f);
            Check(temporary.Destroyed && renderer.sharedMaterial == persistent && !persistent.Destroyed && Same(renderer.VisibleColor, actor.CurrentOverrideColor),
                "flash end destroys only the temporary clone and applies delayed status");
            Check(ReferenceEquals(persistent.mainTexture, newAtlas.mainTexture), "simple status material follows the current atlas without replacement");

            plugin = StartFlash(actor);
            var retired = renderer.sharedMaterial;
            var next = new UnityEngine.Material { color = new UnityEngine.Color(1,0,0,1) };
            renderer.sharedMaterial = next;
            actor.sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
            BraveTime.DeltaTime = .02f; plugin.TickEnemyFlash(.02f);
            Check(retired.Destroyed && renderer.sharedMaterial == next && Same(renderer.VisibleColor, new UnityEngine.Color(.5f,.5f,1,1)),
                "active flash follows a replacement without taking ownership of it");
            plugin.TickEnemyFlash(.02f);
            Check(renderer.sharedMaterial == next && !next.Destroyed && Same(renderer.VisibleColor, next.color)
                && Same(next.color, new UnityEngine.Color(1,0,0,1)) && actor.sprite.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX,
                "restoration preserves externally replaced material, color and mode");

            actor = new AIActor { CurrentOverrideColor = steady };
            renderer = actor.sprite.renderer;
            renderer.sharedMaterial.color = steady;
            renderer.sharedMaterial.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            actor.sprite.CurrentSprite = new tk2dSpriteDefinition { materialInst = renderer.sharedMaterial };
            plugin = StartFlash(actor);
            temporary = renderer.sharedMaterial;
            var atlas = new UnityEngine.Material { color = steady };
            actor.sprite.CurrentSprite = new tk2dSpriteDefinition { materialInst = atlas };
            BraveTime.DeltaTime = .05f; plugin.TickEnemyFlash(.05f);
            Check(temporary.Destroyed && renderer.sharedMaterial == atlas && !actor.sprite.usesOverrideMaterial,
                "temporary override restores current tk2d atlas and prior mode");

            atlas.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            plugin = StartFlash(actor);
            temporary = renderer.sharedMaterial;
            renderer.gameObject.Notify("OnDisable");
            renderer.gameObject.Notify("OnDestroy");
            Check(temporary.Destroyed && renderer.sharedMaterial == atlas && Same(renderer.VisibleColor, steady), "return and destroy release scoped flash state");

            plugin = StartFlash(actor);
            temporary = renderer.sharedMaterial;
            plugin.enemyStates.Clear();
            plugin.ResetEnemyStatusState();
            Check(temporary.Destroyed && renderer.sharedMaterial == atlas && Same(renderer.VisibleColor, steady), "floor reset releases flash even after the actor index is gone");
        }
#endif

        public static int Main()
        {
            ReadStable(); FlashTimeline(); FlashVariableDelta();
#if OWNED_PRESENTATION_MATERIAL
            FlashOwnership();
#endif
            Console.WriteLine("STATUS_COLOR checks="+checks+" failures="+failures+" native=not-run");
            return failures==0?0:1;
        }
    }
}
