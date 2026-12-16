using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class MineFlayerTrailStream
        {
            public NetworkProjectile State;
            public Projectile Projectile;
            public MineFlayerTrailVisual View;
            public uint Drawn;
        }

        private readonly MineFlayerTrailReplay mineFlayerTrailReplay = new MineFlayerTrailReplay();
        private readonly Dictionary<uint, MineFlayerTrailStream> mineFlayerTrailStreams =
            new Dictionary<uint, MineFlayerTrailStream>();
        private readonly List<uint> mineFlayerTrailStreamRemovals = new List<uint>();
        private MineFlayerTrailResources mineFlayerTrailClientResource;
        private int mineFlayerTrailStreamErrors;

        private void PublishMineFlayerTrailCapture(MineFlayerTrailCapture capture)
        {
            if (IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter
                || !MineFlayerTrailHostScope()) return;
            if (!mineFlayerTrailPending.ContainsKey(capture.id) && mineFlayerTrailPending.Count >= 256)
            { MineFlayerTrailCaptureFailed("Mine Flayer trail pending capacity"); return; }
            // Ended captures release native references but survive map removal here.
            mineFlayerTrailPending[capture.id] = capture;
        }

        // Only called after the common host/session/floor envelope gate.
        private void HandleMineFlayerTrail(byte[] data)
        {
            if (!IsClient || !sessionStarted || !CanCreateEnemyDummies()) return;
            MineFlayerTrailWire.Header header;
            if (!MineFlayerTrailWire.TryHeader(data, ProtocolRevision, out header)) return;
            if (projectilesState.removedProjectileIds.Contains(header.ProjectileId))
            {
                RetireMineFlayerTrail(header.ProjectileId);
                return;
            }
            MineFlayerTrailWire.Frame complete;
            if (!mineFlayerTrailReplay.Receive(data, ProtocolRevision, Time.unscaledTime, out complete)) return;
            if (complete.Ended) { DisposeMineFlayerTrailStream(complete.ProjectileId); return; }
            if (!mineFlayerTrailStreams.ContainsKey(complete.ProjectileId))
            {
                if (mineFlayerTrailStreams.Count >= 256)
                {
                    mineFlayerTrailReplay.Retire(complete.ProjectileId);
                    MineFlayerTrailStreamFailed("Mine Flayer trail view capacity");
                    return;
                }
                mineFlayerTrailStreams.Add(complete.ProjectileId, new MineFlayerTrailStream());
            }
        }

        private void TickMineFlayerTrailStreams()
        {
            if (!IsClient || !sessionStarted)
            {
                ClearMineFlayerTrailStreams();
                return;
            }
            float now = Time.unscaledTime;
            if (!MineFlayerTrailWire.Finite(now) || now < 0) return;
            mineFlayerTrailReplay.Expire(now);
            bool ready = CanCreateEnemyDummies();
            mineFlayerTrailStreamRemovals.Clear();
            foreach (var pair in mineFlayerTrailStreams)
            {
                uint id = pair.Key;
                MineFlayerTrailStream stream = pair.Value;
                MineFlayerTrailWire.Frame frame;
                float received;
                if (projectilesState.removedProjectileIds.Contains(id))
                {
                    mineFlayerTrailReplay.Retire(id);
                    mineFlayerTrailStreamRemovals.Add(id);
                    continue;
                }
                if (!mineFlayerTrailReplay.TryGet(id, out frame, out received))
                {
                    HideMineFlayerTrailStream(stream);
                    if (stream.State == null) mineFlayerTrailStreamRemovals.Add(id);
                    continue;
                }
                if (!ready)
                {
                    HideMineFlayerTrailStream(stream);
                    continue;
                }
                NetworkProjectile state;
                if (!projectilesState.remoteProjectiles.TryGetValue(id, out state))
                {
                    // A complete visual may precede the projectile descriptor.
                    // Once bound, losing that exact replica is terminal.
                    if (stream.State != null)
                    {
                        mineFlayerTrailReplay.Retire(id);
                        mineFlayerTrailStreamRemovals.Add(id);
                    }
                    continue;
                }
                if (state == null || state.id != id || state.kind != 0 || state.module != 0 || state.variant != 0
                    || state.owner != frame.Owner || state.template != frame.Template
                    || state.projectile == null || !state.projectile.gameObject.activeInHierarchy
                    || (stream.State != null && (!object.ReferenceEquals(stream.State, state)
                        || !object.ReferenceEquals(stream.Projectile, state.projectile))))
                {
                    mineFlayerTrailReplay.Retire(id);
                    mineFlayerTrailStreamRemovals.Add(id);
                    continue;
                }
                try
                {
                    if (stream.State == null)
                    {
                        string guid = ResourceGuidFor(state.owner);
                        if (string.IsNullOrEmpty(guid)) continue;
                        if (guid != MineFlayerTrailResources.Guid)
                            throw new InvalidOperationException("Mine Flayer trail owner identity mismatch");
                        AIActor template = ResolveEnemyTemplate(state.owner);
                        if (template == null) continue;
                        if (mineFlayerTrailClientResource == null)
                            mineFlayerTrailClientResource = new MineFlayerTrailResources(template);
                        AIBulletBank bank = template.bulletBank;
                        if (bank == null || bank.Bullets == null || state.template >= bank.Bullets.Count
                            || bank.Bullets[state.template] == null || bank.Bullets[state.template].Name != "bounce"
                            || bank.Bullets[state.template].BulletObject == null
                            || bank.Bullets[state.template].BulletObject.GetComponent<Projectile>()
                                != mineFlayerTrailClientResource.Template)
                            throw new InvalidOperationException("Mine Flayer trail projectile template mismatch");
                        stream.State = state;
                        stream.Projectile = state.projectile;
                    }
                    if (stream.Drawn == frame.Sequence) continue;
                    if (stream.View == null) stream.View = new MineFlayerTrailVisual(mineFlayerTrailClientResource);
                    if (!stream.View.Apply(frame.Mesh))
                        throw new InvalidOperationException("Mine Flayer trail view rejected complete frame");
                    stream.Drawn = frame.Sequence;
                }
                catch (Exception error)
                {
                    mineFlayerTrailReplay.Retire(id);
                    mineFlayerTrailStreamRemovals.Add(id);
                    MineFlayerTrailStreamFailed(error);
                }
            }
            foreach (uint id in mineFlayerTrailStreamRemovals) DisposeMineFlayerTrailStream(id);
        }

        private void MineFlayerTrailStreamFailed(object error)
        {
            if (++mineFlayerTrailStreamErrors <= 8)
                try { LogBoth("Mine Flayer trail replay failed: " + error); } catch { }
        }

        private void DisposeMineFlayerTrailStream(uint id)
        {
            MineFlayerTrailStream stream;
            if (!mineFlayerTrailStreams.TryGetValue(id, out stream)) return;
            HideMineFlayerTrailStream(stream);
            mineFlayerTrailStreams.Remove(id);
        }

        private static void HideMineFlayerTrailStream(MineFlayerTrailStream stream)
        {
            if (stream.View != null) stream.View.Dispose();
            stream.View = null;
            stream.Drawn = 0;
        }

        private void RetireMineFlayerTrail(uint id)
        {
            // The existing projectile tombstone also rejects packets if the
            // bounded replay ordering table is already full.
            if (mineFlayerTrailReplay.Contains(id)) mineFlayerTrailReplay.Retire(id);
            DisposeMineFlayerTrailStream(id);
        }

        private void ClearMineFlayerTrailStreams()
        {
            foreach (MineFlayerTrailStream stream in mineFlayerTrailStreams.Values)
                if (stream.View != null) stream.View.Dispose();
            mineFlayerTrailStreams.Clear();
            mineFlayerTrailReplay.Clear();
            mineFlayerTrailStreamRemovals.Clear();
            mineFlayerTrailClientResource = null;
            mineFlayerTrailStreamErrors = 0;
        }
    }
}
