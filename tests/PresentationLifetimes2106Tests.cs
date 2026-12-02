using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    internal class Object
    {
        private bool destroyed;
        public static void Destroy(Object value)
        {
            GameObject root = value as GameObject;
            if (root != null) { root.Notify("OnDisable"); root.Notify("OnDestroy"); }
            value.destroyed = true;
        }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull && rightNull || !leftNull && !rightNull && ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    internal class MonoBehaviour : Object { }
    internal class GameObject : Object
    {
        private readonly Dictionary<Type,object> components = new Dictionary<Type,object>();
        public T GetComponent<T>() where T : class
        {
            object value;
            return components.TryGetValue(typeof(T),out value) ? value as T : null;
        }
        public T AddComponent<T>() where T : class, new()
        {
            var component = new T(); components.Add(typeof(T),component); return component;
        }
        public void Notify(string message)
        {
            foreach(object value in components.Values)
            {
                MethodInfo method = value.GetType().GetMethod(message,BindingFlags.Instance|BindingFlags.NonPublic);
                if (method != null) method.Invoke(value,null);
            }
        }
    }
    internal struct Color { public int Value; }
    internal class Material : Object
    {
        public Color color;
        public string shader;
        public static int Copies;
        public Material() { }
        public Material(Material source) { color=source.color; shader=source.shader; Copies++; }
        public bool HasProperty(string name) { return true; }
        public Color GetColor(string name) { return color; }
    }
    internal class Renderer : Object
    {
        public GameObject gameObject = new GameObject();
        public Material sharedMaterial;
        public bool enabled = true;
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public Material material { get { throw new Exception("Implicit material clone accessed"); } }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ActorSprite { public Renderer renderer; }
        private sealed class BossChildView { public bool roarDummy; public ActorSprite source; }
        private sealed class AIActor : UnityEngine.Object { public SpeculativeRigidbody OverrideTarget; }
        private sealed class SpeculativeRigidbody : UnityEngine.Object
        {
            public bool enabled = true, CollideWithOthers = true;
            public GameObject gameObject = new GameObject();
        }
        private sealed class CompanionProxy
        {
            public GameObject go, luteVfx;
            public Renderer[] renderers, luteRenderers;
            public object babyAnimations,sprite,clips,clip;
            public float nextBuildAt;
            public int slot;
            public bool visible;
        }
        private readonly Dictionary<AIActor,SpeculativeRigidbody> networkEnemyTargets = new Dictionary<AIActor,SpeculativeRigidbody>();
        private readonly Dictionary<int,SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int,SpeculativeRigidbody>();
        private readonly HashSet<AIActor> targetDropLogged = new HashSet<AIActor>();
        private readonly HashSet<int> targetSelectionRooms = new HashSet<int>();
        private float targetSelectionTimer;
        private int companionDestroyed;
        private string companionLastEvent;
        private void LogCompanionProxy(CompanionProxy proxy) { }
        private static int checks;
        private static void Check(bool condition,string label) { checks++; if (!condition) throw new Exception(label); }

        public static int Main()
        {
            try
            {
                var template = new Material { color=new Color { Value=3 }, shader="initial" };
                var root = new Renderer { sharedMaterial=template };
                var other = new Renderer { sharedMaterial=template };
                Material owned=OwnedPresentationMaterial.Get(root);
                owned.color=new Color { Value=9 };
                Check(owned!=template && other.sharedMaterial.color.Value==3,"do not tint shared assets");
                for (int frame=0;frame<20000;frame++) Check(ReferenceEquals(OwnedPresentationMaterial.Get(root),owned),"same live renderer reuses the clone");
                Check(Material.Copies==1,"20k reads use a single owned material");
                var changed=new Material { color=new Color { Value=12 },shader="new" };
                root.sharedMaterial=changed;
                Material latest=OwnedPresentationMaterial.Get(root);
                Check(owned==null && changed!=null && latest.shader=="new" && latest.color.Value==12,"animation material swap releases only the old clone");
                var part=new BossChildView { roarDummy=true,source=new ActorSprite { renderer=root } };
                Check(SampleBossChildOverrideColor(part).Value==12 && Material.Copies==2,"read actual override without cloning");
                var corpse=new Renderer { sharedMaterial=latest };
                OwnedPresentationMaterial.PreserveBorrowedMaterial(root,corpse);
                Material corpseCopy=corpse.sharedMaterial;
                UnityEngine.Object.Destroy(root.gameObject);
                Check(latest==null && corpseCopy!=null && corpseCopy.color.Value==12,"corpse survives donor destruction");
                corpse.gameObject.Notify("OnDisable");
                Check(corpseCopy==null && corpse.sharedMaterial==changed,"pooled corpse returns to asset, not dead donor clone");
                Material dust=OwnedPresentationMaterial.Get(other,true);
                dust.color=new Color { Value=22 };
                other.gameObject.Notify("OnDisable");
                Check(dust==null && other.sharedMaterial==template,"pooled dust cannot retain network tint");
                Material reused=OwnedPresentationMaterial.Get(other,true);
                Check(reused.color.Value==3,"reused renderer starts with real baseline");
                UnityEngine.Object.Destroy(other.gameObject);
                Check(reused==null && template!=null,"double cleanup leaves shared prefab alive");

                var plugin=new EtgMultiplayerPlugin(); var actor=new AIActor(); var target=new SpeculativeRigidbody();
                actor.OverrideTarget=target; plugin.remoteTargetBodies.Add(1,target);
                plugin.networkEnemyTargets.Add(actor,target); plugin.targetDropLogged.Add(actor);
                plugin.ClearRemoteTargets();
                Check(actor.OverrideTarget==null && target.gameObject==null && plugin.targetDropLogged.Count==0,"clear releases bodies and logged actors");
                var body=new Renderer(); var lute=new Renderer(); var dead=new Renderer(); UnityEngine.Object.Destroy(dead);
                var proxy=new CompanionProxy { go=new GameObject(),renderers=new[]{body,dead},luteRenderers=new[]{lute} };
                plugin.SetCompanionProxyVisible(proxy,false);
                Check(!body.enabled&&!lute.enabled&&!proxy.visible,"cached renderers include late lute and skip fake null");
                plugin.SetCompanionProxyVisible(proxy,true);
                Check(body.enabled&&lute.enabled,"cached visibility recovers");
                plugin.DestroyCompanionProxy(null,1,proxy,"reset");
                Check(proxy.go==null && proxy.renderers==null && proxy.luteRenderers==null,"destroy releases renderer array ownership");
                Console.WriteLine("PRESENTATION_LIFETIMES checks="+checks+" failures=0 native=false");
                return 0;
            }
            catch(Exception error) { Console.WriteLine(error); return 1; }
        }
    }
}
