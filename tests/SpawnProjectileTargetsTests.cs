using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class MonoBehaviour : Component { }
    public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string title) { } }
    public partial class Component
    {
        public GameObject gameObject { get { return new GameObject { component = this }; } }
    }
    public sealed class GameObject : Object
    {
        public Component component;
        public T GetComponent<T>() where T : class { return component as T ?? component.GetComponent<T>(); }
    }
    public partial struct Vector2
    {
        public static Vector2 right { get { return new Vector2(1f, 0f); } }
    }
    public partial struct Vector3
    {
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator *(Vector3 value, float scale)
        { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
    }
    public partial struct Quaternion
    {
        public static Vector3 operator *(Quaternion rotation, Vector2 vector)
        {
            Vector2 result = BraveMathCollege.DegreesToVector(rotation.angle + vector.ToAngle(), vector.magnitude);
            return new Vector3(result.x, result.y, 0f);
        }
    }
    public sealed partial class Transform
    {
        public Vector3 eulerAngles { get { return new Vector3(0f, 0f, rotation.angle); } }
    }
    public static partial class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
}

public sealed class ShowInInspectorIfAttribute : Attribute
{
    public ShowInInspectorIfAttribute(string field, bool invert) { }
}
public static class SpawnVectorConversions
{
    public static IntVector2 IntXY(this Vector3 position)
    { return new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y)); }
    public static Vector3 ToVector3ZUp(this Vector2 position, float depth = 0f)
    { return new Vector3(position.x, position.y, depth); }
}
public static partial class BraveMathCollege
{
    public static float Atan2Degrees(Vector2 vector) { return vector.ToAngle(); }
}
public static class BraveTime { public static float DeltaTime; }
public partial class PlayerController
{
    public Vector2 CenterPosition;
    public readonly List<Projectile> postprocessed = new List<Projectile>();
    public void DoPostProcessProjectile(Projectile projectile) { postprocessed.Add(projectile); }
}
public partial class GameManager
{
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
}
public sealed class FixtureAnimationClip { public string name = "idle"; }
public sealed class FixtureAnimator
{
    public FixtureAnimationClip CurrentClip = new FixtureAnimationClip();
    public void PlayForDuration(string name, float duration, string returnClip, bool returnToLoopSection) { }
}
public partial class tk2dBaseSprite
{
    public FixtureAnimator spriteAnimator = new FixtureAnimator();
    public object Collection;
    public int spriteId;
    public void SetSprite(object collection, int identifier) { Collection = collection; spriteId = identifier; }
}
public sealed class ProjectileData
{
    public float damage = 5f, speed = 10f, force = 2f;
}
public partial class Projectile
{
    public bool SpawnedFromOtherPlayerProjectile, Inverted, shouldFlipHorizontally, shouldFlipVertically;
    public Component Shooter;
    public tk2dBaseSprite sprite;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public ProjectileData baseData = new ProjectileData();
    public float AdditionalScaleMultiplier = 1f, GetCachedBaseDamage;
}
public sealed class RobotechProjectile : Projectile { public Vector2 initialOverrideTargetPoint; }
public sealed class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter;
    public void Reinitialize() { }
    public void RegisterTemporaryCollisionException(SpeculativeRigidbody body, float minimum, float maximum) { }
}
public sealed class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { }
}
public static class AkSoundEngine
{
    public static uint PostEvent(string name, GameObject source) { return 0; }
}
public static class SpawnManager
{
    public sealed class SpawnRecord
    {
        public Projectile prefab, projectile;
        public Vector3 position;
        public float angle;
    }
    public static readonly List<SpawnRecord> spawned = new List<SpawnRecord>();
    public static GameObject SpawnProjectile(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        Projectile source = prefab.GetComponent<Projectile>();
        Projectile child = new Projectile();
        child.baseData.damage = source.baseData.damage;
        child.baseData.speed = source.baseData.speed;
        child.baseData.force = source.baseData.force;
        child.transform.position = position;
        child.transform.rotation = rotation;
        spawned.Add(new SpawnRecord { prefab = source, projectile = child, position = position, angle = rotation.angle });
        return child.gameObject;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string SpawnPatchOwner = "etgm.1090.spawn.fixture";
        private static readonly MethodInfo SpawnUpdate = AccessTools.Method(typeof(SpawnProjModifier), "Update");
        private static readonly FieldInfo SpawnProjectileField = AccessTools.Field(typeof(SpawnProjModifier), "p");
        private static readonly FieldInfo SpawnCachedProjectile = AccessTools.Field(typeof(SpawnProjModifier), "m_projectile");
        private static readonly FieldInfo SpawnElapsed = AccessTools.Field(typeof(SpawnProjModifier), "elapsed");

        private static EtgMultiplayerPlugin FreshSpawn()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            SpawnManager.spawned.Clear();
            UnityEngine.Random.choices.Clear();
            UnityEngine.Random.upperBounds.Clear();
            UnityEngine.Random.floatCalls = 0;
            BraveTime.DeltaTime = 0f;
            FieldInfo enemies = AccessTools.Field(typeof(RoomHandler), "activeEnemies");
            enemies.SetValue(GameManager.Instance.Dungeon.data.first, GameManager.Instance.Dungeon.data.first.enemies);
            enemies.SetValue(GameManager.Instance.Dungeon.data.second, GameManager.Instance.Dungeon.data.second.enemies);
            return plugin;
        }

        private static SpawnProjModifier LocalSpawner(float horizontal = 0f, float vertical = 0f)
        {
            Projectile projectile = LocalProjectile(horizontal);
            projectile.Shooter = new SpeculativeRigidbody();
            SpawnProjModifier modifier = new SpawnProjModifier {
                attachedProjectile = projectile,
                attachedRigidbody = new SpeculativeRigidbody { UnitCenter = new Vector2(horizontal, vertical) },
                spawnProjectilesInFlight = true, usesComplexSpawnInFlight = true, inFlightAimAtEnemies = true,
                inFlightSpawnCooldown = 2f, numToSpawnInFlight = 1, projectileToSpawnInFlight = new Projectile()
            };
            modifier.transform.position = new Vector3(horizontal, vertical, 0f);
            return modifier;
        }

        private static void TickSpawn(SpawnProjModifier modifier, float elapsed)
        {
            BraveTime.DeltaTime = elapsed;
            SpawnUpdate.Invoke(modifier, null);
        }

        private static bool SpawnedAtAngle(int index, float angle)
        { return SpawnManager.spawned.Count > index && Near(SpawnManager.spawned[index].angle, angle); }

        private static void RequireSpawnOwnership(SpawnProjModifier modifier)
        {
            Require(SpawnManager.spawned.All(record => record.projectile.Owner == modifier.attachedProjectile.Owner
                && record.projectile.Shooter == modifier.attachedProjectile.Shooter
                && record.projectile.SpawnedFromOtherPlayerProjectile && record.prefab == modifier.projectileToSpawnInFlight),
                "native SpawnProjectile changed prefab, Owner, Shooter or spawned flag");
        }

        public static int RunSpawn()
        {
            try
            {
                new EtgMultiplayerPlugin().InstallPlayerProjectileTargetHooks(new Harmony(SpawnPatchOwner));
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR installation | " + error);
                return 2;
            }

            Check("spawn-il-query-p-stack-preserved", delegate {
                Patches patches = Harmony.GetPatchInfo(SpawnUpdate);
                Require(patches != null && patches.Transpilers.Any(patch => patch.owner == SpawnPatchOwner),
                    "Spawn installer did not patch Update");
                MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetRandomActiveEnemy", new Type[] { typeof(bool) });
                MethodInfo adapter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerProjectileRandomRoomTarget");
                ILGenerator generator;
                List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(SpawnUpdate, out generator);
                Require(original.Count(instruction => instruction.Calls(query)) == 1,
                    "native Update must contain one random room query");
                int queryIndex = original.FindIndex(instruction => instruction.Calls(query));
                int initialization = original.FindIndex(instruction => instruction.opcode == OpCodes.Stfld
                    && Equals(instruction.operand, SpawnProjectileField));
                Require(initialization >= 0 && initialization < queryIndex && SpawnProjectileField.IsPrivate,
                    "native Update did not initialize its private p before the query");
                original[queryIndex].labels.Add(generator.DefineLabel());
                original[queryIndex].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                List<CodeInstruction> changed = PlayerProjectileTargetsTranspiler(original, SpawnUpdate).ToList();
                Require(changed.Count == original.Count + 2 && changed[queryIndex].opcode == OpCodes.Ldarg_0
                    && changed[queryIndex + 1].opcode == OpCodes.Ldfld
                    && Equals(changed[queryIndex + 1].operand, SpawnProjectileField)
                    && changed[queryIndex + 2].Calls(adapter), "Spawn query stack is not room,bool,this.p");
                Require(changed[queryIndex].labels.SequenceEqual(original[queryIndex].labels)
                    && changed[queryIndex].blocks.SequenceEqual(original[queryIndex].blocks)
                    && changed[queryIndex + 1].labels.Count == 0 && changed[queryIndex + 1].blocks.Count == 0
                    && changed[queryIndex + 2].labels.Count == 0 && changed[queryIndex + 2].blocks.Count == 0
                    && changed.Count(instruction => instruction.Calls(query)) == 0,
                    "Spawn query metadata was lost or duplicated");
                Require(original.Take(queryIndex).Concat(original.Skip(queryIndex + 1)).SequenceEqual(
                    changed.Take(queryIndex).Concat(changed.Skip(queryIndex + 3))),
                    "Spawn transpiler changed instructions outside the query");
            });

            Check("spawn-update-initializes-p-before-query", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn(); plugin.AddTarget(0f, 5f);
                SpawnProjModifier modifier = LocalSpawner();
                Require(SpawnProjectileField.GetValue(modifier) == null && SpawnCachedProjectile.GetValue(modifier) == null,
                    "fixture preinitialized a native projectile field");
                TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, 90f),
                    "Update did not spawn toward the local replica using initialized p");
                Require(ReferenceEquals(SpawnProjectileField.GetValue(modifier), modifier.attachedProjectile)
                    && ReferenceEquals(SpawnCachedProjectile.GetValue(modifier), modifier.attachedProjectile),
                    "native Update and SpawnProjectile did not initialize their separate fields");
                RequireSpawnOwnership(modifier);
            });

            Check("spawn-random-filters-and-single-draw", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn();
                plugin.AddTarget(1f, 1f).IsHarmlessEnemy = true;
                plugin.AddTarget(2f, 1f).destroyed = true;
                plugin.enemyStates.Add(3, new EnemyState { floor = 7 });
                plugin.AddTarget(5f, 0f);
                AIActor selected = plugin.AddTarget(0f, 5f);
                selected.IsGone = true; selected.IsWorthShootingAt = false;
                selected.dead = true; selected.vulnerable = false; selected.IgnoreForRoomClear = true;
                selected.UniquePlayerTargetFlag = true;
                SpawnProjModifier modifier = LocalSpawner();
                UnityEngine.Random.choices.Enqueue(1);
                TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, 90f)
                    && UnityEngine.Random.upperBounds.SequenceEqual(new int[] { 2 }) && UnityEngine.Random.floatCalls == 0,
                    "local random selection did not retain valid nonharmless candidates with one draw");
                Require(GameManager.Instance.Dungeon.data.first.enemies.Count == 0
                    && !plugin.enemyStates[5].visible && !plugin.enemyStates[5].hittable,
                    "fixture did not keep invisible unhittable replicas outside native registration");
            });

            Check("spawn-room-floor-replica-membership", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn();
                plugin.AddTarget(105f, -1f, 6); plugin.AddTarget(105f, -2f, 7, false);
                plugin.AddTarget(0f, 3f); plugin.AddTarget(300f, 3f); plugin.AddTarget(105f, 5f);
                SpawnProjModifier modifier = LocalSpawner(105f);
                modifier.attachedProjectile.LastPosition = new Vector2(0f, 0f);
                TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, 90f)
                    && UnityEngine.Random.upperBounds.SequenceEqual(new int[] { 1 }),
                    "Spawn did not query replicas in the modifier room and current floor");
                Require(GameManager.Instance.PrimaryPlayer.CurrentRoom == GameManager.Instance.Dungeon.data.first
                    && SpawnManager.spawned[0].position.XY() == new Vector2(105f, 0f),
                    "fixture failed to separate modifier room from owner and LastPosition");
            });

            Check("spawn-resource-cooldown-and-owner", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn(); plugin.AddTarget(3f, 9f);
                SpawnProjModifier modifier = LocalSpawner(3f, 4f);
                TickSpawn(modifier, 1f); TickSpawn(modifier, 1f);
                Require(SpawnManager.spawned.Count == 0 && UnityEngine.Random.upperBounds.Count == 0,
                    "native cooldown fired at or before the two-second boundary");
                TickSpawn(modifier, 0.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, 90f),
                    "198 cooldown elapsed without a replica-directed child");
                Require(Near((float)SpawnElapsed.GetValue(modifier), 0.25f)
                    && SpawnManager.spawned[0].position.XY() == new Vector2(3f, 4f),
                    "native cooldown residual or rigidbody spawn position changed");
                TickSpawn(modifier, 1.75f);
                Require(SpawnManager.spawned.Count == 1, "native residual timer fired at equality");
                TickSpawn(modifier, 0.25f);
                Require(SpawnManager.spawned.Count == 2 && UnityEngine.Random.upperBounds.Count == 2,
                    "native cooldown did not repeat one child per elapsed interval");
                RequireSpawnOwnership(modifier);
            });

            Check("spawn-reduced-cooldown", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn(); plugin.AddTarget(0f, 5f);
                SpawnProjModifier modifier = LocalSpawner(); modifier.inFlightSpawnCooldown = 0.5f;
                TickSpawn(modifier, 0.5f);
                Require(SpawnManager.spawned.Count == 0, "reduced cooldown fired at equality");
                TickSpawn(modifier, 0.125f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, 90f)
                    && Near((float)SpawnElapsed.GetValue(modifier), 0.125f),
                    "reduced cooldown did not retain replica targeting and native residual");
            });

            Check("spawn-native-duplicate-break", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn();
                RoomHandler room = GameManager.Instance.Dungeon.data.first;
                room.enemies.Add(plugin.AddTarget(5f, 0f)); room.enemies.Add(plugin.AddTarget(0f, 5f));
                SpawnProjModifier modifier = LocalSpawner(); modifier.numToSpawnInFlight = 3;
                UnityEngine.Random.choices.Enqueue(0); UnityEngine.Random.choices.Enqueue(0); UnityEngine.Random.choices.Enqueue(1);
                TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, 0f)
                    && UnityEngine.Random.upperBounds.SequenceEqual(new int[] { 2, 2 }) && UnityEngine.Random.choices.Count == 1,
                    "native repeated-target break retried or consumed the remaining loop");
                RequireSpawnOwnership(modifier);
            });

            Check("spawn-native-distinct-loop", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn();
                RoomHandler room = GameManager.Instance.Dungeon.data.first;
                room.enemies.Add(plugin.AddTarget(5f, 0f)); room.enemies.Add(plugin.AddTarget(0f, 5f));
                SpawnProjModifier modifier = LocalSpawner(); modifier.numToSpawnInFlight = 3;
                UnityEngine.Random.choices.Enqueue(0); UnityEngine.Random.choices.Enqueue(1); UnityEngine.Random.choices.Enqueue(0);
                TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 3 && SpawnedAtAngle(0, 0f) && SpawnedAtAngle(1, 90f)
                    && SpawnedAtAngle(2, 0f) && UnityEngine.Random.upperBounds.SequenceEqual(new int[] { 2, 2, 2 }),
                    "native loop stopped treating only the immediately previous target as duplicate");
                RequireSpawnOwnership(modifier);
            });

            Check("spawn-empty-and-harmless-break", delegate {
                for (int mode = 0; mode < 2; mode++)
                {
                    EtgMultiplayerPlugin plugin = FreshSpawn();
                    if (mode == 1)
                    {
                        AIActor harmless = plugin.AddTarget(0f, 5f); harmless.IsHarmlessEnemy = true;
                        AIActor destroyed = plugin.AddTarget(5f, 0f); destroyed.destroyed = true;
                        GameManager.Instance.Dungeon.data.first.enemies.AddRange(new AIActor[] { null, harmless, destroyed });
                    }
                    SpawnProjModifier modifier = LocalSpawner(); modifier.numToSpawnInFlight = 3;
                    TickSpawn(modifier, 2.25f);
                    Require(SpawnManager.spawned.Count == 0 && UnityEngine.Random.upperBounds.Count == 0
                        && Near((float)SpawnElapsed.GetValue(modifier), 0.25f)
                        && SpawnCachedProjectile.GetValue(modifier) == null,
                        "empty valid candidates did not break without drawing or spawning");
                }
            });

            Check("spawn-host-native-query", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn(); plugin.IsClient = false; plugin.AddTarget(0f, 5f);
                GameManager.Instance.Dungeon.data.first.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -5f) });
                SpawnProjModifier modifier = LocalSpawner(); TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, -90f), "host Spawn stopped querying native enemies");
                RequireSpawnOwnership(modifier);
            });

            Check("spawn-foreign-owner-native-query", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn(); plugin.AddTarget(0f, 5f);
                GameManager.Instance.Dungeon.data.first.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -5f) });
                SpawnProjModifier modifier = LocalSpawner(); modifier.attachedProjectile.Owner = new PlayerController();
                TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, -90f), "foreign Spawn stopped querying native enemies");
                RequireSpawnOwnership(modifier);
            });

            Check("spawn-nonplayer-owner-native-query", delegate {
                for (int mode = 0; mode < 2; mode++)
                {
                    EtgMultiplayerPlugin plugin = FreshSpawn(); plugin.AddTarget(0f, 5f);
                    GameManager.Instance.Dungeon.data.first.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -5f) });
                    SpawnProjModifier modifier = LocalSpawner(); modifier.attachedProjectile.Owner = mode == 0 ? new AIActor() : null;
                    TickSpawn(modifier, 2.25f);
                    Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, -90f), "nonplayer Spawn stopped querying native enemies");
                    RequireSpawnOwnership(modifier);
                }
            });

            Check("spawn-inactive-native-query", delegate {
                for (int mode = 0; mode < 2; mode++)
                {
                    EtgMultiplayerPlugin plugin = FreshSpawn(); plugin.AddTarget(0f, 5f);
                    GameManager.Instance.Dungeon.data.first.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -5f) });
                    SpawnProjModifier modifier = LocalSpawner();
                    if (mode == 0) Instance = null; else plugin.sessionStarted = false;
                    TickSpawn(modifier, 2.25f);
                    Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, -90f), "inactive Spawn stopped querying native enemies");
                    RequireSpawnOwnership(modifier);
                }
            });

            Check("spawn-disabled-flight-retains-timer", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn();
                GameManager.Instance.Dungeon.data.first.enemies.Add(plugin.AddTarget(0f, 5f));
                SpawnProjModifier modifier = LocalSpawner(); modifier.spawnProjectilesInFlight = false;
                TickSpawn(modifier, 10f);
                Require(SpawnManager.spawned.Count == 0 && Near((float)SpawnElapsed.GetValue(modifier), 0f)
                    && ReferenceEquals(SpawnProjectileField.GetValue(modifier), modifier.attachedProjectile),
                    "disabled flight advanced its timer or skipped native p initialization");
                modifier.spawnProjectilesInFlight = true; TickSpawn(modifier, 2f);
                Require(SpawnManager.spawned.Count == 0, "disabled time leaked into the enabled cooldown");
                TickSpawn(modifier, 0.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, 90f), "enabled flight did not resume its native timer");
            });

            Check("spawn-non-aim-flight-keeps-native-path", delegate {
                EtgMultiplayerPlugin plugin = FreshSpawn(); plugin.AddTarget(0f, 5f);
                SpawnProjModifier modifier = LocalSpawner(); modifier.inFlightAimAtEnemies = false; modifier.numToSpawnInFlight = 2;
                TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 2 && SpawnedAtAngle(0, -45f) && SpawnedAtAngle(1, 45f)
                    && UnityEngine.Random.upperBounds.Count == 0, "non-aimed flight angles or query behavior changed");
                RequireSpawnOwnership(modifier);
            });

            Check("spawn-source-transform-keeps-native-path", delegate {
                FreshSpawn(); SpawnProjModifier modifier = LocalSpawner(); modifier.usesComplexSpawnInFlight = false;
                modifier.InFlightSourceTransform = new Transform { position = new Vector3(7f, 8f, 0f), rotation = Quaternion.Euler(0f, 0f, 30f) };
                TickSpawn(modifier, 2.25f);
                Require(SpawnManager.spawned.Count == 1 && SpawnedAtAngle(0, 30f)
                    && SpawnManager.spawned[0].position.XY() == new Vector2(7f, 8f)
                    && UnityEngine.Random.upperBounds.Count == 0, "source-transform flight changed or queried targets");
                RequireSpawnOwnership(modifier);
            });

            Console.WriteLine("SPAWN_PROJECTILE_TARGETS checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class SpawnProjectileTargetsTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunSpawn(); }
}
