using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static SpeculativeRigidbody AuthorityEnemy(EtgMultiplayerPlugin node, Vector2 center, bool boss, bool engaged)
        {
            GameObject root = new GameObject("authority-enemy");
            AIActor actor = root.AddComponent<AIActor>();
            actor.HasBeenEngaged = engaged; actor.CenterPosition = center;
            root.AddComponent<HealthHaver>().IsBoss = boss;
            SpeculativeRigidbody body = root.AddComponent<SpeculativeRigidbody>();
            body.UnitCenter = center; body.UnitBottomLeft = center - new Vector2(0.25f, 0.25f);
            body.UnitDimensions = new Vector2(0.5f, 0.5f); body.Velocity = new Vector2(1f, 2f);
            node.physics.AllRigidbodies.Add(body); node.room.Actors.Add(actor);
            return body;
        }

        private static Projectile AuthorityShot(EtgMultiplayerPlugin node, Vector2 center, bool local)
        {
            GameObject root = new GameObject("authority-shot");
            Projectile shot = root.AddComponent<Projectile>();
            shot.Owner = local ? (UnityEngine.Object)node.game.PrimaryPlayer : new GameObject("enemy-owner").AddComponent<AIActor>();
            shot.collidesWithPlayer = true; shot.IsBulletScript = true;
            SpeculativeRigidbody body = root.AddComponent<SpeculativeRigidbody>();
            body.UnitCenter = center; body.Velocity = new Vector2(0f, 1f);
            node.physics.AllRigidbodies.Add(body);
            return shot;
        }

        private static DebrisObject AuthorityDebris(EtgMultiplayerPlugin node, Vector2 center, bool pickup)
        {
            GameObject root = new GameObject("authority-debris");
            root.AddComponent<tk2dSprite>().WorldCenter = center;
            DebrisObject debris = root.AddComponent<DebrisObject>();
            debris.IsPickupObject = pickup; node.debris.Add(debris);
            return debris;
        }

        private static void TestBlackHoleAuthorityCore()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin sender = Node(true, 1), host = Node(false, 0), observer = Node(true, 2);
            host.Connect(1, 71); observer.Connect(1, 71);
            Use(sender);
            BlackHoleDoer source = Resource(169).Create(sender.game.PrimaryPlayer, new Vector2(20f, 10f));
            Vector2 center = source.specRigidbody.UnitCenter;
            float seconds = 0f;
            for (int step = 0; step < 12 && !(source.NativePhase == 1 && source.NativePhaseInitiated); step++)
            {
                Sample(sender, source, seconds, 0.1f);
                seconds += 0.1f;
            }
            Check(source.NativePhase == 1 && source.NativePhaseInitiated, "actual native intro reaches initialized core");
            BlackHolePresentationWire.Frame initialized = BlackHolePresentationWire.ReadValidated(sender.sent[sender.sent.Count - 1].Bytes);
            Check(!initialized.CoreActive, "native core initialization frame does not claim executed physics");
            sender.sent.Clear();
            SpeculativeRigidbody replica = AuthorityEnemy(sender, center + new Vector2(0.5f, 0f), false, true);
            Projectile replicaShot = AuthorityShot(sender, center + new Vector2(1f, 0f), false);
            sender.remoteProjectileIds[replicaShot] = 100;
            Projectile ownShot = AuthorityShot(sender, center + new Vector2(3f, 0f), true);
            SpeculativeRigidbody enemy = AuthorityEnemy(host, center + new Vector2(0.5f, 0f), false, true);
            SpeculativeRigidbody boss = AuthorityEnemy(host, center + new Vector2(0.5f, 0f), true, true);
            SpeculativeRigidbody sleeping = AuthorityEnemy(host, center + new Vector2(0.5f, 0f), false, false);
            Projectile swallowed = AuthorityShot(host, center + new Vector2(1f, 0f), false);
            Projectile bent = AuthorityShot(host, center + new Vector2(3f, 0f), false);
            Projectile outside = AuthorityShot(host, center + new Vector2(22f, 0f), false);
            DebrisObject pulled = AuthorityDebris(host, center + new Vector2(4f, 0f), false);
            DebrisObject consumed = AuthorityDebris(host, center + new Vector2(0.1f, 0f), false);
            DebrisObject pickup = AuthorityDebris(host, center + new Vector2(0.1f, 0f), true);
            Sample(sender, source, seconds, 0.02f);
            byte[] packet = TakeOne(sender);
            BlackHolePresentationWire.Frame frame = BlackHolePresentationWire.ReadValidated(packet);
            Check(frame.CoreActive && frame.PhysicsCenter == center && frame.Center != center,
                "actual executed core carries distinct physical and visual centers");
            Check(replica.healthHaver.DamageTaken == 0f && replica.Velocity == new Vector2(1f, 2f),
                "client source cannot damage or pull its network enemy replica");
            Check(replicaShot != null && replicaShot.collidesWithPlayer && replicaShot.IsBulletScript
                && replicaShot.specRigidbody.Velocity == new Vector2(0f, 1f), "client source leaves host projectile projection untouched");
            Check(ownShot != null && ownShot.specRigidbody.Velocity.x < 0f && !ownShot.IsBulletScript,
                "source native core continues to pull its own player projectile");

            Use(host); Check(host.Boundary(packet), "real source core packet reaches host");
            host.applyingEffectAttributionSlot = 3; BraveTime.DeltaTime = 0.02f;
            host.TickBlackHoleAuthority();
            Check(Near(enemy.healthHaver.DamageTaken, 0.7f), "host native core deals source DPS times host delta");
            Check(enemy.Velocity.x < -16f && Near(enemy.Velocity.y, 2f), "host native core pulls the engaged ordinary enemy");
            Check(Near(boss.healthHaver.DamageTaken, 0.7f) && boss.Velocity == new Vector2(1f, 2f),
                "native boss takes core damage without actor gravity");
            Check(sleeping.healthHaver.DamageTaken == 0f && sleeping.Velocity == new Vector2(1f, 2f),
                "native unengaged target remains untouched");
            Check(swallowed == null, "host native core swallows the authoritative enemy projectile");
            Check(bent != null && bent.specRigidbody.Velocity.x < 0f && !bent.IsBulletScript && !bent.collidesWithPlayer,
                "host native core bends and disarms the authoritative enemy projectile");
            Check(bent.Speed >= 3f && Near(bent.Speed, bent.specRigidbody.Velocity.magnitude), "native projectile minimum speed and direction remain applied");
            Check(outside != null && outside.collidesWithPlayer && outside.specRigidbody.Velocity == new Vector2(0f, 1f),
                "native cached radius excludes the outside projectile");
            Check(pulled.HasBeenTriggered && pulled.AppliedVelocity.x < 0f && consumed == null && pickup != null,
                "native debris pull and consume preserve pickup exclusion");
            Check(host.applyingEffectAttributionSlot == 3 && FixtureGameplay.DamageSlots.Count > 0
                && FixtureGameplay.DamageSlots[FixtureGameplay.DamageSlots.Count - 1] == 1,
                "host core credits source slot and restores previous attribution");
            BlackHoleView view = host.blackHoleViews[PlayerShotKey(1, frame.Instance)];
            BlackHoleDoer helper = view.NativeField;
            Check(helper != null && !helper.enabled && helper.NativeMaterial == null && helper.specRigidbody == null,
                "remote physical executor has no native Start pass or approximate rigidbody");
            host.TickBlackHoleAuthority();
            Check(Near(enemy.healthHaver.DamageTaken, 1.4f) && ReferenceEquals(helper, view.NativeField),
                "same state continues host physics each frame without recreating executor");
            enemy.healthHaver.DuringDamage = delegate { throw new InvalidOperationException("modeled-health-failure"); };
            bool threw = false;
            try { host.TickBlackHoleAuthority(); } catch (InvalidOperationException) { threw = true; }
            enemy.healthHaver.DuringDamage = null;
            Check(threw && host.applyingEffectAttributionSlot == 3, "native damage exception restores attribution through Harmony finalizer");

            Projectile observerShot = AuthorityShot(observer, center + new Vector2(3f, 0f), true);
            Projectile observerProjection = AuthorityShot(observer, center + new Vector2(1f, 0f), false);
            observer.remoteProjectileIds[observerProjection] = 102;
            SpeculativeRigidbody observerEnemy = AuthorityEnemy(observer, center + new Vector2(0.5f, 0f), false, true);
            Use(observer); Check(observer.Boundary(packet), "second client receives source field");
            observer.TickBlackHoleAuthority();
            Check(observerShot.specRigidbody.Velocity.x < 0f && !observerShot.IsBulletScript,
                "remote field influences the receiving client's owned player shot");
            Check(observerProjection != null && observerProjection.collidesWithPlayer && observerEnemy.healthHaver.DamageTaken == 0f,
                "remote client executor leaves world projections for the host");

            Use(sender); source.damageToEnemiesPerSecond = 70f;
            Sample(sender, source, seconds + 0.1f, 0.02f); byte[] changed = TakeOne(sender);
            Use(host); Check(host.Boundary(changed), "fresh native parameter state accepted");
            float before = enemy.healthHaver.DamageTaken;
            host.TickBlackHoleAuthority();
            Check(Near(enemy.healthHaver.DamageTaken - before, 1.4f), "new sequence applies changed source damage parameters");
            Use(sender); source.BeginNativeFade(); Sample(sender, source, seconds + 0.2f, 0.02f);
            byte[] outro = TakeOne(sender); Use(host); Check(host.Boundary(outro), "native outro state accepted");
            before = enemy.healthHaver.DamageTaken; host.TickBlackHoleAuthority();
            Check(Near(enemy.healthHaver.DamageTaken, before), "native outro immediately stops remote core damage");

            frame.Sequence += 100; frame.CoreActive = true;
            Check(host.Accept(frame), "lease cleanup seeds active field"); host.TickBlackHoleAuthority();
            helper = view.NativeField; before = enemy.healthHaver.DamageTaken;
            Time.unscaledTime += 0.751f; host.TickBlackHolePresentation(); host.TickBlackHoleAuthority();
            Check(helper == null && view.NativeField == null && Near(enemy.healthHaver.DamageTaken, before),
                "lost source lease stops physical executor and damage");
            frame.Sequence++; Check(host.Accept(frame), "fresh state recreates expired physical executor"); host.TickBlackHoleAuthority();
            helper = view.NativeField;
            frame.Sequence++; frame.Ended = true; Check(host.Accept(frame), "source End accepted for physical executor");
            before = enemy.healthHaver.DamageTaken; host.TickBlackHoleAuthority();
            Check(helper == null && view.NativeField == null && Near(enemy.healthHaver.DamageTaken, before),
                "source End stops physics and retires the executor");
            host.ClearBlackHolePresentation();
            Check(host.blackHoleNativeFields.Count == 0, "full scope clears physical executor registry");
            Use(observer); observer.ClearBlackHolePresentation();
            Use(sender); UnityEngine.Object.Destroy(source.gameObject); sender.ClearBlackHolePresentation();
        }
    }
}
