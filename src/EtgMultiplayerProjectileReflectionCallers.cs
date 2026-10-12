using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NativeReflectionCallerScope
        {
            public EtgMultiplayerPlugin plugin;
            public NativeReflectionCallerScope parent;
            public readonly HashSet<NativeReflectionCall> calls = new HashSet<NativeReflectionCall>();
            public object lifetime;
            public Guid session, incarnation, branch;
            public uint epoch, binding;
            public int floor;
            public bool completed, failed;
        }

        private NativeReflectionCallerScope nativeReflectionCaller;

        private void InstallProjectileReflectionCallerHooks(Harmony harmony)
        {
            Type[] collision = { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                typeof(SpeculativeRigidbody), typeof(PixelCollider) };
            PatchProjectileReflectionCaller(harmony, typeof(PassiveReflectItem), "OnPreCollision", collision);
            PatchProjectileReflectionCaller(harmony, typeof(PassiveReflectItem), "ReflectBulletsInRange",
                new Type[] { typeof(Vector2), typeof(float), typeof(bool), typeof(GameActor), typeof(float),
                    typeof(float), typeof(float), typeof(bool) });
            PatchProjectileReflectionCaller(harmony, typeof(ActiveShieldItem), "PreventBulletCollisions", collision);
            PatchProjectileReflectionCaller(harmony, typeof(ReflectShieldPlayerItem), "OnPreCollision", collision);
            PatchProjectileReflectionCaller(harmony, typeof(KnifeShieldEffect), "OnPreCollision", collision);
            PatchProjectileReflectionCaller(harmony, typeof(AgunimReflectProjectile), "OnPreRigidbodyCollision", collision);
            PatchProjectileReflectionCaller(harmony, typeof(Gun), "HandleHeroSwordSlash",
                new Type[] { typeof(List<SpeculativeRigidbody>), typeof(Vector2), typeof(int) });
            PatchProjectileReflectionCaller(harmony, typeof(SilencerInstance), "DestroyBulletsInRange",
                new Type[] { typeof(Vector2), typeof(float), typeof(bool), typeof(bool), typeof(PlayerController),
                    typeof(bool), typeof(float?), typeof(bool), typeof(Action<Projectile>) });
        }

        private static void PatchProjectileReflectionCaller(Harmony harmony, Type type, string name,
            Type[] parameters)
        {
            MethodInfo method = AccessTools.DeclaredMethod(type, name, parameters);
            if (method == null) throw new MissingMethodException(type.FullName, name);
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionCallerPrefix"))
                    { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionCallerObserveFinalizer"))
                    { priority = Priority.First });
            harmony.Patch(method,
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionCallerFinalizer"))
                    { priority = Priority.Last });
        }

        public static void ProjectileReflectionCallerPrefix(bool __runOriginal, ref object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (!__runOriginal || plugin == null || !plugin.hosting || plugin.IsClient || !plugin.sessionStarted
                || plugin.wireSessionId == Guid.Empty || plugin.sessionEpoch == 0
                || plugin.hostFloorCounter <= 0 || plugin.hostFloorCounter > ushort.MaxValue
                || plugin.LocalOriginBinding() == 0u) return;
            NativeReflectionCallerScope scope = new NativeReflectionCallerScope {
                plugin = plugin, lifetime = plugin.projectileReflectionLifetime,
                parent = plugin.NativeReflectionCallerCurrent(plugin.nativeReflectionCaller)
                    ? plugin.nativeReflectionCaller : null,
                session = plugin.wireSessionId, epoch = plugin.sessionEpoch, floor = plugin.hostFloorCounter,
                binding = plugin.LocalOriginBinding(), incarnation = plugin.EnsureLocalIncarnation(),
                branch = plugin.CurrentBranchId()
            };
            plugin.nativeReflectionCaller = scope;
            __state = scope;
        }

        public static Exception ProjectileReflectionCallerObserveFinalizer(Exception __exception, object __state,
            bool __runOriginal)
        {
            NativeReflectionCallerScope scope = __state as NativeReflectionCallerScope;
            // Remember failure before another finalizer can suppress the exception.
            if (scope != null) scope.failed |= __exception != null || !__runOriginal;
            return __exception;
        }

        public static Exception ProjectileReflectionCallerFinalizer(Exception __exception, object __state,
            bool __runOriginal)
        {
            NativeReflectionCallerScope scope = __state as NativeReflectionCallerScope;
            if (scope != null) scope.plugin.CompleteNativeReflectionCaller(scope, __exception, __runOriginal);
            return __exception;
        }

        private bool NativeReflectionCallerCurrent(NativeReflectionCallerScope scope)
        {
            return scope != null && !scope.completed && ReferenceEquals(scope.plugin, this)
                && ReferenceEquals(scope.lifetime, projectileReflectionLifetime) && hosting && !IsClient
                && sessionStarted && scope.session == wireSessionId && scope.epoch == sessionEpoch
                && scope.floor == hostFloorCounter && scope.binding == LocalOriginBinding()
                && scope.incarnation == EnsureLocalIncarnation() && scope.branch == CurrentBranchId();
        }

        private void AttachNativeReflectionCaller(NativeReflectionCall call)
        {
            if (!NativeReflectionCallerCurrent(nativeReflectionCaller)) return;
            call.caller = nativeReflectionCaller;
            nativeReflectionCaller.calls.Add(call);
            call.entry.pendingCaller = call;
        }

        private bool ContinueNativeReflectionCaller(HostProjectileReflection entry, out NativeReflectionCall call)
        {
            call = entry.pendingCaller;
            if (call == null || call.completed || call.nativeRunning || call.failed
                || !NativeReflectionCallerCurrent(nativeReflectionCaller)) return false;
            NativeReflectionCallerScope ancestor = nativeReflectionCaller;
            while (ancestor != null && !ReferenceEquals(ancestor, call.caller)) ancestor = ancestor.parent;
            if (ancestor == null) return false;
            // The caller still holds this execution permit. A later native call
            // is not recursion, but a single-invocation export would be incomplete.
            entry.invocation = null;
            call.nativeRunning = true;
            AttachNativeReflectionCaller(call);
            return true;
        }

        private void CompleteNativeReflectionCaller(NativeReflectionCallerScope scope, Exception exception,
            bool originalRan)
        {
            if (scope.completed) return;
            bool valid = NativeReflectionCallerCurrent(scope) && ReferenceEquals(nativeReflectionCaller, scope);
            if (ReferenceEquals(nativeReflectionCaller, scope)) nativeReflectionCaller = scope.parent;
            scope.completed = true;
            NativeReflectionCallerScope parent = valid && NativeReflectionCallerCurrent(scope.parent)
                ? scope.parent : null;
            foreach (NativeReflectionCall call in scope.calls)
            {
                if (call.completed) continue;
                call.failed |= !valid || scope.failed || exception != null || !originalRan || call.nativeRunning;
                if (parent != null)
                {
                    parent.calls.Add(call);
                    call.caller = parent;
                }
                else FinishProjectileReflection(call, !call.failed);
            }
            scope.calls.Clear();
        }
    }
}
