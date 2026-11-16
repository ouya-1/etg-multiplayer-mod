using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class MonoBehaviour : Component { }
    public partial class Component
    {
        public readonly Dictionary<Type, Component> addedComponents = new Dictionary<Type, Component>();
        public GameObject gameObject { get { return new GameObject { component = this }; } }
    }
    public sealed class GameObject : Object { public Component component; }
    public static class Random
    {
        public static readonly Queue<float> probabilities = new Queue<float>();
        public static int valueCalls, circleCalls;
        public static Vector2 circle = new Vector2(0.25f, -0.5f);
        public static float value
        {
            get
            {
                valueCalls++;
                if (probabilities.Count == 0) throw new InvalidOperationException("Unplanned probability draw");
                return probabilities.Dequeue();
            }
        }
        public static Vector2 insideUnitCircle { get { circleCalls++; return circle; } }
        public static int Range(int minimum, int maximum)
        { throw new InvalidOperationException("Chain must not invoke the Spawn random selector"); }
    }
}

public static partial class ChainFixtureExtensions
{
    public static T GetOrAddComponent<T>(this GameObject gameObject) where T : Component, new()
    {
        Component existing;
        if (!gameObject.component.addedComponents.TryGetValue(typeof(T), out existing))
        {
            existing = new T();
            gameObject.component.addedComponents.Add(typeof(T), existing);
        }
        return (T)existing;
    }
    public static IntVector2 ToIntVector2(this Vector2 position, VectorConversions conversion)
    { return position.IntXY(conversion); }
}

public partial class AIActor { public RoomHandler ParentRoom { get; set; } }
public sealed class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter;
    public AIActor aiActor;
}
public sealed class PierceProjModifier : Component
{
    public bool penetratesBreakables;
    public int penetration;
}
public partial class Projectile
{
    public Action<Projectile, SpeculativeRigidbody, bool> OnHitEnemy;
    public sealed class DirectionCall
    {
        public Vector2 direction;
        public bool resetDistance, updateRotation;
    }
    public readonly List<DirectionCall> directionCalls = new List<DirectionCall>();
    public void SendInDirection(Vector2 dirVec, bool resetDistance, bool updateRotation = true)
    {
        directionCalls.Add(new DirectionCall { direction = dirVec,
            resetDistance = resetDistance, updateRotation = updateRotation });
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string ChainPatchOwner = "etgm.1112.chain.targets.fixture";
        private static readonly MethodInfo ChainMethod = AccessTools.Method(typeof(ChainBulletsModifier), "DoChain");
        private static readonly FieldInfo ChainBounces = AccessTools.Field(typeof(ChainBulletsModifier), "m_numBounces");

        private static EtgMultiplayerPlugin FreshChain()
        {
            UnityEngine.Random.probabilities.Clear();
            UnityEngine.Random.valueCalls = UnityEngine.Random.circleCalls = 0;
            return Fresh();
        }

        private AIActor ChainEnemy(float horizontal, float vertical, RoomHandler nativeRoom = null,
            bool registered = false, int floor = 7, bool replica = true)
        {
            AIActor actor = AddTarget(horizontal, vertical, floor, replica);
            actor.transform.position = new Vector3(horizontal, vertical, 0f);
            actor.sprite = new tk2dBaseSprite { WorldCenter = actor.CenterPosition };
            actor.ParentRoom = nativeRoom;
            if (registered) nativeRoom.enemies.Add(actor);
            return actor;
        }

        private static SpeculativeRigidbody HitBody(AIActor actor)
        { return new SpeculativeRigidbody { aiActor = actor, UnitCenter = actor.CenterPosition }; }

        private static ChainBulletsModifier BindChain(Projectile projectile, bool randomBounce = false, float radius = 6f)
        {
            ChainBulletsModifier modifier = new ChainBulletsModifier { attachedProjectile = projectile,
                GuaranteedNumberOfChains = 1, ChanceToContinueChaining = 0.25f,
                BounceRandomlyOnNoTarget = randomBounce, EnemyDetectRadius = radius };
            AccessTools.Method(typeof(ChainBulletsModifier), "Start").Invoke(modifier, null);
            Require(projectile.OnHitEnemy != null && projectile.OnHitEnemy.GetInvocationList().Any(callback =>
                callback.Target == modifier && callback.Method.Name == "HandleHitEnemy"),
                "native Start did not subscribe the real HandleHitEnemy callback");
            return modifier;
        }

        private static PierceProjModifier Pierce(Projectile projectile)
        {
            Component component;
            return projectile.addedComponents.TryGetValue(typeof(PierceProjModifier), out component)
                ? (PierceProjModifier)component : null;
        }

        private static bool Sent(Projectile projectile, int count, Vector2 direction)
        {
            return projectile.directionCalls.Count == count && count > 0
                && projectile.directionCalls[count - 1].direction == direction
                && projectile.directionCalls.All(call => !call.resetDistance && call.updateRotation);
        }

        private static void RequirePiercing(Projectile projectile, int count)
        {
            PierceProjModifier pierce = Pierce(projectile);
            Require(pierce != null && pierce.penetratesBreakables && pierce.penetration == count,
                "native DoChain did not increment penetration and enable breakable piercing");
        }

        public static int RunChain()
        {
            try
            {
                new EtgMultiplayerPlugin().InstallPlayerProjectileTargetHooks(new Harmony(ChainPatchOwner));
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR installation | " + error);
                return 2;
            }

            Check("chain-il-query-proj-hit-stack", delegate {
                Patches patches = Harmony.GetPatchInfo(ChainMethod);
                Require(patches != null && patches.Transpilers.Any(patch => patch.owner == ChainPatchOwner),
                    "Chain installer did not patch DoChain");
                MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies",
                    new Type[] { typeof(RoomHandler.ActiveEnemyType) });
                MethodInfo adapter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerProjectileChainRoomTargets");
                ILGenerator generator;
                List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(ChainMethod, out generator);
                Require(original.Count(instruction => instruction.Calls(query)) == 1, "native DoChain must have one room query");
                int queryIndex = original.FindIndex(instruction => instruction.Calls(query));
                original[queryIndex].labels.Add(generator.DefineLabel());
                original[queryIndex].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                List<CodeInstruction> changed = PlayerProjectileTargetsTranspiler(original, ChainMethod).ToList();
                Require(changed.Count == original.Count + 2 && changed[queryIndex].opcode == OpCodes.Ldarg_1
                    && changed[queryIndex + 1].opcode == OpCodes.Ldarg_2 && changed[queryIndex + 2].Calls(adapter),
                    "Chain query stack is not nativeRoom,type,proj,hit");
                Require(changed[queryIndex].labels.SequenceEqual(original[queryIndex].labels)
                    && changed[queryIndex].blocks.SequenceEqual(original[queryIndex].blocks)
                    && changed.Skip(queryIndex + 1).Take(2).All(instruction => instruction.labels.Count == 0 && instruction.blocks.Count == 0)
                    && changed.Count(instruction => instruction.Calls(query)) == 0,
                    "Chain query metadata was lost or duplicated");
                Require(original.Take(queryIndex).Concat(original.Skip(queryIndex + 1)).SequenceEqual(
                    changed.Take(queryIndex).Concat(changed.Skip(queryIndex + 3))), "Chain changed non-query IL");
            });

            Check("chain-null-parent-real-callback", delegate {
                EtgMultiplayerPlugin plugin = FreshChain();
                AIActor hitActor = plugin.ChainEnemy(0f, 0f);
                plugin.ChainEnemy(0f, 2f);
                Projectile projectile = LocalProjectile();
                int priorCalls = 0;
                projectile.OnHitEnemy += delegate(Projectile observed, SpeculativeRigidbody body, bool killed) {
                    Require(observed == projectile && body.aiActor == hitActor && !killed, "callback arguments changed");
                    priorCalls++;
                };
                ChainBulletsModifier modifier = BindChain(projectile);
                SpeculativeRigidbody hit = HitBody(hitActor);
                try { projectile.OnHitEnemy(projectile, hit, false); }
                catch (NullReferenceException error)
                {
                    MethodBase throwingMethod = new StackTrace(error, false).GetFrame(0).GetMethod();
                    if (throwingMethod.DeclaringType != typeof(ChainBulletsModifier) || throwingMethod.Name != "DoChain"
                        || hitActor.ParentRoom != null || priorCalls != 1 || (int)ChainBounces.GetValue(modifier) != 1
                        || UnityEngine.Random.circleCalls != 1 || Pierce(projectile) != null || projectile.directionCalls.Count != 0)
                        throw;
                    throw new AssertionFailure("native DoChain dereferenced null ParentRoom before selecting replicas");
                }
                Require(Sent(projectile, 1, new Vector2(0f, 2f)) && priorCalls == 1,
                    "null-parent hit did not complete the native chain callback");
                RequirePiercing(projectile, 1);
                Require(hitActor.ParentRoom == null && GameManager.Instance.Dungeon.data.first.enemies.Count == 0,
                    "chain query mutated native room registration");
            });

            Check("chain-hit-room-not-owner-or-shot", delegate {
                EtgMultiplayerPlugin plugin = FreshChain();
                RoomHandler first = GameManager.Instance.Dungeon.data.first;
                AIActor hit = plugin.ChainEnemy(105f, 0f, first);
                plugin.ChainEnemy(105f, 2f);
                first.enemies.Add(new AIActor { CenterPosition = new Vector2(105f, -1f),
                    sprite = new tk2dBaseSprite { WorldCenter = new Vector2(105f, -1f) } });
                Projectile projectile = LocalProjectile(); projectile.transform.position = new Vector3(1f, 0f, 0f);
                BindChain(projectile); projectile.OnHitEnemy(projectile, HitBody(hit), false);
                Require(Sent(projectile, 1, new Vector2(104f, 2f)),
                    "Chain did not resolve the hit body room independently of ParentRoom owner and projectile");
                RequirePiercing(projectile, 1);
                Require(hit.ParentRoom == first && first.queries == 0 && first.enemies.Count == 1,
                    "local chain queried or rewrote the stale native room");
            });

            Check("chain-floor-room-replica-membership", delegate {
                EtgMultiplayerPlugin plugin = FreshChain();
                AIActor hit = plugin.ChainEnemy(99f, 0f, GameManager.Instance.Dungeon.data.first);
                plugin.ChainEnemy(99f, -0.25f, floor: 6);
                plugin.ChainEnemy(99f, -0.5f, replica: false);
                plugin.ChainEnemy(100f, 0f); plugin.ChainEnemy(300f, 0f);
                plugin.ChainEnemy(99f, 2f);
                Projectile projectile = LocalProjectile(99f); projectile.transform.position = new Vector3(99f, 0f, 0f);
                BindChain(projectile); projectile.OnHitEnemy(projectile, HitBody(hit), false);
                Require(Sent(projectile, 1, new Vector2(0f, 2f)), "Chain did not choose a current-floor replica in the hit room");
                RequirePiercing(projectile, 1);
            });

            Check("chain-no-extra-target-filters", delegate {
                EtgMultiplayerPlugin plugin = FreshChain();
                AIActor hit = plugin.ChainEnemy(0f, 0f, GameManager.Instance.Dungeon.data.first);
                AIActor target = plugin.ChainEnemy(0f, 1f);
                target.IsGone = true; target.IsWorthShootingAt = false; target.IsHarmlessEnemy = true;
                target.UniquePlayerTargetFlag = true; target.dead = true; target.vulnerable = false;
                plugin.ChainEnemy(0f, 2f);
                Projectile projectile = LocalProjectile(); BindChain(projectile);
                projectile.OnHitEnemy(projectile, HitBody(hit), false);
                Require(Sent(projectile, 1, new Vector2(0f, 1f)), "Chain candidates acquired non-native targeting filters");
                Require(!plugin.enemyStates[2].visible && !plugin.enemyStates[2].hittable,
                    "fixture did not include invisible and unhittable inputs");
                RequirePiercing(projectile, 1);
            });

            Check("chain-native-closest-sprite-transform", delegate {
                EtgMultiplayerPlugin plugin = FreshChain(); RoomHandler room = GameManager.Instance.Dungeon.data.first;
                AIActor hit = plugin.ChainEnemy(0f, 0f, room, true);
                AIActor farSprite = plugin.ChainEnemy(0f, 2f, room, true);
                farSprite.transform.position = new Vector3(0f, 0.1f, 0f);
                AIActor noSprite = plugin.ChainEnemy(1f, 0f, room, true); noSprite.sprite = null;
                Projectile projectile = LocalProjectile(); BindChain(projectile);
                projectile.OnHitEnemy(projectile, HitBody(hit), false);
                Require(Sent(projectile, 1, new Vector2(1f, 0f)), "native closest selector lost sprite then transform positioning");
                RequirePiercing(projectile, 1);
            });

            Check("chain-native-squared-radius", delegate {
                for (int mode = 0; mode < 3; mode++)
                {
                    EtgMultiplayerPlugin plugin = FreshChain(); RoomHandler room = GameManager.Instance.Dungeon.data.first;
                    AIActor hit = plugin.ChainEnemy(0f, 0f, room, true);
                    Vector2 targetAt = mode == 0 ? new Vector2(1f, 2f) : mode == 1 ? new Vector2(2f, 1.5f) : new Vector2(2f, 0f);
                    plugin.ChainEnemy(targetAt.x, targetAt.y, room, true);
                    Projectile projectile = LocalProjectile(); BindChain(projectile, radius: mode == 2 ? 4f : 6f);
                    projectile.OnHitEnemy(projectile, HitBody(hit), false);
                    if (mode == 1)
                        Require(projectile.directionCalls.Count == 0 && Pierce(projectile) == null,
                            "native radius was squared again or treated as linear distance");
                    else
                    {
                        Require(Sent(projectile, 1, targetAt), "native squared-distance radius boundary changed");
                        RequirePiercing(projectile, 1);
                    }
                }
            });

            Check("chain-native-excludes-hit", delegate {
                EtgMultiplayerPlugin plugin = FreshChain(); RoomHandler room = GameManager.Instance.Dungeon.data.first;
                AIActor hit = plugin.ChainEnemy(0f, 0f, room, true); plugin.ChainEnemy(0f, 1f, room, true);
                Projectile projectile = LocalProjectile(); projectile.transform.position = new Vector3(-1f, 0f, 0f);
                BindChain(projectile); projectile.OnHitEnemy(projectile, HitBody(hit), true);
                Require(Sent(projectile, 1, new Vector2(1f, 1f)), "native excluded hit actor or killed-flag independence changed");
                RequirePiercing(projectile, 1);
            });

            Check("chain-native-singleton-excluded-contract", delegate {
                EtgMultiplayerPlugin plugin = FreshChain(); RoomHandler room = GameManager.Instance.Dungeon.data.first;
                AIActor hit = plugin.ChainEnemy(0f, 0f, room, true);
                Projectile projectile = LocalProjectile(); projectile.transform.position = new Vector3(-1f, 0f, 0f);
                BindChain(projectile); projectile.OnHitEnemy(projectile, HitBody(hit), false);
                Require(Sent(projectile, 1, new Vector2(1f, 0f)), "native singleton excluded-array contract was rewritten");
                RequirePiercing(projectile, 1);
            });

            Check("chain-guarantee-then-probability", delegate {
                EtgMultiplayerPlugin plugin = FreshChain(); RoomHandler room = GameManager.Instance.Dungeon.data.first;
                AIActor hit = plugin.ChainEnemy(0f, 0f, room, true); plugin.ChainEnemy(0f, 2f, room, true);
                Projectile projectile = LocalProjectile(); ChainBulletsModifier modifier = BindChain(projectile);
                projectile.OnHitEnemy(projectile, HitBody(hit), false);
                Require(UnityEngine.Random.valueCalls == 0 && UnityEngine.Random.circleCalls == 1,
                    "guaranteed first chain consumed a probability draw");
                UnityEngine.Random.probabilities.Enqueue(0.24f);
                UnityEngine.Random.probabilities.Enqueue(0.25f);
                UnityEngine.Random.probabilities.Enqueue(0.9f);
                for (int attempt = 0; attempt < 3; attempt++) projectile.OnHitEnemy(projectile, HitBody(hit), false);
                Require(Sent(projectile, 2, new Vector2(0f, 2f)) && (int)ChainBounces.GetValue(modifier) == 2
                    && UnityEngine.Random.valueCalls == 3 && UnityEngine.Random.circleCalls == 2,
                    "native guarantee count or strict probability threshold changed");
                RequirePiercing(projectile, 2);
            });

            Check("chain-no-target-consumes-guarantee", delegate {
                FreshChain(); RoomHandler room = GameManager.Instance.Dungeon.data.first;
                SpeculativeRigidbody hit = HitBody(new AIActor { ParentRoom = room });
                Projectile projectile = LocalProjectile(); ChainBulletsModifier modifier = BindChain(projectile);
                projectile.OnHitEnemy(projectile, hit, false);
                UnityEngine.Random.probabilities.Enqueue(0.25f);
                projectile.OnHitEnemy(projectile, hit, false);
                Require((int)ChainBounces.GetValue(modifier) == 1 && UnityEngine.Random.circleCalls == 1
                    && UnityEngine.Random.valueCalls == 1 && projectile.directionCalls.Count == 0 && Pierce(projectile) == null,
                    "no-target chain stopped consuming its guarantee or started random bouncing");
            });

            Check("chain-random-no-target-contract", delegate {
                FreshChain(); SpeculativeRigidbody hit = HitBody(new AIActor { ParentRoom = GameManager.Instance.Dungeon.data.first });
                Projectile projectile = LocalProjectile(); BindChain(projectile, true);
                projectile.OnHitEnemy(projectile, hit, false);
                Require(Sent(projectile, 1, UnityEngine.Random.circle) && UnityEngine.Random.circleCalls == 1,
                    "random no-target branch did not send the original random direction");
                RequirePiercing(projectile, 1);
            });

            Check("chain-random-target-overrides-direction", delegate {
                EtgMultiplayerPlugin plugin = FreshChain(); RoomHandler room = GameManager.Instance.Dungeon.data.first;
                AIActor hit = plugin.ChainEnemy(0f, 0f, room, true); plugin.ChainEnemy(2f, 0f, room, true);
                Projectile projectile = LocalProjectile();
                projectile.gameObject.GetOrAddComponent<PierceProjModifier>().penetration = 3;
                BindChain(projectile, true); projectile.OnHitEnemy(projectile, HitBody(hit), false);
                Require(Sent(projectile, 1, new Vector2(2f, 0f)) && UnityEngine.Random.circleCalls == 1,
                    "random bounce failed to prefer a selected target or sent twice");
                RequirePiercing(projectile, 4);
            });

            Check("chain-host-native-parent-room", delegate { CheckChainFallback(0); });
            Check("chain-foreign-native-parent-room", delegate { CheckChainFallback(1); });
            Check("chain-inactive-nonplayer-native-room", delegate {
                for (int mode = 2; mode < 6; mode++) CheckChainFallback(mode);
            });

            Check("chain-no-ai-retains-random-contract", delegate {
                for (int mode = 0; mode < 2; mode++)
                {
                    FreshChain(); Projectile projectile = LocalProjectile(); BindChain(projectile, mode == 1);
                    projectile.OnHitEnemy(projectile, new SpeculativeRigidbody(), false);
                    Require(GameManager.Instance.Dungeon.data.first.queries == 0 && UnityEngine.Random.circleCalls == 1,
                        "no-AI hit queried a room or skipped the original random draw");
                    if (mode == 0) Require(projectile.directionCalls.Count == 0 && Pierce(projectile) == null,
                        "nonrandom no-AI hit started bouncing");
                    else
                    {
                        Require(Sent(projectile, 1, UnityEngine.Random.circle), "random no-AI hit lost its native bounce");
                        RequirePiercing(projectile, 1);
                    }
                }
            });

            Check("chain-empty-list-keeps-no-turn", delegate {
                FreshChain(); Projectile projectile = LocalProjectile(); BindChain(projectile);
                projectile.OnHitEnemy(projectile, HitBody(new AIActor { ParentRoom = GameManager.Instance.Dungeon.data.first }), false);
                Require(projectile.directionCalls.Count == 0 && Pierce(projectile) == null && UnityEngine.Random.circleCalls == 1,
                    "empty list invented a target or changed the nonrandom contract");
            });

            Console.WriteLine("CHAIN_PROJECTILE_TARGETS checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }

        private static void CheckChainFallback(int mode)
        {
            EtgMultiplayerPlugin plugin = FreshChain();
            RoomHandler first = GameManager.Instance.Dungeon.data.first;
            RoomHandler second = GameManager.Instance.Dungeon.data.second;
            AIActor hit = plugin.ChainEnemy(0f, 0f, second);
            plugin.ChainEnemy(0f, 1f);
            second.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -1f),
                sprite = new tk2dBaseSprite { WorldCenter = new Vector2(0f, -1f) } });
            Projectile projectile = LocalProjectile();
            if (mode == 0) plugin.IsClient = false;
            if (mode == 1) projectile.Owner = new PlayerController();
            if (mode == 2) plugin.sessionStarted = false;
            if (mode == 3) Instance = null;
            if (mode == 4) projectile.Owner = new AIActor();
            if (mode == 5) projectile.Owner = null;
            BindChain(projectile); projectile.OnHitEnemy(projectile, HitBody(hit), false);
            Require(Sent(projectile, 1, new Vector2(0f, -1f)) && first.queries == 0 && second.queries == 1
                && second.lastType == RoomHandler.ActiveEnemyType.All, "out-of-scope Chain stopped using native ParentRoom and All");
            RequirePiercing(projectile, 1);
        }
    }
}

public static class ChainProjectileTargetsTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunChain(); }
}
