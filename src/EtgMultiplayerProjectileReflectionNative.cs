using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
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
            public bool projectileEnabled, bodyEnabled;
        }

        private sealed class NativeReflectionCall
        {
            public EtgMultiplayerPlugin plugin;
            public HostProjectileReflection entry;
            public ProjectileReflectionGrant grant;
            public NativeReflectionCallerScope caller;
            public bool completed, nativeRunning, failed;
        }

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
            public bool failed;
        }

        private readonly Dictionary<Projectile, HostProjectileReflection> hostProjectileReflections =
            new Dictionary<Projectile, HostProjectileReflection>();
        // Failed births outlive world tables, but must not keep destroyed objects alive.
        private readonly List<NativeReflectionQuarantine> nativeReflectionQuarantines =
            new List<NativeReflectionQuarantine>();
        private object projectileReflectionLifetime = new object();
        private long nativeReflectionApplied, nativeReflectionIndeterminate, nativeReflectionReentryRejected;

        private void InstallProjectileReflectionHooks(Harmony harmony)
        {
            MethodInfo method = AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet", new Type[] {
                typeof(Projectile), typeof(bool), typeof(GameActor), typeof(float), typeof(float),
                typeof(float), typeof(float) });
            if (method == null) throw new MissingMethodException("PassiveReflectItem", "ReflectBullet");
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionPrefix"))
                    { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionFinalizer"))
                    { priority = Priority.First });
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
        }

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
                // OnSpawned initializes its body only while Projectile.enabled is true.
                if (quarantine.projectileEnabled) __instance.enabled = true;
            }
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
            if (!spawn.failed && __exception == null && __runOriginal
                && ReferenceEquals(spawn.quarantine,
                    spawn.plugin.FindNativeReflectionQuarantine(spawn.projectile)))
                spawn.plugin.nativeReflectionQuarantines.Remove(spawn.quarantine);
            else spawn.plugin.NativeReflectionQuarantined(spawn.projectile);
            return __exception;
        }

        public static bool ProjectileReflectionPrefix(Projectile p, bool retargetReflectedBullet,
            GameActor newOwner, float minReflectedBulletSpeed, float scaleModifier, float damageModifier,
            float spread, bool __runOriginal, ref object __state)
        {
            __state = null;
            if (Instance == null || !__runOriginal) return true;
            NativeReflectionCall call;
            bool run = Instance.BeforeProjectileReflection(p, retargetReflectedBullet, newOwner,
                minReflectedBulletSpeed, scaleModifier, damageModifier, spread, out call);
            __state = call;
            return run;
        }

        public static Exception ProjectileReflectionFinalizer(Exception __exception, object __state,
            bool __runOriginal)
        {
            NativeReflectionCall call = __state as NativeReflectionCall;
            if (call != null) call.plugin.CompleteProjectileReflection(call, __exception, __runOriginal);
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
                && hostProjectileIds.TryGetValue(entry.projectile, out id) && id == entry.id
                && hostProjectiles.TryGetValue(id, out state)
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

        private bool TryDescribeReflectionActor(GameActor actor, out ProjectileReflectionActor identity)
        {
            identity = new ProjectileReflectionActor();
            if (ReferenceEquals(actor, null)) return true;
            if (actor == null) return false;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player != null && ReferenceEquals(actor, player))
            {
                identity = new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0,
                    new ProjectileReflectionParticipant(mySlot, EnsureLocalIncarnation(), LocalOriginBinding()));
                return identity.IsValid;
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

        private NativeReflectionSnapshot CaptureNativeReflection(HostProjectileReflection entry)
        {
            if (!HostReflectionCurrent(entry)) return null;
            Projectile p = entry.projectile;
            if (!p.gameObject.activeInHierarchy || p.specRigidbody == null || p.baseData == null) return null;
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
            ProjectileReflectionActor owner, shooter;
            if (frame.agunimCaptured && TryDescribeReflectionActor(frame.owner, out owner)
                && TryDescribeReflectionShooter(frame.shooter, frame.owner, out shooter))
            {
                frame.encoded = ProjectileReflectionStateCodec.Encode(entry.authority.CurrentLease,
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
            return HostReflectionCurrent(entry) ? frame : null;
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
            if (FindNativeReflectionQuarantine(entry.projectile) == null)
                nativeReflectionQuarantines.Add(new NativeReflectionQuarantine {
                    projectile = new WeakReference(entry.projectile),
                    projectileEnabled = entry.projectileEnabled
                });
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
                || !hostProjectileIds.TryGetValue(p, out id) || !hostProjectiles.TryGetValue(id, out world)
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

        private bool BeforeProjectileReflection(Projectile p, bool retarget, GameActor newOwner,
            float minimumSpeed, float scale, float damage, float spread, out NativeReflectionCall call)
        {
            call = null;
            if (NativeReflectionQuarantined(p)) return false;
            // Client ownership transfer needs its transport path before it can
            // replace the native call. Keep that still-open path unchanged here.
            if (p == null || newOwner == null || !hosting || IsClient || !sessionStarted
                || wireSessionId == Guid.Empty || sessionEpoch == 0 || hostFloorCounter <= 0
                || hostFloorCounter > ushort.MaxValue || LocalOriginBinding() == 0u) return true;

            HostProjectileReflection entry = null;
            try
            {
                uint id;
                if (!hostProjectileIds.TryGetValue(p, out id))
                {
                    CaptureEnemyProjectile(p);
                    if (!hostProjectileIds.TryGetValue(p, out id)) return true;
                }
                entry = EnsureHostProjectileReflection(p);
                if (entry == null) return !NativeReflectionQuarantined(p);
                if (entry.authority.Phase != ProjectileReflectionPhase.Stable
                    || entry.endpoint.ExecutionState == TxnState.Executing)
                {
                    if (entry.endpoint.ExecutionState == TxnState.Executing
                        && ContinueNativeReflectionCaller(entry, out call)) return true;
                    nativeReflectionReentryRejected++;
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
                nativeReflectionIndeterminate++;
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
            if (ReferenceEquals(entry.pendingCaller, call)) entry.pendingCaller = null;
            try
            {
                // Known direct callers also include their same-stack postprocessing.
                entry.applied = successful ? CaptureNativeReflection(entry) : null;
                if (entry.applied != null)
                {
                    entry.appliedWorldSequence = projectileSequence;
                    ReadHostProjectile(hostProjectiles[entry.id]);
                }
                byte state = entry.endpoint.CompleteExecution(call.grant,
                    entry.applied == null ? 0u : entry.applied.hash);
                if (state == TxnState.Executed && entry.authority.ReportApplied(call.grant, entry.local,
                    entry.endpoint.ExecutionResultHash))
                {
                    nativeReflectionApplied++;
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
            nativeReflectionIndeterminate++;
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
            if (ReferenceEquals(p, null)) return;
            HostProjectileReflection entry;
            if (!hostProjectileReflections.TryGetValue(p, out entry)) return;
            QuarantineUnsettledNativeReflection(entry);
            entry.endpoint.Close();
            entry.authority.Retire(5u);
            hostProjectileReflections.Remove(p);
        }

        private void ClearHostProjectileReflections()
        {
            foreach (HostProjectileReflection entry in hostProjectileReflections.Values)
            {
                QuarantineUnsettledNativeReflection(entry);
                entry.endpoint.Close();
                entry.authority.Retire(6u);
            }
            hostProjectileReflections.Clear();
            nativeReflectionCaller = null;
            projectileReflectionLifetime = new object();
        }
    }
}
