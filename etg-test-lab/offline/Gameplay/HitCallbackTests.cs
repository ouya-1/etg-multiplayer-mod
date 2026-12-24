using System;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    partial class EtgMultiplayerPlugin
    {
        static class AccessTools
        {
            public static FieldInfo Field(Type type, string name)
            {
                return type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            }
        }
        internal class LongNumericEnumAttribute : Attribute { }
        internal enum CustomSynergyType { Burst = 164, Single = 205, Slow = 310 }
        internal class MonoBehaviour
        {
            public Projectile shot;
            public Gun gun;
            protected TComponent GetComponent<TComponent>() where TComponent : class { return shot as TComponent ?? gun as TComponent; }
        }
        internal partial class Gun
        {
            public PlayerController CurrentOwner = GameManager.Instance.PrimaryPlayer;
            public bool synergy = true;
            public bool OwnerHasSynergy(CustomSynergyType type) { return synergy; }
            public static implicit operator bool(Gun gun) { return gun != null; }
        }
        internal partial class Projectile { public Action<Projectile, SpeculativeRigidbody, bool> OnHitEnemy; }
        public class BasicBeamController { internal Projectile projectile; }
        internal class CollisionData { public SpeculativeRigidbody OtherRigidbody; }
        internal class RadialBurstInterface
        {
            public int count;
            public readonly List<float> spawned = new List<float>();
            public void DoBurst(PlayerController owner, Vector2 position)
            {
                Check(owner == GameManager.Instance.PrimaryPlayer, "burst owner");
                for (int index = 0; index < count; index++) spawned.Add(position.x);
            }
        }
        internal class RadialSlowInterface
        {
            public int calls;
            public void DoRadialSlow(Vector2 position, RoomHandler room)
            {
                Check(position.x == Victim && room != null, "slow target");
                calls++;
            }
        }
        static class UnityEngine
        {
            public static class Random { public static int Range(int min, int max) { throw new InvalidOperationException(); } }
            public static class Object
            {
                public static void Instantiate(GameObject prefab, Vector2 point, int rotation) { throw new InvalidOperationException(); }
                public static GameObject Instantiate(GameObject prefab) { return new GameObject { name = prefab.name }; }
            }
        }
        static class Quaternion { public const int identity = 1; }
        static class LootEngine { public static void SpawnCurrency(Vector2 point, int amount) { throw new InvalidOperationException(); } }
        internal partial class PlayerController
        {
            public Gun CurrentGun;
            public static implicit operator bool(PlayerController player) { return player != null; }
            public void OnLostArmor() { throw new InvalidOperationException("enemy damage reached player armor"); }
            public readonly HealthHaver healthHaver = new HealthHaver { hp = 2f };
            public bool IsGhost, CharacterUsesRandomGuns;
            public Action<PlayerController, float> OnDealtDamage;
            public Action<PlayerController, float, bool, HealthHaver> OnDealtDamageContext;
            public Action<float, bool, HealthHaver> OnAnyEnemyReceivedDamage;
            public Action<PlayerController> OnKilledEnemy;
            public Action<PlayerController, HealthHaver> OnKilledEnemyContext;
            public int m_enemiesKilled, swaps;
            public float m_gunGameDamageThreshold = 200f;
            public int KillsThisRun { get { return m_enemiesKilled; } }
            public void ChangeToRandomGun() { swaps++; }
            public RoomHandler CurrentRoom = new RoomHandler();
            public Vector2 CenterPosition;
        }
        internal partial class HealthHaver
        {
            public string name = "Bullet Kin";
            public bool HasRatchetHealthBar, HasHealthBar;
            public static implicit operator bool(HealthHaver health) { return health != null; }
            public static implicit operator Vector3(HealthHaver health) { return health.specRigidbody.UnitCenter.ToVector3ZisY(); }
            public TComponent GetComponent<TComponent>() where TComponent : class { return specRigidbody as TComponent ?? aiActor as TComponent; }
            public float m_damageCap, m_bossDpsCap, m_recentBossDps;
            public PlayerController m_player;
            public bool NextShotKills, HasCrest, healthIsNumberOfHits, NextDamageIgnoresArmor, isPlayerCharacter;
            public float Armor, minimumHealth, AdjustedMaxHealth = 100000f, AllDamageMultiplier = 1f;
            public float currentHealth { get { return hp; } set { hp = value; } }
            public class ModifyDamageEventArgs { public float InitialDamage, ModifiedDamage; }
            public Action<HealthHaver, ModifyDamageEventArgs> ModifyDamage;
            public float GetCurrentHealthPercentage() { return hp / 3f; }
            public void ApplyHealing(float amount) { hp += amount; }
            public SpeculativeRigidbody specRigidbody { get { return aiActor.specRigidbody; } }
            public HealthHaver transform { get { return this; } }
            public HealthHaver position { get { return this; } }
            public Vector2 XY() { return aiActor.CenterPosition; }
        }
        static partial class Mathf
        {
            public static float Clamp(float value, float min, float max) { return Math.Max(min, Math.Min(max, value)); }
            public static float Min(float left, float right) { return Math.Min(left, right); }
            public static int Min(int left, int right) { return Math.Min(left, right); }
            public static int Max(int left, int right) { return Math.Max(left, right); }
            public static int RoundToInt(float value) { return (int)Math.Round(value); }
        }
        internal class DebrisObject { }
        internal partial class PassiveItem
        {
            protected bool m_pickedUp;
            protected PlayerController Owner;
            public virtual void Pickup(PlayerController player) { m_pickedUp = true; Owner = player; player.passiveItems.Add(this); }
            public virtual DebrisObject Drop(PlayerController player) { player.passiveItems.Remove(this); return new DebrisObject(); }
            protected virtual void OnDestroy() { Owner = null; }
        }
        internal partial struct Vector2 { public Vector3 ToVector3ZisY() { return new Vector3 { x = x, y = y, z = y }; } }
        internal partial class AIActor
        {
            public AIActor sprite;
            public Vector2 WorldBottomCenter;
            public static implicit operator bool(AIActor actor) { return actor != null; }
        }
        internal partial class SpeculativeRigidbody { public Vector2 UnitBottomCenter; }
        internal partial class GameObject
        {
            public TComponent GetComponent<TComponent>() where TComponent : class { return new SimpleHealthBarController() as TComponent; }
        }
        class SimpleHealthBarController
        {
            public void Initialize(SpeculativeRigidbody body, HealthHaver health) { Instance.bars.Add(health); }
        }
        class GameUIRoot
        {
            public static GameUIRoot Instance = new GameUIRoot();
            public void DoDamageNumber(Vector3 position, float height, int amount) { EtgMultiplayerPlugin.Instance.numbers.Add(amount); }
        }
        class MultiTemporaryOrbitalLayer
        {
            public float collisionDamage;
            public int targetNumberOrbitals, starts, ticks;
            public void Initialize(PlayerController owner, GameObject prefab)
            {
                Check(owner == GameManager.Instance.PrimaryPlayer && prefab.name == "blade", "orbital owner");
                starts++;
            }
            public void Update() { ticks++; }
            public void Disconnect() { targetNumberOrbitals = 0; }
        }
        internal class ChallengeModifier { }
        internal class ExplosionData { }
        static class Exploder
        {
            public static void Explode(Vector2 point, ExplosionData explosion, Vector2 direction) { Instance.explosions++; }
        }
        int explosions;
        readonly List<int> numbers = new List<int>();
        readonly List<HealthHaver> bars = new List<HealthHaver>();
        int bloodthirst, katana;
        void TryCreditClientBloodthirstKill(PlayerController local, int id) { bloodthirst++; }
        void TryTriggerClientKatanaChainExplosion(PlayerController local, HealthHaver target) { katana++; }
        void Receive(byte[] ack)
        {
            HitTicket previous = combatHitScope.Ack;
            combatHitScope.BeginAck(CaptureHitAck(BitConverter.ToUInt32(ack, 8)));
            ClientConfirmedHitCallbacksPrefix(this, ack);
            HandleEnemyHitAck(ack);
            combatHitScope.RestoreAck(previous);
        }
        void Contact(Projectile shot, AIActor actor, float damage)
        {
            actor.healthHaver.ApplyDamage(damage, Vector2.zero, "primaryplayer", CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
            if (shot.OnHitEnemy == null) return;
            shot.OnHitEnemy(shot, actor.specRigidbody, actor.healthHaver.IsDead);
            ClientOnKilledSynergyHitPostfix((OnKilledEnemySynergyProcessor)shot.component, shot, actor.specRigidbody, actor.healthHaver.IsDead);
        }
        void KillCase(int gunId, bool held, string mode, List<string> failures)
        {
            Time.time = mode == "boundary" ? 6f : 6.01f;
            Time.unscaledTime = 1f;
            OnKilledSynergyLastActiveTimeField.SetValue(null, 0f);
            bool beam = gunId != 444;
            Projectile shot = new Projectile { PossibleSourceGun = new Gun { PickupObjectId = gunId }, AppliesFire = held };
            OnKilledEnemySynergyProcessor processor = new OnKilledEnemySynergyProcessor {
                shot = shot, DoesRadialBurst = beam, DoesRadialSlow = !beam, UsesCooldown = !beam, Cooldown = 6f,
                SynergyToCheck = !beam ? CustomSynergyType.Slow : gunId == 100 ? CustomSynergyType.Burst : CustomSynergyType.Single,
                RadialBurst = new RadialBurstInterface { count = gunId == 100 ? 20 : 1 }, RadialSlow = new RadialSlowInterface(),
                TriggersEvenOnJustDamagedEnemy = mode == "on-damage" };
            if (mode != "red")
            {
                shot.component = processor;
                processor.GetType().GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(processor, null);
            }
            int firstId = mode == "zero" ? 0 : Victim;
            AIActor first = Register(firstId);
            object scope = null;
            KillSynergyCollision previous = null;
            if (beam)
            {
                BasicBeamController controller = new BasicBeamController { projectile = shot };
                DevolverBeamPrefix(controller, ref scope);
                KillSynergyCollision.BeamPrefix(controller, out previous);
            }
            else
            {
                KillSynergyCollision.Prefix(shot, new CollisionData { OtherRigidbody = first.specRigidbody }, out previous);
                scope = BeginDevolverScope(shot, collision: true);
            }
            Contact(shot, first, 8f);
            if (beam) Contact(shot, Register(Victim + 1), 8f);
            DevolverScopeFinalizer(scope);
            KillSynergyCollision.Finalizer(previous);
            Check(hits.Count == (beam ? 2 : 1), "direct hit tickets");
            uint sequence = BitConverter.ToUInt32(hits[0], 12);
            Check((pendingEnemyHits[sequence].poolIndex < 0) == held, "held vs pooled");
            if (mode == "revoked") shot.PossibleSourceGun.synergy = false;
            if (mode == "expired") Time.unscaledTime += 2.01f;
            else Time.unscaledTime += 2f;
            if (mode == "lease")
            {
                HitTicket old = CaptureHitAck(sequence);
                RetireIfCurrent(old);
                combatProgress.RestorePublishedHitSequence(sequence - 1);
                first.healthHaver.ApplyDamage(8f, Vector2.zero, "primaryplayer", CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
                Check(CaptureHitAck(sequence).lease != old.lease, "lease recycled");
                TryTriggerClientOnKilledSynergy(shot.Owner, first.healthHaver, Victim, old);
            }
            bool second = mode == "second";
            if (beam) Receive(BuildHitAck(BitConverter.ToUInt32(hits[1], 12), Victim + 1, 8f, second ? 0f : 7f));
            byte[] ack = BuildHitAck(sequence, firstId, 8f, mode == "dot" || second ? 7f : 0f, 8f);
            Receive(ack);
            Receive(ack);
            if (mode == "dot") Receive(BuildHitAck(sequence, Victim, 1f, 0f));
            int expected = mode == "fatal" || second || mode == "zero" ? (gunId == 100 ? 20 : 1) : mode == "on-damage" ? 1 : 0;
            int actual = beam ? processor.RadialBurst.spawned.Count : processor.RadialSlow.calls;
            Console.WriteLine("kill {0} held={1} {2}: {3}/{4}", gunId, held, mode, actual, expected);
            if (actual != expected || processor.RadialBurst.spawned.Exists(point => point != (second ? Victim + 1 : firstId)))
                failures.Add(gunId + "/" + held + "/" + mode);
        }
        static void PersonalCase(string mode, bool deferred, List<string> failures)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
            GameManager manager = GameManager.Instance;
            PlayerController player = manager.PrimaryPlayer;
            player.CharacterUsesRandomGuns = true;
            player.m_enemiesKilled = 4;
            if (mode == "full") player.healthHaver.hp = 3f;
            RegenerationPassiveItem regen = new RegenerationPassiveItem { PickupObjectId = 285, RequiredDamage = 1200f };
            regen.Pickup(player);
            player.OnDealtDamage(player, 1194f);
            float personal = 0, context = 0, all = 0;
            player.OnDealtDamage += delegate(PlayerController owner, float damage) { personal += damage; };
            player.OnDealtDamageContext += delegate(PlayerController owner, float damage, bool fatal, HealthHaver target) { context += damage; };
            player.OnAnyEnemyReceivedDamage += delegate(float damage, bool fatal, HealthHaver target) { all += damage; };
            client.Contact(new Projectile(), client.Register(Victim), 8f);
            bool retired = mode == "retired";
            if (retired) client.enemyStates.Remove(Victim);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            HealthHaver enemy = host.Register(Victim).healthHaver;
            enemy.hp = mode == "exact" ? 8f : mode == "alive" ? 12f : 2f;
            if (mode == "cap") enemy.m_damageCap = 4f;
            if (mode == "dps") { enemy.m_bossDpsCap = 3f; enemy.m_recentBossDps = 3f; }
            if (mode == "immune") enemy.IsVulnerable = false;
            if (mode == "modified")
            {
                enemy.AllDamageMultiplier = 0.5f;
                enemy.ModifyDamage += delegate(HealthHaver target, HealthHaver.ModifyDamageEventArgs value) { value.ModifiedDamage = value.InitialDamage + 3f; };
            }
            if (mode == "armor") enemy.Armor = 1f;
            if (mode == "immune-dps") { enemy.m_bossDpsCap = 2f; enemy.m_recentBossDps = 6f; }
            if (deferred) host.hostHitBudget = 0;
            float expected = mode == "cap" ? 4f : mode == "dps" ? 6f : mode == "modified" ? 7f
                : mode == "immune" || mode == "armor" || mode == "immune-dps" ? 0f : 8f;
            float applied = Math.Min(enemy.hp, expected);
            host.HandleEnemyHit(client.hits[0], host.manualPeer, host.remotePlayers[Shooter]);
            if (deferred) host.DrainHitRecords(1);
            host.HandleEnemyHit(client.hits[0], host.manualPeer, host.remotePlayers[Shooter]);
            host.CheckReplay(client.hits[0]);
            Check(host.broadcasts.Count == (applied > 0f ? 1 : 0), "no notification for rejected or replayed damage");
            Check(host.runStats[Shooter].damageDealt == applied && BitConverter.ToSingle(host.replies[0], 12) == applied,
                "actual stats/ack must stay clipped");
            Instance = client;
            GameManager.Instance = manager;
            foreach (byte[] ack in host.replies) client.Receive(ack);
            Console.WriteLine("personal {0} deferred={1} applied={2} personal={3} hp={4} regen={5} threshold={6} swaps={7}",
                mode, deferred, applied, personal, player.healthHaver.hp, regen.Counter, player.m_gunGameDamageThreshold, player.swaps);
            if (personal != expected || all != (retired ? 0 : applied) || context != (retired ? 0 : expected)
                || player.healthHaver.hp != (mode == "full" ? 3f : expected >= 6f ? 2.5f : 2f)
                || regen.Counter != (mode == "full" || expected >= 6f ? 0f : 1194f + expected)
                || player.m_gunGameDamageThreshold != 200f - expected || player.swaps != (enemy.IsDead ? 1 : 0))
                failures.Add(mode + "/" + deferred);
        }
        static void ObserverCase(string mode, List<string> failures)
        {
            bool shooter = mode == "ack-first" || mode == "broadcast-first";
            bool remote = shooter || mode == "teammate";
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
            GameManager manager = GameManager.Instance;
            PlayerController player = manager.PrimaryPlayer;
            AIActor replica = client.Register(Victim);
            if (mode == "bar") replica.healthHaver.HasHealthBar = true;
            RatchetScouterItem ratchet = new RatchetScouterItem { PickupObjectId = 821, VFXHealthBar = new GameObject { name = "bar" } };
            ratchet.Pickup(player);
            player.CurrentGun = new Gun { PickupObjectId = 81 };
            MultiTemporaryOrbitalSynergyProcessor blades = new MultiTemporaryOrbitalSynergyProcessor {
                gun = player.CurrentGun, RequiredSynergy = (CustomSynergyType)234, OrbitalPrefab = new GameObject { name = "blade" } };
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            ExplodingEnemiesChallengeModifier challenge = new ExplodingEnemiesChallengeModifier();
            challenge.GetType().GetMethod("Start", flags).Invoke(challenge, null);
            blades.GetType().GetMethod("Start", flags).Invoke(blades, null);
            MethodInfo update = blades.GetType().GetMethod("Update", flags);
            update.Invoke(blades, null);
            MultiTemporaryOrbitalLayer layer = (MultiTemporaryOrbitalLayer)AccessTools.Field(blades.GetType(), "m_layer").GetValue(blades);
            if (mode == "switch") player.CurrentGun = new Gun { PickupObjectId = 65 };
            if (mode == "full") layer.targetNumberOrbitals = 20;
            if (mode == "revoked") { blades.gun.synergy = false; update.Invoke(blades, null); }
            float credit = 0f;
            player.OnDealtDamage += delegate(PlayerController owner, float damage) { credit += damage; };
            if (remote)
            {
                client.Contact(new Projectile(), replica, 3f);
                client.Contact(new Projectile(), replica, 8f);
            }
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            AIActor victim = host.Register(Victim);
            victim.healthHaver.hp = 5f;
            if (remote)
            {
                foreach (byte[] hit in client.hits) host.HandleEnemyHit(hit, host.manualPeer, host.remotePlayers[Shooter]);
                foreach (byte[] hit in client.hits) host.HandleEnemyHit(hit, host.manualPeer, host.remotePlayers[Shooter]);
            }
            else
            {
                host.Contact(new Projectile(), victim, 3f);
                host.Contact(new Projectile(), victim, 8f);
                host.Contact(new Projectile(), victim, 8f);
            }
            if (mode == "teammate") client = new EtgMultiplayerPlugin(true) { localBinding = 11, mySlot = 3 };
            Instance = client;
            GameManager.Instance = manager;
            if (mode == "teammate") client.enemyStates[Victim] = new EnemyState { wireId = Victim, actor = replica };
            if (mode == "retired") client.enemyStates.Remove(Victim);
            if (mode == "floor") client.myFloor++;
            bool silent = mode == "retired" || mode == "floor";
            bool firstOk = false;
            for (int index = 0; index < 2; index++)
            {
                if (mode == "ack-first") client.Receive(host.replies[index]);
                if (host.broadcasts.Count > index)
                {
                    Check(EnemyHitBatchAckWire.ValidSingle(host.broadcasts[index], 0, host.broadcasts[index].Length), "observer wire");
                    client.Receive(host.broadcasts[index]);
                    client.Receive(host.broadcasts[index]);
                    if (mode == "broadcast-first") Check(client.numbers.Count == index + 1 && credit == index * 3f, "early event only");
                }
                if (shooter) client.Receive(host.replies[index]);
                if (index == 0) firstOk = client.numbers.Count == (silent ? 0 : 1) && layer.starts == 0;
            }
            int expected = mode == "full" ? 20 : silent || mode == "switch" || mode == "revoked" ? 0 : 1;
            Console.WriteLine("observer {0}: events={1} bars={2} numbers={3} layers={4} credit={5} kills={6}", mode,
                host.broadcasts.Count, client.bars.Count, string.Join(",", client.numbers), layer.targetNumberOrbitals, credit, player.KillsThisRun);
            Console.WriteLine("challenge explosions={0}", client.explosions);
            if (!firstOk || host.broadcasts.Count != 2 || client.explosions != 0 || client.bars.Count != (silent || mode == "bar" ? 0 : 1)
                || (!silent && string.Join(",", client.numbers) != "3,2") || (silent && client.numbers.Count != 0)
                || layer.targetNumberOrbitals != expected || layer.starts != (expected == 0 ? 0 : 1)
                || credit != (shooter ? 11f : 0f) || player.KillsThisRun != (shooter ? 1 : 0)
                || client.bloodthirst != player.KillsThisRun || client.katana != player.KillsThisRun) failures.Add(mode);
        }
        static void ReplayCase(List<string> failures)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            AIActor enemy = host.Register(0);
            enemy.healthHaver.hp = 100;
            for (int index = 0; index < 80; index++) host.Contact(new Projectile(), enemy, 1f);
            EtgMultiplayerPlugin observer = new EtgMultiplayerPlugin(true);
            observer.Register(0);
            int events = 0;
            GameManager.Instance.PrimaryPlayer.OnAnyEnemyReceivedDamage += delegate { events++; };
            observer.Receive(host.broadcasts[1]);
            observer.Receive(host.broadcasts[0]);
            foreach (byte[] packet in host.broadcasts) observer.Receive(packet);
            observer.Receive(host.broadcasts[0]);
            Console.WriteLine("reorder/replay observed={0}/80", events);
            if (events != 80) failures.Add("replayed observer");
        }
        static partial void TestHitCallbacks()
        {
            List<string> failures = new List<string>();
            foreach (int gun in new[] { 100, 179 })
                foreach (string mode in new[] { "fatal", "second", "revoked", "dot", "expired", "zero" })
                    new EtgMultiplayerPlugin(true).KillCase(gun, false, mode, failures);
            new EtgMultiplayerPlugin(true).KillCase(179, false, "red", failures);
            new EtgMultiplayerPlugin(true).KillCase(100, true, "second", failures);
            foreach (bool held in new[] { true, false })
                foreach (string mode in new[] { "fatal", "boundary", "revoked", "on-damage", "lease", "dot", "expired" })
                    new EtgMultiplayerPlugin(true).KillCase(444, held, mode, failures);
            Check(!MasteryHiddenFloorRules.ShouldRecordClientOnKilledSynergyHit(true, true, true, false, false, true, -1, 100)
                && !MasteryHiddenFloorRules.ShouldRecordClientOnKilledSynergyHit(true, true, true, false, false, true, 65536, 100)
                && MasteryHiddenFloorRules.ShouldRecordClientOnKilledSynergyHit(true, true, true, false, false, true, 65535, 100)
                && !MasteryHiddenFloorRules.ShouldRecordClientOnKilledSynergyHit(true, true, true, false, false, true, 0, 0), "invalid enemy/gun");
            foreach (bool deferred in new[] { false, true })
                foreach (string mode in new[] { "overkill", "cap", "dps", "modified", "exact", "alive", "retired", "full", "immune", "armor", "immune-dps" })
                    PersonalCase(mode, deferred, failures);
            ReplayCase(failures);
            foreach (string mode in new[] { "host", "teammate", "ack-first", "broadcast-first", "bar", "switch", "revoked", "full", "retired", "floor" })
                ObserverCase(mode, failures);
            Check(failures.Count == 0, "hit callback failures: " + string.Join(", ", failures));
        }
    }
}
