using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true;
        private int myFloor = 7;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private static bool IsNetworkEnemyReplica(Component component) { return component.replica; }
        private static int checks, failures, errors;
        private const string PatchOwner = "etgm.1322.melee.targets.fixture";
        private static readonly MethodInfo ArcMethod = AccessTools.Method(typeof(Gun), "DealDamageToEnemiesInArc");
        private sealed class AssertionFailure : Exception
        { public AssertionFailure(string message) : base(message) { } }

        private static void Require(bool condition, string message)
        { if (!condition) throw new AssertionFailure(message); }

        private static void Check(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure failure) { failures++; Console.WriteLine("FAIL " + name + " | " + failure.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }

        private static EtgMultiplayerPlugin Fresh()
        {
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.first;
            PhysicsEngine.Instance = new PhysicsEngine();
            StickyFrictionManager.Instance = new StickyFrictionManager();
            RaycastResult.Pool.freed = 0;
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }

        private AIActor Enemy(float horizontal = 1f, float vertical = 0f, bool registered = true,
            int floor = 7, bool replica = true)
        {
            AIActor actor = new AIActor { CenterPosition = new Vector2(horizontal, vertical), replica = replica };
            actor.specRigidbody = new SpeculativeRigidbody { UnitCenter = actor.CenterPosition,
                HitboxPixelCollider = new PixelCollider { UnitBottomLeft = actor.CenterPosition } };
            actor.healthHaver.bodies.Add(actor.specRigidbody);
            enemyStates.Add(enemyStates.Count + 1, new EnemyState { actor = actor, floor = floor });
            if (registered) actor.CenterPosition.GetAbsoluteRoom().NativeEnemies.Add(actor);
            return actor;
        }

        private static Gun LocalGun() { return new Gun(GameManager.Instance.PrimaryPlayer); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.0001f; }
        private static bool Same(Vector2 actual, float horizontal, float vertical)
        { return Near(actual.x, horizontal) && Near(actual.y, vertical); }
        private static bool Hit(AIActor actor) { return actor.healthHaver.damage.Count == 1; }

        public static int Main()
        {
            try { new EtgMultiplayerPlugin().InstallPlayerProjectileTargetHooks(new Harmony(PatchOwner)); }
            catch (Exception error) { Console.WriteLine("INSTALL_ERROR " + error); return 2; }

            Check("melee-il-query-stack", delegate {
                Patches patches = Harmony.GetPatchInfo(ArcMethod);
                Require(patches != null && patches.Transpilers.Any(patch => patch.owner == PatchOwner),
                    "Melee installer did not patch DealDamageToEnemiesInArc");
                List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(ArcMethod);
                MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies",
                    new Type[] { typeof(RoomHandler.ActiveEnemyType) });
                int queryIndex = before.FindIndex(instruction => instruction.Calls(query));
                Require(queryIndex >= 0 && before.Count(instruction => instruction.Calls(query)) == 1,
                    "Expected one native room query");
                DynamicMethod labelOwner = new DynamicMethod("labels", typeof(void), Type.EmptyTypes);
                Label label = labelOwner.GetILGenerator().DefineLabel();
                before[queryIndex].labels.Add(label);
                before[queryIndex].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                List<CodeInstruction> after = PlayerProjectileTargetsTranspiler(before, ArcMethod).ToList();
                Require(after.Count == before.Count + 1 && after[queryIndex].opcode == OpCodes.Ldarg_0
                    && after[queryIndex + 1].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerMeleeRoomTargets")),
                    "Melee query did not append Gun this before the static selector");
                Require(after[queryIndex].labels.SequenceEqual(before[queryIndex].labels)
                    && after[queryIndex].blocks.SequenceEqual(before[queryIndex].blocks)
                    && after[queryIndex + 1].labels.Count == 0 && after[queryIndex + 1].blocks.Count == 0,
                    "Melee query lost branch or exception metadata");
                for (int index = 0; index < before.Count; index++)
                    if (index != queryIndex)
                        Require(ReferenceEquals(before[index], after[index < queryIndex ? index : index + 1]),
                            "Non-query native instruction changed");
            });

            Check("melee-local-unregistered-replica", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor replica = plugin.Enemy(registered: false);
                AIActor native = plugin.Enemy(1.5f, replica: false);
                RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                List<AIActor> original = room.NativeEnemies;
                LocalGun().Strike(Vector2.zero);
                Require(Hit(replica) && native.healthHaver.damage.Count == 0,
                    "Local sword did not replace native targets with unregistered replicas");
                Require(ReferenceEquals(original, room.NativeEnemies) && original.Count == 1 && original[0] == native
                    && replica.ParentRoom == null, "Melee selection registered or reparented a replica");
            });

            Check("melee-room-floor-replica-membership", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor wanted = plugin.Enemy(registered: false);
                AIActor oldFloor = plugin.Enemy(1.2f, registered: false, floor: 6);
                AIActor otherRoom = plugin.Enemy(101f, registered: false);
                AIActor unmarked = plugin.Enemy(1.4f, registered: false, replica: false);
                AIActor outOfBounds = plugin.Enemy(201f, registered: false);
                plugin.enemyStates.Add(99, new EnemyState { floor = 7 });
                Gun gun = LocalGun();
                gun.Strike(Vector2.zero, radius: 300f);
                Require(Hit(wanted) && new[] { oldFloor, otherRoom, unmarked, outOfBounds }.All(actor => actor.healthHaver.damage.Count == 0),
                    "Melee did not select only current-floor room replicas");
                GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.second;
                gun.Strike(Vector2.zero, radius: 300f);
                Require(Hit(wanted) && Hit(otherRoom), "Melee used arc origin or stale room instead of owner room");
                plugin.myFloor = 6;
                GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.first;
                gun.Strike(Vector2.zero, radius: 300f);
                Require(Hit(oldFloor) && Hit(wanted), "Melee reused prior-floor candidates");
            });

            Check("melee-null-native-list", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor actor = plugin.Enemy(registered: false);
                GameManager.Instance.PrimaryPlayer.CurrentRoom.NativeEnemies = null;
                LocalGun().Strike(Vector2.zero);
                Require(Hit(actor), "Melee did not query replicas when native activeEnemies was null");
            });

            Check("melee-distance-and-hitbox", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor inside = plugin.Enemy(2.99f);
                AIActor edge = plugin.Enemy(3f);
                AIActor outside = plugin.Enemy(3.01f);
                AIActor large = plugin.Enemy(8f);
                large.specRigidbody.HitboxPixelCollider.UnitBottomLeft = new Vector2(2f, -1f);
                large.specRigidbody.HitboxPixelCollider.UnitDimensions = new Vector2(7f, 2f);
                LocalGun().Strike(Vector2.zero);
                Require(Hit(inside) && !Hit(edge) && !Hit(outside) && Hit(large)
                    && Same(large.healthHaver.direction, 2f, 0f) && PhysicsEngine.Instance.calls == 2,
                    "Native strict radius or closest hitbox point changed");
            });

            Check("melee-signed-angle", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor negative = plugin.Enemy(-1f, -1f);
                AIActor positive = plugin.Enemy(-1f, 1f);
                AIActor edge = plugin.Enemy(1f, 1f);
                Gun gun = LocalGun();
                gun.Strike(Vector2.zero, angle: BraveMathCollege.Atan2Degrees(edge.CenterPosition));
                Require(Hit(negative) && !Hit(positive) && !Hit(edge), "Native signed DeltaAngle or strict angular bound changed");
                gun.CurrentAngle = 135f;
                gun.Strike(Vector2.zero, angle: 1f);
                Require(Hit(positive), "Native CurrentAngle was not used");
            });

            Check("melee-occlusion-and-raycast", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor actor = plugin.Enemy();
                Gun gun = LocalGun();
                PhysicsEngine.Instance.blockers.Enqueue(new SpeculativeRigidbody());
                gun.Strike(Vector2.zero);
                Require(!Hit(actor), "Obstacle did not block sword damage");
                PhysicsEngine.Instance.blockers.Enqueue(actor.specRigidbody);
                gun.Strike(Vector2.zero);
                PhysicsEngine physics = PhysicsEngine.Instance;
                Require(Hit(actor) && physics.calls == 2 && RaycastResult.Pool.freed == 2
                    && physics.tiles && physics.bodies && physics.lastMask == 7
                    && Same(physics.origin, 0f, 0f) && Same(physics.direction, 1f, 0f) && Near(physics.distance, 1f),
                    "Native same-body ray acceptance, mask, geometry or release changed");
            });

            Check("melee-already-hit-and-sticky", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor first = plugin.Enemy();
                AIActor second = plugin.Enemy(2f);
                List<SpeculativeRigidbody> hit = new List<SpeculativeRigidbody>();
                Gun gun = LocalGun();
                gun.Strike(Vector2.zero, alreadyHit: hit);
                gun.Strike(Vector2.zero, alreadyHit: hit);
                Require(Hit(first) && Hit(second) && hit.Count == 2 && hit.Contains(first.specRigidbody)
                    && hit.Contains(second.specRigidbody) && StickyFrictionManager.Instance.damage.SequenceEqual(new[] { 12f })
                    && PhysicsEngine.Instance.calls == 2, "alreadyHit or first-hit sticky friction changed");
            });

            Check("melee-native-target-filters", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor normal = plugin.Enemy();
                AIActor gone = plugin.Enemy(); gone.IsGone = true;
                AIActor nonnormal = plugin.Enemy(); nonnormal.IsNormalEnemy = false;
                AIActor noBody = plugin.Enemy(); noBody.specRigidbody = null;
                AIActor noHealth = plugin.Enemy(); noHealth.healthHaver = null;
                AIActor noHitbox = plugin.Enemy(); noHitbox.specRigidbody.HitboxPixelCollider = null;
                AIActor destroyed = plugin.Enemy(); destroyed.destroyed = true;
                LocalGun().Strike(Vector2.zero);
                Require(Hit(normal) && new[] { gone, nonnormal, noBody, noHitbox, destroyed }.All(actor => !Hit(actor))
                    && noHealth.knockbackDoer.forces.Count == 0 && PhysicsEngine.Instance.calls == 1,
                    "Native normal/gone/body/health/hitbox/object filters changed");
            });

            Check("melee-no-extra-target-filters", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor actor = plugin.Enemy();
                actor.IsHarmlessEnemy = true; actor.IgnoreForRoomClear = true; actor.IsWorthShootingAt = false;
                RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                List<AIActor> roomClear = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
                Require(ReferenceEquals(room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All), room.NativeEnemies)
                    && !ReferenceEquals(roomClear, room.NativeEnemies) && roomClear.Count == 0 && room.NativeEnemies.Count == 1,
                    "Native All list identity or RoomClear copy policy changed");
                LocalGun().Strike(Vector2.zero);
                Require(Hit(actor), "Melee acquired extra projectile or room-clear filters");
            });

            Check("melee-multiple-bodies-once", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor actor = plugin.Enemy();
                actor.specRigidbody.HitboxPixelCollider = null;
                SpeculativeRigidbody body = new SpeculativeRigidbody {
                    HitboxPixelCollider = new PixelCollider { UnitBottomLeft = new Vector2(2f, 0f) } };
                actor.healthHaver.bodies.Add(body);
                actor.healthHaver.bodies.Add(body);
                PhysicsEngine.Instance.blockers.Enqueue(body);
                List<SpeculativeRigidbody> hit = new List<SpeculativeRigidbody>();
                LocalGun().Strike(Vector2.zero, alreadyHit: hit);
                Require(Hit(actor) && PhysicsEngine.Instance.calls == 1 && hit.Count == 1 && hit[0] == actor.specRigidbody,
                    "Native body scan, first success break or root alreadyHit identity changed");
            });

            Check("melee-damage-force-impact", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor actor = plugin.Enemy();
                Gun gun = LocalGun();
                gun.Strike(Vector2.zero, angle: 33f, damage: 25f, force: 18f);
                ProjectileImpactVFXPool impact = gun.DefaultModule.projectile.hitEffects;
                Require(actor.healthHaver.damage.SequenceEqual(new[] { 25f })
                    && actor.knockbackDoer.forces.SequenceEqual(new[] { 18f })
                    && Same(actor.healthHaver.direction, 1f, 0f) && Same(actor.knockbackDoer.direction, 1f, 0f)
                    && actor.healthHaver.source == GameManager.Instance.PrimaryPlayer.ActorName
                    && impact.targets.SequenceEqual(new[] { actor.transform }) && Same(impact.contact, 1f, 0f)
                    && Near(impact.angle, 33f) && Same(impact.velocity, 0f, 0f) && Same(impact.normal, 0f, 0f)
                    && impact.deathVfx && StickyFrictionManager.Instance.damage.Count == 0,
                    "Native damage, force, impact arguments or null alreadyHit semantics changed");
            });

            Check("melee-default-damage-force", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor actor = plugin.Enemy();
                Gun gun = LocalGun();
                gun.Strike(Vector2.zero);
                gun.Strike(Vector2.zero, damage: 0f, force: 0f);
                actor.knockbackDoer = null;
                gun.Strike(Vector2.zero);
                Require(actor.healthHaver.damage.SequenceEqual(new[] { 12f, 12f, 12f })
                    && gun.DefaultModule.projectile.hitEffects.targets.Count == 3,
                    "Native default projectile damage or absent knockback handling changed");
            });

            Check("melee-nested-projectile-query", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor first = plugin.Enemy();
                AIActor second = plugin.Enemy(2f);
                AIActor remoteRoom = plugin.Enemy(101f, registered: false);
                Projectile projectile = new Projectile { Owner = GameManager.Instance.PrimaryPlayer };
                RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                List<AIActor> projectileList = PlayerProjectileRoomTargets(room, RoomHandler.ActiveEnemyType.All, projectile);
                List<AIActor> nested = null;
                first.healthHaver.onDamage = delegate {
                    Require(projectileList.Count == 2 && projectileList.Contains(first) && projectileList.Contains(second),
                        "Melee cleared an existing projectile query list");
                    nested = PlayerProjectileRoomTargets(GameManager.Instance.Dungeon.data.second, RoomHandler.ActiveEnemyType.All, projectile);
                };
                LocalGun().Strike(Vector2.zero);
                Require(Hit(first) && Hit(second) && !Hit(remoteRoom) && ReferenceEquals(projectileList, nested)
                    && nested.Count == 1 && nested[0] == remoteRoom && room.NativeEnemies.Count == 2,
                    "Nested projectile query overwrote the melee list or changed projectile reuse");
            });

            Check("melee-host-native-room", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.IsClient = false;
                AIActor native = plugin.Enemy(replica: false);
                AIActor replica = plugin.Enemy(2f, registered: false);
                LocalGun().Strike(Vector2.zero);
                Require(Hit(native) && !Hit(replica), "Host sword stopped using native room targets");
            });

            Check("melee-foreign-owner-native-room", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor native = plugin.Enemy(101f, replica: false);
                AIActor replica = plugin.Enemy(102f, registered: false);
                PlayerController foreign = new PlayerController { CurrentRoom = GameManager.Instance.Dungeon.data.second };
                new Gun(foreign).Strike(new Vector2(100f, 0f));
                Require(Hit(native) && !Hit(replica), "Foreign player sword stopped using its native room");
            });

            Check("melee-inactive-native-room", delegate {
                foreach (bool missingPlugin in new[] { false, true })
                {
                    EtgMultiplayerPlugin plugin = Fresh();
                    AIActor native = plugin.Enemy(replica: false);
                    AIActor replica = plugin.Enemy(2f, registered: false);
                    if (missingPlugin) Instance = null; else plugin.sessionStarted = false;
                    LocalGun().Strike(Vector2.zero);
                    Require(Hit(native) && !Hit(replica), "Inactive session or absent plugin changed native sword query");
                }
            });

            Check("melee-ai-owner-native-room", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor native = plugin.Enemy(101f, replica: false);
                AIActor replica = plugin.Enemy(102f, registered: false);
                AIActor owner = new AIActor { ParentRoom = GameManager.Instance.Dungeon.data.second };
                new Gun(owner).Strike(new Vector2(100f, 0f));
                Require(Hit(native) && !Hit(replica), "AI-owned gun stopped using native ParentRoom");
            });

            Check("melee-null-owner-room-empty", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor actor = plugin.Enemy();
                new Gun(null).Strike(Vector2.zero);
                new Gun(new GameActor()).Strike(Vector2.zero);
                new Gun(new PlayerController()).Strike(Vector2.zero);
                new Gun(new AIActor()).Strike(Vector2.zero);
                Require(!Hit(actor) && PhysicsEngine.Instance.calls == 0, "Native missing owner/room early return changed");
                plugin.enemyStates.Clear();
                GameManager.Instance.PrimaryPlayer.CurrentRoom.NativeEnemies.Clear();
                LocalGun().Strike(Vector2.zero);
                plugin.IsClient = false;
                GameManager.Instance.PrimaryPlayer.CurrentRoom.NativeEnemies = null;
                LocalGun().Strike(Vector2.zero);
                Require(PhysicsEngine.Instance.calls == 0, "Empty replica or null native list produced damage");
            });

            Console.WriteLine("MELEE_TARGETS checks=" + checks + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
