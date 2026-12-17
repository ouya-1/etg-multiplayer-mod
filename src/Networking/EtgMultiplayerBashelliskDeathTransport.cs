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

        private sealed class BashelliskDeathTransportState
        {
            public int bashelliskDeathPackets, bashelliskDeathInvalid, bashelliskDeathFrames;
        }

        private readonly BashelliskDeathTransportState bashelliskDeathTransportState = new BashelliskDeathTransportState();
        private void HandleBashelliskDeath(byte[] packet)
        {
            // #347: dstrm/dack are the GENERIC death stream counters, not B9. Until this counter
            // existed a window with zero client views could not be attributed to transport,
            // assembly or admission at all.
            bashelliskDeathTransportState.bashelliskDeathPackets++;
            if (!IsClient || !sessionStarted || !BashelliskDeathWire.Valid(packet, ProtocolRevision))
            {
                if (++bashelliskDeathTransportState.bashelliskDeathInvalid <= 4)
                    LogBoth("Bashellisk death packet refused [" + BashelliskDeathWire.LastRejection + "]");
                return;
            }
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null) return;
            ushort id = BitConverter.ToUInt16(packet, 12);
            BashelliskDeathStream stream;
            if (!bashelliskDeathStreams.TryGetValue(id, out stream))
            {
                if (bashelliskDeathStreams.Count >= 32) return;
                stream = new BashelliskDeathStream { assembler = new BashelliskDeathWire.Assembler(id),
                    expiresAt = BraveTime.ScaledTimeSinceStartup + 8f };
                bashelliskDeathStreams.Add(id, stream);
            }
            if (stream.closed) return;
            if (BraveTime.ScaledTimeSinceStartup >= stream.expiresAt)
            {
                stream.closed = true; stream.frame = null; stream.assembler = null; return;
            }
            BashelliskDeathWire.Frame frame = stream.assembler.Accept(packet, ProtocolRevision);
            if (frame == null) return;
            stream.frame = frame;
            bashelliskDeathTransportState.bashelliskDeathFrames++;
            if (bashelliskDeathTransportState.bashelliskDeathFrames <= 4)
                LogBoth("Bashellisk death frame assembled id=" + id + " seq=" + frame.Sequence
                    + " parts=" + frame.Parts.Length + " ended=" + frame.Ended);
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
                if (!IsClient || !sessionStarted || leave || BraveTime.ScaledTimeSinceStartup >= stream.expiresAt)
                {
                    if (stream.view != null || stream.resources != null)
                        LogBoth("Bashellisk death view dropped leave=" + leave + " expired="
                            + (BraveTime.ScaledTimeSinceStartup >= stream.expiresAt) + " terminal=" + stream.terminalReceived);
                    stream.closed = true; stream.frame = null; stream.assembler = null;
                    DisposeBashelliskView(stream);
                }
                else if (stream.view != null && stream.frame != null)
                {
                    bool applied;
                    try
                    {
                        applied = stream.view.Apply(stream.frame, assembled: true);
                        if (stream.frame.Ended) DisposeBashelliskView(stream);
                    }
                    catch (Exception error)
                    {
                        stream.closed = true; stream.frame = null; stream.assembler = null;
                        DisposeBashelliskView(stream);
                        LogBoth("Bashellisk death draw failed: " + error);
                        continue;
                    }
                    if (applied && stream.applies < 3)
                    {
                        stream.applies++;
                        LogBoth("Bashellisk death view apply parts=" + stream.frame.Parts.Length
                            + " seq=" + stream.frame.Sequence + " closed=" + stream.closed);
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

        private bool BashelliskViewRefused(int id, string reason)
        {
            LogBoth("Bashellisk death view refused id=" + id + " reason=" + reason
                + " streams=" + bashelliskDeathStreams.Count);
            return false;
        }

        private bool TryBeginBashelliskDeathView(int id, AIActor actor)
        {
            // #347: these gates used to be silent, so a window with no client view could not be
            // attributed to admission, transport or drawing. Keep the exact refusal reason.
            if (!IsClient || !sessionStarted || id < 0 || id > ushort.MaxValue) return false;
            if (actor == null) return false; // unrelated terminal: not a Bashellisk candidate at all
            if (actor.GetComponent<BashelliskHeadController>() == null)
            {
                // Body pickups are separate AIActor owners and legitimately have no head
                // controller (native85n: id=66..69 were pickups, NOT the head id=25). Log only
                // Bashellisk-family owners; an unrelated enemy's terminal is not a refusal.
                if (bashelliskDeathStreams.ContainsKey((ushort)id))
                    LogBoth("Bashellisk death view skipped id=" + id + " object=" + actor.name
                        + " guid=" + actor.EnemyGuid + " reason=no-head-controller");
                return false;
            }
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null)
                return BashelliskViewRefused(id, "game-manager-or-dungeon");
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor))
                return BashelliskViewRefused(id, "enemy-state-mismatch");
            // Replicas have no native ParentRoom registration. Bind the terminal
            // to its authoritative position before the gameplay state is removed.
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(state.net.x), Mathf.FloorToInt(state.net.y));
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell))
                return BashelliskViewRefused(id, "cell-out-of-bounds " + cell);
            Dungeonator.RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (room == null) return BashelliskViewRefused(id, "no-room-at " + cell);
            BashelliskDeathStream stream;
            if (!bashelliskDeathStreams.TryGetValue((ushort)id, out stream))
            {
                if (bashelliskDeathStreams.Count >= 32) return BashelliskViewRefused(id, "capacity");
                stream = new BashelliskDeathStream { assembler = new BashelliskDeathWire.Assembler((ushort)id),
                    expiresAt = BraveTime.ScaledTimeSinceStartup + 8f };
                bashelliskDeathStreams.Add((ushort)id, stream);
            }
            if (stream.terminalReceived) return true;
            try
            {
                // The gameplay terminal supplies provenance. Early B9 packets alone
                // cannot hide a live replica or authorize resources for an arbitrary owner.
                var prefab = ResolveEnemyResourcePrefab(actor.EnemyGuid);
                if (!stream.closed && BraveTime.ScaledTimeSinceStartup < stream.expiresAt)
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
                if (stream.view != null)
                    LogBoth("Bashellisk death view created id=" + id + " packets=" + bashelliskDeathTransportState.bashelliskDeathPackets
                        + " invalid=" + bashelliskDeathTransportState.bashelliskDeathInvalid + " frames=" + bashelliskDeathTransportState.bashelliskDeathFrames
                        + " hasFrame=" + (stream.frame != null) + " closed=" + stream.closed);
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
