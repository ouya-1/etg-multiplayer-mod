using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BashelliskDeathStream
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
        }
        private readonly Dictionary<ushort, BashelliskDeathStream> bashelliskDeathStreams =
            new Dictionary<ushort, BashelliskDeathStream>();

        private void PublishBashelliskCapture(BashelliskDeathCapture capture)
        {
            if (IsClient || !hosting || !sessionStarted || !BashelliskCaptureCurrent(capture)
                || capture.frame == null) return;
            byte[][] packets = BashelliskDeathWire.Encode(capture.frame, ProtocolRevision);
            if (packets == null) throw new InvalidOperationException("Bashellisk death frame rejected");
            foreach (byte[] packet in packets) BroadcastWorldPacket(packet);
        }

        private void HandleBashelliskDeath(byte[] packet)
        {
            if (!IsClient || !sessionStarted || !BashelliskDeathWire.Valid(packet, ProtocolRevision)) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null) return;
            ushort id = BitConverter.ToUInt16(packet, 12);
            BashelliskDeathStream stream;
            if (!bashelliskDeathStreams.TryGetValue(id, out stream))
            {
                if (bashelliskDeathStreams.Count >= 32) return;
                stream = new BashelliskDeathStream { assembler = new BashelliskDeathWire.Assembler(id),
                    expiresAt = Time.unscaledTime + 8f };
                bashelliskDeathStreams.Add(id, stream);
            }
            if (stream.closed) return;
            if (Time.unscaledTime >= stream.expiresAt)
            {
                stream.closed = true; stream.frame = null; stream.assembler = null; return;
            }
            BashelliskDeathWire.Frame frame = stream.assembler.Accept(packet, ProtocolRevision);
            if (frame == null) return;
            stream.frame = frame;
            if (frame.Ended) { stream.closed = true; stream.assembler = null; }
        }

        private void TickBashelliskDeathStreams()
        {
            foreach (BashelliskDeathStream stream in bashelliskDeathStreams.Values)
            {
                GameManager gm = GameManager.Instance;
                bool leave = stream.terminalReceived && (gm == null || gm.IsLoadingLevel
                    || gm.Dungeon != stream.dungeon || gm.PrimaryPlayer == null
                    || gm.PrimaryPlayer.CurrentRoom != stream.room);
                if (!IsClient || !sessionStarted || leave || Time.unscaledTime >= stream.expiresAt)
                {
                    stream.closed = true; stream.frame = null; stream.assembler = null;
                    DisposeBashelliskView(stream);
                }
                else if (stream.view != null && stream.frame != null)
                {
                    try
                    {
                        stream.view.Apply(stream.frame);
                        if (stream.frame.Ended) DisposeBashelliskView(stream);
                    }
                    catch (Exception error)
                    {
                        stream.closed = true; stream.frame = null; stream.assembler = null;
                        DisposeBashelliskView(stream);
                        LogBoth("Bashellisk death draw failed: " + error);
                    }
                }
            }
        }

        private void ClearBashelliskDeathStreams()
        {
            // Keep closed owner slots until the world reset, so late frames cannot reopen them.
            foreach (BashelliskDeathStream stream in bashelliskDeathStreams.Values) DisposeBashelliskView(stream);
            bashelliskDeathStreams.Clear();
        }

        private static void DisposeBashelliskView(BashelliskDeathStream stream)
        {
            if (stream.view != null) { stream.view.Dispose(); stream.view = null; }
            if (stream.resources != null) { stream.resources.Dispose(); stream.resources = null; }
        }

        private bool TryBeginBashelliskDeathView(int id, AIActor actor)
        {
            if (!IsClient || !sessionStarted || id < 0 || id > ushort.MaxValue || actor == null
                || actor.GetComponent<BashelliskHeadController>() == null) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor)) return false;
            // Replicas have no native ParentRoom registration. Bind the terminal
            // to its authoritative position before the gameplay state is removed.
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(state.net.x), Mathf.FloorToInt(state.net.y));
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell)) return false;
            Dungeonator.RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (room == null) return false;
            BashelliskDeathStream stream;
            if (!bashelliskDeathStreams.TryGetValue((ushort)id, out stream))
            {
                if (bashelliskDeathStreams.Count >= 32) return false;
                stream = new BashelliskDeathStream { assembler = new BashelliskDeathWire.Assembler((ushort)id),
                    expiresAt = Time.unscaledTime + 8f };
                bashelliskDeathStreams.Add((ushort)id, stream);
            }
            if (stream.terminalReceived) return true;
            try
            {
                // The gameplay terminal supplies provenance. Early B9 packets alone
                // cannot hide a live replica or authorize resources for an arbitrary owner.
                var prefab = ResolveEnemyResourcePrefab(actor.EnemyGuid);
                if (!stream.closed && Time.unscaledTime < stream.expiresAt)
                {
                    stream.resources = new BashelliskDeathResources(prefab);
                    stream.view = new BashelliskDeathVisual((ushort)id, stream.resources);
                }
                stream.room = room; stream.dungeon = gm.Dungeon;
                stream.terminalReceived = true;
                foreach (SpeculativeRigidbody body in actor.GetComponentsInChildren<SpeculativeRigidbody>(true))
                {
                    body.Velocity = Vector2.zero; body.CollideWithOthers = false;
                    body.CollideWithTileMap = false; body.enabled = false;
                }
                foreach (Renderer renderer in actor.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                UnityEngine.Object.Destroy(actor.gameObject);
                return true;
            }
            catch (Exception error)
            {
                stream.closed = true; stream.frame = null; stream.assembler = null;
                DisposeBashelliskView(stream);
                LogBoth("Bashellisk death admission failed: " + error);
                return false;
            }
        }
    }
}
