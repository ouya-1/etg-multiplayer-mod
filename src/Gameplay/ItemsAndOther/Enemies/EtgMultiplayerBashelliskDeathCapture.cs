using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BashelliskDeathCapture
        {
            public int id, floor;
            public object generation;
            public float expiresAt, sendAt;
            public AIActor actor;
            public BashelliskHeadController head;
            public bool completed;
            public int steps, effectSpawns, published;
            public readonly BashelliskDeathSampler sampler;
            public readonly BashelliskDeathResources resources;
            public BashelliskDeathWire.Frame frame;
            public readonly HashSet<VFXPool> pools = new HashSet<VFXPool>();
            public readonly List<BashelliskSegment> segments = new List<BashelliskSegment>();
            public readonly List<BashelliskCapturedEffect> effects = new List<BashelliskCapturedEffect>();

            public BashelliskDeathCapture(BashelliskDeathResources resources)
            {
                this.resources = resources;
                // Sample only the exact authored particle roots this actor's prefab
                // declares, so an undeclared particle still fails closed.
                if (resources == null) throw new ArgumentNullException("resources");
                // #347: the runtime presentation channel is part of wire revision 143; both ends run
                // the same build because the handshake rejects other revisions.
                this.sampler = new BashelliskDeathSampler(resources.DeclaredParticles,
                    delegate(tk2dBaseSprite sprite) { return resources.CaptureMaterial(sprite); },
                    true,
                    delegate(tk2dBaseSprite sprite, BashelliskDeathWire.Part part) {
                        return resources.CaptureMaterial(sprite, part);
                    });
            }
        }

        private sealed class BashelliskCapturedEffect
        {
            public GameObject prefab, instance;
        }

        [ThreadStatic] private static BashelliskDeathCapture bashelliskDeathScope;
        [ThreadStatic] private static bool bashelliskDeathPoolScope;
        private object bashelliskCaptureGeneration = new object();
        private readonly Dictionary<int, BashelliskDeathCapture> bashelliskDeathCaptures =
            new Dictionary<int, BashelliskDeathCapture>();
        private sealed class BashelliskDeathCaptureState
        {
            public readonly List<int> bashelliskExpiredCaptures = new List<int>();
            public int bashelliskCaptureErrors;
        }

        private readonly BashelliskDeathCaptureState bashelliskDeathCaptureState = new BashelliskDeathCaptureState();

        private void InstallBashelliskDeathCapture(Harmony harmony)
        {
            Type plugin = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(BashelliskDeathController), "OnDeathCR"),
                postfix: new HarmonyMethod(plugin, "ObserveBashelliskDeathIterator"));
            harmony.Patch(AccessTools.Method(typeof(VFXPool), "SpawnAtPosition", new Type[] {
                typeof(Vector3), typeof(float), typeof(Transform), typeof(Vector2?), typeof(Vector2?),
                typeof(float?), typeof(bool), typeof(VFXComplex.SpawnMethod), typeof(tk2dBaseSprite), typeof(bool) }),
                prefix: new HarmonyMethod(plugin, "BashelliskPoolPrefix"),
                finalizer: new HarmonyMethod(plugin, "BashelliskPoolFinalizer"));
            foreach (Type[] signature in new[] {
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) },
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) },
                new Type[] { typeof(GameObject), typeof(bool) } })
                harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX", signature),
                    postfix: new HarmonyMethod(plugin, "BashelliskEffectSpawned"));
            foreach (Type[] signature in new[] {
                new Type[] { typeof(GameObject) },
                new Type[] { typeof(GameObject), typeof(PathologicalGames.PrefabPool) } })
                harmony.Patch(AccessTools.Method(typeof(SpawnManager), "Despawn", signature),
                    prefix: new HarmonyMethod(plugin, "BashelliskLeaseEnded"));
            // Observe the common native pool boundary as well: FIFO and direct
            // SpawnPool users do not necessarily pass through SpawnManager.Despawn.
            harmony.Patch(AccessTools.Method(typeof(PathologicalGames.PrefabPool), "DespawnInstance",
                new Type[] { typeof(Transform), typeof(bool) }),
                prefix: new HarmonyMethod(plugin, "BashelliskPooledEffectRetired"));
            harmony.Patch(AccessTools.Method(typeof(PathologicalGames.PrefabPool), "SpawnInstance",
                new Type[] { typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(plugin, "BashelliskPooledEffectBorrowed"));
        }

        private bool BashelliskCaptureCurrent(BashelliskDeathCapture capture)
        {
            return capture != null && !IsClient && hosting && sessionStarted
                && capture.floor == hostFloorCounter
                && object.ReferenceEquals(capture.generation, bashelliskCaptureGeneration)
                && BraveTime.ScaledTimeSinceStartup < capture.expiresAt && CanCreateEnemyDummies();
        }

        private void BashelliskCaptureFailed(Exception error)
        {
            if (++bashelliskDeathCaptureState.bashelliskCaptureErrors <= 8)
                try { LogBoth("Bashellisk death observation failed: " + error); } catch { }
        }

        private BashelliskDeathCapture BeginBashelliskCapture(BashelliskDeathController controller)
        {
            if (controller == null) return null;
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies())
            {
                LogBoth("Bashellisk death capture skipped reason=session-or-dummy-gate");
                return null;
            }
            AIActor actor = controller.GetComponent<AIActor>();
            BashelliskHeadController head = controller.GetComponent<BashelliskHeadController>();
            if (actor == null || head == null || actor.ParentRoom == null) return null;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                if (pair.Value.actor != actor) continue;
                // Capture identity before native death removes the gameplay owner.
                if (bashelliskDeathCaptures.ContainsKey(pair.Key) || bashelliskDeathCaptures.Count >= 32)
                    return null;
                var prefab = ResolveEnemyResourcePrefab(actor.EnemyGuid);
                if (prefab == null || object.ReferenceEquals(prefab, actor))
                    throw new InvalidOperationException("Bashellisk authored capture prefab unavailable");
                var capture = new BashelliskDeathCapture(new BashelliskDeathResources(prefab)) {
                    id = pair.Key, floor = hostFloorCounter,
                    generation = bashelliskCaptureGeneration, expiresAt = BraveTime.ScaledTimeSinceStartup + 8f,
                    actor = actor, head = head };
                try
                {
                    if (controller.HeadVfx != null) capture.pools.Add(controller.HeadVfx);
                    foreach (BashelliskSegment segment in head.Body)
                    {
                        if (segment == null) continue;
                        if (capture.segments.Count >= BashelliskDeathWire.MaxParts)
                            throw new InvalidOperationException("Bashellisk native body exceeds capture bound");
                        capture.segments.Add(segment);
                        BashelliskBodyController body = segment as BashelliskBodyController;
                        if (body != null && body.majorBreakable != null && body.majorBreakable.breakVfx != null)
                            capture.pools.Add(body.majorBreakable.breakVfx);
                    }
                    bashelliskDeathCaptures.Add(pair.Key, capture);
                    LogBoth("Bashellisk death capture begin id=" + pair.Key + " segments="
                        + capture.segments.Count + " pools=" + capture.pools.Count);
                    return capture;
                }
                catch { DisposeBashelliskCapture(capture); throw; }
            }
            return null;
        }

        private static void ObserveBashelliskDeathIterator(BashelliskDeathController __instance,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __result == null) return;
            try
            {
                BashelliskDeathCapture capture = plugin.BeginBashelliskCapture(__instance);
                if (capture == null) return;
                IEnumerator sampled = new LightingEnumerator(__result, delegate(bool completed) {
                    if (!plugin.BashelliskCaptureCurrent(capture)) return;
                    capture.steps++;
                    capture.completed = completed;
                    plugin.SampleBashelliskCapture(capture);
                }, plugin.BashelliskCaptureFailed);
                __result = new ScopedNativeIterator<BashelliskDeathCapture>(sampled, capture,
                    delegate { return bashelliskDeathScope; },
                    delegate(BashelliskDeathCapture value) { bashelliskDeathScope = value; }, null);
            }
            catch (Exception error) { plugin.BashelliskCaptureFailed(error); }
        }

        private static void BashelliskPoolPrefix(VFXPool __instance, out bool __state)
        {
            __state = bashelliskDeathPoolScope;
            bashelliskDeathPoolScope = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                if (plugin.BashelliskCaptureCurrent(bashelliskDeathScope))
                    bashelliskDeathPoolScope = bashelliskDeathScope.pools.Contains(__instance);
            }
            catch (Exception error) { plugin.BashelliskCaptureFailed(error); }
        }

        private static Exception BashelliskPoolFinalizer(Exception __exception, bool __state)
        {
            bashelliskDeathPoolScope = __state;
            return __exception;
        }

        private static void BashelliskEffectSpawned(GameObject prefab, GameObject __result)
        {
            BashelliskLeaseEnded(__result);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !bashelliskDeathPoolScope || __result == null) return;
            try
            {
                BashelliskDeathCapture capture = bashelliskDeathScope;
                if (!plugin.BashelliskCaptureCurrent(capture)) return;
                if (capture.effectSpawns >= 128)
                    throw new InvalidOperationException("Bashellisk death effect capture capacity exceeded");
                capture.sampler.RegisterEffect(prefab, __result);
                capture.effectSpawns++;
                capture.effects.Add(new BashelliskCapturedEffect { prefab = prefab, instance = __result });
            }
            catch (Exception error)
            {
                if (bashelliskDeathScope != null) bashelliskDeathScope.expiresAt = float.NegativeInfinity;
                plugin.BashelliskCaptureFailed(error);
            }
        }

        private static void BashelliskPooledEffectRetired(Transform xform)
        {
            BashelliskLeaseEnded(xform == null ? null : xform.gameObject);
        }

        private static void BashelliskPooledEffectBorrowed(Transform __result)
        {
            BashelliskLeaseEnded(__result == null ? null : __result.gameObject);
        }

        private static void BashelliskLeaseEnded(GameObject instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || instance == null || plugin.IsClient
                || !plugin.hosting || plugin.bashelliskDeathCaptures.Count == 0) return;
            foreach (BashelliskDeathCapture capture in plugin.bashelliskDeathCaptures.Values)
                try
                {
                    capture.sampler.RetireEffect(instance);
                    for (int i = capture.effects.Count - 1; i >= 0; --i)
                        if (capture.effects[i].instance == null
                            || BashelliskDeathSampler.IsInEffect(capture.effects[i].instance, instance))
                            capture.effects.RemoveAt(i);
                }
                catch (Exception error)
                {
                    capture.expiresAt = float.NegativeInfinity;
                    plugin.BashelliskCaptureFailed(error);
                }
        }

        private static void DisposeBashelliskCapture(BashelliskDeathCapture capture)
        {
            capture.sampler.Dispose();
            capture.effects.Clear();
            capture.segments.Clear();
            capture.pools.Clear();
            capture.actor = null;
            capture.head = null;
            capture.frame = null;
            capture.resources.Dispose();
        }

        private void TickBashelliskDeathCaptures()
        {
            if (bashelliskDeathCaptures.Count == 0) return;
            List<int> expired = bashelliskDeathCaptureState.bashelliskExpiredCaptures;
            expired.Clear();
            foreach (KeyValuePair<int, BashelliskDeathCapture> pair in bashelliskDeathCaptures)
            {
                if (!BashelliskCaptureCurrent(pair.Value)) { expired.Add(pair.Key); continue; }
                if (Time.unscaledTime < pair.Value.sendAt) continue;
                pair.Value.sendAt = Time.unscaledTime + 0.05f;
                try { PublishBashelliskCapture(pair.Value, SampleBashelliskCapture(pair.Value, true)); }
                catch (Exception error) { expired.Add(pair.Key); BashelliskCaptureFailed(error); }
            }
            foreach (int id in expired)
            {
                LogBoth("Bashellisk death capture end id=" + id + " steps="
                    + bashelliskDeathCaptures[id].steps + " samples=" + bashelliskDeathCaptures[id].published
                    + " remaining=" + (bashelliskDeathCaptures[id].expiresAt - BraveTime.ScaledTimeSinceStartup).ToString("F2"));
                DisposeBashelliskCapture(bashelliskDeathCaptures[id]);
                bashelliskDeathCaptures.Remove(id);
            }
        }

        private byte[][] SampleBashelliskCapture(BashelliskDeathCapture capture, bool publish = false)
        {
            capture.published++;
            if (capture.id < 0 || capture.id > ushort.MaxValue)
                throw new InvalidOperationException("Bashellisk capture owner out of range");
            var roots = new List<GameObject>();
            if (capture.head != null) roots.Add(capture.head.gameObject);
            foreach (BashelliskSegment segment in capture.segments)
                if (segment != null) roots.Add(segment.gameObject);
            foreach (BashelliskCapturedEffect effect in capture.effects)
                if (effect.instance != null) roots.Add(effect.instance);
            byte[][] packets;
            capture.frame = capture.sampler.Sample((ushort)capture.id, roots, capture.completed, out packets, publish);
            return packets;
        }

        private void ClearBashelliskDeathCaptures()
        {
            ClearBashelliskDeathStreams();
            bashelliskCaptureGeneration = new object();
            foreach (var capture in bashelliskDeathCaptures.Values) DisposeBashelliskCapture(capture);
            bashelliskDeathCaptures.Clear();
        }
        // W13-08: per-plugin transport state and capture publication.
        internal sealed class BashelliskDeathStream
        {
            public BashelliskDeathWire.Assembler assembler;
            public BashelliskDeathWire.Frame frame;
            public float expiresAt;
            public bool closed;
            public BashelliskDeathVisual view;
            public BashelliskDeathResources resources;
            public Dungeonator.RoomHandler room;
            public Dungeonator.Dungeon dungeon;
            public bool terminalReceived;
            public int applies;
        }
        private readonly Dictionary<ushort, BashelliskDeathStream> bashelliskDeathStreams =
            new Dictionary<ushort, BashelliskDeathStream>();

        private void PublishBashelliskCapture(BashelliskDeathCapture capture, byte[][] packets)
        {
            if (IsClient || !hosting || !sessionStarted || !BashelliskCaptureCurrent(capture)
                || capture.frame == null) return;
            foreach (byte[] packet in packets) BroadcastWorldPacket(packet);
            if (capture.frame.Sequence <= 4 || capture.frame.Ended)
                LogBoth("Bashellisk death publish seq=" + capture.frame.Sequence
                    + " parts=" + capture.frame.Parts.Length + " chunks=" + packets.Length
                    + " ended=" + capture.frame.Ended);
        }

        internal sealed class BashelliskDeathTransportState
        {
            public int bashelliskDeathPackets, bashelliskDeathInvalid, bashelliskDeathFrames;
        }

        private readonly BashelliskDeathTransportState bashelliskDeathTransportState = new BashelliskDeathTransportState();

        // W13-08: narrow transport port and entry points.
        internal struct BashelliskTransportPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal BashelliskTransportPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal byte ProtocolRevision { get { return EtgMultiplayerPlugin.ProtocolRevision; } }
            internal Dictionary<ushort, BashelliskDeathStream> bashelliskDeathStreams { get { return owner.bashelliskDeathStreams; } }
            internal BashelliskDeathTransportState bashelliskDeathTransportState { get { return owner.bashelliskDeathTransportState; } }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal AIActor ResolveEnemyResourcePrefab(string guid) { return EtgMultiplayerPlugin.ResolveEnemyResourcePrefab(guid); }
            internal bool TryPosition(int id, AIActor actor, out Vector2 net)
            {
                EnemyState state;
                if (!owner.enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor))
                { net = default(Vector2); return false; }
                net = state.net; return true;
            }
        }
        private void HandleBashelliskDeath(byte[] packet)
        { BashelliskDeathTransport.HandleBashelliskDeath(new BashelliskTransportPort(this), packet); }
        private void TickBashelliskDeathStreams()
        { BashelliskDeathTransport.TickBashelliskDeathStreams(new BashelliskTransportPort(this)); }
        private void ClearBashelliskDeathStreams()
        { BashelliskDeathTransport.ClearBashelliskDeathStreams(new BashelliskTransportPort(this)); }
        private bool TryBeginBashelliskDeathView(int id, AIActor actor)
        { return BashelliskDeathTransport.TryBeginBashelliskDeathView(new BashelliskTransportPort(this), id, actor); }
        // End W13-08 transport bindings.
    }
}
