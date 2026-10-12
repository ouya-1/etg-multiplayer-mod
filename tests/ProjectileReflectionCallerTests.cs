using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

// Caller bodies are explicit delegates, not copies of the game's implementation.
public sealed class PixelCollider { }
public static class ReflectionCallerFixture
{
    public static Action body;
    public static int entries, result;
    public static void Invoke() { entries++; if (body != null) body(); }
    public static int Call(int index)
    {
        switch (index)
        {
            case 0: new PassiveReflectItem().TestCollision(); break;
            case 1: return PassiveReflectItem.ReflectBulletsInRange(Vector2.zero, 2f, true,
                GameManager.Instance.PrimaryPlayer, 10f, 1.5f, 2f, true);
            case 2: new ActiveShieldItem().TestCollision(); break;
            case 3: new ReflectShieldPlayerItem().TestCollision(); break;
            case 4: new KnifeShieldEffect().TestCollision(); break;
            case 5: new AgunimReflectProjectile().TestCollision(); break;
            case 6: new Gun().TestSlash(); break;
            case 7: SilencerInstance.DestroyBulletsInRange(Vector2.zero, 2f, true, false,
                GameManager.Instance.PrimaryPlayer, true, null, false, null); break;
            default: throw new ArgumentOutOfRangeException("index");
        }
        return 0;
    }
}
public partial class PassiveReflectItem
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreCollision(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    { ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { OnPreCollision(null, null, null, null); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int ReflectBulletsInRange(Vector2 center, float radius, bool retarget, GameActor owner,
        float speed, float scale = 1f, float damage = 1f, bool postprocess = false)
    { ReflectionCallerFixture.Invoke(); return ReflectionCallerFixture.result; }
}
public sealed class ActiveShieldItem
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void PreventBulletCollisions(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    { ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { PreventBulletCollisions(null, null, null, null); }
}
public sealed class ReflectShieldPlayerItem
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreCollision(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    { ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { OnPreCollision(null, null, null, null); }
}
public sealed class KnifeShieldEffect
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreCollision(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    { ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { OnPreCollision(null, null, null, null); }
}
public partial class AgunimReflectProjectile
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreRigidbodyCollision(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    { ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { OnPreRigidbodyCollision(null, null, null, null); }
}
public class Gun
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void HandleHeroSwordSlash(List<SpeculativeRigidbody> hit, Vector2 origin, int slashId)
    { ReflectionCallerFixture.Invoke(); }
    public void TestSlash() { HandleHeroSwordSlash(new List<SpeculativeRigidbody>(), Vector2.zero, 29); }
}
public static class SilencerInstance
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void DestroyBulletsInRange(Vector2 center, float radius, bool enemies, bool players,
        PlayerController user = null, bool reflect = false, float? previousRadius = null,
        bool useCallback = false, Action<Projectile> callback = null)
    { ReflectionCallerFixture.Invoke(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly Type[] CallerTypes = { typeof(PassiveReflectItem), typeof(PassiveReflectItem),
            typeof(ActiveShieldItem), typeof(ReflectShieldPlayerItem), typeof(KnifeShieldEffect),
            typeof(AgunimReflectProjectile), typeof(Gun), typeof(SilencerInstance) };
        private static readonly string[] CallerNames = { "OnPreCollision", "ReflectBulletsInRange",
            "PreventBulletCollisions", "OnPreCollision", "OnPreCollision", "OnPreRigidbodyCollision",
            "HandleHeroSwordSlash", "DestroyBulletsInRange" };
        private static MethodInfo CallerMethod(int index)
        { return AccessTools.DeclaredMethod(CallerTypes[index], CallerNames[index]); }
        private static int CallWith(int index, Action body)
        {
            Action previous = ReflectionCallerFixture.body;
            ReflectionCallerFixture.body = body;
            try { return ReflectionCallerFixture.Call(index); }
            finally { ReflectionCallerFixture.body = previous; }
        }
        public static Projectile callerPostfixProjectile;
        public static void OtherCallerPostfix()
        { callerPostfixProjectile.baseData.damage += 11f; otherPostfixes++; }
        public static void OtherCallerFailingPostfix()
        { throw new InvalidOperationException("fixture-caller-postfix"); }
        public static Exception OtherCallerFinalizer(Exception __exception)
        { callerPostfixProjectile.baseData.damage += 19f; return __exception; }
        public static Exception OtherCallerSuppressFinalizer(Exception __exception) { return null; }
        private static bool CallerPending(EtgMultiplayerPlugin plugin, Projectile p)
        {
            HostProjectileReflection entry;
            return plugin.hostProjectileReflections.TryGetValue(p, out entry)
                && entry.endpoint.ExecutionState == TxnState.Executing
                && plugin.nativeReflectionApplied == 0;
        }
        private static void RunNativeCallerTests(Harmony harmony)
        {
            for (int i = 0; i < CallerNames.Length; i++)
            {
                int index = i;
                string label = CallerTypes[i].Name + "." + CallerNames[i];
                Case("caller-hook-" + label, delegate {
                    Patches patches = Harmony.GetPatchInfo(CallerMethod(index));
                    Require(patches != null && patches.Prefixes.Any(patch => patch.owner == harmony.Id)
                        && patches.Finalizers.Any(patch => patch.owner == harmony.Id),
                        "The direct caller has no paired scope hooks.");
                });
                Case("caller-result-after-" + label, delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    bool pending = false; int effects = 0;
                    CallWith(index, delegate {
                        Reflect(p, GameManager.Instance.PrimaryPlayer);
                        pending = CallerPending(plugin, p);
                        p.baseData.damage += 3f; p.transform.position.x -= 0.5f;
                        p.specRigidbody.Velocity = new Vector2(-31f, 4f); effects++;
                    });
                    HostProjectileReflection entry = Applied(plugin, p);
                    ProjectileReflectionObservation frame;
                    Require(pending && p.calls == 1 && effects == 1 && entry.applied.damage == 93f
                        && entry.applied.position.x == -0.5f && entry.applied.velocity.y == 4f
                        && ProjectileReflectionObservationCodec.TryReadObservation(entry.applied.encoded,
                            entry.authority.CurrentLease, out frame) && frame.Damage == 93f,
                        "The result committed before caller postprocessing.");
                });
            }
            Case("caller-return-and-empty-call-preserved", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); ReflectionCallerFixture.entries = 0;
                ReflectionCallerFixture.result = 23;
                int result = CallWith(1, delegate { });
                Require(result == 23 && ReflectionCallerFixture.entries == 1
                    && plugin.hostProjectileReflections.Count == 0, "Empty caller was replayed or its return changed.");
            });
            Case("caller-batch-retains-each-final-result", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile a = Shot(), b = Shot();
                bool pending = false;
                CallWith(7, delegate {
                    Reflect(a, new PlayerController()); Reflect(b, new PlayerController());
                    a.baseData.damage = 113f; b.baseData.damage = 127f;
                    pending = CallerPending(plugin, a) && CallerPending(plugin, b);
                });
                Require(pending && a.calls == 1 && b.calls == 1 && plugin.nativeReflectionApplied == 2
                    && Applied(plugin, a).applied.damage == 113f && Applied(plugin, b).applied.damage == 127f,
                    "Batch results escaped before the caller completed.");
            });
            Case("caller-nesting-waits-for-outer-postprocessing", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); bool pending = false;
                CallWith(1, delegate {
                    CallWith(5, delegate { Reflect(p, new PlayerController()); p.baseData.damage += 2f; });
                    pending = CallerPending(plugin, p); p.baseData.damage += 3f;
                });
                Require(pending && p.calls == 1 && Applied(plugin, p).applied.damage == 95f,
                    "An inner caller published before the outer postprocessing.");
            });
            Case("caller-sequential-same-object-is-not-native-reentry", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); bool pending = false;
                CallWith(1, delegate {
                    Reflect(p, new PlayerController()); p.baseData.damage += 1f;
                    CallWith(5, delegate { Reflect(p, new AIActor()); });
                    pending = CallerPending(plugin, p); p.baseData.damage += 7f;
                });
                Require(pending && p.calls == 2 && p.Owner is AIActor
                    && plugin.nativeReflectionReentryRejected == 0 && plugin.nativeReflectionApplied == 1
                    && Applied(plugin, p).applied.damage == 97f && Applied(plugin, p).invocation == null,
                    "Sequential native calls were suppressed or exported as a single invocation.");
            });
            Case("caller-still-rejects-recursive-native-body", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                p.reflected = delegate(Projectile shot) { Reflect(shot, new AIActor()); };
                CallWith(0, delegate { Reflect(p, new PlayerController()); p.baseData.damage += 5f; });
                Require(p.calls == 1 && plugin.nativeReflectionReentryRejected == 1
                    && Applied(plugin, p).applied.damage == 95f, "Native-body recursion acquired a second execution.");
            });
            Case("caller-exception-cannot-leave-an-executed-result", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); bool propagated = false;
                try { CallWith(4, delegate {
                    Reflect(p, new PlayerController()); p.baseData.damage += 3f;
                    throw new InvalidOperationException("fixture-caller-partial");
                }); }
                catch (InvalidOperationException e) { propagated = e.Message == "fixture-caller-partial"; }
                Require(propagated && p.calls == 1 && plugin.nativeReflectionApplied == 0
                    && plugin.hostProjectileReflections[p].endpoint.ExecutionState == TxnState.Indeterminate
                    && !p.enabled && !p.specRigidbody.enabled, "Caller failure was committed or suppressed.");
            });
            Case("caller-caught-inner-failure-remains-indeterminate", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); bool caught = false;
                CallWith(1, delegate {
                    try { CallWith(4, delegate {
                        Reflect(p, new PlayerController());
                        throw new InvalidOperationException("fixture-inner-caller");
                    }); }
                    catch (InvalidOperationException) { caught = true; }
                    p.baseData.damage += 3f;
                });
                Require(caught && p.calls == 1 && plugin.nativeReflectionApplied == 0
                    && plugin.hostProjectileReflections[p].endpoint.ExecutionState == TxnState.Indeterminate
                    && !p.specRigidbody.enabled, "Catching a partial inner failure converted it to success.");
            });
            Case("caller-other-postfix-is-in-the-result", delegate {
                Harmony other = new Harmony("etgm.tests.reflection-caller-observer");
                try
                {
                    otherPostfixes = 0;
                    other.Patch(CallerMethod(0),
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherCallerPostfix")));
                    EtgMultiplayerPlugin plugin = Plugin(); callerPostfixProjectile = Shot();
                    CallWith(0, delegate { Reflect(callerPostfixProjectile, new PlayerController()); });
                    Require(otherPostfixes == 1 && Applied(plugin, callerPostfixProjectile).applied.damage == 101f,
                        "Caller postfix was omitted or repeated.");
                }
                finally { other.UnpatchSelf(); callerPostfixProjectile = null; }
            });
            Case("caller-other-postfix-exception-is-preserved", delegate {
                Harmony other = new Harmony("etgm.tests.reflection-caller-failure");
                try
                {
                    other.Patch(CallerMethod(0),
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherCallerFailingPostfix")));
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); bool propagated = false;
                    try { CallWith(0, delegate { Reflect(p, new PlayerController()); }); }
                    catch (InvalidOperationException e) { propagated = e.Message == "fixture-caller-postfix"; }
                    Require(propagated && p.calls == 1 && plugin.nativeReflectionApplied == 0
                        && !p.specRigidbody.enabled, "A caller postfix exception was committed or suppressed.");
                }
                finally { other.UnpatchSelf(); }
            });
            Case("caller-other-prefix-cancellation-acquires-no-work", delegate {
                Harmony other = new Harmony("etgm.tests.reflection-caller-veto");
                try
                {
                    other.Patch(CallerMethod(0),
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherReflectionVeto"))
                            { priority = Priority.First });
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    CallWith(0, delegate { Reflect(p, new PlayerController()); });
                    Require(p.calls == 0 && plugin.hostProjectileReflections.Count == 0,
                        "A cancelled caller acquired reflection work.");
                }
                finally { other.UnpatchSelf(); }
            });
            Case("caller-later-finalizer-state-is-in-the-result", delegate {
                Harmony other = new Harmony("etgm.tests.reflection-caller-finalizer-state");
                try
                {
                    other.Patch(CallerMethod(0),
                        finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherCallerFinalizer")));
                    EtgMultiplayerPlugin plugin = Plugin(); callerPostfixProjectile = Shot();
                    CallWith(0, delegate { Reflect(callerPostfixProjectile, new PlayerController()); });
                    Require(Applied(plugin, callerPostfixProjectile).applied.damage == 109f,
                        "A later caller finalizer changed state after the result was captured.");
                }
                finally { other.UnpatchSelf(); callerPostfixProjectile = null; }
            });
            Case("caller-suppressed-exception-cannot-become-success", delegate {
                Harmony other = new Harmony("etgm.tests.reflection-caller-finalizer-suppress");
                try
                {
                    other.Patch(CallerMethod(0),
                        finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherCallerSuppressFinalizer")));
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); bool propagated = false;
                    try { CallWith(0, delegate {
                        Reflect(p, new PlayerController());
                        throw new InvalidOperationException("fixture-suppressed-caller");
                    }); }
                    catch (InvalidOperationException) { propagated = true; }
                    Require(!propagated && p.calls == 1 && plugin.nativeReflectionApplied == 0
                        && plugin.hostProjectileReflections[p].endpoint.ExecutionState == TxnState.Indeterminate
                        && !p.specRigidbody.enabled, "Another finalizer suppression falsely certified partial work.");
                }
                finally { other.UnpatchSelf(); }
            });
            Case("caller-scope-does-not-leak-after-return", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                CallWith(0, delegate { Reflect(p, new PlayerController()); });
                Reflect(p, new AIActor());
                Require(p.calls == 2 && plugin.nativeReflectionApplied == 2 && Applied(plugin, p).applied.owner == p.Owner,
                    "A completed caller held the next standalone reflection.");
            });
            Case("caller-destruction-is-not-a-successful-observation", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                CallWith(7, delegate { Reflect(p, new PlayerController()); p.Die(); });
                Require(!p.gameObject.activeInHierarchy && plugin.hostProjectileReflections.Count == 0
                    && plugin.hostProjectiles.Count == 0 && plugin.nativeReflectionApplied == 0,
                    "Caller destruction left a successful live result.");
            });
            Case("caller-pool-rebirth-is-not-quarantined", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); uint birth = 0;
                CallWith(4, delegate {
                    Reflect(p, new PlayerController()); p.OnSpawned(); p.Owner = new AIActor();
                    plugin.RegisterHostProjectile(p, 51, 0, 0, 0, 0); birth = plugin.hostProjectileIds[p];
                });
                Require(p.enabled && p.specRigidbody.enabled && birth > 1
                    && plugin.hostProjectiles[birth].owner == 51 && plugin.nativeReflectionApplied == 0,
                    "A retired caller committed or disabled the pooled birth.");
            });
            Case("caller-clear-does-not-attach-new-world-to-old-scope", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile old = Shot(), fresh = Shot();
                CallWith(1, delegate {
                    Reflect(old, new PlayerController()); plugin.ClearProjectileState();
                    Reflect(fresh, new PlayerController());
                });
                Require(plugin.nativeReflectionApplied == 1 && Applied(plugin, fresh).projectile == fresh,
                    "An old caller finalized the new world or published a retired result.");
            });
            foreach (string fieldName in new string[] { "epoch", "floor", "binding", "session", "role", "branch", "incarnation" })
            {
                string field = fieldName;
                Case("caller-scope-change-after-native-" + field, delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    CallWith(0, delegate {
                        Reflect(p, new PlayerController());
                        if (field == "epoch") plugin.sessionEpoch++;
                        if (field == "floor") plugin.hostFloorCounter++;
                        if (field == "binding") plugin.binding++;
                        if (field == "session") plugin.wireSessionId = Guid.NewGuid();
                        if (field == "role") plugin.IsClient = true;
                        if (field == "branch") plugin.branch = Guid.NewGuid();
                        if (field == "incarnation") plugin.incarnation = Guid.NewGuid();
                    });
                    Require(plugin.nativeReflectionApplied == 0 && !NetworkProjectileUpdate(p)
                        && !p.enabled && !p.specRigidbody.enabled,
                        "Caller scope change retained an executed result or a simulating body.");
                });
            }
            ReflectionCallerFixture.body = null;
        }
    }
}
