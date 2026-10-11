using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string MeduziMuzzleGuid = "c367f00240a64d5d9f3c26484dc35833";
        private sealed class MeduziMuzzleCapture
        {
            public EtgMultiplayerPlugin plugin;
            public ChargeOwner owner;
            public int id;
            public GameObject prefab;
            public readonly List<ChargeSource> sources = new List<ChargeSource>();
        }
        [ThreadStatic] private static MeduziMuzzleCapture meduziMuzzleScope;

        private void InstallMeduziMuzzleHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(VFXPool), "SpawnAtLocalPosition", new Type[] {
                typeof(Vector3), typeof(float), typeof(Transform), typeof(Vector2?), typeof(Vector2?),
                typeof(bool), typeof(VFXComplex.SpawnMethod), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziMuzzlePoolPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziMuzzlePoolFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX", new Type[] {
                typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziMuzzleSpawned"));
        }
        private static VFXPool MeduziMuzzlePool(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != MeduziMuzzleGuid || actor.bulletBank == null) return null;
            var bullet = actor.bulletBank.GetBullet();
            return bullet == null ? null : bullet.MuzzleFlashEffects;
        }
        private static GameObject SingleChargePrefab(VFXPool pool)
        {
            return pool != null && pool.effects != null && pool.effects.Length == 1
                && pool.effects[0] != null && pool.effects[0].effects != null
                && pool.effects[0].effects.Length == 1 && pool.effects[0].effects[0] != null
                ? pool.effects[0].effects[0].effect : null;
        }
        private static void MeduziMuzzlePoolPrefix(VFXPool __instance, Transform parent,
            out MeduziMuzzleCapture __state)
        {
            __state = meduziMuzzleScope;
            meduziMuzzleScope = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || !plugin.CanCreateEnemyDummies() || parent == null) return;
            try
            {
                AIActor actor = parent.GetComponentInParent<AIActor>();
                int id;
                if (actor == null || actor.CompanionOwner != null || actor.IsGone
                    || actor.healthHaver == null || actor.healthHaver.IsDead
                    || !object.ReferenceEquals(MeduziMuzzlePool(actor), __instance)
                    || !plugin.TryFindEnemyActor(actor, out id) || id < 0 || id > ushort.MaxValue) return;
                EnemyState state;
                if (!plugin.enemyStates.TryGetValue(id, out state) || state.floor != plugin.hostFloorCounter
                    || plugin.IsEnemyTombstoned(id)) return;
                GameObject prefab = SingleChargePrefab(__instance);
                if (prefab == null) throw new InvalidOperationException("Meduzi muzzle pool is not a single authored effect");
                ChargeOwner owner;
                bool known = plugin.chargeOwners.TryGetValue(id, out owner);
                if (!known || owner.actor != actor || !object.ReferenceEquals(owner.meduziPool, __instance))
                {
                    if (!known && plugin.chargeOwners.Count >= BeholsterChargeWire.MaxOwners) return;
                    uint nextId = known ? owner.nextId : 0;
                    plugin.chargeOwners[id] = owner = new ChargeOwner {
                        actor = actor, meduziPool = __instance, nextId = nextId };
                }
                meduziMuzzleScope = new MeduziMuzzleCapture {
                    plugin = plugin, owner = owner, id = id, prefab = prefab };
            }
            catch (Exception e) { plugin.ChargeObservationFailed(e); }
        }
        private static void MeduziMuzzleSpawned(GameObject prefab, GameObject __result)
        {
            MeduziMuzzleCapture scope = meduziMuzzleScope;
            if (scope == null || __result == null || !object.ReferenceEquals(scope.prefab, prefab)
                || object.ReferenceEquals(prefab, __result)) return;
            try
            {
                tk2dBaseSprite[] sprites = __result.GetComponentsInChildren<tk2dBaseSprite>(true);
                if (sprites.Length != 1 || !(sprites[0] is tk2dSprite) || sprites[0].gameObject != __result)
                    throw new InvalidOperationException("Meduzi muzzle instance is not a single root sprite");
                foreach (ChargeSource source in scope.sources)
                    if (source.sprite == sprites[0]) return;
                // SpawnVFX marks a fresh borrow even if no tick observed the pool return.
                scope.owner.sources.RemoveAll(delegate(ChargeSource source) {
                    return source.sprite == sprites[0] || source.sprite == null || !source.sprite.gameObject.activeInHierarchy;
                });
                if (scope.owner.sources.Count >= BeholsterChargeWire.MaxSprites)
                    throw new InvalidOperationException("Meduzi muzzle source capacity");
                var captured = new ChargeSource { id = NextChargeSourceId(scope.owner), pending = true,
                    kind = BeholsterChargeWire.MeduziMuzzle, sprite = (tk2dSprite)sprites[0] };
                scope.owner.sources.Add(captured);
                scope.sources.Add(captured);
            }
            catch (Exception e) { scope.plugin.ChargeObservationFailed(e); }
        }
        private static Exception MeduziMuzzlePoolFinalizer(Exception __exception, MeduziMuzzleCapture __state)
        {
            MeduziMuzzleCapture current = meduziMuzzleScope;
            meduziMuzzleScope = __state;
            // SpawnVFX returns before VFXComplex adjusts rotation, attachment and height.
            if (current != null && __exception == null)
            {
                ChargeOwner registered;
                EnemyState state;
                if (current.plugin.chargeOwners.TryGetValue(current.id, out registered)
                    && object.ReferenceEquals(registered, current.owner)
                    && !current.plugin.IsClient && current.plugin.hosting && current.plugin.sessionStarted
                    && current.plugin.CanCreateEnemyDummies() && !current.plugin.IsEnemyTombstoned(current.id)
                    && current.plugin.enemyStates.TryGetValue(current.id, out state)
                    && state.actor == current.owner.actor && state.floor == current.plugin.hostFloorCounter
                    && state.actor != null && !state.actor.IsGone && state.actor.healthHaver != null
                    && !state.actor.healthHaver.IsDead)
                    try
                    {
                        foreach (ChargeSource source in current.sources) source.pending = false;
                        current.plugin.SampleBeholsterCharge(current.id, current.owner, true);
                    }
                    catch (Exception e) { current.plugin.ChargeObservationFailed(e); }
            }
            if (current != null)
                foreach (ChargeSource source in current.sources)
                    if (source.pending) current.owner.sources.Remove(source);
            return __exception;
        }
    }
}
