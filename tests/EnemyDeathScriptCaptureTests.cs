using System;
using System.Collections;
using System.Collections.Generic;

public class NativeObject
{
    public bool destroyed;
    public static bool operator ==(NativeObject first, NativeObject second)
    {
        bool firstNull = ReferenceEquals(first, null) || first.destroyed;
        bool secondNull = ReferenceEquals(second, null) || second.destroyed;
        return firstNull || secondNull ? firstNull == secondNull : ReferenceEquals(first, second);
    }
    public static bool operator !=(NativeObject first, NativeObject second) { return !(first == second); }
    public override bool Equals(object other) { return ReferenceEquals(this, other); }
    public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
}
public class GameObject
{
    public Projectile projectile;
    public T GetComponent<T>() where T : class { return projectile as T; }
}
public class Projectile : NativeObject
{
    public string name;
    public GameObject gameObject;
    public object Owner;
    public Sprite sprite;
}
public class Sprite { public object Collection; public int spriteId; }
public class AIActor : NativeObject
{
    public string EnemyGuid = "ordinary", name = "actor";
    public AIBulletBank bulletBank;
}
public class AIBulletBank : NativeObject
{
    public class Entry { public string Name; public GameObject BulletObject; }
    public AIActor aiActor;
    public bool lotj, statue;
    public string name = "bank";
    public List<Entry> Bullets = new List<Entry>();
    public Entry GetBullet(string bulletName) { return Bullets.Find(entry => entry.Name == bulletName); }
    public int GetInstanceID() { return GetHashCode(); }
}
public class BulletScriptSource { public AIBulletBank BulletManager; }
public static class BraveTime { public static float ScaledTimeSinceStartup; }
namespace UnityEngine
{
    public static class Random { public static float Range(float minimum, float maximum) { return minimum; } }
}
namespace Brave.BulletScript
{
    public class Bullet { public Projectile Projectile; public string BankName; }
    public struct Direction { public Direction(float value) { } }
    public struct Speed { public Speed(float value) { } }
    public struct Offset { public Offset(float distance, float vertical, float angle, string name) { } }
    public class Script
    {
        public Action Fired;
        protected virtual IEnumerator Top() { return null; }
        public IEnumerator Run() { return Top(); }
        protected float RandomAngle() { return 0; }
        protected int Wait(int frames) { return frames; }
        protected void Fire(Offset offset, Direction direction, Speed speed, Bullet bullet) { Fired(); }
    }
}
public class SpeedChangingBullet : Brave.BulletScript.Bullet { public SpeedChangingBullet(float speed, int frames) { } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true;
        private int hostFloorCounter = 3;
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private sealed class EnemyVfxDyingBody { public AIActor actor; public float until; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<ushort, EnemyVfxDyingBody> enemyVfxDying = new Dictionary<ushort, EnemyVfxDyingBody>();
        private readonly Dictionary<AIBulletBank, int> enemyScriptOwners = new Dictionary<AIBulletBank, int>();
        private readonly HashSet<int> meduziBankCaptureLogs = new HashSet<int>();
        private readonly List<int> capturedOwners = new List<int>();
        private readonly List<ushort> capturedTemplates = new List<ushort>();
        private int trapCalls;
        private bool TryCaptureForgeHammerProjectile(AIBulletBank bank, string name, GameObject created) { return false; }
        private bool IsLotJBank(AIBulletBank bank) { return bank.lotj; }
        private static bool IsStatueRootBank(AIBulletBank bank) { return bank.statue; }
        private void HandleTrapBankProjectile(AIBulletBank bank, string name, GameObject created, bool lotj) { trapCalls++; }
        private void LogBoth(string text) { }
        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template, byte module, byte variant)
        {
            capturedOwners.Add(owner);
            capturedTemplates.Add(template);
        }
        private static Projectile Shot(string name)
        {
            var shot = new Projectile { name = name };
            shot.gameObject = new GameObject { projectile = shot };
            return shot;
        }
        private static AIActor Actor()
        {
            var actor = new AIActor();
            actor.bulletBank = new AIBulletBank { aiActor = actor };
            actor.bulletBank.Bullets.Add(new AIBulletBank.Entry { Name = "flash", BulletObject = Shot("flash").gameObject });
            actor.bulletBank.Bullets.Add(new AIBulletBank.Entry { Name = "chain", BulletObject = Shot("chain").gameObject });
            return actor;
        }
        private static BulletScriptSource TemporarySource(AIActor actor)
        {
            return new BulletScriptSource { BulletManager = new AIBulletBank {
                aiActor = actor, Bullets = new List<AIBulletBank.Entry>(actor.bulletBank.Bullets) } };
        }
        private static void Emit(BulletScriptSource source, string name)
        {
            EnemyBankProjectileCreated(source.BulletManager, name, Shot(name + "(Clone)").gameObject);
        }
        private static int checks, failures;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + label); }
        }
        public static int Main()
        {
            var host = Instance = new EtgMultiplayerPlugin();
            var actor = Actor();
            host.enemyStates[7] = new EnemyState { actor = actor, floor = 3 };
            var source = TemporarySource(actor);
            EnemyBulletScriptInitializing(source);
            Emit(source, "flash");
            Check(host.capturedOwners.Count == 1 && host.capturedOwners[0] == 7, "live actor temporary bank capture");
            host.enemyStates.Clear();
            host.enemyVfxDying[7] = new EnemyVfxDyingBody { actor = actor, until = 8 };
            Emit(source, "chain");
            Check(host.capturedOwners.Count == 2 && host.capturedTemplates[1] == 1, "registered script survives alive-table removal");

            var eventSource = TemporarySource(actor);
            EnemyBulletScriptInitializing(eventSource);
            int before = host.capturedOwners.Count;
            Emit(eventSource, "flash");
            Check(host.capturedOwners.Count == before + 1 && host.capturedOwners[before] == 7,
                "death animation fire event starts after alive-table removal");
            before = host.capturedOwners.Count;
            EnemyBankProjectileCreated(actor.bulletBank, "chain", Shot("chain(Clone)").gameObject);
            Check(host.capturedOwners.Count == before + 1, "dying actor direct bank remains capturable");

            before = host.capturedOwners.Count;
            var nativeBloodbulon = new BloodbulonDeathBurst1 { Fired = delegate { Emit(eventSource, "flash"); } };
            IEnumerator nativeBurst = nativeBloodbulon.Run();
            Check(nativeBurst.MoveNext(), "native bloodbulon script yields after initial emission");
            actor.destroyed = true;
            host.enemyVfxDying.Clear();
            int waits = 1;
            while (nativeBurst.MoveNext()) waits++;
            Check(waits == 20 && host.capturedOwners.Count == before + 80,
                "native bloodbulon twenty-frame burst retains all eighty captures after destruction");
            before = host.capturedOwners.Count;
            for (int ring = 0; ring < 12; ring++) Emit(eventSource, "chain");
            Check(host.capturedOwners.Count == before + 12, "executioner delayed ring retains template index");
            Check(host.capturedTemplates[host.capturedTemplates.Count - 1] == 1, "late ring uses original bank template");
            before = host.capturedOwners.Count;
            MeduziBulletSpawned(eventSource.BulletManager, new Brave.BulletScript.Bullet {
                BankName = "chain", Projectile = Shot("chain(Clone)") });
            Check(host.capturedOwners.Count == before + 1, "native bullet callback survives destroyed actor");

            eventSource.BulletManager.destroyed = true;
            EnemyBulletScriptDestroyed(eventSource);
            Check(!host.enemyScriptOwners.ContainsKey(eventSource.BulletManager), "source destruction removes destroyed Unity bank reference");
            EnemyBulletScriptDestroyed(new BulletScriptSource());
            host.ClearCapturedScriptOwners();
            Check(host.enemyScriptOwners.Count == 0, "projectile reset clears temporary provenance");

            host = Instance = new EtgMultiplayerPlugin();
            actor = Actor();
            host.enemyVfxDying[0] = new EnemyVfxDyingBody { actor = actor, until = 8 };
            source = TemporarySource(actor);
            EnemyBulletScriptInitializing(source);
            actor.destroyed = true;
            Emit(source, "flash");
            Check(host.capturedOwners.Count == 1 && host.capturedOwners[0] == 0, "wire owner zero remains valid");

            host = Instance = new EtgMultiplayerPlugin();
            actor = Actor();
            host.enemyStates[9] = new EnemyState { actor = actor, floor = 3 };
            EnemyBulletScriptInitializing(new BulletScriptSource { BulletManager = actor.bulletBank });
            Check(host.enemyScriptOwners.Count == 0, "ordinary root bank needs no temporary provenance");
            source = TemporarySource(actor);
            host.IsClient = true;
            EnemyBulletScriptInitializing(source);
            Emit(source, "flash");
            Check(host.enemyScriptOwners.Count == 0 && host.capturedOwners.Count == 0, "client does not publish native death bullets");
            host.IsClient = false;
            host.hosting = false;
            EnemyBulletScriptInitializing(source);
            Check(host.enemyScriptOwners.Count == 0, "inactive host does not retain temporary bank");
            host.hosting = true;
            host.sessionStarted = false;
            EnemyBulletScriptInitializing(source);
            Check(host.enemyScriptOwners.Count == 0, "outside session does not retain temporary bank");
            host.sessionStarted = true;
            host.enemyStates.Clear();
            Emit(source, "flash");
            Check(host.capturedOwners.Count == 0, "unnetworked actor not assigned an invented owner");
            host.enemyStates[9] = new EnemyState { actor = actor, floor = 2 };
            EnemyBulletScriptInitializing(source);
            Check(host.enemyScriptOwners.Count == 0, "old floor owner is not bound");
            host.enemyStates.Clear();
            host.enemyVfxDying[9] = new EnemyVfxDyingBody { actor = actor, until = 1 };
            BraveTime.ScaledTimeSinceStartup = 2;
            EnemyBulletScriptInitializing(source);
            Check(host.enemyScriptOwners.Count == 0, "expired dying identity is not reused");
            source.BulletManager.aiActor = null;
            Emit(source, "flash");
            Check(host.trapCalls == 1, "unbound ownerless bank keeps existing trap route");
            source.BulletManager.lotj = true;
            Emit(source, "flash");
            source.BulletManager.lotj = false;
            source.BulletManager.statue = true;
            Emit(source, "flash");
            Check(host.trapCalls == 3, "lotj and statue bank classification retained");
            Console.WriteLine("RESULT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
