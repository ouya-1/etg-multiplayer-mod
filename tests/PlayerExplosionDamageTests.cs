using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class FixtureAssertion : Exception { public FixtureAssertion(string message) : base(message) { } }
        private static int cases, failures, errors;
        private static readonly BindingFlags Hidden = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private sealed class Pair
        {
            public EtgMultiplayerPlugin client, host;
            public EnemyState replica, authority;
            public PlayerController player;
            public Peer connection = new Peer();
        }
        private static void Require(bool condition, string message) { if (!condition) throw new FixtureAssertion(message); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < .0001f; }
        private static void Case(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.GetType().FullName + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { FixtureScheduler.Clear(); Exploder.OnExplosionTriggered = null; }
        }
        private static AIActor Actor(bool engaged)
        {
            GameObject root = new GameObject();
            AIActor actor = root.AddComponent<AIActor>();
            HealthHaver health = root.AddComponent<HealthHaver>();
            SpeculativeRigidbody body = root.AddComponent<SpeculativeRigidbody>();
            actor.nativeEngaged = engaged;
            actor.healthHaver = health; actor.specRigidbody = body;
            actor.sprite = root.AddComponent<tk2dBaseSprite>();
            actor.transform.position = new Vector3(2, 0, 0);
            body.gameActor = actor; body.UnitCenter = new Vector2(2, 0);
            health.gameActor = actor; health.aiActor = actor; health.specRigidbody = body;
            health.bodies.Add(body);
            return actor;
        }
        private static NetworkEnemyReplica AttachMarker(EnemyState state)
        {
            NetworkEnemyReplica marker = state.actor.gameObject.AddComponent<NetworkEnemyReplica>();
            FieldInfo field = typeof(EnemyState).GetField("replica", Hidden);
            if (field != null) field.SetValue(state, marker);
            return marker;
        }
        private static bool MarkerEngaged(EnemyState state)
        {
            FieldInfo field = typeof(NetworkEnemyReplica).GetField("engaged", Hidden);
            return field != null && (bool)field.GetValue(state.actor.GetComponent<NetworkEnemyReplica>());
        }
        private static Pair Setup(bool nativeReplicaEngaged = false, bool authorityEngaged = true)
        {
            FixtureScheduler.Clear(); Time.unscaledTime = 0;
            Exploder.OnExplosionTriggered = null;
            ExplosionManager.Instance = new ExplosionManager();
            StaticReferenceManager.AllHealthHavers.Clear();
            Pair pair = new Pair();
            pair.player = new GameObject().AddComponent<PlayerController>();
            pair.player.specRigidbody = pair.player.gameObject.AddComponent<SpeculativeRigidbody>();
            pair.player.CurrentGun = new Gun();
            GameManager.Instance = new GameManager { PrimaryPlayer = pair.player };
            pair.client = new EtgMultiplayerPlugin { IsClient = true };
            pair.host = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
            pair.replica = new EnemyState { actor = Actor(nativeReplicaEngaged), floor = 2 };
            AttachMarker(pair.replica);
            pair.authority = new EnemyState { actor = Actor(authorityEngaged), floor = 2 };
            pair.client.enemyStates.Add(1, pair.replica);
            pair.host.enemyStates.Add(1, pair.authority);
            StaticReferenceManager.AllHealthHavers.Add(pair.replica.actor.healthHaver);
            Publish(pair);
            Instance = pair.client;
            return pair;
        }
        private static void Publish(Pair pair)
        {
            pair.host.BroadcastEnemySnapshotChunk(new List<KeyValuePair<int, EnemyState>> {
                new KeyValuePair<int, EnemyState>(1, pair.authority) }, 0, 1);
            pair.client.HandleEnemySnap(pair.host.snapshot);
        }
        private static ExplosiveModifier Modifier(Pair pair, ExplosionData data = null, PlayerController owner = null)
        {
            GameObject root = new GameObject();
            Projectile projectile = root.AddComponent<Projectile>();
            projectile.Owner = owner ?? pair.player;
            projectile.specRigidbody = root.AddComponent<SpeculativeRigidbody>();
            ExplosiveModifier modifier = root.AddComponent<ExplosiveModifier>();
            modifier.attachedProjectile = projectile; modifier.specRigidbody = projectile.specRigidbody;
            modifier.explosionData = data ?? new ExplosionData();
            return modifier;
        }
        private static CerebralBoreProjectile Bore(Pair pair)
        {
            CerebralBoreProjectile bore = new GameObject().AddComponent<CerebralBoreProjectile>();
            bore.Owner = pair.player; bore.specRigidbody = bore.gameObject.AddComponent<SpeculativeRigidbody>();
            bore.explosionData = new ExplosionData();
            return bore;
        }
        private static MatterAntimatterProjectileModifier Matter(Pair pair, bool antimatter)
        {
            GameObject root = new GameObject();
            Projectile projectile = root.AddComponent<Projectile>();
            projectile.Owner = pair.player;
            projectile.specRigidbody = root.AddComponent<SpeculativeRigidbody>();
            MatterAntimatterProjectileModifier modifier = root.AddComponent<MatterAntimatterProjectileModifier>();
            modifier.attachedProjectile = projectile; modifier.specRigidbody = projectile.specRigidbody;
            modifier.isAntimatter = antimatter;
            modifier.antimatterExplosion = new ExplosionData {
                damage = antimatter ? 50f : 7f, damageRadius = antimatter ? 15f : 3f };
            return modifier;
        }
        private static void InvokeBore(CerebralBoreProjectile bore, string method)
        { typeof(CerebralBoreProjectile).GetMethod(method, Hidden).Invoke(bore, null); }
        private static void Finish()
        {
            for (int step = 0; step < 12 && FixtureScheduler.Count > 0; step++) FixtureScheduler.Step(.25f);
            Require(FixtureScheduler.Count == 0, "native iterator did not finish within the fixture schedule");
        }
        private static void Deliver(Pair pair, byte[] packet, bool deferred)
        {
            Instance = pair.host;
            pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            if (deferred)
            {
                Require(pair.host.acks.Count == 0 && pair.host.deferredHostHitCount == 1,
                    "deferred request was acknowledged before application");
                pair.host.DrainDeferredHostHits(1);
            }
            Instance = pair.client;
        }
        private static void CheckAck(Pair pair, float applied, float remaining)
        {
            Require(pair.host.acks.Count == 1, "host did not produce exactly one ACK");
            byte[] ack = pair.host.acks[0];
            Require(ack[4] == 0x21 && BitConverter.ToUInt16(ack, 20) == 1
                && BitConverter.ToUInt32(ack, 8) == BitConverter.ToUInt32(pair.client.sent[0], 12)
                && Near(BitConverter.ToSingle(ack, 12), applied) && Near(BitConverter.ToSingle(ack, 16), remaining),
                "ACK did not preserve sequence entity and actual health delta");
            pair.client.ReceiveFixtureAck(ack);
            Require(pair.client.pendingEnemyHits.Count == 0, "actual ACK dispatch did not release pending hit");
        }
        private static byte[] RawHit(byte flags, float damage = 12)
        {
            byte[] packet = new byte[32]; packet[4] = 0x20; packet[5] = 1; packet[6] = flags;
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)1), 0, packet, 8, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(ushort.MaxValue), 0, packet, 10, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(1u), 0, packet, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(damage), 0, packet, 16, 4);
            return packet;
        }
        private static void Chain(bool deferred)
        {
            Pair pair = Setup();
            Modifier(pair).Explode(Vector2.up, true);
            Finish();
            Require(pair.client.sent.Count == 1, "native local explosion did not queue its damage request");
            byte[] packet = pair.client.sent[0];
            Require(packet.Length == 32 && packet[6] == 6 && BitConverter.ToUInt16(packet, 10) == ushort.MaxValue
                && Near(BitConverter.ToSingle(packet, 16), 12) && Near(BitConverter.ToSingle(packet, 20), 2)
                && Near(BitConverter.ToSingle(packet, 24), 0) && BitConverter.ToInt32(packet, 28) == 0,
                "native explosion arguments were not retained by QueueEnemyHit");
            Require(pair.replica.actor.healthHaver.calls == 0, "client replica took local authoritative damage");
            pair.authority.actor.IsGone = true;
            pair.authority.actor.specRigidbody.enabled = false;
            pair.authority.actor.specRigidbody.CollideWithOthers = false;
            Deliver(pair, packet, deferred);
            Require(pair.authority.actor.healthHaver.calls == 1 && pair.authority.actor.healthHaver.lastSource == "#EXPLOSION"
                && pair.authority.actor.healthHaver.lastCaps && !pair.authority.actor.healthHaver.lastFrames,
                "host did not retain native explosion eligibility and arguments");
            CheckAck(pair, 12, 88);
            Instance = pair.host;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            Require(pair.authority.actor.healthHaver.calls == 1 && pair.host.acks.Count == 2
                && Near(BitConverter.ToSingle(pair.host.acks[1], 12), 12),
                "repeated explosion request reapplied damage or changed the cached ACK");
            Instance = pair.client;
        }
        private static void RunCases()
        {
            Case("modifier-inline-ack", delegate { Chain(false); });
            Case("modifier-deferred-ack", delegate { Chain(true); });
            Case("bore-completion-source", delegate {
                Pair pair = Setup(true); CerebralBoreProjectile bore = Bore(pair);
                typeof(CerebralBoreProjectile).GetField("m_targetEnemy", Hidden).SetValue(bore, pair.replica.actor);
                typeof(CerebralBoreProjectile).GetField("m_elapsedBore", Hidden).SetValue(bore, bore.boreTime);
                InvokeBore(bore, "HandleBoring"); Finish();
                Require(pair.client.sent.Count == 2, "Bore completion did not retain ordinary hit plus explosion");
                Require(pair.client.sent[0][6] == 0 && pair.client.sent[1][6] == 4,
                    "Bore ordinary damage acquired explosion semantics");
            });
            Case("bore-destroy-source", delegate {
                Pair pair = Setup(true); InvokeBore(Bore(pair), "OnDestroy"); Finish();
                Require(pair.client.sent.Count == 1 && pair.client.sent[0][6] == 4,
                    "Bore OnDestroy did not bind the local explosion source");
            });
            Case("matter-antimatter-source", delegate {
                foreach (bool antimatter in new[] { false, true })
                foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(true);
                    MatterAntimatterProjectileModifier first = Matter(pair, antimatter);
                    MatterAntimatterProjectileModifier other = Matter(pair, !antimatter);
                    (antimatter ? first : other).antimatterExplosion.usesComprehensiveDelay = deferred;
                    first.gameObject.transform.position = pair.replica.actor.specRigidbody.UnitCenter.ToVector3ZUp();
                    other.gameObject.transform.position = first.gameObject.transform.position;
                    first.specRigidbody.UnitCenter = pair.replica.actor.specRigidbody.UnitCenter;
                    other.specRigidbody.UnitCenter = pair.replica.actor.specRigidbody.UnitCenter;
                    MethodInfo target = AccessTools.Method(typeof(MatterAntimatterProjectileModifier), "OnPreCollision",
                        new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                            typeof(SpeculativeRigidbody), typeof(PixelCollider) });
                    List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(target);
                    List<CodeInstruction> patched = PatchProcessor.GetCurrentInstructions(target);
                    Require(original.Exists(i => i.Calls(AccessTools.Method(typeof(Exploder), "Explode"))),
                        "Matter/Antimatter fixture does not contain the native Explode call");
                    int before = Exploder.OnExplosionTriggered == null ? 0 : 1;
                    List<CodeInstruction> instructions = PatchProcessor.GetCurrentInstructions(
                        target);
                    MethodInfo captured = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ExplodeCapturedPlayerProjectile");
                    Require(captured != null && instructions.Exists(i => i.Calls(captured)),
                        "Matter/Antimatter OnPreCollision is not wired to the local explosion source");
                    Require(first.isAntimatter != other.isAntimatter && other.specRigidbody.projectile != null,
                        "Matter/Antimatter fixture does not satisfy the native annihilation guard");
                    first.OnPreCollision(first.specRigidbody, null, other.specRigidbody, null);
                    Finish();
                    Require(pair.client.sent.Count == 1, "Matter/Antimatter lost the local explosion source; sent="
                        + pair.client.sent.Count + " flags=" + (pair.client.sent.Count == 0 ? -1 : pair.client.sent[0][6])
                        + " damage=" + (pair.client.sent.Count == 0 ? -1 : BitConverter.ToSingle(pair.client.sent[0], 16))
                        + " queue=" + ExplosionManager.Instance.QueueCount + " callback=" + before);
                    Require(pair.client.sent[0][6] == 4 && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 50),
                        "Matter/Antimatter explosion did not retain native source arguments");
                    Require(pair.replica.actor.healthHaver.calls == 0,
                        "Matter/Antimatter replica took local authoritative damage");
                    Deliver(pair, pair.client.sent[0], deferred);
                    CheckAck(pair, 50, 50);
                    Instance = pair.host;
                    pair.host.HandleEnemyHit(pair.client.sent[0], new PeerHandle(), pair.connection);
                    Require(pair.authority.actor.healthHaver.calls == 1 && pair.host.acks.Count == 2,
                        "Matter/Antimatter retry applied its explosion twice");
                    Instance = pair.client;
                }
            });
            Case("matter-antimatter-nonlocal-control", delegate {
                Pair pair = Setup(true);
                MatterAntimatterProjectileModifier first = Matter(pair, false);
                MatterAntimatterProjectileModifier other = Matter(pair, true);
                first.projectile.Owner = new PlayerController();
                first.OnPreCollision(first.specRigidbody, null, other.specRigidbody, null); Finish();
                Require(pair.client.sent.Count == 0, "nonlocal Matter/Antimatter acquired local explosion authority");
                pair = Setup(true);
                first = Matter(pair, false); other = Matter(pair, true);
                first.projectile.Owner = null;
                first.OnPreCollision(first.specRigidbody, null, other.specRigidbody, null); Finish();
                Require(pair.client.sent.Count == 0, "null-owner Matter/Antimatter acquired local explosion authority");
            });
            Case("destroyed-source-delayed", delegate {
                Pair pair = Setup(true);
                ExplosiveModifier modifier = Modifier(pair, new ExplosionData { usesComprehensiveDelay = true });
                ExplosionManager.Instance.ready = false;
                modifier.Explode(Vector2.up);
                modifier.attachedProjectile.Owner = null;
                UnityEngine.Object.Destroy(modifier.attachedProjectile);
                Require(pair.client.sent.Count == 0, "comprehensive delay was skipped");
                FixtureScheduler.Step(.25f);
                FixtureScheduler.Step(.25f);
                Require(pair.client.sent.Count == 0 && FixtureScheduler.Count == 1, "native queue wait was skipped");
                ExplosionManager.Instance.ready = true;
                Finish();
                Require(pair.client.sent.Count == 1, "destroyed projectile lost delayed local explosion provenance");
            });
            Case("callback-nested-isolation", delegate {
                Pair pair = Setup(true);
                Exploder.OnExplosionTriggered = delegate {
                    Exploder.OnExplosionTriggered = null;
                    pair.replica.actor.healthHaver.ApplyDamage(90, Vector2.zero, "#EXPLOSION");
                    Exploder.Explode(Vector3.zero, new ExplosionData { damage = 40 }, Vector2.zero,
                        delegate { pair.replica.actor.healthHaver.ApplyDamage(80, Vector2.zero, "#EXPLOSION"); });
                };
                Modifier(pair, new ExplosionData { explosionDelay = .6f }).Explode(Vector2.up);
                FixtureScheduler.Step(.2f);
                Require(pair.client.sent.Count == 0, "callback or unrelated nested explosion inherited local provenance");
                Finish();
                Require(pair.client.sent.Count == 1 && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 12),
                    "outer source was not restored after unrelated nested explosion");
            });
            Case("boss-native-damage", delegate {
                Pair pair = Setup(true); pair.replica.actor.healthHaver.IsBoss = true;
                Modifier(pair).Explode(Vector2.up); Finish();
                Require(pair.client.sent.Count == 1, "Boss explosion damage did not reach QueueEnemyHit");
                Require(Near(BitConverter.ToSingle(pair.client.sent[0], 16), 12), "explosion incorrectly multiplied DamageToBosses");
            });
            Case("ordinary-hit-control", delegate {
                Pair pair = Setup(true); pair.replica.actor.healthHaver.IsBoss = true;
                PixelCollider collider = new PixelCollider(); pair.replica.actor.specRigidbody.PixelColliders.Add(collider);
                pair.authority.actor.specRigidbody.PixelColliders.Add(collider);
                pair.replica.actor.healthHaver.ApplyDamage(7, new Vector2(3, 4), "primaryplayer",
                    CoreDamageTypes.Fire, DamageCategory.Unstoppable, true, collider, true);
                Require(pair.client.sent.Count == 1 && pair.client.sent[0][6] == 3
                    && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 21), "ordinary boss hit contract changed");
                Deliver(pair, pair.client.sent[0], false); CheckAck(pair, 21, 79);
                Require(pair.authority.actor.healthHaver.lastCollider == collider
                    && pair.authority.actor.healthHaver.lastTypes == CoreDamageTypes.Fire
                    && pair.authority.actor.healthHaver.lastCategory == DamageCategory.Unstoppable,
                    "ordinary native arguments changed");
            });
            Case("snapshot-live-engaged-order", delegate {
                Pair pair = Setup();
                Require((pair.host.snapshot[14] & 128) != 0 && MarkerEngaged(pair.replica),
                    "engaged bit did not reach the live replica marker");
                byte[] old = pair.host.snapshot;
                pair.authority.actor.nativeEngaged = false; Publish(pair);
                Require(!MarkerEngaged(pair.replica), "new false engaged bit did not clear marker");
                pair.client.HandleEnemySnap(old);
                Require(!MarkerEngaged(pair.replica) && pair.replica.sampleSeq == 2,
                    "old true engaged sample replaced newer false marker");
                Require(pair.replica.actor.engagedSetterCalls == 0 && !pair.replica.actor.nativeEngaged,
                    "replica engaged synchronization called native setter");
            });
            Case("snapshot-pending-engaged", delegate {
                Pair pair = Setup(); pair.client.enemyStates.Clear();
                pair.authority.sampleSeq = 9; Publish(pair);
                byte[] truePose = pair.host.snapshot;
                pair.authority.actor.nativeEngaged = false; Publish(pair);
                pair.client.HandleEnemySnap(truePose);
                EnemyState state = new EnemyState { actor = Actor(false), floor = 2 }; AttachMarker(state);
                pair.client.enemyStates[1] = state; pair.client.AdoptFixturePose(1, state);
                Require(!MarkerEngaged(state) && state.sampleSeq == 11 && pair.client.pendingEnemyPoses.Count == 0,
                    "pending pose did not adopt the newest false engaged state");
                pair.client.enemyStates.Clear(); pair.authority.actor.nativeEngaged = true; Publish(pair);
                state = new EnemyState { actor = Actor(false), floor = 2 }; AttachMarker(state);
                pair.client.enemyStates[1] = state; pair.client.AdoptFixturePose(1, state);
                Require(MarkerEngaged(state) && state.sampleSeq == 12 && state.actor.engagedSetterCalls == 0,
                    "pending true engaged pose did not reach marker without setter");
            });
            Case("native-unengaged-control", delegate {
                Pair pair = Setup(true, false); Modifier(pair).Explode(Vector2.up); Finish();
                Require(pair.client.sent.Count == 0, "unengaged replica was damaged");
            });
            Case("native-selection-controls", delegate {
                Pair pair = Setup(true);
                ExplosionData data = new ExplosionData(); data.ignoreList.Add(pair.replica.actor.specRigidbody);
                Modifier(pair, data).Explode(Vector2.up); Finish();
                pair.replica.actor.transform.position = new Vector3(60, 0, 0);
                Modifier(pair).Explode(Vector2.up); Finish();
                pair.replica.actor.transform.position = new Vector3(5, 0, 0);
                Modifier(pair).Explode(Vector2.up); Finish();
                Require(pair.client.sent.Count == 0, "native ignore room or strict radius predicate changed");
            });
            Case("host-explosion-inline-eligibility", delegate { HostEligibility(false); });
            Case("host-explosion-deferred-eligibility", delegate { HostEligibility(true); });
            Case("host-unengaged-and-ordinary-gates", delegate {
                Pair pair = Setup(true, false); Deliver(pair, RawHit(4), false);
                Require(pair.authority.actor.healthHaver.calls == 0
                    && Near(BitConverter.ToSingle(pair.host.acks[0], 12), 0), "host accepted unengaged explosion");
                pair = Setup(true); pair.authority.actor.IsGone = true;
                Deliver(pair, RawHit(0), false);
                Require(pair.authority.actor.healthHaver.calls == 0, "ordinary hit bypassed its Gone gate");
            });
            Case("deferred-engaged-recheck", delegate {
                Pair pair = Setup(true); Instance = pair.host; pair.host.hostHitBudget = 0;
                pair.host.HandleEnemyHit(RawHit(4), new PeerHandle(), pair.connection);
                Require(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == 0, "valid explosion was not deferred");
                pair.authority.actor.nativeEngaged = false; pair.host.DrainDeferredHostHits(1);
                Require(pair.authority.actor.healthHaver.calls == 0 && pair.host.acks.Count == 1
                    && Near(BitConverter.ToSingle(pair.host.acks[0], 12), 0), "deferred explosion ignored current engagement");
            });
            Case("host-native-invulnerability", delegate {
                Pair pair = Setup(true); pair.authority.actor.healthHaver.vulnerable = false;
                Deliver(pair, RawHit(4), false);
                Require(pair.authority.actor.healthHaver.calls == 1 && Near(BitConverter.ToSingle(pair.host.acks[0], 12), 0)
                    && Near(BitConverter.ToSingle(pair.host.acks[0], 16), 100), "host ACK ignored native zero applied damage");
            });
            Case("source-session-floor-player-expiry", delegate {
                for (int change = 0; change < 4; change++)
                {
                    Pair pair = Setup(true);
                    Modifier(pair, new ExplosionData { usesComprehensiveDelay = true }).Explode(Vector2.up);
                    if (change == 0) pair.client.wireSessionId = Guid.NewGuid();
                    if (change == 1) pair.client.sessionEpoch++;
                    if (change == 2) pair.client.myFloor++;
                    if (change == 3) GameManager.Instance.PrimaryPlayer = new PlayerController();
                    Finish(); Require(pair.client.sent.Count == 0, "expired delayed source queued damage");
                }
            });
            Case("host-and-other-owner-control", delegate {
                Pair pair = Setup(true); Modifier(pair, null, new PlayerController()).Explode(Vector2.up); Finish();
                Require(pair.client.sent.Count == 0, "nonlocal projectile acquired local damage authority");
                pair = Setup(true); Instance = pair.host;
                StaticReferenceManager.AllHealthHavers.Clear(); StaticReferenceManager.AllHealthHavers.Add(pair.authority.actor.healthHaver);
                Modifier(pair).Explode(Vector2.up); Finish();
                Require(pair.host.sent.Count == 0 && Near(pair.authority.actor.healthHaver.currentHealth, 88),
                    "host native explosion behavior changed");
            });
            Case("iterator-exception-restores-source", delegate {
                Pair pair = Setup(true); Exploder.OnExplosionTriggered = delegate { throw new InvalidOperationException("fixture callback"); };
                bool observed = false;
                try { Modifier(pair).Explode(Vector2.up); }
                catch (InvalidOperationException error) { if (error.Message != "fixture callback") throw; observed = true; }
                Exploder.OnExplosionTriggered = null;
                Exploder.Explode(Vector3.zero, new ExplosionData(), Vector2.zero); Finish();
                Require(observed && pair.client.sent.Count == 0, "native callback exception leaked source context");
            });
            Case("default-explosion-factory", delegate {
                Pair pair = Setup(true); GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData.damage = 17;
                Modifier(pair, new ExplosionData { useDefaultExplosion = true }).Explode(Vector2.up); Finish();
                Require(pair.client.sent.Count == 1 && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 17),
                    "default explosion factory did not consume the local pending source");
            });
            Case("source-il-labels-and-stack", CheckSourceInstructions);
        }
        private static void HostEligibility(bool deferred)
        {
            Pair pair = Setup(true); pair.authority.actor.IsGone = true;
            pair.authority.actor.specRigidbody.enabled = false; pair.authority.actor.specRigidbody.CollideWithOthers = false;
            Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(RawHit(6), new PeerHandle(), pair.connection);
            if (deferred) pair.host.DrainDeferredHostHits(1);
            Require(pair.authority.actor.healthHaver.calls == 1 && Near(pair.authority.actor.healthHaver.currentHealth, 88)
                && pair.authority.actor.healthHaver.lastSource == "#EXPLOSION",
                "host explosion incorrectly used ordinary hit eligibility");
            Require(pair.host.acks.Count == 1 && Near(BitConverter.ToSingle(pair.host.acks[0], 12), 12),
                "eligible host explosion did not acknowledge native applied damage");
        }
        private static void CheckSourceInstructions()
        {
            MethodInfo transpiler = typeof(EtgMultiplayerPlugin).GetMethod("PlayerExplosionSourceTranspiler", Hidden);
            Require(transpiler != null, "player explosion source transpiler is absent");
            foreach (Type source in new[] {
                typeof(ExplosiveModifier), typeof(MatterAntimatterProjectileModifier), typeof(CerebralBoreProjectile) })
            {
                ILGenerator generator = new DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator();
                Label label = generator.DefineLabel();
                CodeInstruction call = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Exploder), "Explode"));
                call.labels.Add(label); call.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                MethodBase method = source == typeof(ExplosiveModifier) ? AccessTools.Method(source, "Explode")
                    : source == typeof(MatterAntimatterProjectileModifier) ? AccessTools.Method(source, "OnPreCollision",
                        new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                            typeof(SpeculativeRigidbody), typeof(PixelCollider) })
                    : AccessTools.Method(source, "OnDestroy");
                List<CodeInstruction> rewritten = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null,
                    new object[] { new[] { call }, method })).ToList();
                Require(rewritten[0].opcode == OpCodes.Ldarg_0 && rewritten[0].labels.Contains(label)
                    && rewritten[0].blocks.Count == 1
                    && rewritten.Count == (source == typeof(ExplosiveModifier) ? 3 : 2)
                    && ((MethodInfo)rewritten.Last().operand).Name == (source == typeof(MatterAntimatterProjectileModifier)
                        ? "ExplodeCapturedPlayerProjectile" : "ExplodeLocalPlayerProjectile")
                    && ((MethodInfo)rewritten.Last().operand).GetParameters().Length == 8,
                    "source replacement did not preserve entry labels blocks and argument arity");
            }
        }
        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.fixture.player-explosion");
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"));
            MethodInfo installer = typeof(EtgMultiplayerPlugin).GetMethod("InstallPlayerExplosionDamageHooks", Hidden);
            if (installer != null) installer.Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
            RunCases();
            Console.WriteLine("PLAYER_EXPLOSION cases=" + cases + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
