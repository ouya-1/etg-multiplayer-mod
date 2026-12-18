using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class BashelliskDeathTransport
    {
        internal static void HandleBashelliskDeath(EtgMultiplayerPlugin.BashelliskTransportPort port, byte[] packet)
        {
            // #347: dstrm/dack are the GENERIC death stream counters, not B9. Until this counter
            // existed a window with zero client views could not be attributed to transport,
            // assembly or admission at all.
            port.bashelliskDeathTransportState.bashelliskDeathPackets++;
            if (!port.IsClient || !port.sessionStarted || !BashelliskDeathWire.Valid(packet, port.ProtocolRevision))
            {
                if (++port.bashelliskDeathTransportState.bashelliskDeathInvalid <= 4)
                    port.LogBoth("Bashellisk death packet refused [" + BashelliskDeathWire.LastRejection + "]");
                return;
            }
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null) return;
            ushort id = BitConverter.ToUInt16(packet, 12);
            EtgMultiplayerPlugin.BashelliskDeathStream stream;
            if (!port.bashelliskDeathStreams.TryGetValue(id, out stream))
            {
                if (port.bashelliskDeathStreams.Count >= 32) return;
                stream = new EtgMultiplayerPlugin.BashelliskDeathStream { assembler = new BashelliskDeathWire.Assembler(id),
                    expiresAt = BraveTime.ScaledTimeSinceStartup + 8f };
                port.bashelliskDeathStreams.Add(id, stream);
            }
            if (stream.closed) return;
            if (BraveTime.ScaledTimeSinceStartup >= stream.expiresAt)
            {
                stream.closed = true; stream.frame = null; stream.assembler = null; return;
            }
            BashelliskDeathWire.Frame frame = stream.assembler.Accept(packet, port.ProtocolRevision);
            if (frame == null) return;
            stream.frame = frame;
            port.bashelliskDeathTransportState.bashelliskDeathFrames++;
            if (port.bashelliskDeathTransportState.bashelliskDeathFrames <= 4)
                port.LogBoth("Bashellisk death frame assembled id=" + id + " seq=" + frame.Sequence
                    + " parts=" + frame.Parts.Length + " ended=" + frame.Ended);
            if (frame.Ended) { stream.closed = true; stream.assembler = null; }
        }

        internal static void TickBashelliskDeathStreams(EtgMultiplayerPlugin.BashelliskTransportPort port)
        {
            foreach (EtgMultiplayerPlugin.BashelliskDeathStream stream in port.bashelliskDeathStreams.Values)
            {
                GameManager gm = GameManager.Instance;
                bool leave = stream.terminalReceived && (gm == null || gm.IsLoadingLevel
                    || gm.Dungeon != stream.dungeon || gm.PrimaryPlayer == null
                    || gm.PrimaryPlayer.CurrentRoom != stream.room);
                if (!port.IsClient || !port.sessionStarted || leave || BraveTime.ScaledTimeSinceStartup >= stream.expiresAt)
                {
                    if (stream.view != null || stream.resources != null)
                        port.LogBoth("Bashellisk death view dropped leave=" + leave + " expired="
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
                        port.LogBoth("Bashellisk death draw failed: " + error);
                        continue;
                    }
                    if (applied && stream.applies < 3)
                    {
                        stream.applies++;
                        port.LogBoth("Bashellisk death view apply parts=" + stream.frame.Parts.Length
                            + " seq=" + stream.frame.Sequence + " closed=" + stream.closed);
                    }
                }
            }
        }

        internal static void ClearBashelliskDeathStreams(EtgMultiplayerPlugin.BashelliskTransportPort port)
        {
            // Keep closed owner slots until the world reset, so late frames cannot reopen them.
            foreach (EtgMultiplayerPlugin.BashelliskDeathStream stream in port.bashelliskDeathStreams.Values) DisposeBashelliskView(stream);
            port.bashelliskDeathStreams.Clear();
        }

        private static void DisposeBashelliskView(EtgMultiplayerPlugin.BashelliskDeathStream stream)
        {
            if (stream.view != null) { stream.view.Dispose(); stream.view = null; }
            if (stream.resources != null) { stream.resources.Dispose(); stream.resources = null; }
        }

        internal static bool BashelliskViewRefused(EtgMultiplayerPlugin.BashelliskTransportPort port, int id, string reason)
        {
            port.LogBoth("Bashellisk death view refused id=" + id + " reason=" + reason
                + " streams=" + port.bashelliskDeathStreams.Count);
            return false;
        }

        internal static bool TryBeginBashelliskDeathView(EtgMultiplayerPlugin.BashelliskTransportPort port, int id, AIActor actor)
        {
            // #347: these gates used to be silent, so a window with no client view could not be
            // attributed to admission, transport or drawing. Keep the exact refusal reason.
            if (!port.IsClient || !port.sessionStarted || id < 0 || id > ushort.MaxValue) return false;
            if (actor == null) return false; // unrelated terminal: not a Bashellisk candidate at all
            if (actor.GetComponent<BashelliskHeadController>() == null)
            {
                // Body pickups are separate AIActor owners and legitimately have no head
                // controller (native85n: id=66..69 were pickups, NOT the head id=25). Log only
                // Bashellisk-family owners; an unrelated enemy's terminal is not a refusal.
                if (port.bashelliskDeathStreams.ContainsKey((ushort)id))
                    port.LogBoth("Bashellisk death view skipped id=" + id + " object=" + actor.name
                        + " guid=" + actor.EnemyGuid + " reason=no-head-controller");
                return false;
            }
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null)
                return BashelliskViewRefused(port, id, "game-manager-or-dungeon");
            Vector2 net;
            if (!port.TryPosition(id, actor, out net))
                return BashelliskViewRefused(port, id, "enemy-state-mismatch");
            // Replicas have no native ParentRoom registration. Bind the terminal
            // to its authoritative position before the gameplay state is removed.
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(net.x), Mathf.FloorToInt(net.y));
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell))
                return BashelliskViewRefused(port, id, "cell-out-of-bounds " + cell);
            Dungeonator.RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (room == null) return BashelliskViewRefused(port, id, "no-room-at " + cell);
            EtgMultiplayerPlugin.BashelliskDeathStream stream;
            if (!port.bashelliskDeathStreams.TryGetValue((ushort)id, out stream))
            {
                if (port.bashelliskDeathStreams.Count >= 32) return BashelliskViewRefused(port, id, "capacity");
                stream = new EtgMultiplayerPlugin.BashelliskDeathStream { assembler = new BashelliskDeathWire.Assembler((ushort)id),
                    expiresAt = BraveTime.ScaledTimeSinceStartup + 8f };
                port.bashelliskDeathStreams.Add((ushort)id, stream);
            }
            if (stream.terminalReceived) return true;
            try
            {
                // The gameplay terminal supplies provenance. Early B9 packets alone
                // cannot hide a live replica or authorize resources for an arbitrary owner.
                var prefab = port.ResolveEnemyResourcePrefab(actor.EnemyGuid);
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
                    port.LogBoth("Bashellisk death view created id=" + id + " packets=" + port.bashelliskDeathTransportState.bashelliskDeathPackets
                        + " invalid=" + port.bashelliskDeathTransportState.bashelliskDeathInvalid + " frames=" + port.bashelliskDeathTransportState.bashelliskDeathFrames
                        + " hasFrame=" + (stream.frame != null) + " closed=" + stream.closed);
                return true;
            }
            catch (Exception error)
            {
                stream.closed = true; stream.frame = null; stream.assembler = null;
                DisposeBashelliskView(stream);
                port.LogBoth("Bashellisk death admission failed: " + error);
                return false;
            }
        }
    }
}
