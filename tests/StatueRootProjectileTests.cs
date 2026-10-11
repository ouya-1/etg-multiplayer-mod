using System;
using System.Collections.Generic;
public class GameObject { public string name; public Projectile projectile; public bool destroyed; public T GetComponent<T>() where T:class { return projectile as T; } }
public class Projectile { public GameObject gameObject; public Sprite sprite; public object Owner; public Rigidbody specRigidbody=new Rigidbody(); }
public class Sprite { public tk2dSpriteCollectionData Collection; public int spriteId; }
public class tk2dSpriteCollectionData { public string name; }
public class Rigidbody { public bool enabled=true; }
public class AIActor { }
public class CartTurretController { }
public class SimpleTurretController { }
public class BossStatuesController { public AIBulletBank bulletBank; }
public class AIBulletBank {
    public class Entry { public string Name; public GameObject BulletObject; }
    public string name="root-bank"; public AIActor aiActor; public object gameActor;
    public BossStatuesController root, parentRoot; public bool cart, lotj;
    public List<Entry> Bullets=new List<Entry>();
    public Entry GetBullet(string name) { return Bullets.Find(delegate(Entry e){return e.Name==name;}); }
    public T GetComponent<T>() where T:class { return root as T; }
    public T GetComponentInParent<T>() where T:class {
        return typeof(T)==typeof(BossStatuesController) ? parentRoot as T : cart ? new CartTurretController() as T : null;
    }
}
public static class Time { public static float unscaledTime; }
namespace UnityEngine { public static class Object {
    public static AIBulletBank[] banks=new AIBulletBank[0];
    public static T[] FindObjectsOfType<T>() { return (T[])(object)banks; }
    public static void Destroy(GameObject value) { value.destroyed=true; }
} }
public partial class EtgMultiplayerPlugin {
    public static EtgMultiplayerPlugin Instance;
    private bool sessionStarted=true, hosting=true, IsClient;
    private const int TrapOwnerFamily=0xffff, TrapBulletTemplateCapacity=1024;
    private const float TrapAuthorityWindowSeconds=5f, TrapBulletIndexCooldownSeconds=1f;
    private float trapAuthoritySeenAt=-100f, trapBulletIndexNextScanAt;
    private long clientTrapSuppressSkipped,clientTrapSuppressed,clientTrapAuthorityActives,clientTrapReplicas,hostTrapShots,trapBulletIndexScans;
    private int trapBulletIndexEntries;
    private bool scanAllowed=true;
    private readonly Dictionary<uint,Projectile> trapBulletTemplates=new Dictionary<uint,Projectile>();
    private readonly List<string> messages=new List<string>();
    private int captures, capturedOwner; private ushort capturedTemplate; private byte capturedKind,capturedModule,capturedVariant;
    private AIActor ordinaryOwner;
    private bool IsLotJBank(AIBulletBank bank) { return bank.lotj; }
    private bool TryFindEnemyActor(AIActor actor,out int owner) { owner=23; return actor==ordinaryOwner; }
    private bool EnvironmentScanAllowed() { return scanAllowed; }
    private void TrapAuthorityLog(string channel,string message) { messages.Add(channel+":"+message); }
    private void RegisterHostProjectile(Projectile shot,int owner,byte kind,ushort template,byte module,byte variant) {
        if(shot==null)return; captures++; capturedOwner=owner; capturedKind=kind; capturedTemplate=template; capturedModule=module; capturedVariant=variant;
    }
    private static GameObject Bullet(string name) {
        GameObject g=new GameObject { name=name }; g.projectile=new Projectile { gameObject=g,
            sprite=new Sprite { Collection=new tk2dSpriteCollectionData { name="native-bullets" },spriteId=7 } }; return g;
    }
    private static int checks,failures;
    private static void Check(bool value,string label) { checks++; if(!value){failures++;Console.WriteLine("FAIL "+label);} }
    public static int Main() {
        EtgMultiplayerPlugin p=Instance=new EtgMultiplayerPlugin();
        GameObject prefab=Bullet("native-statue-ring"),shot=Bullet("native-statue-ring(Clone)");
        AIBulletBank root=new AIBulletBank { gameActor=new object() };
        root.root=new BossStatuesController { bulletBank=root };
        root.Bullets.Add(new AIBulletBank.Entry { Name="ring",BulletObject=prefab });
        Check(IsStatueRootBank(root),"exact authored root bank is recognized despite GameActor");
        AIBulletBank child=new AIBulletBank { parentRoot=root.root,gameActor=new object() };
        Check(!IsStatueRootBank(child),"child bank is not the authored root bank");
        AIBulletBank wrong=new AIBulletBank { root=root.root };
        Check(!IsStatueRootBank(wrong) && !IsStatueRootBank(null),"component presence cannot replace exact bank identity");
        shot.projectile.Owner=root.gameActor;
        EnemyBankProjectileCreated(root,"ring",shot);
        uint hash=TrapBulletResourceHash(prefab);
        Check(p.captures==1 && p.capturedOwner==TrapOwnerFamily && p.capturedKind==0
            && ((uint)p.capturedTemplate|((uint)p.capturedModule<<16)|((uint)p.capturedVariant<<24))==hash,
            "native root shot reaches shared bank fingerprint transport");
        Check(shot.projectile.Owner==root.gameActor && shot.projectile.specRigidbody.enabled && !shot.destroyed,
            "host capture preserves native owner projectile and physics");
        Check(p.messages.Exists(delegate(string s){return s.Contains("Kill Pillars root bullet");}),
            "root capture is identified separately from LotJ and turret in logs");
        root.aiActor=new AIActor();
        EnemyBankProjectileCreated(root,"ring",shot);
        Check(p.captures==2,"root classification precedes optional AIActor branch");
        root.aiActor=null;
        p.sessionStarted=false; EnemyBankProjectileCreated(root,"ring",shot);
        Check(p.captures==2,"root capture requires live session"); p.sessionStarted=true;
        p.hosting=false; EnemyBankProjectileCreated(root,"ring",shot);
        Check(p.captures==2,"root capture requires host authority"); p.hosting=true;
        child.Bullets.Add(root.Bullets[0]); EnemyBankProjectileCreated(child,"ring",shot);
        Check(p.captures==2,"unrecognized GameActor banks remain excluded");
        AIBulletBank ordinary=new AIBulletBank { aiActor=new AIActor() };
        ordinary.Bullets.Add(root.Bullets[0]); p.ordinaryOwner=ordinary.aiActor;
        EnemyBankProjectileCreated(ordinary,"ring",shot);
        Check(p.captures==3 && p.capturedOwner==23 && p.capturedTemplate==0,"ordinary enemy bank keeps entity and index transport");
        p.IsClient=true; Time.unscaledTime=10f; UnityEngine.Object.banks=new[] {root};
        Check(p.EnsureTrapBulletIndex() && p.LookupTrapBulletPrefab(hash)==prefab.projectile,
            "client indexes exact root bank with GameActor");
        long scans=p.trapBulletIndexScans;
        Check(!p.EnsureTrapBulletIndex() && p.trapBulletIndexScans==scans,"root indexing retains scan cooldown");
        EnemyBankProjectileCreated(root,"ring",shot);
        Check(!shot.destroyed && p.captures==3,"client cannot suppress without observed host authority");
        p.trapAuthoritySeenAt=10f; p.trapBulletTemplates.Clear();
        EnemyBankProjectileCreated(root,"ring",shot);
        Check(!shot.destroyed && p.clientTrapSuppressSkipped==1,"unresolvable root shot remains fail open");
        p.trapBulletTemplates[hash]=prefab.projectile;
        EnemyBankProjectileCreated(root,"ring",shot);
        Check(shot.destroyed && !shot.projectile.specRigidbody.enabled && p.clientTrapSuppressed==1,
            "resolvable authorized root shot suppresses only client duplicate");
        Time.unscaledTime=12f; p.scanAllowed=false;
        Check(!p.EnsureTrapBulletIndex(),"root index does not bypass frame scan budget");
        p.scanAllowed=true; UnityEngine.Object.banks=new[] {child};
        Check(p.EnsureTrapBulletIndex() && p.trapBulletTemplates.Count==0,
            "non-root GameActor bank cannot populate shared index");
        Console.WriteLine("checks="+checks+" failures="+failures);
        return failures==0?0:1;
    }
}
