using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : EnemyExplosionVisuals.IHost
    {
        internal sealed class EnemyExplosionVisualsState
        {
            public readonly List<EnemyExplosionVisuals.ExplosionSend> explosionSends = new List<EnemyExplosionVisuals.ExplosionSend>();
            public readonly EnemyExplosionWire.Replay explosionReplay = new EnemyExplosionWire.Replay();
            public readonly PendingCreationQueue<uint, EnemyExplosionVisuals.PendingExplosionVisual> pendingExplosionVisuals =
                new PendingCreationQueue<uint, EnemyExplosionVisuals.PendingExplosionVisual>();
            public readonly Dictionary<int, EnemyExplosionVisuals.ExplosionPrefabSafety> explosionPrefabSafety = new Dictionary<int, EnemyExplosionVisuals.ExplosionPrefabSafety>();
            public float explosionPulseAt, explosionDiagAt;
            public long explosionReceived, explosionRendered, explosionExpired, explosionResourceMissing, explosionSendOverflow;
            public long explosionSoundPlayed, explosionSoundSkipped, explosionSoundTicks;
            public long explosionSoundTicksMax;
        }

        private readonly EnemyExplosionVisualsState explosionState = new EnemyExplosionVisualsState();

        private readonly Dictionary<uint, EnemyExplosionVisuals.ExplosionView> explosionViews = new Dictionary<uint, EnemyExplosionVisuals.ExplosionView>();
        private List<uint> explosionViewIdsScratch;
        private long explosionSoundErrors;
        private EnemyExplosionVisuals enemyExplosionVisuals;

        private EnemyExplosionVisuals ExplosionVisuals
        {
            get { return enemyExplosionVisuals ?? (enemyExplosionVisuals = new EnemyExplosionVisuals(this, explosionState, explosionViews)); }
        }

        bool EnemyExplosionVisuals.IHost.IsClient { get { return IsClient; } }
        bool EnemyExplosionVisuals.IHost.Hosting { get { return hosting; } }
        bool EnemyExplosionVisuals.IHost.SessionStarted { get { return sessionStarted; } }
        bool EnemyExplosionVisuals.IHost.Verbose { get { return verboseLogs; } }
        long EnemyExplosionVisuals.IHost.Observed { get { return explosionObserved; } }
        long EnemyExplosionVisuals.IHost.WarningsObserved { get { return explosionWarningsObserved; } }
        long EnemyExplosionVisuals.IHost.ObservationErrors { get { return explosionObservationErrors; } }
        bool EnemyExplosionVisuals.IHost.CanCreateEnemyDummies() { return CanCreateEnemyDummies(); }
        void EnemyExplosionVisuals.IHost.BroadcastWorldPacket(byte[] packet) { BroadcastWorldPacket(packet); }
        void EnemyExplosionVisuals.IHost.LogBoth(string text) { LogBoth(text); }
        AIActor EnemyExplosionVisuals.IHost.ResolveEnemyResourcePrefab(string identity) { return ResolveEnemyResourcePrefab(identity); }
        void EnemyExplosionVisuals.IHost.Present(EnemyExplosionWire.Frame frame, float age) { PresentNativeExplosionVisual(frame, age); }

        // Both capture and the diagnostic observer use these original method identities.
        private void QueueEnemyExplosionVisual(EnemyExplosionWire.Frame frame) { ExplosionVisuals.QueueEnemyExplosionVisual(frame); }
        private void PresentNativeExplosionVisual(EnemyExplosionWire.Frame frame, float age) { ExplosionVisuals.PresentNativeExplosionVisual(frame, age); }
        private void HandleEnemyExplosionVisual(byte[] packet) { ExplosionVisuals.HandleEnemyExplosionVisual(packet); }
        private void TickEnemyExplosionVisuals() { ExplosionVisuals.TickEnemyExplosionVisuals(ref explosionViewIdsScratch, ref explosionSoundErrors); }
        private void ClearEnemyExplosionVisuals() { ExplosionVisuals.ClearEnemyExplosionVisuals(nativeExplosionLifetime); }
        private static bool ExplosionVisualPrefabSafe(GameObject prefab, int depth) { return EnemyExplosionVisuals.ExplosionVisualPrefabSafe(prefab, depth); }

        private sealed class NativeExplosionScope
        {
            public Guid guid;
            public ushort component;
            public int floor, generation, roomX, roomY;
            public ExplodeOnDeath source;
            public MetalGearRatDeathController mech;
            public GameObject effect, warningEffect;
            public byte kind;
            public bool defaultEffect, chainScope;
            public Vector2 normal;
            public readonly List<GameObject> spawned = new List<GameObject>();
            public readonly Dictionary<GameObject, ushort> mechEffects = new Dictionary<GameObject, ushort>();
        }
        [ThreadStatic] private static NativeExplosionScope nativeExplosionScope;
        private readonly NativeExplosionLifetimeCore nativeExplosionLifetime = new NativeExplosionLifetimeCore();
        private uint explosionSequence;
        private long explosionObserved, explosionWarningsObserved, explosionObservationErrors;
        private long explosionTriggers, explosionChains;

        private void InstallNativeExplosionHooks(Harmony harmony)
        {
            Type p = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(ExplodeOnDeath), "OnTrigger"),
                prefix: new HarmonyMethod(p, "NativeExplosionTriggerPrefix"),
                finalizer: new HarmonyMethod(p, "NativeExplosionTriggerFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(ExplodeOnDeath), "HandleChainExplosion"),
                postfix: new HarmonyMethod(p, "NativeExplosionChainPostfix"));
            harmony.Patch(AccessTools.Method(typeof(Exploder), "HandleExplosion"),
                postfix: new HarmonyMethod(p, "NativeExplosionIteratorPostfix"));
            harmony.Patch(AccessTools.Method(typeof(MetalGearRatDeathController), "OnDeathExplosionsCR"),
                postfix: new HarmonyMethod(p, "NativeMechDeathExplosionsPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(p, "NativeExplosionSpawnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "Despawn", new Type[] { typeof(GameObject) }),
                prefix: new HarmonyMethod(p, "NativeExplosionDespawnPrefix"));
        }
        private void NativeExplosionObservationFailed(Exception error)
        {
            if (++explosionObservationErrors <= 8) LogBoth("native explosion observation failed: " + error);
        }
        private bool NativeExplosionScopeCurrent(NativeExplosionScope scope)
        {
            return scope != null && !IsClient && hosting && sessionStarted
                && scope.floor == hostFloorCounter && scope.generation == nativeExplosionLifetime.Generation
                && CanCreateEnemyDummies();
        }
        private NativeExplosionScope MakeNativeExplosionScope(ExplodeOnDeath source)
        {
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies() || source == null) return null;
            AIActor actor = source.aiActor != null ? source.aiActor : source.GetComponentInParent<AIActor>();
            if (actor == null || actor.CompanionOwner != null || actor.ParentRoom == null) return null;
            Guid guid;
            if (string.IsNullOrEmpty(actor.EnemyGuid) || actor.EnemyGuid.Length != 32) return null;
            try { guid = new Guid(actor.EnemyGuid); }
            catch (FormatException) { return null; }
            ExplodeOnDeath[] components = actor.GetComponentsInChildren<ExplodeOnDeath>(true);
            int index = Array.IndexOf(components, source);
            if (index < 0 || index >= 256) return null;
            IntVector2 room = actor.ParentRoom.area.basePosition;
            return new NativeExplosionScope { guid = guid, component = (ushort)index, source = source,
                warningEffect = source.ChainTargetSprite,
                floor = hostFloorCounter, generation = nativeExplosionLifetime.Generation, roomX = room.x, roomY = room.y };
        }
        private static void NativeExplosionTriggerPrefix(ExplodeOnDeath __instance, out NativeExplosionScope __state)
        {
            __state = nativeExplosionScope;
            // Clear unrelated outer context even if this source cannot be represented.
            nativeExplosionScope = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                nativeExplosionScope = plugin.MakeNativeExplosionScope(__instance);
                if (nativeExplosionScope != null && ++plugin.explosionTriggers <= 32)
                    plugin.LogBoth("Native explosion trigger guid=" + nativeExplosionScope.guid + " chain=" + __instance.LinearChainExplosion
                        + " type=" + __instance.deathType + " enabled=" + __instance.enabled);
            }
            catch (Exception error) { plugin.NativeExplosionObservationFailed(error); }
        }
        private static Exception NativeExplosionTriggerFinalizer(Exception __exception, NativeExplosionScope __state)
        {
            nativeExplosionScope = __state;
            return __exception; // Native exceptions retain their original semantics.
        }
        private static IEnumerator ScopeNativeExplosion(IEnumerator iterator, NativeExplosionScope scope)
        {
            return new ScopedNativeIterator<NativeExplosionScope>(iterator, scope,
                delegate { return nativeExplosionScope; }, delegate(NativeExplosionScope value) { nativeExplosionScope = value; },
                delegate(NativeExplosionScope value) {
                    EtgMultiplayerPlugin plugin = Instance;
                    if (plugin == null) return;
                    try { plugin.FlushNativeExplosionSpawns(value); }
                    catch (Exception error) { plugin.NativeExplosionObservationFailed(error); }
                });
        }
        private static void NativeMechDeathExplosionsPostfix(MetalGearRatDeathController __instance,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __result == null)
                return;
            AIActor actor = __instance.aiActor;
            if (actor == null || actor.ParentRoom == null) return;
            IntVector2 room = actor.ParentRoom.area.basePosition;
            NativeExplosionScope scope = new NativeExplosionScope { guid = new Guid(actor.EnemyGuid),
                mech = __instance, kind = EnemyExplosionWire.MechDeath, floor = plugin.hostFloorCounter,
                generation = plugin.nativeExplosionLifetime.Generation, roomX = room.x, roomY = room.y };
            __result = ScopeNativeExplosion(__result, scope);
        }
        private static void NativeExplosionChainPostfix(ExplodeOnDeath __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __result == null || plugin.IsClient) return;
            try
            {
                // The initial explosion may already have retired its actor/room.
                // Preserve the provenance captured BEFORE OnTrigger's native work;
                // direct chain callers still resolve their live component normally.
                NativeExplosionScope parent = nativeExplosionScope;
                NativeExplosionScope scope = parent != null && ReferenceEquals(parent.source, __instance)
                    ? new NativeExplosionScope { guid = parent.guid, component = parent.component,
                        floor = parent.floor, generation = parent.generation, roomX = parent.roomX, roomY = parent.roomY,
                        source = parent.source, warningEffect = parent.warningEffect }
                    : plugin.MakeNativeExplosionScope(__instance);
                if (++plugin.explosionChains <= 32)
                    plugin.LogBoth("Native explosion chain iterator observed=" + (scope != null)
                        + " guid=" + (scope == null ? "unresolved" : scope.guid.ToString()));
                if (scope != null)
                {
                    // The iterator's identity survives source destruction and also
                    // covers chains whose resource has no warning sprite.
                    scope.chainScope = true;
                    scope.kind = EnemyExplosionWire.Warning;
                    __result = ScopeNativeExplosion(__result, scope);
                }
            }
            catch (Exception error) { plugin.NativeExplosionObservationFailed(error); }
        }
        private static void NativeExplosionIteratorPostfix(ExplosionData data, Vector2 sourceNormal, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NativeExplosionScope parent = nativeExplosionScope;
            if (plugin == null || !plugin.NativeExplosionScopeCurrent(parent) || __result == null || data == null) return;
            try
            {
                // Exploder.Explode has already resolved useDefaultExplosion. Persist
                // this source across queue/comprehensive-delay yields and actor removal.
                bool chain = parent.chainScope || parent.kind == EnemyExplosionWire.Warning;
                if (parent.source != null && ReferenceEquals(data, parent.source.LinearChainExplosionData)) chain = true;
                bool defaults = GameManager.Instance.Dungeon != null
                    && ReferenceEquals(data, GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData);
                var scope = new NativeExplosionScope { guid = parent.guid, component = parent.component,
                    floor = parent.floor, generation = parent.generation, roomX = parent.roomX, roomY = parent.roomY,
                    source = parent.source, effect = data.effect, normal = sourceNormal, chainScope = chain,
                    kind = chain ? EnemyExplosionWire.ChainBlast : EnemyExplosionWire.Blast, defaultEffect = defaults };
                __result = ScopeNativeExplosion(__result, scope);
            }
            catch (Exception error) { plugin.NativeExplosionObservationFailed(error); }
        }
        private static void NativeExplosionSpawnPostfix(GameObject prefab, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                NativeExplosionScope scope = nativeExplosionScope;
                if (!plugin.NativeExplosionScopeCurrent(scope) || __result == null) return;
                if (scope.kind == EnemyExplosionWire.MechDeath)
                {
                    int effect = scope.mech.explosionVfx.IndexOf(prefab);
                    if (effect >= 0)
                    {
                        scope.spawned.Add(__result);
                        scope.mechEffects[__result] = (ushort)effect;
                    }
                }
                else if (scope.kind == EnemyExplosionWire.Blast || scope.kind == EnemyExplosionWire.ChainBlast)
                {
                    if (prefab == scope.effect) scope.spawned.Add(__result);
                }
                else if (scope.warningEffect != null && prefab == scope.warningEffect)
                {
                    scope.kind = EnemyExplosionWire.Warning;
                    scope.spawned.Add(__result);
                }
            }
            catch (Exception error) { plugin.NativeExplosionObservationFailed(error); }
        }
        private EnemyExplosionWire.Frame NativeExplosionFrame(NativeExplosionScope scope, GameObject go)
        {
            if (++explosionSequence == 0) ++explosionSequence;
            Vector3 pos = go.transform.position, scale = go.transform.lossyScale;
            tk2dBaseSprite sprite = go.GetComponentInChildren<tk2dBaseSprite>();
            tk2dSpriteAnimator animator = go.GetComponentInChildren<tk2dSpriteAnimator>();
            uint now = unchecked((uint)Environment.TickCount);
            return new EnemyExplosionWire.Frame { Sequence = explosionSequence, Enemy = scope.guid, Component = scope.component,
                Kind = scope.kind, DefaultEffect = scope.defaultEffect, RoomX = scope.roomX, RoomY = scope.roomY,
                X = pos.x, Y = pos.y, Z = pos.z, Angle = go.transform.eulerAngles.z,
                ScaleX = scale.x, ScaleY = scale.y, ScaleZ = scale.z, Height = sprite == null ? 0 : sprite.HeightOffGround,
                Fps = animator == null ? 0 : Mathf.Max(0, animator.ClipFps),
                NormalX = scope.normal.x, NormalY = scope.normal.y, CreatedMs = now, SentMs = now };
        }
        private void FlushNativeExplosionSpawns(NativeExplosionScope scope)
        {
            if (scope == null) return;
            if (!NativeExplosionScopeCurrent(scope)) { scope.spawned.Clear(); return; }
            // Run after native MoveNext: warning Play(overrideFps), rotation, height
            // randomisation, debris and scorch setup have now actually happened.
            GameObject[] spawned = scope.spawned.ToArray();
            scope.spawned.Clear(); // Observer failure must never re-emit an earlier spawn.
            foreach (GameObject go in spawned)
            {
                if (go == null) continue;
                EnemyExplosionWire.Frame frame = NativeExplosionFrame(scope, go);
                if (scope.kind == EnemyExplosionWire.MechDeath)
                {
                    frame.Component = scope.mechEffects[go];
                    scope.mechEffects.Remove(go);
                }
                if (!EnemyExplosionWire.ValidFrame(frame))
                {
                    NativeExplosionObservationFailed(new InvalidOperationException("native explosion frame invalid"));
                    continue; // Drop only this observation; never abort native gameplay.
                }
                if (scope.kind == EnemyExplosionWire.Warning || scope.kind == EnemyExplosionWire.MechDeath)
                    nativeExplosionLifetime.Track(go.GetInstanceID(), frame);
                if (scope.kind == EnemyExplosionWire.Warning) explosionWarningsObserved++;
                else explosionObserved++;
                QueueEnemyExplosionVisual(frame);
            }
        }
        private static void NativeExplosionDespawnPrefix(GameObject instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || instance == null) return;
            try
            {
                EnemyExplosionWire.Frame start;
                int instanceId = instance.GetInstanceID();
                if (!plugin.nativeExplosionLifetime.TryTake(instanceId, out start)) return;
                if (++plugin.explosionSequence == 0) ++plugin.explosionSequence;
                uint now = unchecked((uint)Environment.TickCount);
                plugin.QueueEnemyExplosionVisual(new EnemyExplosionWire.Frame {
                    Sequence = plugin.explosionSequence, Target = start.Sequence, Kind = EnemyExplosionWire.End,
                    Enemy = start.Enemy, Component = start.Component, RoomX = start.RoomX, RoomY = start.RoomY,
                    CreatedMs = now, SentMs = now });
            }
            catch (Exception error) { plugin.NativeExplosionObservationFailed(error); }
        }
    }
}
