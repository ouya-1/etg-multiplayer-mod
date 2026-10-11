using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine {
    public sealed class GameObject {
        public T[] GetComponentsInChildren<T>(bool inactive) where T:class { return new T[0]; }
    }
    public sealed class Material {
        public readonly Dictionary<string,float> values = new Dictionary<string,float>();
        public Material() { }
        public Material(Material source) { foreach(var pair in source.values) values.Add(pair.Key,pair.Value); }
        public bool HasProperty(string key) { return values.ContainsKey(key); }
        public void SetFloat(string key,float value) { values[key]=value; }
    }
}
public class AttackBehaviorBase { }
public interface IAttackBehaviorGroup { int Count { get; } AttackBehaviorBase GetAttackBehavior(int index); }
public sealed class Group : AttackBehaviorBase, IAttackBehaviorGroup {
    public readonly List<AttackBehaviorBase> items = new List<AttackBehaviorBase>();
    public int Count { get { return items.Count; } }
    public AttackBehaviorBase GetAttackBehavior(int index) { return items[index]; }
}
public sealed class MeduziUnderwaterBehavior : AttackBehaviorBase { public tk2dSpriteAnimator crawlAnimator; }
public sealed class BehaviorSpeculator { public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>(); }
public sealed class Transform {
    public string name; public Transform parent;
    public readonly List<Transform> children = new List<Transform>();
    public int GetSiblingIndex() { return parent == null ? 0 : parent.children.IndexOf(this); }
    public Transform GetChild(int index) { return children[index]; }
}
public sealed class Renderer { public Material sharedMaterial; }
public sealed class tk2dSpriteCollectionData { public string name; }
public class tk2dBaseSprite {
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE }
    public Transform transform = new Transform { name="crawl" };
    public Renderer renderer = new Renderer();
    public bool IsOutlineSprite;
    public tk2dSpriteCollectionData Collection;
    public SpriteMaterialOverrideMode OverrideMaterialMode;
}
public sealed class tk2dSprite : tk2dBaseSprite { }
public sealed class tk2dSpriteAnimator { public tk2dBaseSprite sprite; }
public sealed class AIAnimator { public tk2dBaseSprite sprite; }
public sealed class HighPriestIntroDoer { public AIAnimator head; }
public sealed class BossStatuesIntroDoer { public List<GameObject> eyeVfx; }
public sealed class BossStatueController {
    public tk2dSpriteAnimator landVfx, attackVfx;
    public T GetComponentInParent<T>() where T:class { return null; }
}
public sealed class AIActor {
    public tk2dBaseSprite sprite;
    public string EnemyGuid="c367f00240a64d5d9f3c26484dc35833";
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public Transform transform = new Transform {name="meduzi"};
    public readonly List<tk2dBaseSprite> descendants = new List<tk2dBaseSprite>();
    public T GetComponent<T>() where T:class { return null; }
    public T[] GetComponentsInChildren<T>(bool inactive) where T:class {
        var list=new List<T>(); foreach(var s in descendants) list.Add(s as T); return list.ToArray();
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private static tk2dBaseSprite FindMineFlayerCountdown(AIActor actor) { return null; }
        private static tk2dBaseSprite FindHighPriestAmulet(AIActor actor) { return null; }
        private sealed class BossChildView { public string path; public tk2dBaseSprite source; public tk2dSprite sprite; public Material material; }
        private static int checks, failures;
        private static void Check(bool value,string label) { checks++; if(!value){failures++;Console.WriteLine("FAIL "+label);} }
        private static MeduziUnderwaterBehavior Behavior(tk2dBaseSprite sprite) {
            return new MeduziUnderwaterBehavior { crawlAnimator=new tk2dSpriteAnimator {sprite=sprite} };
        }
        public static int Main() {
            var actor=new AIActor(); var source=new tk2dBaseSprite(); var behavior=Behavior(source);
            var nested=new Group(); var root=new Group(); nested.items.Add(behavior); root.items.Add(nested);
            actor.behaviorSpeculator.AttackBehaviors.Add(root);
            actor.descendants.Add(new tk2dBaseSprite()); actor.descendants.Add(new tk2dBaseSprite());
            Check(FindMeduziCrawl(actor)==source,"nested authored reference resolved");
            Check(BossChildSources(actor).Count==1 && BossChildSources(actor)[0]==source,"only authored crawl mirrored");
            Check(BossChildSourcePath(source,actor)=="$etgm-meduzi/crawl/","semantic crawl key");
            source.transform.parent=new Transform {name="unrelated-runtime-parent"}; source.transform.name="renamed";
            Check(BossChildSourcePath(source,actor)=="$etgm-meduzi/crawl/","crawl identity independent of hierarchy");
            root.items.Add(root); root.items.Add(behavior); nested.items.Add(null);
            Check(FindMeduziCrawl(actor)==source,"cycle and duplicate references terminate");
            var second=Behavior(new tk2dBaseSprite()); root.items.Add(second);
            Check(FindMeduziCrawl(actor)==null,"ambiguous authored sources rejected"); root.items.Remove(second);
            root.items.Add(Behavior(source)); Check(FindMeduziCrawl(actor)==source,"shared authored reference deduplicated");
            actor.EnemyGuid="ordinary";
            Check(FindMeduziCrawl(actor)==null,"ordinary actor not admitted");
            Check(BossChildSources(actor).Count==2,"ordinary hierarchy unchanged");
            actor.EnemyGuid="c367f00240a64d5d9f3c26484dc35833";
            behavior.crawlAnimator.sprite=null;
            root.items.RemoveAt(root.items.Count-1);
            Check(FindMeduziCrawl(actor)==null && BossChildSources(actor).Count==0,"missing reference never guessed from descendants");
            behavior.crawlAnimator=null; Check(FindMeduziCrawl(actor)==null,"missing animator rejected");
            actor.behaviorSpeculator.AttackBehaviors=null; Check(FindMeduziCrawl(actor)==null,"missing behavior list rejected");
            actor.behaviorSpeculator=null; Check(FindMeduziCrawl(actor)==null,"missing speculator rejected");
            Check(FindMeduziCrawl(null)==null,"missing actor rejected");
            var bounded=new AIActor(); var oversized=new Group(); oversized.items.Add(Behavior(source));
            for(int i=0;i<257;i++) oversized.items.Add(new AttackBehaviorBase());
            bounded.behaviorSpeculator.AttackBehaviors.Add(oversized);
            Check(FindMeduziCrawl(bounded)==null,"oversized group rejected");
            bounded.behaviorSpeculator.AttackBehaviors.Clear();
            bounded.behaviorSpeculator.AttackBehaviors.Add(Behavior(source));
            for(int i=0;i<257;i++) bounded.behaviorSpeculator.AttackBehaviors.Add(new AttackBehaviorBase());
            Check(FindMeduziCrawl(bounded)==null,"total traversal bounded");
            source.renderer.sharedMaterial=new Material(); source.renderer.sharedMaterial.SetFloat("_ReflectionYOffset",7f);
            var part=new BossChildView {path="$etgm-meduzi/crawl/",source=source,sprite=new tk2dSprite()};
            ApplyMeduziCrawlMaterial(part);
            Check(part.material!=null && part.material!=source.renderer.sharedMaterial,"owns crawl material");
            Check(part.material.values["_ReflectionYOffset"]==1000f,"native reflection offset applied");
            Check(source.renderer.sharedMaterial.values["_ReflectionYOffset"]==7f,"source material unchanged");
            Check(part.sprite.renderer.sharedMaterial==part.material && part.sprite.OverrideMaterialMode==tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE,"pure sprite gets native material mode");
            Material own=part.material; ApplyMeduziCrawlMaterial(part); Check(part.material==own,"material reused per view");
            var other=new BossChildView {path="$etgm-meduzi/crawl/",source=source,sprite=new tk2dSprite()}; ApplyMeduziCrawlMaterial(other);
            Check(other.material!=part.material,"replicas do not share owned material");
            other.path="ordinary"; other.material=null; ApplyMeduziCrawlMaterial(other); Check(other.material==null,"ordinary material unchanged");
            other.path="$etgm-meduzi/crawl/"; other.sprite=null; ApplyMeduziCrawlMaterial(other); Check(other.material==null,"hidden uncreated view allocates nothing");
            other.sprite=new tk2dSprite(); source.renderer.sharedMaterial=new Material(); ApplyMeduziCrawlMaterial(other);
            Check(other.material==null,"unknown shader not silently modified");
            Console.WriteLine("MEDUZI_CRAWL checks="+checks+" failures="+failures);
            return failures==0 ? 0 : 1;
        }
    }
}
