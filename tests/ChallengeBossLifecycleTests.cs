using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Brave.BulletScript;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public int DestroyCalls;
        public static void Destroy(Object value)
        {
            value.Destroyed = true;
            value.DestroyCalls++;
        }
    }

    public class GameObject : Object { }
    public class Coroutine : Object { }
    public struct Vector2 { public float x, y; }
}

namespace Brave.BulletScript
{
    public class Bullet : UnityEngine.Object { }
}

public class Projectile : UnityEngine.Object { }

public class AIBulletBank : UnityEngine.Object
{
    public Action<Projectile> OnProjectileCreated;
    public Action<Bullet, Projectile> OnBulletSpawned;
    public int BulletSubscribers
    {
        get { return OnBulletSpawned == null ? 0 : OnBulletSpawned.GetInvocationList().Length; }
    }
}

public class ChallengeModifier : UnityEngine.Object
{
    public bool enabled;
    public int StartCalls;
    public int OnDestroyCalls;
    public int StopAllCoroutinesCalls;
    public int CoroutinesStarted;
    public virtual IEnumerator Start()
    {
        StartCalls++;
        return null;
    }
    public virtual void OnDestroy() { OnDestroyCalls++; }
    public Coroutine StartCoroutine(IEnumerator routine)
    {
        CoroutinesStarted++;
        return null;
    }
    public void StopAllCoroutines() { StopAllCoroutinesCalls++; }
}

public class HighPriestChallengeModifier : ChallengeModifier { }

public class DemonWallChallengeModifier : ChallengeModifier
{
    private AIActor m_sniper1;
    private AIActor m_sniper2;
    public void SetSnipers(AIActor first, AIActor second) { m_sniper1 = first; m_sniper2 = second; }
}

public class DragunRageChallengeModifier : ChallengeModifier
{
    private AIActor m_boss;
    public int ProjectileCalls;
    public void ArmBoss(AIActor boss) { m_boss = boss; }
    public override IEnumerator Start()
    {
        StartCalls++;
        if (m_boss != null) m_boss.bulletBank.OnBulletSpawned += HandleProjectiles;
        return null;
    }
    private void HandleProjectiles(Bullet bullet, Projectile projectile) { ProjectileCalls++; }
}

public class KingEnemyChallengeModifier : ChallengeModifier
{
    private HealthHaver m_king;
    public int OnKingDeathCalls;
    public void ArmKing(HealthHaver king) { m_king = king; }
    public override IEnumerator Start()
    {
        StartCalls++;
        if (m_king != null) m_king.OnDeath += OnKingDeath;
        return null;
    }
    private void OnKingDeath(Vector2 position) { OnKingDeathCalls++; }
}

public class BestForLastChallengeModifier : ChallengeModifier
{
    private GameObject m_instanceVFX;
    public void SetInstanceVfx(GameObject icon) { m_instanceVFX = icon; }
}

public class GameManager
{
    public static GameManager Instance;
    public PlayerController[] AllPlayers = new PlayerController[0];
}

namespace Dungeonator
{
    public class PlayerController : UnityEngine.Object { }

    public class HealthHaver : UnityEngine.Object
    {
        public bool IsBoss;
        public bool PreventAllDamage;
        public Action<Vector2> OnDeath;
        public int DeathSubscribers
        {
            get { return OnDeath == null ? 0 : OnDeath.GetInvocationList().Length; }
        }
        public void Die()
        {
            if (OnDeath != null) OnDeath(new Vector2());
        }
    }

    public abstract class AttackBehaviorBase : UnityEngine.Object { }

    public class AttackBehaviorGroup : AttackBehaviorBase
    {
        public class AttackGroupItem
        {
            public AttackBehaviorBase Behavior;
            public float Probability;
        }
        public List<AttackGroupItem> AttackBehaviors = new List<AttackGroupItem>();
    }

    public class HighPriestMergoBehavior : AttackBehaviorBase
    {
        public float Cooldown;
    }

    public class BehaviorSpeculator : UnityEngine.Object
    {
        public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>();
    }

    public class AIActor : UnityEngine.Object
    {
        public GameObject gameObject = new GameObject();
        public float LocalTimeScale = 1f;
        public HealthHaver healthHaver;
        public BehaviorSpeculator behaviorSpeculator;
        public AIBulletBank bulletBank;
    }

    public class RoomHandler
    {
        public enum ActiveEnemyType { All }
        public List<AIActor> ActiveEnemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return ActiveEnemies; }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ChallengeRoomGroup
        {
            public RoomHandler Room;
            public PlayerController[] Subscribers = new PlayerController[0];
            public readonly List<ChallengeBinding> Bindings = new List<ChallengeBinding>();
        }

        private sealed class ChallengeBinding
        {
            public ChallengeRoomGroup Group;
            public ChallengeModifier Modifier;
            public bool Started;
            public bool InvokingLifecycle;
            public PlayerController[] Subscribers;
            public AIBulletBank Bank;
            public Action<Projectile> BankObserver;
            public GameObject KingCrown;
            public AIActor Boss;
            public float BossTimeScale;
            public readonly Dictionary<HealthHaver, bool> DamageOverrides = new Dictionary<HealthHaver, bool>();
            public readonly Dictionary<AttackBehaviorGroup.AttackGroupItem, float> AttackWeights =
                new Dictionary<AttackBehaviorGroup.AttackGroupItem, float>();
            public readonly Dictionary<HighPriestMergoBehavior, float> AttackCooldowns =
                new Dictionary<HighPriestMergoBehavior, float>();
        }

        public static EtgMultiplayerPlugin Instance;
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> silentRetiredEnemyIds = new HashSet<int>();
        private readonly Dictionary<ChallengeModifier, ChallengeBinding> challengeModifierBindings =
            new Dictionary<ChallengeModifier, ChallengeBinding>();
        private static int checks;

        private static bool OwnerRoomChallenge(ChallengeModifier modifier) { return true; }
        private void ObserveRoomChallengeBank(ChallengeBinding binding) { }

        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new Exception(message);
        }

        private static ChallengeRoomGroup NewGroup(RoomHandler room)
        {
            return new ChallengeRoomGroup { Room = room };
        }

        private static ChallengeBinding Couple(ChallengeRoomGroup group, ChallengeModifier modifier)
        {
            ChallengeBinding binding = new ChallengeBinding { Group = group, Modifier = modifier };
            group.Bindings.Add(binding);
            Instance.challengeModifierBindings[modifier] = binding;
            return binding;
        }

        private static AttackBehaviorGroup.AttackGroupItem WeightedAttack(HighPriestMergoBehavior mergo, float probability)
        {
            return new AttackBehaviorGroup.AttackGroupItem { Behavior = mergo, Probability = probability };
        }

        private static void HighPriestRestoreAndRestart()
        {
            Console.WriteLine("SCENARIO HighPriestRestoreAndRestart");
            Instance = new EtgMultiplayerPlugin();
            HighPriestMergoBehavior mergo = new HighPriestMergoBehavior { Cooldown = 4.5f };
            AttackBehaviorGroup.AttackGroupItem weighted = WeightedAttack(mergo, 0.35f);
            AttackBehaviorGroup attacks = new AttackBehaviorGroup();
            attacks.AttackBehaviors.Add(weighted);
            AIActor boss = new AIActor
            {
                healthHaver = new HealthHaver { IsBoss = true },
                behaviorSpeculator = new BehaviorSpeculator(),
                LocalTimeScale = 0.4f
            };
            boss.behaviorSpeculator.AttackBehaviors.Add(attacks);
            RoomHandler room = new RoomHandler();
            room.ActiveEnemies.Add(boss);
            HighPriestChallengeModifier modifier = new HighPriestChallengeModifier();
            ChallengeBinding binding = Couple(NewGroup(room), modifier);

            Instance.StartBoundRoomChallenge(binding);
            Check(binding.Started && modifier.enabled, "HighPriest binding starts");
            Check(binding.Boss == boss && binding.BossTimeScale == 0.4f, "HighPriest selects boss and saves its time scale");
            Check(binding.AttackWeights.Count == 1 && binding.AttackCooldowns.Count == 1,
                "HighPriest saves one weight and one cooldown");
            Check(weighted.Probability == 0.35f && mergo.Cooldown == 4.5f, "HighPriest saved values match originals");
            Check(modifier.StartCalls == 1 && modifier.CoroutinesStarted == 0, "HighPriest Start stub invoked once");

            weighted.Probability = 0.91f;
            mergo.Cooldown = 1.25f;
            Instance.StopBoundRoomChallenge(binding);
            Check(weighted.Probability == 0.35f && mergo.Cooldown == 4.5f,
                "HighPriest restores probability and cooldown");
            Check(binding.AttackWeights.Count == 0 && binding.AttackCooldowns.Count == 0,
                "HighPriest clears saved values after restore");
            Check(!binding.Started && !modifier.enabled, "HighPriest binding stops");
            Check(modifier.OnDestroyCalls == 1 && modifier.StopAllCoroutinesCalls == 1,
                "HighPriest lifecycle stubs complete once");

            weighted.Probability = 0.55f;
            mergo.Cooldown = 3f;
            Instance.StartBoundRoomChallenge(binding);
            Check(binding.AttackWeights.Count == 1 && binding.AttackCooldowns.Count == 1,
                "HighPriest restart saves one fresh value per attack entry");
            weighted.Probability = 0.8f;
            mergo.Cooldown = 1f;
            Instance.StopBoundRoomChallenge(binding);
            Check(weighted.Probability == 0.55f && mergo.Cooldown == 3f,
                "HighPriest restart restores the second cycle originals");
            Check(modifier.StartCalls == 2 && modifier.OnDestroyCalls == 2,
                "HighPriest restart does not accumulate lifecycle calls");
        }

        private static void HighPriestSiblingUnaffected()
        {
            Console.WriteLine("SCENARIO HighPriestSiblingUnaffected");
            Instance = new EtgMultiplayerPlugin();
            RoomHandler room = new RoomHandler();
            HighPriestMergoBehavior mergoA = new HighPriestMergoBehavior { Cooldown = 5f };
            AttackBehaviorGroup.AttackGroupItem weightedA = WeightedAttack(mergoA, 0.2f);
            AttackBehaviorGroup attacksA = new AttackBehaviorGroup();
            attacksA.AttackBehaviors.Add(weightedA);
            AIActor bossA = new AIActor
            {
                healthHaver = new HealthHaver { IsBoss = true },
                behaviorSpeculator = new BehaviorSpeculator()
            };
            bossA.behaviorSpeculator.AttackBehaviors.Add(attacksA);
            room.ActiveEnemies.Add(bossA);
            HighPriestChallengeModifier modifierA = new HighPriestChallengeModifier();
            ChallengeBinding bindingA = Couple(NewGroup(room), modifierA);
            Instance.StartBoundRoomChallenge(bindingA);

            HighPriestMergoBehavior mergoB = new HighPriestMergoBehavior { Cooldown = 6f };
            AttackBehaviorGroup.AttackGroupItem weightedB = WeightedAttack(mergoB, 0.4f);
            AttackBehaviorGroup attacksB = new AttackBehaviorGroup();
            attacksB.AttackBehaviors.Add(weightedB);
            AIActor bossB = new AIActor
            {
                healthHaver = new HealthHaver { IsBoss = true },
                behaviorSpeculator = new BehaviorSpeculator()
            };
            bossB.behaviorSpeculator.AttackBehaviors.Add(attacksB);
            room.ActiveEnemies.Clear();
            room.ActiveEnemies.Add(bossB);
            HighPriestChallengeModifier modifierB = new HighPriestChallengeModifier();
            ChallengeBinding bindingB = Couple(NewGroup(room), modifierB);
            Instance.StartBoundRoomChallenge(bindingB);

            weightedA.Probability = 0.7f;
            mergoA.Cooldown = 2f;
            weightedB.Probability = 0.85f;
            mergoB.Cooldown = 1.5f;
            Instance.StopBoundRoomChallenge(bindingA);

            Check(weightedA.Probability == 0.2f && mergoA.Cooldown == 5f,
                "stopping one HighPriest group restores only its values");
            Check(weightedB.Probability == 0.85f && mergoB.Cooldown == 1.5f,
                "another HighPriest group keeps its live values");
            Check(bindingB.Started && modifierB.enabled, "another HighPriest group remains active");
            Check(bindingB.AttackWeights.Count == 1 && bindingB.AttackCooldowns.Count == 1,
                "another HighPriest group keeps its saved values");
            Check(bindingA.AttackWeights.Count == 0 && bindingA.AttackCooldowns.Count == 0,
                "stopped HighPriest group clears only its saved values");

            Instance.StopBoundRoomChallenge(bindingB);
            Check(weightedB.Probability == 0.4f && mergoB.Cooldown == 6f,
                "the second HighPriest group restores its own originals");
        }

        private static void DragunRestoresNonDefaultTimeScale()
        {
            Console.WriteLine("SCENARIO DragunRestoresNonDefaultTimeScale");
            Instance = new EtgMultiplayerPlugin();
            AIActor boss = new AIActor
            {
                healthHaver = new HealthHaver { IsBoss = true },
                bulletBank = new AIBulletBank(),
                behaviorSpeculator = new BehaviorSpeculator(),
                LocalTimeScale = 0.42f
            };
            RoomHandler room = new RoomHandler();
            room.ActiveEnemies.Add(boss);
            DragunRageChallengeModifier modifier = new DragunRageChallengeModifier();
            modifier.ArmBoss(boss);
            ChallengeBinding binding = Couple(NewGroup(room), modifier);

            Instance.StartBoundRoomChallenge(binding);
            Check(binding.Boss == boss && binding.BossTimeScale == 0.42f,
                "Dragun saves the original non-1 time scale");
            Check(boss.bulletBank.BulletSubscribers == 1, "Dragun Start stub subscribes once");
            boss.LocalTimeScale = 1.13f;
            Instance.StopBoundRoomChallenge(binding);
            Check(boss.LocalTimeScale == 0.42f, "Dragun restores the original non-1 time scale");
            Check(boss.bulletBank.BulletSubscribers == 0, "Dragun stops remove the projectile handler");

            Instance.StartBoundRoomChallenge(binding);
            Check(boss.bulletBank.BulletSubscribers == 1, "Dragun restart subscribes once");
            boss.LocalTimeScale = 1.5f;
            Instance.StopBoundRoomChallenge(binding);
            Check(boss.LocalTimeScale == 0.42f, "Dragun restart restores the same original time scale");
            Check(boss.bulletBank.BulletSubscribers == 0, "Dragun restart does not accumulate handlers");
        }

        private static void KingCrownAndDeathEventRestart()
        {
            Console.WriteLine("SCENARIO KingCrownAndDeathEventRestart");
            Instance = new EtgMultiplayerPlugin();
            HealthHaver king = new HealthHaver();
            KingEnemyChallengeModifier modifier = new KingEnemyChallengeModifier();
            modifier.ArmKing(king);
            ChallengeBinding binding = Couple(NewGroup(new RoomHandler()), modifier);

            Instance.StartBoundRoomChallenge(binding);
            Check(king.DeathSubscribers == 1, "King Start stub subscribes the death handler");
            GameObject firstCrown = new GameObject();
            CaptureRoomChallengeKingCrown(firstCrown, modifier);
            Check(binding.KingCrown == firstCrown, "King crown capture stores the crown on its own binding");
            Instance.StopBoundRoomChallenge(binding);
            Check(firstCrown.DestroyCalls == 1 && binding.KingCrown == null,
                "King stop destroys and clears its captured crown");
            Check(king.DeathSubscribers == 0, "King stop removes the death handler");
            int deathCalls = modifier.OnKingDeathCalls;
            king.Die();
            Check(modifier.OnKingDeathCalls == deathCalls, "King death after stop does not invoke the modifier");

            Instance.StartBoundRoomChallenge(binding);
            Check(king.DeathSubscribers == 1, "King restart replaces rather than accumulates the death handler");
            GameObject secondCrown = new GameObject();
            CaptureRoomChallengeKingCrown(secondCrown, modifier);
            Instance.StopBoundRoomChallenge(binding);
            Check(secondCrown.DestroyCalls == 1 && firstCrown.DestroyCalls == 1,
                "King restart destroys only its new crown");
            Check(king.DeathSubscribers == 0, "King restart ends with no accumulated death handlers");
            Check(modifier.StartCalls == 2 && modifier.OnDestroyCalls == 2,
                "King restart keeps one lifecycle pair per start");
        }

        private static void BestForLastAndSiblingUnaffected()
        {
            Console.WriteLine("SCENARIO BestForLastAndSiblingUnaffected");
            Instance = new EtgMultiplayerPlugin();
            RoomHandler room = new RoomHandler();
            HealthHaver king = new HealthHaver();
            KingEnemyChallengeModifier kingModifier = new KingEnemyChallengeModifier();
            kingModifier.ArmKing(king);
            ChallengeBinding kingBinding = Couple(NewGroup(room), kingModifier);
            BestForLastChallengeModifier bestModifier = new BestForLastChallengeModifier();
            GameObject bestIcon = new GameObject();
            bestModifier.SetInstanceVfx(bestIcon);
            ChallengeBinding bestBinding = Couple(NewGroup(room), bestModifier);

            Instance.StartBoundRoomChallenge(kingBinding);
            GameObject crown = new GameObject();
            CaptureRoomChallengeKingCrown(crown, kingModifier);
            Instance.StartBoundRoomChallenge(bestBinding);
            Instance.StopBoundRoomChallenge(kingBinding);

            Check(crown.DestroyCalls == 1 && king.DeathSubscribers == 0,
                "King group cleans its own crown and death handler");
            Check(bestIcon.DestroyCalls == 0, "stopping the King group leaves another group's VFX alive");
            Check(bestBinding.Started && bestModifier.enabled,
                "stopping the King group leaves another group active");
            Check(bestModifier.OnDestroyCalls == 0, "stopping the King group does not enter another group's OnDestroy");

            Instance.StopBoundRoomChallenge(bestBinding);
            Check(bestIcon.DestroyCalls == 1, "BestForLast stop destroys its own icon");
            Check(!bestBinding.Started && !bestModifier.enabled, "BestForLast binding stops");
            Check(bestModifier.OnDestroyCalls == 1 && bestModifier.StopAllCoroutinesCalls == 1,
                "BestForLast lifecycle stubs complete once");
        }

        private static void DemonWallStopsOnlyItsSnipers()
        {
            Console.WriteLine("SCENARIO DemonWallStopsOnlyItsSnipers");
            Instance = new EtgMultiplayerPlugin();
            AIActor boss = new AIActor { healthHaver = new HealthHaver { IsBoss = true } };
            AIActor first = new AIActor();
            AIActor second = new AIActor();
            AIActor unrelated = new AIActor();
            RoomHandler room = new RoomHandler();
            room.ActiveEnemies.Add(boss);
            room.ActiveEnemies.Add(first);
            room.ActiveEnemies.Add(second);
            room.ActiveEnemies.Add(unrelated);
            Instance.enemyStates.Add(1, new EnemyState { actor = boss });
            Instance.enemyStates.Add(2, new EnemyState { actor = first });
            Instance.enemyStates.Add(3, new EnemyState { actor = second });
            Instance.enemyStates.Add(4, new EnemyState { actor = unrelated });
            DemonWallChallengeModifier modifier = new DemonWallChallengeModifier();
            modifier.SetSnipers(first, second);
            ChallengeBinding binding = Couple(NewGroup(room), modifier);
            Instance.StartBoundRoomChallenge(binding);
            Instance.StopBoundRoomChallenge(binding);
            Check(first.gameObject.DestroyCalls == 1 && second.gameObject.DestroyCalls == 1,
                "DemonWall stop retires both modifier-owned snipers");
            Check(boss.gameObject.DestroyCalls == 0 && unrelated.gameObject.DestroyCalls == 0,
                "DemonWall stop never destroys the boss or unrelated room enemies");
            Check(Instance.silentRetiredEnemyIds.Count == 2 && Instance.silentRetiredEnemyIds.Contains(2)
                && Instance.silentRetiredEnemyIds.Contains(3),
                "DemonWall uses existing silent retirement only for its spawned snipers");
            Instance.StopBoundRoomChallenge(binding);
            Check(first.gameObject.DestroyCalls == 1 && second.gameObject.DestroyCalls == 1,
                "DemonWall repeated stop does not retire twice");
            DemonWallChallengeModifier waiting = new DemonWallChallengeModifier();
            ChallengeBinding waitingBinding = Couple(NewGroup(room), waiting);
            Instance.StartBoundRoomChallenge(waitingBinding);
            Instance.StopBoundRoomChallenge(waitingBinding);
            Check(!waitingBinding.Started && waiting.StopAllCoroutinesCalls == 1,
                "DemonWall stop before coroutine spawns cancels without room-wide destruction");
        }

        public static int Main()
        {
            HighPriestRestoreAndRestart();
            HighPriestSiblingUnaffected();
            DragunRestoresNonDefaultTimeScale();
            KingCrownAndDeathEventRestart();
            BestForLastAndSiblingUnaffected();
            DemonWallStopsOnlyItsSnipers();
            Console.WriteLine("CHALLENGE_BOSS_LIFECYCLE scenarios=6 checks=" + checks + " status=PASS");
            return 0;
        }
    }
}
