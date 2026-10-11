using System;
using System.Collections.Generic;
public sealed class Transform {
    public string name;
    public Transform parent;
    public List<Transform> children = new List<Transform>();
    public int GetSiblingIndex() { return parent == null ? 0 : parent.children.IndexOf(this); }
    public Transform GetChild(int i) { return children[i]; }
}
public sealed class tk2dSpriteCollectionData { public string name; }
public sealed class tk2dBaseSprite { public Transform transform; public tk2dSpriteCollectionData Collection; public bool IsOutlineSprite; }
public sealed class tk2dSpriteAnimator { public tk2dBaseSprite sprite; }
public sealed class AIAnimator { public tk2dBaseSprite sprite; }
public sealed class HighPriestIntroDoer { public AIAnimator head; }
public sealed class GameObject {
    public T[] GetComponentsInChildren<T>(bool inactive) where T:class { return new T[0]; }
}
public sealed class BossStatuesIntroDoer { public List<GameObject> eyeVfx; }
public sealed class BossStatueController {
    public tk2dSpriteAnimator landVfx, attackVfx;
    public T GetComponentInParent<T>() where T:class { return null; }
}
public sealed class AIActor {
    public string EnemyGuid = "statue";
    public Transform transform = new Transform { name="statue" };
    public tk2dBaseSprite sprite;
    public BossStatueController controller;
    public HighPriestIntroDoer priest;
    public List<tk2dBaseSprite> descendants = new List<tk2dBaseSprite>();
    public T GetComponent<T>() where T:class { return priest as T ?? controller as T; }
    public T[] GetComponentsInChildren<T>(bool includeInactive) where T:class {
        if (!includeInactive) throw new Exception("inactive authored parts must remain discoverable");
        List<T> result = new List<T>(); foreach(var s in descendants) result.Add(s as T); return result.ToArray();
    }
}
public partial class EtgMultiplayerPlugin {
    // This suite covers statue identity; the Meduzi resolver is exercised with
    // its real source by MeduziCrawlTests, not by this unrelated dependency stub.
    private static tk2dBaseSprite FindMeduziCrawl(AIActor actor) { return null; }
    // The Mine Flayer countdown resolver is exercised with its real source by the
    // MineFlayer visual suite; a stub keeps this suite independent of that file.
    private static tk2dBaseSprite FindMineFlayerCountdown(AIActor actor) { return null; }
    private static int checks, failures;
    private static void Check(bool value, string label) { checks++; if(!value) { failures++; Console.WriteLine("FAIL " + label); } }
    private static tk2dBaseSprite Sprite(AIActor actor, string name) {
        Transform t = new Transform { name=name, parent=actor.transform }; actor.transform.children.Add(t);
        tk2dBaseSprite s = new tk2dBaseSprite { transform=t }; actor.descendants.Add(s); return s;
    }
    public static int Main() {
        AIActor actor = new AIActor();
        tk2dBaseSprite body=Sprite(actor,"body"), land=Sprite(actor,"effect"), attack=Sprite(actor,"effect");
        actor.controller = new BossStatueController {
            landVfx=new tk2dSpriteAnimator { sprite=land }, attackVfx=new tk2dSpriteAnimator { sprite=attack } };
        List<tk2dBaseSprite> before = BossChildSources(actor);
        string bodyPath=BossChildSourcePath(body, actor), landPath=BossChildSourcePath(land,actor), attackPath=BossChildSourcePath(attack,actor);
        Check(before.Count==3 && before.Contains(body) && before.Contains(land) && before.Contains(attack), "attached serialized effects appear exactly once");
        Check(landPath!=attackPath, "same-named effects have distinct semantic identities");
        Transform vfxRoot = new Transform { name="global-vfx" };
        actor.descendants.Remove(land); actor.descendants.Remove(attack);
        land.transform.parent=vfxRoot; attack.transform.parent=vfxRoot;
        vfxRoot.children.Add(attack.transform); vfxRoot.children.Add(land.transform);
        List<tk2dBaseSprite> after=BossChildSources(actor);
        Check(after.Count==3 && after.Contains(land) && after.Contains(attack), "detached native land and attack references remain mapped");
        Check(BossChildSourcePath(land,actor)==landPath && BossChildSourcePath(attack,actor)==attackPath,
            "serialized effect identity survives native reparent and sibling reorder");
        Check(BossChildSourcePath(body,actor)==bodyPath && bodyPath=="body[0]/", "ordinary child keeps hierarchy identity");
        Check(actor.descendants.Count==1 && land.transform.parent==vfxRoot && attack.transform.parent==vfxRoot,
            "enumeration does not modify native hierarchy or activate gameplay");
        AIActor other = new AIActor(); tk2dBaseSprite otherBody=Sprite(other,"body");
        List<tk2dBaseSprite> otherParts=BossChildSources(other);
        Check(otherParts.Count==1 && otherParts[0]==otherBody && !otherParts.Contains(land), "unrelated actor never acquires global detached effects");
        actor.controller.attackVfx=null;
        Check(BossChildSources(actor).Count==2, "missing serialized effect is not guessed from global name");
        actor.controller.landVfx.sprite=null;
        Check(BossChildSources(actor).Count==1, "destroyed effect reference is skipped");
        actor.controller.landVfx=null;
        Check(BossChildSources(actor).Count==1, "null animator reference is skipped");
        AIActor priest = new AIActor { EnemyGuid="high-priest" };
        tk2dBaseSprite priestBody=Sprite(priest,"body"), head=Sprite(priest,"head"), amulet=Sprite(priest,"amulet");
        priest.sprite = priestBody;
        amulet.Collection = new tk2dSpriteCollectionData { name="Boss_High_Priest_Collection" };
        priest.priest = new HighPriestIntroDoer { head=new AIAnimator { sprite=head } };
        List<tk2dBaseSprite> priestParts=BossChildSources(priest);
        Check(priestParts.Count==2 && priestParts.Contains(head) && priestParts.Contains(amulet) && !priestParts.Contains(priestBody),
            "exact authored priest head and amulet are mirrored");
        Check(BossChildSourcePath(amulet,priest)=="$etgm-high-priest/amulet/",
            "priest amulet has its own semantic identity");
        Check(BossChildSourcePath(head,priest)=="$etgm-high-priest/head/",
            "priest head keeps distinct identity from amulet");
        string headPath=BossChildSourcePath(head,priest);
        priest.descendants.Remove(head); head.transform.parent=vfxRoot;
        Check(BossChildSources(priest).Count==2 && BossChildSources(priest).Contains(head),
            "detached priest head remains mapped");
        Check(BossChildSourcePath(head,priest)==headPath && headPath=="$etgm-high-priest/head/",
            "priest head identity survives native reparent");
        // A sibling on the same collection must never be mistaken for the amulet: the
        // authored name is the identity anchor, not merely the collection.
        tk2dBaseSprite helper = Sprite(priest,"amulet helper");
        helper.Collection = new tk2dSpriteCollectionData { name="Boss_High_Priest_Collection" };
        Check(!BossChildSources(priest).Contains(helper),
            "same-collection sibling is not captured as the amulet");
        // A same-named child that is not on the boss collection (e.g. a helper or a
        // foreign clone) must never be captured as the authored amulet.
        tk2dBaseSprite impostor = Sprite(priest,"amulet");
        impostor.Collection = new tk2dSpriteCollectionData { name="Shadow_Collection" };
        List<tk2dBaseSprite> withImpostor = BossChildSources(priest);
        Check(withImpostor.Count==2 && withImpostor.Contains(amulet) && !withImpostor.Contains(impostor),
            "off-collection amulet impostor is rejected by identity");
        priest.descendants.Remove(helper);
        impostor.Collection = null;
        Check(BossChildSources(priest).Count==2, "amulet with null collection is not captured");
        priest.descendants.Remove(amulet); amulet.Collection = null;
        priest.priest.head.sprite=null;
        priest.priest.head=null;
        Check(BossChildSources(priest).Count==0, "null priest animator is safe with amulet removed");
        AIActor mimic = new AIActor { EnemyGuid="9189f46c47564ed588b9108965f975c9" };
        tk2dBaseSprite mimicBody=Sprite(mimic,"body");
        Transform leftVfx = new Transform { name="left eye vfx", parent=mimic.transform };
        Transform rightVfx = new Transform { name="right eye vfx", parent=mimic.transform };
        mimic.transform.children.Add(leftVfx); mimic.transform.children.Add(rightVfx);
        tk2dBaseSprite leftEye = new tk2dBaseSprite { transform=new Transform { name="Eye Fire", parent=leftVfx } };
        tk2dBaseSprite rightEye = new tk2dBaseSprite { transform=new Transform { name="Eye Fire", parent=rightVfx } };
        leftVfx.children.Add(leftEye.transform); rightVfx.children.Add(rightEye.transform);
        mimic.descendants.Add(leftEye); mimic.descendants.Add(rightEye);
        Check(BossChildSourcePath(leftEye,mimic)=="left eye vfx[0]/Eye Fire[0]/" &&
            BossChildSourcePath(rightEye,mimic)=="right eye vfx[0]/Eye Fire[0]/",
            "same-named children under distinct parents keep distinct hierarchy identity");
        Check(!BossChildSourcePath(mimicBody,mimic).StartsWith("$etgm-"),
            "mimic body and eye children use ordinary hierarchy identity");
        CannonbalrogEyes();
        Console.WriteLine("checks="+checks+" failures="+failures);
        return failures==0 ? 0 : 1;
    }
    private static void CannonbalrogEyes() {
        AIActor actor = new AIActor { EnemyGuid="5e0af7f7d9de4755a68d2fd3bbc15df4" };
        tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData { name="Boss_Giant_Powderskull_Collection" };
        tk2dBaseSprite left=Sprite(actor,"left eye"), right=Sprite(actor,"right eye");
        left.Collection=right.Collection=collection;
        actor.sprite=Sprite(actor,"body"); actor.sprite.Collection=collection;
        tk2dBaseSprite transient=Sprite(actor,"EyeFlash"); transient.Collection=collection;
        List<tk2dBaseSprite> eyes=BossChildSources(actor);
        Check(eyes.Count==2 && eyes[0]==left && eyes[1]==right,
            "Cannonbalrog exact authored pair excludes body and transient effects");
        Check(BossChildSourcePath(left,actor)=="$etgm-cannonbalrog/left-eye/" &&
            BossChildSourcePath(right,actor)=="$etgm-cannonbalrog/right-eye/",
            "Cannonbalrog eye semantic identities are distinct");
        actor.descendants.Reverse();
        eyes=BossChildSources(actor);
        Check(eyes.Count==2 && eyes[0]==left && eyes[1]==right,
            "Cannonbalrog eye ordering ignores enumeration order");
        tk2dBaseSprite impostor=Sprite(actor,"left eye"); impostor.Collection=collection;
        Check(BossChildSources(actor).Count==0, "ambiguous Cannonbalrog left eye rejects complete map");
        impostor.transform.name="right eye";
        Check(BossChildSources(actor).Count==0, "ambiguous Cannonbalrog right eye rejects complete map");
        impostor.Collection=new tk2dSpriteCollectionData { name="Other_Collection" };
        Check(BossChildSources(actor).Count==2, "foreign collection cannot impersonate Cannonbalrog eye");
        impostor.Collection=collection; impostor.transform.parent=new Transform { name="nested" };
        Check(BossChildSources(actor).Count==2, "nested effect cannot impersonate Cannonbalrog eye");
        impostor.transform.parent=actor.transform; impostor.IsOutlineSprite=true;
        Check(BossChildSources(actor).Count==2, "outline cannot impersonate Cannonbalrog eye");
        actor.descendants.Remove(impostor);
        actor.descendants.Add(left);
        Check(BossChildSources(actor).Count==2, "same Cannonbalrog reference is not ambiguous");
        actor.descendants.Remove(left);
        right.Collection=null;
        Check(BossChildSources(actor).Count==0, "missing Cannonbalrog collection refuses partial pair");
        right.Collection=collection; right.transform.name="right eye helper";
        Check(BossChildSources(actor).Count==0, "missing exact Cannonbalrog name refuses partial pair");
        right.transform.name="right eye"; right.transform.parent=null;
        Check(BossChildSources(actor).Count==0, "detached unknown Cannonbalrog eye refuses partial pair");
        right.transform.parent=actor.transform; actor.sprite=left;
        Check(BossChildSources(actor).Count==0, "Cannonbalrog root sprite cannot impersonate eye");
        actor.sprite=null; actor.descendants.Add(null);
        Check(BossChildSources(actor).Count==2, "missing unrelated Cannonbalrog descendant ignored");
    }
}
