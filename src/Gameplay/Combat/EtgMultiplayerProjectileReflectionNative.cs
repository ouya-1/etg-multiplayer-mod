using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly ProjectileReflectionCapability projectileReflectionCapability = new ProjectileReflectionCapability();

        private void NoteRuntimeObservedReflector()
        {
            projectileReflectionCapability.NoteRuntimeObservedReflector();
        }

        private void UpdateProjectileReflectionLeasePrefetch()
        {
            if (!IsClient || projectilesState.remoteProjectiles.Count == 0) return;
            bool? desired = projectileReflectionCapability.SamplePrefetch();
            if (desired.HasValue) SetReflectionLeasePrefetch(desired.Value);
        }

        // Native references stay local. Encoded observations exist only when both
        // actors can be resolved, and are not a restorable component snapshot.
        private sealed class NativeReflectionSnapshot
        {
            public GameActor owner;
            public SpeculativeRigidbody shooter;
            public Vector3 position, scale;
            public Vector2 direction, velocity, lastVelocity;
            public float speed, damage, angle, additionalScale;
            public CoreDamageTypes damageTypes;
            public int spriteId;
            public bool playerCollision, enemyCollision, projectileCollision, black;
            public bool agunimCaptured;
            public ProjectileReflectionAgunimState agunim;
            public uint hash;
            public byte[] encoded;
        }

        private sealed class HostProjectileReflection
        {
            public Projectile projectile;
            public uint id, epoch, binding, appliedWorldSequence;
            public Guid session;
            public int floor;
            public object lifetime;
            public ProjectileReflectionParticipant local;
            public ProjectileReflectionHandoff authority;
            public ProjectileReflectionEndpoint endpoint;
            public NativeReflectionSnapshot stopped, applied;
            public byte[] invocation;
            public NativeReflectionCall pendingCaller;
            public ulong nextRequest;
            // Every adopted execution is kept against the request that produced
            // it. A repeated report must be answered with the state of its own
            // execution, never with the newest state this projection happens to
            // hold: a retry that arrives after a later reflection would then be
            // confirmed with a result the requester never performed.
            public readonly List<AdoptedReflectionResult> adopted = new List<AdoptedReflectionResult>();
            // The exact request this host is currently arbitrating, kept so a repeat
            // of that same request is recognised by its own identity instead of by a
            // lease version that has already advanced past it.
            public ProjectileReflectionRequest inProgress;
            public ProjectileReflectionGrant pendingGrant;
            public byte[] pendingGrantInvocation;
            public ProjectileReflectionMessageDelivery pendingGrantChannel;
            public float applicationDeadline, nextStoppedSample;
            public bool adoptedIdentity;
            public ProjectileReflectionActor adoptedOwner, adoptedShooter;
            public bool projectileEnabled, bodyEnabled;
        }

        // One adopted execution, bound to the request that asked for it.
        private sealed class AdoptedReflectionResult
        {
            public ProjectileReflectionRequest request;
            public byte[] state;
            public uint hash;
        }

        private sealed class NativeReflectionCall
        {
            public EtgMultiplayerPlugin plugin;
            public HostProjectileReflection entry;
            public ProjectileReflectionGrant grant;
            public NativeReflectionCallerScope caller;
            // The per-projectile record this exact invocation was authorized for, when
            // this call is a granted client replay. Carried in the call object, which
            // Harmony hands back to the finalizer as __state -- per invocation, not
            // looked up from any shared slot.
            public ClientReflectionPending granted;
            public bool completed, nativeRunning, failed;
        }

        private sealed class NativeReflectionInvocation
        {
            public NativeReflectionCall call;
            public NativeReflectionCallerScope caller;
            public NativeReflectionInvocation previous;
            public bool bodyCompleted;
        }

        [ThreadStatic]
        private static NativeReflectionInvocation nativeReflectionInvocation;

        private sealed class NativeReflectionQuarantine
        {
            public WeakReference projectile;
            public bool projectileEnabled;
        }

        private sealed class NativeReflectionSpawn
        {
            public EtgMultiplayerPlugin plugin;
            public Projectile projectile;
            public NativeReflectionQuarantine quarantine;
            public object leaseNode;
            public NetworkProjectile leaseWorld;
            public ProjectileReflectionLeaseLookup previousLease;
            public uint leaseId;
            public bool failed, remoteReplica;
        }

        private readonly Dictionary<Projectile, HostProjectileReflection> hostProjectileReflections =
            new Dictionary<Projectile, HostProjectileReflection>();
        // Failed births outlive world tables, but must not keep destroyed objects alive.
        private readonly List<NativeReflectionQuarantine> nativeReflectionQuarantines =
            new List<NativeReflectionQuarantine>();
        private object projectileReflectionLifetime = new object();
        private sealed class NativeReflectionMetrics
        {
            internal long nativeReflectionApplied, nativeReflectionIndeterminate, nativeReflectionReentryRejected;
            // Client-half arbitration readout. `forwarded` counts real Request
            // messages actually handed to the authenticated channel; `rejected`
            // counts projections that were not arbitrable at all (stale, removed or
            // lease-less). Neither lets the native body create local authority.
            internal long clientReflectionForwarded, clientReflectionRejected;
            internal long clientReflectionApplied, clientReflectionIndeterminate;
            // `reported` counts Applied reports actually handed to the channel,
            // including re-sends after a lost delivery; `confirmed` counts the ones
            // the host answered with a final result.
            internal long clientReflectionReported, clientReflectionConfirmed;
            // Answers the authority actually put on the wire. They exist so a test
            // can tell "the authority never answered" apart from "the answer never
            // arrived", which is the difference between a protocol bug and a lost
            // delivery.
            internal long hostReflectionGrantsSent, hostReflectionResultsSent;
            // Why the last result was refused. A missing confirmation is either a
            // lost delivery or a refused delivery, and only the reason tells them
            // apart.
            internal string clientReflectionResultRejection;
            // Why the last grant was refused, for the same reason.
            internal string clientReflectionGrantRejection;
            // How many result frames actually reached the client handler.
            internal long clientReflectionResultsSeen;
            // Host-side inbound arbitration refusals. Each is named so a test can tell
            // a late request from a foreign one instead of reading a counter that only
            // says "something did not work".
            internal long hostReflectionRequestStale, hostReflectionRequestDuplicate;
            internal long hostReflectionRequestForeignOwner, hostReflectionReleaseRefused;
            // The identity of the last grant the client refused, next to the identity
            // of the request this end still holds. A refusal is only explained by
            // these two together.
            internal ulong clientReflectionGrantDelivery, clientReflectionRequestDelivery,
                clientReflectionGrantLeaseVersion;
            internal float clientReflectionReportSweepAt;
            internal ulong clientReflectionNextTransaction;
            internal float clientReflectionPostRejectGraceUntil;
            internal long clientReflectionPruned;
        }

        private readonly NativeReflectionMetrics nativeReflectionMetrics = new NativeReflectionMetrics();
        private long clientReflectionRestores;
        private readonly List<string> clientReflectionResultTrace = new List<string>();
        private readonly List<ClientReflectionPending> clientReflectionPending =
            new List<ClientReflectionPending>();
        // Independent memory of objects the world layer once registered as host
        // projections. It survives the world tables being cleared, so a pooled
        // object cannot come back as an apparently fresh local projectile.
        private readonly Dictionary<Projectile, uint> clientReflectionSeenProjects =
            new Dictionary<Projectile, uint>();
        private int spawningRemoteProjectileReplica;
        // The precise replay token: the entry currently being replayed is the
        // only caller a grant may authorize. It is set for exactly the duration
        // of the replay, so the same Harmony prefix that stopped the entry the
        // first time cannot stop it again and leave the native body unrun while
        // Invoke still returns normally.
        private NativeReflectionDeferredCall clientReflectionReplaying;
        // Set for the current client call only when the entry that is executing keeps
        // its own body in this stack (the per-projectile ReflectBulletsInRange) and its
        // inner reflection was refused for lack of authority. The entry's own call-site
        // branch reads it to skip exactly that projectile's tail -- num++, the
        // applyPostprocess test, SpawnPool.Remove and CustomPostProcessProjectile --
        // while the remaining candidates are still enumerated and still decide for
        // themselves.
        private readonly ReflectionClientTailSkipLatchCore reflectionClientTailSkipLatch =
            new ReflectionClientTailSkipLatchCore();

        private sealed class ReflectionClientTailSkipLatchCore
        {
            private bool skipPendingForReflectionTail;

            public void ClearForEntry()
            {
                skipPendingForReflectionTail = false;
            }

            public void MarkSkipped()
            {
                skipPendingForReflectionTail = true;
            }

            public bool TryConsumeSkip()
            {
                if (!skipPendingForReflectionTail) return false;
                skipPendingForReflectionTail = false;
                return true;
            }
        }

        // True during ExecuteGrantedClientReflection, including whole-entry replays
        // and the per-projectile execution of an immediate caller's recorded tail.
        internal static bool clientReflectionReplayInProgress;

        private enum ClientReflectionProjection { NotProjection, Live, Unavailable }

        // One client reflection the host has been asked about. It owns the
        // endpoint that binds the request identity, the exact invocation that
        // must come back unchanged in the grant, and the parent entry that is
        // replayed once inside the granted window.
        private sealed class ClientReflectionPending
        {
            internal const int ReportCapacity = 128;
            internal const float ReportLifetime = 5f;
            internal Projectile projectile;
            internal uint id;
            internal ProjectileReflectionRequest request;
            internal ProjectileReflectionMessageDelivery requestChannel;
            internal float grantDeadline;
            internal ProjectileReflectionLeaseLookup lease;
            internal byte[] invocation;
            internal ProjectileReflectionGrant grant;
            internal ProjectileReflectionEndpoint endpoint;
            internal bool granted;
            // The granted native execution happened. One window, one object, one
            // call: the token is consumed so a second ReflectBullet can never
            // ride the same grant.
            internal bool consumed;
            internal bool retarget;
            // The exact GameActor the contact handed the reflection. The shipped
            // ReflectBulletsInRange passes it straight into ReflectBullet and then
            // into its own applyPostprocess tail, so the per-projectile execution
            // needs the very same object rather than a re-resolved identity.
            internal GameActor ownerActor;
            internal float minimumSpeed, scale, damage, spread;
            // Set only by the finalizer, and only when the shipped body was not skipped
            // and did not throw. A claimed token says nothing about the body running.
            internal bool bodyCompleted;
            // The parent invocation supplies either a whole-entry replay or the
            // arguments for this projectile's tail. Siblings can share this record.
            internal NativeReflectionDeferredCall deferred;
            // Numbering is per projectile because each host projection owns its
            // own authority object, stream and receiver, so every projectile's
            // first request is delivery 1.
            internal ulong nextRequest;
            // The exact Applied report this client sent. It is kept until the
            // host confirms the final result, so a report lost on the wire is
            // re-sent instead of leaving the authority waiting forever on a
            // lease nobody owns.
            internal ProjectileReflectionMessage applied;
            internal ProjectileReflectionDeliveryRoute reportRoute;
            internal float reportStartedAt, reportAt, reportBackoff;
            internal bool confirmed;
            internal bool reportTracker;

            internal ClientReflectionPending CreateReportTracker()
            {
                // Retiring transport state must not erase the invocation's evidence.
                ClientReflectionPending tracker = (ClientReflectionPending)MemberwiseClone();
                tracker.request = null;
                tracker.requestChannel = null;
                tracker.deferred = null;
                tracker.ownerActor = null;
                tracker.reportTracker = true;
                return tracker;
            }
        }

        // Wiring this instance's inbound reflection handlers. It is separate
        // from installing the Harmony patches on purpose: a second plugin
        // instance in one process must be able to answer inbound reflection
        // messages without patching the same game methods a second time. Two
        // copies of the native prefix on one method would be two gates on one
        // native call: the first would consume the granted execution, the
        // second would see the token spent and refuse, and the entry would end
        // up having run nothing while its replay still reported a result.
        private void BindProjectileReflectionInboundHandlers()
        {
            inboundProjectileReflectionAuthority = HandleInboundProjectileReflectionAuthority;
            inboundProjectileReflectionGrant = HandleInboundProjectileReflectionClient;
            retryProjectileReflectionReports = RetryClientReflectionReports;
            retryProjectileReflectionGrants = RetryHostProjectileReflectionGrants;
        }

        private void InstallProjectileReflectionHooks(Harmony harmony)
        {
            // The transport layer reaches the authority half of an inbound
            // Request through a hook so a transport-only unit can drive
            // arbitration too; the native unit installs the real handlers.
            BindProjectileReflectionInboundHandlers();
            MethodInfo method = AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet", new Type[] {
                typeof(Projectile), typeof(bool), typeof(GameActor), typeof(float), typeof(float),
                typeof(float), typeof(float) });
            if (method == null) throw new MissingMethodException("PassiveReflectItem", "ReflectBullet");
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionPrefix"))
                    { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionFinalizer"))
                    { priority = Priority.First });
            harmony.Patch(method,
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionTailFinalizer"))
                    { priority = Priority.Last });
            MethodInfo spawned = AccessTools.DeclaredMethod(typeof(Projectile), "OnSpawned", Type.EmptyTypes);
            if (spawned == null) throw new MissingMethodException("Projectile", "OnSpawned");
            harmony.Patch(spawned,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionSpawnPrefix"))
                    { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionSpawnObserveFinalizer"))
                    { priority = Priority.First });
            harmony.Patch(spawned,
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionSpawnFinalizer"))
                    { priority = Priority.Last });
            InstallProjectileReflectionCallerHooks(harmony);
            InstallProjectileReflectionFeedbackHooks(harmony);
        }

        private static readonly MethodInfo CachedReflectBulletMethod = AccessTools.DeclaredMethod(
            typeof(PassiveReflectItem), "ReflectBullet",
            new Type[] { typeof(Projectile), typeof(bool), typeof(GameActor),
                typeof(float), typeof(float), typeof(float), typeof(float) });

        private sealed class ReflectionEntryFieldCache
        {
            public FieldInfo ownerField;
            public FieldInfo retargetField;
            public FieldInfo speedField;
        }

        private static readonly Dictionary<Type, ReflectionEntryFieldCache> ReflectionEntryFieldsByType =
            new Dictionary<Type, ReflectionEntryFieldCache>(16);


        private void InstallProjectileReflectionFeedbackHooks(Harmony harmony)
        {
            MethodInfo sticky = AccessTools.Method(typeof(StickyFrictionManager), "RegisterCustomStickyFriction",
                new Type[] { typeof(float), typeof(float), typeof(bool), typeof(bool) });
            if (sticky != null)
            {
                harmony.Patch(sticky, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                    "SuppressPredictedStickyFrictionPrefix"));
            }
            MethodInfo postEvent = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) });
            if (postEvent != null)
            {
                harmony.Patch(postEvent, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                    "SuppressPredictedAudioPrefix"));
            }
            MethodInfo agunimOnReflected = AccessTools.Method(typeof(AgunimReflectProjectile), "OnReflected",
                new Type[] { typeof(Projectile) });
            if (agunimOnReflected != null)
            {
                harmony.Patch(agunimOnReflected, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                    "SuppressPredictedAgunimOnReflectedPrefix"));
            }
        }

        public static bool SuppressPredictedStickyFrictionPrefix()
        {
            if (ProjectileReflectionAgunimNative.SuppressPredictedFeedback
                && ProjectileReflectionAgunimNative.SuppressPredictedFriction)
                return false;
            return true;
        }

        public static bool SuppressPredictedAudioPrefix(string in_pszEventName)
        {
            if (ProjectileReflectionAgunimNative.SuppressPredictedFeedback
                && ProjectileReflectionAgunimNative.SuppressPredictedAudio
                && (in_pszEventName == "Play_BOSS_agunim_deflect_01"
                    || in_pszEventName == "Play_OBJ_metalskin_deflect_01"))
                return false;
            return true;
        }

        private static readonly FieldInfo AgunimPlayerReflectsFieldRef =
            AccessTools.Field(typeof(AgunimReflectProjectile), "m_playerReflects");

        public static bool SuppressPredictedAgunimOnReflectedPrefix(AgunimReflectProjectile __instance, Projectile p)
        {
            if (!ProjectileReflectionAgunimNative.SuppressPredictedFeedback
                || !ProjectileReflectionAgunimNative.SuppressPredictedVfx
                || __instance == null || p == null || !(p.Owner is PlayerController))
                return true;
            // Keep authoritative state advancement exact while skipping duplicate VFX/friction/audio.
            if (AgunimPlayerReflectsFieldRef == null) return true;
            int reflects = (int)AgunimPlayerReflectsFieldRef.GetValue(__instance);
            if (__instance.SpeedIncreases == null || __instance.AnimSpeedMultipliers == null
                || reflects < 0 || reflects >= __instance.SpeedIncreases.Length
                || reflects >= __instance.AnimSpeedMultipliers.Length)
                return false;
            if (p.spriteAnimator != null && p.spriteAnimator.OverrideTimeScale < 0f)
                p.spriteAnimator.OverrideTimeScale = 1f;
            p.Speed += __instance.SpeedIncreases[reflects];
            if (p.spriteAnimator != null)
                p.spriteAnimator.OverrideTimeScale *= __instance.AnimSpeedMultipliers[reflects];
            AgunimPlayerReflectsFieldRef.SetValue(__instance, reflects + 1);
            return false;
        }

        private float Tier0ReflectionPresentationDelay()
        {
            float jitter = 0.014f;
            if (IsClient && peers != null)
            {
                Peer hostPeer;
                if (peers.TryGetValue(manualPeer, out hostPeer) && hostPeer != null && hostPeer.rttMs > 0f)
                    jitter = (hostPeer.rttMs * 0.001f) * 0.25f;
            }
            float delay = 1.5f * jitter;
            if (delay < 0.008f) delay = 0.008f;
            if (delay > 0.018f) delay = 0.018f;
            return delay;
        }

        private static bool IsPredictedTileBlocked(Vector2 pos)
        {
            if (!GameManager.HasInstance || GameManager.Instance == null
                || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data == null)
                return false;
            IntVector2 cellPos = new IntVector2(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
            DungeonData data = GameManager.Instance.Dungeon.data;
            if (!data.CheckInBoundsAndValid(cellPos)) return true;
            CellData cell = data[cellPos];
            if (cell == null) return true;
            if (data.isFaceWallHigher(cellPos.x, cellPos.y) || data.isFaceWallLower(cellPos.x, cellPos.y))
                return false;
            return cell.type == CellType.WALL;
        }

        private static List<AIActor> reflectionEnemyScratch = new List<AIActor>(16);

        private static Vector2 ComputePredictedReflectionVelocity(Projectile p, GameActor newOwner,
            bool retarget, float minimumSpeed)
        {
            Vector2 dir = -p.Direction;
            if (retarget && newOwner != null)
            {
                PlayerController player = newOwner as PlayerController;
                if (player != null && player.CurrentRoom != null)
                {
                    reflectionEnemyScratch.Clear();
                    player.CurrentRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All, ref reflectionEnemyScratch);
                    if (reflectionEnemyScratch.Count > 0)
                    {
                        float bestSq = float.MaxValue;
                        Vector2 pPos = p.specRigidbody != null ? p.specRigidbody.UnitCenter : (Vector2)p.transform.position;
                        for (int i = 0; i < reflectionEnemyScratch.Count; i++)
                        {
                            AIActor enemy = reflectionEnemyScratch[i];
                            if (enemy == null || enemy.healthHaver == null || enemy.healthHaver.IsDead
                                || enemy.specRigidbody == null) continue;
                            Vector2 diff = enemy.specRigidbody.UnitCenter - pPos;
                            float sq = diff.sqrMagnitude;
                            if (sq > 0.0001f && sq < bestSq)
                            {
                                bestSq = sq;
                                dir = diff.normalized;
                            }
                        }
                        reflectionEnemyScratch.Clear();
                    }
                }
            }
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;
            else dir.Normalize();
            float speed = Mathf.Max(p.Speed, minimumSpeed);
            if (speed < 6f) speed = 12f;
            return dir * speed;
        }

        private void BeginClientReflectionPrediction(NetworkProjectile state, Projectile p,
            GameActor newOwner, bool retarget, float minimumSpeed, int slashId)
        {
            if (state == null || p == null || p.specRigidbody == null) return;
            bool isTier0 = (state.flags & 0x40) != 0 || ProjectileReflectionAgunimNative.IsReflectable(p);
            float now = Time.unscaledTime;
            float rtt = 0.08f;
            Peer hostPeer;
            if (peers != null && peers.TryGetValue(manualPeer, out hostPeer) && hostPeer != null && hostPeer.rttMs > 0f)
                rtt = hostPeer.rttMs * 0.001f;
            float timeout = Mathf.Clamp(2f * rtt + 0.08f, 0.18f, 0.35f);
            Vector2 currentPos = p.transform.position;
            Vector2 predictedVel = ComputePredictedReflectionVelocity(p, newOwner, retarget, minimumSpeed);

            ClientReflectionPredictionState pred = default(ClientReflectionPredictionState);
            pred.PredictedSlashId = slashId;
            pred.ExpectedLeaseVersion = state.reflectionLease != null ? state.reflectionLease.Lease.Version : 0UL;
            pred.PredictedStartUnscaledTime = now;
            pred.TimeoutUnscaledTime = now + timeout;
            pred.SavedPos = currentPos;
            pred.SavedVel = state.velocity;
            pred.PredictedPos = currentPos;
            pred.PredictedVel = predictedVel;
            pred.IsTier0 = isTier0;

            if (isTier0)
            {
                float hitstop = Mathf.Clamp(ProjectileReflectionAgunimNative.GetExpectedPlayerReflectFriction(p), 0.050f, 0.080f);
                pred.Phase = ClientReflectionPredictionPhase.Hitstop;
                pred.HitstopEndUnscaledTime = now + hitstop;
                pred.FeedbackPlayedMask = 7; // audio + vfx + local hitstop
                AgunimReflectProjectile agunim = p.GetComponent<AgunimReflectProjectile>();
                if (agunim != null)
                {
                    if (agunim.PlayerReflectVfx != null)
                        agunim.PlayerReflectVfx.SpawnAtPosition(p.transform.position);
                    AkSoundEngine.PostEvent("Play_BOSS_agunim_deflect_01", p.gameObject);
                }
                else
                {
                    AkSoundEngine.PostEvent("Play_OBJ_metalskin_deflect_01", p.gameObject);
                }
            }
            else
            {
                pred.Phase = ClientReflectionPredictionPhase.Flying;
                pred.HitstopEndUnscaledTime = now;
                pred.FeedbackPlayedMask = 0;
            }
            state.reflectionPrediction = pred;
            ApplyProjectilePlayerCollision(state, p);
        }

        private bool TickClientReflectionPrediction(NetworkProjectile state, Projectile projectile,
            float now, float nativeDelta)
        {
            if (state == null || projectile == null || !state.reflectionPrediction.Active) return false;
            if (state.reflectionPrediction.Phase == ClientReflectionPredictionPhase.Converging)
            {
                float dt = nativeDelta > 0f ? Time.unscaledDeltaTime : 0f;
                float tau = state.reflectionPrediction.VisualDecayTau > 0.005f
                    ? state.reflectionPrediction.VisualDecayTau : 0.035f;
                if (dt > 0f)
                {
                    float decay = Mathf.Exp(-dt / tau);
                    state.reflectionPrediction.VisualOffset *= decay;
                }
                if (state.reflectionPrediction.VisualOffset.sqrMagnitude < 0.0025f)
                    state.reflectionPrediction = default(ClientReflectionPredictionState);
                return false;
            }
            if (now >= state.reflectionPrediction.TimeoutUnscaledTime)
            {
                // Presentation is speculative. Keep the request, endpoint, replay
                // context and feedback mask until the handoff itself terminates.
                if (state.reflectionPrediction.IsTier0)
                    LogBoth("Client reflection prediction timed out for id=" + state.id + " phase=" + state.reflectionPrediction.Phase);
                state.reflectionPrediction.Phase = ClientReflectionPredictionPhase.Idle;
                ApplyProjectilePlayerCollision(state, projectile);
                return false;
            }
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (local == null || local.healthHaver == null || local.healthHaver.IsDead)
            {
                AbortClientReflectionPrediction(state, "player-dead");
                return false;
            }
            if (state.reflectionPrediction.Phase == ClientReflectionPredictionPhase.Hitstop)
            {
                if (now >= state.reflectionPrediction.HitstopEndUnscaledTime)
                {
                    state.reflectionPrediction.Phase = ClientReflectionPredictionPhase.Flying;
                }
                else
                {
                    // Single-ball local visual hitstop + +/-0.06u micro-shake (never touches BraveTime/StickyFrictionManager).
                    float phase = (now - state.reflectionPrediction.PredictedStartUnscaledTime) * 180f;
                    float jx = Mathf.Sin(phase) * 0.06f;
                    float jy = Mathf.Cos(phase * 1.3f) * 0.06f;
                    Vector3 placed = projectile.transform.position;
                    placed.x = state.reflectionPrediction.SavedPos.x + jx;
                    placed.y = state.reflectionPrediction.SavedPos.y + jy;
                    projectile.transform.position = placed;
                    return true;
                }
            }
            if (state.reflectionPrediction.Phase == ClientReflectionPredictionPhase.Flying)
            {
                float stepDt = nativeDelta > 0f ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : 0f;
                if (stepDt > 0f)
                {
                    Vector2 nextPos = state.reflectionPrediction.PredictedPos + state.reflectionPrediction.PredictedVel * stepDt;
                    if (!state.reflectionPrediction.IsTier0 || !IsPredictedTileBlocked(nextPos))
                        state.reflectionPrediction.PredictedPos = nextPos;
                }
                Vector3 placed = projectile.transform.position;
                placed.x = state.reflectionPrediction.PredictedPos.x;
                placed.y = state.reflectionPrediction.PredictedPos.y;
                projectile.transform.position = placed;
                if (projectile.specRigidbody != null) projectile.specRigidbody.Reinitialize();
                return true;
            }
            return false;
        }

        private void BeginClientReflectionConvergence(NetworkProjectile state, Projectile projectile,
            ClientReflectionPredictionState priorPred)
        {
            if (state == null || projectile == null || !priorPred.Active) return;
            float now = Time.unscaledTime;
            float dtPostHitstop = Mathf.Clamp(now - priorPred.HitstopEndUnscaledTime, 0f, 0.12f);
            Vector2 authPos = projectile.transform.position;
            Vector2 authVel = projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : state.velocity;
            Vector2 authForward = authPos + authVel * dtPostHitstop;
            if (priorPred.IsTier0 && IsPredictedTileBlocked(authForward))
                authForward = authPos;
            Vector2 predPos = priorPred.Phase == ClientReflectionPredictionPhase.Hitstop
                ? priorPred.SavedPos : priorPred.PredictedPos;
            Vector2 offset = predPos - authForward;
            if (offset.sqrMagnitude < 0.0025f)
            {
                state.reflectionPrediction = default(ClientReflectionPredictionState);
                return;
            }
            if (offset.sqrMagnitude > 4.0f)
                offset = offset.normalized * 2.0f;
            ClientReflectionPredictionState conv = default(ClientReflectionPredictionState);
            conv.Phase = ClientReflectionPredictionPhase.Converging;
            conv.VisualOffset = offset;
            conv.VisualDecayTau = 0.035f;
            state.reflectionPrediction = conv;
        }

        private void AbortClientReflectionPrediction(NetworkProjectile state, string reason)
        {
            if (state == null) return;
            bool predicting = state.reflectionPrediction.Predicting;
            state.reflectionPrediction = default(ClientReflectionPredictionState);
            if (state.projectile != null)
            {
                if (predicting) ApplyProjectilePlayerCollision(state, state.projectile);
                for (int i = clientReflectionPending.Count - 1; i >= 0; i--)
                {
                    ClientReflectionPending item = clientReflectionPending[i];
                    if (item == null || !ReferenceEquals(item.projectile, state.projectile)) continue;
                    if (item.applied != null && !item.confirmed) continue;
                    if (item.endpoint != null) item.endpoint.Close();
                    item.request = null;
                    item.granted = false;
                    item.grant = null;
                    clientReflectionPending.RemoveAt(i);
                }
            }
        }

        private bool HasPendingClientReflectionFor(uint projectileId, ulong expectedVersion)
        {
            for (int i = 0; i < clientReflectionPending.Count; i++)
            {
                ClientReflectionPending item = clientReflectionPending[i];
                if (item != null && item.id == projectileId && item.request != null
                    && item.request.ExpectedLease.Version == expectedVersion)
                    return true;
            }
            return false;
        }

        private void TriggerClientReflectionRejectGrace()
        {
            float graceNow = Time.unscaledTime;
            float targetUntil = graceNow + 0.10f;
            if (targetUntil > nativeReflectionMetrics.clientReflectionPostRejectGraceUntil + 0.015f)
            {
                nativeReflectionMetrics.clientReflectionPostRejectGraceUntil = targetUntil;
                PlayerController localGracePlayer = GameManager.HasInstance && GameManager.Instance != null
                    ? GameManager.Instance.PrimaryPlayer : null;
                if (localGracePlayer != null && localGracePlayer.healthHaver != null
                    && localGracePlayer.healthHaver.IsVulnerable)
                {
                    localGracePlayer.healthHaver.TriggerInvulnerabilityPeriod(0.10f);
                }
            }
        }

        private bool TrySendHostReflectionAborted(ReflectionTransportPeer peer,
            ProjectileReflectionRequest request, byte[] invocation, uint reasonHash)
        {
            if (peer == null || request == null || invocation == null || invocation.Length == 0) return false;
            uint code = reasonHash == 0u ? 1u : reasonHash;
            ProjectileReflectionMessage msg = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Result, request, default(ProjectileReflectionParticipant),
                0u, code, TxnState.Aborted, invocation, null);
            if (msg == null || !QueueProjectileReflectionMessage(peer.handle, msg)) return false;
            FlushReflectionTransportBatch(peer.handle, 4);
            return true;
        }

        partial void CaptureLeaseBirth(NativeReflectionSpawn spawn);
        partial void InvalidateLeaseBirth(Projectile projectile, NativeReflectionSpawn birth);
        partial void MarkLeaseTopologyDirty(uint id, Projectile projectile);
        partial void ReleaseLeaseLifetime(object lifetime);

        public static void ProjectileReflectionSpawnPrefix(Projectile __instance, bool __runOriginal,
            ref object __state)
        {
            __state = null;
            if (Instance == null || !__runOriginal) return;
            NativeReflectionQuarantine quarantine = Instance.FindNativeReflectionQuarantine(__instance);
            if (quarantine != null)
            {
                __state = new NativeReflectionSpawn {
                    plugin = Instance, projectile = __instance, quarantine = quarantine
                };
                Instance.CaptureLeaseBirth((NativeReflectionSpawn)__state);
                // OnSpawned initializes its body only while Projectile.enabled is true.
                if (quarantine.projectileEnabled) __instance.enabled = true;
                return;
            }
            // A completed birth is the only witness allowed to clear the
            // reflection layer's memory of an object it once refused. Stamp one
            // here; the finalizer decides after the body actually ran.
            if (Instance.RememberedClientReflectionProjection(__instance))
                __state = new NativeReflectionSpawn {
                    plugin = Instance, projectile = __instance, quarantine = null
                };
            if (__state != null) Instance.CaptureLeaseBirth((NativeReflectionSpawn)__state);
        }

        public static Exception ProjectileReflectionSpawnObserveFinalizer(Exception __exception,
            object __state, bool __runOriginal)
        {
            NativeReflectionSpawn spawn = __state as NativeReflectionSpawn;
            if (spawn != null) spawn.failed |= __exception != null || !__runOriginal;
            return __exception;
        }

        public static Exception ProjectileReflectionSpawnFinalizer(Projectile __instance,
            Exception __exception, object __state, bool __runOriginal)
        {
            NativeReflectionSpawn spawn = __state as NativeReflectionSpawn;
            if (spawn == null)
            {
                if (Instance != null) Instance.NativeReflectionQuarantined(__instance);
                return __exception;
            }
            if (spawn.quarantine == null)
            {
                // Only a birth whose body completed clears the memory. A failed
                // or skipped spawn keeps the object refused.
                if (!spawn.failed && __exception == null && __runOriginal)
                {
                    spawn.plugin.ForgetClientReflectionBirth(spawn.projectile);
                    spawn.plugin.InvalidateLeaseBirth(spawn.projectile, spawn);
                }
                return __exception;
            }
            if (!spawn.failed && __exception == null && __runOriginal
                && ReferenceEquals(spawn.quarantine,
                    spawn.plugin.FindNativeReflectionQuarantine(spawn.projectile)))
            {
                spawn.plugin.nativeReflectionQuarantines.Remove(spawn.quarantine);
                spawn.plugin.InvalidateLeaseBirth(spawn.projectile, spawn);
            }
            else spawn.plugin.NativeReflectionQuarantined(spawn.projectile);
            return __exception;
        }

        private static NativeReflectionInvocation BeginNativeReflectionInvocation()
        {
            NativeReflectionCallerScope caller = Instance == null ? null : Instance.nativeReflectionCaller;
            NativeReflectionInvocation invocation = new NativeReflectionInvocation {
                caller = caller, previous = nativeReflectionInvocation
            };
            nativeReflectionInvocation = invocation;
            // The parent keeps its first unconsumed call, including through later
            // finalizers. Nested direct calls cannot replace that binding.
            if (caller != null && caller.tailInvocation == null) caller.tailInvocation = invocation;
            return invocation;
        }

        public static bool ProjectileReflectionPrefix(Projectile p, bool retargetReflectedBullet,
            GameActor newOwner, float minReflectedBulletSpeed, float scaleModifier, float damageModifier,
            float spread, bool __runOriginal, ref object __state)
        {
            NativeReflectionInvocation invocation = BeginNativeReflectionInvocation();
            __state = invocation;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !__runOriginal) return true;
            NativeReflectionCall call;
            bool run = plugin.BeforeProjectileReflection(p, retargetReflectedBullet, newOwner,
                minReflectedBulletSpeed, scaleModifier, damageModifier, spread, out call);
            invocation.call = call;
            return run;
        }

        public static Exception ProjectileReflectionFinalizer(Exception __exception, ref object __state,
            bool __runOriginal)
        {
            NativeReflectionInvocation invocation = __state as NativeReflectionInvocation;
            if (invocation == null)
            {
                // An earlier veto can skip our prefix. Keep its failed outcome in
                // this call's state before later finalizers can enter another call.
                invocation = BeginNativeReflectionInvocation();
                __state = invocation;
            }
            NativeReflectionCall call = invocation.call;
            invocation.bodyCompleted = __runOriginal && __exception == null;
            if (call != null) call.plugin.CompleteProjectileReflection(call, __exception, __runOriginal);
            // Per-invocation binding. The identity travels in __state, which Harmony
            // threads per call, so no global slot is consulted and a nested or
            // unrelated invocation can never record its completion onto this record.
            if (call != null && call.granted != null && __runOriginal && __exception == null)
                call.granted.bodyCompleted = true;
            return __exception;
        }

        public static Exception ProjectileReflectionTailFinalizer(Exception __exception, object __state,
            bool __runOriginal)
        {
            NativeReflectionInvocation invocation = __state as NativeReflectionInvocation;
            if (invocation != null)
            {
                invocation.bodyCompleted &= __runOriginal && __exception == null;
                if (ReferenceEquals(nativeReflectionInvocation, invocation))
                    nativeReflectionInvocation = invocation.previous;
                invocation.previous = null;
            }
            return __exception;
        }

        private bool HostReflectionCurrent(HostProjectileReflection entry)
        {
            if (entry == null || !hosting || IsClient || !sessionStarted || sessionEpoch == 0
                || entry.epoch != sessionEpoch || entry.session != wireSessionId
                || entry.floor != hostFloorCounter || entry.binding != LocalOriginBinding()
                || entry.local.Incarnation != EnsureLocalIncarnation()
                || entry.authority.CurrentLease.Branch != CurrentBranchId()
                || !ReferenceEquals(entry.lifetime, projectileReflectionLifetime)
                || entry.projectile == null) return false;
            return HostReflectionObjectCurrent(entry);
        }

        private bool HostReflectionObjectCurrent(HostProjectileReflection entry)
        {
            if (entry == null || entry.projectile == null) return false;
            HostProjectileReflection current;
            uint id;
            NetworkProjectile state;
            return hostProjectileReflections.TryGetValue(entry.projectile, out current)
                && ReferenceEquals(current, entry)
                && projectilesState.hostProjectileIds.TryGetValue(entry.projectile, out id) && id == entry.id
                && projectilesState.hostProjectiles.TryGetValue(id, out state)
                && ReferenceEquals(state.projectile, entry.projectile);
        }

        private static uint ReflectionHash(uint hash, int value)
        {
            return unchecked((hash ^ (uint)value) * 16777619u);
        }

        private static int ReflectionReferenceHash(object value)
        {
            return ReferenceEquals(value, null) ? 0 : RuntimeHelpers.GetHashCode(value);
        }

        private static uint ReflectionFloatHash(uint hash, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new InvalidOperationException("Non-finite native reflection state.");
            return ReflectionHash(hash, value.GetHashCode());
        }

        private bool TryLocalReflectionParticipant(out ProjectileReflectionParticipant local)
        {
            if (IsClient)
            {
                ReflectionTransportPeer peer;
                if (reflectionTransportPeers.TryGetValue(manualPeer, out peer)
                    && ReflectionTransportPeerCurrent(peer) && peer.ready
                    && peer.delivery != null && peer.delivery.Route != null
                    && peer.delivery.Route.Local.IsValid)
                {
                    local = peer.delivery.Route.Local;
                    return true;
                }
            }
            local = new ProjectileReflectionParticipant(mySlot, EnsureLocalIncarnation(), LocalOriginBinding());
            return local.IsValid;
        }

        private bool TryDescribeReflectionActor(GameActor actor, out ProjectileReflectionActor identity)
        {
            identity = new ProjectileReflectionActor();
            if (ReferenceEquals(actor, null)) return true;
            if (actor == null) return false;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player != null && ReferenceEquals(actor, player))
            {
                ProjectileReflectionParticipant local;
                if (!TryLocalReflectionParticipant(out local)) return false;
                identity = new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0, local);
                return identity.IsValid;
            }
            if (!IsClient && actor is PlayerController)
            {
                foreach (KeyValuePair<int, ShadowPeerRig> pair in shadowPeers)
                {
                    if (pair.Value == null || !ReferenceEquals(pair.Value.pc, actor)) continue;
                    Peer peer = FindPeerBySlot(pair.Key);
                    if (peer == null || pair.Key < 0 || pair.Key > byte.MaxValue) return false;
                    identity = new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0,
                        new ProjectileReflectionParticipant((byte)pair.Key, peer.incarnationId, peer.originBinding));
                    GameActor resolved;
                    return TryResolveReflectionActor(identity, out resolved) && ReferenceEquals(actor, resolved);
                }
            }
            AIActor enemy = actor as AIActor;
            int id;
            if (enemy == null || !TryFindEnemyActor(enemy, out id)) return false;
            identity = new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, id,
                new ProjectileReflectionParticipant());
            return identity.IsValid;
        }

        private bool TryDescribeReflectionShooter(SpeculativeRigidbody shooter, GameActor owner,
            out ProjectileReflectionActor identity)
        {
            identity = new ProjectileReflectionActor();
            if (ReferenceEquals(shooter, null)) return true;
            if (shooter == null) return false;
            if (owner != null && ReferenceEquals(owner.specRigidbody, shooter)
                && TryDescribeReflectionActor(owner, out identity)) return true;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player != null && ReferenceEquals(player.specRigidbody, shooter))
                return TryDescribeReflectionActor(player, out identity);
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
            {
                if (entry.Value == null || entry.Value.floor != hostFloorCounter || entry.Value.actor == null
                    || !ReferenceEquals(entry.Value.actor.specRigidbody, shooter)) continue;
                identity = new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, entry.Key,
                    new ProjectileReflectionParticipant());
                return identity.IsValid;
            }
            return false;
        }

        // The observation names actors by portable identity, never by reference:
        // a player is (slot, incarnation, binding) and an enemy is its world id.
        // Both ends have to turn that back into a live actor, otherwise the
        // authorized parent call would run against the stale owner the
        // projection was born with and the reflection would land on the wrong
        // target.
        private bool TryResolveReflectionActor(ProjectileReflectionActor identity, out GameActor actor)
        {
            actor = null;
            if (identity.Kind == ProjectileReflectionActorKind.None) return true;
            if (identity.Kind == ProjectileReflectionActorKind.Player)
            {
                PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                if (player == null || !identity.Player.IsValid) return false;
                ProjectileReflectionParticipant local;
                if (TryLocalReflectionParticipant(out local) && identity.Player.Equals(local))
                {
                    actor = player;
                    return true;
                }
                if (IsClient) return false;
                Peer peer = FindPeerBySlot(identity.Player.Slot);
                ShadowPeerRig rig;
                if (peer == null || peer.incarnationId != identity.Player.Incarnation
                    || peer.originBinding != identity.Player.ConnectionGeneration
                    || peer.loadedFloor != hostFloorCounter
                    || !shadowPeers.TryGetValue(identity.Player.Slot, out rig) || rig == null
                    || rig.pc == null || rig.pc.specRigidbody == null) return false;
                Peer pose;
                bool hasPose = remotePlayers.TryGetValue(identity.Player.Slot, out pose)
                    && pose != null && pose.hasPos && pose.floor == hostFloorCounter;
                if (!hasPose && !peer.hasPos) return false;
                Vector3 pos = hasPose ? pose.netPos : peer.netPos;
                rig.pc.transform.position = new Vector3(pos.x, pos.y, rig.pc.transform.position.z);
                SyncShadowBodyPosition(rig.pc, rig.pc.transform.position);
                actor = rig.pc;
                return true;
            }
            if (identity.Kind == ProjectileReflectionActorKind.Enemy)
            {
                EnemyState state;
                if (!enemyStates.TryGetValue(identity.EnemyId, out state) || state == null
                    || state.actor == null || state.floor != (IsClient ? myFloor : hostFloorCounter)) return false;
                actor = state.actor;
                return true;
            }
            return false;
        }

        private bool TryResolveReflectionShooter(ProjectileReflectionActor identity,
            out SpeculativeRigidbody shooter)
        {
            shooter = null;
            GameActor actor;
            if (!TryResolveReflectionActor(identity, out actor)) return false;
            shooter = actor == null ? null : actor.specRigidbody;
            return true;
        }

        // Every field the release captured is written back. A partial restore is
        // exactly what let the authority keep damage 17 and its old owner while
        // the granted client reflected 51 against the owner it was handed, and
        // it is what let the adopted post-state differ from the state the client
        // actually reported.
        private static void ApplyReflectionObservation(Projectile projectile,
            ProjectileReflectionObservation observation)
        {
            projectile.transform.position = new Vector3(observation.X, observation.Y, observation.Z);
            projectile.transform.eulerAngles = new Vector3(0f, 0f, observation.Angle);
            projectile.Direction = new Vector2(observation.DirectionX, observation.DirectionY);
            projectile.Speed = observation.Speed;
            projectile.LastVelocity = new Vector2(observation.LastVelocityX, observation.LastVelocityY);
            projectile.AdditionalScaleMultiplier = observation.AdditionalScale;
            projectile.specRigidbody.Velocity = new Vector2(observation.VelocityX, observation.VelocityY);
            if (projectile.sprite != null)
            {
                projectile.sprite.scale = new Vector3(observation.ScaleX, observation.ScaleY,
                    observation.ScaleZ);
                if (observation.SpriteId >= 0) projectile.sprite.spriteId = observation.SpriteId;
            }
            projectile.baseData.damage = observation.Damage;
            projectile.damageTypes = (CoreDamageTypes)observation.DamageTypes;
            projectile.collidesWithPlayer = observation.PlayerCollision;
            projectile.collidesWithEnemies = observation.EnemyCollision;
            projectile.collidesWithProjectiles = observation.ProjectileCollision;
            SetProjectileBlackBullet(projectile, observation.Black);
        }

        private static void SetProjectileBlackBullet(Projectile projectile, bool black)
        {
            if (projectile == null) return;
            if (black)
            {
                projectile.BecomeBlackBullet();
                return;
            }
            if (!projectile.IsBlackBullet) return;
            if (projectile.sprite != null && projectile.sprite.renderer != null)
                projectile.ReturnFromBlackBullet();
            else
                projectile.IsBlackBullet = false;
        }

        private NativeReflectionSnapshot CaptureNativeReflection(HostProjectileReflection entry)
        {
            if (!HostReflectionCurrent(entry)) return null;
            return CaptureNativeReflectionFrame(entry.projectile, true, entry.authority.CurrentLease,
                entry.adoptedIdentity, entry.adoptedOwner, entry.adoptedShooter);
        }

        // The same snapshot the host captures, for objects that are not in the
        // host projection table. A client needs it to report what its granted
        // execution actually produced, using the host's own hashing so the two
        // sides agree on the state they are comparing.
        private NativeReflectionSnapshot CaptureNativeReflectionForProjectile(Projectile p)
        {
            // No encode lease: a client reports a state hash, not an encoded
            // observation bound to a lease it does not hold.
            return CaptureNativeReflectionFrame(p, false, default(ProjectileReflectionLease));
        }

        private NativeReflectionSnapshot CaptureNativeReflectionFrame(Projectile p, bool encode,
            ProjectileReflectionLease encodeLease)
        {
            return CaptureNativeReflectionFrame(p, encode, encodeLease, false,
                new ProjectileReflectionActor(), new ProjectileReflectionActor());
        }

        // An adopted projection is described by the identity the granted client
        // reported, not by whatever actor happens to sit in this process: the
        // reflecting player is remote here, so re-describing the live object
        // would name the wrong participant and the two ends would never agree on
        // the state they are both hashing.
        private NativeReflectionSnapshot CaptureNativeReflectionFrame(Projectile p, bool encode,
            ProjectileReflectionLease encodeLease, bool adopted, ProjectileReflectionActor adoptedOwner,
            ProjectileReflectionActor adoptedShooter)
        {
            if (p == null || p.gameObject == null || !p.gameObject.activeInHierarchy
                || p.specRigidbody == null || p.baseData == null) return null;
            NativeReflectionSnapshot frame = new NativeReflectionSnapshot {
                owner = p.Owner, shooter = p.Shooter, position = p.transform.position,
                direction = p.Direction, velocity = p.specRigidbody.Velocity, lastVelocity = p.LastVelocity,
                speed = p.Speed, damage = p.baseData.damage, damageTypes = p.damageTypes,
                angle = p.transform.eulerAngles.z, additionalScale = p.AdditionalScaleMultiplier,
                scale = p.sprite != null ? p.sprite.scale : Vector3.one,
                spriteId = p.sprite != null ? p.sprite.spriteId : -1,
                playerCollision = p.collidesWithPlayer, enemyCollision = p.collidesWithEnemies,
                projectileCollision = p.collidesWithProjectiles, black = p.IsBlackBullet
            };
            frame.agunimCaptured = ProjectileReflectionAgunimNative.TryCapture(p, out frame.agunim);
            uint hash = ReflectionHash(2166136261u, ReflectionReferenceHash(frame.owner));
            hash = ReflectionHash(hash, ReflectionReferenceHash(frame.shooter));
            foreach (float value in new float[] { frame.position.x, frame.position.y, frame.position.z,
                frame.direction.x, frame.direction.y, frame.velocity.x, frame.velocity.y,
                frame.lastVelocity.x, frame.lastVelocity.y, frame.speed, frame.damage, frame.angle,
                frame.additionalScale, frame.scale.x, frame.scale.y, frame.scale.z })
                hash = ReflectionFloatHash(hash, value);
            hash = ReflectionHash(hash, (int)frame.damageTypes);
            hash = ReflectionHash(hash, frame.spriteId);
            hash = ReflectionHash(hash, (frame.playerCollision ? 1 : 0) | (frame.enemyCollision ? 2 : 0)
                | (frame.projectileCollision ? 4 : 0) | (frame.black ? 8 : 0));
            if (frame.agunim != null)
            {
                hash = ReflectionHash(hash, frame.agunim.PlayerReflects);
                hash = ReflectionFloatHash(hash, frame.agunim.AnimationTimeScale);
                hash = ReflectionHash(hash, unchecked((int)frame.agunim.ConfigurationHash));
            }
            frame.hash = hash == 0u ? 1u : hash;
            if (!encode) return frame;
            ProjectileReflectionActor owner = default(ProjectileReflectionActor);
            ProjectileReflectionActor shooter = default(ProjectileReflectionActor);
            bool described;
            if (adopted)
            {
                owner = adoptedOwner;
                shooter = adoptedShooter;
                described = true;
            }
            else
            {
                described = frame.agunimCaptured && TryDescribeReflectionActor(frame.owner, out owner)
                    && TryDescribeReflectionShooter(frame.shooter, frame.owner, out shooter);
            }
            if (described)
            {
                frame.encoded = ProjectileReflectionStateCodec.Encode(encodeLease,
                    new ProjectileReflectionObservation {
                        Owner = owner, Shooter = shooter, X = frame.position.x, Y = frame.position.y,
                        Z = frame.position.z, DirectionX = frame.direction.x, DirectionY = frame.direction.y,
                        VelocityX = frame.velocity.x, VelocityY = frame.velocity.y,
                        LastVelocityX = frame.lastVelocity.x, LastVelocityY = frame.lastVelocity.y,
                        Speed = frame.speed, Damage = frame.damage, Angle = frame.angle,
                        AdditionalScale = frame.additionalScale, ScaleX = frame.scale.x,
                        ScaleY = frame.scale.y, ScaleZ = frame.scale.z, DamageTypes = (int)frame.damageTypes,
                        SpriteId = frame.spriteId, PlayerCollision = frame.playerCollision,
                        EnemyCollision = frame.enemyCollision, ProjectileCollision = frame.projectileCollision,
                        Black = frame.black
                    }, frame.agunim);
                if (frame.encoded != null) frame.hash = ProjectileReflectionObservationCodec.Hash(frame.encoded);
            }
            return frame;
        }

        private static void SuspendNativeReflection(HostProjectileReflection entry)
        {
            Projectile p = entry.projectile;
            entry.projectileEnabled = p.enabled;
            entry.bodyEnabled = p.specRigidbody.enabled;
            p.enabled = false;
            p.specRigidbody.enabled = false;
        }

        private static void ResumeNativeReflection(HostProjectileReflection entry)
        {
            entry.projectile.enabled = entry.projectileEnabled;
            entry.projectile.specRigidbody.enabled = entry.bodyEnabled;
        }

        private NativeReflectionQuarantine FindNativeReflectionQuarantine(Projectile p)
        {
            for (int i = nativeReflectionQuarantines.Count - 1; i >= 0; i--)
            {
                NativeReflectionQuarantine quarantine = nativeReflectionQuarantines[i];
                Projectile target = quarantine.projectile.Target as Projectile;
                if (target == null) nativeReflectionQuarantines.RemoveAt(i);
                else if (ReferenceEquals(target, p)) return quarantine;
            }
            return null;
        }

        private static void StopNativeReflectionObject(Projectile p)
        {
            if (p == null) return;
            p.enabled = false;
            if (p.specRigidbody == null) return;
            p.specRigidbody.Velocity = Vector2.zero;
            p.specRigidbody.enabled = false;
        }

        private bool NativeReflectionQuarantined(Projectile p)
        {
            if (FindNativeReflectionQuarantine(p) == null) return false;
            StopNativeReflectionObject(p);
            return true;
        }

        private void QuarantineNativeReflection(HostProjectileReflection entry)
        {
            // Never let a late completion quarantine a pooled replacement.
            if (!HostReflectionObjectCurrent(entry)) return;
            if (ProjectileReflectionAgunimNative.IsReflectable(entry.projectile))
                LogBoth("Agunim reflection quarantined id=" + entry.id + " phase=" + entry.authority.Phase);
            if (FindNativeReflectionQuarantine(entry.projectile) == null)
                nativeReflectionQuarantines.Add(new NativeReflectionQuarantine {
                    projectile = new WeakReference(entry.projectile),
                    projectileEnabled = entry.projectileEnabled
                });
            InvalidateLeaseBirth(entry.projectile, null);
            StopNativeReflectionObject(entry.projectile);
        }

        private void QuarantineUnsettledNativeReflection(HostProjectileReflection entry)
        {
            if (entry.authority.Phase != ProjectileReflectionPhase.Stable
                || !entry.endpoint.CanSimulate || entry.endpoint.ExecutionState == TxnState.Executing)
                QuarantineNativeReflection(entry);
        }

        private HostProjectileReflection EnsureHostProjectileReflection(Projectile p)
        {
            uint id;
            NetworkProjectile world;
            if (p == null || NativeReflectionQuarantined(p) || !hosting || IsClient || !sessionStarted
                || wireSessionId == Guid.Empty || sessionEpoch == 0 || hostFloorCounter <= 0
                || hostFloorCounter > ushort.MaxValue || LocalOriginBinding() == 0u
                || !projectilesState.hostProjectileIds.TryGetValue(p, out id) || !projectilesState.hostProjectiles.TryGetValue(id, out world)
                || !ReferenceEquals(world.projectile, p)) return null;
            HostProjectileReflection entry;
            if (hostProjectileReflections.TryGetValue(p, out entry))
            {
                if (HostReflectionCurrent(entry)) return entry;
                RetireHostProjectileReflection(p);
                if (NativeReflectionQuarantined(p)) return null;
            }
            uint binding = LocalOriginBinding();
            ProjectileReflectionParticipant local = new ProjectileReflectionParticipant(0,
                EnsureLocalIncarnation(), binding);
            ProjectileReflectionLease lease = new ProjectileReflectionLease(wireSessionId,
                CurrentBranchId(), local.Incarnation, (ushort)hostFloorCounter, id, 1UL);
            entry = new HostProjectileReflection { projectile = p, id = id, epoch = sessionEpoch,
                session = wireSessionId, floor = hostFloorCounter, binding = binding,
                lifetime = projectileReflectionLifetime, local = local,
                authority = new ProjectileReflectionHandoff(lease, local),
                endpoint = new ProjectileReflectionEndpoint(lease, local, local) };
            hostProjectileReflections.Add(p, entry);
            return entry;
        }

        // A client only arbitrates objects the world layer registered as host
        // projections. Everything else keeps the untouched native path.
        private ClientReflectionProjection ClassifyClientReflectionProjection(Projectile p, out uint id)
        {
            id = 0u;
            if (p == null || !IsClient || !sessionStarted) return ClientReflectionProjection.NotProjection;
            NetworkProjectile state;
            uint tableId;
            if (projectilesState.remoteProjectileIds.TryGetValue(p, out id))
            {
                // A real three-table check: the world record must carry the id it
                // is filed under and point back at the same live object. The old
                // second lookup of the same key could never disagree with itself.
                if (!projectilesState.remoteProjectiles.TryGetValue(id, out state) || state == null
                    || state.id != id || !ReferenceEquals(state.projectile, p)
                    || !projectilesState.remoteProjectileIds.TryGetValue(p, out tableId) || tableId != id
                    || projectilesState.removedProjectileIds.Contains(id) || state.reflectionLeaseRetired
                    || NativeReflectionQuarantined(p))
                    return ClientReflectionProjection.Unavailable;
                // Register the object in the reflection layer's own memory before
                // any classification succeeds, so a later table teardown cannot
                // erase the fact that this object was a host projection.
                clientReflectionSeenProjects[p] = id;
                ProjectileReflectionLeaseLookup lease = state.reflectionLease;
                // Identity, not just namespace: the lease must still be issued by
                // the authority that holds it (slot 0) and that authority's own
                // incarnation must be the one stamped into the lease. A lease left
                // over from an earlier authority incarnation is not a live binding
                // even when session and floor still line up.
                if (lease == null || lease.Status != ProjectileReflectionLeaseStatus.Available
                    || !lease.Lease.IsValid || lease.Lease.ProjectileId != id
                    || !ReferenceEquals(state.reflectionLeaseProjectile, p)
                    || lease.Lease.WireSession != wireSessionId || lease.Lease.Floor != myFloor
                    || !lease.Holder.IsValid || lease.Holder.Slot != 0
                    || lease.Lease.AuthorityIncarnation != lease.Holder.Incarnation)
                    return ClientReflectionProjection.Unavailable;
                return ClientReflectionProjection.Live;
            }
            // A dictionary miss is not proof that the object is newly local: the
            // world layer also drops entries for retired projections whose live
            // object is pooled or rebound. A pooled/rebound object that still
            // carries a host lease, or that the world layer recorded as removed,
            // must stay refused rather than silently become locally authoritative.
            if (ReflectionWorldRememberedProjection(p, out id))
                return ClientReflectionProjection.Unavailable;
            return ClientReflectionProjection.NotProjection;
        }

        private bool RememberedClientReflectionProjection(Projectile p)
        {
            return p != null && IsClient && clientReflectionSeenProjects.ContainsKey(p);
        }

        // 2026-10-27（长局卡顿）：上面这张记忆表从不清空——它必须比世界表活得久，好让对象池里回来的
        // 同一个实例不被当成本地新弹丸。但已被 Unity 销毁的实例永远不会再回来；留着它们只会把托管壳
        // 及其字段引用的整串对象一直钉在堆上（客机每见过一颗主机弹丸就多一条，跨层累积），
        // 堆越大 Boehm GC 每次停顿越长。每次换层只摘掉已销毁的 key（Unity 的 == null），活实例一条不动，语义不变。
        private readonly List<Projectile> clientReflectionPruneScratch = new List<Projectile>();

        private void PruneClientReflectionSeenProjects()
        {
            if (clientReflectionSeenProjects.Count == 0) return;
            int before = clientReflectionSeenProjects.Count;
            clientReflectionPruneScratch.Clear();
            foreach (KeyValuePair<Projectile, uint> entry in clientReflectionSeenProjects)
                if (entry.Key == null) clientReflectionPruneScratch.Add(entry.Key);
            for (int i = 0; i < clientReflectionPruneScratch.Count; i++)
                clientReflectionSeenProjects.Remove(clientReflectionPruneScratch[i]);
            nativeReflectionMetrics.clientReflectionPruned += clientReflectionPruneScratch.Count;
            // #367 取证：每次换层一行（有界），记录表在摘除前后的大小与累计摘除数。
            LogBoth("REFLECT-SEEN-PRUNE before=" + before + " pruned=" + clientReflectionPruneScratch.Count
                + " kept=" + clientReflectionSeenProjects.Count + " totalPruned=" + nativeReflectionMetrics.clientReflectionPruned);
            clientReflectionPruneScratch.Clear();
        }

        // The world tables are the only place a client learns that an object is a
        // host projection, and the world layer drops entries the moment a
        // projection retires. Mirroring the tables into the reflection layer's own
        // memory while they still exist is what makes that teardown survivable:
        // clearing the world tables must not read as a fresh local lifecycle.
        // Only objects the world actually filed under a matching record are taken.
        private void RememberClientReflectionProjections()
        {
            if (!IsClient) return;
            MarkLeaseTopologyDirty(0u, null);
            foreach (KeyValuePair<Projectile, uint> entry in projectilesState.remoteProjectileIds)
            {
                if (entry.Key == null) continue;
                NetworkProjectile world;
                if (!projectilesState.remoteProjectiles.TryGetValue(entry.Value, out world) || world == null
                    || world.id != entry.Value
                    || !ReferenceEquals(world.projectile, entry.Key)) continue;
                clientReflectionSeenProjects[entry.Key] = entry.Value;
            }
        }

        // The world layer hands the pair over at the exact moment it creates or
        // removes the bidirectional mapping, so this record is authoritative by
        // construction: it never has to re-derive identity from tables that are
        // already mid-change. Registration and retirement are the same fact -- the
        // host told us about this projectile -- which is precisely what must outlive
        // a bare table teardown.
        private void RememberClientReflectionProjection(Projectile projectile, uint id)
        {
            if (!IsClient || id == 0u) return;
            if (projectile != null) clientReflectionSeenProjects[projectile] = id;
            MarkLeaseTopologyDirty(id, projectile);
        }

        private void ForgetClientReflectionBirth(Projectile p)
        {
            uint id;
            if (p == null || !IsClient || !clientReflectionSeenProjects.TryGetValue(p, out id)) return;
            // A completed OnSpawned is a real new lifecycle, but while a client
            // replica is being spawned or parked in preparedProjectileIds the
            // pooled object is being re-issued as a host projection, not a local
            // shot. Only forget once outside replica spawn and no live or prepared
            // world binding remains.
            NetworkProjectile state;
            if (spawningRemoteProjectileReplica > 0 || projectilesState.preparedProjectileIds.ContainsKey(p)) return;
            if (projectilesState.remoteProjectileIds.ContainsKey(p)) return;
            if (projectilesState.remoteProjectiles.TryGetValue(id, out state) && state != null
                && ReferenceEquals(state.projectile, p)) return;
            clientReflectionSeenProjects.Remove(p);
        }

        private bool ReflectionWorldRememberedProjection(Projectile p, out uint id)
        {
            id = 0u;
            if (p == null) return false;
            // The world layer retires a projection by clearing both tables. That
            // clears the world's own evidence, so the reflection layer keeps its
            // own memory of the object: a pooled object that comes back through
            // OnSpawned without a fresh local registration is still the retired
            // host object and must not become locally authoritative.
            uint remembered;
            if (clientReflectionSeenProjects.TryGetValue(p, out remembered))
            {
                id = remembered;
                return true;
            }
            foreach (NetworkProjectile world in projectilesState.remoteProjectiles.Values)
            {
                if (world != null && ReferenceEquals(world.projectile, p) && !world.reflectionLeaseRetired)
                {
                    id = world.id;
                    return true;
                }
            }
            foreach (KeyValuePair<Projectile, uint> pair in projectilesState.remoteProjectileIds)
            {
                if (ReferenceEquals(pair.Key, p))
                {
                    id = pair.Value;
                    return true;
                }
            }
            return false;
        }

        private ReflectionTransportPeer ReflectionLeasePeer(NetworkProjectile state)
        {
            foreach (ReflectionTransportPeer peer in reflectionTransportPeers.Values)
            {
                if (!ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null
                    || !ReferenceEquals(peer.delivery, state.reflectionLeaseChannel)) continue;
                return peer;
            }
            return null;
        }

        // Encodes the refused local reflection as a real Request message and
        // puts it on the authenticated delivery channel. Returns true only when
        // the request actually left the client: a request that could not be
        // sent must not pretend the host has been asked.
        private bool ForwardClientReflectionRequest(Projectile p, GameActor newOwner, bool retarget,
            float minimumSpeed, float scale, float damage, float spread)
        {
            uint id;
            NetworkProjectile state;
            if (!projectilesState.remoteProjectileIds.TryGetValue(p, out id) || !projectilesState.remoteProjectiles.TryGetValue(id, out state)
                || state == null || state.reflectionLease == null) return false;
            ReflectionTransportPeer peer = ReflectionLeasePeer(state);
            if (peer == null || peer.delivery == null || !ReflectionTransportPeerCurrent(peer)) return false;
            ClientReflectionPending previous = null;
            int requests = 0;
            foreach (ClientReflectionPending item in clientReflectionPending)
            {
                if (item.request != null && ++requests >= ClientReflectionPending.ReportCapacity) return false;
                if (previous == null && ReferenceEquals(item.projectile, p)) previous = item;
            }
            ClientReflectionPending pending = previous;
            if (pending == null || pending.reportTracker)
            {
                pending = new ClientReflectionPending { projectile = p, id = id };
                if (previous != null && previous.grant != null
                    && previous.grant.Request.ExpectedLease.SameProjectile(state.reflectionLease.Lease)
                    && previous.grant.Request.Requester.Equals(peer.delivery.Route.Local))
                    pending.nextRequest = previous.nextRequest;
            }
            if (pending.request != null) return false;
            ProjectileReflectionActor ownerIdentity;
            if (!TryDescribeReflectionActor(newOwner, out ownerIdentity)) return false;
            byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(
                state.reflectionLease.Lease, new ProjectileReflectionInvocation { NewOwner = ownerIdentity,
                    Retarget = retarget, MinimumSpeed = minimumSpeed, Scale = scale, Damage = damage,
                    Spread = spread });
            if (invocation == null) return false;
            // The parent entry is the only thing that may run this reflection:
            // without it there is no faithful context to replay, so the local
            // call stays refused rather than executed against a host projection.
            NativeReflectionCallerScope caller = nativeReflectionCaller;
            if (caller == null || !caller.clientDeferred) return false;
            // Whole-entry replays and immediate tails retain the same parent record.
            // The latter keep their shared work on the original stack and use only
            // the recorded arguments when each projectile's grant arrives.
            if (caller.deferred != null) pending.deferred = caller.deferred;
            else if (!caller.immediate) return false;
            // Each host projection carries its own authority object with its own
            // participant stream and its own receiver, so numbering is per
            // projectile: every projectile's first request is delivery 1. A
            // client-wide counter would make the second projectile ask for a
            // sequence its own stream never expects, and the host would never
            // admit it.
            if (pending.nextRequest >= ulong.MaxValue - 1UL
                || nativeReflectionMetrics.clientReflectionNextTransaction >= ulong.MaxValue - 1UL) return false;
            ulong sequence = pending.nextRequest + 1UL;
            // Business identity spans projectiles; only delivery numbering is local.
            ulong transaction = nativeReflectionMetrics.clientReflectionNextTransaction + 1UL;
            // The requester is the local client, not the host that currently
            // holds the lease: the host authenticates the message against the
            // delivery route's remote identity, and the peer route's local side
            // is this client.
            ProjectileReflectionParticipant requester = peer.delivery.Route.Local;
            if (!requester.IsValid) return false;
            ProjectileReflectionRequest request = new ProjectileReflectionRequest(
                state.reflectionLease.Lease, requester, sequence, transaction,
                ProjectileReflectionObservationCodec.Hash(invocation));
            if (!request.IsValid) return false;
            // The endpoint expects this exact request. Expect() binds the
            // delivery identity, so a later Grant is only accepted when it
            // carries the very same command back.
            // Two things must not overwrite the record of the invocation that ran, and
            // neither of them is a fresh reflection: a contact that arrives while this
            // projectile's granted replay is still on the stack, and one that arrives
            // while a grant is in flight but not yet executed. A spent transaction is
            // not in flight -- the next legitimate reflection has to be able to start,
            // which is what a blanket "already granted" refusal broke.
            // The refusal is bound to this account, not to the process: a different
            // projectile that touches down inside that replay is its own contact and has
            // to earn its own account, and a global refusal would silently drop it.
            if (clientReflectionReplayInProgress
                && ReferenceEquals(pending.deferred, clientReflectionReplaying)) return false;
            if (pending.granted && !pending.consumed) return false;
            ProjectileReflectionEndpoint endpoint = new ProjectileReflectionEndpoint(
                state.reflectionLease.Lease, peer.delivery.Route.Remote, requester);
            if (!endpoint.Expect(request)) return false;
            ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Request, request, new ProjectileReflectionParticipant(),
                0u, 0u, TxnState.Unknown, invocation, null);
            if (message == null || !QueueProjectileReflectionMessage(peer.handle, message)) return false;
            FlushReflectionTransportBatch(peer.handle, 4);
            if (pending.deferred != null) pending.deferred.waiting = true;
            pending.nextRequest = sequence;
            nativeReflectionMetrics.clientReflectionNextTransaction = transaction;
            // A fresh request starts a fresh execution. The token of the round
            // trip before it was spent, and carrying it over would make the next
            // granted replay look already consumed and abort the entry, so a
            // second legitimate reflection could never run.
            pending.granted = false;
            pending.consumed = false;
            pending.bodyCompleted = false;
            pending.grant = null;
            pending.request = request;
            pending.requestChannel = peer.delivery;
            pending.grantDeadline = Time.unscaledTime + RemoteProjectileExpirySeconds;
            pending.lease = state.reflectionLease;
            pending.invocation = invocation;
            pending.endpoint = endpoint;
            pending.retarget = retarget;
            pending.ownerActor = newOwner;
            pending.minimumSpeed = minimumSpeed;
            pending.scale = scale;
            pending.damage = damage;
            pending.spread = spread;
            if (!ReferenceEquals(previous, pending))
            {
                int previousIndex = previous == null ? -1 : clientReflectionPending.IndexOf(previous);
                if (previousIndex < 0) clientReflectionPending.Add(pending);
                else if (previous.applied != null && !previous.confirmed)
                    clientReflectionPending.Insert(previousIndex, pending);
                else clientReflectionPending[previousIndex] = pending;
            }
            nativeReflectionMetrics.clientReflectionForwarded++;
            return true;
        }

        // Client half: the host answered our Request with a Grant. The endpoint
        // we bound at send time is the only thing that may promote the lease:
        // the granted lease becomes local, TryBeginExecution opens the single
        // authorized window, and the caller's full synchronous tail runs inside
        // that window. Nothing is applied before the grant is authenticated.
        private bool HandleProjectileReflectionGrant(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (!IsClient || hosting || peer == null || !ReflectionTransportPeerCurrent(peer)
                || message == null || peer.delivery == null)
            {
                nativeReflectionMetrics.clientReflectionGrantRejection = "gate";
                return false;
            }
            ProjectileReflectionGrant grant = message.Grant();
            if (grant == null || !peer.delivery.Route.Contains(grant.Lease))
            {
                nativeReflectionMetrics.clientReflectionGrantRejection = "route";
                return false;
            }
            nativeReflectionMetrics.clientReflectionGrantDelivery = grant.Request.DeliverySequence;
            nativeReflectionMetrics.clientReflectionGrantLeaseVersion = grant.Lease.Version;
            ClientReflectionPending pending = null;
            foreach (ClientReflectionPending item in clientReflectionPending)
            {
                if (item.request == null) continue;
                nativeReflectionMetrics.clientReflectionRequestDelivery = item.request.DeliverySequence;
                if (item.request.SameDelivery(grant.Request)) { pending = item; break; }
            }
            // A grant for a command this client never issued, or one whose lease
            // does not continue the request's lease, is not ours to execute.
            if (pending == null || pending.endpoint == null || !ReferenceEquals(pending.requestChannel, peer.delivery)
                || Time.unscaledTime >= pending.grantDeadline
                || !grant.Lease.SameProjectile(pending.request.ExpectedLease)
                || grant.Lease.Version != pending.request.ExpectedLease.Version + 1UL)
            {
                nativeReflectionMetrics.clientReflectionGrantRejection = "pending " + (pending == null ? "none" : "lease");
                return false;
            }
            // The invocation must still be the exact command the local caller
            // asked for; a grant that rewrites it would execute a different
            // reflection than the one this endpoint expects.
            byte[] invocation = message.Invocation;
            if (invocation == null || invocation.Length == 0
                || ProjectileReflectionObservationCodec.Hash(invocation) != pending.request.PayloadHash)
            {
                nativeReflectionMetrics.clientReflectionGrantRejection = "invocation";
                return false;
            }
            if (!pending.endpoint.TryBeginExecution(grant))
            {
                nativeReflectionMetrics.clientReflectionGrantRejection = "begin " + pending.endpoint.ExecutionState;
                nativeReflectionMetrics.clientReflectionRejected++;
                return false;
            }
            pending.grant = grant;
            pending.granted = true;
            ApplyGrantedClientReflection(peer, pending, grant, message.StateBytes);
            return true;
        }

        // Runs the granted reflection and the caller's complete synchronous tail
        // inside the endpoint's authorized window, then reports the result the
        // host must see. A failure here is reported as indeterminate, never as
        // a success.
        // Executes the one reflection this projectile was granted, plus only the tail
        // that truly depends on that reflection. The parent entry is never re-entered:
        // re-running it would walk every unrelated synchronous path again (Gun arc
        // damage, breakable damage, the alreadyHit rewrite, the Silencer paths that
        // have nothing to do with reflection), which the host never authorized.
        //
        // The shipped ReflectBulletsInRange loop body, read from the real IL, is:
        //   IL_00A0..IL_00AF  ReflectBullet(projectile, retarget, newOwner,
        //                                    minSpeed, scale, damage, 0f)
        //   IL_00B4..IL_00B7  num++            (the entry's own return count)
        //   IL_00B8..IL_00BA  if (!applyPostprocess) skip the tail
        //   IL_00BF..IL_00C5  if (!(newOwner is PlayerController)) skip the tail
        //   IL_00CA..IL_00D6  SpawnManager.PoolManager.Remove(projectile.transform)
        //   IL_00DB..IL_00E8  ((PlayerController)newOwner)
        //                         .CustomPostProcessProjectile(projectile, 1f)
        // The counter belongs to the caller's stack and cannot be replayed, so what is
        // reproduced here is the reflection and the two calls that act on the object.
        private bool ExecuteGrantedClientReflection(ClientReflectionPending pending)
        {
            NativeReflectionDeferredCall deferred = pending == null ? null : pending.deferred;
            if (deferred == null || deferred.method == null || deferred.arguments == null) return false;
            // A static parent entry has no instance at all; only an instance method
            // needs one. Refusing a null instance outright rejected every static entry.
            if (!deferred.method.IsStatic && deferred.instance == null) return false;
            if (!NativeReflectionCallerCurrent(deferred.scope)) return false;
            if (!deferred.ClaimReplay(pending.projectile)) return false;
            // A whole-entry deferral is replayed once, so stamping the record and the
            // scope is right for it. A per-projectile entry keeps its record alive for
            // its other pending projectiles: stamping the whole scope here is what made
            // the first grant invalidate every sibling that was still waiting.
            if (!deferred.scope.immediate)
            {
                deferred.replayed = true;
                deferred.scope.replayed = true;
            }
            MethodInfo reflect = CachedReflectBulletMethod;
            if (reflect == null) return false;
            NativeReflectionCallerScope previous = nativeReflectionCaller;
            NativeReflectionDeferredCall previousReplay = clientReflectionReplaying;
            bool previousInProgress = clientReflectionReplayInProgress;
            // Two separate facts, never one: whether the real body ran, and whether the
            // tail that belongs to it finished. A single "consumed" flag cannot tell
            // them apart, and reporting either alone as completion is what let a
            // refused or partial reflection look successful.
            bool reflected = false;
            bool tailed = false;
            try
            {
                reflectionCallerStack.BindReplay(deferred);
                clientReflectionReplaying = deferred;
                clientReflectionReplayInProgress = true;
                // The guard window is opened here, not only inside the deferred-call
                // replay: this is the same authorized window, and the entry's own guard
                // question has to be answered from the record the contact was accepted
                // under. Left closed, an animation state that moved during the round
                // trip would drop an entry the host had already authorized.
                deferred.authorized = true;
                if (!deferred.wholeEntry)
                {
                    // A per-projectile entry stays on the stack and runs its own body
                    // for every projectile it sweeps, so only this projectile's inner
                    // reflection is executed here, and the tail that belongs to that
                    // one projectile is reproduced right after it.
                    //
                    // Every parameter is the one the intercepted call really carried.
                    // The spread is not hard-coded: ReflectBulletsInRange happens to
                    // pass zero, but another entry point may not, and the recorded
                    // value is the truth. ReflectBullet is static, so it has no
                    // receiver: the recorded parent instance is the context the tail
                    // belongs to, not this call's target. Passing it here would be a
                    // fabricated receiver for a static method.
                    reflect.Invoke(null, new object[] { pending.projectile, pending.retarget,
                        pending.ownerActor, pending.minimumSpeed, pending.scale, pending.damage,
                        pending.spread });
                    // A consumed token is not evidence that the body ran: the token is
                    // claimed before the call, so a throwing or refused call would still
                    // look consumed. Only a call that returned normally counts.
                    // A claimed token says nothing on its own: the body may still have been
                    // skipped by another prefix. Both facts are required.
                    reflected = pending.consumed && pending.bodyCompleted;
                    // The whole tail belongs inside this projectile's authorization window:
                    // it runs while the granted context is still bound, so a nested
                    // execution sees the same window instead of a torn-down context.
                    if (reflected) tailed = RunGrantedReflectionTail(pending, deferred);
                }
                else
                {
                    // A whole-entry deferral suppressed the entry before it started, so
                    // the entry itself is what has to run -- exactly once. Its own body
                    // reaches ReflectBullet through its inner call, which is what claims
                    // this grant, and then carries on into its own ammo, audio, movement,
                    // reinitialise and collision tail. Reconstructing that tail by hand
                    // would be a second, invented copy of the game's own code, and the
                    // first copy is already sitting right here, unrun.
                    deferred.method.Invoke(deferred.instance, deferred.arguments);
                    reflected = pending.consumed && pending.bodyCompleted;
                    // The entry's own body is its tail: nothing is reproduced after it.
                    tailed = reflected;
                }
            }
            catch (Exception e)
            {
                LogBoth("Granted client reflection failed: " + e.GetType().Name + " " + e.Message);
                reflected = false;
                tailed = false;
            }
            finally
            {
                // Restore, never clear: a nested granted execution must get its own
                // in-progress state back instead of having it stamped out.
                clientReflectionReplayInProgress = previousInProgress;
                clientReflectionReplaying = previousReplay;
                reflectionCallerStack.RestoreAfterReplay(previous);
                // The window closes with the call: a later, unrelated query must get
                // the shipped answer again.
                deferred.authorized = false;
            }
            // Completion is the conjunction: the real body ran AND the tail that
            // belongs to this projectile finished. A consumed token, a refusal, a
            // repeat or a partial tail must never be reported as completed.
            return reflected && tailed;
        }

        // The applyPostprocess tail of the shipped loop body, per projectile. Both
        // steps are gated exactly the way the shipped IL gates them -- first on the
        // entry's own applyPostprocess argument, then on the new owner really being a
        // PlayerController. The types are resolved by name because only the real game
        // assemblies carry SpawnManager and the custom postprocess entry point.
        // A parent is only the one the IL was read from if its declaring type, its
        // staticness, its return type and its complete parameter sequence all agree,
        // in order. Checking one position, or a count, would let a different method
        // with a same-shaped argument list inherit this tail.
        private static bool ReflectionParentMatches(MethodBase parent, Type declaring, string name,
            bool isStatic, Type returnType, Type[] parameters)
        {
            if (parent == null || declaring == null || parameters == null) return false;
            if (parent.DeclaringType != declaring || parent.Name != name) return false;
            if (parent.IsStatic != isStatic) return false;
            MethodInfo method = parent as MethodInfo;
            if (method == null || method.ReturnType != returnType) return false;
            ParameterInfo[] actual = method.GetParameters();
            if (actual.Length != parameters.Length) return false;
            for (int i = 0; i < actual.Length; i++)
                if (actual[i].ParameterType != parameters[i]) return false;
            return true;
        }

        private static bool RunGrantedReflectionTail(ClientReflectionPending pending,
            NativeReflectionDeferredCall deferred)
        {
            Projectile projectile = pending.projectile;
            if (projectile == null) return false;
            // Gun.HandleHeroSwordSlash writes the slash id it was called with onto the
            // projectile it just reflected (IL_0136..IL_0139). That id is the entry's
            // third declared argument, so it comes from the recorded parent arguments
            // and never from a re-read of live state. The arc damage, the breakable
            // damage and the caller's alreadyHit list sit outside this and keep their
            // one synchronous pass.
            // The tail belongs to a named parent, matched by declaring type and full
            // parameter list -- never by name alone. Two entries can share a parameter
            // position and mean entirely different things there.
            MethodBase parent = deferred.method;
            if (ReflectionParentMatches(parent, typeof(Gun), "HandleHeroSwordSlash", false,
                typeof(void),
                new Type[] { typeof(List<SpeculativeRigidbody>), typeof(Vector2), typeof(int) }))
            {
                if (!(deferred.arguments[2] is int)) return false;
                projectile.LastReflectedSlashId = (int)deferred.arguments[2];
                return true;
            }
            // SilencerInstance.DestroyBulletsInRange reaches its reflection with no tail
            // at all: the shipped branch bypasses useCallback, the callback and DieInAir.
            // Having nothing to reproduce is not a failure -- reporting it as one would
            // mark a reflection that already changed the projectile as indeterminate.
            if (ReflectionParentMatches(parent, typeof(SilencerInstance), "DestroyBulletsInRange",
                true, typeof(void),
                new Type[] { typeof(Vector2), typeof(float), typeof(bool), typeof(bool),
                    typeof(PlayerController), typeof(bool), typeof(float?), typeof(bool),
                    typeof(Action<Projectile>) })) return true;
            if (ReflectionParentMatches(parent, typeof(ActiveShieldItem), "PreventBulletCollisions",
                false, typeof(void),
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) })) return true;
            if (ReflectionParentMatches(parent, typeof(ReflectShieldPlayerItem), "OnPreCollision",
                false, typeof(void),
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) })) return true;
            if (ReflectionParentMatches(parent, typeof(KnifeShieldEffect), "OnPreCollision",
                false, typeof(void),
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) }))
            {
                AccessTools.Method(typeof(KnifeShieldEffect), "DestroyKnife",
                    new Type[] { typeof(SpeculativeRigidbody) }).Invoke(deferred.instance,
                        new object[] { deferred.arguments[0] });
                return true;
            }
            if (ReflectionParentMatches(parent, typeof(AgunimReflectProjectile), "OnPreRigidbodyCollision",
                false, typeof(void),
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) })) return true;
            // PassiveReflectItem.ReflectBulletsInRange is the only parent whose tail is
            // reproduced here: its argument 7 is applyPostprocess, and the pool removal
            // and CustomPostProcessProjectile follow the inner reflection.
            if (!ReflectionParentMatches(parent, typeof(PassiveReflectItem), "ReflectBulletsInRange",
                true, typeof(int),
                new Type[] { typeof(Vector2), typeof(float), typeof(bool), typeof(GameActor),
                    typeof(float), typeof(float), typeof(float), typeof(bool) })) return false;
            // SilencerInstance.DestroyBulletsInRange never reaches this point: its
            // argument 7 is useCallback and argument 8 carries the callback, and its
            // reflection branch bypasses the callback and DieInAir entirely. Running the
            // range tail for it would invent work the shipped body never does, so it is
            // refused by the type match above rather than excused by a shared position.
            bool applyPostprocess = deferred.arguments[7] is bool && (bool)deferred.arguments[7];
            if (!applyPostprocess) return true;
            PlayerController owner = pending.ownerActor as PlayerController;
            // The shipped IL skips the whole tail when the new owner is not a
            // controller, so skipping here is the shipped behaviour, not a failure.
            if (owner == null) return true;
            // The shipped branch always removes the object from the spawn pool before
            // the postprocess. A host without SpawnManager cannot reproduce that, and
            // skipping it silently would report a tail as done that never ran.
            Type spawnManager = AccessTools.TypeByName("SpawnManager");
            if (spawnManager == null) return false;
            PropertyInfo pool = AccessTools.Property(spawnManager, "PoolManager");
            object poolInstance = pool == null ? null : pool.GetValue(null, null);
            MethodInfo remove = poolInstance == null ? null
                : AccessTools.Method(poolInstance.GetType(), "Remove", new Type[] { typeof(Transform) });
            if (poolInstance == null || remove == null) return false;
            remove.Invoke(poolInstance, new object[] { projectile.transform });
            MethodInfo postprocess = AccessTools.Method(typeof(PlayerController),
                "CustomPostProcessProjectile", new Type[] { typeof(Projectile), typeof(float) });
            if (postprocess == null) return false;
            postprocess.Invoke(owner, new object[] { projectile, 1f });
            return true;
        }

        private void ApplyGrantedClientReflection(ReflectionTransportPeer peer,
            ClientReflectionPending pending, ProjectileReflectionGrant grant, byte[] stateBytes)
        {
            NativeReflectionSnapshot applied = null;
            NetworkProjectile predWorld = null;
            ClientReflectionPredictionState priorPred = default(ClientReflectionPredictionState);
            if (pending != null && projectilesState.remoteProjectiles.TryGetValue(pending.id, out predWorld) && predWorld != null)
            {
                priorPred = predWorld.reflectionPrediction;
                predWorld.reflectionPrediction = default(ClientReflectionPredictionState);
            }
            bool prevSuppress = ProjectileReflectionAgunimNative.SuppressPredictedFeedback;
            bool prevAudio = ProjectileReflectionAgunimNative.SuppressPredictedAudio;
            bool prevFriction = ProjectileReflectionAgunimNative.SuppressPredictedFriction;
            bool prevVfx = ProjectileReflectionAgunimNative.SuppressPredictedVfx;
            try
            {
                if (priorPred.FeedbackPlayedMask != 0)
                {
                    ProjectileReflectionAgunimNative.SuppressPredictedFeedback = true;
                    ProjectileReflectionAgunimNative.SuppressPredictedAudio = (priorPred.FeedbackPlayedMask & 1) != 0;
                    ProjectileReflectionAgunimNative.SuppressPredictedVfx = (priorPred.FeedbackPlayedMask & 2) != 0;
                    ProjectileReflectionAgunimNative.SuppressPredictedFriction = (priorPred.FeedbackPlayedMask & 4) != 0;
                }
                // The grant carries the host's stopped state: that block is the
                // pre-state the authorized reflection must start from. Restoring
                // it first is what makes the replayed parent call reflect the
                // object the host actually authorized, instead of a stale local
                // replica still holding older motion, older damage and older
                // collision bits. Only after that may the parent entry run, and
                // its whole synchronous tail -- ammo, audio, position, rigidbody
                // reinitialize, collision skips -- runs in the same window. The
                // result is captured after the parent caller has truly finished,
                // never from the pre-execution stopped state the host sent.
                applied = RestoreGrantedClientReflection(pending, grant, stateBytes)
                    && ExecuteGrantedClientReflection(pending)
                    ? CaptureGrantedClientReflection(pending, grant.Lease) : null;
            }
            catch (Exception e)
            {
                LogBoth("Granted client reflection failed: " + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                ProjectileReflectionAgunimNative.SuppressPredictedFeedback = prevSuppress;
                ProjectileReflectionAgunimNative.SuppressPredictedAudio = prevAudio;
                ProjectileReflectionAgunimNative.SuppressPredictedFriction = prevFriction;
                ProjectileReflectionAgunimNative.SuppressPredictedVfx = prevVfx;
            }
            if (applied != null && predWorld != null && priorPred.Active && pending != null)
                BeginClientReflectionConvergence(predWorld, pending.projectile, priorPred);
            uint resultHash = applied == null ? 0u : applied.hash;
            byte state = pending.endpoint.CompleteExecution(grant, resultHash);
            // The granted window is over. Hand the lease back so the authority
            // that resumed its own simulation is not sharing the same lease with
            // this endpoint, which would leave two ends owning one projectile.
            pending.endpoint.HandBackAuthority(grant);
            // An Executed report must carry the very state block it hashes to,
            // otherwise the codec refuses to build it and the host would never
            // learn that the client actually reflected anything.
            ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Applied, grant.Request, grant.PreviousHolder,
                grant.ReleasedStateHash, resultHash, state, pending.invocation,
                applied == null ? null : applied.encoded);
            if (message != null)
            {
                // The report is kept, not just sent: the authority only becomes
                // usable again once it has the result, so a delivery lost on the
                // wire has to be re-sent rather than silently dropping the lease.
                float now = Time.unscaledTime;
                PruneClientReflectionReports(now, true);
                pending.applied = message;
                pending.confirmed = false;
                pending.reportRoute = peer.delivery.Route;
                pending.reportStartedAt = now;
                pending.reportBackoff = ProjectileReflectionDeliveryChannel.RetrySeconds;
                pending.reportAt = now + pending.reportBackoff;
                if (QueueProjectileReflectionMessage(peer.handle, message))
                {
                    nativeReflectionMetrics.clientReflectionReported++;
                    FlushReflectionTransportBatch(peer.handle, 4);
                }
            }
            int pendingIndex = clientReflectionPending.IndexOf(pending);
            if (pendingIndex >= 0)
                clientReflectionPending[pendingIndex] = pending.CreateReportTracker();
            if (state == TxnState.Executed) nativeReflectionMetrics.clientReflectionApplied++;
            else nativeReflectionMetrics.clientReflectionIndeterminate++;
        }

        // The host's stopped state becomes the local projection's pre-state. The
        // replica is a mirror of the authority, and its motion, damage and
        // collision bits may be older than the release the host just performed,
        // so every component the release captured is written back before the
        // authorized parent call reads them.
        private bool RestoreGrantedClientReflection(ClientReflectionPending pending,
            ProjectileReflectionGrant grant, byte[] stateBytes)
        {
            if (pending == null || grant == null || stateBytes == null || stateBytes.Length == 0) return false;
            Projectile projectile = pending.projectile;
            if (projectile == null || projectile.specRigidbody == null || projectile.baseData == null) return false;
            uint id;
            NetworkProjectile state;
            if (!projectilesState.remoteProjectileIds.TryGetValue(projectile, out id) || id != pending.id
                || !projectilesState.remoteProjectiles.TryGetValue(id, out state) || state.id != id
                || !ReferenceEquals(state.projectile, projectile)) return false;
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            // The block was captured while the host still held the released
            // lease, so it is bound to that lease and not to the promoted one the
            // grant carries. Reading it against the granted version would reject
            // every grant the host ever issues.
            if (!ProjectileReflectionStateCodec.TryRead(stateBytes, grant.Request.ExpectedLease,
                out observation, out agunim)) return false;
            GameActor owner;
            SpeculativeRigidbody shooter;
            if (!TryResolveReflectionActor(observation.Owner, out owner)
                || !TryResolveReflectionShooter(observation.Shooter, out shooter)) return false;
            SpeculativeRigidbody body = projectile.specRigidbody;
            bool projectileEnabled = projectile.enabled, bodyEnabled = body.enabled;
            try
            {
                projectile.enabled = false;
                body.enabled = false;
                // Identity first: the parent call reads Owner and Shooter to
                // decide who the reflected bullet now belongs to, so restoring
                // the motion without the owner would still reflect a bullet that
                // belongs to the wrong end.
                projectile.Owner = owner;
                projectile.Shooter = shooter;
                ApplyReflectionObservation(projectile, observation);
                projectile.UpdateCollisionMask();
                if (projectile.specRigidbody != null) projectile.specRigidbody.Reinitialize();
                bool restored = ProjectileReflectionAgunimNative.TryRestoreStopped(projectile, agunim);
                if (!restored && ProjectileReflectionAgunimNative.IsReflectable(projectile))
                    LogBoth("RestoreGrantedClientReflection failed TryRestoreStopped for id=" + pending.id);
                return restored;
            }
            finally
            {
                projectile.enabled = projectileEnabled;
                body.enabled = bodyEnabled;
            }
        }

        private void RetireClientReflectionExecution(Projectile projectile)
        {
            if (ReferenceEquals(projectile, null)) return;
            for (int index = clientReflectionPending.Count - 1; index >= 0; index--)
            {
                ClientReflectionPending pending = clientReflectionPending[index];
                if (!ReferenceEquals(pending.projectile, projectile)) continue;
                bool executing = pending.endpoint != null && pending.endpoint.ExecutionState == TxnState.Executing;
                if (pending.endpoint != null) pending.endpoint.Close();
                pending.projectile = null;
                pending.request = null;
                pending.deferred = null;
                pending.ownerActor = null;
                pending.consumed = true;
                pending.reportTracker = true;
                if (!executing && (pending.applied == null || pending.confirmed)) clientReflectionPending.RemoveAt(index);
            }
        }

        // The applied state is the post-execution state of the projection the
        // granted reflection ran against, encoded under the granted lease so its
        // hash is a state block the host can verify instead of a claim it must
        // trust.
        private NativeReflectionSnapshot CaptureGrantedClientReflection(ClientReflectionPending pending,
            ProjectileReflectionLease encodeLease)
        {
            Projectile projectile = pending.projectile;
            uint id;
            NetworkProjectile state;
            if (projectile == null || !projectilesState.remoteProjectileIds.TryGetValue(projectile, out id)
                || id != pending.id || !projectilesState.remoteProjectiles.TryGetValue(id, out state)
                || !ReferenceEquals(state.projectile, projectile)) return null;
            return CaptureNativeReflectionFrame(projectile, true, encodeLease);
        }

        // Host half of the result: the client reports what its authorized replay
        // actually produced, and the host only accepts a result hash that matches
        // the grant it really issued to that same requester. The lease then
        // returns to Stable and can be granted again.
        private bool HandleProjectileReflectionApplied(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (IsClient || !hosting || peer == null || !ReflectionTransportPeerCurrent(peer)
                || message == null || message.Request == null || peer.delivery == null) return false;
            ProjectileReflectionRequest request = message.Request;
            if (!request.Requester.Equals(peer.delivery.Route.Remote)
                || !peer.delivery.Route.Contains(request.ExpectedLease)) return false;
            Projectile projectile = ReflectionProjectileOf(request.ExpectedLease);
            HostProjectileReflection entry;
            if (projectile == null || !hostProjectileReflections.TryGetValue(projectile, out entry)
                || entry == null || !HostReflectionCurrent(entry)
                || entry.id != request.ExpectedLease.ProjectileId) return false;
            ProjectileReflectionGrant grant = message.Grant();
            if (grant == null) return false;
            if (message.State == TxnState.Indeterminate)
            {
                // The granted execution could not be carried out faithfully, so
                // the host marks the stream indeterminate instead of pretending
                // the reflection succeeded.
                return entry.authority.ReportIndeterminate(grant, peer.delivery.Route.Remote);
            }
            // A repeated report is the client re-sending because the first
            // confirmation was lost. The execution is already adopted, so the
            // host answers with that same request's result instead of adopting
            // the very same execution twice.
            if (FindAdoptedReflectionResult(entry, request) != null)
                return entry.authority.ReportApplied(grant, peer.delivery.Route.Remote, message.ResultHash)
                    && SendProjectileReflectionResult(peer, entry, message);
            // The grant is checked against the authority's live state before the
            // reported state is reproduced, so a report that cannot belong to the
            // outstanding release never mutates the authoritative object at all.
            if (entry.authority.Phase != ProjectileReflectionPhase.AwaitingApplication
                || !entry.authority.Holder.Equals(peer.delivery.Route.Remote)
                || !entry.authority.CurrentLease.Equals(grant.Lease)) return false;
            // The state the client reports is reproduced and hash-checked before
            // anything about the handoff is committed, so a report the host
            // cannot reproduce leaves the exchange exactly where it was instead
            // of closing it around a state nobody verified.
            if (!ReproduceGrantedClientReflection(entry, grant, message.StateBytes, message.ResultHash)
                || !entry.endpoint.TryResumeAuthority(grant, message.ResultHash)) return false;
            // Only now is the handoff committed: the authority has reproduced the
            // reported state and can name it as its own result.
            if (!entry.authority.ReportApplied(grant, peer.delivery.Route.Remote, message.ResultHash))
                return false;
            // The client's authorized execution is now the authoritative state:
            // the host adopts it, resumes its own simulation under the granted
            // lease and publishes again, so the reflection every other player
            // sees is the one the reflecting player actually performed.
            entry.adopted.Add(new AdoptedReflectionResult {
                request = grant.Request, state = entry.applied.encoded, hash = entry.applied.hash });
            if (entry.adopted.Count > ProjectileReflectionDeliveryChannel.Window) entry.adopted.RemoveAt(0);
            ResumeNativeReflection(entry);
            if (!entry.authority.ResumeAuthority(grant, peer.delivery.Route.Remote)) return false;
            NoteReflectionSnapshot(entry);
            nativeReflectionMetrics.clientReflectionApplied++;
            // The result closes the exchange on the client. Until it arrives the
            // client keeps re-sending its report, so the authority is never left
            // holding a lease that nobody owns.
            return SendProjectileReflectionResult(peer, entry, message);
        }

        private static AdoptedReflectionResult FindAdoptedReflectionResult(HostProjectileReflection entry,
            ProjectileReflectionRequest request)
        {
            if (entry == null || request == null) return null;
            for (int i = entry.adopted.Count - 1; i >= 0; i--)
            {
                AdoptedReflectionResult candidate = entry.adopted[i];
                if (candidate.request != null && candidate.request.SameDelivery(request)) return candidate;
            }
            return null;
        }

        // The final result of the granted reflection, sent back to the
        // participant that executed it. It carries the state block the host
        // adopted and the hash of that block, so the client confirms a result it
        // can verify rather than a bare acknowledgement.
        private bool SendProjectileReflectionResult(ReflectionTransportPeer peer, HostProjectileReflection entry,
            ProjectileReflectionMessage applied)
        {
            if (peer == null || peer.delivery == null || entry == null || applied == null
                || applied.Request == null) return false;
            ProjectileReflectionGrant grant = applied.Grant();
            if (grant == null) return false;
            // The answer carries the state of the request being confirmed, never
            // the newest state this projection happens to hold. A retry that
            // arrives after a later reflection must still be answered with its
            // own execution, otherwise the client would confirm a result it
            // never produced.
            AdoptedReflectionResult adopted = FindAdoptedReflectionResult(entry, applied.Request);
            if (adopted == null || adopted.state == null || adopted.hash == 0u
                || adopted.hash != ProjectileReflectionObservationCodec.Hash(adopted.state)) return false;
            ProjectileReflectionMessage result = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Result, grant.Request, grant.PreviousHolder,
                grant.ReleasedStateHash, adopted.hash, TxnState.Executed,
                applied.Invocation, adopted.state);
            if (result == null || !QueueProjectileReflectionMessage(peer.handle, result)) return false;
            nativeReflectionMetrics.hostReflectionResultsSent++;
            FlushReflectionTransportBatch(peer.handle, 4);
            return true;
        }

        // The host adopts what the granted client actually produced and takes
        // its own simulation back. Without this the authoritative projectile
        // would stay stopped for good: the authority would still name the client
        // as holder, the endpoint would still report that it owns nothing, and
        // every other player would keep seeing the old path while the reflecting
        // client saw the new one.
        // The host reproduces what the granted client actually produced on its
        // own authoritative object and proves it is the very state the client
        // reported. Nothing about the handoff is committed here: a report the
        // host cannot reproduce must leave the exchange open, because confirming
        // a state the authority never reached is exactly how a wrong host state
        // used to get accepted.
        private bool ReproduceGrantedClientReflection(HostProjectileReflection entry,
            ProjectileReflectionGrant grant, byte[] stateBytes, uint resultHash)
        {
            if (entry == null || grant == null || stateBytes == null || resultHash == 0u) return false;
            if (ProjectileReflectionObservationCodec.Hash(stateBytes) != resultHash) return false;
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            if (!ProjectileReflectionStateCodec.TryRead(stateBytes, grant.Lease, out observation, out agunim))
                return false;
            Projectile projectile = entry.projectile;
            if (projectile == null || projectile.specRigidbody == null) return false;
            GameActor owner;
            SpeculativeRigidbody shooter;
            if (!TryResolveReflectionActor(observation.Owner, out owner)
                || !TryResolveReflectionShooter(observation.Shooter, out shooter)) return false;
            entry.adoptedIdentity = false;
            entry.adoptedOwner = observation.Owner;
            entry.adoptedShooter = observation.Shooter;
            ApplyReflectionObservation(projectile, observation);
            if (!ProjectileReflectionAgunimNative.TryRestoreStopped(projectile, agunim)) return false;
            projectile.RemoveBulletScriptControl();
            if (projectile.Owner != null && projectile.Owner.specRigidbody != null)
                projectile.specRigidbody.DeregisterSpecificCollisionException(projectile.Owner.specRigidbody);
            projectile.Owner = owner;
            projectile.allowSelfShooting = false;
            projectile.SetNewShooter(shooter);
            projectile.UpdateCollisionMask();
            entry.applied = CaptureNativeReflection(entry);
            if (entry.applied == null) return false;
            // The post-state the authority now holds must be the very state the
            // client reported, byte for byte. This is the equality the two ends
            // are actually agreeing on.
            if (entry.applied.hash != resultHash) return false;
            // Assigning a ShadowPlayer (PlayerIDX = -1) to projectile.Owner sets
            // OwnerName = "secondaryplayer", which crashes HealthHaver.ApplyDamageDirectional
            // when GameManager.Instance.SecondaryPlayer is null.
            if (IsShadowPlayer(owner)) projectile.OwnerName = "remoteplayer";
            // An adopted reflection is a newer state than any world sample the
            // other ends already hold. Without stamping it, the published replica
            // keeps the sequence of the last local reflection -- or zero -- and
            // every receiving end treats it as stale, skips materializing it and
            // keeps showing the world layer's pre-reflection numbers. That is
            // exactly how the adopted collision bits used to be lost.
            entry.appliedWorldSequence = projectilesState.projectileSequence;
            ReadHostProjectile(projectilesState.hostProjectiles[entry.id]);
            return true;
        }

        // Inbound routing for the client half. The grant opens the authorized
        // window and the result closes it; both are "from authority" messages on
        // the same authenticated peer, so they share one dispatcher.
        private bool HandleInboundProjectileReflectionClient(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (message == null) return false;
            return message.Kind == ProjectileReflectionMessageKind.Result
                ? HandleProjectileReflectionResult(peer, message)
                : HandleProjectileReflectionGrant(peer, message);
        }

        // The host confirms what it adopted. The client verifies the block
        // against the hash it carries, so a confirmation that does not describe
        // a real state cannot retire the pending report.
        private void RememberClientReflectionResultTrace(uint hash, string outcome)
        {
            clientReflectionResultTrace.Add(hash + ":" + outcome);
            if (clientReflectionResultTrace.Count > 6) clientReflectionResultTrace.RemoveAt(0);
        }

        private bool HandleProjectileReflectionResult(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (!IsClient || hosting || peer == null || !ReflectionTransportPeerCurrent(peer)
                || message == null || message.Request == null || peer.delivery == null) return false;
            nativeReflectionMetrics.clientReflectionResultsSeen++;
            string resultOutcome = "pending";
            if (message.State == TxnState.Aborted && message.ResultHash != 0u)
            {
                for (int i = clientReflectionPending.Count - 1; i >= 0; i--)
                {
                    ClientReflectionPending pendingAborted = clientReflectionPending[i];
                    if (pendingAborted == null || pendingAborted.request == null) continue;
                    if (!pendingAborted.request.SameDelivery(message.Request)) continue;
                    if (pendingAborted.endpoint != null)
                        pendingAborted.endpoint.ObserveRejection(pendingAborted.request, TxnState.Aborted, message.ResultHash);
                    NetworkProjectile abortedWorld;
                    if (projectilesState.remoteProjectiles.TryGetValue(pendingAborted.id, out abortedWorld) && abortedWorld != null)
                        AbortClientReflectionPrediction(abortedWorld, "host-aborted");
                    else
                    {
                        if (pendingAborted.endpoint != null) pendingAborted.endpoint.Close();
                        clientReflectionPending.RemoveAt(i);
                    }
                    TriggerClientReflectionRejectGrace();
                    RememberClientReflectionResultTrace(message.ResultHash, "aborted");
                    return true;
                }
                return true;
            }
            if (message.State != TxnState.Executed || message.ResultHash == 0u)
            {
                nativeReflectionMetrics.clientReflectionResultRejection = "state=" + message.State;
                resultOutcome = "state";
                return false;
            }
            byte[] stateBytes = message.StateBytes;
            if (stateBytes == null || stateBytes.Length == 0
                || ProjectileReflectionObservationCodec.Hash(stateBytes) != message.ResultHash)
            {
                nativeReflectionMetrics.clientReflectionResultRejection = "self-hash";
                resultOutcome = "selfhash";
                return false;
            }
            foreach (ClientReflectionPending pending in clientReflectionPending)
            {
                if (pending.applied == null || pending.confirmed
                    || Time.unscaledTime - pending.reportStartedAt >= ClientReflectionPending.ReportLifetime) continue;
                // The confirmation is bound to the exact report this client is
                // still waiting on. A result for an older delivery must never be
                // accepted as the answer to the report that is outstanding, and
                // the lease and the reported hash must both be the ones this
                // request was granted for.
                if (!pending.applied.Request.SameDelivery(message.Request))
                {
                    nativeReflectionMetrics.clientReflectionResultRejection = "delivery";
                    resultOutcome = "delivery";
                    continue;
                }
                if (pending.grant == null || !pending.grant.Request.SameDelivery(message.Request))
                {
                    nativeReflectionMetrics.clientReflectionResultRejection = "grant";
                    resultOutcome = "grant";
                    continue;
                }
                if (!message.Request.ExpectedLease.Equals(pending.grant.Request.ExpectedLease))
                {
                    nativeReflectionMetrics.clientReflectionResultRejection = "lease";
                    resultOutcome = "lease";
                    continue;
                }
                if (message.ResultHash != pending.applied.ResultHash)
                {
                    nativeReflectionMetrics.clientReflectionResultRejection = "hash " + message.ResultHash + "!="
                        + pending.applied.ResultHash;
                    resultOutcome = "hash";
                    continue;
                }
                ProjectileReflectionObservation confirmed;
                ProjectileReflectionAgunimState confirmedAgunim;
                if (!ProjectileReflectionStateCodec.TryRead(stateBytes, pending.grant.Lease,
                    out confirmed, out confirmedAgunim))
                {
                    nativeReflectionMetrics.clientReflectionResultRejection = "decode " + pending.grant.Lease.Version;
                    resultOutcome = "decode";
                    continue;
                }
                pending.confirmed = true;
                ForgetClientReflectionReport(clientReflectionPending.IndexOf(pending));
                nativeReflectionMetrics.clientReflectionConfirmed++;
                resultOutcome = "ok";
                RememberClientReflectionResultTrace(message.ResultHash, resultOutcome);
                return true;
            }
            if (nativeReflectionMetrics.clientReflectionResultRejection == null) nativeReflectionMetrics.clientReflectionResultRejection = "no-pending";
            RememberClientReflectionResultTrace(message.ResultHash, resultOutcome);
            return false;
        }

        private void ForgetClientReflectionReport(int index)
        {
            ClientReflectionPending pending = clientReflectionPending[index];
            pending.applied = null;
            pending.reportRoute = null;
            pending.invocation = null;
            if (!ReferenceEquals(pending.projectile, null))
            {
                for (int newer = 0; newer < index; newer++)
                    if (ReferenceEquals(clientReflectionPending[newer].projectile, pending.projectile))
                    {
                        clientReflectionPending.RemoveAt(index);
                        return;
                    }
                return;
            }
            clientReflectionPending.RemoveAt(index);
        }

        private void PruneClientReflectionReports(float now, bool makeRoom)
        {
            if (!makeRoom && (clientReflectionPending.Count == 0 || now < nativeReflectionMetrics.clientReflectionReportSweepAt)) return;
            nativeReflectionMetrics.clientReflectionReportSweepAt = now + ProjectileReflectionDeliveryChannel.RetrySeconds;
            int outstanding = 0;
            ClientReflectionPending oldest = null;
            for (int index = clientReflectionPending.Count - 1; index >= 0; index--)
            {
                ClientReflectionPending pending = clientReflectionPending[index];
                if (pending.request != null && !pending.granted
                    && (now >= pending.grantDeadline || pending.requestChannel.Closed))
                {
                    pending.endpoint.Close();
                    clientReflectionPending.RemoveAt(index);
                    continue;
                }
                if (pending.applied == null) continue;
                if (now - pending.reportStartedAt >= ClientReflectionPending.ReportLifetime)
                    ForgetClientReflectionReport(index);
                else if (makeRoom)
                {
                    outstanding++;
                    if (oldest == null || pending.reportStartedAt < oldest.reportStartedAt) oldest = pending;
                }
            }
            if (outstanding >= ClientReflectionPending.ReportCapacity)
                ForgetClientReflectionReport(clientReflectionPending.IndexOf(oldest));
        }

        // A report the host has not confirmed yet is re-sent, so a delivery lost
        // between the two ends cannot strand the lease: the authority would
        // otherwise stay in AwaitingApplication and the projection would never be
        // published again.
        private void RetryClientReflectionReports(ReflectionTransportPeer peer, float now)
        {
            if (!IsClient || peer == null || peer.delivery == null
                || !ReflectionTransportPeerCurrent(peer)) return;
            PruneClientReflectionReports(now, false);
            ProjectileReflectionDeliveryRoute route = peer.delivery.Route;
            foreach (ClientReflectionPending pending in clientReflectionPending)
            {
                ProjectileReflectionDeliveryRoute original = pending.reportRoute;
                if (pending.applied == null || pending.confirmed || now < pending.reportAt
                    || now - pending.reportStartedAt >= ClientReflectionPending.ReportLifetime
                    || !route.Contains(pending.applied.Request.ExpectedLease)
                    || !route.Local.Equals(original.Local) || !route.Remote.Equals(original.Remote)) continue;
                pending.reportBackoff = Math.Min(1f, pending.reportBackoff * 2f);
                pending.reportAt = now + pending.reportBackoff;
                if (QueueProjectileReflectionMessage(peer.handle, pending.applied)) nativeReflectionMetrics.clientReflectionReported++;
            }
        }

        // Inbound routing for the authority half. A result and a request are both
        // "to authority" messages and share the same authenticated peer, so they
        // are dispatched here rather than through two product hooks.
        private bool HandleInboundProjectileReflectionAuthority(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (message == null) return false;
            if (message.Kind == ProjectileReflectionMessageKind.Applied)
                return HandleProjectileReflectionApplied(peer, message);
            if (message.Kind == ProjectileReflectionMessageKind.Released)
                return HandleProjectileReflectionReleased(peer, message);
            return HandleProjectileReflectionRequest(peer, message);
        }

        private bool HandleProjectileReflectionReleased(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            // The holder releases on its own authority; a peer reporting a release
            // for a lease it does not hold is refused, and the refusal is named so
            // it cannot be mistaken for a request that simply did not match.
            if (IsClient || !hosting || peer == null || !ReflectionTransportPeerCurrent(peer)
                || message == null || message.Request == null || peer.delivery == null) return false;
            nativeReflectionMetrics.hostReflectionReleaseRefused++;
            return false;
        }

        private bool HandleProjectileReflectionRequest(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (IsClient || !hosting || peer == null || !ReflectionTransportPeerCurrent(peer)
                || message == null || message.Request == null || peer.delivery == null) return false;
            ProjectileReflectionRequest request = message.Request;
            if (!request.Requester.Equals(peer.delivery.Route.Remote)
                || !peer.delivery.Route.Contains(request.ExpectedLease)) return false;
            Projectile projectile = ReflectionProjectileOf(request.ExpectedLease);
            HostProjectileReflection entry;
            if (projectile == null || !hostProjectileReflections.TryGetValue(projectile, out entry)
                || entry == null || !HostReflectionCurrent(entry) || entry.id != request.ExpectedLease.ProjectileId
                || !entry.authority.CurrentLease.SameProjectile(request.ExpectedLease))
            {
                nativeReflectionMetrics.hostReflectionRequestStale++;
                TrySendHostReflectionAborted(peer, request, message.Invocation, 0xA001u);
                return false;
            }
            // Same projectile is not the same authority. The version must be the one
            // the host is offering right now, under the host's own epoch and binding
            // generation: a late request for a lease the host already advanced past
            // is refused here rather than being allowed to release the live lease.
            // The exact request the host is currently arbitrating. A repeat of this
            // request is a duplicate, and it is recognised by the request's own
            // identity -- never by the lease version, which has already moved on to
            // the released lease's successor by the time the repeat arrives. Any
            // other old-version or foreign request is still refused as stale.
            // Only a stable lease can be arbitrated. A second request for the very
            // transaction already in flight is a duplicate, not a new reflection,
            // and must never earn a second grant. This check runs before the version
            // comparison above could misread that same repeat as a stale request.
            if (entry.inProgress != null
                // The transaction has to be genuinely in flight. Once the host has
                // adopted the report the phase is stable again, so a replayed old
                // request is stale from then on -- only an unadopted grant makes a
                // byte-identical repeat a duplicate instead.
                && entry.authority.Phase != ProjectileReflectionPhase.Stable
                && entry.inProgress.ExpectedLease.Equals(request.ExpectedLease)
                && entry.inProgress.Requester.Equals(request.Requester)
                && entry.inProgress.DeliverySequence == request.DeliverySequence
                && entry.inProgress.Key.Equals(request.Key)
                && entry.inProgress.PayloadHash == request.PayloadHash)
            {
                nativeReflectionMetrics.hostReflectionRequestDuplicate++;
                return TrySendPendingProjectileReflectionGrant(peer, entry);
            }
            if (entry.authority.CurrentLease.Version != request.ExpectedLease.Version
                || entry.epoch != sessionEpoch || entry.binding != LocalOriginBinding())
            {
                nativeReflectionMetrics.hostReflectionRequestStale++;
                TrySendHostReflectionAborted(peer, request, message.Invocation, 0xA002u);
                return false;
            }
            if (entry.authority.Phase != ProjectileReflectionPhase.Stable)
            {
                nativeReflectionMetrics.hostReflectionRequestDuplicate++;
                TrySendHostReflectionAborted(peer, request, message.Invocation, 0xA003u);
                return false;
            }
            if (!ProjectileReflectionAgunimNative.CanExecuteNextPlayerReflection(entry.projectile))
            {
                nativeReflectionMetrics.hostReflectionRequestStale++;
                TrySendHostReflectionAborted(peer, request, message.Invocation, 0xA004u);
                return false;
            }
            // The invocation must name the requester's own player as the new owner.
            // A request that asks to hand the projectile to somebody else is not the
            // client's reflection and is refused before any simulation is touched.
            ProjectileReflectionInvocation invocation;
            if (!ProjectileReflectionObservationCodec.TryReadInvocation(message.Invocation,
                    request.ExpectedLease, out invocation)
                || invocation.NewOwner.Kind != ProjectileReflectionActorKind.Player
                || !invocation.NewOwner.Player.Equals(peer.delivery.Route.Remote))
            {
                nativeReflectionMetrics.hostReflectionRequestForeignOwner++;
                return false;
            }
            ProjectileReflectionGrant grant;
            if (!ArbitrateProjectileReflectionRequest(entry.authority, entry.endpoint,
                request, peer.delivery.Route.Remote, delegate {
                    SuspendNativeReflection(entry);
                    entry.stopped = CaptureNativeReflection(entry);
                    if (entry.stopped == null || entry.stopped.encoded == null)
                    {
                        entry.stopped = null;
                        ResumeNativeReflection(entry);
                        return 0u;
                    }
                    return entry.stopped.hash;
                }, entry.pendingCaller != null, out grant)) return false;
            entry.inProgress = request;
            entry.applicationDeadline = Time.unscaledTime + RemoteProjectileExpirySeconds;
            entry.nextStoppedSample = Time.unscaledTime;
            entry.pendingGrant = grant;
            entry.pendingGrantInvocation = message.Invocation;
            entry.pendingGrantChannel = peer.delivery;
            if (!TrySendPendingProjectileReflectionGrant(peer, entry) && entry.pendingGrant != null)
                peer.grantRetries.Enqueue(request.ExpectedLease);
            return true;
        }

        private bool TrySendPendingProjectileReflectionGrant(ReflectionTransportPeer peer,
            HostProjectileReflection entry)
        {
            if (entry.pendingGrant == null) return false;
            if (!HostReflectionCurrent(entry) || Time.unscaledTime >= entry.applicationDeadline
                || entry.authority.Phase != ProjectileReflectionPhase.AwaitingApplication
                || !ReferenceEquals(entry.pendingGrantChannel, peer.delivery)
                || !entry.authority.Holder.Equals(peer.delivery.Route.Remote))
            {
                entry.pendingGrant = null;
                entry.pendingGrantInvocation = null;
                entry.pendingGrantChannel = null;
                return false;
            }
            if (peer.delivery.OutboxCount >= ProjectileReflectionDeliveryChannel.Window
                || !SendProjectileReflectionGrant(peer, entry.pendingGrant, entry.stopped,
                    entry.pendingGrantInvocation)) return false;
            entry.pendingGrant = null;
            entry.pendingGrantInvocation = null;
            entry.pendingGrantChannel = null;
            FlushReflectionTransportBatch(peer.handle, 4);
            return true;
        }

        private void RetryHostProjectileReflectionGrants(ReflectionTransportPeer peer)
        {
            if (IsClient || !hosting || peer == null || peer.delivery == null
                || !ReflectionTransportPeerCurrent(peer)) return;
            while (peer.grantRetries.Count != 0)
            {
                // Pop before sending: a synchronous flush can close this peer.
                ProjectileReflectionLease lease = peer.grantRetries.Dequeue();
                Projectile projectile = ReflectionProjectileOf(lease);
                HostProjectileReflection entry;
                if (projectile != null && hostProjectileReflections.TryGetValue(projectile, out entry)
                    && entry.pendingGrant != null && ReferenceEquals(entry.pendingGrantChannel, peer.delivery)
                    && entry.pendingGrant.Request.ExpectedLease.Equals(lease)
                    && !TrySendPendingProjectileReflectionGrant(peer, entry) && entry.pendingGrant != null)
                {
                    peer.grantRetries.Enqueue(lease);
                    break;
                }
            }
        }

        private Projectile ReflectionProjectileOf(ProjectileReflectionLease lease)
        {
            NetworkProjectile world;
            if (projectilesState.hostProjectiles.TryGetValue(lease.ProjectileId, out world) && world != null)
                return world.projectile;
            return null;
        }

        private bool SendProjectileReflectionGrant(ReflectionTransportPeer peer, ProjectileReflectionGrant grant,
            NativeReflectionSnapshot stopped, byte[] invocation)
        {
            if (grant == null || stopped == null || invocation == null || peer == null
                || peer.delivery == null) return false;
            // The released state is sent exactly as it was captured, not rebuilt
            // here. It was encoded under the lease the endpoint released, so its
            // bytes are the ones its hash was taken over; re-encoding it under
            // the new lease would produce different bytes and a grant the codec
            // must refuse, which would leave the requester waiting forever.
            byte[] state = stopped.encoded;
            if (state == null
                || ProjectileReflectionObservationCodec.Hash(state) != grant.ReleasedStateHash) return false;
            // The grant carries the requester's original invocation verbatim: the
            // retarget/minimum-speed/scale/damage/spread the local player asked
            // for must survive the round trip and still hash to the request's
            // payload. Rebuilding a reduced invocation here would silently drop
            // the caller's parameters.
            ProjectileReflectionMessage reply = ProjectileReflectionMessageCodec.Create(
                ProjectileReflectionMessageKind.Grant, grant.Request, grant.PreviousHolder,
                grant.ReleasedStateHash, 0u, TxnState.Unknown, invocation, state);
            if (reply == null || !QueueProjectileReflectionMessage(peer.handle, reply)) return false;
            nativeReflectionMetrics.hostReflectionGrantsSent++;
            return true;
        }

        // The precise replay token: the granted window is only open for the exact
        // object and the exact captured entry this client queued. The token is
        // consumed on use: one grant, one object, one native execution.
        private bool ClientReflectionGrantedExecution(Projectile p, out ClientReflectionPending granted)
        {
            granted = null;
            NativeReflectionDeferredCall replaying = clientReflectionReplaying;
            if (p == null || replaying == null) return false;
            foreach (ClientReflectionPending item in clientReflectionPending)
            {
                if (!ReferenceEquals(item.projectile, p)) continue;
                ProjectileReflectionEndpoint endpoint = item.endpoint;
                if (!item.granted || item.consumed || !ReferenceEquals(item.deferred, replaying)
                    || endpoint == null || endpoint.ExecutionState != TxnState.Executing
                    || !endpoint.CanSimulate) return false;
                item.consumed = true;
                granted = item;
                return true;
            }
            return false;
        }

        // A client parent entry can only be left early when an enclosing caller
        // scope is on the stack to swallow the signal. Without one the exception
        // would escape into the game, so the native body is simply suppressed.
        // The shipped PassiveReflectItem.OnPreCollision reaches its reflection
        // through the rigidbody it was handed and takes the new owner from the
        // item's own m_owner field. Reading those same two places is what lets the
        // request be built before the body runs instead of after it.
        private bool TryDeferProjectionEntry(NativeReflectionCallerScope scope,
            NativeReflectionDeferredCall deferred)
        {
            if (scope == null || deferred == null || deferred.method == null) return false;
            // Inside the granted replay the entry is running for a contact that is
            // already over: it must run its body, not defer itself a second time.
            // The refusal names that one entry -- method, instance and contact arguments --
            // so a second, different projectile that touches down while the replay is still
            // on the stack still defers and opens an account of its own.
            NativeReflectionDeferredCall replayingEntry = clientReflectionReplaying;
            if (replayingEntry != null
                && SameReflectionMethod(replayingEntry.method, deferred.method)
                && ReferenceEquals(replayingEntry.instance, deferred.instance)
                && SameReflectionArguments(
                    replayingEntry.method, replayingEntry.arguments, deferred.arguments))
                return false;
            MethodInfo method = deferred.method as MethodInfo;
            if (method == null || method.Name != "OnPreCollision") return false;
            Type declaring = method.DeclaringType;
            if (declaring == null || declaring.Name != "PassiveReflectItem") return false;
            object[] arguments = deferred.arguments;
            if (arguments == null || arguments.Length != 4) return false;
            SpeculativeRigidbody other = arguments[2] as SpeculativeRigidbody;
            Projectile projectile = other == null ? null : other.GetComponent<Projectile>();
            if (projectile == null) return false;
            uint id;
            if (ClassifyClientReflectionProjection(projectile, out id) != ClientReflectionProjection.Live)
                return false;
            GameActor owner;
            bool retarget;
            float minimumSpeed;
            if (!ReadReflectionEntryFields(deferred.instance, out owner, out retarget, out minimumSpeed))
                return false;
            // The shipped entry has a guard in front of the reflection: with
            // condition off it only continues when the player is inside an
            // invulnerability frame, and otherwise returns at once. Deferring
            // without reading that guard would send a request and swallow the
            // contact for a call the game would have dropped on the floor.
            if (!ReflectionEntryGuardAllows(deferred.instance)) return false;
            // The guard the contact was accepted under is remembered by the deferral
            // itself -- the entry's own animator, owner and contact argument -- and the
            // replay answers that one guard call site from that record, so an animation
            // state that moved during the round trip cannot drop an entry the host has
            // already authorized.
            // This is the contact, right now. Defer the whole entry, so the
            // reflection and its tail run once, later, and nothing before the
            // reflection runs twice.
            if (!ForwardClientReflectionRequest(projectile, owner, retarget, minimumSpeed, 1f, 1f, 0f))
                return false;
            // Only a contact that really is being deferred answers the local hit.
            // Arming this before the request is known to be in flight would leave
            // the skip set on a call that then ran its body normally, and the next
            // unrelated collision would be swallowed by it.
            PhysicsEngine.SkipCollision = true;
            // The fact that decides how this grant is executed: this entry was
            // suppressed before its body ran, so the entry itself is what has to be
            // replayed. `!immediate` cannot stand in for it -- an entry that reached
            // its reflection and only then unwound has already executed its front
            // half, and replaying it whole would run that half twice.
            deferred.wholeEntry = true;
            return true;
        }

        // The shipped guard, read the way the entry reads it. `condition` is the
        // nested enum `PassiveReflectItem.Condition`, whose only named member is the
        // zero value, so the guard's `brtrue` continues into the body for any
        // non-zero underlying value and only the zero value goes on to ask the
        // animator. Reading it as a flag would make the entry defer nothing at all.
        // With a non-zero condition the entry reflects straight away; with the zero
        // value it reflects only while the player is inside an invulnerability
        // frame, and returns otherwise. Unreadable guard means "not allowed": the
        // entry keeps its native path rather than being deferred on a guess.
        private static bool ReflectionEntryGuardAllows(object instance)
        {
            if (instance == null) return false;
            Type type = instance.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo conditionField = type.GetField("condition", flags);
            if (conditionField == null) return false;
            object value = conditionField.GetValue(instance);
            if (value == null) return false;
            Type conditionType = value.GetType();
            if (!conditionType.IsEnum) return false;
            Type underlying = Enum.GetUnderlyingType(conditionType);
            if (underlying != typeof(byte) && underlying != typeof(sbyte)
                && underlying != typeof(short) && underlying != typeof(ushort)
                && underlying != typeof(int) && underlying != typeof(uint)
                && underlying != typeof(long) && underlying != typeof(ulong)) return false;
            if (Convert.ToInt64(value) != 0L) return true;
            // The zero value: the shipped guard continues past it only while the
            // player is inside an invulnerability frame. The animator is read from
            // the same entry this contact had, through the same accessor the guard
            // adaptation uses, and nothing about the player's state is written.
            object animator = ClientReflectionEntryAnimator(instance);
            if (animator == null) return false;
            MethodInfo query = animator.GetType().GetMethod("QueryInvulnerabilityFrame", flags);
            if (query == null || query.GetParameters().Length != 0) return false;
            if (query.ReturnType != typeof(bool)) return false;
            object result = query.Invoke(animator, null);
            return result is bool && (bool)result;
        }

        private static bool ReadReflectionEntryFields(object instance, out GameActor owner,
            out bool retarget, out float minimumSpeed)
        {
            owner = null;
            retarget = false;
            minimumSpeed = 0f;
            if (instance == null) return false;
            Type type = instance.GetType();
            ReflectionEntryFieldCache cache;
            if (!ReflectionEntryFieldsByType.TryGetValue(type, out cache))
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                cache = new ReflectionEntryFieldCache {
                    ownerField = type.GetField("m_owner", flags),
                    retargetField = type.GetField("retargetReflectedBullet", flags),
                    speedField = type.GetField("minReflectedBulletSpeed", flags)
                };
                ReflectionEntryFieldsByType[type] = cache;
            }
            if (cache.ownerField == null || cache.retargetField == null || cache.speedField == null) return false;
            owner = cache.ownerField.GetValue(instance) as GameActor;
            if (owner == null) return false;
            object value = cache.retargetField.GetValue(instance);
            retarget = value is bool && (bool)value;
            value = cache.speedField.GetValue(instance);
            minimumSpeed = value is float ? (float)value : 0f;
            return true;
        }

        private bool ClientReflectionEntryAbortable()
        {
            NativeReflectionCallerScope caller = nativeReflectionCaller;
            if (caller == null || !caller.clientDeferred || caller.deferred == null) return false;
            // An immediate-side-effect entry keeps its own stack. The projection's
            // native reflection is suppressed for that projectile and the entry
            // carries on with its remaining projectiles and its real return value;
            // unwinding it would skip both, which is exactly what a caller storing
            // that count must not see.
            return !caller.immediate;
        }

        private bool BeforeProjectileReflection(Projectile p, bool retarget, GameActor newOwner,
            float minimumSpeed, float scale, float damage, float spread, out NativeReflectionCall call)
        {
            call = null;
            // Every entry resets the per-call tail gate, including the early returns
            // below: a quarantine refusal must never inherit the previous projectile's
            // state and let an unauthorized tail run.
            reflectionClientTailSkipLatch.ClearForEntry();
            if (NativeReflectionQuarantined(p)) return false;
            if (IsClient)
            {
                // The one authorized execution. The host released this lease to
                // this client, this endpoint owns the simulation, and the replay
                // token is the exact parent entry this client queued for it. The
                // native body runs here and the token is consumed, so a second
                // ReflectBullet can never ride the same grant.
                ClientReflectionPending granted;
                if (ClientReflectionGrantedExecution(p, out granted))
                {
                    // The call object is the per-invocation carrier, and it is allocated
                    // here before anything can dereference it: the entry point above sets
                    // call = null, so binding a grant onto it without allocating first is
                    // a null dereference, not a binding.
                    NativeReflectionCall authorized = new NativeReflectionCall();
                    authorized.plugin = this;
                    authorized.granted = granted;
                    call = authorized;
                    return true;
                }
                uint clientId;
                ClientReflectionProjection projection = ClassifyClientReflectionProjection(p, out clientId);
                // A local projectile is not the host's business: original path.
                // Inside a replay it is a different matter. The replay exists only to
                // run the one projectile whose grant arrived, so a local projectile
                // must not be reflected a second time and its tail must not run again
                // either -- it is skipped exactly like an unauthorized projection.
                if (projection == ClientReflectionProjection.NotProjection)
                {
                    if (clientReflectionReplaying == null) return true;
                    reflectionClientTailSkipLatch.MarkSkipped();
                    return false;
                }
                NoteRuntimeObservedReflector();
                NetworkProjectile predState = null;
                int currentSlashId = 0;
                if (nativeReflectionCaller != null && nativeReflectionCaller.deferred != null
                    && nativeReflectionCaller.deferred.method != null
                    && nativeReflectionCaller.deferred.method.DeclaringType == typeof(Gun)
                    && nativeReflectionCaller.deferred.method.Name == "HandleHeroSwordSlash"
                    && nativeReflectionCaller.deferred.arguments != null
                    && nativeReflectionCaller.deferred.arguments.Length > 2
                    && nativeReflectionCaller.deferred.arguments[2] is int)
                {
                    currentSlashId = (int)nativeReflectionCaller.deferred.arguments[2];
                }
                if (clientId != 0u) projectilesState.remoteProjectiles.TryGetValue(clientId, out predState);
                bool duplicatePredictedSlash = predState != null && currentSlashId != 0
                    && ((predState.reflectionPrediction.Active
                            && predState.reflectionPrediction.PredictedSlashId == currentSlashId)
                        || predState.lastAttemptedReflectionSlashId == currentSlashId);
                bool forwarded = false;
                if (!duplicatePredictedSlash)
                {
                    forwarded = projection == ClientReflectionProjection.Live
                        && ForwardClientReflectionRequest(p, newOwner, retarget, minimumSpeed, scale, damage, spread);
                    if (forwarded && predState != null)
                    {
                        if (currentSlashId != 0) predState.lastAttemptedReflectionSlashId = currentSlashId;
                        BeginClientReflectionPrediction(predState, p, newOwner, retarget, minimumSpeed, currentSlashId);
                    }
                }
                if (projection == ClientReflectionProjection.Unavailable)
                {
                    NoteProjectileReflectionLeaseDemand(clientId, p);
                    if (predState != null) TryEnqueueImmediateTier0LeaseQuery(predState);
                }
                if (!forwarded && !duplicatePredictedSlash) nativeReflectionMetrics.clientReflectionRejected++;
                // Nothing of this parent entry may touch a host projection: not
                // the native body, and not the synchronous tail that follows it
                // (Owner/Shooter rewrites, ammo, audio, position, rigidbody
                // reinitialize, collision skips). Leave the entry whole. The
                // enclosing caller's own finalizer swallows the signal, so the
                // game sees a normal return with none of that tail, and the tail
                // only ever runs inside the granted replay.
                // The contact that brought us here is happening now, and the local
                // answer to it is "this bullet does not hurt me". That is a local
                // physics decision, not authority over the projectile, so it is
                // taken here -- at the real contact -- rather than being left to a
                // replay that happens once the contact is gone. The host still owns
                // every authoritative field; this only stops the local hit.
                PhysicsEngine.SkipCollision = true;
                if (ClientReflectionEntryAbortable()) throw new ClientReflectionAbort();
                // The per-projectile entry keeps its body in this stack and keeps
                // enumerating, so the tail that belongs to this refused reflection is
                // skipped at its own call site (num++, the applyPostprocess test,
                // SpawnPool.Remove and CustomPostProcessProjectile). The remaining
                // candidates still run their own decision and their own tail, so one
                // refusal never swallows the batch.
                if (nativeReflectionCaller != null && nativeReflectionCaller.immediate)
                    reflectionClientTailSkipLatch.MarkSkipped();
                return false;
            }
            // Client ownership transfer needs its transport path before it can
            // replace the native call. Keep that still-open path unchanged here.
            if (p == null || newOwner == null || !hosting || IsClient || !sessionStarted
                || wireSessionId == Guid.Empty || sessionEpoch == 0 || hostFloorCounter <= 0
                || hostFloorCounter > ushort.MaxValue || LocalOriginBinding() == 0u) return true;

            HostProjectileReflection entry = null;
            try
            {
                uint id;
                if (!projectilesState.hostProjectileIds.TryGetValue(p, out id))
                {
                    CaptureEnemyProjectile(p);
                    if (!projectilesState.hostProjectileIds.TryGetValue(p, out id)) return true;
                }
                entry = EnsureHostProjectileReflection(p);
                if (entry == null) return !NativeReflectionQuarantined(p);
                if (entry.authority.Phase != ProjectileReflectionPhase.Stable
                    || entry.endpoint.ExecutionState == TxnState.Executing)
                {
                    if (entry.endpoint.ExecutionState == TxnState.Executing
                        && ContinueNativeReflectionCaller(entry, out call)) return true;
                    nativeReflectionMetrics.nativeReflectionReentryRejected++;
                    call = null;
                    return false;
                }
                // Encoding can fail before the stop callback records the enabled state.
                entry.projectileEnabled = p.enabled;
                if (entry.nextRequest == ulong.MaxValue)
                    throw new InvalidOperationException("Native reflection request identity exhausted.");
                ProjectileReflectionActor ownerIdentity;
                entry.invocation = TryDescribeReflectionActor(newOwner, out ownerIdentity)
                    ? ProjectileReflectionObservationCodec.EncodeInvocation(entry.authority.CurrentLease,
                        new ProjectileReflectionInvocation { NewOwner = ownerIdentity, Retarget = retarget,
                            MinimumSpeed = minimumSpeed, Scale = scale, Damage = damage, Spread = spread })
                    : null;
                uint payload;
                if (entry.invocation != null) payload = ProjectileReflectionObservationCodec.Hash(entry.invocation);
                else
                {
                    payload = ReflectionHash(2166136261u, ReflectionReferenceHash(newOwner));
                    payload = ReflectionHash(payload, retarget ? 1 : 0);
                    foreach (float value in new float[] { minimumSpeed, scale, damage, spread })
                        payload = ReflectionFloatHash(payload, value);
                    if (payload == 0u) payload = 1u;
                }
                ulong sequence = ++entry.nextRequest;
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(entry.authority.CurrentLease,
                    entry.local, sequence, sequence, payload);
                if (!entry.endpoint.Expect(request))
                    throw new InvalidOperationException("Native reflection endpoint refused the current request.");
                TransactionReceiveResult admitted = entry.authority.Receive(request, entry.local,
                    Time.unscaledTime, true);
                if (admitted.Outcome != ReceiveOutcome.AcceptedInOrder || admitted.State == TxnState.Aborted)
                    throw new InvalidOperationException("Native reflection authority refused the current request.");
                uint stoppedHash;
                if (!entry.endpoint.TryRelease(request, delegate {
                    SuspendNativeReflection(entry);
                    entry.stopped = CaptureNativeReflection(entry);
                    return entry.stopped == null ? 0u : entry.stopped.hash;
                }, out stoppedHash))
                    throw new InvalidOperationException("Native reflection could not capture stopped state.");
                ProjectileReflectionGrant grant;
                if (!entry.authority.ConfirmReleased(request, entry.local, stoppedHash, out grant))
                    throw new InvalidOperationException("Native reflection stop was not accepted.");
                if (!HostReflectionCurrent(entry) || !entry.endpoint.TryBeginExecution(grant))
                    throw new InvalidOperationException("Native reflection could not begin the granted call.");
                ResumeNativeReflection(entry);
                call = new NativeReflectionCall { plugin = this, entry = entry, grant = grant, nativeRunning = true };
                AttachNativeReflectionCaller(call);
                return true;
            }
            catch (Exception e)
            {
                nativeReflectionMetrics.nativeReflectionIndeterminate++;
                if (entry != null)
                {
                    entry.endpoint.Close();
                    entry.authority.Retire(4u);
                    QuarantineNativeReflection(entry);
                }
                LogBoth("Native reflection binding failed: " + e.GetType().Name + " " + e.Message);
                return false;
            }
        }

        private void CompleteProjectileReflection(NativeReflectionCall call, Exception nativeException,
            bool originalRan)
        {
            if (call.completed) return;
            call.nativeRunning = false;
            call.failed |= nativeException != null || !originalRan;
            if (NativeReflectionCallerCurrent(call.caller)) return;
            FinishProjectileReflection(call, !call.failed && call.caller == null);
        }

        private void FinishProjectileReflection(NativeReflectionCall call, bool successful)
        {
            if (call.completed) return;
            call.completed = true;
            HostProjectileReflection entry = call.entry;
            // A granted client replay carries no host entry: the projection it reflects
            // lives on the host. Dereferencing a null entry is not a completion, and the
            // client's bookkeeping is the finalizer's job through call.granted.
            if (entry == null) return;
            if (ReferenceEquals(entry.pendingCaller, call)) entry.pendingCaller = null;
            try
            {
                // A new host-side native reflection (e.g. Agunim returning a player-reflected
                // projectile) supersedes any previously adopted client owner/shooter identity.
                if (successful) entry.adoptedIdentity = false;
                // Known direct callers also include their same-stack postprocessing.
                entry.applied = successful ? CaptureNativeReflection(entry) : null;
                if (entry.applied != null)
                {
                    entry.appliedWorldSequence = projectilesState.projectileSequence;
                    ReadHostProjectile(projectilesState.hostProjectiles[entry.id]);
                }
                byte state = entry.endpoint.CompleteExecution(call.grant,
                    entry.applied == null ? 0u : entry.applied.hash);
                if (state == TxnState.Executed && entry.authority.ReportApplied(call.grant, entry.local,
                    entry.endpoint.ExecutionResultHash))
                {
                    NoteReflectionSnapshot(entry);
                    nativeReflectionMetrics.nativeReflectionApplied++;
                    return;
                }
            }
            catch (Exception e)
            {
                entry.endpoint.Close();
                entry.endpoint.CompleteExecution(call.grant, 0u);
                LogBoth("Native reflection completion failed: " + e.GetType().Name + " " + e.Message);
            }
            entry.authority.ReportIndeterminate(call.grant, entry.local);
            nativeReflectionMetrics.nativeReflectionIndeterminate++;
            QuarantineNativeReflection(entry);
            LogBoth("Native reflection result is indeterminate for world projectile " + entry.id + ".");
        }

        private bool HostReflectionAllowsUpdate(Projectile p)
        {
            if (NativeReflectionQuarantined(p)) return false;
            HostProjectileReflection entry;
            return ReferenceEquals(p, null) || !hostProjectileReflections.TryGetValue(p, out entry)
                || (HostReflectionCurrent(entry) && entry.endpoint.CanSimulate);
        }

        private void RetireHostProjectileReflection(Projectile p)
        {
            RetireHostProjectileReflection(p, true);
        }

        private void RetireHostProjectileReflection(Projectile p, bool destroyUnsettled)
        {
            if (ReferenceEquals(p, null)) return;
            HostProjectileReflection entry;
            if (!hostProjectileReflections.TryGetValue(p, out entry)) return;
            bool destroy = destroyUnsettled && HostReflectionObjectCurrent(entry)
                && (entry.authority.Phase != ProjectileReflectionPhase.Stable
                    || !entry.endpoint.CanSimulate || entry.endpoint.ExecutionState == TxnState.Executing);
            QuarantineUnsettledNativeReflection(entry);
            RetireReflectionSnapshot(entry.id);
            hostProjectileReflections.Remove(p);
            entry.endpoint.Close();
            entry.authority.Retire(5u);
            entry.pendingGrant = null;
            entry.pendingGrantInvocation = null;
            entry.pendingGrantChannel = null;
            if (destroy) DestroyUnsettledHostReflection(p);
        }

        private void DestroyUnsettledHostReflection(Projectile projectile)
        {
            if (projectilesState.cachedOnNetworkProjectileDestroyed != null)
                projectile.OnDestruction -= projectilesState.cachedOnNetworkProjectileDestroyed;
            projectilesState.watchedProjectiles.Remove(projectile);
            projectilesState.hostProjectileIds.Remove(projectile);
            projectile.DieInAir(false, false, false, true);
        }

        private void ClearHostProjectileReflections()
        {
            foreach (HostProjectileReflection entry in hostProjectileReflections.Values)
            {
                QuarantineUnsettledNativeReflection(entry);
                entry.endpoint.Close();
                entry.authority.Retire(6u);
                entry.pendingGrant = null;
                entry.pendingGrantInvocation = null;
                entry.pendingGrantChannel = null;
            }
            hostProjectileReflections.Clear();
            reflectionSnapshotSources.Clear();
            Array.Clear(reflectionPublications, 0, reflectionPublications.Length);
            reflectionCallerStack.Clear();
            ReleaseLeaseLifetime(projectileReflectionLifetime);
            projectileReflectionLifetime = new object();
        }
    }
}
