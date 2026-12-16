using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class MineFlayerTrailOwner
        {
            public AIActor actor;
            public MineFlayerTrailResources resources;
        }

        private sealed class MineFlayerTrailCapture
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

        private readonly Dictionary<int, MineFlayerTrailOwner> mineFlayerTrailOwners =
            new Dictionary<int, MineFlayerTrailOwner>();
        private readonly Dictionary<uint, MineFlayerTrailCapture> mineFlayerTrailCaptures =
            new Dictionary<uint, MineFlayerTrailCapture>();
        private readonly List<uint> mineFlayerTrailRemoved = new List<uint>();
        private object mineFlayerTrailGeneration = new object();
        private Coroutine mineFlayerTrailRoutine;
        private int mineFlayerTrailErrors;

        private bool CanCaptureMineFlayerTrails()
        {
            return !IsClient && hosting && sessionStarted && CanCreateEnemyDummies();
        }

        private void TickMineFlayerTrailCaptures()
        {
            if (!HasLiveBosses || mineFlayerTrailRoutine != null || !CanCaptureMineFlayerTrails()) return;
            mineFlayerTrailRoutine = StartCoroutine(ObserveMineFlayerTrails(mineFlayerTrailGeneration));
        }

        private IEnumerator ObserveMineFlayerTrails(object generation)
        {
            var endOfFrame = new WaitForEndOfFrame();
            float sampleAt = 0f;
            try
            {
                while (object.ReferenceEquals(generation, mineFlayerTrailGeneration))
                {
                    // Native CustomTrailRenderer updates after rigidbody movement.
                    yield return endOfFrame;
                    if (!object.ReferenceEquals(generation, mineFlayerTrailGeneration)) yield break;
                    if (!CanCaptureMineFlayerTrails())
                    {
                        foreach (var capture in mineFlayerTrailCaptures.Values)
                            EndMineFlayerTrailCapture(capture);
                        yield break;
                    }
                    float now = Time.unscaledTime;
                    if (float.IsNaN(now) || float.IsInfinity(now) || now < sampleAt) continue;
                    sampleAt = now + ProjectileSnapshotInterval;
                    SampleMineFlayerTrailCaptures();
                    if (!HasLiveBosses && mineFlayerTrailCaptures.Count == 0) yield break;
                }
            }
            finally
            {
                if (object.ReferenceEquals(generation, mineFlayerTrailGeneration))
                    mineFlayerTrailRoutine = null;
            }
        }

        private bool LiveMineFlayerTrailProjectile(uint id, NetworkProjectile state)
        {
            uint mapped;
            return id != 0 && state != null && state.id == id && state.kind == 0
                && state.module == 0 && state.variant == 0 && state.projectile != null
                && state.projectile.gameObject.activeInHierarchy
                && state.projectile.specRigidbody != null && state.projectile.specRigidbody.enabled
                && projectilesState.hostProjectileIds.TryGetValue(state.projectile, out mapped) && mapped == id;
        }

        private void SampleMineFlayerTrailCaptures()
        {
            mineFlayerTrailRemoved.Clear();
            foreach (var pair in mineFlayerTrailCaptures)
            {
                MineFlayerTrailCapture capture = pair.Value;
                NetworkProjectile state;
                EnemyState owner;
                if (!projectilesState.hostProjectiles.TryGetValue(pair.Key, out state))
                {
                    EndMineFlayerTrailCapture(capture);
                    mineFlayerTrailRemoved.Add(pair.Key);
                }
                else if (!capture.ended && (capture.floor != hostFloorCounter
                    || !LiveMineFlayerTrailProjectile(pair.Key, state)
                    || !object.ReferenceEquals(capture.state, state)
                    || !object.ReferenceEquals(capture.projectile, state.projectile)
                    || capture.owner != state.owner
                    || capture.template != state.template
                    || (enemyStates.TryGetValue(capture.owner, out owner)
                        && (owner == null || owner.floor != capture.floor
                            || !object.ReferenceEquals(owner.actor, capture.actor)))))
                    EndMineFlayerTrailCapture(capture);
            }
            foreach (uint id in mineFlayerTrailRemoved) mineFlayerTrailCaptures.Remove(id);

            foreach (var pair in projectilesState.hostProjectiles)
            {
                MineFlayerTrailCapture capture;
                if (!mineFlayerTrailCaptures.TryGetValue(pair.Key, out capture))
                {
                    NetworkProjectile state = pair.Value;
                    EnemyState owner;
                    if (!LiveMineFlayerTrailProjectile(pair.Key, state)
                        || state.owner < 0 || state.owner > ushort.MaxValue
                        || !enemyStates.TryGetValue(state.owner, out owner) || owner == null
                        || owner.floor != hostFloorCounter || IsEnemyTombstoned(state.owner)
                        || owner.actor == null || owner.actor.EnemyGuid != MineFlayerTrailResources.Guid
                        || owner.actor.CompanionOwner != null || owner.actor.IsGone
                        || (owner.actor.healthHaver != null && owner.actor.healthHaver.IsDead)) continue;
                    AIBulletBank bank = owner.actor.bulletBank;
                    if (bank == null || bank.Bullets == null || state.template >= bank.Bullets.Count
                        || bank.Bullets[state.template] == null
                        || bank.Bullets[state.template].Name != "bounce") continue;
                    if (mineFlayerTrailCaptures.Count >= 256)
                    {
                        MineFlayerTrailCaptureFailed("Mine Flayer trail capture capacity");
                        continue;
                    }
                    capture = new MineFlayerTrailCapture {
                        id = pair.Key, owner = state.owner, template = state.template, floor = hostFloorCounter,
                        state = state, projectile = state.projectile, actor = owner.actor
                    };
                    mineFlayerTrailCaptures.Add(pair.Key, capture);
                }
                if (capture.ended) continue;
                try
                {
                    if (capture.sampler == null)
                    {
                        MineFlayerTrailOwner resource;
                        if (!mineFlayerTrailOwners.TryGetValue(capture.owner, out resource)
                            || !object.ReferenceEquals(resource.actor, capture.actor))
                        {
                            if (!mineFlayerTrailOwners.ContainsKey(capture.owner) && mineFlayerTrailOwners.Count >= 32)
                                throw new InvalidOperationException("Mine Flayer trail owner capacity");
                            resource = new MineFlayerTrailOwner { actor = capture.actor };
                            mineFlayerTrailOwners[capture.owner] = resource;
                            resource.resources = new MineFlayerTrailResources(capture.actor);
                        }
                        if (resource.resources == null)
                            throw new InvalidOperationException("Mine Flayer trail resource unavailable");
                        capture.sampler = new MineFlayerTrailSampler(resource.resources, capture.projectile);
                    }
                    capture.sampler.Sample();
                    capture.frame = capture.sampler.Current;
                    NextMineFlayerTrailSequence(capture);
                    capture.sampledAt = Time.unscaledTime;
                    PublishMineFlayerTrailCapture(capture);
                }
                catch (Exception error)
                {
                    EndMineFlayerTrailCapture(capture);
                    MineFlayerTrailCaptureFailed(error);
                }
            }
        }

        private void MineFlayerTrailCaptureFailed(object error)
        {
            if (++mineFlayerTrailErrors <= 8)
                try { LogBoth("Mine Flayer trail observation failed: " + error); } catch { }
        }

        private static void NextMineFlayerTrailSequence(MineFlayerTrailCapture capture)
        {
            capture.sequence = unchecked(capture.sequence + 1);
            if (capture.sequence == 0) capture.sequence = 1;
        }

        private void EndMineFlayerTrailCapture(MineFlayerTrailCapture capture, bool publish = true)
        {
            if (capture.ended) return;
            capture.ended = true;
            NextMineFlayerTrailSequence(capture);
            capture.frame = null;
            capture.sampler = null;
            capture.state = null;
            capture.projectile = null;
            capture.actor = null;
            capture.sampledAt = Time.unscaledTime;
            if (publish) PublishMineFlayerTrailCapture(capture);
        }

        private void RemoveMineFlayerTrailCapture(uint id)
        {
            MineFlayerTrailCapture capture;
            if (!mineFlayerTrailCaptures.TryGetValue(id, out capture)) return;
            EndMineFlayerTrailCapture(capture);
            mineFlayerTrailCaptures.Remove(id);
        }

        private void ClearMineFlayerTrailCaptures()
        {
            Coroutine routine = mineFlayerTrailRoutine;
            mineFlayerTrailGeneration = new object();
            mineFlayerTrailRoutine = null;
            if (routine != null) StopCoroutine(routine);
            foreach (var capture in mineFlayerTrailCaptures.Values) EndMineFlayerTrailCapture(capture, false);
            mineFlayerTrailCaptures.Clear();
            mineFlayerTrailOwners.Clear();
            mineFlayerTrailRemoved.Clear();
            mineFlayerTrailErrors = 0;
        }
    }
}
