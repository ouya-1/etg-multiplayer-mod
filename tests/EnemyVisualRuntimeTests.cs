using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestEnemyVisibilityReplication()
    {
        object oldHost = GetModField("manualPeer");
        object oldTransport = GetModField("udp");
        object oldHosting = GetModField("hosting");
        object oldSession = GetModField("sessionStarted");
        IDictionary connections = (IDictionary)GetModField("peers");
        Hashtable savedConnections = new Hashtable(connections);
        using (UdpClient transport = NewTestSocket())
        using (UdpClient host = NewTestSocket())
        {
            try
            {
                SetField(mod, "udp", transport);
                SetField(mod, "manualPeer", host.Client.LocalEndPoint);
                SetField(mod, "hosting", false);
                SetField(mod, "sessionStarted", false);
                connections.Clear();
                Invoke("ClearEnemies");
                const ushort id = 61010;
                byte[] pose = EnemyPose(id, 15f, 25f);
                pose[14] = 4;
                Receive(pose);
                byte[] guid = System.Text.Encoding.ASCII.GetBytes("56f5a0f2c1fc4bc78875aea617ee31ac");
                byte[] spawn = Packet(0x13, 9 + guid.Length);
                Put(spawn, 6, BitConverter.GetBytes(id));
                spawn[8] = (byte)guid.Length;
                Put(spawn, 9, guid);
                Receive(spawn);
                AIActor actor = GetActor(id);
                Check(actor != null && actor.invisibleUntilAwaken,
                    "visibility regression uses the real initially hidden Spectre prefab");
                if (actor == null) return;
                Check(actor.sprite.enabled && actor.sprite.renderer.enabled,
                    "visible pose received before SPAWN overrides native hidden-at-birth state immediately");
                Check(!actor.enabled && !actor.behaviorSpeculator.enabled && !actor.spriteAnimator.enabled,
                    "enemy replica rendering never enables native AI or animation playback");
                // Every snapshot is a distinct sample with its own sequence
                // (plan 6.1); a fixture that re-sends one datagram verbatim is
                // a duplicate and must be ignored, so each pose change below
                // builds a fresh packet.
                pose = EnemyPose(id, 15f, 25f);
                pose[14] = 0;
                Receive(pose);
                Invoke("TickEnemyGhosts", 0.016f);
                Check(!actor.sprite.renderer.enabled && !actor.specRigidbody.CollideWithOthers,
                    "host hidden and noncollidable pose hides the replica");
                pose = EnemyPose(id, 15f, 25f);
                pose[14] = 4;
                Receive(pose);
                Invoke("TickEnemyGhosts", 0.016f);
                Check(actor.sprite.enabled && actor.sprite.renderer.enabled && !actor.specRigidbody.CollideWithOthers,
                    "reappearing enemy can be visible while its native hitbox is still disabled");
                pose = EnemyPose(id, 15f, 25f);
                pose[14] = 2;
                Receive(pose);
                Invoke("TickEnemyGhosts", 0.016f);
                Check(!actor.sprite.renderer.enabled && actor.specRigidbody.CollideWithOthers,
                    "renderer visibility is independent of the authoritative hitbox flag");
                pose = EnemyPose(id, 15f, 25f);
                pose[14] = 6;
                Receive(pose);
                Invoke("TickEnemyGhosts", 0.016f);
                Check(actor.sprite.renderer.enabled && actor.specRigidbody.CollideWithOthers,
                    "a later full pose restores both rendering and collision");

                // Alive-set convergence (plan V-6 / user ruling #7).  The two assertions that
                // used to stand here - "host sends renderer state even when its own camera
                // cannot see the enemy" and "host transmits hidden renderer state as well" -
                // pinned exactly the contract this change replaces: BroadcastEnemySnap used
                // to publish every tracked enemy on the authority's floor.  It now publishes
                // an enemy only when it stands in an awake room or inside some player's
                // gameplay viewport (Mod.cs: `if (ShouldSyncEnemy(kv.Value)) alive.Add(kv);`),
                // so the contract is asserted in both directions: inside the converged set ->
                // published, outside it -> filtered.  The decision table itself, including
                // every fail-open direction, is pinned off-line by
                // tests/test_aliveset_contracts.ps1; this fixture pins the wiring to the real
                // game world.
                //
                // The scope is injected, not simulated: the replica's own room is pinned
                // VISITED (never the native CURRENT that would publish it), the authority's
                // awake roster is set by hand, one assigned peer's camera rectangle is set to
                // cover the replica and then moved away, and the local camera term is switched
                // off with the foyer flag (LocalGameplayViewport refuses to treat the menu
                // camera as a gameplay view).
                object state = States()[(int)id];
                GameManager game = GameManager.Instance;
                HashSet<Dungeonator.RoomHandler> awake =
                    (HashSet<Dungeonator.RoomHandler>)GetModField("awakeNetworkRooms");
                HashSet<Dungeonator.RoomHandler> savedAwake = new HashSet<Dungeonator.RoomHandler>(awake);
                bool savedSession = (bool)GetModField("sessionStarted");
                bool savedObserved = (bool)GetModField("enemyScopeRosterObserved");
                int savedFloor = (int)GetModField("hostFloorCounter");
                bool savedFoyer = game.IsFoyer;
                object scopePeer = null;
                object savedViewport = null;
                try
                {
                    SetField(mod, "sessionStarted", true);
                    SetField(mod, "enemyScopeRosterObserved", true);
                    SetField(mod, "hostFloorCounter",
                        (int)state.GetType().GetField("floor", BindingFlags.Instance | BindingFlags.Public)
                            .GetValue(state));
                    game.IsFoyer = true;
                    Vector2 center = actor.specRigidbody != null
                        ? actor.specRigidbody.UnitCenter : (Vector2)actor.transform.position;
                    Dungeonator.RoomHandler room = game.Dungeon.data.GetAbsoluteRoomFromPosition(
                        new IntVector2(Mathf.FloorToInt(center.x), Mathf.FloorToInt(center.y)));
                    Check(room != null && game.Dungeon.data.rooms.Contains(room),
                        "the replica stands in a room this dungeon can name");
                    if (room != null)
                    {
                        Dungeonator.RoomHandler.VisibilityStatus savedVisibility = room.visibility;
                        try
                        {
                            room.visibility = Dungeonator.RoomHandler.VisibilityStatus.VISITED;
                            awake.Clear();
                            Check(!(bool)Invoke("ShouldSyncEnemy", state),
                                "an enemy outside every awake room and every viewport is filtered");
                            awake.Add(room);
                            Check((bool)Invoke("ShouldSyncEnemy", state),
                                "the same enemy is published once its room is awake");
                            awake.Clear();

                            scopePeer = AssignScopePeer(connections, (IPEndPoint)host.Client.LocalEndPoint, 1);
                            savedViewport = PeerViewport(scopePeer);
                            SetPeerViewport(scopePeer, center, true);
                            Check((bool)Invoke("ShouldSyncEnemy", state),
                                "the same enemy is published once a player's viewport covers it");
                            SetPeerViewport(scopePeer, center, false);
                            Check(!(bool)Invoke("ShouldSyncEnemy", state),
                                "moving that viewport off the enemy filters it again");
                        }
                        finally { room.visibility = savedVisibility; }
                    }
                }
                finally
                {
                    if (scopePeer != null) SetField(scopePeer, "viewport", savedViewport);
                    awake.Clear();
                    foreach (Dungeonator.RoomHandler saved in savedAwake) awake.Add(saved);
                    SetField(mod, "sessionStarted", savedSession);
                    SetField(mod, "enemyScopeRosterObserved", savedObserved);
                    SetField(mod, "hostFloorCounter", savedFloor);
                    game.IsFoyer = savedFoyer;
                }
            }
            finally
            {
                SetField(mod, "hosting", false);
                SetField(mod, "manualPeer", host.Client.LocalEndPoint);
                Invoke("ClearEnemies");
                connections.Clear();
                foreach (DictionaryEntry entry in savedConnections) connections.Add(entry.Key, entry.Value);
                SetField(mod, "manualPeer", oldHost);
                SetField(mod, "udp", oldTransport);
                SetField(mod, "hosting", oldHosting);
                SetField(mod, "sessionStarted", oldSession);
            }
        }
    }

    // The suite's shared AddAssignedConnection still writes the pre-R12 Peer shape (an `ep`
    // field into a Hashtable); the peers table is now Dictionary<PeerHandle, Peer>, so this
    // fixture builds the current shape locally instead of inheriting that defect.
    private object AssignScopePeer(IDictionary connections, IPEndPoint endpoint, int slot)
    {
        Type peerType = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
            .GetNestedType("Peer", BindingFlags.NonPublic);
        if (peerType == null) return null;
        object peer = Activator.CreateInstance(peerType, true);
        EtgMultiplayer.PeerHandle handle = new EtgMultiplayer.PeerHandle();
        handle.id = slot;
        handle.endpoint = endpoint;
        SetField(peer, "handle", handle);
        SetField(peer, "assignedSlot", slot);
        SetField(peer, "participantId", Guid.NewGuid());
        SetField(peer, "processIdentity", Guid.NewGuid());
        SetField(peer, "lastRx", Time.unscaledTime);
        connections[handle] = peer;
        return peer;
    }

    private static object PeerViewport(object peer)
    {
        return peer == null ? null : peer.GetType()
            .GetField("viewport", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .GetValue(peer);
    }

    // Installs a camera rectangle that covers `center`, or one 5000 units off it, on a peer.
    private void SetPeerViewport(object peer, Vector2 center, bool covers)
    {
        if (peer == null) return;
        Type viewType = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
            .GetNestedType("PlayerViewport", BindingFlags.NonPublic);
        object view = Activator.CreateInstance(viewType, true);
        Vector2 anchor = covers ? center : center + new Vector2(5000f, 5000f);
        SetField(view, "bounds", Rect.MinMaxRect(anchor.x - 12f, anchor.y - 7f, anchor.x + 12f, anchor.y + 7f));
        SetField(view, "process", peer.GetType()
            .GetField("processIdentity", BindingFlags.Instance | BindingFlags.Public).GetValue(peer));
        SetField(view, "epoch", (uint)GetModField("sessionEpoch"));
        SetField(view, "floor", (int)GetModField("hostFloorCounter"));
        SetField(view, "receivedAt", Time.unscaledTime);
        SetField(peer, "viewport", view);
    }

    private static int EnemySnapshotFlags(List<byte[]> packets, ushort id)
    {
        foreach (byte[] packet in packets)
            if (packet[4] == 0x10)
                for (int i = 0; i < packet[6]; i++)
                    if (BitConverter.ToUInt16(packet, 8 + 16 * i) == id) return packet[14 + 16 * i];
        return -1;
    }
}
