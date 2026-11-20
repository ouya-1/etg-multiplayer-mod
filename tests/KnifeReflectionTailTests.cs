using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class KnifeAssertion : Exception { public KnifeAssertion(string text) : base(text) { } }
        private static int knifeCases, knifeFailures, knifeErrors;
        private static void KnifeRequire(bool condition, string message) { if (!condition) throw new KnifeAssertion(message); }
        private static void KnifeCase(string name, Action body)
        {
            knifeCases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (KnifeAssertion error) { knifeFailures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { knifeErrors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { Instance = null; }
        }
        public static void ObserveKnifeContact(KnifeShieldEffect __instance) { __instance.contacts++; }
        public static void ObserveKnifeDestroy(KnifeShieldEffect __instance) { __instance.destructions++; }
        private ProjectileReflectionMessage KnifeGrantMessage(Projectile projectile)
        {
            ClientReflectionPending pending = Pending(projectile);
            ProjectileReflectionHandoff authority = authorities[pending.id];
            NativeReflectionSnapshot stopped = CaptureNativeReflectionFrame(projectile, true, pending.request.ExpectedLease);
            if (stopped == null || stopped.encoded == null) throw new InvalidOperationException("No stopped reflection state");
            if (authority.Receive(pending.request, peer.delivery.Route.Local, UnityEngine.Time.unscaledTime, true).Outcome
                != ReceiveOutcome.AcceptedInOrder) throw new InvalidOperationException("Request not admitted");
            ProjectileReflectionGrant grant;
            if (!authority.ConfirmReleased(pending.request, peer.delivery.Route.Remote, stopped.hash, out grant))
                throw new InvalidOperationException("Authority did not release");
            return ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant, pending.request,
                grant.PreviousHolder, grant.ReleasedStateHash, 0, TxnState.Unknown, pending.invocation, stopped.encoded);
        }
        private static void Waiting(EtgMultiplayerPlugin plugin, Projectile projectile, KnifeShieldEffect effect,
            SpeculativeRigidbody blade)
        {
            KnifeRequire(projectile.calls == 0 && effect.contacts == 1 && effect.destructions == 0
                && effect.BladeExists(0) && blade.gameObject.activeInHierarchy && blade.sprite.deathEffects == 0,
                "unauthorized contact consumed a knife");
            ClientReflectionPending pending = plugin.Pending(projectile);
            KnifeRequire(pending.deferred.instance == effect && ReferenceEquals(pending.deferred.arguments[0], blade)
                && !pending.deferred.wholeEntry && !pending.consumed && pending.deferred.scope.aborted,
                "native contact arguments or abort were not recorded");
        }
        private static void Consumed(KnifeShieldEffect effect, SpeculativeRigidbody blade)
        {
            KnifeRequire(effect.destructions == 1 && !effect.BladeExists(0) && effect.BladeExists(1)
                && !blade.gameObject.activeInHierarchy && blade.sprite.deathEffects == 1
                && ReferenceEquals(blade.sprite.lastEffect, effect.DeathEffect)
                && effect.blades[1].sprite.deathEffects == 0 && effect.blades[1].gameObject.activeInHierarchy,
                "granted light knife did not consume original blade once");
        }
        public static int RunKnifeReflectionTail()
        {
            Harmony harmony = new Harmony("etgm.fixture.knife-reflection-tail");
            harmony.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionPrefix") { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionFinalizer") { priority = Priority.First });
            harmony.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionTailFinalizer") { priority = Priority.Last });
            new EtgMultiplayerPlugin().InstallProjectileReflectionCallerHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), "OnPreCollision"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveKnifeContact"));
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), "DestroyKnife"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveKnifeDestroy"));
            KnifeCase("grant-consumes-original", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                SpeculativeRigidbody blade = effect.blades[0]; effect.Contact(projectile); Waiting(plugin, projectile, effect, blade);
                ClientReflectionPending pending = plugin.Pending(projectile);
                ProjectileReflectionMessage grant = plugin.KnifeGrantMessage(projectile);
                KnifeRequire(plugin.HandleProjectileReflectionGrant(plugin.peer, grant), "real grant was refused");
                KnifeRequire(projectile.calls == 1 && projectile.receivedRetarget && projectile.receivedMinimum == 10
                    && projectile.receivedScale == 1 && projectile.receivedDamage == 1 && projectile.receivedSpread == 0,
                    "granted reflection body or arguments changed");
                Consumed(effect, blade);
                KnifeRequire(effect.contacts == 1 && pending.bodyCompleted && pending.consumed && pending.applied != null
                    && pending.applied.State == TxnState.Executed && plugin.clientReflectionIndeterminate == 0,
                    "grant replayed contact or did not finish");
            });
            KnifeCase("recorded-effect-not-new-contact", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                KnifeShieldEffect original = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                SpeculativeRigidbody blade = original.blades[0]; original.Contact(projectile);
                KnifeShieldEffect later = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                ProjectileReflectionMessage grant = plugin.KnifeGrantMessage(projectile);
                KnifeRequire(plugin.HandleProjectileReflectionGrant(plugin.peer, grant), "real grant was refused");
                Consumed(original, blade);
                KnifeRequire(later.destructions == 0 && later.BladeExists(0) && later.BladeExists(1), "grant consumed another effect");
            });
            KnifeCase("duplicate-grant-no-extra-consumption", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                SpeculativeRigidbody blade = effect.blades[0]; effect.Contact(projectile);
                ProjectileReflectionMessage grant = plugin.KnifeGrantMessage(projectile);
                KnifeRequire(plugin.HandleProjectileReflectionGrant(plugin.peer, grant), "real grant was refused");
                KnifeRequire(!plugin.HandleProjectileReflectionGrant(plugin.peer, grant), "duplicate grant was accepted");
                KnifeRequire(projectile.calls == 1 && effect.contacts == 1, "duplicate grant repeated native entry");
                Consumed(effect, blade);
            });
            KnifeCase("invalid-grant-no-consumption", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                SpeculativeRigidbody blade = effect.blades[0]; effect.Contact(projectile);
                ProjectileReflectionMessage grant = plugin.KnifeGrantMessage(projectile);
                ProjectileReflectionMessage invalid = ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant,
                    grant.Request, grant.PreviousHolder, grant.ReleasedStateHash, 0, TxnState.Unknown, new byte[] { 1 }, grant.StateBytes);
                KnifeRequire(!plugin.HandleProjectileReflectionGrant(plugin.peer, invalid), "invalid grant was accepted");
                Waiting(plugin, projectile, effect, blade);
            });
            KnifeCase("recorded-second-blade", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                SpeculativeRigidbody blade = effect.blades[1]; effect.Contact(projectile, 1);
                ClientReflectionPending pending = plugin.Pending(projectile);
                KnifeRequire(ReferenceEquals(pending.deferred.arguments[0], blade) && effect.destructions == 0,
                    "second blade contact was not recorded");
                KnifeRequire(plugin.HandleProjectileReflectionGrant(plugin.peer, plugin.KnifeGrantMessage(projectile)), "grant was refused");
                KnifeRequire(effect.destructions == 1 && effect.BladeExists(0) && !effect.BladeExists(1)
                    && effect.blades[0].sprite.deathEffects == 0 && effect.blades[0].gameObject.activeInHierarchy
                    && !blade.gameObject.activeInHierarchy && blade.sprite.deathEffects == 1
                    && ReferenceEquals(blade.sprite.lastEffect, effect.DeathEffect), "grant did not consume recorded second blade");
                KnifeRequire(effect.contacts == 1 && projectile.calls == 1, "second blade grant replayed whole contact");
            });
            KnifeCase("throwing-reflection-no-consumption", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                SpeculativeRigidbody blade = effect.blades[0]; effect.Contact(projectile);
                projectile.reflected = delegate { throw new InvalidOperationException("native-model-reflection-failure"); };
                ClientReflectionPending pending = plugin.Pending(projectile);
                KnifeRequire(plugin.HandleProjectileReflectionGrant(plugin.peer, plugin.KnifeGrantMessage(projectile)), "grant was refused");
                KnifeRequire(projectile.calls == 1 && effect.destructions == 0 && effect.BladeExists(0)
                    && blade.gameObject.activeInHierarchy && blade.sprite.deathEffects == 0 && !pending.bodyCompleted
                    && pending.applied != null && pending.applied.State != TxnState.Executed
                    && plugin.clientReflectionIndeterminate == 1, "failed reflection consumed a knife or reported completion");
            });
            KnifeCase("missing-lease-no-consumption", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                plugin.remoteProjectiles[1].reflectionLease = null;
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                SpeculativeRigidbody blade = effect.blades[0]; effect.Contact(projectile);
                KnifeRequire(projectile.calls == 0 && effect.destructions == 0 && effect.BladeExists(0)
                    && blade.gameObject.activeInHierarchy && plugin.clientReflectionForwarded == 0,
                    "lease refusal consumed a knife");
            });
            KnifeCase("non-light-control", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer, false); effect.Contact(projectile);
                KnifeRequire(projectile.calls == 0 && effect.destructions == 0 && effect.BladeExists(0)
                    && plugin.clientReflectionForwarded == 0, "ordinary knife reflected or was consumed");
            });
            KnifeCase("player-projectile-control", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                projectile.Owner = GameManager.Instance.PrimaryPlayer;
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer); effect.Contact(projectile);
                KnifeRequire(projectile.calls == 0 && effect.destructions == 0 && effect.BladeExists(0)
                    && plugin.clientReflectionForwarded == 0 && PhysicsEngine.SkipCollision, "player projectile consumed a light knife");
            });
            KnifeCase("local-projectile-native-control", delegate {
                EtgMultiplayerPlugin plugin = Client(); Projectile projectile = plugin.AddProjectile();
                plugin.remoteProjectiles.Clear(); plugin.remoteProjectileIds.Clear();
                KnifeShieldEffect effect = new KnifeShieldEffect(GameManager.Instance.PrimaryPlayer);
                SpeculativeRigidbody blade = effect.blades[0]; effect.Contact(projectile);
                Consumed(effect, blade);
                KnifeRequire(projectile.calls == 1 && effect.contacts == 1 && plugin.clientReflectionForwarded == 0,
                    "local projectile lost its native tail");
            });
            Console.WriteLine("KNIFE_REFLECTION_TAIL cases=" + knifeCases + " failures=" + knifeFailures + " errors=" + knifeErrors);
            return knifeErrors > 0 ? 2 : knifeFailures > 0 ? 1 : 0;
        }
    }
}
public static class KnifeReflectionTailEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunKnifeReflectionTail(); }
}
