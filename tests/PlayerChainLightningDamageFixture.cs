using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public partial struct Vector2
    {
        public static Vector2 operator *(float scale, Vector2 value) { return value * scale; }
    }
}

public partial class AIActor
{
    public bool IsNormalEnemy = true;
    private void OnEngaged()
    {
        engagedSetterCalls++;
        throw new InvalidOperationException("Native engagement setter side effects are outside this fixture.");
    }
}
public partial class PlayerController { public bool IsGhost; }
public partial class HealthHaver { public bool IsVulnerable { get { return vulnerable; } } }
public static partial class StaticReferenceManager
{
    public static readonly List<AIActor> AllEnemies = new List<AIActor>();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class FixtureAssertion : Exception { public FixtureAssertion(string message) : base(message) { } }
        private static int cases, failures, errors;
        private const string HarmonyId = "etgm.fixture.player-chain-lightning-damage";
        private static readonly BindingFlags Hidden = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private static readonly MethodInfo LinearDamage = AccessTools.Method(typeof(ChainLightningModifier), "ApplyLinearDamage");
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
            finally { FixtureScheduler.Clear(); Instance = null; }
        }
        private static void SeedEngaged(AIActor actor, bool value)
        { typeof(AIActor).GetField("m_hasBeenEngaged", Hidden).SetValue(actor, value); }
        private static void AddBody(GameActor actor)
        {
            actor.healthHaver = actor.gameObject.AddComponent<HealthHaver>();
            actor.specRigidbody = actor.gameObject.AddComponent<SpeculativeRigidbody>();
            actor.specRigidbody.gameActor = actor;
            actor.specRigidbody.UnitCenter = new Vector2(2, 0);
            actor.specRigidbody.HitboxPixelCollider = new PixelCollider {
                UnitBottomLeft = new Vector2(1, -1), UnitDimensions = new Vector2(2, 2)
            };
            actor.healthHaver.gameActor = actor;
            actor.healthHaver.aiActor = actor as AIActor;
            actor.healthHaver.specRigidbody = actor.specRigidbody;
            actor.healthHaver.bodies.Add(actor.specRigidbody);
            actor.sprite = actor.gameObject.AddComponent<tk2dBaseSprite>();
            actor.transform.position = new Vector3(2, 0, 0);
        }
        private static Pair Setup(bool nativeEngaged = false, bool replicaEngaged = true)
        {
            FixtureScheduler.Clear(); Time.unscaledTime = 0;
            StaticReferenceManager.AllEnemies.Clear(); StaticReferenceManager.AllHealthHavers.Clear();
            Exploder.OnExplosionTriggered = null; ExplosionManager.Instance = new ExplosionManager();
            Pair pair = new Pair();
            pair.player = new GameObject().AddComponent<PlayerController>(); AddBody(pair.player);
            pair.player.CurrentGun = new Gun();
            GameManager.Instance = new GameManager { PrimaryPlayer = pair.player };
            pair.client = new EtgMultiplayerPlugin { IsClient = true };
            pair.host = new EtgMultiplayerPlugin { hosting = true, mySlot = 0 };
            AIActor replica = new GameObject().AddComponent<AIActor>(); AddBody(replica); SeedEngaged(replica, nativeEngaged);
            AIActor authority = new GameObject().AddComponent<AIActor>(); AddBody(authority); SeedEngaged(authority, true);
            pair.replica = new EnemyState { actor = replica, floor = 2 };
            pair.replica.replica = replica.gameObject.AddComponent<NetworkEnemyReplica>();
            pair.replica.replica.engaged = replicaEngaged;
            pair.authority = new EnemyState { actor = authority, floor = 2 };
            pair.client.enemyStates.Add(1, pair.replica); pair.host.enemyStates.Add(1, pair.authority);
            StaticReferenceManager.AllEnemies.Add(replica);
            StaticReferenceManager.AllHealthHavers.Add(replica.healthHaver);
            Instance = pair.client;
            return pair;
        }
        private static ChainLightningModifier Modifier(Pair pair)
        {
            GameObject root = new GameObject();
            Projectile projectile = root.AddComponent<Projectile>(); projectile.Owner = pair.player;
            ChainLightningModifier modifier = root.AddComponent<ChainLightningModifier>();
            modifier.attachedProjectile = projectile;
            modifier.damagePerHit = 12; modifier.damageCooldown = 1; modifier.damageTypes = CoreDamageTypes.Fire;
            return modifier;
        }
        private static bool Move(ChainLightningModifier modifier)
        { return Move(modifier, Vector2.zero, new Vector2(4, 0)); }
        private static bool Move(ChainLightningModifier modifier, Vector2 start, Vector2 end)
        { return (bool)LinearDamage.Invoke(modifier, new object[] { start, end }); }
        private static byte[] RawHit(byte flags, uint sequence = 1)
        {
            byte[] packet = new byte[32];
            Buffer.BlockCopy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = 0x20; packet[5] = 1; packet[6] = flags;
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)1), 0, packet, 8, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(ushort.MaxValue), 0, packet, 10, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(sequence), 0, packet, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(12f), 0, packet, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((int)CoreDamageTypes.Fire), 0, packet, 28, 4);
            return packet;
        }
        private static void Deliver(Pair pair, byte[] packet, bool deferred)
        {
            Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            if (deferred)
            {
                Require(pair.host.acks.Count == 0 && pair.host.deferredHostHitCount == 1,
                    "valid request was not deferred without an early ACK");
                pair.host.DrainDeferredHostHits(1);
            }
            Instance = pair.client;
        }
        private static void CheckAck(Pair pair, byte[] packet, float applied, float remaining)
        {
            Require(pair.host.acks.Count == 1, "host did not emit one ACK");
            byte[] ack = pair.host.acks[0];
            Require(ack[4] == 0x21 && BitConverter.ToUInt16(ack, 20) == 1
                && BitConverter.ToUInt32(ack, 8) == BitConverter.ToUInt32(packet, 12)
                && Near(BitConverter.ToSingle(ack, 12), applied) && Near(BitConverter.ToSingle(ack, 16), remaining),
                "ACK did not retain sequence entity and actual modeled health delta");
            pair.client.ReceiveFixtureAck(ack);
            Require(pair.client.pendingEnemyHits.Count == 0, "actual ACK dispatch did not release pending request");
        }
        private static void CheckChainPacket(Pair pair)
        {
            byte[] packet = pair.client.sent[0];
            Require(packet.Length == 32 && BitConverter.ToUInt32(packet, 0) == Magic
                && packet[4] == 0x20 && packet[5] == 1 && packet[6] == 8 && packet[7] == 0
                && BitConverter.ToUInt16(packet, 8) == 1 && BitConverter.ToUInt16(packet, 10) == ushort.MaxValue
                && BitConverter.ToUInt32(packet, 12) > 0 && Near(BitConverter.ToSingle(packet, 16), 12)
                && Near(BitConverter.ToSingle(packet, 20), 0) && Near(BitConverter.ToSingle(packet, 24), 0)
                && BitConverter.ToInt32(packet, 28) == (int)CoreDamageTypes.Fire,
                "chain arguments did not reach the 32B flag8 request");
            PendingEnemyHit pending = pair.client.pendingEnemyHits[BitConverter.ToUInt32(packet, 12)];
            Require(pending.epoch == pair.client.sessionEpoch && pending.floor == pair.client.myFloor
                && pending.gunId == 19 && Near(pending.nextSend, .15f) && Near(pending.expires, 4),
                "chain request lost existing pending metadata");
            Require(pair.replica.actor.healthHaver.calls == 0, "client replica took authoritative health damage");
        }
        private static void LocalChain(bool deferred)
        {
            Pair pair = Setup();
            bool moved = Move(Modifier(pair));
            Require(moved && pair.client.sent.Count == 1, "local engaged chain did not queue its native intersection");
            CheckChainPacket(pair);
            pair.authority.actor.IsGone = true; pair.authority.actor.specRigidbody.enabled = false;
            pair.authority.actor.specRigidbody.CollideWithOthers = false;
            Deliver(pair, pair.client.sent[0], deferred);
            HealthHaver health = pair.authority.actor.healthHaver;
            Require(health.calls == 1 && health.lastSource == "Chain Lightning" && Near(health.lastDamage, 12)
                && health.lastDirection == Vector2.zero && health.lastTypes == CoreDamageTypes.Fire
                && health.lastCategory == DamageCategory.Normal && !health.lastFrames && !health.lastCaps
                && health.lastCollider == null, "host changed chain source eligibility or native arguments");
            CheckAck(pair, pair.client.sent[0], 12, 88);
        }
        private static void HostChain(bool deferred)
        {
            Pair pair = Setup(true); byte[] packet = RawHit(8);
            Deliver(pair, packet, deferred);
            Require(pair.authority.actor.healthHaver.lastSource == "Chain Lightning",
                "host flag8 did not retain Chain Lightning source");
            CheckAck(pair, packet, 12, 88);
        }
        private static void CheckInstaller()
        {
            Patches installed = Harmony.GetPatchInfo(LinearDamage);
            Require(installed != null && installed.Transpilers.Any(patch => patch.owner == HarmonyId
                && patch.PatchMethod.Name == "PlayerChainLightningDamageTranspiler"),
                "chain installer did not patch ApplyLinearDamage");
            MethodInfo transpiler = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerChainLightningDamageTranspiler");
            MethodInfo engaged = AccessTools.PropertyGetter(typeof(AIActor), "HasBeenEngaged");
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage");
            ILGenerator nativeGenerator;
            List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(LinearDamage, out nativeGenerator);
            Require(original.Count(instruction => instruction.Calls(engaged)) == 1
                && original.Count(instruction => instruction.Calls(damage)) == 2,
                "native method did not contain both damage branches and the engagement getter");
            List<CodeInstruction> rewritten = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { original })).ToList();
            int output = 0; bool enemyBranch = true;
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand,
                    AccessTools.Field(typeof(ChainLightningModifier), "DamagesPlayers"))) enemyBranch = false;
                if (enemyBranch && (instruction.Calls(engaged) || instruction.Calls(damage)))
                {
                    string name = instruction.Calls(engaged) ? "PlayerChainLightningEnemyEngaged" : "ApplyPlayerChainLightningDamage";
                    Require(rewritten[output].opcode == OpCodes.Ldarg_0
                        && rewritten[output].labels.SequenceEqual(instruction.labels)
                        && rewritten[output].blocks.SequenceEqual(instruction.blocks)
                        && rewritten[output + 1].opcode == OpCodes.Call
                        && Equals(rewritten[output + 1].operand, AccessTools.Method(typeof(EtgMultiplayerPlugin), name)),
                        "enemy replacement lost its modifier stack argument labels or blocks");
                    output += 2;
                }
                else
                {
                    Require(ReferenceEquals(rewritten[output], instruction), "transpiler changed a non-enemy instruction");
                    output++;
                }
            }
            Require(output == rewritten.Count && rewritten.Count(instruction => instruction.Calls(damage)) == 1,
                "transpiler replaced the player damage call or added unrelated instructions");
            ILGenerator generator = new DynamicMethod("fixtureLabels", typeof(void), Type.EmptyTypes).GetILGenerator();
            foreach (MethodInfo target in new[] { engaged, damage })
            {
                CodeInstruction call = new CodeInstruction(OpCodes.Callvirt, target);
                Label label = generator.DefineLabel(); call.labels.Add(label);
                call.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                List<CodeInstruction> synthetic = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { new[] { call } })).ToList();
                Require(synthetic.Count == 2 && synthetic[0].labels.Contains(label) && synthetic[0].blocks.Count == 1
                    && synthetic[1].labels.Count == 0 && synthetic[1].blocks.Count == 0
                    && ((MethodInfo)synthetic[1].operand).GetParameters().Length == target.GetParameters().Length + 2,
                    "replacement changed labeled entry or instance plus modifier arity");
            }
        }
        private static void RunCases()
        {
            Case("installer-enemy-only-il", CheckInstaller);
            Case("local-engaged-inline-ack", delegate { LocalChain(false); });
            Case("local-engaged-deferred-ack", delegate { LocalChain(true); });
            Case("replica-false-native-true", delegate {
                Pair pair = Setup(true, false);
                Require(!Move(Modifier(pair)) && FixtureScheduler.Count == 0 && pair.client.sent.Count == 0,
                    "replica false engagement did not suppress native intersection and cooldown");
            });
            Case("replica-parent-engaged", delegate {
                Pair pair = Setup();
                UnityEngine.Object.Destroy(pair.replica.replica);
                GameObject parent = new GameObject(); parent.AddComponent<NetworkEnemyReplica>().engaged = true;
                pair.replica.actor.transform.parent = parent.transform;
                Require(Move(Modifier(pair)) && pair.client.sent.Count == 1,
                    "ancestor replica engagement did not enable native chain intersection");
            });
            Case("native-line-aabb-geometry", delegate {
                Pair pair = Setup(true); Instance = null;
                Vector2[,] segments = {
                    { new Vector2(0, 3), new Vector2(4, 3) },
                    { new Vector2(1.5f, 0), new Vector2(2.5f, 0) },
                    { Vector2.zero, new Vector2(4, 0) },
                    { new Vector2(4, 0), Vector2.zero },
                    { new Vector2(0, 1), new Vector2(4, 1) },
                    { Vector2.zero, new Vector2(1, 0) }
                };
                for (int index = 0; index < segments.GetLength(0); index++)
                    Require(Move(Modifier(pair), segments[index, 0], segments[index, 1]) == (index >= 2),
                        "native edge intersection changed for miss contained crossing reversed tangent or endpoint segment");
                Require(pair.replica.actor.healthHaver.calls == 4 && FixtureScheduler.Count == 4,
                    "native geometry did not control damage and cooldown");
            });
            Case("native-enemy-selection", delegate {
                for (int variant = 0; variant < 5; variant++)
                {
                    Pair pair = Setup(true); Instance = null; ChainLightningModifier modifier = Modifier(pair);
                    if (variant == 0) modifier.DamagesEnemies = false;
                    if (variant == 1) SeedEngaged(pair.replica.actor, false);
                    if (variant == 2) pair.replica.actor.IsNormalEnemy = false;
                    if (variant == 3) pair.replica.actor.specRigidbody = null;
                    if (variant == 4) UnityEngine.Object.Destroy(pair.replica.actor);
                    Require(!Move(modifier) && pair.replica.actor.healthHaver.calls == 0 && FixtureScheduler.Count == 0,
                        "native enemy selection predicate changed");
                }
            });
            Case("native-cooldown-repeat", delegate {
                Pair pair = Setup(true); Instance = null; ChainLightningModifier modifier = Modifier(pair);
                Require(Move(modifier) && !Move(modifier), "native first hit did not start per-target cooldown");
                FixtureScheduler.Step(.75f);
                Require(!Move(modifier) && pair.replica.actor.healthHaver.calls == 1, "native cooldown expired early");
                FixtureScheduler.Step(.25f);
                Require(Move(modifier) && pair.replica.actor.healthHaver.calls == 2, "native cooldown did not release at its duration");
                Require(Move(Modifier(pair)) && pair.replica.actor.healthHaver.calls == 3,
                    "native cooldown leaked across modifiers");
            });
            Case("client-cooldown-new-sequence", delegate {
                Pair pair = Setup(); ChainLightningModifier modifier = Modifier(pair);
                bool first = Move(modifier);
                Require(first && pair.client.sent.Count == 1, "client cooldown case did not queue first chain hit");
                Require(!Move(modifier) && pair.client.sent.Count == 1, "cooldown queued a repeat intersection");
                FixtureScheduler.Step(1);
                Require(Move(modifier) && pair.client.sent.Count == 2 && pair.client.pendingEnemyHits.Count == 2
                    && BitConverter.ToUInt32(pair.client.sent[1], 12) == BitConverter.ToUInt32(pair.client.sent[0], 12) + 1,
                    "cooldown expiry did not create a distinct pending sequence");
            });
            Case("host-native-control", delegate {
                foreach (bool engaged in new[] { false, true })
                {
                    Pair pair = Setup(engaged, !engaged); Instance = pair.host;
                    SeedEngaged(pair.authority.actor, engaged);
                    pair.authority.actor.gameObject.AddComponent<NetworkEnemyReplica>().engaged = !engaged;
                    StaticReferenceManager.AllEnemies.Clear(); StaticReferenceManager.AllEnemies.Add(pair.authority.actor);
                    Require(Move(Modifier(pair)) == engaged && pair.authority.actor.healthHaver.calls == (engaged ? 1 : 0)
                        && pair.host.sent.Count == 0 && pair.authority.actor.engagedSetterCalls == 0,
                        "host used replica engagement or forwarded local chain damage");
                }
            });
            Case("offline-native-control", delegate {
                Pair pair = Setup(true, false); pair.client.IsClient = false; pair.client.sessionStarted = false;
                Require(Move(Modifier(pair)) && pair.replica.actor.healthHaver.calls == 1 && pair.client.sent.Count == 0,
                    "offline native chain damage changed");
            });
            Case("foreign-null-nonplayer-owner", delegate {
                for (int variant = 0; variant < 3; variant++)
                    foreach (bool engaged in new[] { false, true })
                    {
                        Pair pair = Setup(engaged, !engaged); ChainLightningModifier modifier = Modifier(pair);
                        modifier.attachedProjectile.Owner = variant == 0 ? (GameActor)new PlayerController()
                            : variant == 1 ? null : new AIActor();
                        Require(Move(modifier) == engaged && pair.client.sent.Count == 0
                            && pair.replica.actor.healthHaver.calls == 0,
                            "foreign null or nonplayer owner acquired local chain authority");
                    }
            });
            Case("no-plugin-session-marker-fallback", delegate {
                Pair pair = Setup(true, false); Instance = null;
                Require(Move(Modifier(pair)) && pair.replica.actor.healthHaver.calls == 1, "no-plugin native damage changed");
                pair = Setup(true, false); pair.client.sessionStarted = false;
                Require(Move(Modifier(pair)) && pair.client.sent.Count == 0 && pair.replica.actor.healthHaver.calls == 0,
                    "inactive client session queued or applied replica damage");
                foreach (bool engaged in new[] { false, true })
                {
                    pair = Setup(engaged, !engaged); UnityEngine.Object.Destroy(pair.replica.replica);
                    Require(Move(Modifier(pair)) == engaged && FixtureScheduler.Count == (engaged ? 1 : 0),
                        "missing marker did not retain native engagement");
                    pair = Setup(engaged, !engaged); ChainLightningModifier modifier = Modifier(pair);
                    modifier.attachedProjectile = null;
                    Require(Move(modifier) == engaged && pair.client.sent.Count == 0,
                        "missing projectile used replica engagement or acquired local authority");
                }
            });
            Case("player-only-branch", delegate {
                for (int variant = 0; variant < 5; variant++)
                {
                    Pair pair = Setup(); ChainLightningModifier modifier = Modifier(pair);
                    modifier.DamagesEnemies = false; modifier.DamagesPlayers = true;
                    if (variant == 1) pair.player.IsGhost = true;
                    if (variant == 2) pair.player.healthHaver.IsDead = true;
                    if (variant == 3) pair.player.healthHaver.vulnerable = false;
                    if (variant == 4) pair.player.specRigidbody.HitboxPixelCollider.UnitBottomLeft = new Vector2(1, 5);
                    Require(Move(modifier) == (variant == 0) && pair.client.sent.Count == 0 && FixtureScheduler.Count == 0,
                        "player branch queued an enemy request or changed native selection");
                    if (variant == 0)
                    {
                        Require(Move(modifier) && pair.player.healthHaver.calls == 2
                            && Near(pair.player.healthHaver.lastDamage, .5f)
                            && pair.player.healthHaver.lastSource == modifier.projectile.OwnerName
                            && pair.player.healthHaver.lastTypes == CoreDamageTypes.Fire,
                            "player branch changed source damage or acquired enemy cooldown");
                    }
                }
            });
            Case("mixed-enemy-player-branches", delegate {
                Pair pair = Setup(true); ChainLightningModifier modifier = Modifier(pair); modifier.DamagesPlayers = true;
                bool moved = Move(modifier);
                Require(pair.player.healthHaver.calls == 1 && Near(pair.player.healthHaver.lastDamage, .5f),
                    "mixed native method did not execute player branch");
                Require(moved && pair.client.sent.Count == 1 && pair.client.sent[0][6] == 8,
                    "mixed native method did not forward only enemy branch as flag8");
            });
            Case("ordinary-inline-deferred-regression", delegate {
                foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(true); pair.replica.actor.healthHaver.IsBoss = true;
                    PixelCollider collider = new PixelCollider();
                    pair.replica.actor.specRigidbody.PixelColliders.Add(collider); pair.authority.actor.specRigidbody.PixelColliders.Add(collider);
                    pair.replica.actor.healthHaver.ApplyDamage(7, new Vector2(3, 4), "primaryplayer", CoreDamageTypes.Ice,
                        DamageCategory.Unstoppable, true, collider, true);
                    Require(pair.client.sent.Count == 1 && pair.client.sent[0][6] == 3
                        && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 21), "ordinary Boss flags or multiplier changed");
                    Deliver(pair, pair.client.sent[0], deferred); CheckAck(pair, pair.client.sent[0], 21, 79);
                    HealthHaver health = pair.authority.actor.healthHaver;
                    Require(health.lastSource == "etgm-player-1" && health.lastCollider == collider
                        && health.lastDirection == new Vector2(3, 4) && health.lastTypes == CoreDamageTypes.Ice
                        && health.lastCategory == DamageCategory.Unstoppable && health.lastFrames && health.lastCaps,
                        "ordinary host arguments changed");
                    pair = Setup(true); pair.authority.actor.IsGone = true;
                    Deliver(pair, RawHit(0), false);
                    Require(pair.authority.actor.healthHaver.calls == 0, "ordinary request bypassed Gone gate");
                }
            });
            Case("explosion-flag4-regression", delegate {
                foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(); pair.replica.actor.healthHaver.IsBoss = true;
                    GameObject root = new GameObject(); Projectile projectile = root.AddComponent<Projectile>(); projectile.Owner = pair.player;
                    projectile.specRigidbody = root.AddComponent<SpeculativeRigidbody>();
                    ExplosiveModifier modifier = root.AddComponent<ExplosiveModifier>();
                    modifier.attachedProjectile = projectile; modifier.specRigidbody = projectile.specRigidbody;
                    modifier.explosionData = new ExplosionData(); modifier.Explode(Vector2.up);
                    for (int step = 0; step < 12 && FixtureScheduler.Count > 0; step++) FixtureScheduler.Step(.25f);
                    Require(FixtureScheduler.Count == 0 && pair.client.sent.Count == 1 && pair.client.sent[0][6] == 4
                        && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 12), "native explosion flag4 or Boss amount regressed");
                    pair.authority.actor.IsGone = true; pair.authority.actor.specRigidbody.enabled = false;
                    Deliver(pair, pair.client.sent[0], deferred); CheckAck(pair, pair.client.sent[0], 12, 88);
                    Require(pair.authority.actor.healthHaver.lastSource == "#EXPLOSION", "explosion source changed to chain or ordinary");
                }
            });
            Case("host-flag8-inline-source", delegate { HostChain(false); });
            Case("host-flag8-deferred-source", delegate { HostChain(true); });
            Case("host-chain-engagement-gates", delegate {
                Pair pair = Setup(true); SeedEngaged(pair.authority.actor, false);
                Deliver(pair, RawHit(8), false);
                Require(pair.authority.actor.healthHaver.calls == 0 && pair.host.acks.Count == 1
                    && Near(BitConverter.ToSingle(pair.host.acks[0], 12), 0), "host accepted unengaged flag8 request");
                foreach (bool deferred in new[] { false, true })
                {
                    pair = Setup(true); pair.authority.actor.IsGone = true;
                    pair.authority.actor.specRigidbody.enabled = false; pair.authority.actor.specRigidbody.CollideWithOthers = false;
                    Deliver(pair, RawHit(8), deferred);
                    Require(pair.authority.actor.healthHaver.calls == 1, "chain incorrectly acquired ordinary collider gates");
                }
            });
            Case("deferred-engagement-recheck", delegate {
                Pair pair = Setup(true); Instance = pair.host; pair.host.hostHitBudget = 0;
                pair.host.HandleEnemyHit(RawHit(8), new PeerHandle(), pair.connection);
                Require(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == 0, "flag8 request was not deferred");
                SeedEngaged(pair.authority.actor, false); pair.host.DrainDeferredHostHits(1);
                Require(pair.authority.actor.healthHaver.calls == 0 && pair.host.acks.Count == 1
                    && Near(BitConverter.ToSingle(pair.host.acks[0], 12), 0), "deferred flag8 ignored current engagement");
            });
            Case("duplicate-before-after-ack", delegate {
                Pair pair = Setup(true); Instance = pair.host; pair.host.hostHitBudget = 0; byte[] packet = RawHit(8);
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
                Require(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == 0,
                    "queued duplicate applied twice or produced an early zero ACK");
                pair.host.DrainDeferredHostHits(1);
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
                Require(pair.authority.actor.healthHaver.calls == 1 && pair.host.acks.Count == 2
                    && Near(BitConverter.ToSingle(pair.host.acks[0], 12), 12)
                    && Near(BitConverter.ToSingle(pair.host.acks[1], 12), 12)
                    && pair.host.deferredHostHitCount == 0, "applied duplicate lost cached ACK or repeated damage");
            });
            Case("boss-chain-no-extra-multiplier", delegate {
                Pair pair = Setup(true); pair.replica.actor.healthHaver.IsBoss = true; pair.authority.actor.healthHaver.IsBoss = true;
                Move(Modifier(pair));
                Require(pair.client.sent.Count == 1, "Boss chain did not reach the damage queue");
                CheckChainPacket(pair); Deliver(pair, pair.client.sent[0], false); CheckAck(pair, pair.client.sent[0], 12, 88);
                Require(pair.authority.actor.healthHaver.lastSource == "Chain Lightning", "Boss chain source became a player multiplier source");
            });
            Case("zero-ack-retains-native-result", delegate {
                Pair pair = Setup(true); ChainLightningModifier modifier = Modifier(pair); bool moved = Move(modifier);
                Require(moved && pair.client.sent.Count == 1, "zero-ACK case did not queue native chain hit");
                pair.authority.actor.healthHaver.vulnerable = false;
                Deliver(pair, pair.client.sent[0], false); CheckAck(pair, pair.client.sent[0], 0, 100);
                Require(moved && !Move(modifier) && FixtureScheduler.Count == 1
                    && pair.authority.actor.healthHaver.calls == 1,
                    "zero applied ACK rewrote native result or removed cooldown");
            });
        }
        public static int Main()
        {
            Harmony harmony = new Harmony(HarmonyId);
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"));
            new EtgMultiplayerPlugin().InstallPlayerExplosionDamageHooks(harmony);
            MethodInfo installer = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstallPlayerChainLightningDamageHooks");
            if (installer != null) installer.Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
            RunCases();
            Console.WriteLine("PLAYER_CHAIN_LIGHTNING cases=" + cases + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
