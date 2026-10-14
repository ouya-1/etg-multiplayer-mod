#if REFLECTION_PARENT_SHAPES
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;

// Independent CLR contract models for the reflection slices. The game assembly is
// read as metadata only; Unity object lifetime and non-reflection sword work are probes.
public static class ParentShapeProbe
{
    public static readonly List<Transform> removed = new List<Transform>();
    public static readonly List<Tuple<Projectile, float>> postprocessed =
        new List<Tuple<Projectile, float>>();
    public static Action<Projectile, float> postprocess;
    public static Action outsideSwordReflection;
    public static int swordOutsideCalls, blankBranchCalls;

    public static void Reset()
    {
        removed.Clear();
        postprocessed.Clear();
        postprocess = null;
        outsideSwordReflection = null;
        swordOutsideCalls = blankBranchCalls = 0;
    }
}

namespace PathologicalGames
{
    public sealed class SpawnPool
    {
        public void Remove(Transform instance) { ParentShapeProbe.removed.Add(instance); }
    }
}

public static class SpawnManager
{
    private static readonly PathologicalGames.SpawnPool pool = new PathologicalGames.SpawnPool();
    public static PathologicalGames.SpawnPool PoolManager { get { return pool; } }
}

public sealed partial class PlayerController
{
    public void CustomPostProcessProjectile(Projectile projectile, float effectChanceScalar)
    {
        CustomPostProcessCalls++;
        ParentShapeProbe.postprocessed.Add(Tuple.Create(projectile, effectChanceScalar));
        if (ParentShapeProbe.postprocess != null)
            ParentShapeProbe.postprocess(projectile, effectChanceScalar);
    }
}

public sealed partial class AIActor { public bool IsNormalEnemy = true; }
public sealed partial class Sprite { public Vector2 WorldCenter; }
public sealed partial class Projectile { public bool IsReflectedBySword = true; }

public partial class PassiveReflectItem
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int ReflectBulletsInRange(Vector2 center, float radius, bool retarget, GameActor owner,
        float speed, float scale = 1f, float damage = 1f, bool postprocess = false)
    {
        int reflected = 0;
        float squared = radius * radius;
        ReadOnlyCollection<Projectile> projectiles = StaticReferenceManager.AllProjectiles.AsReadOnly();
        ReflectBulletsInRangeCalls++;
        for (int i = 0; i < projectiles.Count; i++)
        {
            Projectile p = projectiles[i];
            if (p == null || p.Owner is PlayerController || p.specRigidbody == null || p.sprite == null)
                continue;
            if ((p.sprite.WorldCenter - center).sqrMagnitude > squared) continue;
            ReflectBulletCallsInsideRange++;
            ReflectBullet(p, retarget, owner, speed, scale, damage, 0f);
            reflected++;
            if (postprocess && owner is PlayerController)
            {
                SpawnManager.PoolManager.Remove(p.transform);
                ((PlayerController)owner).CustomPostProcessProjectile(p, 1f);
            }
        }
        return reflected;
    }
}

public partial class Gun
{
    public bool HeroSwordDoesntBlank = true;
    public readonly Transform m_casingLaunchAttachPoint =
        new Transform { position = new Vector3(2f, 0f, 0f) };
    public readonly Transform PrimaryHandAttachPoint = new Transform();
    public float CurrentAngle;

    private static float ShapeDeltaAngle(float current, float target)
    {
        float delta = Mathf.Repeat(target - current, 360f);
        return delta > 180f ? delta - 360f : delta;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void HandleHeroSwordSlash(List<SpeculativeRigidbody> hit, Vector2 origin, int slashId)
    {
        float radius = ((Vector2)m_casingLaunchAttachPoint.position
            - (Vector2)PrimaryHandAttachPoint.position).magnitude * 1.85f;
        float squared = radius * radius;
        if (HeroSwordDoesntBlank)
        {
            ReadOnlyCollection<Projectile> projectiles = StaticReferenceManager.AllProjectiles.AsReadOnly();
            for (int i = projectiles.Count - 1; i >= 0; i--)
            {
                Projectile p = projectiles[i];
                if (p == null || p.Owner is PlayerController || !p.IsReflectedBySword
                    || p.LastReflectedSlashId == slashId) continue;
                AIActor enemy = p.Owner as AIActor;
                if (enemy != null && !enemy.IsNormalEnemy) continue;
                Vector2 offset = p.sprite.WorldCenter - origin;
                if (offset.sqrMagnitude >= squared) continue;
                float angle = (float)(Math.Atan2(offset.y, offset.x) * 180.0 / Math.PI);
                if (ShapeDeltaAngle(CurrentAngle, angle) >= 45f) continue;
                PassiveReflectItem.ReflectBullet(p, true, m_owner, 2f, 1f, 1f, 0f);
                p.LastReflectedSlashId = slashId;
            }
        }
        else ParentShapeProbe.blankBranchCalls++;
        // The game's damage, breakables and already-hit processing are outside the
        // adapted slice. This probe detects accidental replay/skipping, not their semantics.
        ParentShapeProbe.swordOutsideCalls++;
        if (ParentShapeProbe.outsideSwordReflection != null)
            ParentShapeProbe.outsideSwordReflection();
    }

    public void TestShapeSlash(List<SpeculativeRigidbody> hit, Vector2 origin, int slashId)
    { HandleHeroSwordSlash(hit, origin, slashId); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int parentShapeChecks, parentShapeFailures;
        private static Projectile parentShapeCancelled;
        private static Action parentShapeBeforeCancel;
        private static int parentShapeSuppressed;
        private static Projectile parentShapeFinalizerNested;
        private static int parentShapeLateFinalizerCalls;

        private static string ShapeTypeName(Type type)
        {
            if (!type.IsGenericType) return type.FullName;
            return type.GetGenericTypeDefinition().FullName + "<"
                + string.Join(",", type.GetGenericArguments().Select(ShapeTypeName).ToArray()) + ">";
        }

        private static MethodDefinition ShapeMethod(ModuleDefinition game, Type fixture, string name)
        {
            TypeDefinition type = game.Types.Single(t => t.FullName == fixture.FullName);
            MethodDefinition method = type.Methods.Single(m => m.Name == name);
            MethodInfo model = fixture.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static);
            Require(model != null && method.IsStatic == model.IsStatic
                && method.ReturnType.FullName == ShapeTypeName(model.ReturnType)
                && method.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(
                    model.GetParameters().Select(p => ShapeTypeName(p.ParameterType))),
                "The game and CLR parent signatures differ: " + name);
            return method;
        }

        private static Instruction ShapeCall(MethodDefinition method, string owner, string name)
        {
            return method.Body.Instructions.Single(i => {
                MethodReference call = i.Operand as MethodReference;
                return call != null && call.DeclaringType.FullName == owner && call.Name == name;
            });
        }

        private static void VerifyParentShapeMetadata(string gameAssembly)
        {
            using (ModuleDefinition game = ModuleDefinition.ReadModule(gameAssembly))
            {
                MethodDefinition range = ShapeMethod(game, typeof(PassiveReflectItem), "ReflectBulletsInRange");
                Instruction reflection = ShapeCall(range, "PassiveReflectItem", "ReflectBullet");
                Require(reflection.Next.OpCode.Code == Code.Ldloc_0
                    && reflection.Next.Next.OpCode.Code == Code.Ldc_I4_1
                    && reflection.Next.Next.Next.OpCode.Code == Code.Add
                    && reflection.Next.Next.Next.Next.OpCode.Code == Code.Stloc_0
                    && range.Body.Instructions[range.Body.Instructions.Count - 2].OpCode.Code == Code.Ldloc_0
                    && range.Body.Instructions.Last().OpCode.Code == Code.Ret,
                    "The game range no longer returns its post-reflection counter.");
                Instruction remove = ShapeCall(range, "PathologicalGames.SpawnPool", "Remove");
                Instruction post = ShapeCall(range, "PlayerController", "CustomPostProcessProjectile");
                MethodReference removeMethod = (MethodReference)remove.Operand;
                MethodReference postMethod = (MethodReference)post.Operand;
                Require(removeMethod.ReturnType.FullName == "System.Void"
                    && removeMethod.Parameters.Count == 1
                    && removeMethod.Parameters[0].ParameterType.FullName == "UnityEngine.Transform"
                    && postMethod.ReturnType.FullName == "System.Void"
                    && postMethod.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(
                        new[] { "Projectile", "System.Single" })
                    && post.Previous.OpCode.Code == Code.Ldc_R4 && (float)post.Previous.Operand == 1f
                    && reflection.Offset < remove.Offset && remove.Offset < post.Offset,
                    "The game range pool/postprocess contract changed.");
                ShapeCall(range, "StaticReferenceManager", "get_AllProjectiles");
                ShapeCall(range, "SpawnManager", "get_PoolManager");

                MethodDefinition sword = ShapeMethod(game, typeof(Gun), "HandleHeroSwordSlash");
                Instruction swordReflection = ShapeCall(sword, "PassiveReflectItem", "ReflectBullet");
                Instruction slashWrite = ShapeCall(sword, "Projectile", "set_LastReflectedSlashId");
                Require(swordReflection.Next.Next.OpCode.Code == Code.Ldarg_3
                    && ReferenceEquals(swordReflection.Next.Next.Next, slashWrite)
                    && swordReflection.Previous.OpCode.Code == Code.Ldc_R4
                    && (float)swordReflection.Previous.Operand == 0f
                    && (float)swordReflection.Previous.Previous.Operand == 1f
                    && (float)swordReflection.Previous.Previous.Previous.Operand == 1f
                    && (float)swordReflection.Previous.Previous.Previous.Previous.Operand == 2f,
                    "The game sword reflection parameters or slash tail changed.");
                ShapeCall(sword, "Projectile", "get_IsReflectedBySword");
                ShapeCall(sword, "Projectile", "get_LastReflectedSlashId");
                Require(sword.Body.Instructions.Any(i => {
                    FieldReference field = i.Operand as FieldReference;
                    return field != null && field.DeclaringType.FullName == "AIActor"
                        && field.Name == "IsNormalEnemy";
                }), "The game sword enemy filter changed.");
                Require(sword.Body.Instructions.Any(i => {
                    MethodReference call = i.Operand as MethodReference;
                    return i.Offset < swordReflection.Offset && call != null
                        && call.DeclaringType.FullName == "StaticReferenceManager"
                        && call.Name == "get_AllProjectiles";
                }), "The sword reflection no longer reads the global projectile collection.");
                Console.WriteLine("PARENT_SHAPE_METADATA=VERIFIED RANGE_REFLECT=" + reflection.Offset
                    + " RANGE_REMOVE=" + remove.Offset + " RANGE_POST=" + post.Offset
                    + " GUN_REFLECT=" + swordReflection.Offset + " GUN_SLASH=" + slashWrite.Offset);
            }
        }

        private static void ParentShapeCase(string name, Action body)
        {
            parentShapeChecks++;
            Instance = null;
            parentShapeCancelled = null;
            parentShapeBeforeCancel = null;
            parentShapeSuppressed = 0;
            parentShapeFinalizerNested = null;
            parentShapeLateFinalizerCalls = 0;
            StaticReferenceManager.AllProjectiles.Clear();
            PassiveReflectItem.InRange.Clear();
            PassiveReflectItem.ReflectBulletsInRangeCalls = 0;
            PassiveReflectItem.ReflectBulletCallsInsideRange = 0;
            ReflectionCallerFixture.body = null;
            ParentShapeProbe.Reset();
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception e) {
                parentShapeFailures++;
                Console.WriteLine("FAIL " + name + ": " + e.GetType().FullName + ": " + e.Message);
            }
        }

        private static Projectile ParentShapeShot(GameActor owner, float x = 0.5f, float y = 0f)
        {
            Projectile p = new Projectile { Owner = owner, Shooter = owner == null ? null : owner.specRigidbody };
            p.specRigidbody.projectile = p;
            p.sprite.WorldCenter = new Vector2(x, y);
            return p;
        }

        private static void ParentShapeSetWorld(params Projectile[] shots)
        {
            StaticReferenceManager.AllProjectiles.Clear();
            StaticReferenceManager.AllProjectiles.AddRange(shots);
        }

        private static bool ParentShapeReflectionPrefix(Projectile p)
        {
            if (!ReferenceEquals(p, parentShapeCancelled)) return true;
            if (parentShapeBeforeCancel != null) parentShapeBeforeCancel();
            return false;
        }

        private static void ParentShapeWithCancellation(int priority, Action body)
        {
            Harmony cancellation = new Harmony("etgm.tests.parent-shape-extra-cancel");
            try
            {
                cancellation.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                        "ParentShapeReflectionPrefix") { priority = priority });
                body();
            }
            finally { cancellation.UnpatchSelf(); }
        }

        private static Exception ParentShapeSuppressBodyFailure(Exception __exception)
        {
            if (__exception == null) return null;
            if (__exception.GetType() != typeof(InvalidOperationException)
                || __exception.Message != "parent-shape-body-failure") return __exception;
            parentShapeSuppressed++;
            return null;
        }

        private static Exception ParentShapeLateReflectionFinalizer(Projectile p, Exception __exception)
        {
            if (ReferenceEquals(p, parentShapeCancelled) && parentShapeFinalizerNested != null)
            {
                parentShapeLateFinalizerCalls++;
                PassiveReflectItem.ReflectBullet(parentShapeFinalizerNested, true,
                    GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, 0f);
            }
            return __exception;
        }

        private static void ParentShapeObserve(string stage, LeasePair pair)
        {
            Console.WriteLine("PARENT_SHAPE_STATE=" + stage
                + " pending=" + pair.C.clientReflectionPending.Count
                + " deferred=" + pair.C.clientReflectionDeferredCalls.Count
                + " forwarded=" + pair.C.clientReflectionForwarded
                + " rejected=" + pair.C.clientReflectionRejected
                + " applied=" + pair.C.clientReflectionApplied
                + " indeterminate=" + pair.C.clientReflectionIndeterminate
                + " removed=" + ParentShapeProbe.removed.Count
                + " postprocessed=" + ParentShapeProbe.postprocessed.Count
                + " outside=" + ParentShapeProbe.swordOutsideCalls
                + " hostInbox=" + pair.HP.delivery.InboxCount
                + " clientInbox=" + pair.CP.delivery.InboxCount);
            foreach (ClientReflectionPending pending in pair.C.clientReflectionPending)
            {
                NativeReflectionDeferredCall deferred = pending.deferred;
                NativeReflectionCallerScope scope = deferred == null ? null : deferred.scope;
                Console.WriteLine("PARENT_SHAPE_ACCOUNT=" + stage + " id=" + pending.id
                    + " calls=" + (pending.projectile == null ? -1 : pending.projectile.calls)
                    + " slash=" + (pending.projectile == null ? -1 : pending.projectile.LastReflectedSlashId)
                    + " request=" + (pending.request != null) + " grant=" + (pending.grant != null)
                    + " consumed=" + pending.consumed + " bodyCompleted=" + pending.bodyCompleted
                    + " confirmed=" + pending.confirmed + " tracker=" + pending.reportTracker
                    + " method=" + (deferred == null || deferred.method == null ? "unknown" : deferred.method.Name)
                    + " waiting=" + (deferred != null && deferred.waiting)
                    + " wholeEntry=" + (deferred != null && deferred.wholeEntry)
                    + " scopeCompleted=" + (scope != null && scope.completed)
                    + " scopeFailed=" + (scope != null && scope.failed));
            }
        }

        private static void ParentShapeSettle(LeasePair pair)
        {
            pair.Tick(pair.C, 10.2f); pair.Pump();
            pair.Tick(pair.H, 10.2f); pair.Pump();
            pair.Tick(pair.C, 10.21f); pair.Pump();
            pair.Tick(pair.H, 10.22f); pair.Pump();
            pair.Tick(pair.C, 10.23f); pair.Pump();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunParentShapeReview(string gameAssembly)
        {
            VerifyParentShapeMetadata(gameAssembly);
            Harmony harmony = new Harmony("etgm.tests.projectile-reflection-parent-shapes");
            Console.WriteLine("PARENT_SHAPE_PHASE=INSTALL_BEGIN");
            Plugin().InstallProjectileHooks(harmony);
            Console.WriteLine("PARENT_SHAPE_PHASE=INSTALL_DONE");
            try
            {
                ParentShapeCase("parent-shape-real-installer-owns-both-tail-transpilers", delegate {
                    foreach (int caller in new[] { 1, 6 })
                    {
                        Patches patches = Harmony.GetPatchInfo(CallerMethod(caller));
                        Require(patches != null && patches.Transpilers.Any(p => p.owner == harmony.Id
                            && p.PatchMethod.Name == "ProjectileReflectionTailTranspiler"),
                            "The product tail transpiler was not installed on parent " + caller);
                    }
                });
                ParentShapeCase("parent-shape-range-filters-and-returned-counter", delegate {
                    Projectile near = ParentShapeShot(new AIActor());
                    near.transform.position = new Vector3(500f, 500f, 0f);
                    Projectile ownerless = ParentShapeShot(null, 2f);
                    Projectile playerOwned = ParentShapeShot(new PlayerController());
                    Projectile far = ParentShapeShot(new AIActor(), 20f);
                    Projectile noBody = ParentShapeShot(new AIActor()); noBody.specRigidbody = null;
                    Projectile noSprite = ParentShapeShot(new AIActor()); noSprite.sprite = null;
                    ParentShapeSetWorld(near, ownerless, playerOwned, far, noBody, noSprite);
                    int count = PassiveReflectItem.ReflectBulletsInRange(
                        Vector2.zero, 2f, false, new PlayerController(), 7f, 1.5f, 2f, false);
                    Require(count == 2 && near.calls == 1 && ownerless.calls == 1,
                        "Range must use sprite center, include the edge/ownerless shot, and return its counter.");
                    Require(playerOwned.calls == 0 && far.calls == 0 && noBody.calls == 0 && noSprite.calls == 0,
                        "A range eligibility control reached the reflection.");
                    Require(!near.receivedRetarget && near.receivedMinimum == 7f
                        && near.receivedScale == 1.5f && near.receivedDamage == 2f && near.receivedSpread == 0f,
                        "The range changed the declared reflection arguments.");
                    Require(ParentShapeProbe.removed.Count == 0 && ParentShapeProbe.postprocessed.Count == 0,
                        "Disabled range postprocess still ran.");
                });
                ParentShapeCase("parent-shape-range-player-tail-order-and-scalar", delegate {
                    Projectile p = ParentShapeShot(new AIActor());
                    ParentShapeSetWorld(p);
                    ParentShapeProbe.postprocess = delegate(Projectile shot, float factor) {
                        Require(ParentShapeProbe.removed.Count == 1
                            && ReferenceEquals(ParentShapeProbe.removed[0], shot.transform),
                            "Postprocess ran before the pool removal for this shot.");
                        shot.baseData.damage += factor * 7f;
                    };
                    Require(PassiveReflectItem.ReflectBulletsInRange(
                        Vector2.zero, 2f, true, new PlayerController(), 2f, 1f, 1f, true) == 1,
                        "Range did not return its own count.");
                    Require(ParentShapeProbe.postprocessed.Count == 1
                        && ParentShapeProbe.postprocessed[0].Item2 == 1f && p.baseData.damage == 97f,
                        "The range tail changed the game's postprocess scalar.");
                });
                ParentShapeCase("parent-shape-range-nonplayer-owner-skips-whole-tail", delegate {
                    Projectile p = ParentShapeShot(new AIActor());
                    ParentShapeSetWorld(p);
                    Require(PassiveReflectItem.ReflectBulletsInRange(
                        Vector2.zero, 2f, true, new AIActor(), 2f, 1f, 1f, true) == 1 && p.calls == 1,
                        "The non-player reflection body was skipped.");
                    Require(ParentShapeProbe.removed.Count == 0 && ParentShapeProbe.postprocessed.Count == 0,
                        "The non-player branch removed or postprocessed a shot.");
                });
                ParentShapeCase("parent-shape-range-client-batch-grants-own-complete-tails", delegate {
                    LeasePair pair = new LeasePair();
                    pair.H.BindProjectileReflectionInboundHandlers();
                    pair.C.BindProjectileReflectionInboundHandlers();
                    pair.Discover();
                    Projectile secondHost = pair.AddSharedOwnerWorld();
                    uint secondId = pair.H.hostProjectileIds[secondHost];
                    pair.Query(10.15f); pair.Reply(10.15f); pair.Tick(pair.C, 10.15f); pair.Pump();
                    Projectile second = pair.C.remoteProjectiles[secondId].projectile;
                    Projectile local = ParentShapeShot(new AIActor());
                    ParentShapeSetWorld(pair.Replica, local, second);
                    ParentShapeProbe.postprocess = delegate(Projectile shot, float factor) {
                        shot.baseData.damage += factor * 7f;
                    };
                    int count = -1;
                    ReplicaIn(pair.C, delegate {
                        count = PassiveReflectItem.ReflectBulletsInRange(
                            Vector2.zero, 2f, true, pair.player, 2f, 1f, 1f, true);
                    });
                    Require(count == 3 && pair.Replica.calls == 0 && second.calls == 0 && local.calls == 1
                        && ParentShapeProbe.postprocessed.Count == 1 && ParentShapeProbe.removed.Count == 1,
                        "The initial sweep lost its count/local body or ran a projection tail before its grant.");
                    ParentShapeObserve("range-before-grants", pair);
                    ParentShapeSettle(pair);
                    ParentShapeObserve("range-after-grants", pair);
                    Require(pair.Replica.calls == 1 && second.calls == 1 && local.calls == 1
                        && ParentShapeProbe.removed.Count == 3 && ParentShapeProbe.postprocessed.Count == 3,
                        "Granted range bodies and tails did not execute exactly once per shot.");
                    Require(ParentShapeProbe.postprocessed.All(p => p.Item2 == 1f)
                        && pair.Replica.baseData.damage == 97f && second.baseData.damage == 97f
                        && pair.original.baseData.damage == 97f && secondHost.baseData.damage == 97f,
                        "Granted range tails or host adoption changed the shipped scalar/final damage.");
                    Require(PassiveReflectItem.ReflectBulletsInRangeCalls == 1,
                        "A grant replayed the whole range sweep.");
                });
                ParentShapeCase("parent-shape-gun-global-reverse-sweep-and-eligibility", delegate {
                    Projectile first = ParentShapeShot(new AIActor());
                    Projectile last = ParentShapeShot(null, 0f, -1f);
                    Projectile player = ParentShapeShot(new PlayerController());
                    Projectile immune = ParentShapeShot(new AIActor()); immune.IsReflectedBySword = false;
                    Projectile sameSlash = ParentShapeShot(new AIActor()); sameSlash.LastReflectedSlashId = 41;
                    Projectile specialEnemy = ParentShapeShot(new AIActor { IsNormalEnemy = false });
                    Projectile edge = ParentShapeShot(new AIActor(), 3.7f);
                    Projectile angleEdge = ParentShapeShot(new AIActor(), 1f, 1f);
                    List<Projectile> order = new List<Projectile>();
                    first.reflected = order.Add; last.reflected = order.Add;
                    ParentShapeSetWorld(first, player, immune, sameSlash, specialEnemy, edge, angleEdge, last);
                    new Gun { m_owner = new PlayerController() }.TestShapeSlash(
                        new List<SpeculativeRigidbody>(), Vector2.zero, 41);
                    Require(order.Count == 2 && ReferenceEquals(order[0], last) && ReferenceEquals(order[1], first),
                        "Sword did not use the reverse global sweep and signed angle test.");
                    Require(first.LastReflectedSlashId == 41 && last.LastReflectedSlashId == 41
                        && first.receivedMinimum == 2f && first.receivedRetarget
                        && first.receivedScale == 1f && first.receivedDamage == 1f && first.receivedSpread == 0f,
                        "Sword reflection parameters or slash ids changed.");
                    Require(player.calls == 0 && immune.calls == 0 && sameSlash.calls == 0
                        && specialEnemy.calls == 0 && edge.calls == 0 && angleEdge.calls == 0,
                        "A sword eligibility control reached the reflection.");
                    Require(ParentShapeProbe.swordOutsideCalls == 1, "Sword work outside reflection did not run once.");
                });
                ParentShapeCase("parent-shape-gun-blank-branch-keeps-outside-work", delegate {
                    Projectile p = ParentShapeShot(new AIActor()); ParentShapeSetWorld(p);
                    new Gun { m_owner = new PlayerController(), HeroSwordDoesntBlank = false }
                        .TestShapeSlash(new List<SpeculativeRigidbody>(), Vector2.zero, 42);
                    Require(p.calls == 0 && p.LastReflectedSlashId == 0
                        && ParentShapeProbe.blankBranchCalls == 1 && ParentShapeProbe.swordOutsideCalls == 1,
                        "The reflection hook changed a branch outside the adapted reflection slice.");
                });
                ParentShapeCase("parent-shape-gun-client-batch-does-not-replay-outside-work", delegate {
                    LeasePair pair = new LeasePair();
                    pair.H.BindProjectileReflectionInboundHandlers();
                    pair.C.BindProjectileReflectionInboundHandlers();
                    pair.Discover();
                    Projectile secondHost = pair.AddSharedOwnerWorld();
                    uint secondId = pair.H.hostProjectileIds[secondHost];
                    pair.Query(10.15f); pair.Reply(10.15f); pair.Tick(pair.C, 10.15f); pair.Pump();
                    Projectile second = pair.C.remoteProjectiles[secondId].projectile;
                    Projectile local = ParentShapeShot(new AIActor());
                    ParentShapeSetWorld(pair.Replica, local, second);
                    Gun gun = new Gun { m_owner = pair.player };
                    List<SpeculativeRigidbody> hit = new List<SpeculativeRigidbody>();
                    ParentShapeProbe.outsideSwordReflection = delegate { hit.Add(new SpeculativeRigidbody()); };
                    ReplicaIn(pair.C, delegate { gun.TestShapeSlash(hit, Vector2.zero, 73); });
                    Require(local.calls == 1 && local.LastReflectedSlashId == 73
                        && pair.Replica.calls == 0 && pair.Replica.LastReflectedSlashId == 0
                        && second.calls == 0 && second.LastReflectedSlashId == 0
                        && hit.Count == 1 && ParentShapeProbe.swordOutsideCalls == 1,
                        "The sword borrowed another shot's tail or repeated outside work before a grant.");
                    ParentShapeObserve("sword-before-grants", pair);
                    ParentShapeSettle(pair);
                    ParentShapeObserve("sword-after-grants", pair);
                    Require(pair.Replica.calls == 1 && second.calls == 1
                        && pair.Replica.LastReflectedSlashId == 73 && second.LastReflectedSlashId == 73
                        && hit.Count == 1 && ParentShapeProbe.swordOutsideCalls == 1,
                        "Granted sword tails were missing or replayed the whole parent.");
                    Require(pair.C.clientReflectionApplied == 2,
                        "Both sword projection accounts did not complete independently.");
                });
                ParentShapeCase("parent-shape-range-cancelled-body-cannot-borrow-next-tail", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); plugin.IsClient = true;
                    Projectile cancelled = ParentShapeShot(new AIActor());
                    Projectile local = ParentShapeShot(new AIActor());
                    ParentShapeSetWorld(cancelled, local);
                    parentShapeCancelled = cancelled;
                    Harmony cancellation = new Harmony("etgm.tests.parent-shape-cancel");
                    try {
                        HarmonyMethod prefix = new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                            "ParentShapeReflectionPrefix") { priority = Priority.Last };
                        cancellation.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                            prefix, null, null, null, null);
                        int count = PassiveReflectItem.ReflectBulletsInRange(
                            Vector2.zero, 2f, true, new PlayerController(), 2f, 1f, 1f, true);
                        Console.WriteLine("PARENT_SHAPE_CANCEL=count:" + count
                            + " cancelledCalls:" + cancelled.calls + " localCalls:" + local.calls
                            + " removed:" + ParentShapeProbe.removed.Count
                            + " postprocessed:" + ParentShapeProbe.postprocessed.Count);
                        Require(count == 2 && cancelled.calls == 0 && local.calls == 1,
                            "Cancellation changed the parent count or the next reflection body.");
                        Require(ParentShapeProbe.removed.Count == 1
                            && ReferenceEquals(ParentShapeProbe.removed[0], local.transform)
                            && ParentShapeProbe.postprocessed.Count == 1
                            && ReferenceEquals(ParentShapeProbe.postprocessed[0].Item1, local),
                            "A cancelled reflection borrowed a tail from its neighbour.");
                    } finally {
                        Console.WriteLine("PARENT_SHAPE_PHASE=UNPATCH_CANCEL_BEGIN");
                        cancellation.UnpatchSelf();
                        Console.WriteLine("PARENT_SHAPE_PHASE=UNPATCH_CANCEL_DONE");
                    }
                });
                ParentShapeCase("parent-shape-early-cancel-between-neighbours-keeps-own-outcome", delegate {
                    foreach (bool client in new[] { false, true })
                    {
                        EtgMultiplayerPlugin plugin = Plugin(); plugin.IsClient = client;
                        Projectile first = ParentShapeShot(new AIActor());
                        Projectile cancelled = ParentShapeShot(new AIActor());
                        Projectile last = ParentShapeShot(new AIActor());
                        parentShapeCancelled = cancelled;
                        ParentShapeProbe.Reset();
                        ParentShapeSetWorld(first, cancelled, last);
                        ParentShapeWithCancellation(Priority.First, delegate {
                            int count = PassiveReflectItem.ReflectBulletsInRange(
                                Vector2.zero, 2f, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                            Require(count == 3 && first.calls == 1 && cancelled.calls == 0 && last.calls == 1,
                                "An early cancellation changed a neighbour's body or the parent's count.");
                            Require(ParentShapeProbe.removed.SequenceEqual(new[] { first.transform, last.transform })
                                && ParentShapeProbe.postprocessed.Select(p => p.Item1).SequenceEqual(
                                    new[] { first, last }),
                                "A reflection cancelled before the product prefix borrowed another tail.");
                        });
                    }
                });
                ParentShapeCase("parent-shape-sword-cancelled-body-does-not-write-slash", delegate {
                    Plugin().IsClient = true;
                    Projectile first = ParentShapeShot(new AIActor());
                    Projectile cancelled = ParentShapeShot(new AIActor());
                    Projectile last = ParentShapeShot(new AIActor());
                    parentShapeCancelled = cancelled;
                    ParentShapeSetWorld(first, cancelled, last);
                    ParentShapeWithCancellation(Priority.First, delegate {
                        new Gun { m_owner = GameManager.Instance.PrimaryPlayer }.TestShapeSlash(
                            new List<SpeculativeRigidbody>(), Vector2.zero, 79);
                        Require(first.calls == 1 && last.calls == 1 && cancelled.calls == 0
                            && first.LastReflectedSlashId == 79 && last.LastReflectedSlashId == 79
                            && cancelled.LastReflectedSlashId == 0 && ParentShapeProbe.swordOutsideCalls == 1,
                            "A cancelled sword reflection wrote a slash or changed shared work.");
                    });
                });
                ParentShapeCase("parent-shape-nested-cancel-keeps-completed-outer-tail", delegate {
                    Plugin().IsClient = true;
                    Projectile outer = ParentShapeShot(new AIActor());
                    Projectile inner = ParentShapeShot(new AIActor());
                    parentShapeCancelled = inner;
                    int innerCount = -1;
                    outer.reflected = delegate {
                        ParentShapeSetWorld(inner);
                        try
                        {
                            innerCount = PassiveReflectItem.ReflectBulletsInRange(
                                Vector2.zero, 2f, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                        }
                        finally { ParentShapeSetWorld(outer); }
                    };
                    ParentShapeSetWorld(outer);
                    ParentShapeWithCancellation(Priority.First, delegate {
                        int count = PassiveReflectItem.ReflectBulletsInRange(
                            Vector2.zero, 2f, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                        Require(count == 1 && innerCount == 1 && outer.calls == 1 && inner.calls == 0,
                            "A nested cancellation changed either caller's body/count.");
                        Require(ParentShapeProbe.removed.SequenceEqual(new[] { outer.transform })
                            && ParentShapeProbe.postprocessed.Count == 1
                            && ReferenceEquals(ParentShapeProbe.postprocessed[0].Item1, outer),
                            "A failed nested scope suppressed or borrowed the outer tail.");
                    });
                });
                ParentShapeCase("parent-shape-nested-success-cannot-lend-cancelled-outer-tail", delegate {
                    Plugin().IsClient = true;
                    Projectile outer = ParentShapeShot(new AIActor());
                    Projectile inner = ParentShapeShot(new AIActor());
                    parentShapeCancelled = outer;
                    int innerCount = -1;
                    parentShapeBeforeCancel = delegate {
                        ParentShapeSetWorld(inner);
                        try
                        {
                            innerCount = PassiveReflectItem.ReflectBulletsInRange(
                                Vector2.zero, 2f, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                        }
                        finally { ParentShapeSetWorld(outer); }
                    };
                    ParentShapeSetWorld(outer);
                    ParentShapeWithCancellation(Priority.First, delegate {
                        int count = PassiveReflectItem.ReflectBulletsInRange(
                            Vector2.zero, 2f, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                        Require(count == 1 && innerCount == 1 && outer.calls == 0 && inner.calls == 1,
                            "The cancelling prefix did not run its nested control once.");
                        Require(ParentShapeProbe.removed.SequenceEqual(new[] { inner.transform })
                            && ParentShapeProbe.postprocessed.Count == 1
                            && ReferenceEquals(ParentShapeProbe.postprocessed[0].Item1, inner),
                            "A cancelled outer reflection borrowed its nested success.");
                    });
                });
                ParentShapeCase("parent-shape-direct-nested-body-keeps-outer-tail", delegate {
                    Plugin().IsClient = true;
                    Projectile outer = ParentShapeShot(new AIActor());
                    Projectile inner = ParentShapeShot(new AIActor());
                    outer.reflected = delegate {
                        PassiveReflectItem.ReflectBullet(
                            inner, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, 0f);
                    };
                    ParentShapeSetWorld(outer);
                    int count = PassiveReflectItem.ReflectBulletsInRange(
                        Vector2.zero, 2f, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                    Require(count == 1 && outer.calls == 1 && inner.calls == 1
                        && ParentShapeProbe.removed.SequenceEqual(new[] { outer.transform })
                        && ParentShapeProbe.postprocessed.Count == 1
                        && ReferenceEquals(ParentShapeProbe.postprocessed[0].Item1, outer),
                        "The nested direct call replaced the outer invocation's tail result.");
                });
                ParentShapeCase("parent-shape-swallowed-body-failure-cannot-borrow-nested-success", delegate {
                    Plugin().IsClient = true;
                    Projectile outer = ParentShapeShot(new AIActor());
                    Projectile inner = ParentShapeShot(new AIActor());
                    outer.reflected = delegate {
                        PassiveReflectItem.ReflectBullet(
                            inner, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, 0f);
                        throw new InvalidOperationException("parent-shape-body-failure");
                    };
                    ParentShapeSetWorld(outer);
                    Harmony suppression = new Harmony("etgm.tests.parent-shape-suppress");
                    try
                    {
                        suppression.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                            finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                                "ParentShapeSuppressBodyFailure") { priority = Priority.Normal });
                        int count = PassiveReflectItem.ReflectBulletsInRange(
                            Vector2.zero, 2f, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                        Require(count == 1 && outer.calls == 1 && inner.calls == 1 && parentShapeSuppressed == 1,
                            "The body-failure suppression control did not execute.");
                        Require(ParentShapeProbe.removed.Count == 0 && ParentShapeProbe.postprocessed.Count == 0,
                            "A swallowed body failure borrowed its nested completed body.");
                    }
                    finally { suppression.UnpatchSelf(); }
                });
                ParentShapeCase("parent-shape-late-finalizer-cannot-lend-cancelled-outer-tail", delegate {
                    Plugin().IsClient = true;
                    Projectile outer = ParentShapeShot(new AIActor());
                    Projectile inner = ParentShapeShot(new AIActor());
                    parentShapeCancelled = outer;
                    parentShapeFinalizerNested = inner;
                    ParentShapeSetWorld(outer);
                    ParentShapeWithCancellation(Priority.First, delegate {
                        Harmony late = new Harmony("etgm.tests.parent-shape-late-finalizer");
                        try
                        {
                            late.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                                    "ParentShapeLateReflectionFinalizer") {
                                        priority = Priority.Last, after = new[] { harmony.Id }
                                    });
                            int count = PassiveReflectItem.ReflectBulletsInRange(
                                Vector2.zero, 2f, true, GameManager.Instance.PrimaryPlayer, 2f, 1f, 1f, true);
                            Console.WriteLine("PARENT_SHAPE_LATE_FINALIZER=count:" + count
                                + " outerCalls:" + outer.calls + " innerCalls:" + inner.calls
                                + " finalizerCalls:" + parentShapeLateFinalizerCalls
                                + " removed:" + ParentShapeProbe.removed.Count
                                + " postprocessed:" + ParentShapeProbe.postprocessed.Count);
                            Require(count == 1 && outer.calls == 0 && inner.calls == 1
                                && parentShapeLateFinalizerCalls == 1,
                                "The late-finalizer nested control did not execute exactly once.");
                            Require(ParentShapeProbe.removed.Count == 0 && ParentShapeProbe.postprocessed.Count == 0,
                                "The cancelled outer tail borrowed a later finalizer's nested result.");
                        }
                        finally { late.UnpatchSelf(); }
                    });
                });
            }
            finally
            {
                Console.WriteLine("PARENT_SHAPE_PHASE=UNPATCH_PRODUCT_BEGIN");
                // Finalizers depend on locals created by their owner's prefixes.
                foreach (MethodBase method in new List<MethodBase>(Harmony.GetAllPatchedMethods()))
                    harmony.Unpatch(method, HarmonyPatchType.Finalizer, harmony.Id);
                harmony.UnpatchSelf();
                Require(!Harmony.GetAllPatchedMethods().Any(method => {
                    Patches patches = Harmony.GetPatchInfo(method);
                    return patches != null && patches.Owners.Contains(harmony.Id);
                }), "The parent-shape product owner still has installed patches.");
                Console.WriteLine("PARENT_SHAPE_PHASE=UNPATCH_PRODUCT_DONE");
                Instance = null;
                StaticReferenceManager.AllProjectiles.Clear();
            }
            Require(nativeReflectionInvocation == null,
                "A reflection observer left a call on its thread's invocation stack.");
            Console.WriteLine("REFLECTION_PARENT_SHAPES_CHECKS=" + parentShapeChecks
                + " FAIL=" + parentShapeFailures
                + " SHIPPED_METADATA=1 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0");
            return parentShapeFailures == 0 ? 0 : 1;
        }
    }
}
#endif
