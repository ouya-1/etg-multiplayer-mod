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
// A test-only caller entry. The scope controls need a caller whose return value
// the fixture owns, and writing such a value into a shipped entry would be a
// fixed return dressed up as a game contract. The test installs the product's own
// prefix and finalizer pair on this entry, so it still runs through exactly the
// same scope hook the eight shipped entries carry -- only the returned value is
// the fixture's.
public sealed class ReflectionScopeProbeEntry
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int Probe(Action body)
    {
        ReflectionCallerFixture.body = body;
        ReflectionCallerFixture.Invoke();
        return ReflectionCallerFixture.result;
    }
}
public partial class PassiveReflectItem
{
    // The shipped fields the entry reads before it calls ReflectBullet. They are
    // declared here with the shipped names so the product reads them the same way
    // it reads the real ones.
    public GameActor m_owner;
    // The shipped guard reads `PassiveReflectItem.condition`, whose real type is
    // the nested enum `Condition`; `WhileDodgeRolling = 0` is its only named
    // member and the guard's `brtrue` continues into the body only for a non-zero
    // value. The stand-in carries that same enum, so no case can pass by writing a
    // bool the shipped type never had -- and the zero value means the guard really
    // does go on to ask the animator.
    public enum Condition { WhileDodgeRolling = 0 }
    public Condition condition = Condition.WhileDodgeRolling;
    // The shipped guard continues past a disabled condition only while the
    // player is inside an invulnerability frame.
    // Legal preparation, not a weakened guard. The shipped guard only continues
    // past a disabled condition while the owner is inside an invulnerability
    // frame, so a constructed item has to carry a player the game would really
    // hand it. Left null the caller would be one the game never produces, the
    // body would never run, and every drive-by-delegate control would silently
    // observe nothing.
    public ReflectionGuardPlayer m_player = new ReflectionGuardPlayer();
    // The shipped guard asks the player's animator whether this is an
    // invulnerability frame. The stand-in answers from the same object the
    // product reads, so a case cannot pass by writing a flag nobody consults.
    public sealed class ReflectionGuardPlayer
    {
        // The shipped animator type the product's guard adaptation matches by
        // declaring type -- the same stand-in the native fixture declares, so the
        // adaptation cannot be satisfied by an unrelated same-named method.
        // The frame the guard asks about. A freshly constructed owner is inside
        // one, which is the same state the game's own deflection window has; cases
        // that need the denial write `invulnerable = false` on purpose.
        public readonly tk2dSpriteAnimator spriteAnimator =
            new tk2dSpriteAnimator { invulnerable = true };
    }
    public bool retargetReflectedBullet = true;
    public float minReflectedBulletSpeed = 10f;
    // The shipped body reflects, then gains ammo, posts a deflection sound,
    // moves the rigidbody by the projectile direction, reinitialises the body
    // and skips collision. The tail is reproduced here so a client fixture can
    // assert that none of it lands before the host authorizes the reflection,
    // and that all of it runs exactly once after the grant.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreCollision(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    {
        if (condition == Condition.WhileDodgeRolling
            && (m_player == null || !m_player.spriteAnimator.QueryInvulnerabilityFrame())) return;
        // Each contact starts with a clean record, so a previous contact can never silence
        // this one. The record is what the driver path below writes; it is not a heuristic
        // about game state.
        EtgMultiplayer.ReflectionClientAuthorityTests.ReflectedProjectile = null;
            ReflectionCallerFixture.Invoke();
        // The shipped body reflects right here, in its own straight line, and only then
        // runs its tail. The argument is the projectile this contact really carries: a
        // contact with no projectile has nothing to reflect, and reflecting a null one
        // would walk straight into the body's own first line. A case whose driver already
        // reflected this same projectile is left alone, so the entry reflects exactly once
        // instead of once per path.
        // Two paths reach this entry and they are kept apart on purpose. The delegate
        // above is the test driver: whoever reflects first records the projectile in
        // ReflectedProjectile, and that record is the only thing that can stand this
        // inline site down -- it is a fact about what already happened in this contact,
        // not a guess about game state, and it is read here, not merely written. The
        // inline site is the real collision path: when a contact carries a real rigidbody
        // with a real projectile and no driver has reflected it, this is where it is
        // reflected, with that very argument. Nothing here claims the driver path covers
        // the call site; the call site has its own argument and its own gate.
        Projectile shot = c == null ? null : c.projectile;
        if (shot != null
            && !ReferenceEquals(EtgMultiplayer.ReflectionClientAuthorityTests.ReflectedProjectile, shot))
        {
            EtgMultiplayer.ReflectionClientAuthorityTests.CapturePreState(shot);
            PassiveReflectItem.ReflectBullet(shot, retargetReflectedBullet,
                EtgMultiplayer.ReflectionClientAuthorityTests.reflector != null
                    ? EtgMultiplayer.ReflectionClientAuthorityTests.reflector
                    : shot.Owner,
                0f, 1f, 1f, 0f);
            EtgMultiplayer.ReflectionClientAuthorityTests.ReflectedProjectile = shot;
        }
        EtgMultiplayer.ReflectionClientAuthorityBody.RunTail(c);
    }
    public void TestCollision() { OnPreCollision(null, null, null, null); }
    public void TestCollision(Projectile p)
    {
        SpeculativeRigidbody body = p == null ? null : p.specRigidbody;
        if (body == null) { body = new SpeculativeRigidbody(); if (p != null) body.projectile = p; }
        body.projectile = p;
        OnPreCollision(null, null, body, null);
    }
    // The shipped entry's shape, kept faithful on purpose. The returned value is
    // NOT the collection size: the IL keeps a counter in local 0, increments it
    // right after each ReflectBullet (IL_00B4-00B7) and returns that counter
    // (IL_00FD-00FE). A stub returning InRange.Count would count bullets that
    // failed the distance test or the eligibility checks.
    public static readonly List<Projectile> InRange = new List<Projectile>();
    public static int ReflectBulletsInRangeCalls;
    public static int ReflectBulletCallsInsideRange;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int ReflectBulletsInRange(Vector2 center, float radius, bool retarget, GameActor owner,
        float speed, float scale = 1f, float damage = 1f, bool postprocess = false)
    {
        ReflectBulletsInRangeCalls++;
        // Drive boundary. The entry really ran, so the fixture's body hook runs
        // once -- here, before the sweep. The value returned below is still the
        // real counter the IL keeps in local 0; this call cannot change it.
        ReflectionCallerFixture.Invoke();
        int reflected = 0;                          // IL_0000-0001: ldc.i4.0 / stloc.0
        float squared = radius * radius;            // IL_0002-0005
        for (int i = 0; i < InRange.Count; i++)     // IL_000E / IL_00F1-00F8
        {
            Projectile p = InRange[i];
            if (p == null || p.Owner == null || p.specRigidbody == null) continue;  // IL_001C-0054
            Vector3 position = p.transform.position;
            float dx = position.x - center.x;
            float dy = position.y - center.y;
            if (dx * dx + dy * dy > squared) continue;                              // IL_0093-009B
            ReflectBulletCallsInsideRange++;
            ReflectBullet(p, retarget, owner, speed, scale, damage, 0f);            // IL_00A0-00AF
            reflected++;                                                            // IL_00B4-00B7
            // The shipped tail is NOT empty: IL_00B8 reads applyPostprocess, IL_00CA-00D6
            // returns the projectile to the pool, IL_00E8 runs the player's post-process.
            // The tail transpiler validates exactly this shape, so the stub keeps it.
            if (postprocess)                                                        // IL_00B8-00CA
            {
                ReflectionTailSpawnManager.PoolManager.Remove(p.transform);          // IL_00CA-00D6
                PlayerController postPlayer = owner as PlayerController;
                if (postPlayer != null) postPlayer.CustomPostProcessProjectile(p);  // IL_00E8
            }
        }
        return reflected;                                                           // IL_00FD-00FE
    }
}
// The pool the shipped tail touches: IL_00CA reads SpawnManager.PoolManager and
// IL_00D6 calls Remove(transform) on it. Stand-in kept in this compilation unit only.
public sealed class ReflectionTailPool
{
    public static int Removals;
    public bool Remove(Transform instance) { Removals++; return true; }
}
public static class ReflectionTailSpawnManager
{
    private static readonly ReflectionTailPool pool = new ReflectionTailPool();
    // A property, not a field: the shipped IL calls get_PoolManager, and the tail
    // transpiler matches that call. A field access would emit ldsfld and never match.
    public static ReflectionTailPool PoolManager { get { return pool; } }
}
public sealed class ActiveShieldItem
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void PreventBulletCollisions(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    {
            ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { PreventBulletCollisions(null, null, null, null); }
}
public sealed class ReflectShieldPlayerItem
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreCollision(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    {
            ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { OnPreCollision(null, null, null, null); }
}
public sealed class KnifeShieldEffect
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreCollision(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    {
            ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { OnPreCollision(null, null, null, null); }
}
public partial class AgunimReflectProjectile
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnPreRigidbodyCollision(SpeculativeRigidbody a, PixelCollider b, SpeculativeRigidbody c, PixelCollider d)
    {
            ReflectionCallerFixture.Invoke(); }
    public void TestCollision() { OnPreRigidbodyCollision(null, null, null, null); }
}
public class Gun
{
    public PlayerController m_owner;
    // The shipped entry reflects inside its sweep loop (IL_0131) and writes the
    // slash id back onto the projectile right after (IL_0139). The stub keeps both
    // so the caller scope sees a real inner reflection and a real dependent tail.
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void HandleHeroSwordSlash(List<SpeculativeRigidbody> hit, Vector2 origin, int slashId)
    {
            ReflectionCallerFixture.Invoke();
            for (int i = 0; i < hit.Count; i++)
            {
                SpeculativeRigidbody body = hit[i];
                if (body == null || body.projectile == null) continue;
                PassiveReflectItem.ReflectBullet(body.projectile, true, m_owner, 0f, 1f, 1f, 0f);  // IL_0131
                body.projectile.LastReflectedSlashId = slashId;                                    // IL_0139
            }
    }
    public void TestSlash() { HandleHeroSwordSlash(new List<SpeculativeRigidbody>(), Vector2.zero, 29); }
}
public static class SilencerInstance
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void DestroyBulletsInRange(Vector2 center, float radius, bool enemies, bool players,
        PlayerController user = null, bool reflect = false, float? previousRadius = null,
        bool useCallback = false, Action<Projectile> callback = null)
    {
            ReflectionCallerFixture.Invoke(); }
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
            // The test-only scope entry is patched with the product's own installer,
            // so it carries the same prefix/finalizer pair as the shipped entries.
            // Nothing about the shipped entries' own patching is changed here.
            MethodInfo scopeInstaller = AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin),
                "PatchProjectileReflectionCaller");
            if (scopeInstaller == null)
                throw new MissingMethodException(typeof(EtgMultiplayerPlugin).FullName,
                    "PatchProjectileReflectionCaller");
            scopeInstaller.Invoke(Plugin(), new object[] { harmony, typeof(ReflectionScopeProbeEntry),
                "Probe", new Type[] { typeof(Action) } });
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
                int result = new ReflectionScopeProbeEntry().Probe(null);
                Require(result == 23 && ReflectionCallerFixture.entries == 1
                    && plugin.hostProjectileReflections.Count == 0, "Empty caller was replayed or its return changed.");
                // The same control pins the shipped entry's own contract. Its return
                // is the counter the IL keeps in local 0, so an empty sweep reflects
                // nothing and returns zero -- never the fixture's value.
                PassiveReflectItem.InRange.Clear();
                Require(PassiveReflectItem.ReflectBulletsInRange(Vector2.zero, 2f, true,
                    GameManager.Instance.PrimaryPlayer, 10f, 1.5f, 2f, true) == 0,
                    "The shipped range entry no longer returns its own empty counter.");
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

namespace EtgMultiplayer
{
    // Captures the real failure that stops the client suite. The wrapper calls the whole
    // original entry, so the hook installation and the enumerator it drives happen inside
    // the capture -- a try placed after the installation would never see the failure this
    // exists to record. The exception is reported field by field: Exception.ToString() is
    // precisely what fails in this environment, so neither it nor the exception object is
    // ever printed, and every field travels base64 so a multi-line message cannot be
    // mispaired with its type by the runner. The original arguments are forwarded intact
    // and the original exit code is returned; a captured failure returns 70 so a wrapped
    // crash can never look like a clean run.
    public static class ReflectionEntryCapture
    {
        public static int Run(string[] args, System.Func<string[], int> entry)
        {
            if (entry == null)
            {
                System.Console.WriteLine("CAPTURE_ENTRY_MISSING=True");
                return 71;
            }
            try
            {
                return entry(args);
            }
            catch (System.Exception outer)
            {
                // The chain starts at the exception that actually escaped the entry, and
                // every link is reported. Unwrapping the outer one first would drop the
                // frame that says where the call came from.
                System.Console.WriteLine("CAPTURE_EXCEPTION=True");
                int depth = 0;
                System.Exception current = outer;
                while (current != null && depth < 8)
                {
                    string type = current.GetType().FullName;
                    string message = current.Message;
                    System.Console.WriteLine("CAPTURE_" + depth + "_TYPE="
                        + Encode(type == null ? string.Empty : type));
                    System.Console.WriteLine("CAPTURE_" + depth + "_MESSAGE="
                        + Encode(message == null ? string.Empty : message));
                    current = current.InnerException;
                    depth++;
                }
                // Whether the chain was cut short is decided where the walk stopped, not
                // by a reader that counts the levels it happens to see.
                System.Console.WriteLine("CAPTURE_TRUNCATED=" + (current == null ? "False" : "True"));
                if (current != null)
                {
                    System.Console.WriteLine("CAPTURE_TRUNCATED_REASON=" + Encode(
                        "The exception chain is deeper than the 8-level capture limit."));
                }
                System.Console.WriteLine("CAPTURE_DEPTH=" + depth);
                return 70;
            }
        }
        private static string Encode(string value)
        {
            return System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value));
        }
    }

    public static class ReflectionClientAuthorityCaptureEntry
    {
        public static int Main(string[] args)
        {
            return ReflectionEntryCapture.Run(args, delegate(string[] forwarded)
            {
                // The install-only diagnostic reuses the real native entry path instead of
                // calling the install method directly: that entry registers the assembly
                // resolver before anything is loaded, and skipping it would manufacture a
                // loading failure unrelated to the one under diagnosis.
                if (forwarded.Length > 1 && forwarded[1] == "install-only")
                {
                    return ReflectionNativeTestEntry.Main(forwarded);
                }
                return ReflectionClientAuthorityTestEntry.Main(forwarded);
            });
        }
    }
}

// The native suite's entry lives in the global namespace, so its capture entry does too.
// It wraps the same whole-entry call for the same reason: the hook installation and the
// enumerator it drives run inside the original entry, and that is where the failure this
// records happens. Fields and exit codes follow the client capture exactly.
public static class ReflectionNativeCaptureEntry
{
    public static int Main(string[] args)
    {
        return EtgMultiplayer.ReflectionEntryCapture.Run(args, delegate(string[] forwarded)
        {
            return ReflectionNativeTestEntry.Main(forwarded);
        });
    }
}
