using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

// Baseline red counterexamples for the client half of projectile reflection.
//
// Scope of this file: prove, with the real product call path and nothing else,
// that a client-side reflection against a live host-authoritative world
// projection currently runs the native ReflectBullet body. It references only
// members that already exist, so the failure it reports is a product behaviour
// failure and not a compile failure.
//
// Deliberately NOT here yet: grant/Request round trips and any arbitration
// counters. Those need the real transport pair (see
// tests/ProjectileReflectionTransportTests.cs), which is the next step.
namespace EtgMultiplayer
{
    // #248 F13 (a2)：抽取的 InstallProjectileHooks 引用这两个游戏类型。放在 EtgMultiplayer 命名空间，
    // 避免与 -ReviewParentShapes 档（ProjectileReflectionParentShapeTests.cs 的全局 SpawnManager）重名。
    public static class SpawnManager
    {
        public static GameObject SpawnProjectile(GameObject prefab, Vector3 position, Quaternion rotation,
            bool ignoresPools) { return new GameObject(); }
        public static bool Despawn(GameObject obj) { return false; }
    }
    public sealed class ProjectileTrapController
    {
        public void TriggerTrap(SpeculativeRigidbody body) { }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static int clientChecks, clientFailures;

        // ------------------------------------------------------------------
        // #248 F13 (a2) 最小桩：产品 #246/#248 抽取成员（TickProjectileSync/TickRemoteProjectiles/
        // HandleProjectileSnapshot/DestroyRemoteProjectile/ClearProjectileState）引用而本编译单元不含的
        // 成员。只补名字/类型，编译通过即可，不复制产品逻辑；真实行为断言仍走抽取的产品成员。
        // 逐入口白名单见 build/lane-248-a1/impl-receipt-248-a1.md。
        private const int ProjectileHeaderSize = 16;
        private const int ProjectileSourceOffset = 12;
        private const int MaxProjectileSnapshotRecords = 22;
        // 符号引用（src/EtgMultiplayerProtocol.cs:557 WireProtocol.Revision），不硬编码 revision。
        private const byte ProtocolRevision = WireProtocol.Revision;

        private readonly Dictionary<uint, float> lateCreateProjectileIds = new Dictionary<uint, float>();
        private readonly Queue<uint> lateCreateProjectileOrder = new Queue<uint>();
        private readonly Dictionary<uint, byte> trapBulletKinds = new Dictionary<uint, byte>();
        private int trapModuleShotDepth, trapModuleShotFrame = -1;
        private readonly List<Projectile> trapModuleShotSpawns = new List<Projectile>();
        private readonly List<GameObject> trapModuleShotPrefabs = new List<GameObject>();
        private readonly List<uint> trapModuleShotHashes = new List<uint>();
        private long projectileTombstoneSkips, projectileCreateTombstoneSkips;
        private long projectileUnknownRemovals, projectileLateCreateAttempted;
        private long projectileLateCreateRecovered, projectileLateCreateExpired;
        private SourceOffsetEstimator projectileSourceOffset;
        private long projectileSnapshotShapeRejected;
        private long sourceClockNetGaps, sourceClockSourceStalls, sourceClockAnomalies;
        private long sourceClockRelocations, sourceClockExtrapFrames, sourceClockHoldFrames, sourceClockRecoverFrames;
        private int sourceClockTraceHead, sourceClockTraceCount;
        private float sourceClockDiagAt;
        private sealed class PreparedHideState { }
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles =
            new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> preparedProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, PreparedHideState> preparedHideStates =
            new Dictionary<uint, PreparedHideState>();
        private long birthGroupPrepareFailures, birthGroupLateCaptures;
        private static readonly bool birthGroupOff = false;
        private bool birthGroupScanCapture;
        private readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
        private static readonly bool legacyReplicaClock = false;
        private static readonly bool replicaStarveDiag = false;
        private static readonly bool replicaJumpCap = true;
        private static readonly bool visualOnlyReplicas = false;
        private float replicaPresentationTime = -1f;
        private int replicaStarveCoalesced;

        private uint SourceMillisNow() { return (uint)(Time.unscaledTime * 1000f); }
        // 夹具桩：产品 #248 在 RegisterHostProjectile 里把新弹收入出生批、由 LateUpdate flush；
        // 本入口不测出生组（由 policy 入口覆盖），这里走产品 ETGM_BIRTH_GROUP_OFF=1 的同一回退路径
        // （Productiles.cs:891-896），让夹具的 worldSnapshots 立即拿到该发的单条包。
        private void CaptureBirthGroupMember(NetworkProjectile state, uint captureMillis)
        {
            BroadcastProjectileChunk(new List<NetworkProjectile> { state }, 0, 1, captureMillis);
        }
        private void HandleBirthGroupSeal(byte[] packet) { }
        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total,
            int chunkIndex) { }
        private bool FlushBirthGroupBatch(bool fallback) { return true; }
        private void TickBirthGroups() { }
        private void BirthGroupDiagLog() { }
        private void ClearBirthGroupState() { }
        private void AdvanceReplicaPresentationClock() { }
        private void SourceClockDiagLog() { }
        private void ReplicaStarveObserve(int starved, float maxAge) { }
        private void SourceClockCountMode(byte mode) { }
        private void SourceClockTraceRecord(byte channel, int slot, uint id, uint sourceMillis, float receivedAt,
            float displayTime, byte mode, byte flags) { }
        private void PruneLateCreateProjectiles() { }
        private void RememberLateCreateProjectile(uint id) { }
        private void ClearPooledProjectileState() { }
        private void RestoreReusedComponentState(Projectile projectile) { }
        private bool TryReturnProjectileToPool(Projectile projectile) { return false; }

        private static void ClientCase(string name, Action body)
        {
            clientChecks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception e) { clientFailures++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
        }

        // Materialises a host-authoritative world projection the same way the
        // world layer does: the id table and the object table must agree.
        private static NetworkProjectile ClientProject(EtgMultiplayerPlugin plugin, Projectile p, uint id)
        {
            NetworkProjectile state = new NetworkProjectile { id = id, projectile = p };
            plugin.remoteProjectileIds[p] = id;
            plugin.remoteProjectiles[id] = state;
            // The product's world layer records the projection's reflection identity
            // at this exact boundary -- the moment it writes the bidirectional
            // mapping (src/EtgMultiplayerProjectiles.cs, CreateRemoteProjectile).
            // Calling that same product entry is what the world layer itself does;
            // the fixture does not re-derive identity from the tables on its own.
            plugin.RememberClientReflectionProjection(p, id);
            return state;
        }

        // A client that has a real, host-supplied lease for this projection.
        // The lease is produced by the product codec (encoded, then read back),
        // never hand-assembled, and it is bound to the same route the delivery
        // channel uses so every product gate sees a congruent identity.
        private static ProjectileReflectionDeliveryRoute LeaseRoute(EtgMultiplayerPlugin plugin, uint id)
        {
            return new ProjectileReflectionDeliveryRoute(plugin.wireSessionId, plugin.CurrentBranchId(),
                plugin.EnsureLocalIncarnation(), (ushort)plugin.hostFloorCounter, Guid.NewGuid(),
                new ProjectileReflectionParticipant(1, plugin.EnsureLocalIncarnation(),
                    plugin.LocalOriginBinding()),
                new ProjectileReflectionParticipant(0, plugin.EnsureLocalIncarnation(),
                    plugin.LocalOriginBinding()));
        }

        private static ProjectileReflectionLeaseLookup LeaseClientProject(EtgMultiplayerPlugin plugin,
            NetworkProjectile state, ProjectileReflectionDeliveryRoute route)
        {
            ProjectileReflectionLease lease = new ProjectileReflectionLease(route.WireSession, route.Branch,
                route.AuthorityIncarnation, route.Floor, state.id, 1);
            ProjectileReflectionMessage reply = ProjectileReflectionMessageCodec.CreateLeaseReply(
                ProjectileReflectionMessageCodec.CreateLeaseQuery(state.id, 1).Lookup,
                ProjectileReflectionLeaseStatus.Available, lease, route.Local);
            byte[] encoded = ProjectileReflectionMessageCodec.Encode(reply);
            ProjectileReflectionMessage decoded;
            if (encoded == null || !ProjectileReflectionMessageCodec.TryRead(encoded, out decoded))
                throw new InvalidOperationException("The product codec did not round-trip the lease reply.");
            state.reflectionLease = decoded.Lookup;
            state.reflectionLeaseProjectile = state.projectile;
            return decoded.Lookup;
        }

        // Reaches the pending record the client send path keeps for a projection,
        // creating it the same way the send path does.
        private static ClientReflectionPending PendingFor(EtgMultiplayerPlugin plugin, Projectile p, uint id)
        {
            foreach (ClientReflectionPending pending in plugin.clientReflectionPending)
                if (ReferenceEquals(pending.projectile, p)) return pending;
            ClientReflectionPending created = new ClientReflectionPending { projectile = p, id = id };
            plugin.clientReflectionPending.Add(created);
            return created;
        }

        // Reads the product's own next-sequence value without consuming it. The
        // numbering is per projectile, because each host projection owns its own
        // authority object with its own stream and receiver.
        private static ulong NextClientReflectionSequence(EtgMultiplayerPlugin plugin, Projectile p, uint id)
        {
            return PendingFor(plugin, p, id).nextRequest;
        }

        // Consumes the product's own numbering, which is the value a real request
        // would carry.
        private static ulong IssueClientReflectionSequence(EtgMultiplayerPlugin plugin, Projectile p, uint id)
        {
            ClientReflectionPending pending = PendingFor(plugin, p, id);
            return ++pending.nextRequest;
        }

        // Drives the real caller prefix/finalizer pair the same way Harmony does,
        // so the scope under test is the product's own. The deferred entry the
        // product archives is the real parent method with its real arguments, so
        // the fixture hands it a resolvable one.
        private static void BeginClientReflectionCaller(EtgMultiplayerPlugin plugin, ref object scope)
        {
            MethodInfo prefix = typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionCallerPrefix",
                BindingFlags.Public | BindingFlags.Static);
            object[] arguments = new object[] { true, null, null,
                new object[] { null, null, null, null }, ParentEntryMethod() };
            prefix.Invoke(null, arguments);
            scope = arguments[1];
        }

        private static MethodBase ParentEntryMethod()
        {
            return typeof(PassiveReflectItem).GetMethod("OnPreCollision",
                BindingFlags.Public | BindingFlags.Instance);
        }

        private static bool PendingFor(EtgMultiplayerPlugin plugin, uint id,
            out ClientReflectionPending pending)
        {
            pending = null;
            foreach (ClientReflectionPending item in plugin.clientReflectionPending)
            {
                if (item.id == id) { pending = item; return true; }
            }
            return false;
        }

        // Reads a state block under the lease it was written for and re-encodes
        // it under another one, so a control can hand the authority a block that
        // is self-consistent but not bound to the lease it granted.
        private static string AdoptedHashes(HostProjectileReflection entry)
        {
            if (entry == null) return "none";
            string text = entry.adopted.Count + ":";
            for (int i = 0; i < entry.adopted.Count; i++)
                text += (i == 0 ? "" : ",") + entry.adopted[i].hash;
            return text;
        }

        private static byte[] ReflectionBlockUnder(byte[] state, ProjectileReflectionLease readLease,
            ProjectileReflectionLease writeLease, float damage)
        {
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            if (!ProjectileReflectionStateCodec.TryRead(state, readLease, out observation, out agunim))
                throw new InvalidOperationException("The fixture could not read the state block.");
            observation.Damage = damage;
            return ProjectileReflectionStateCodec.Encode(writeLease, observation, agunim);
        }

        private static void EndClientReflectionCaller(EtgMultiplayerPlugin plugin, object scope)
        {
            MethodInfo finalizer = typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionCallerFinalizer",
                BindingFlags.Public | BindingFlags.Static);
            finalizer.Invoke(null, new object[] { null, scope, true });
        }

        private static bool ClientCallerIsDeferred(EtgMultiplayerPlugin plugin, object scope)
        {
            FieldInfo field = scope == null ? null : scope.GetType().GetField("clientDeferred",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return field != null && (bool)field.GetValue(scope);
        }

        // A client scope must never have attached a call to the host projection:
        // the absence of an execution permit is what keeps the native body from
        // running, and it is visible as an empty permit set.
        private static bool ClientCallerHoldsPermit(EtgMultiplayerPlugin plugin, object scope)
        {
            FieldInfo field = scope == null ? null : scope.GetType().GetField("calls",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return false;
            object set = field.GetValue(scope);
            PropertyInfo count = set == null ? null : set.GetType().GetProperty("Count");
            return count != null && (int)count.GetValue(set, null) != 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void RunClientAuthorityTests()
        {
            // -----------------------------------------------------------------
            // THE red case. A legitimate local reflection against a live,
            // lease-bearing host projection must not let the client run the
            // native body on that object.
            // -----------------------------------------------------------------
            ClientCase("client-legitimate-reflection-does-not-run-native-on-projection", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                NetworkProjectile state = ClientProject(plugin, p, 77);
                ProjectileReflectionDeliveryRoute route = LeaseRoute(plugin, 77);
                LeaseClientProject(plugin, state, route);
                Reflect(p, new PlayerController());
                Require(p.calls == 0,
                    "Client ran the native ReflectBullet body against a host-authoritative projection.");
            });

            // The object must not be rewritten locally either. A client that
            // mutates Owner/Shooter/speed/damage here is a second authority.
            ClientCase("client-reflection-does-not-rewrite-projection-locally", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                GameActor before = p.Owner;
                float dirX = p.Direction.x, dirY = p.Direction.y;
                float speed = p.Speed, damage = p.baseData.damage;
                NetworkProjectile state = ClientProject(plugin, p, 77);
                ProjectileReflectionDeliveryRoute route = LeaseRoute(plugin, 77);
                LeaseClientProject(plugin, state, route);
                Reflect(p, new PlayerController());
                Require(ReferenceEquals(p.Owner, before) && ReferenceEquals(p.Shooter, before.specRigidbody)
                    && p.Direction.x == dirX && p.Direction.y == dirY && p.Speed == speed
                    && p.baseData.damage == damage,
                    "Client rewrote the authoritative projection before the host answered.");
            });

            // -----------------------------------------------------------------
            // Negative control: a projection whose lease the world layer already
            // retired is not arbitrable. Leaving it to the native path would put
            // a retired host object back under local authority, so this must be
            // an explicit rejection instead.
            // -----------------------------------------------------------------
            ClientCase("client-retired-lease-is-rejected-not-silently-owned", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                NetworkProjectile state = ClientProject(plugin, p, 77);
                ProjectileReflectionDeliveryRoute route = LeaseRoute(plugin, 77);
                LeaseClientProject(plugin, state, route);
                state.reflectionLeaseRetired = true; state.reflectionLease = null;
                Reflect(p, new PlayerController());
                Require(p.calls == 0,
                    "A retired host projection was taken over by the local native path.");
            });

            // Same for an id the world layer has removed: the projection is gone
            // as a projection, so neither authority may run.
            ClientCase("client-world-removed-projection-is-rejected-not-silently-owned", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                NetworkProjectile state = ClientProject(plugin, p, 77);
                ProjectileReflectionDeliveryRoute route = LeaseRoute(plugin, 77);
                LeaseClientProject(plugin, state, route);
                plugin.removedProjectileIds.Add(77);
                Reflect(p, new PlayerController());
                Require(p.calls == 0,
                    "A world-removed projection was taken over by the local native path.");
            });

            // And a projection that never had a lease at all must not be grabbed
            // by the client just because it is present in the world table.
            ClientCase("client-projection-without-a-lease-is-not-arbitrated-locally", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                ClientProject(plugin, p, 77);
                Reflect(p, new PlayerController());
                Require(p.calls == 0,
                    "A projection with no host lease was arbitrated locally.");
            });

            // Arbitration is per object, not a blanket switch on the client role.
            // A local projectile that merely sits beside a host projection must
            // still run the whole native body and land on the native post-state.
            // The post-state is asserted on the projectile itself (owner, shooter,
            // direction, speed, damage) so this is a behaviour control and not a
            // counter check.
            ClientCase("a-local-projectile-beside-a-projection-keeps-its-whole-native-path", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile local = Shot();
                Projectile projection = Shot();
                NetworkProjectile state = ClientProject(plugin, projection, 77);
                LeaseClientProject(plugin, state, LeaseRoute(plugin, 77));
                PlayerController owner = new PlayerController();
                Reflect(local, owner);
                Require(local.calls == 1,
                    "A local projectile beside a host projection lost its native path."
                    + " calls=" + local.calls);
                Require(local.Owner != null && ReferenceEquals(local.Owner, owner),
                    "The local projectile's native body did not take the new owner.");
                Require(local.Direction.x == -1f && local.Direction.y == 0f && local.Speed == 25f,
                    "The local projectile did not land on the native post-state."
                    + " dir=" + local.Direction.x + "," + local.Direction.y
                    + " speed=" + local.Speed);
                Reflect(projection, owner);
                Require(projection.calls == 0,
                    "The projection beside the local projectile was arbitrated locally.");
                Require(projection.baseData.damage != local.baseData.damage
                    || projection.Direction.x != -1f,
                    "The projection picked up the local projectile's native post-state.");
            });

            // The same must hold with more than one local projectile in play: the
            // refusal that belongs to the projection must not spread to its
            // neighbours, and each neighbour keeps its own full native result.
            ClientCase("two-local-projectiles-keep-their-own-native-results", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile first = Shot();
                Projectile second = Shot();
                Projectile projection = Shot();
                NetworkProjectile state = ClientProject(plugin, projection, 77);
                LeaseClientProject(plugin, state, LeaseRoute(plugin, 77));
                PlayerController owner = new PlayerController();
                Reflect(first, owner);
                Reflect(second, owner);
                Require(first.calls == 1 && second.calls == 1,
                    "A local projectile lost its native path beside a host projection."
                    + " first=" + first.calls + " second=" + second.calls);
                Require(ReferenceEquals(first.Owner, owner) && ReferenceEquals(second.Owner, owner),
                    "A local projectile's native body did not take the new owner.");
                Require(first.Direction.x == -1f && second.Direction.x == -1f
                    && first.Speed == 25f && second.Speed == 25f,
                    "A local projectile did not land on the native post-state."
                    + " firstDir=" + first.Direction.x + " secondDir=" + second.Direction.x);
                Reflect(projection, owner);
                Require(projection.calls == 0 && first.calls == 1 && second.calls == 1,
                    "The projection's refusal spread to the local projectiles."
                    + " projection=" + projection.calls
                    + " first=" + first.calls + " second=" + second.calls);
            });

            // Every transport-level control below stands on this one: the lease
            // pair has to complete the real handshake and hand the client a real
            // host-supplied lease over the real delivery channel. If this pair
            // were a stub, every later arbitration assertion would be theatre.
            ClientCase("the-lease-pair-really-completes-its-handshake", delegate {
                LeasePair pair = new LeasePair();
                pair.Discover();
                Require(pair.World != null,
                    "The lease handshake never materialised the world projection.");
                Require(pair.World.reflectionLease != null,
                    "The real lease handshake left the projection without a lease.");
                Require(pair.Replica != null && !ReferenceEquals(pair.Replica, pair.original),
                    "The world replica was never materialised from the host snapshot.");
                Require(pair.Cached() != null,
                    "The client could not read the lease the host handed it.");
            });

            // A reflection that never happens must put nothing on the wire. Peek
            // walks the captured datagrams through the product's own envelope and
            // message readers, so a null here means the product really sent no
            // Request -- not that the fixture forgot to look.
            ClientCase("a-projection-with-no-reflection-puts-no-request-on-the-wire", delegate {
                LeasePair pair = new LeasePair();
                pair.Discover();
                Require(pair.Peek(false) == null,
                    "A Request appeared on the wire without any reflection having happened.");
                Require(pair.World != null && ReferenceEquals(pair.World.projectile, pair.Replica),
                    "The world layer's projection no longer matches its replica.");
                Require(pair.C.clientReflectionForwarded == 0,
                    "The client forwarded a reflection request without a reflection.");
            });

            // -----------------------------------------------------------------
            // A genuinely local projectile (never in the world tables) keeps the
            // verbatim native path. This is the control that stops the fix from
            // degenerating into "reject every client reflection".
            // -----------------------------------------------------------------
            ClientCase("client-owned-projectile-keeps-the-native-path", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                p.OnSpawned();
                Reflect(p, new PlayerController());
                Require(p.calls == 1 && p.spawnInitializations == 1,
                    "A genuinely local client projectile lost its native reflection.");
            });

            // Same control for the host and for a standalone native call.
            ClientCase("host-owned-projectile-keeps-the-native-path", delegate {
                EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                Reflect(p, new PlayerController());
                Require(p.calls == 1, "The host native path was affected.");
            });

            // -----------------------------------------------------------------
            // Two independent projectiles must both get delivery sequence 1.
            // Their requests share the client's participant stream, so numbering
            // them from one global counter would make the second projectile wait
            // for a sequence the stream never sent and the host would never admit
            // it. Each projectile owns its own numbering.
            // -----------------------------------------------------------------
            // Reaches the per-projectile numbering the client send path uses.
            // This fixture has no transport pair, so the request cannot actually
            // leave; what is checked here is that the numbering belongs to the
            // projectile, not to the client as a whole. The end-to-end proof that
            // two such requests are both admitted lives in the wire fixture.
            ClientCase("each-projection-owns-its-delivery-numbering", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile first = Shot(), second = Shot();
                ClientProject(plugin, first, 77);
                ClientProject(plugin, second, 78);
                ulong firstNext = NextClientReflectionSequence(plugin, first, 77);
                ulong secondNext = NextClientReflectionSequence(plugin, second, 78);
                Require(firstNext == 0 && secondNext == 0,
                    "A fresh projectile already carried delivery numbering.");
                Require(IssueClientReflectionSequence(plugin, first, 77) == 1
                    && IssueClientReflectionSequence(plugin, second, 78) == 1,
                    "Two projectiles shared one client-wide counter, so the second request starts at "
                    + "a sequence its stream never sends and the host never admits it.");
            });

            // -----------------------------------------------------------------
            // The parent caller must not keep an un-authorized side effect. A
            // client scope brackets the parent caller but hands out no execution
            // permit, so postprocessing that would have run against a locally
            // reflected projectile has to be known to be deferred instead.
            // -----------------------------------------------------------------
            ClientCase("client-parent-caller-holds-no-execution-permit", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                NetworkProjectile state = ClientProject(plugin, p, 77);
                ProjectileReflectionDeliveryRoute route = LeaseRoute(plugin, 77);
                LeaseClientProject(plugin, state, route);
                object scope = null;
                BeginClientReflectionCaller(plugin, ref scope);
                try
                {
                    Reflect(p, new PlayerController());
                    Require(!ClientCallerHoldsPermit(plugin, scope),
                        "The client scope handed out an execution permit for a host projection.");
                    Require(ClientCallerIsDeferred(plugin, scope),
                        "The client parent caller was not registered as deferred.");
                }
                finally { EndClientReflectionCaller(plugin, scope); }
            });

            // -----------------------------------------------------------------
            // THE parent-caller accounting case. This drives a parent entry whose
            // tail really does write the world: it gains ammo, plays a sound,
            // moves the rigidbody transform, reinitialises the body and skips
            // collision -- the same effects the shipped method's IL performs
            // after ReflectBullet. Before the host authorizes the reflection,
            // none of that may land on the host-authoritative projection.
            // -----------------------------------------------------------------
            ClientCase("client-parent-tail-writes-nothing-before-the-grant", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                NetworkProjectile state = ClientProject(plugin, p, 77);
                ProjectileReflectionDeliveryRoute route = LeaseRoute(plugin, 77);
                LeaseClientProject(plugin, state, route);
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                Vector3 positionBefore = p.transform.position;
                bool collisionBefore = p.collidesWithPlayer;
                long ammoBefore = probe.Ammo;
                object scope = null;
                try
                {
                    BeginClientReflectionCaller(plugin, ref scope);
                    ClientTailEntry.Run(p);
                }
                finally { EndClientReflectionCaller(plugin, scope); }
                Require(probe.Reached == 1,
                    "The parent entry never reached the reflection it is supposed to arbitrate.");
                Require(probe.Reflections == 0 && p.calls == 0,
                    "The parent entry ran a reflection before the host authorized it.");
                Require(probe.Ammo == ammoBefore,
                    "The parent tail gained ammo before the host authorized the reflection.");
                Require(probe.Sounds == 0,
                    "The parent tail played its reflection sound before the host authorized it.");
                Require(probe.Reinitializations == 0,
                    "The parent tail reinitialised the host projection's body before the grant.");
                Require(!probe.SkippedCollision,
                    "The parent tail skipped collision on the host projection before the grant.");
                Require(p.collidesWithPlayer == collisionBefore
                    && p.transform.position.x == positionBefore.x
                    && p.transform.position.y == positionBefore.y
                    && p.transform.position.z == positionBefore.z,
                    "The parent tail moved or rewrote the host projection before the grant.");
            });

            // The real end-to-end control. Nothing product-side is replaced: a
            // real transport pair drives the product's own outbound queue, its
            // own inbound dispatch, its own arbitration, its own Grant handling
            // and its own replay, and the entry under test is the real patched
            // method the game calls.
            ClientCase("client-parent-entry-earns-one-authorized-native-execution", delegate {
                LeasePair pair = new LeasePair();
                // The product installer already ran once for this fixture, so the
                // game methods carry exactly one copy of the product patches.
                // Both halves of the pair only need this instance's own inbound
                // wiring: re-running the installer here would put a second and
                // third gate on ReflectBullet, and the extra gates would refuse
                // the grant the first one had already spent.
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                Require(pair.C.inboundProjectileReflectionGrant != null
                    && pair.C.inboundProjectileReflectionAuthority != null
                    && pair.H.inboundProjectileReflectionAuthority != null,
                    "An instance has no product inbound reflection handler.");
                // Exactly one copy of the product prefix may sit on ReflectBullet.
                // Two copies would be two gates on one native call: the first
                // would consume the grant and let the body run, the second would
                // see the token already spent, refuse, and leave the entry with
                // nothing executed while its replay still reported success.
                MethodInfo bullet = AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet", new Type[] {
                    typeof(Projectile), typeof(bool), typeof(GameActor), typeof(float), typeof(float),
                    typeof(float), typeof(float) });
                Patches bulletPatches = Harmony.GetPatchInfo(bullet);
                int reflectionPrefixes = 0;
                if (bulletPatches != null)
                    foreach (Patch patch in bulletPatches.Prefixes)
                        if (patch.owner == ReflectionClientAuthorityTests.clientAuthorityHarmony.Id)
                            reflectionPrefixes++;
                Require(reflectionPrefixes == 1,
                    "ReflectBullet carries " + reflectionPrefixes + " copies of the product prefix.");
                // The host owns the lease and the client learns it through the
                // product's own lease discovery.
                pair.Discover();
                ProjectileReflectionLeaseLookup learned = pair.World.reflectionLease;
                Require(learned != null && learned.Status == ProjectileReflectionLeaseStatus.Available
                    && learned.Lease.IsValid,
                    "The client did not learn an available lease. status="
                    + (learned == null ? "none" : learned.Status.ToString())
                    + " retired=" + pair.World.reflectionLeaseRetired
                    + " floor=" + (learned == null ? 0 : (int)learned.Lease.Floor)
                    + " myFloor=" + pair.C.myFloor
                    + " session=" + (learned == null || learned.Lease.WireSession == pair.C.wireSessionId));
                Require(ReferenceEquals(pair.World.reflectionLeaseChannel, pair.CP.delivery),
                    "The client's learned lease is not bound to the live peer channel.");
                Require(pair.C.hostProjectileReflections.Count == 0,
                    "The fixture bound a client authority it must not have.");
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                Require(probe.Reached == 0 && probe.Reflections == 0 && pair.Replica.calls == 0,
                    "The client ran the entry before the host authorized it. forwarded=" + pair.C.clientReflectionForwarded + " rejected=" + pair.C.clientReflectionRejected + " calls=" + pair.Replica.calls);
                Require(probe.Ammo == 0 && probe.Sounds == 0 && probe.Reinitializations == 0
                    && !probe.SkippedCollision,
                    "The client ran the parent tail before the host authorized the reflection.");
                // The request leaves the client through the product queue, the
                // product's own host handler takes it, and the grant comes back
                // through the product's own client handler.
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                HostProjectileReflection pending = pair.H.hostProjectileReflections[pair.original];
                Require(pending.authority.Phase == ProjectileReflectionPhase.AwaitingApplication
                    && pending.authority.Holder.Equals(pair.CP.delivery.Route.Local),
                    "The host did not hand the lease to the client that asked for it. forwarded="
                    + pair.C.clientReflectionForwarded + " rejected=" + pair.C.clientReflectionRejected
                    + " hostInbox=" + pair.HP.delivery.InboxCount + " phase=" + pending.authority.Phase
                    + " pending=" + (pair.C.clientReflectionPending.Count == 0 ? "none" : "present"));
                Require(probe.Reflections == 0,
                    "The client executed before its own grant handler saw the grant.");
                pair.Tick(pair.C, 10.3f); pair.Pump();
                ClientReflectionPending settledPending;
                bool havePending = PendingFor(pair.C, pair.World.id, out settledPending);
                Require(probe.Reflections == 1 && pair.Replica.calls == 1,
                    "The granted replay did not run the native reflection exactly once. reflections="
                    + probe.Reflections + " calls=" + pair.Replica.calls + " reached=" + probe.Reached
                    + " applied=" + pair.C.clientReflectionApplied + " indeterminate="
                    + pair.C.clientReflectionIndeterminate + " rejected=" + pair.C.clientReflectionRejected
                    + " deferred=" + pair.C.clientReflectionPending.Count
                    + " granted=" + (havePending && settledPending.granted)
                    + " consumed=" + (havePending && settledPending.consumed)
                    + " endpointState=" + (havePending && settledPending.endpoint != null
                        ? settledPending.endpoint.ExecutionState.ToString() : "none")
                    + " replaying=" + (pair.C.clientReflectionReplaying != null)
                    + " clientInbox=" + pair.CP.delivery.InboxCount
                    + " hostOutbox=" + pair.HP.delivery.OutboxCount
                    + " hostInbox=" + pair.HP.delivery.InboxCount
                    + " clientOutbox=" + pair.CP.delivery.OutboxCount);
                // The engine skip is not part of this list on purpose: it belongs to
                // the contact, not to the replay, and the collision lifecycle case
                // is where it is checked.
                Require(probe.Ammo == 1 && probe.Sounds == 1 && probe.Reinitializations == 1,
                    "The granted replay did not run the parent entry's whole tail.");
                // One grant, one execution: the token is consumed, so a repeat
                // collision cannot ride the same authorization.
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                Require(probe.Reflections == 1 && pair.Replica.calls == 1 && probe.Ammo == 1,
                    "A second parent entry reused a grant that was already consumed.");
                // The client's applied result returns the lease to the host and
                // the authority is Stable again, so the projection stays usable.
                pair.Pump(); pair.Tick(pair.H, 10.3f); pair.Pump();
                HostProjectileReflection settled = pair.H.hostProjectileReflections[pair.original];
                Require(settled.authority.Phase == ProjectileReflectionPhase.Stable
                    && settled.authority.Holder.Equals(settled.local)
                    && settled.authority.CurrentLease.Version == 2,
                    "The host did not accept the client's applied result and close the handoff. phase="
                    + settled.authority.Phase + " holderIsHost="
                    + settled.authority.Holder.Equals(settled.local) + " version="
                    + settled.authority.CurrentLease.Version + " applied=" + pair.H.clientReflectionApplied
                    + " hostInbox=" + pair.HP.delivery.InboxCount
                    + " clientOutbox=" + pair.CP.delivery.OutboxCount
                    + " clientInbox=" + pair.CP.delivery.InboxCount);
            });

            // The grant carries the host's released state, and that block is the
            // pre-state of the authorized reflection. A local mirror can still
            // hold older values -- the host released damage 17 while the client's
            // replica still says 1 -- so the replayed parent call must read the
            // object the host authorized, never the stale one it happens to be
            // standing on.
            ClientCase("client-reflects-the-authorized-release-not-a-stale-replica", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                pair.Discover();
                // What the host releases.
                Projectile replicaAtStart = pair.Replica;
                pair.original.baseData.damage = 17f;
                pair.original.collidesWithPlayer = true;
                // What the client's mirror still believes.
                pair.Replica.baseData.damage = 1f;
                pair.Replica.collidesWithPlayer = false;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                Require(probe.Reached == 0 && probe.Reflections == 0,
                    "The client ran the entry before the host authorized it. forwarded=" + pair.C.clientReflectionForwarded + " rejected=" + pair.C.clientReflectionRejected);
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(probe.Reflections == 1 && pair.Replica.calls == 1,
                    "The granted replay did not run the native reflection. reflections="
                    + probe.Reflections + " calls=" + pair.Replica.calls + " rejected="
                    + pair.C.clientReflectionRejected + " indeterminate="
                    + pair.C.clientReflectionIndeterminate + " forwarded="
                    + pair.C.clientReflectionForwarded + " log=" + string.Join("|", pair.C.log.ToArray()));
                Require(probe.PreDamage == 17f,
                    "The authorized reflection read a stale replica: damage=" + probe.PreDamage
                    + " but the host released 17.");
                Require(probe.PrePlayerCollision,
                    "The authorized reflection read stale collision bits from the replica.");
            });

            // One lease, one owner. Once the client has executed and reported, it
            // hands the lease back: the host resumes its own simulation of the
            // very same lease, and two ends must never both claim to be
            // simulating one projectile.
            ClientCase("one-lease-is-owned-by-one-end-only", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                pair.Discover();
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump(); pair.Tick(pair.H, 10.3f); pair.Pump();
                ClientReflectionPending settledPending;
                Require(PendingFor(pair.C, pair.World.id, out settledPending)
                    && settledPending.endpoint != null,
                    "The client kept no endpoint for the reflection it executed.");
                HostProjectileReflection settled = pair.H.hostProjectileReflections[pair.original];
                Require(settled.endpoint.CanSimulate && settled.endpoint.ExecutionState == TxnState.Executed,
                    "The host did not take its own simulation back after the report. phase="
                    + settled.authority.Phase + " canSimulate=" + settled.endpoint.CanSimulate
                    + " state=" + settled.endpoint.ExecutionState);
                Require(!settledPending.endpoint.CanSimulate,
                    "Both ends claim to simulate the same granted lease. host="
                    + settled.endpoint.CanSimulate + " client=" + settledPending.endpoint.CanSimulate);
                Require(settledPending.endpoint.ExecutionState == TxnState.Executed,
                    "The client lost the record of the execution it performed. state="
                    + settledPending.endpoint.ExecutionState);
                Require(!settledPending.endpoint.HandBackAuthority(settledPending.grant),
                    "The same granted lease was handed back twice.");
            });

            // The report must survive a lost delivery: the authority is only
            // usable again once it holds the result, so the client keeps the exact
            // Applied message and re-sends it until the host answers with a final
            // result it can verify.
            ClientCase("a-lost-applied-report-is-resent-until-the-host-confirms", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                pair.Discover();
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                // The wire eats everything the client sends from here on.
                pair.blockClientSend = true;
                pair.Tick(pair.C, 10.3f); pair.Pump(); pair.Tick(pair.H, 10.3f); pair.Pump();
                ClientReflectionPending pending;
                Require(PendingFor(pair.C, pair.World.id, out pending) && pending.applied != null
                    && !pending.confirmed,
                    "The client dropped its report instead of keeping it.");
                Require(pair.H.hostProjectileReflections[pair.original].authority.Phase
                    == ProjectileReflectionPhase.AwaitingApplication,
                    "The host closed the handoff without ever holding the report.");
                long reportsBefore = pair.C.clientReflectionReported;
                pair.blockClientSend = false;
                pair.Tick(pair.C, 10.6f); pair.Pump(); pair.Tick(pair.H, 10.6f); pair.Pump();
                pair.Tick(pair.C, 10.9f); pair.Pump();
                Require(pair.C.clientReflectionReported > reportsBefore,
                    "The client never re-sent the report the wire ate. reported="
                    + pair.C.clientReflectionReported + " before=" + reportsBefore);
                Require(pending.confirmed && pending.applied == null,
                    "The re-sent report was never confirmed by a final result. confirmed="
                    + pending.confirmed + " applied=" + (pending.applied != null)
                    + " confirmedCount=" + pair.C.clientReflectionConfirmed
                    + " hostInbox=" + pair.HP.delivery.InboxCount
                    + " clientInbox=" + pair.CP.delivery.InboxCount);
                HostProjectileReflection settled = pair.H.hostProjectileReflections[pair.original];
                Require(settled.authority.Phase == ProjectileReflectionPhase.Stable
                    && settled.authority.Holder.Equals(settled.local)
                    && settled.authority.CurrentLease.Version == 2,
                    "The host did not close the handoff after the re-sent report. phase="
                    + settled.authority.Phase + " holderIsHost="
                    + settled.authority.Holder.Equals(settled.local) + " version="
                    + settled.authority.CurrentLease.Version);
            });

            // The grant carries the host's released state, and that whole block is
            // the pre-state of the authorized reflection. Proving the motion
            // alone is restored is not enough: the owner, the position, the
            // rotation, the damage and every collision bit the host released have
            // to be the ones the parent call reads.
            ClientCase("the-authorized-reflection-reads-the-whole-released-state", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                // The client knows the owning enemy through its own actor table,
                // exactly as it knows any other world actor.
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                Projectile replicaAtStart = pair.Replica;
                pair.original.baseData.damage = 17f;
                pair.original.collidesWithPlayer = true;
                pair.original.collidesWithEnemies = false;
                pair.original.collidesWithProjectiles = false;
                pair.original.IsBlackBullet = true;
                pair.original.transform.position = new Vector3(3f, 4f, 0f);
                pair.original.transform.eulerAngles = new Vector3(0f, 0f, 33f);
                pair.original.AdditionalScaleMultiplier = 2.5f;
                pair.Replica.baseData.damage = 1f;
                pair.Replica.collidesWithPlayer = false;
                pair.Replica.IsBlackBullet = false;
                pair.Replica.transform.position = new Vector3(-9f, -9f, 0f);
                pair.Replica.transform.eulerAngles = new Vector3(0f, 0f, 0f);
                pair.Replica.AdditionalScaleMultiplier = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(probe.Reflections == 1,
                    "The granted replay did not run. reflections=" + probe.Reflections);
                Require(probe.PreDamage == 17f,
                    "The authorized reflection read damage " + probe.PreDamage + " instead of the released 17.");
                Require(probe.PrePlayerCollision && !probe.PreEnemyCollision && !probe.PreProjectileCollision,
                    "The authorized reflection read stale collision bits. player=" + probe.PrePlayerCollision
                    + " enemy=" + probe.PreEnemyCollision + " projectile=" + probe.PreProjectileCollision);
                Require(probe.PreBlack, "The authorized reflection read a stale black-bullet bit.");
                Require(probe.PrePosition.x == 3f && probe.PrePosition.y == 4f,
                    "The authorized reflection read a stale position: "
                    + probe.PrePosition.x + "," + probe.PrePosition.y);
                Require(probe.PreAngle == 33f,
                    "The authorized reflection read a stale rotation: " + probe.PreAngle);
                Require(probe.PreAdditionalScale == 2.5f,
                    "The authorized reflection read a stale scale multiplier: " + probe.PreAdditionalScale);
                Require(ReferenceEquals(probe.PreOwner, mirrorOwner),
                    "The authorized reflection ran against a stale owner.");
            });

            // The host has to end up holding the very state the client reported.
            // The bug this closes: the client reflected from the released state
            // and produced a new one, while the host kept its old damage, its old
            // owner and its old collision bits, and confirmed that stale state
            // back to the client.
            ClientCase("the-host-adopts-the-whole-reflected-post-state", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                Projectile replicaAtStart = pair.Replica;
                pair.original.baseData.damage = 17f;
                pair.original.collidesWithPlayer = true;
                pair.Replica.baseData.damage = 1f;
                pair.Replica.collidesWithPlayer = false;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(probe.PreDamage == 17f && probe.Reflections == 1,
                    "The authorized reflection did not start from the released state.");
                ClientReflectionPending reported;
                Require(PendingFor(pair.C, pair.World.id, out reported) && reported.applied != null,
                    "The client produced no report to compare against.");
                uint reportedHash = reported.applied.ResultHash;
                float clientDamage = pair.Replica.baseData.damage;
                bool replicaPlayerAtCapture = pair.Replica.collidesWithPlayer;
                Require(clientDamage != 17f, "The fixture's reflection produced no new damage.");
                pair.Tick(pair.H, 10.3f); pair.Pump();
                bool replicaAfterHostTick = pair.Replica.collidesWithPlayer;
                pair.Tick(pair.C, 10.35f); pair.Pump();
                bool replicaAfterClientTick = pair.Replica.collidesWithPlayer;
                HostProjectileReflection settled = pair.H.hostProjectileReflections[pair.original];
                Require(settled.adopted.Count == 1,
                    "The host adopted " + settled.adopted.Count + " results for one reflection.");
                Require(pair.original.baseData.damage == clientDamage,
                    "The host kept damage " + pair.original.baseData.damage + " while the client reported "
                    + clientDamage + ".");
                Require(pair.original.collidesWithPlayer == pair.Replica.collidesWithPlayer
                    && pair.original.collidesWithEnemies == pair.Replica.collidesWithEnemies
                    && pair.original.collidesWithProjectiles == pair.Replica.collidesWithProjectiles,
                    "The host kept stale collision bits. host=" + pair.original.collidesWithPlayer + "/"
                    + pair.original.collidesWithEnemies + "/" + pair.original.collidesWithProjectiles
                    + " replica=" + pair.Replica.collidesWithPlayer + "/" + pair.Replica.collidesWithEnemies
                    + "/" + pair.Replica.collidesWithProjectiles + " adopted=" + settled.adopted.Count
                    + " captured=" + settled.applied.hash + " reported=" + reportedHash
                    + " afterHostTick=" + replicaAfterHostTick + " afterClientTick=" + replicaAfterClientTick + " replicaState=" + (pair.World.reflection == null ? "none" : pair.World.reflection.Lease.Version.ToString()) + " seq=" + pair.World.sequence + " motionRestored=" + pair.World.reflectionMotionRestored + " sameReplica=" + ReferenceEquals(replicaAtStart, pair.Replica) + " restores=" + pair.C.clientReflectionRestores + " cApplied=" + pair.C.clientReflectionApplied + " fwd=" + pair.C.clientReflectionForwarded + " replicaAtCapture=" + replicaPlayerAtCapture + " sameObject="
                    + ReferenceEquals(pair.original, pair.Replica) + " playerNull=" + (pair.player == null));
                Require(pair.original.transform.position.x == pair.Replica.transform.position.x
                    && pair.original.transform.position.y == pair.Replica.transform.position.y,
                    "The host kept a stale position.");
                Require(pair.original.transform.eulerAngles.z == pair.Replica.transform.eulerAngles.z,
                    "The host kept a stale rotation.");
                Require(pair.original.AdditionalScaleMultiplier == pair.Replica.AdditionalScaleMultiplier,
                    "The host kept a stale scale multiplier.");
                Require(settled.adopted[0].hash == reportedHash && settled.applied.hash == reportedHash,
                    "The adopted state is not the state the client reported. adopted="
                    + settled.adopted[0].hash + " captured=" + settled.applied.hash
                    + " reported=" + reportedHash);
                // The identity the authority now publishes is the reflecting
                // player, not the enemy the projection was born with.
                Require(settled.adoptedOwner.Kind == ProjectileReflectionActorKind.Player
                    && settled.adoptedOwner.Player.Slot == 1,
                    "The authority kept the stale owner identity: " + settled.adoptedOwner.Kind);
                Require(reported.confirmed && pair.C.clientReflectionConfirmed == 1,
                    "The client never confirmed the result it asked for.");
            });

            // A report whose state block is not bound to the granted lease is not
            // a report about this execution, so the authority must refuse it
            // without touching its own object or closing the exchange.
            ClientCase("a-report-bound-to-another-lease-is-never-adopted", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.dropToHost = 1;
                pair.Tick(pair.C, 10.3f); pair.Pump();
                ClientReflectionPending pending;
                Require(PendingFor(pair.C, pair.World.id, out pending) && pending.applied != null
                    && pending.grant != null, "The client has no report to rebind.");
                float hostDamage = pair.original.baseData.damage;
                ProjectileReflectionMessage rebound = null;
                ReplicaIn(pair.C, delegate {
                    byte[] block = ReflectionBlockUnder(pending.applied.StateBytes, pending.grant.Lease,
                        pending.grant.Request.ExpectedLease, 999f);
                    rebound = ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Applied,
                        pending.grant.Request, pending.grant.PreviousHolder, pending.grant.ReleasedStateHash,
                        ProjectileReflectionObservationCodec.Hash(block), TxnState.Executed,
                        pending.invocation, block);
                });
                Require(rebound != null, "The fixture could not build a self-consistent rebound report.");
                ReplicaIn(pair.C, delegate { pair.C.QueueProjectileReflectionMessage(pair.CP.handle, rebound); });
                pair.Tick(pair.C, 10.35f); pair.Pump(); pair.Tick(pair.H, 10.35f); pair.Pump();
                HostProjectileReflection open = pair.H.hostProjectileReflections[pair.original];
                Require(open.authority.Phase == ProjectileReflectionPhase.AwaitingApplication,
                    "The host closed the handoff around a report bound to another lease. phase="
                    + open.authority.Phase);
                Require(pair.H.clientReflectionApplied == 0,
                    "The host counted a report bound to another lease as adopted.");
                Require(pair.original.baseData.damage == hostDamage,
                    "The host wrote a state it was never granted onto the authoritative object.");
                Require(pair.C.clientReflectionConfirmed == 0,
                    "The client confirmed a result for a report that was never adopted.");
            });

            // A result that is self-consistent but is not the result this client
            // reported must never confirm the outstanding request.
            ClientCase("a-result-that-is-not-the-reported-one-is-never-confirmed", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                // The grant is in and the client has already run the granted
                // reflection. Keep its report from reaching the authority, so the
                // only result on the wire is the one this control forges.
                pair.dropToHost = 1;
                pair.Tick(pair.C, 10.3f); pair.Pump();
                ClientReflectionPending pending;
                Require(PendingFor(pair.C, pair.World.id, out pending) && pending.applied != null
                    && !pending.confirmed && pending.grant != null,
                    "The client did not keep its unconfirmed report.");
                ProjectileReflectionMessage forged = null;
                ReplicaIn(pair.C, delegate {
                    byte[] block = ReflectionBlockUnder(pending.applied.StateBytes, pending.grant.Lease,
                        pending.grant.Lease, 999f);
                    forged = ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Result,
                        pending.grant.Request, pending.grant.PreviousHolder, pending.grant.ReleasedStateHash,
                        ProjectileReflectionObservationCodec.Hash(block), TxnState.Executed,
                        pending.invocation, block);
                });
                Require(forged != null, "The fixture could not build a self-consistent forged result.");
                ReplicaIn(pair.H, delegate { pair.H.QueueProjectileReflectionMessage(pair.HP.handle, forged); });
                pair.Tick(pair.H, 10.3f); pair.Pump(); pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(!pending.confirmed && pending.applied != null,
                    "The client confirmed a result that was not the one it reported. confirmed="
                    + pending.confirmed + " reported=" + pair.C.clientReflectionReported);
                Require(pair.C.clientReflectionConfirmed == 0,
                    "The client counted a result it never reported as its confirmation.");
                // The authority's own answer, once the report gets through, still
                // confirms the request: the check rejects the wrong result, not
                // every result.
                pair.dropToHost = 0;
                pair.Tick(pair.C, 10.7f); pair.Pump(); pair.Tick(pair.H, 10.7f); pair.Pump();
                pair.Tick(pair.H, 10.72f); pair.Pump();
                pair.Tick(pair.C, 10.75f); pair.Pump();
                Require(pending.confirmed && pair.C.clientReflectionConfirmed == 1,
                    "The client never confirmed the result it actually reported. confirmed="
                    + pending.confirmed + " count=" + pair.C.clientReflectionConfirmed
                    + " reported=" + pair.C.clientReflectionReported + " applied="
                    + (pending.applied != null) + " hostApplied=" + pair.H.clientReflectionApplied
                    + " hostPhase=" + pair.H.hostProjectileReflections[pair.original].authority.Phase
                    + " resultsSent=" + pair.H.hostReflectionResultsSent + " reason=" + pair.C.clientReflectionResultRejection + " confirmedCount=" + pair.C.clientReflectionConfirmed + " confirmedCount=" + pair.C.clientReflectionConfirmed + " reportedCount=" + pair.C.clientReflectionReported + " resultsSeen=" + pair.C.clientReflectionResultsSeen + " fwd=" + pair.C.clientReflectionForwarded + " rej=" + pair.C.clientReflectionRejected + " cApplied=" + pair.C.clientReflectionApplied + " hGrants=" + pair.H.hostReflectionGrantsSent + " adopted=" + AdoptedHashes(pair.H.hostProjectileReflections[pair.original]) + " hApplied=" + (pair.H.hostProjectileReflections[pair.original].applied == null ? 0u : pair.H.hostProjectileReflections[pair.original].applied.hash) + " trace=" + string.Join(",", pair.C.clientReflectionResultTrace.ToArray()));
            });

            // Two legitimate reflections in a row: the client learns the lease
            // each adoption creates and executes again, and the authority keeps
            // each execution against the request that produced it. The first
            // confirmation is lost on the wire, so the retry that follows the
            // second reflection is the sharp case: it has to be answered with the
            // first execution, never with the newest state the projection holds.
            ClientCase("two-reflections-keep-their-own-adopted-results", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.2f); pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                // The authority's confirmation is lost, but the whole second
                // reflection still happens inside the first report's retry window,
                // so nothing but the retry can answer the first request.
                pair.dropToClient = 1;
                pair.Tick(pair.C, 10.3f); pair.Pump(); pair.Tick(pair.H, 10.3f); pair.Pump();
                ClientReflectionPending first;
                Require(PendingFor(pair.C, pair.World.id, out first) && first.applied != null && !first.confirmed,
                    "The first report was not kept after its confirmation was lost.");
                uint firstHash = first.applied.ResultHash;
                HostProjectileReflection entry = pair.H.hostProjectileReflections[pair.original];
                Require(entry.adopted.Count == 1 && entry.adopted[0].hash == firstHash,
                    "The host did not adopt the first reflection. adopted=" + entry.adopted.Count);
                // The authority publishes the state it adopted, which is how the
                // client learns the lease that adoption created.
                pair.Stage(pair.Snapshot(pair.original));
                pair.Query(10.4f); pair.Reply(10.4f); pair.Tick(pair.C, 10.4f); pair.Pump();
                ProjectileReflectionLeaseLookup learned = pair.World.reflectionLease;
                Require(learned != null && learned.Status == ProjectileReflectionLeaseStatus.Available
                    && learned.Lease.Version == 2,
                    "The client did not learn the lease the first adoption created. status="
                    + (learned == null ? "none" : learned.Status.ToString()) + " version="
                    + (learned == null ? 0UL : learned.Lease.Version));
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.45f); pair.Pump(); pair.Tick(pair.H, 10.45f); pair.Pump();
                pair.Tick(pair.H, 10.47f); pair.Pump();
                pair.Tick(pair.C, 10.5f); pair.Pump();
                Require(probe.Reflections == 2 && pair.Replica.calls == 2,
                    "The second granted reflection did not run. reflections=" + probe.Reflections
                    + " calls=" + pair.Replica.calls + " forwarded=" + pair.C.clientReflectionForwarded
                    + " rejected=" + pair.C.clientReflectionRejected + " granted=" + first.granted
                    + " consumed=" + first.consumed + " requestOpen=" + (first.request != null)
                    + " applied=" + (first.applied != null) + " hostPhase=" + entry.authority.Phase
                    + " adopted=" + entry.adopted.Count + " hostApplied=" + pair.H.clientReflectionApplied
                    + " grantsSent=" + pair.H.hostReflectionGrantsSent
                    + " resultsSent=" + pair.H.hostReflectionResultsSent
                    + " leaseVersion=" + first.lease.Lease.Version + " grantReason=" + pair.C.clientReflectionGrantRejection + " grantDelivery=" + pair.C.clientReflectionGrantDelivery + " requestDelivery=" + pair.C.clientReflectionRequestDelivery + " grantLeaseV=" + pair.C.clientReflectionGrantLeaseVersion);
                pair.Tick(pair.H, 10.52f); pair.Pump();
                Require(entry.adopted.Count == 2, "The host kept " + entry.adopted.Count + " adopted results.");
                Require(entry.adopted[1].hash != firstHash,
                    "The two reflections produced the same post-state hash.");
                Require(entry.adopted[0].hash == firstHash,
                    "The first adopted result was overwritten by a later reflection.");
                // The retry of the first report, arriving after the second
                // reflection, is answered with the first execution.
                pair.Tick(pair.C, 10.6f); pair.Pump(); pair.Tick(pair.H, 10.6f); pair.Pump();
                pair.Tick(pair.C, 10.65f); pair.Pump();
                Require(first.confirmed && first.applied == null,
                    "The retried first report was never confirmed with its own execution. confirmed="
                    + first.confirmed + " reported=" + pair.C.clientReflectionReported
                    + " confirmedCount=" + pair.C.clientReflectionConfirmed
                    + " resultsSent=" + pair.H.hostReflectionResultsSent + " reason=" + pair.C.clientReflectionResultRejection + " confirmedCount=" + pair.C.clientReflectionConfirmed + " confirmedCount=" + pair.C.clientReflectionConfirmed + " reportedCount=" + pair.C.clientReflectionReported + " resultsSeen=" + pair.C.clientReflectionResultsSeen + " fwd=" + pair.C.clientReflectionForwarded + " rej=" + pair.C.clientReflectionRejected + " cApplied=" + pair.C.clientReflectionApplied + " hGrants=" + pair.H.hostReflectionGrantsSent + " adopted=" + AdoptedHashes(pair.H.hostProjectileReflections[pair.original]) + " hApplied=" + (pair.H.hostProjectileReflections[pair.original].applied == null ? 0u : pair.H.hostProjectileReflections[pair.original].applied.hash) + " trace=" + string.Join(",", pair.C.clientReflectionResultTrace.ToArray()));
                Require(pair.C.clientReflectionConfirmed == 2,
                    "The client confirmed " + pair.C.clientReflectionConfirmed + " of two reflections.");
            });

            // The authority may only resume a lease the very endpoint that
            // released it gave up, under the release it actually performed, and
            // the endpoint that executed it must give the ownership back exactly
            // once while keeping the record of what it ran.
            ClientCase("a-grant-is-only-resumed-by-the-end-that-released-it", delegate {
                ProjectileReflectionLease lease = new ProjectileReflectionLease(Guid.NewGuid(), Guid.NewGuid(),
                    Guid.NewGuid(), 3, 91, 1);
                ProjectileReflectionParticipant host = new ProjectileReflectionParticipant(0,
                    Guid.NewGuid(), 11);
                ProjectileReflectionParticipant client = new ProjectileReflectionParticipant(1,
                    Guid.NewGuid(), 22);
                ProjectileReflectionHandoff authority = new ProjectileReflectionHandoff(lease, host);
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(lease, client, 1, 1, 4242u);
                Require(authority.Receive(request, client, 1f, true).Outcome == ReceiveOutcome.AcceptedInOrder,
                    "The fixture request was not admitted.");
                ProjectileReflectionEndpoint releaser = new ProjectileReflectionEndpoint(lease, host, host);
                uint released;
                Require(releaser.TryRelease(request, delegate { return 4242u; }, out released) && released == 4242u,
                    "The holder could not release its own lease.");
                ProjectileReflectionGrant grant;
                Require(authority.ConfirmReleased(request, host, released, out grant) && grant != null,
                    "The authority did not confirm the release it authenticated.");
                ProjectileReflectionEndpoint granted = new ProjectileReflectionEndpoint(lease, host, client);
                Require(granted.Expect(request), "The granted endpoint refused its own request.");
                Require(granted.TryBeginExecution(grant), "The granted endpoint could not begin execution.");
                Require(granted.CompleteExecution(grant, 777u) == TxnState.Executed,
                    "The granted execution was not recorded.");
                Require(granted.HandBackAuthority(grant),
                    "The endpoint that executed refused to hand the lease back.");
                Require(!granted.HandBackAuthority(grant), "The same grant was handed back twice.");
                Require(!granted.CanSimulate && granted.ExecutionState == TxnState.Executed,
                    "The hand-back lost the executed record or kept the ownership. owns="
                    + granted.CanSimulate + " state=" + granted.ExecutionState);
                Require(!granted.TryBeginExecution(grant), "A handed-back grant could be executed again.");
                uint again;
                Require(!granted.TryRelease(request, delegate { return 4242u; }, out again),
                    "A handed-back endpoint released the same lease again.");
                Require(!granted.TryResumeAuthority(grant, 9u),
                    "The executing endpoint resumed a lease it had already given back.");
                Require(!releaser.TryResumeAuthority(grant, 0u), "A zero result hash resumed the lease.");
                ProjectileReflectionEndpoint other = new ProjectileReflectionEndpoint(lease, host, host);
                uint otherReleased;
                Require(other.TryRelease(request, delegate { return 1111u; }, out otherReleased),
                    "The second holder could not release.");
                Require(!other.TryResumeAuthority(grant, 5u),
                    "A grant issued for another release resumed this lease.");
                Require(releaser.TryResumeAuthority(grant, 777u) && releaser.CanSimulate,
                    "The endpoint that released could not resume the lease it gave up.");
            });

            // An entry that never touches a host projection keeps its exact
            // original semantics: the native body runs and the whole tail runs.
            ClientCase("client-local-entry-keeps-its-whole-original-path", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.hosting = false; plugin.IsClient = true; plugin.mySlot = 1; plugin.myFloor = 1;
                Projectile p = Shot();
                p.OnSpawned();
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.Run(p);
                Require(probe.Reached == 1 && probe.Reflections == 1 && p.calls == 1,
                    "A local projectile stopped running its native reflection.");
                Require(probe.Ammo == 1 && probe.Sounds == 1 && probe.Reinitializations == 1
                    && probe.SkippedCollision,
                    "A local projectile stopped running the parent entry's tail.");
                Require(plugin.clientReflectionPending.Count == 0 && plugin.nativeReflectionCaller == null,
                    "A local entry was recorded as waiting for a grant it never needs.");
            });
            // The two ends must end on the same numbers after an authorized
            // reflection, and exactly one end may hold the lease at a time. This
            // drives the whole chain twice with different requests: Request ->
            // Grant -> native parent entry -> Applied -> host adoption -> Result
            // -> confirmation, comparing the real post-state field by field.
            ClientCase("both-ends-end-on-the-same-post-state-after-two-reflections", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                // The host released 17. The client's stale projection still says 1.
                pair.original.baseData.damage = 17f;
                pair.original.collidesWithPlayer = true;
                pair.original.collidesWithEnemies = false;
                pair.original.collidesWithProjectiles = false;
                pair.Replica.baseData.damage = 1f;
                pair.Replica.collidesWithPlayer = false;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ReflectionClientAuthorityTests.damageMultiplier = 3f;
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.2f); pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                // The pre-state probe is written by every invocation, so it has to be
                // read after the authorized replay -- that is the run whose input the
                // host actually released. The aborted first pass read the stale 1.
                Require(probe.Reflections == 1 && pair.Replica.calls == 1,
                    "The first reflection did not run exactly once. reflections=" + probe.Reflections
                    + " calls=" + pair.Replica.calls);
                Require(probe.PreDamage == 17f,
                    "The authorized reflection did not start from the released damage. pre=" + probe.PreDamage);
                Require(Math.Abs(pair.Replica.baseData.damage - 51f) < 0.001f,
                    "The client did not reflect 17 with the published x3 modifier. damage=" + pair.Replica.baseData.damage);
                pair.Tick(pair.H, 10.3f); pair.Pump();
                pair.Tick(pair.H, 10.35f); pair.Pump();
                pair.Tick(pair.C, 10.4f); pair.Pump();
                HostProjectileReflection settled = pair.H.hostProjectileReflections[pair.original];
                Require(settled != null && settled.adopted.Count == 1,
                    "The host did not adopt the first reflection. adopted=" + (settled == null ? -1 : settled.adopted.Count));
                Require(Math.Abs(pair.original.baseData.damage - 51f) < 0.001f,
                    "The host did not end on the reflected damage. host=" + pair.original.baseData.damage
                    + " client=" + pair.Replica.baseData.damage);
                Require(pair.original.collidesWithPlayer == pair.Replica.collidesWithPlayer
                    && pair.original.collidesWithEnemies == pair.Replica.collidesWithEnemies
                    && pair.original.collidesWithProjectiles == pair.Replica.collidesWithProjectiles,
                    "The two ends disagree on the collision bits. host=" + pair.original.collidesWithPlayer + "/"
                    + pair.original.collidesWithEnemies + "/" + pair.original.collidesWithProjectiles + " client="
                    + pair.Replica.collidesWithPlayer + "/" + pair.Replica.collidesWithEnemies + "/"
                    + pair.Replica.collidesWithProjectiles);
                Require(pair.original.transform.position.x == pair.Replica.transform.position.x
                    && pair.original.transform.position.y == pair.Replica.transform.position.y,
                    "The two ends disagree on the position. host=" + pair.original.transform.position.x + ","
                    + pair.original.transform.position.y + " client=" + pair.Replica.transform.position.x + ","
                    + pair.Replica.transform.position.y);
                Require(pair.original.transform.eulerAngles.z == pair.Replica.transform.eulerAngles.z,
                    "The two ends disagree on the angle.");
                Require(pair.original.AdditionalScaleMultiplier == pair.Replica.AdditionalScaleMultiplier,
                    "The two ends disagree on the additional scale.");
                Require(settled.endpoint.CanSimulate, "The host lost the simulation after adopting.");
                ClientReflectionPending firstPending = null;
                Require(PendingFor(pair.C, pair.id, out firstPending) && firstPending != null,
                    "The client lost its pending entry.");
                Require(!firstPending.endpoint.CanSimulate,
                    "Both ends claim to simulate the same granted lease.");
                // The completion record is per invocation, not a shared slot: the record
                // that the shipped body really ran must be on the pending this very call
                // was authorized for. A global slot would have no reason to hold this.
                Require(firstPending.bodyCompleted,
                    "The authorized invocation never recorded that the shipped body ran.");
                Require(firstPending.consumed,
                    "The authorized invocation never consumed its grant token.");
                // A second, different request. The client first learns the lease the
                // adoption produced, then reflects again with another modifier.
                pair.Stage(pair.Snapshot(pair.original));
                pair.Query(10.5f); pair.Reply(10.5f); pair.Tick(pair.C, 10.5f); pair.Pump();
                ReflectionClientAuthorityTests.damageMultiplier = 2f;
                ReplicaIn(pair.C, delegate { ClientTailEntry.Run(pair.Replica); });
                pair.Tick(pair.C, 10.55f); pair.Pump();
                pair.Tick(pair.H, 10.55f); pair.Pump();
                pair.Tick(pair.C, 10.6f); pair.Pump();
                pair.Tick(pair.H, 10.6f); pair.Pump();
                pair.Tick(pair.H, 10.65f); pair.Pump();
                pair.Tick(pair.C, 10.7f); pair.Pump();
                Require(probe.Reflections == 2,
                    "The second reflection did not run. reflections=" + probe.Reflections
                    + " rejected=" + pair.C.clientReflectionRejected);
                Require(settled.adopted.Count == 2,
                    "The host did not keep both adopted results. adopted=" + settled.adopted.Count);
                Require(settled.adopted[0].hash != settled.adopted[1].hash,
                    "The two adopted results share one hash.");
                Require(Math.Abs(pair.original.baseData.damage - pair.Replica.baseData.damage) < 0.001f,
                    "The two ends disagree after the second reflection. host=" + pair.original.baseData.damage
                    + " client=" + pair.Replica.baseData.damage);
                Require(pair.original.collidesWithPlayer == pair.Replica.collidesWithPlayer
                    && pair.original.collidesWithEnemies == pair.Replica.collidesWithEnemies,
                    "The two ends disagree on the collision bits after the second reflection.");
            });

            // A real collision lifecycle around the real patched entry. The engine
            // arms, calls the entry, and only after it returns decides damage, so a
            // decision taken inside the entry cannot pass for one the engine made.
            ClientCase("a-deferred-contact-does-not-hurt-and-does-not-consume-the-next-one", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                // The contact that asks for the reflection, before any grant.
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                Require(lifecycle.Contacts == 1 && lifecycle.Damaged == 0,
                    "A deferred contact hurt the player. damaged=" + lifecycle.Damaged
                    + " skipped=" + lifecycle.Skipped);
                Require(lifecycle.LastSkipped,
                    "The deferred contact was not answered locally: the engine would apply its damage.");
                Require(probe.PreSideEffects == 0,
                    "The contact ran the entry body before the grant. pre=" + probe.PreSideEffects);
                // The grant arrives after the contact is over. The replay must not
                // re-arm the engine skip, or it would swallow the next collision.
                PhysicsEngine.SkipCollision = false;
                pair.Tick(pair.C, 10.2f); pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(probe.Reflections == 1 && pair.Replica.calls == 1,
                    "The authorized reflection did not run once. reflections=" + probe.Reflections
                    + " calls=" + pair.Replica.calls);
                Require(!PhysicsEngine.SkipCollision,
                    "The late replay re-armed the engine skip for a contact that was already over.");
                Require(probe.PreSideEffects == 1,
                    "The whole-method replay repeated the work the entry did before the reflection. pre="
                    + probe.PreSideEffects);
                // An unrelated later contact must still be able to deal damage.
                Projectile local = Shot();
                local.Owner = new AIActor();
                ReplicaIn(pair.C, delegate { lifecycle.Unrelated(local); });
                Require(lifecycle.Contacts == 2 && lifecycle.LastSkipped && lifecycle.Damaged == 0,
                    "The unrelated contact after the replay was not answered by its own entry run. contacts="
                    + lifecycle.Contacts + " damaged=" + lifecycle.Damaged + " skipped=" + lifecycle.Skipped);
            });
            // The shipped entry refuses to reflect when its condition is off and the
            // player is not inside an invulnerability frame: it returns before
            // ReflectBullet. A call like that must not send a request and must not
            // consume the contact.
            ClientCase("a-guarded-contact-sends-nothing-and-consumes-nothing", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = false;
                long forwardedBefore = pair.C.clientReflectionForwarded;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                Require(pair.C.clientReflectionForwarded == forwardedBefore,
                    "A guarded contact still sent a request. forwarded=" + pair.C.clientReflectionForwarded
                    + " before=" + forwardedBefore);
                Require(!lifecycle.LastSkipped,
                    "A guarded contact consumed the local hit for a call the game would have dropped.");
                Require(probe.PreSideEffects == 0 && probe.Reflections == 0,
                    "A guarded contact ran past the entry's guard. pre=" + probe.PreSideEffects
                    + " reflections=" + probe.Reflections);
                // The very same contact, now inside an invulnerability frame: the
                // shipped guard's other branch lets it through, so it defers and the
                // host gets to answer it. `condition` is the real enum whose only
                // named value is zero, so an invulnerability frame is the only
                // shipped way to open this guard -- it is not ours to invent another.
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                Require(pair.C.clientReflectionForwarded == forwardedBefore + 1,
                    "An unguarded contact did not send a request. forwarded=" + pair.C.clientReflectionForwarded);
                Require(lifecycle.LastSkipped, "An unguarded contact did not answer the local hit.");
            });

            // A contact accepted inside an invulnerability frame stays accepted even
            // when the animation state moves during the round trip, and the replay
            // never leaves the item's own guard rewritten.
            ClientCase("an-accepted-contact-survives-the-round-trip", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                long before = pair.C.clientReflectionForwarded;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                Require(pair.C.clientReflectionForwarded == before + 1 && lifecycle.LastSkipped,
                    "The contact accepted inside an invulnerability frame was not deferred. forwarded="
                    + pair.C.clientReflectionForwarded + " skipped=" + lifecycle.LastSkipped);
                // The animation state moves while the request is in flight.
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = false;
                pair.Tick(pair.C, 10.2f); pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(probe.Reflections == 1 && pair.Replica.calls == 1,
                    "The authorized entry was dropped when the animation state changed during the round trip."
                    + " reflections=" + probe.Reflections + " calls=" + pair.Replica.calls);
                Require(ClientTailEntry.item.condition == PassiveReflectItem.Condition.WhileDodgeRolling,
                    "The replay left the item's own guard rewritten.");
            });

            // Outside any authorized replay the adaptation must not answer for the
            // entry at all: the shipped guard's own reading decides, both ways.
            ClientCase("an-unauthorized-guard-query-keeps-the-native-answer", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                pair.Discover();
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ReflectionClientAuthorityTests.reenter = 0;
                ReflectionClientAuthorityTests.reenterSwapAnimator = false;
                ReflectionClientAuthorityTests.tailThrows = false;
                long forwardedBefore = pair.C.clientReflectionForwarded;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                // No replay is in progress and the animator reports no invulnerability
                // frame: the shipped guard returns at once, exactly as it always did.
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = false;
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                Require(probe.PreSideEffects == 0 && probe.Reflections == 0,
                    "A closed guard was answered by the adaptation. pre=" + probe.PreSideEffects
                    + " reflections=" + probe.Reflections);
                Require(pair.C.clientReflectionForwarded == forwardedBefore,
                    "A closed guard still forwarded a request.");
                // The other way round: the animator reports a frame, so the shipped
                // guard continues into the entry. On a world projection that means the
                // contact is correctly deferred -- a real request goes out, and the
                // reflection itself still has not run because no grant has arrived.
                // Demanding a reflection here would be demanding exactly the local side
                // effect the authority handoff exists to prevent.
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                Require(pair.C.clientReflectionForwarded == forwardedBefore + 1,
                    "An open guard on a world projection did not forward a request. forwarded="
                    + pair.C.clientReflectionForwarded);
                Require(probe.Reflections == 0 && probe.PreSideEffects == 0,
                    "An open guard on a world projection reflected locally before any grant. pre="
                    + probe.PreSideEffects + " reflections=" + probe.Reflections);
            });

            // A second real contact made from inside the authorized replay must stay
            // native: the window is bound to the one deferred call, not to the entry.
            ClientCase("a-reentrant-contact-inside-the-replay-stays-native", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                // Sampled before the first contact, so "+1" means exactly one request
                // for the whole case: the outer contact's. The reentrant contact must
                // add none, which is the point being proven.
                long forwardedBefore = pair.C.clientReflectionForwarded;
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                // The animation state moves while the request is in flight, and the
                // tail of the replay makes one more real contact on the same entry.
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = false;
                ReflectionClientAuthorityTests.reentered = 0;
                ReflectionClientAuthorityTests.reenterSwapAnimator = false;
                ReflectionClientAuthorityTests.reenter = 1;
                pair.Tick(pair.C, 10.2f); pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                ReflectionClientAuthorityTests.reenter = 0;
                // The nested contact runs a second real invocation while the authorized
                // one is still on the stack. The record of "the shipped body ran" must
                // still belong to the invocation that was authorized, and the nested call
                // must not have taken the token with it.
                ClientReflectionPending nested;
                Require(PendingFor(pair.C, pair.id, out nested) && nested != null,
                    "The client lost its pending entry after the nested contact.");
                Require(nested.bodyCompleted,
                    "The nested contact destroyed the record of the invocation that ran.");
                Require(nested.consumed,
                    "The authorized invocation lost its token to the nested contact.");
                Require(ReflectionClientAuthorityTests.reentered == 1,
                    "The reentrant contact never ran, so the window was not exercised.");
                Require(probe.Reflections == 1,
                    "The reentrant contact ran the entry again. reflections=" + probe.Reflections);
                Require(pair.C.clientReflectionForwarded == forwardedBefore + 1,
                    "The reentrant contact added a request of its own. forwarded="
                    + pair.C.clientReflectionForwarded + " before=" + forwardedBefore);
            });

            // A replay whose tail fails must shut the window behind it, not leave it
            // open for whatever the entry does next.
            ClientCase("a-replay-that-fails-closes-the-guard-window", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                ReflectionClientAuthorityTests.reenter = 0;
                ReflectionClientAuthorityTests.reenterSwapAnimator = false;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                ReflectionClientAuthorityTests.tailThrows = true;
                pair.Tick(pair.C, 10.2f); pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(ReflectionClientAuthorityTests.tailThrows == false,
                    "The failing replay never reached its tail, so nothing was proven.");
                // Positive control for the setup: the failed replay did reflect once.
                // The delta below is measured against that, because a window that was
                // never opened cannot be shown to have been closed.
                Require(probe.Reflections >= 1,
                    "The failing replay never reflected, so the window was never opened."
                    + " reflections=" + probe.Reflections);
                // The tail throws AFTER ReflectBullet returned, so the shipped body did
                // run and did complete: the record must say so. The exception belongs to
                // the parent entry, not to this invocation's body. A record that went
                // false here would be keyed on "something threw", not on "the body ran".
                ClientReflectionPending failed;
                Require(PendingFor(pair.C, pair.id, out failed) && failed != null,
                    "The client lost its pending entry after the failing replay.");
                Require(failed.consumed,
                    "The failing replay never claimed its grant token, so nothing was proven.");
                Require(failed.bodyCompleted,
                    "A body that ran to completion was not recorded as having run.");
                // The window has to be shut again: a fresh contact whose animator
                // reports no frame is dropped by the shipped guard, not answered.
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = false;
                int preBefore = probe.PreSideEffects;
                int reflectionsBefore = probe.Reflections;
                long forwardedBefore = pair.C.clientReflectionForwarded;
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                Require(probe.PreSideEffects == preBefore && probe.Reflections == reflectionsBefore,
                    "The guard window leaked past a failed replay. pre=" + probe.PreSideEffects
                    + " before=" + preBefore + " reflections=" + probe.Reflections
                    + " reflectionsBefore=" + reflectionsBefore);
                Require(pair.C.clientReflectionForwarded == forwardedBefore,
                    "A failed replay left the entry authorized. forwarded="
                    + pair.C.clientReflectionForwarded);
            });

            // Source-binding control for the retirement boundary. The identity memory is
            // cleared first, so the only thing that can put this projection back is the
            // product's own teardown. Deleting the RememberClientReflectionProjection
            // call from DestroyRemoteProjectile makes this case fail -- a fixture that
            // merely calls the helper itself could never show that.
            // A neighbouring prefix cancels the shipped body AFTER this plugin has claimed
            // its grant token. The token is gone and the body never ran, so the record must
            // stay false. "The token was consumed" is not evidence that the body ran, and
            // priority Last is what makes this the right question: the veto lands after the
            // grant was taken, not before.
            ClientCase("a-cancelled-body-never-records-completion", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                Harmony cancel = new Harmony("etgm.tests.client-reflection-cancel");
                try
                {
                    cancel.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                        prefix: new HarmonyMethod(typeof(ReflectionClientAuthorityTests)
                            .GetMethod("VetoReflectBullet")) { priority = Priority.Last });
                    ReflectionClientAuthorityTests.vetoed = false;
                    CollisionLifecycle lifecycle = new CollisionLifecycle();
                    ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                    ClientReflectionPending cancelled;
                    Require(PendingFor(pair.C, pair.id, out cancelled) && cancelled != null,
                        "The client never opened an account for this contact.");
                    pair.Tick(pair.C, 10.2f); pair.Pump();
                    pair.Tick(pair.H, 10.2f); pair.Pump();
                    pair.Tick(pair.C, 10.3f); pair.Pump();
                    Require(ReflectionClientAuthorityTests.vetoed,
                        "The cancelling prefix never ran, so the cancelled body was never exercised.");
                    // Ordering is observed, not assumed. Harmony skips every remaining prefix
                    // as soon as one of them returns false, so had the veto run first this
                    // plugin's own prefix would never have executed and no token could have
                    // been claimed. consumed == true therefore places the plugin's prefix
                    // BEFORE the veto, and the cancellation inside the authorized execution
                    // rather than at the first contact -- equal priorities alone would prove
                    // nothing, the claimed token is what pins the order down.
                    Require(cancelled.consumed,
                        "The cancelled invocation never claimed its grant token, so the ordering was never established.");
                    Require(!cancelled.bodyCompleted,
                        "A cancelled body was recorded as having run.");
                    Require(pair.Replica.calls == 0 && probe.Reflections == 0,
                        "The cancelled body or its tail still ran. calls=" + pair.Replica.calls
                        + " reflections=" + probe.Reflections);
                }
                finally { cancel.UnpatchSelf(); }
            });

            // A second real contact driven from INSIDE the shipped body, while the first
            // authorized invocation is still on the stack. This is the exact shape a shared
            // slot gets wrong: if the completion record were written through a plugin field
            // rather than carried in the invocation, the inner call's finalizer would land
            // on the outer invocation's account.
            ClientCase("a-body-driven-nested-contact-keeps-its-own-account", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                // A second projection, of its own, in the same client and the same pair.
                // It carries its own world id and goes through its own real lease
                // discovery, so the nested contact is authorized by its own request and
                // its own grant -- not by the outer one, and not by a second pair built
                // to dodge the reentrancy.
                // Both projections belong to the same host enemy 42 and the same client
                // mirror, which is what the client really resolves. The second one is
                // registered with that existing owner, so neither end's enemy table is
                // rewritten and no actor is swapped in while a grant is being applied.
                Projectile secondOriginal = pair.AddSharedOwnerWorld();
                uint secondId = pair.H.hostProjectileIds[secondOriginal];
                pair.Query(10.15f); pair.Reply(10.15f); pair.Tick(pair.C, 10.15f); pair.Pump();
                Require(pair.C.remoteProjectiles[secondId] != null
                    && pair.C.remoteProjectiles[secondId].projectile != null,
                    "The second projection never materialised on the client.");
                Projectile second = pair.C.remoteProjectiles[secondId].projectile;
                Require(!ReferenceEquals(second, pair.Replica),
                    "The second projection is the same object as the first, so nothing independent was exercised.");
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                second.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ClientReflectionPending outer = null;
                ClientReflectionPending inner = null;
                int nested = 0;
                bool innerRanInsideTheCallback = false;
                bool innerAccountOwn = false;
                bool innerCompletedInside = false;
                bool outerStillRunningWhenInnerRan = false;
                bool outerStillIncompleteWhenInnerRan = false;
                bool outerCompletedInsideTheCallback = false;
                int outerBodies = 0;
                int innerBodies = 0;
                pair.Replica.reflected = delegate(Projectile shot)
                {
                    if (nested > 0) return;
                    nested++;
                    // This callback runs from inside the outer body, which is still on the
                    // stack. The second projection's whole bounded chain -- its own real
                    // Request, the host's own real Grant, and its own authorized execution
                    // -- is driven right here, so the inner grant is applied and the inner
                    // body returns before the outer body does. Reading the two accounts
                    // only after both unwound could not tell a per-invocation record from
                    // a shared slot that the last writer wins.
                    outerStillRunningWhenInnerRan = !outer.bodyCompleted;
                    lifecycle.Contact(second);
                    innerAccountOwn = PendingFor(pair.C, secondId, out inner) && inner != null
                        && !ReferenceEquals(inner, outer);
                    outerStillIncompleteWhenInnerRan = !outer.bodyCompleted;
                    pair.Tick(pair.C, 10.25f); pair.Pump();
                    pair.Tick(pair.H, 10.25f); pair.Pump();
                    pair.Tick(pair.C, 10.26f);
                    innerCompletedInside = inner != null && inner.bodyCompleted;
                    innerBodies = second.calls;
                    outerBodies = pair.Replica.calls;
                    outerCompletedInsideTheCallback = outer != null && outer.bodyCompleted;
                    innerRanInsideTheCallback = true;
                };
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                Require(PendingFor(pair.C, pair.id, out outer) && outer != null,
                    "The client never opened an account for this contact.");
                pair.Tick(pair.C, 10.2f); pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                // Receiving the outer grant is what runs the outer body, so the nested
                // chain above happens inside this very tick.
                pair.Tick(pair.C, 10.25f);
                Require(nested == 1,
                    "The body never drove a nested contact, so the nested invocation was never exercised.");
                Require(innerRanInsideTheCallback,
                    "The nested chain never ran inside the outer body.");
                Require(innerAccountOwn,
                    "The nested contact did not open an account of its own.");
                Require(innerCompletedInside,
                    "The inner invocation did not complete inside the outer body, so the inner"
                    + " grant was never applied there.");
                Require(outerStillRunningWhenInnerRan && outerStillIncompleteWhenInnerRan,
                    "The outer body was already recorded as complete while the inner one ran,"
                    + " so the inner completion was credited to the outer account.");
                Require(!outerCompletedInsideTheCallback,
                    "The outer invocation was recorded as complete before its own body returned.");
                Require(outerBodies == 1 && innerBodies == 1,
                    "Each projection must run its own native body exactly once."
                    + " outerCalls=" + outerBodies + " innerCalls=" + innerBodies);
                pair.Pump();
                pair.Tick(pair.H, 10.26f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(outer.consumed && inner.consumed,
                    "One of the two invocations lost its token to the other."
                    + " outer=" + outer.consumed + " inner=" + inner.consumed);
                Require(outer.bodyCompleted && inner.bodyCompleted,
                    "One of the two invocations was never recorded as having run."
                    + " outer=" + outer.bodyCompleted + " inner=" + inner.bodyCompleted);
                // Two real authorizations, told apart by their own wire-level fields: a
                // different projectile identity, a different request key, a different
                // grant, and an Applied message actually sent for each.
                Require(outer.request.ExpectedLease.ProjectileId != inner.request.ExpectedLease.ProjectileId,
                    "Both invocations named the same projectile, so only one entity was authorized.");
                Require(!outer.request.Key.Equals(inner.request.Key),
                    "Both invocations carried the same transaction key.");
                Require(!outer.grant.Lease.Equals(inner.grant.Lease),
                    "Both invocations ran on the same lease, so the second was never authorized.");
                Require(!ReferenceEquals(outer.grant, inner.grant),
                    "Both invocations ran on the same grant, so the second was never authorized.");
                Require(outer.applied != null && inner.applied != null,
                    "One of the two authorizations never produced an Applied message of its own.");
                Require(pair.C.clientReflectionApplied == 2,
                    "Each projection must be authorized exactly once."
                    + " applied=" + pair.C.clientReflectionApplied);
            });

            // A fresh case on purpose. A body exception is a different fact from a parent
            // tail exception, and bolting one onto the other's closing assertions would
            // prove neither: the tail case has already spent its contact, its grant and
            // its window. This case builds its own contact, arms the body to throw from
            // inside the shipped ReflectBullet, and reads its own record.
            ClientCase("a-body-that-throws-never-records-completion", delegate {
                LeasePair pair = new LeasePair();
                // Both ends must bind their inbound handlers first. Tick and Pump only move
                // bytes; they do not install the handlers that turn those bytes into an
                // authorized execution, so without this the grant never reaches the client
                // and the case would pass by never exercising anything.
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                bool bodyThrew = false;
                // p.reflected is invoked from inside the shipped ReflectBullet body itself
                // (tests/ProjectileReflectionNativeTests.cs:190). Throwing from it exits
                // through the body, which is the fact under test. A prefix that throws is
                // not a body exception and would prove something else entirely.
                pair.Replica.reflected = delegate(Projectile shot)
                { bodyThrew = true; throw new InvalidOperationException("fixture-body-throw"); };
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                // The account is pinned here, before any Pump moves a byte. The grant that
                // opens the window arrives through the real inbound delivery below, so the
                // record read at the end belongs to this object and to this contact --
                // reading it out of the table afterwards would prove only that some
                // pending exists, not that this invocation wrote to it.
                ClientReflectionPending threw;
                Require(PendingFor(pair.C, pair.id, out threw) && threw != null,
                    "The client never opened an account for this contact.");
                pair.Tick(pair.C, 10.2f); pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                Require(bodyThrew,
                    "The armed body never actually threw, so the exception path was never exercised.");
                Require(threw.consumed,
                    "The thrown invocation never claimed its grant token, so nothing was proven.");
                Require(!threw.bodyCompleted,
                    "The invocation whose body threw recorded that the shipped body ran.");
            });

            ClientCase("the-real-teardown-boundary-retires-the-projection", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                pair.Discover();
                FieldInfo memory = typeof(EtgMultiplayerPlugin).GetField("clientReflectionSeenProjects",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Require(memory != null, "The reflection identity memory was not in this compilation.");
                System.Collections.IDictionary remembered =
                    (System.Collections.IDictionary)memory.GetValue(pair.C);
                // Hold the object itself: `pair.Replica` reads through the world
                // dictionary, which the real teardown is about to empty, so asking the
                // pair for it afterwards would only prove the fixture can throw.
                Projectile replica = pair.Replica;
                uint replicaId = pair.id;
                Require(replica != null, "The fixture had no projection to retire.");
                remembered.Clear();
                Require(!remembered.Contains(replica),
                    "The fixture could not clear the identity memory for the boundary control.");
                MethodInfo teardown = typeof(EtgMultiplayerPlugin).GetMethod("DestroyRemoteProjectile",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Require(teardown != null, "The product's teardown boundary was not in this compilation.");
                teardown.Invoke(pair.C, new object[] { replicaId, true, (byte)0 });
                Require(!pair.C.remoteProjectileIds.ContainsKey(replica),
                    "The product teardown did not remove the world mapping.");
                Require(remembered.Contains(replica),
                    "The product's own teardown boundary did not retire the projection's identity.");
            });

            // ---- Host inbound arbitration: the four named refusals ----
            ClientCase("a-late-request-for-an-advanced-lease-is-refused-as-stale", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                // The request exists only once the client has flushed it, and it must
                // not be pumped into the host yet: this case needs the host to still
                // sit at the version the request was written for.
                pair.Tick(pair.C, 10.2f);
                ProjectileReflectionMessage first = pair.Peek(false);
                Require(first != null && first.Request != null, "The client never produced a request to replay.");
                ProjectileReflectionRequest late = first.Request;
                long staleBefore = pair.H.hostReflectionRequestStale;
                // Drive the legitimate reflection to completion so the host advances
                // its lease past the version this request was written for.
                pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                pair.Tick(pair.C, 10.3f); pair.Pump();
                pair.Tick(pair.H, 10.3f); pair.Pump();
                HostProjectileReflection settled;
                Require(pair.H.hostProjectileReflections.TryGetValue(pair.original, out settled),
                    "The host lost its reflection record.");
                Require(settled.authority.CurrentLease.Version > late.ExpectedLease.Version,
                    "The host lease did not advance, so the late request is not late.");
                // The damage the legitimate first round settled on. A stale replay must
                // leave exactly that in place; comparing against a fixed number would
                // only be comparing against the fixture's own setup value.
                float settledDamage = pair.original.baseData.damage;
                // Replay the exact original bytes: same requester, same route, same
                // projectile -- only the version is behind. It must be refused.
                ProjectileReflectionMessage replay = ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Request, late, new ProjectileReflectionParticipant(),
                    0u, 0u, TxnState.Unknown, first.Invocation, null);
                // Straight into the host's real transport entry, on a fresh delivery
                // sequence: the client's own outbox check is not what this case is
                // about -- the host must be the one to refuse it, and the delivery
                // layer must not be what decides.
                Require(replay != null && pair.DeliverToHost(replay, pair.NextHostInboundSequence()),
                    "The stale request never reached the host transport.");
                pair.Tick(pair.H, 10.4f); pair.Pump();
                Require(pair.H.hostReflectionRequestStale > staleBefore,
                    "A request for a lease the host already advanced past was not refused as stale.");
                Require(pair.original.baseData.damage == settledDamage,
                    "A stale request changed the host projectile's damage. damage="
                    + pair.original.baseData.damage + " settled=" + settledDamage);
            });
            ClientCase("a-second-request-while-awaiting-application-is-a-duplicate", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                // The first request has to be real, so it is produced by a legal
                // contact and flushed by the client -- but it must stop short of the
                // host, because this case needs AwaitingApplication, not a finished
                // transaction.
                pair.Tick(pair.C, 10.2f);
                ProjectileReflectionMessage first = pair.Peek(false);
                Require(first != null && first.Request != null, "The client never produced a request.");
                long duplicateBefore = pair.H.hostReflectionRequestDuplicate;
                long staleBefore = pair.H.hostReflectionRequestStale;
                long foreignBefore = pair.H.hostReflectionRequestForeignOwner;
                long appliedBefore = pair.H.clientReflectionApplied;
                pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                HostProjectileReflection busy;
                Require(pair.H.hostProjectileReflections.TryGetValue(pair.original, out busy)
                    && busy.authority.Phase == ProjectileReflectionPhase.AwaitingApplication,
                    "The host did not enter AwaitingApplication, so there is nothing to duplicate.");
                // What the host is actually holding when the second request is built:
                // the phase it is in, the lease version it now offers, and the version
                // this request still names. The host grants by advancing the lease, so
                // which refusal branch catches a repeat is a fact to read, not to
                // assume -- and the head of its inbound queue is read with it.
                string duplicateEvidence = "phase=" + busy.authority.Phase
                    + " leaseVersion=" + busy.authority.CurrentLease.Version
                    + " expectedVersion=" + first.Request.ExpectedLease.Version
                    + " requesterMatches="
                    + first.Request.Requester.Equals(pair.HP.delivery.Route.Remote);
                ProjectileReflectionMessage queued;
                ulong queuedSequence;
                duplicateEvidence += " inboxHead="
                    + (pair.HP.delivery.TryPeek(out queuedSequence, out queued) && queued != null
                        ? queued.Kind.ToString() : "none");
                ProjectileReflectionMessage again = ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Request, first.Request,
                    new ProjectileReflectionParticipant(), 0u, 0u, TxnState.Unknown, first.Invocation, null);
                Require(again != null && pair.DeliverToHost(again, pair.NextHostInboundSequence()),
                    "The duplicate never reached the host transport.");
                pair.Tick(pair.H, 10.25f); pair.Pump();
                HostProjectileReflection after;
                pair.H.hostProjectileReflections.TryGetValue(pair.original, out after);
                string afterEvidence = " afterPhase="
                    + (after == null ? "missing" : after.authority.Phase.ToString())
                    + " afterLeaseVersion="
                    + (after == null ? "missing" : after.authority.CurrentLease.Version.ToString())
                    + " stale+" + (pair.H.hostReflectionRequestStale - staleBefore)
                    + " duplicate+" + (pair.H.hostReflectionRequestDuplicate - duplicateBefore)
                    + " foreign+" + (pair.H.hostReflectionRequestForeignOwner - foreignBefore)
                    + " applied+" + (pair.H.clientReflectionApplied - appliedBefore);
                Require(pair.H.hostReflectionRequestDuplicate > duplicateBefore,
                    "A second request during AwaitingApplication was not refused as a duplicate. "
                    + duplicateEvidence + afterEvidence);
                Require(pair.H.clientReflectionApplied == appliedBefore,
                    "The duplicate earned a second application.");
            });
            ClientCase("a-request-that-hands-the-projectile-to-someone-else-is-refused", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                pair.Discover();
                long foreignBefore = pair.H.hostReflectionRequestForeignOwner;
                ProjectileReflectionLeaseLookup cached = pair.Cached();
                Require(cached != null && cached.Status == ProjectileReflectionLeaseStatus.Available,
                    "The client had no available lease to build a foreign request on.");
                ProjectileReflectionParticipant requester = pair.CP.delivery.Route.Local;
                // A real player identity, but not this requester's.
                ProjectileReflectionParticipant stranger =
                    new ProjectileReflectionParticipant(2, Guid.NewGuid(), 4242u);
                byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(cached.Lease,
                    new ProjectileReflectionInvocation {
                        NewOwner = new ProjectileReflectionActor(
                            ProjectileReflectionActorKind.Player, 0, stranger),
                        Retarget = true, MinimumSpeed = 1f, Scale = 1f, Damage = 1f, Spread = 1f
                    });
                ProjectileReflectionRequest foreign = new ProjectileReflectionRequest(cached.Lease,
                    requester, 1UL, 1UL, ProjectileReflectionObservationCodec.Hash(invocation));
                ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Request, foreign,
                    new ProjectileReflectionParticipant(), 0u, 0u, TxnState.Unknown, invocation, null);
                Require(message != null && pair.DeliverToHost(message, pair.NextHostInboundSequence()),
                    "The foreign-owner request never reached the host transport.");
                pair.Tick(pair.H, 10.2f); pair.Pump();
                Require(pair.H.hostReflectionRequestForeignOwner > foreignBefore,
                    "A request naming somebody else as the new owner was not refused.");
                Require(pair.original.baseData.damage != 51f,
                    "The foreign request still touched the host's simulation.");
            });
            ClientCase("a-peer-cannot-report-a-release-for-a-lease-it-does-not-hold", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                // A real request, flushed onto the wire and deliberately left there:
                // this case is about what a peer may not claim about a lease, so the
                // host must never see it.
                pair.Tick(pair.C, 10.2f);
                ProjectileReflectionMessage first = pair.Peek(false);
                Require(first != null && first.Request != null, "The client never produced a request.");
                ProjectileReflectionParticipant holder = pair.CP.delivery.Route.Local;
                byte[] invocation = first.Invocation;
                ProjectileReflectionMessage release = ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Release, first.Request, holder,
                    0u, 0u, TxnState.Unknown, invocation, null);
                Require(release != null, "A well-formed release could not be built.");
                bool enqueued = pair.C.QueueProjectileReflectionMessage(pair.CP.handle, release);
                Require(!enqueued,
                    "A peer that does not hold the lease was allowed to send a release.");
                Require(pair.H.hostReflectionReleaseRefused == 0,
                    "The release reached the host, so the sender-side route gate is not holding.");
            });
            // ---- Illegal generation and illegal route, judged on real state ----
            ClientCase("a-request-from-a-stale-generation-never-reaches-arbitration", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                pair.Discover();
                ProjectileReflectionLeaseLookup cached = pair.Cached();
                Require(cached != null && cached.Status == ProjectileReflectionLeaseStatus.Available,
                    "The client had no available lease for the generation control.");
                float hostDamageBefore = pair.original.baseData.damage;
                bool hostCollidesBefore = pair.original.collidesWithPlayer;
                ProjectileReflectionParticipant requester = pair.CP.delivery.Route.Local;
                byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(cached.Lease,
                    new ProjectileReflectionInvocation {
                        NewOwner = new ProjectileReflectionActor(
                            ProjectileReflectionActorKind.Player, 0, requester),
                        Retarget = true, MinimumSpeed = 1f, Scale = 1f, Damage = 1f, Spread = 1f
                    });
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(cached.Lease,
                    requester, 1UL, 1UL, ProjectileReflectionObservationCodec.Hash(invocation));
                ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Request, request,
                    new ProjectileReflectionParticipant(), 0u, 0u, TxnState.Unknown, invocation, null);
                Require(message != null, "The generation control produced no request message.");
                // The host's own record of this peer now names a different connection
                // generation: every frame from it is stale, whoever sent it. The frame
                // goes straight into the host's real transport entry, so the gate under
                // test is the host's generation check, not the client's outbox.
                uint liveGeneration = pair.HP.generation;
                long grantsBefore = pair.H.hostReflectionGrantsSent;
                pair.HP.generation = liveGeneration == 987654u ? 987655u : 987654u;
                Require(pair.DeliverToHost(message, pair.NextHostInboundSequence()),
                    "The generation control never reached the host transport.");
                pair.Tick(pair.H, 10.2f); pair.Pump();
                Require(pair.H.hostReflectionGrantsSent == grantsBefore,
                    "A frame from a stale connection generation still earned a grant.");
                Require(pair.original.baseData.damage == hostDamageBefore &&
                    pair.original.collidesWithPlayer == hostCollidesBefore,
                    "A stale-generation request still rewrote the host's simulation.");
                HostProjectileReflection settled = pair.H.hostProjectileReflections[pair.original];
                Require(settled != null && settled.authority.Phase == ProjectileReflectionPhase.Stable,
                    "The host left the stable phase for a stale connection generation.");
                pair.HP.generation = liveGeneration;
            });
            ClientCase("a-request-whose-route-does-not-cover-its-lease-is-refused", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                pair.Discover();
                ProjectileReflectionLeaseLookup cached = pair.Cached();
                Require(cached != null && cached.Status == ProjectileReflectionLeaseStatus.Available,
                    "The client had no available lease for the route control.");
                // Same projectile, same wire session, same branch and same authority
                // incarnation: only the floor differs, so the route cannot cover it.
                ProjectileReflectionLease offRoute = new ProjectileReflectionLease(
                    cached.Lease.WireSession, cached.Lease.Branch, cached.Lease.AuthorityIncarnation,
                    (ushort)(cached.Lease.Floor + 1), cached.Lease.ProjectileId, cached.Lease.Version);
                Require(!pair.CP.delivery.Route.Contains(offRoute),
                    "The fixture built a lease the route already covers.");
                Require(pair.CP.delivery.Route.Contains(cached.Lease),
                    "The fixture lost the on-route lease it compares against.");
                float hostDamageBefore = pair.original.baseData.damage;
                ProjectileReflectionParticipant requester = pair.CP.delivery.Route.Local;
                byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(offRoute,
                    new ProjectileReflectionInvocation {
                        NewOwner = new ProjectileReflectionActor(
                            ProjectileReflectionActorKind.Player, 0, requester),
                        Retarget = true, MinimumSpeed = 1f, Scale = 1f, Damage = 1f, Spread = 1f
                    });
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(offRoute,
                    requester, 1UL, 1UL, ProjectileReflectionObservationCodec.Hash(invocation));
                ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Request, request,
                    new ProjectileReflectionParticipant(), 0u, 0u, TxnState.Unknown, invocation, null);
                Require(message != null, "The off-route request could not be encoded.");
                long grantsBefore = pair.H.hostReflectionGrantsSent;
                // Injected at the host's own transport entry: whether the lease is
                // inside the delivery route is the host's question to answer.
                Require(pair.DeliverToHost(message, pair.NextHostInboundSequence()),
                    "The off-route request never reached the host transport.");
                pair.Tick(pair.H, 10.2f); pair.Pump();
                Require(pair.H.hostReflectionGrantsSent == grantsBefore,
                    "A lease outside the delivery route still earned a grant.");
                Require(pair.original.baseData.damage == hostDamageBefore,
                    "An off-route request still rewrote the host's simulation.");
                HostProjectileReflection settled = pair.H.hostProjectileReflections[pair.original];
                Require(settled != null && settled.authority.Phase == ProjectileReflectionPhase.Stable &&
                    settled.authority.Holder.Equals(settled.local),
                    "The host did not stay the stable holder after an off-route request.");
            });
            // ---- The legal return path, asserted on the returned grant itself ----
            ClientCase("a-legal-request-returns-a-grant-the-client-can-bind-to", delegate {
                LeasePair pair = new LeasePair();
                pair.H.BindProjectileReflectionInboundHandlers();
                pair.C.BindProjectileReflectionInboundHandlers();
                AIActor mirrorOwner = new AIActor();
                pair.C.enemyStates[42] = new EnemyState { actor = mirrorOwner, floor = pair.C.myFloor };
                pair.Discover();
                pair.original.baseData.damage = 17f;
                pair.Replica.baseData.damage = 1f;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                ClientTailEntry.ReflectAs(pair.player);
                ClientTailEntry.item.condition = PassiveReflectItem.Condition.WhileDodgeRolling;
                ClientTailEntry.item.m_player.spriteAnimator.invulnerable = true;
                CollisionLifecycle lifecycle = new CollisionLifecycle();
                ReplicaIn(pair.C, delegate { lifecycle.Contact(pair.Replica); });
                // The request is a real one, produced by a legal contact and flushed
                // by the client. The pump into the host happens below, on purpose.
                pair.Tick(pair.C, 10.2f);
                ProjectileReflectionMessage sent = pair.Peek(false);
                Require(sent != null && sent.Request != null, "The client never produced a request.");
                HostProjectileReflection entry;
                Require(pair.H.hostProjectileReflections.TryGetValue(pair.original, out entry),
                    "The host had no reflection record for the world projectile.");
                ulong offered = entry.authority.CurrentLease.Version;
                pair.Pump();
                pair.Tick(pair.H, 10.2f); pair.Pump();
                // The grant is inspected, not counted: it has to carry the request
                // it answers, the holder that released, and the exact released bytes.
                Require(entry.authority.Phase == ProjectileReflectionPhase.AwaitingApplication,
                    "The host did not move to AwaitingApplication after a legal request.");
                Require(entry.authority.CurrentLease.SameProjectile(sent.Request.ExpectedLease)
                    && entry.authority.CurrentLease.Version == offered + 1UL,
                    "The lease the host advanced to is not the released lease plus one.");
                Require(entry.authority.Holder.Equals(pair.CP.delivery.Route.Local),
                    "The host did not hand the lease to the requesting peer.");
                Require(entry.stopped != null && entry.stopped.hash != 0u,
                    "The host never captured the stopped state it released.");
                Require(entry.endpoint.ExecutionState == TxnState.Unknown,
                    "The host began executing its own release instead of waiting for the peer.");
            });
            // ---- Birth witness: a real spawn clears the memory, teardown alone cannot ----
            ClientCase("a-table-teardown-alone-never-rebirths-a-retired-projection", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.IsClient = true;
                Projectile p = Shot();
                ClientProject(plugin, p, 91);
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                // The world layer retires a projection by clearing both tables. That
                // must not be mistaken for a fresh local projectile.
                plugin.remoteProjectileIds.Clear();
                plugin.remoteProjectiles.Clear();
                ClientTailEntry.Run(p);
                Require(probe.Reflections == 0 && p.calls == 0,
                    "A retired projection became locally authoritative after a bare table teardown.");
            });
            ClientCase("a-real-spawn-of-a-pooled-object-restores-its-native-path", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.IsClient = true;
                Projectile p = Shot();
                ClientProject(plugin, p, 92);
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                plugin.remoteProjectileIds.Clear();
                plugin.remoteProjectiles.Clear();
                // A genuine new lifecycle: the shipped OnSpawned hook runs with no
                // world binding and no removal record left, so the object is a
                // fresh local projectile again and must keep its native path.
                p.enabled = true;
                p.OnSpawned();
                ClientTailEntry.Run(p);
                Require(probe.Reflections == 1 && p.calls == 1,
                    "A genuinely reborn object stayed trapped by the retired-projection memory.");
            });
            ClientCase("the-range-entry-keeps-its-stack-and-returns-its-real-count", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                plugin.IsClient = true;
                PassiveReflectItem.InRange.Clear();
                PassiveReflectItem.ReflectBulletsInRangeCalls = 0;
                PassiveReflectItem.ReflectBulletCallsInsideRange = 0;
                ClientTailProbe probe = new ClientTailProbe();
                ClientTailEntry.Reset(probe);
                Projectile local = Shot();
                Projectile projection = Shot();
                ClientProject(plugin, projection, 93);
                // Two negative controls, because the returned value is the count of
                // bullets actually reflected (IL_00B4-00B7 counter, returned at
                // IL_00FD), not the size of the collection being walked.
                Projectile far = Shot();
                far.transform.position = new Vector3(500f, 500f, 0f);
                Projectile ineligible = Shot();
                ineligible.Owner = null;
                PassiveReflectItem.InRange.Add(local);
                PassiveReflectItem.InRange.Add(projection);
                PassiveReflectItem.InRange.Add(far);
                PassiveReflectItem.InRange.Add(ineligible);
                // The real patched entry, called from a real caller's position. Its
                // body must run in this stack: the count it returns is the value
                // Gun.Update pops and Gun.ShootSingleProjectile stores.
                int count = PassiveReflectItem.ReflectBulletsInRange(
                    Vector2.zero, 100f, true, new PlayerController(), 0f, 1f, 1f, false);
                Require(count == 2,
                    "The range entry returned " + count + " instead of the two it actually reflected.");
                Require(PassiveReflectItem.InRange.Count == 4,
                    "The fixture collection no longer holds all four bullets.");
                Require(far.calls == 0 && ineligible.calls == 0,
                    "An out-of-range or ineligible bullet was reflected.");
                Require(PassiveReflectItem.ReflectBulletsInRangeCalls == 1,
                    "The range entry body did not run exactly once.");
                Require(PassiveReflectItem.ReflectBulletCallsInsideRange == 2,
                    "The range loop stopped early instead of visiting every projectile.");
                Require(local.calls == 1, "A local projectile lost its native reflection.");
                Require(projection.calls == 0,
                    "The host projection was reflected natively on the client.");
            });
            ClientCase("standalone-native-call-is-unchanged", delegate {                Instance = null; Projectile p = Shot();
                Reflect(p, new PlayerController());
                Require(p.calls == 1, "The standalone native body stopped running.");
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunClientAuthoritySuite()
        {
            // The real product prefix has to be installed for the arbitration
            // gate to be reachable at all; without it the native body always runs.
            Harmony harmony = new Harmony("etgm.tests.projectile-reflection-client-authority");
            Plugin().InstallProjectileHooks(harmony);
            ReflectionClientAuthorityTests.clientAuthorityHarmony = harmony;
            try
            {
                RunClientAuthorityTests();
                Console.WriteLine("REFLECTION_CLIENT_AUTHORITY_CHECKS=" + clientChecks + " FAIL=" + clientFailures);
                return clientFailures == 0 ? 0 : 1;
            }
            finally
            {
                foreach (MethodBase method in new List<MethodBase>(Harmony.GetAllPatchedMethods()))
                    harmony.Unpatch(method, HarmonyPatchType.All, harmony.Id);
                harmony.UnpatchSelf();
                Instance = null;
            }
        }
    }

    // Observable effects a real parent tail produces. The shipped
    // PassiveReflectItem.OnPreCollision gains ammo, posts a deflection sound,
    // moves the rigidbody by the projectile direction, reinitialises the body
    // and sets PhysicsEngine.SkipCollision after ReflectBullet; every one of
    // those is counted here so "nothing ran before the grant" is testable
    // against real, player-visible effects rather than a private flag.
    public sealed class ClientTailProbe
    {
        public int Reflections, Ammo, Sounds, Reinitializations, Reached;
        public bool SkippedCollision;
        // The state the reflection step actually read, captured before the
        // native body ran: this is how a case proves the authorized call
        // reflected the host's released object rather than a stale replica. The
        // whole applicable state is recorded, not just the motion, because a
        // partial restore is exactly what let the two ends disagree.
        public float PreDamage, PreSpeed, PreAngle, PreAdditionalScale;
        public bool PrePlayerCollision, PreEnemyCollision, PreProjectileCollision, PreBlack;
        public Vector2 PreDirection, PreLastVelocity, PreVelocity;
        public Vector3 PrePosition, PreScale;
        public GameActor PreOwner;
        public SpeculativeRigidbody PreShooter;
        public int PreSpriteId;
        // Work the parent entry did before it reached the reflection step. A
        // whole-method replay runs this a second time, so the count is how a case
        // proves the earlier part of the entry is not repeated.
        public int PreSideEffects;
    }

    // The shipped handler ends by telling the physics engine this contact is
    // already answered. The stand-in keeps the same single global the game uses,
    // so a case can drive a real collision lifecycle around the patched entry and
    // decide damage the way the engine does: only if nothing skipped it.
    public static class PhysicsEngine
    {
        public static bool SkipCollision;
    }

    public sealed class CollisionLifecycle
    {
        public int Contacts, Damaged, Skipped;
        public bool LastSkipped;

        // One full engine contact: arm, call the real patched entry, then decide
        // after it returns. That ordering is the whole point -- a decision taken
        // inside the entry cannot be told apart from one taken by the engine.
        public void Contact(Projectile projectile)
        {
            Contacts++;
            PhysicsEngine.SkipCollision = false;
            ClientTailEntry.Run(projectile);
            LastSkipped = PhysicsEngine.SkipCollision;
            if (LastSkipped) Skipped++; else Damaged++;
        }

        // An unrelated later contact must not inherit an earlier contact's skip.
        public void Unrelated(Projectile projectile)
        {
            Contacts++;
            PhysicsEngine.SkipCollision = false;
            ClientTailEntry.Run(projectile);
            LastSkipped = PhysicsEngine.SkipCollision;
            if (LastSkipped) Skipped++; else Damaged++;
        }
    }

    public sealed class ClientTailGun
    {
        public bool CanGainAmmo = true;
        public int Ammo;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void GainAmmo(int amount) { ReflectionClientAuthorityTests.Ammo(amount); }
    }

    public static class ReflectionClientAuthorityTests
    {
        // The plugin installs its inbound reflection wiring at load time. A
        // fixture that builds a second plugin instance has to run the same
        // product installer on it, or the product's own Request/Grant handlers
        // would never be reached on that instance.
        internal static Harmony clientAuthorityHarmony;
        // The probe the tail writes through, so the fixture never needs a
        // second copy of the parent method's ordering.
        // The published damage modifier the parent entry hands to ReflectBullet.
        // The stand-in applies it the way the native method does, so the numbers
        // the two ends end up agreeing on are the real product numbers.
        public static float damageMultiplier = 1f;
        public static ClientTailProbe probe;
        public static ClientTailGun gun;
        // The actor the entry reflects for. The game hands the reflecting
        // player in, never the projectile's own owner, so the fixture does the
        // same whenever a case needs the real player path.
        public static GameActor reflector;

        public static void Ammo(int amount)
        {
            if (probe != null) probe.Ammo += amount;
        }

        public static void Sound()
        {
            if (probe != null) probe.Sounds++;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ReflectWithin(Projectile p)
        {
            // One shape for every driver, whether the case reaches the entry through the
            // contact stand-in or drives it directly: the pre-state, the shipped
            // reflection point and the tail, each exactly once. `Reached` and
            // `Reflections` are recorded inside those steps, so a case that drives the
            // entry directly still gets a real completion observation instead of a
            // second, differently-counted path. No case is rerouted through another
            // entry to make it pass.
            if (p == null) return;
            CapturePreState(p);
            PassiveReflectItem.ReflectBullet(p, true, reflector != null ? reflector : p.Owner,
                0f, 1f, 1f, 0f);
            ReflectedProjectile = p;
            RunParentTail(p);
        }

        // Guard-window negative controls, driven from inside the parent tail below.
        // `reenter` counts how many extra real contacts the tail should make, so a
        // case can observe a reentrant call and an animator that changed under the
        // replay. `tailThrows` makes the authorized replay fail after the window has
        // opened, which is what proves the window closes on the exception path too.
        public static int reenter;
        public static int reentered;
        public static bool reenterSwapAnimator;
        public static bool tailThrows;
        // Two more real interferers, both installed as Harmony patches on the shipped
        // ReflectBullet entry point at Priority.Last so they run AFTER the plugin's own
        // prefix has claimed its grant token. `vetoed` cancels the shipped body from a
        // neighbouring prefix, so __runOriginal comes back false even though the token
        // was taken. `bodyThrows` fails the invocation itself, so __exception is set.
        public static bool vetoed;
        public static bool bodyThrows;
        public static bool VetoReflectBullet()
        {
            vetoed = true;
            return false;
        }
        public static void ThrowReflectBullet()
        {
            bodyThrows = true;
            throw new InvalidOperationException("fixture-body-throw");
        }

        // The tail of the shipped entry, in its shipped order. Only the real
        // methods are called here: the reflection goes through the product's
        // own prefix, and each effect is the same one the IL performs.
        public static int TailCallsBefore;

        // The projectile this entry has already reflected. A case may drive the entry
        // through the contact stand-in or through its own driver; whoever reflects first
        // records it here, so the entry reflects its real argument exactly once and never
        // reflects a null one.
        public static Projectile ReflectedProjectile;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void CapturePreState(Projectile p)
        {
            if (p == null) return;
            // The entry truly arriving at its reflection step. Without a write here there
            // is no measurement of arrival at all, and a failure message that says "never
            // reached" would hide the difference between zero, one and two arrivals.
            if (probe != null) probe.Reached++;
            // The pre-state the reflection step is about to read. It is captured
            // before ReflectBullet runs, so a case can tell which object the
            // authorized parent call actually reflected: the host's released
            // state, or whatever stale values the local replica still held.
            if (probe != null)
            {
                probe.PreDamage = p.baseData == null ? 0f : p.baseData.damage;
                probe.PreSpeed = p.Speed;
                probe.PrePlayerCollision = p.collidesWithPlayer;
                probe.PreEnemyCollision = p.collidesWithEnemies;
                probe.PreProjectileCollision = p.collidesWithProjectiles;
                probe.PreBlack = p.IsBlackBullet;
                probe.PreDirection = p.Direction;
                probe.PreLastVelocity = p.LastVelocity;
                probe.PreVelocity = p.specRigidbody == null ? Vector2.zero : p.specRigidbody.Velocity;
                probe.PreAngle = p.transform.eulerAngles.z;
                probe.PreAdditionalScale = p.AdditionalScaleMultiplier;
                probe.PrePosition = p.transform.position;
                probe.PreScale = p.sprite == null ? Vector3.one : p.sprite.scale;
                probe.PreSpriteId = p.sprite == null ? -1 : p.sprite.spriteId;
                probe.PreOwner = p.Owner;
                probe.PreShooter = p.Shooter;
            }
            if (probe != null) probe.PreSideEffects++;
            TailCallsBefore = p.calls;
        }

        // Everything the shipped body does after its reflection. It is a separate
        // method so the patched stand-in can keep the shipped reflection point in its
        // own straight line and let the product's call-site gate govern it: the gate is
        // not simulated here, it is asked by the real transpiled call in the entry.
        public static void RunParentTail(Projectile p)
        {
            if (p == null) return;
            // The bullet's own counter is bumped inside its body, so a body that was
            // cancelled by another prefix cannot move it. `Reached` still counts the
            // attempt; this counts only a body that really ran.
            if (probe != null && p.calls != TailCallsBefore) probe.Reflections++;
            // The stand-in for the native damage math: the published modifier is
            // applied to the damage the bullet actually carried into the call --
            // the released stopped state -- not to a fixed number.
            if (damageMultiplier != 1f && probe != null)
                p.baseData.damage = probe.PreDamage * damageMultiplier;
            if (gun != null && gun.CanGainAmmo) gun.GainAmmo(1);
            Sound();
            if (p.specRigidbody != null)
            {
                p.specRigidbody.Reinitialize();
                if (probe != null) probe.Reinitializations = p.specRigidbody.reinitialized;
            }
            // Only a real contact arms the engine skip. A granted replay runs the
            // same entry later, when the contact is already over; re-arming it
            // there would swallow an unrelated later collision.
            if (!EtgMultiplayerPlugin.clientReflectionReplayInProgress)
            {
                PhysicsEngine.SkipCollision = true;
                if (probe != null) probe.SkippedCollision = true;
            }
            // Negative-control hooks. They fire at the very end of the parent tail --
            // i.e. while an authorized replay is still inside this entry -- and drive a
            // second real call on the real patched method. That is the only way to
            // observe whether the guard window is bound to this exact call, or leaks to
            // whatever the entry happens to hold at the time.
            if (reenter > 0)
            {
                reenter--;
                reentered++;
                if (reenterSwapAnimator)
                    ClientTailEntry.item.m_player = new PassiveReflectItem.ReflectionGuardPlayer();
                ClientTailEntry.item.TestCollision();
            }
            if (tailThrows)
            {
                tailThrows = false;
                throw new InvalidOperationException("The fixture tail failed on purpose.");
            }
        }
    }

    // The collision handler is handed a rigidbody that carries its projectile,
    // so the tail runs inside the patched method -- exactly where the shipped
    // body runs it -- and not beside the patch.
    public static class ReflectionClientAuthorityBody
    {
        public static void RunTail(SpeculativeRigidbody body)
        {
            ReflectionClientAuthorityTests.RunParentTail(body == null ? null : body.projectile);
        }
    }

    // Drives the real patched entry the way the game does: the product's own
    // prefix/finalizer pair wraps a real call to the patched parent method.
    public static class ClientTailEntry
    {
        public static void Reset(ClientTailProbe current)
        {
            ReflectionClientAuthorityTests.probe = current;
            ReflectionClientAuthorityTests.gun = new ClientTailGun();
            item = new PassiveReflectItem();
            item.m_player = new PassiveReflectItem.ReflectionGuardPlayer();
            // The shipped guard only continues into the entry while the player's
            // animator reports an invulnerability frame -- `condition` is the real
            // enum whose only named value is `WhileDodgeRolling = 0`, so that is the
            // only shipped way in. A legitimate reflection therefore starts from the
            // real invulnerability precondition; the guard-rejection cases set this
            // back to false explicitly, and no case invents an enum value.
            item.m_player.spriteAnimator.invulnerable = true;
            ReflectionClientAuthorityTests.reflector = null;
        }

        // The entry reflects for the player the game hands it, not for the
        // projectile's own owner.
        public static PassiveReflectItem item;
        public static void ReflectAs(GameActor owner)
        {
            ReflectionClientAuthorityTests.reflector = owner;
            if (item != null) item.m_owner = owner;
        }

        public static void Run(Projectile p)
        {
            if (item == null) item = new PassiveReflectItem();
            item.m_owner = ReflectionClientAuthorityTests.reflector;
            if (item.m_player == null) item.m_player = new PassiveReflectItem.ReflectionGuardPlayer();
            item.TestCollision(p);
        }
    }

    // The runner selects this class with /main: so that the host fixture's own
    // entry point (ReflectionNativeTestEntry) can stay in the same unit.
    public static class ReflectionClientAuthorityTestEntry
    {
        public static int Main(string[] args)
        {
            // Harmony and MonoMod live beside the game, not beside this exe.
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
                if (args == null || args.Length < 1) return null;
                string path = System.IO.Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
                return System.IO.File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            return EtgMultiplayer.EtgMultiplayerPlugin.RunClientAuthoritySuite();
        }
    }
}
