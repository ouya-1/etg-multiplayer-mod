using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NativeCorpseOwner
        {
            public AIActor actor;
            public GameObject prefab;
            public ushort entity;
            public int floor, generation;
            public float expires;
        }

        private sealed class NativeCorpseScope
        {
            public NativeCorpseScope previous;
            public NativeCorpseOwner owner;
            public GameObject spawned;
        }

        [ThreadStatic] private static NativeCorpseScope nativeCorpseScope;
        private readonly Dictionary<int, NativeCorpseOwner> nativeCorpseOwners =
            new Dictionary<int, NativeCorpseOwner>();
        private readonly List<int> nativeCorpseOwnerScratch = new List<int>();
        private int nativeCorpseGeneration;
        private bool nativeCorpseHooksInstalled;
        private long nativeCorpseCaptureErrors, nativeCorpsesCaptured;

        private void InstallNativeCorpseHooks(Harmony harmony)
        {
            Type p = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnDebris",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(p, "NativeCorpseSpawnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "ForceDeath",
                new Type[] { typeof(Vector2), typeof(bool) }),
                prefix: new HarmonyMethod(p, "NativeCorpseDeathPrefix"),
                finalizer: new HarmonyMethod(p, "NativeCorpseDeathFinalizer"));
            nativeCorpseHooksInstalled = true;
        }

        private void NativeCorpseObservationFailed(Exception error)
        {
            if (++nativeCorpseCaptureErrors <= 8) LogBoth("Native corpse observation failed: " + error);
        }

        private bool NativeCorpseOwnerCurrent(NativeCorpseOwner owner)
        {
            return owner != null && nativeCorpseHooksInstalled && !IsClient && hosting && sessionStarted
                && owner.floor == hostFloorCounter && owner.generation == nativeCorpseGeneration
                && BraveTime.ScaledTimeSinceStartup <= owner.expires && CanCreateEnemyDummies();
        }

        private NativeCorpseOwner MakeNativeCorpseOwner(ushort entity, AIActor actor)
        {
            if (!nativeCorpseHooksInstalled || IsClient || !hosting || !sessionStarted
                || !CanCreateEnemyDummies() || actor == null || actor.CorpseObject == null
                || actor.CompanionOwner != null || actor.GetComponent<CompanionController>() != null) return null;
            return new NativeCorpseOwner { actor = actor, prefab = actor.CorpseObject, entity = entity,
                floor = hostFloorCounter, generation = nativeCorpseGeneration, expires = BraveTime.ScaledTimeSinceStartup + 45f };
        }

        // Manual death shows can outlive the enemy-state entry; retain only its exact native identity.
        private void RememberNativeCorpseOwner(ushort entity)
        {
            EnemyState state;
            if (!enemyStates.TryGetValue(entity, out state) || state == null
                || state.floor != hostFloorCounter) return;
            NativeCorpseOwner owner = MakeNativeCorpseOwner(entity, state.actor);
            if (owner == null) return;
            PruneNativeCorpseOwners();
            if (nativeCorpseOwners.Count >= 256 && !nativeCorpseOwners.ContainsKey(entity)) return;
            nativeCorpseOwners[entity] = owner;
        }

        private void PruneNativeCorpseOwners()
        {
            nativeCorpseOwnerScratch.Clear();
            foreach (KeyValuePair<int, NativeCorpseOwner> pair in nativeCorpseOwners)
                if (!NativeCorpseOwnerCurrent(pair.Value) || pair.Value.actor == null)
                    nativeCorpseOwnerScratch.Add(pair.Key);
            foreach (int id in nativeCorpseOwnerScratch) nativeCorpseOwners.Remove(id);
            nativeCorpseOwnerScratch.Clear();
        }

        private void ResetNativeCorpseCapture()
        {
            nativeCorpseGeneration++;
            nativeCorpseOwners.Clear();
            nativeCorpseOwnerScratch.Clear();
        }

        private NativeCorpseOwner FindNativeCorpseOwner(AIActor actor)
        {
            if (actor == null || actor.CompanionOwner != null
                || actor.GetComponent<CompanionController>() != null) return null;
            int id;
            if (TryFindEnemyActor(actor, out id) && id >= 0 && id <= ushort.MaxValue)
                return MakeNativeCorpseOwner((ushort)id, actor);
            foreach (NativeCorpseOwner owner in nativeCorpseOwners.Values)
                if (ReferenceEquals(owner.actor, actor) && NativeCorpseOwnerCurrent(owner)) return owner;
            return null;
        }

        private static void NativeCorpseDeathPrefix(AIActor __instance, out NativeCorpseScope __state)
        {
            __state = new NativeCorpseScope { previous = nativeCorpseScope };
            // An unrelated nested death must not inherit the outer corpse's ownership.
            nativeCorpseScope = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                __state.owner = plugin.FindNativeCorpseOwner(__instance);
                if (__state.owner != null) nativeCorpseScope = __state;
            }
            catch (Exception error) { plugin.NativeCorpseObservationFailed(error); }
        }

        private static void NativeCorpseSpawnPostfix(GameObject prefab, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                NativeCorpseScope scope = nativeCorpseScope;
                if (scope == null || !plugin.NativeCorpseOwnerCurrent(scope.owner) || __result == null
                    || !ReferenceEquals(prefab, scope.owner.prefab) || scope.spawned != null) return;
                scope.spawned = __result;
            }
            catch (Exception error) { plugin.NativeCorpseObservationFailed(error); }
        }

        private static Exception NativeCorpseDeathFinalizer(Exception __exception, NativeCorpseScope __state)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && __state != null && __exception == null
                    && plugin.NativeCorpseOwnerCurrent(__state.owner) && __state.spawned != null
                    && StaticReferenceManager.AllCorpses.Contains(__state.spawned))
                    plugin.BindNativeCorpse(__state.owner, __state.spawned);
            }
            catch (Exception error)
            {
                if (Instance != null) Instance.NativeCorpseObservationFailed(error);
            }
            finally { nativeCorpseScope = __state != null ? __state.previous : null; }
            return __exception;
        }

        private void BindNativeCorpse(NativeCorpseOwner owner, GameObject corpse)
        {
            int instance = corpse.GetInstanceID();
            if (corpseEntityByInstance.ContainsKey(instance) || corpseObjectByEntity.ContainsKey(owner.entity)) return;
            corpseEntityByInstance[instance] = owner.entity;
            corpseBoundObjects[instance] = corpse;
            corpseObjectByEntity[owner.entity] = corpse;
            bool gull = RegisterGullOutroSource(owner.entity, corpse);
            nativeCorpseOwners.Remove(owner.entity);
            for (int i = corpseClaims.Count - 1; i >= 0; i--)
                if (corpseClaims[i].entityId == owner.entity) corpseClaims.RemoveAt(i);
            corpseClaimBindingCounter.RecordSuccessfulBinding();
            if (++nativeCorpsesCaptured <= 32)
                LogBoth("Native corpse captured enemy=" + owner.entity + " instance=" + instance
                    + " debris=" + (corpse.GetComponent<DebrisObject>() != null)
                    + " gull=" + gull);
        }
    }
}
