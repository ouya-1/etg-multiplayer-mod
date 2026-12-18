using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class MineFlayerTrailTransport
    {
        internal sealed class Stream
        {
            internal object Replica;
            internal Projectile Projectile;
            internal MineFlayerTrailVisual View;
            internal uint Drawn;
        }

        internal sealed class State
        {
            internal readonly MineFlayerTrailReplay Replay = new MineFlayerTrailReplay();
            internal readonly Dictionary<uint, Stream> Streams = new Dictionary<uint, Stream>();
            internal readonly List<uint> Removals = new List<uint>();
            internal MineFlayerTrailResources Resource;
            internal int Errors;
        }

        internal static bool Publish<T>(Dictionary<uint, T> pending, uint id, T capture)
        {
            if (!pending.ContainsKey(id) && pending.Count >= 256) return false;
            // Ended captures release native references but survive map removal here.
            pending[id] = capture;
            return true;
        }

        // Only called after the common host/session/floor envelope gate.
        internal static void Receive(State client, EtgMultiplayerPlugin.MineFlayerTrailPort port, byte revision, byte[] data)
        {
            MineFlayerTrailWire.Header header;
            if (!MineFlayerTrailWire.TryHeader(data, revision, out header)) return;
            if (port.IsRemoved(header.ProjectileId))
            {
                Retire(client, header.ProjectileId);
                return;
            }
            MineFlayerTrailWire.Frame complete;
            if (!client.Replay.Receive(data, revision, Time.unscaledTime, out complete)) return;
            if (complete.Ended) { DisposeStream(client, complete.ProjectileId); return; }
            if (!client.Streams.ContainsKey(complete.ProjectileId))
            {
                if (client.Streams.Count >= 256)
                {
                    client.Replay.Retire(complete.ProjectileId);
                    Failed(client, port, "Mine Flayer trail view capacity");
                    return;
                }
                client.Streams.Add(complete.ProjectileId, new Stream());
            }
        }

        internal static void Tick(State client, EtgMultiplayerPlugin.MineFlayerTrailPort port)
        {
            float now = Time.unscaledTime;
            if (!MineFlayerTrailWire.Finite(now) || now < 0) return;
            client.Replay.Expire(now);
            bool ready = port.Ready;
            client.Removals.Clear();
            foreach (var pair in client.Streams)
            {
                uint id = pair.Key;
                Stream stream = pair.Value;
                MineFlayerTrailWire.Frame frame;
                float received;
                if (port.IsRemoved(id))
                {
                    client.Replay.Retire(id);
                    client.Removals.Add(id);
                    continue;
                }
                if (!client.Replay.TryGet(id, out frame, out received))
                {
                    Hide(stream);
                    if (stream.Replica == null) client.Removals.Add(id);
                    continue;
                }
                if (!ready)
                {
                    Hide(stream);
                    continue;
                }
                var replica = new EtgMultiplayerPlugin.MineFlayerTrailPort.Replica();
                if (!replica.Find(port, id))
                {
                    // A complete visual may precede the projectile descriptor.
                    // Once bound, losing that exact replica is terminal.
                    if (stream.Replica != null)
                    {
                        client.Replay.Retire(id);
                        client.Removals.Add(id);
                    }
                    continue;
                }
                if (!replica.Matches(id, frame)
                    || replica.Projectile == null || !replica.Projectile.gameObject.activeInHierarchy
                    || (stream.Replica != null && (!object.ReferenceEquals(stream.Replica, replica.Identity)
                        || !object.ReferenceEquals(stream.Projectile, replica.Projectile))))
                {
                    client.Replay.Retire(id);
                    client.Removals.Add(id);
                    continue;
                }
                try
                {
                    if (stream.Replica == null)
                    {
                        string guid = port.ResourceGuid(replica.Owner);
                        if (string.IsNullOrEmpty(guid)) continue;
                        if (guid != MineFlayerTrailResources.Guid)
                            throw new InvalidOperationException("Mine Flayer trail owner identity mismatch");
                        AIActor template = port.EnemyTemplate(replica.Owner);
                        if (template == null) continue;
                        if (client.Resource == null)
                            client.Resource = new MineFlayerTrailResources(template);
                        AIBulletBank bank = template.bulletBank;
                        if (bank == null || bank.Bullets == null || replica.Template >= bank.Bullets.Count
                            || bank.Bullets[replica.Template] == null || bank.Bullets[replica.Template].Name != "bounce"
                            || bank.Bullets[replica.Template].BulletObject == null
                            || bank.Bullets[replica.Template].BulletObject.GetComponent<Projectile>()
                                != client.Resource.Template)
                            throw new InvalidOperationException("Mine Flayer trail projectile template mismatch");
                        stream.Replica = replica.Identity;
                        stream.Projectile = replica.Projectile;
                    }
                    if (stream.Drawn == frame.Sequence) continue;
                    if (stream.View == null) stream.View = new MineFlayerTrailVisual(client.Resource);
                    if (!stream.View.Apply(frame.Mesh))
                        throw new InvalidOperationException("Mine Flayer trail view rejected complete frame");
                    stream.Drawn = frame.Sequence;
                }
                catch (Exception error)
                {
                    client.Replay.Retire(id);
                    client.Removals.Add(id);
                    Failed(client, port, error);
                }
            }
            foreach (uint id in client.Removals) DisposeStream(client, id);
        }

        private static void Failed(State client, EtgMultiplayerPlugin.MineFlayerTrailPort port, object error)
        {
            if (++client.Errors <= 8)
                try { port.Log("Mine Flayer trail replay failed: " + error); } catch { }
        }

        private static void DisposeStream(State client, uint id)
        {
            Stream stream;
            if (!client.Streams.TryGetValue(id, out stream)) return;
            Hide(stream);
            client.Streams.Remove(id);
        }

        private static void Hide(Stream stream)
        {
            if (stream.View != null) stream.View.Dispose();
            stream.View = null;
            stream.Drawn = 0;
        }

        internal static void Retire(State client, uint id)
        {
            // The existing projectile tombstone also rejects packets if the
            // bounded replay ordering table is already full.
            if (client.Replay.Contains(id)) client.Replay.Retire(id);
            DisposeStream(client, id);
        }

        internal static void Clear(State client)
        {
            foreach (Stream stream in client.Streams.Values)
                if (stream.View != null) stream.View.Dispose();
            client.Streams.Clear();
            client.Replay.Clear();
            client.Removals.Clear();
            client.Resource = null;
            client.Errors = 0;
        }
    }
}
