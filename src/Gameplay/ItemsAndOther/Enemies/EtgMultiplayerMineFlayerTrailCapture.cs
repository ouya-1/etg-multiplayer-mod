using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;

namespace EtgMultiplayer
{
    internal static class MineFlayerTrailCaptureLoop
    {
        // The sender and the capture map share the same private plugin record.
        internal abstract class Capture
        {
            public uint id, sequence;
            public int owner, floor;
            public ushort template;
            public NetworkProjectile state;
            public Projectile projectile;
            public AIActor actor;
            public MineFlayerTrailSampler sampler;
            public MineFlayerTrailSampler.Snapshot frame;
            public bool ended;
            public float sampledAt;
        }

        internal interface IPort<T>
        {
            bool CanCapture { get; }
            bool HasLiveBosses { get; }
            int Floor { get; }
            object Generation { get; set; }
            Coroutine Routine { get; set; }
            EtgMultiplayerProjectilesState Projectiles { get; }
            List<uint> Removed { get; }
            bool OwnerChanged(T capture);
            AIActor FindActor(int id);
            T NewCapture();
            MineFlayerTrailResources Resources(int id, AIActor actor);
            void Publish(T capture);
            void Failed(object error);
            void Stop(Coroutine routine);
            void ClearScratch();
        }

        internal static IEnumerator Observe<T, TPort>(TPort port, Dictionary<uint, T> captures,
            object generation, float interval) where T : Capture where TPort : struct, IPort<T>
        {
            var endOfFrame = new WaitForEndOfFrame();
            float sampleAt = 0f;
            try
            {
                while (object.ReferenceEquals(generation, port.Generation))
                {
                    // Native CustomTrailRenderer updates after rigidbody movement.
                    yield return endOfFrame;
                    if (!object.ReferenceEquals(generation, port.Generation)) yield break;
                    if (!port.CanCapture)
                    {
                        foreach (var capture in captures.Values) End(port, capture);
                        yield break;
                    }
                    float now = Time.unscaledTime;
                    if (float.IsNaN(now) || float.IsInfinity(now) || now < sampleAt) continue;
                    sampleAt = now + interval;
                    Sample(port, captures);
                    if (!port.HasLiveBosses && captures.Count == 0) yield break;
                }
            }
            finally
            {
                if (object.ReferenceEquals(generation, port.Generation)) port.Routine = null;
            }
        }

        private static bool Live(uint id, NetworkProjectile state, Dictionary<Projectile, uint> ids)
        {
            uint mapped;
            return id != 0 && state != null && state.id == id && state.kind == 0
                && state.module == 0 && state.variant == 0 && state.projectile != null
                && state.projectile.gameObject.activeInHierarchy
                && state.projectile.specRigidbody != null && state.projectile.specRigidbody.enabled
                && ids.TryGetValue(state.projectile, out mapped) && mapped == id;
        }

        private static void Sample<T, TPort>(TPort port, Dictionary<uint, T> captures)
            where T : Capture where TPort : struct, IPort<T>
        {
            var projectiles = port.Projectiles;
            var removed = port.Removed;
            removed.Clear();
            foreach (var pair in captures)
            {
                T capture = pair.Value;
                NetworkProjectile state;
                if (!projectiles.hostProjectiles.TryGetValue(pair.Key, out state))
                {
                    End(port, capture);
                    removed.Add(pair.Key);
                }
                else if (!capture.ended && (capture.floor != port.Floor
                    || !Live(pair.Key, state, projectiles.hostProjectileIds)
                    || !object.ReferenceEquals(capture.state, state)
                    || !object.ReferenceEquals(capture.projectile, state.projectile)
                    || capture.owner != state.owner || capture.template != state.template
                    || port.OwnerChanged(capture)))
                    End(port, capture);
            }
            foreach (uint id in removed) captures.Remove(id);

            foreach (var pair in projectiles.hostProjectiles)
            {
                T capture;
                if (!captures.TryGetValue(pair.Key, out capture))
                {
                    NetworkProjectile state = pair.Value;
                    if (!Live(pair.Key, state, projectiles.hostProjectileIds)
                        || state.owner < 0 || state.owner > ushort.MaxValue) continue;
                    AIActor actor = port.FindActor(state.owner);
                    if (actor == null || actor.EnemyGuid != MineFlayerTrailResources.Guid
                        || actor.CompanionOwner != null || actor.IsGone
                        || (actor.healthHaver != null && actor.healthHaver.IsDead)) continue;
                    AIBulletBank bank = actor.bulletBank;
                    if (bank == null || bank.Bullets == null || state.template >= bank.Bullets.Count
                        || bank.Bullets[state.template] == null
                        || bank.Bullets[state.template].Name != "bounce") continue;
                    if (captures.Count >= 256)
                    {
                        port.Failed("Mine Flayer trail capture capacity");
                        continue;
                    }
                    capture = port.NewCapture();
                    capture.id = pair.Key;
                    capture.owner = state.owner;
                    capture.template = state.template;
                    capture.floor = port.Floor;
                    capture.state = state;
                    capture.projectile = state.projectile;
                    capture.actor = actor;
                    captures.Add(pair.Key, capture);
                }
                if (capture.ended) continue;
                try
                {
                    if (capture.sampler == null)
                    {
                        var resources = port.Resources(capture.owner, capture.actor);
                        capture.sampler = new MineFlayerTrailSampler(resources, capture.projectile);
                    }
                    capture.sampler.Sample();
                    capture.frame = capture.sampler.Current;
                    NextSequence(capture);
                    capture.sampledAt = Time.unscaledTime;
                    port.Publish(capture);
                }
                catch (Exception error)
                {
                    End(port, capture);
                    port.Failed(error);
                }
            }
        }

        private static void NextSequence(Capture capture)
        {
            capture.sequence = unchecked(capture.sequence + 1);
            if (capture.sequence == 0) capture.sequence = 1;
        }

        private static void End<T, TPort>(TPort port, T capture, bool publish = true)
            where T : Capture where TPort : struct, IPort<T>
        {
            if (capture.ended) return;
            capture.ended = true;
            NextSequence(capture);
            capture.frame = null;
            capture.sampler = null;
            capture.state = null;
            capture.projectile = null;
            capture.actor = null;
            capture.sampledAt = Time.unscaledTime;
            if (publish) port.Publish(capture);
        }

        internal static void Remove<T, TPort>(TPort port, Dictionary<uint, T> captures, uint id)
            where T : Capture where TPort : struct, IPort<T>
        {
            T capture;
            if (!captures.TryGetValue(id, out capture)) return;
            End(port, capture);
            captures.Remove(id);
        }

        internal static void Clear<T, TPort>(TPort port, Dictionary<uint, T> captures)
            where T : Capture where TPort : struct, IPort<T>
        {
            Coroutine routine = port.Routine;
            port.Generation = new object();
            port.Routine = null;
            if (routine != null) port.Stop(routine);
            foreach (var capture in captures.Values) End(port, capture, false);
            captures.Clear();
            port.ClearScratch();
        }
    }
}
