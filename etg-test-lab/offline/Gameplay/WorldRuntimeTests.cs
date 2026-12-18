using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private void TestWorldRecovery()
    {
        object oldHost = GetModField("manualPeer");
        object oldTransport = GetModField("udp");
        bool oldHosting = (bool)GetModField("hosting");
        byte oldSlot = (byte)GetModField("mySlot");
        bool oldSession = (bool)GetModField("sessionStarted");
        IDictionary connections = (IDictionary)GetModField("peers");
        Hashtable saved = new Hashtable(connections);
        using (UdpClient transport = NewTestSocket())
        using (UdpClient host = NewTestSocket())
        {
            try
            {
                SetField(mod, "udp", transport);
                SetField(mod, "manualPeer", host.Client.LocalEndPoint);
                SetField(mod, "hosting", false);
                SetField(mod, "mySlot", (byte)1);
                SetField(mod, "sessionStarted", false);
                connections.Clear();
                Invoke("ClearEnemies");
                const ushort id = 61001;
                Receive(EnemyPose(id, 15f, 25f));
                Invoke("TickEnemySync", 0.3f);
                List<byte[]> requests = ReadDatagrams(host);
                Check(ContainsPacket(requests, 0x14, 1), "unknown enemy snapshot requests its definition over UDP");
                Spawn(id);
                object state = States()[(int)id];
                Check(state != null && ((Vector3)state.GetType().GetField("net").GetValue(state)).x == 15f,
                    "snapshot received before SPAWN is retained and applied");
                if (GetActor(id) != null)
                {
                    Check(!GetActor(id).specRigidbody.CollideWithOthers,
                        "replica preserves the host's inactive hitbox flag");
                    byte[] activePose = EnemyPose(id, 15f, 25f);
                    activePose[14] = 2;
                    Receive(activePose);
                    Invoke("TickEnemyGhosts", 0.016f);
                    Check(GetActor(id).specRigidbody.CollideWithOthers,
                        "host active-hitbox snapshot enables replica collision");
                }
                if (state != null)
                {
                    state.GetType().GetField("lastPacket").SetValue(state, Time.unscaledTime - 4f);
                    Invoke("TickEnemyGhosts", 0.016f);
                    Receive(EnemyPose(id, 18f, 25f));
                    Invoke("TickEnemySync", 0.3f);
                    Check(ContainsPacket(ReadDatagrams(host), 0x14, 1),
                        "a timed-out visual can request the still-live host enemy again");
                }
                Invoke("ClearEnemies");
                Spawn(id);
                Receive(EnemyRemoval(id));
                Spawn(id);
                Check(!States().Contains((int)id), "late duplicate SPAWN cannot resurrect an authoritatively removed enemy");
                Invoke("ClearEnemies");
                Receive(EnemyRemoval(id));
                Spawn(id);
                Check(!States().Contains((int)id), "REMOVE received before SPAWN also prevents resurrection");
                Invoke("ClearEnemies");
                TestHostDefinitionResponse(host, transport, connections);
                TestSnapshotChunking(host, transport, connections);
            }
            finally
            {
                SetField(mod, "manualPeer", oldHost);
                SetField(mod, "udp", oldTransport);
                SetField(mod, "hosting", oldHosting);
                SetField(mod, "mySlot", oldSlot);
                SetField(mod, "sessionStarted", oldSession);
                Invoke("ClearEnemies");
                connections.Clear();
                foreach (DictionaryEntry entry in saved) connections.Add(entry.Key, entry.Value);
            }
        }
        TestWorldEnvelopeScope();
    }

    // 11.1 "同实体乱序及 sequence 回绕" and "不同实体的序号交错" for the enemy
    // path (B1, plan 6.1).  Enemy records now carry a per-entity sample
    // sequence, so a reordered, duplicated or wrapped sample is handled per
    // entity instead of by arrival order.
    private void TestEnemySampleOrdering()
    {
        object oldHost = GetModField("manualPeer");
        object oldTransport = GetModField("udp");
        object oldHosting = GetModField("hosting");
        byte oldSlot = (byte)GetModField("mySlot");
        object oldSession = GetModField("sessionStarted");
        IDictionary connections = (IDictionary)GetModField("peers");
        Hashtable saved = new Hashtable(connections);
        using (UdpClient transport = NewTestSocket())
        using (UdpClient host = NewTestSocket())
        {
            try
            {
                SetField(mod, "udp", transport);
                SetField(mod, "manualPeer", host.Client.LocalEndPoint);
                SetField(mod, "hosting", false);
                SetField(mod, "mySlot", (byte)1);
                SetField(mod, "sessionStarted", false);
                connections.Clear();
                Invoke("ClearEnemies");

                // Enemy ids start at 0 on the host (nextEnemyId), so id 0 must
                // be treated as a live entity.  The four-player round caught a
                // decoder that rejected it as a sentinel, which left the first
                // enemy of every run without a replica on every client.
                const ushort zeroId = 0;
                Receive(EnemyPose(zeroId, 12f, 24f, 3u));
                IDictionary zeroPending = (IDictionary)GetModField("pendingEnemyPoses");
                Check(zeroPending.Contains((int)zeroId),
                    "a snapshot for enemy id 0 is accepted instead of dropped as a sentinel");
                object zeroMissing = GetModField("missingEnemyIds");
                Check((int)zeroMissing.GetType().GetProperty("Count").GetValue(zeroMissing, null) == 1,
                    "enemy id 0 enters the missing-definition ledger");
                Invoke("TickEnemySync", 0.3f);
                bool requestedZero = false;
                foreach (byte[] packet in ReadDatagrams(host))
                {
                    if (packet[4] != 0x14) continue;
                    for (int i = 0; i < packet[6]; i++)
                        if (BitConverter.ToUInt16(packet, 8 + i * 2) == zeroId) requestedZero = true;
                }
                Check(requestedZero, "the client asks the host for enemy id 0's dropped definition");
                Spawn(zeroId);
                object zeroState = States()[(int)zeroId];
                Check(zeroState != null && (AIActor)StateField(zeroState, "actor") != null
                    && ((Vector3)StateField(zeroState, "net")).x == 12f,
                    "enemy id 0 recovers into a replica that applies its pending pose");
                Invoke("ClearEnemies");

                const ushort id = 61050;
                Spawn(id);
                object state = States()[(int)id];
                Check(state != null && (AIActor)StateField(state, "actor") != null,
                    "enemy ordering fixture has a live replica");
                if (state == null || (AIActor)StateField(state, "actor") == null) return;

                // Older sample after a newer one: the pose must not move back.
                Receive(EnemyPose(id, 10f, 10f, 5));
                Receive(EnemyPose(id, 30f, 30f, 3));
                Vector3 net = (Vector3)StateField(state, "net");
                Check(net.x == 10f && net.y == 10f,
                    "an out-of-order enemy sample does not overwrite the newer pose");
                Check((uint)StateField(state, "sampleSeq") == 5u,
                    "the replica keeps the newest applied sample sequence");
                Receive(EnemyPose(id, 20f, 20f, 6));
                net = (Vector3)StateField(state, "net");
                Check(net.x == 20f && (uint)StateField(state, "sampleSeq") == 6u,
                    "a newer enemy sample still applies after a rejected stale one");

                // uint wrap-around: sequences near the wrap point must still
                // order correctly in both directions.
                state.GetType().GetField("sampleSeq").SetValue(state, uint.MaxValue - 1u);
                Receive(EnemyPose(id, 40f, 40f, uint.MaxValue));
                net = (Vector3)StateField(state, "net");
                Check(net.x == 40f, "a sample is accepted when the sequence reaches the uint wrap point");
                Receive(EnemyPose(id, 45f, 45f, 0u));
                net = (Vector3)StateField(state, "net");
                Check(net.x == 45f, "a sequence that wrapped past uint.MaxValue is still accepted as newer");
                Receive(EnemyPose(id, 50f, 50f, 1u));
                net = (Vector3)StateField(state, "net");
                Check(net.x == 50f, "the sequence keeps advancing after the wrap");
                Receive(EnemyPose(id, 60f, 60f, uint.MaxValue));
                net = (Vector3)StateField(state, "net");
                Check(net.x == 50f, "a pre-wrap duplicate cannot roll the entity back after the wrap");
                Receive(EnemyPose(id, 70f, 70f, 0u));
                net = (Vector3)StateField(state, "net");
                Check(net.x == 50f, "a replayed post-wrap sample is rejected as a duplicate");

                // Cross-entity interleave: each entity compares only its own
                // sequence, so a new sample for one entity does not block a
                // valid lower-numbered sample for another.
                const ushort other = 61051;
                Spawn(other);
                object otherState = States()[(int)other];
                Check(otherState != null && (AIActor)StateField(otherState, "actor") != null,
                    "the second entity in the interleave fixture is live");
                if (otherState != null && (AIActor)StateField(otherState, "actor") != null)
                {
                    Receive(EnemyPose(other, 80f, 80f, 900u));
                    Receive(EnemyPose(other, 90f, 90f, 2u));
                    Receive(EnemyPose(id, 55f, 55f, 2u));
                    Vector3 otherNet = (Vector3)StateField(otherState, "net");
                    net = (Vector3)StateField(state, "net");
                    Check(otherNet.x == 80f, "an entity's own stale sample is rejected independently");
                    Check(net.x == 55f,
                        "one entity's fresh sample does not block another entity's valid sequence");
                }

                // Pending path: a pose that arrives before its SPAWN definition
                // is ordered the same way, and the newest one (with its
                // sequence) is what the replica starts from.
                const ushort late = 61052;
                Receive(EnemyPose(late, 100f, 100f, 7u));
                Receive(EnemyPose(late, 110f, 110f, 4u));
                IDictionary pending = (IDictionary)GetModField("pendingEnemyPoses");
                object pendingPose = pending[(int)late];
                Check(pendingPose != null
                    && ((Vector3)StateField(pendingPose, "position")).x == 100f,
                    "a stale pose cannot replace a newer pending pose");
                // Unknown flag bits are not a record this build can apply.
                Receive(EnemyPose(late, 120f, 120f, 8u, 8));
                pendingPose = pending[(int)late];
                Check(pendingPose != null
                    && ((Vector3)StateField(pendingPose, "position")).x == 100f,
                    "a record with reserved flag bits set is rejected instead of applied");
                Spawn(late);
                object lateState = States()[(int)late];
                Check(lateState != null && (AIActor)StateField(lateState, "actor") != null,
                    "the late entity's SPAWN creates its replica");
                if (lateState != null && (AIActor)StateField(lateState, "actor") != null)
                {
                    Check(((Vector3)StateField(lateState, "net")).x == 100f,
                        "the SPAWN applies the newest pending pose, not the stale one");
                    Check((uint)StateField(lateState, "sampleSeq") == 7u,
                        "the applied pending sample carries its sequence into the replica");
                    Receive(EnemyPose(late, 130f, 130f, 6u));
                    Check(((Vector3)StateField(lateState, "net")).x == 100f,
                        "the replica rejects a sample older than the pending pose it started from");
                    Receive(EnemyPose(late, 140f, 140f, 9u));
                    Check(((Vector3)StateField(lateState, "net")).x == 140f,
                        "a newer sample still moves the replica created from a pending pose");
                }
            }
            finally
            {
                SetField(mod, "manualPeer", oldHost);
                SetField(mod, "udp", oldTransport);
                SetField(mod, "hosting", oldHosting);
                SetField(mod, "mySlot", oldSlot);
                SetField(mod, "sessionStarted", oldSession);
                Invoke("ClearEnemies");
                connections.Clear();
                foreach (DictionaryEntry entry in saved) connections.Add(entry.Key, entry.Value);
            }
        }
    }

    private static object StateField(object state, string name)
    {
        return state.GetType().GetField(name).GetValue(state);
    }

    private void TestHostDefinitionResponse(UdpClient observer, UdpClient transport, IDictionary connections)
    {
        const ushort id = 61002;
        Spawn(id);
        AIActor actor = GetActor(id);
        IPEndPoint remote = (IPEndPoint)observer.Client.LocalEndPoint;
        AddAssignedConnection(connections, remote, 1);
        SetField(mod, "manualPeer", null);
        SetField(mod, "hosting", true);
        SetField(mod, "mySlot", (byte)0);
        ReadDatagrams(observer);
        byte[] request = Packet(0x14, 12);
        request[5] = 1;
        request[6] = 2;
        Put(request, 8, BitConverter.GetBytes(id));
        Put(request, 10, BitConverter.GetBytes((ushort)61003));
        SendThroughModSocket(observer, request);
        List<byte[]> replies = ReadDatagrams(observer);
        bool gotDefinition = false;
        bool gotRemoval = false;
        foreach (byte[] reply in replies)
        {
            if (reply[4] == 0x13 && BitConverter.ToUInt16(reply, 6) == id) gotDefinition = true;
            if (reply[4] == 0x11 && reply[6] > 0 && BitConverter.ToUInt16(reply, 8) == 61003) gotRemoval = true;
            // (flag byte follows each id since the death-flags extension)
        }
        Check(gotDefinition, "host answers a missing-ID request with its authoritative prefab definition");
        Check(gotRemoval, "host answers a no-longer-existing ID with REMOVE");
        SetField(mod, "manualPeer", remote);
        SetField(mod, "hosting", false);
        SetField(mod, "mySlot", (byte)1);
        Invoke("ClearEnemies");
        if (actor != null) UnityEngine.Object.Destroy(actor.gameObject);
        connections.Clear();
    }

    private void TestSnapshotChunking(UdpClient observer, UdpClient transport, IDictionary connections)
    {
        const ushort first = 62000;
        Spawn(first);
        AIActor actor = GetActor(first);
        object prototype = States()[(int)first];
        if (prototype == null) { Check(false, "snapshot chunk fixture exists"); return; }
        States().Clear();
        for (int i = 0; i < 120; i++)
        {
            object state = Activator.CreateInstance(prototype.GetType(), true);
            state.GetType().GetField("actor").SetValue(state, actor);
            FieldInfo guid = state.GetType().GetField("guid");
            if (guid != null) guid.SetValue(state, BulletKinGuid);
            States().Add((int)first + i, state);
        }
        IPEndPoint endpoint = (IPEndPoint)observer.Client.LocalEndPoint;
        AddAssignedConnection(connections, endpoint, 1);
        SetField(mod, "manualPeer", null);
        SetField(mod, "hosting", true);
        ReadDatagrams(observer);
        Invoke("BroadcastEnemySnap");
        List<byte[]> packets = ReadDatagrams(observer);
        HashSet<int> ids = new HashSet<int>();
        bool bounded = true;
        foreach (byte[] packet in packets)
        {
            if (packet[4] != 0x10) continue;
            if (packet.Length > EtgMultiplayer.WireProtocol.MaxInnerPayload) bounded = false;
            for (int i = 0; i < packet[6]; i++) ids.Add(BitConverter.ToUInt16(packet, 8 + i * 28));
        }
        Check(ids.Count == 120, "snapshot broadcasting covers every live enemy beyond the first 100");
        Check(bounded, "snapshot chunks remain below the UDP fragmentation budget");
        States().Clear();
        UnityEngine.Object.Destroy(actor.gameObject);
        SetField(mod, "manualPeer", endpoint);
        SetField(mod, "hosting", false);
        connections.Clear();
    }

    private void TestWorldEnvelopeScope()
    {
        object oldSession = GetModField("sessionStarted");
        object oldEpoch = GetModField("sessionEpoch");
        object oldFloor = GetModField("myFloor");
        object oldTimer = GetModField("followLoadTimer");
        try
        {
            Invoke("ClearEnemies");
            SetField(mod, "sessionStarted", true);
            SetField(mod, "sessionEpoch", (uint)77);
            SetField(mod, "myFloor", 1);
            SetField(mod, "followLoadTimer", 1f);
            byte[] spawn = EnemyDefinition(61004);
            Receive(WorldEnvelope(spawn, 76, 1));
            Check(((IDictionary)GetModField("pendingEnemySpawns")).Count == 0,
                "wrong-session world event is ignored");
            Receive(WorldEnvelope(spawn, 77, 2));
            Check(((IDictionary)GetModField("pendingEnemySpawns")).Count == 0,
                "wrong-floor world event is ignored");
            Receive(WorldEnvelope(spawn, 77, 1));
            Check(((IDictionary)GetModField("pendingEnemySpawns")).Count == 1,
                "matching world envelope reaches safe deferred creation");
            Invoke("ClearEnemies");
            Receive(spawn);
            Check(((IDictionary)GetModField("pendingEnemySpawns")).Count == 0,
                "unscoped world event is rejected during a scoped active session");
        }
        finally
        {
            SetField(mod, "sessionStarted", oldSession);
            SetField(mod, "sessionEpoch", oldEpoch);
            SetField(mod, "myFloor", oldFloor);
            SetField(mod, "followLoadTimer", oldTimer);
            Invoke("ClearEnemies");
        }
    }

    private object GetModField(string name)
    {
        return typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(name, Hidden).GetValue(mod);
    }

    private static void AddAssignedConnection(IDictionary connections, IPEndPoint endpoint, int slot)
    {
        Type type = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetNestedType("Peer", BindingFlags.NonPublic);
        object peer = Activator.CreateInstance(type, true);
        type.GetField("ep").SetValue(peer, endpoint);
        type.GetField("assignedSlot").SetValue(peer, slot);
        connections[endpoint] = peer;
    }

    private static byte[] EnemyPose(ushort id, float x, float y)
    {
        // Fixture-side stand-in for the host's per-entity counter: every call
        // is a fresh sample, exactly like BroadcastEnemySnapshotChunk.
        return EnemyPose(id, x, y, ++fixtureEnemySeq, 0);
    }

    private static byte[] EnemyPose(ushort id, float x, float y, uint seq)
    {
        return EnemyPose(id, x, y, seq, 0);
    }

    private static byte[] EnemyPose(ushort id, float x, float y, uint seq, byte flags)
    {
        byte[] packet = Packet(0x10, 8 + 28);
        packet[6] = 1;
        Put(packet, 8, BitConverter.GetBytes(id));
        Put(packet, 10, BitConverter.GetBytes((short)(x * 8)));
        Put(packet, 12, BitConverter.GetBytes((short)(y * 8)));
        packet[14] = flags;
        Put(packet, 18, BitConverter.GetBytes(seq));
        return packet;
    }

    private static uint fixtureEnemySeq;

    private static byte[] EnemyRemoval(ushort id)
    {
        // 3B per entry since the death-flags extension: 2B id + 1B flags.
        byte[] packet = Packet(0x11, 11);
        packet[6] = 1;
        Put(packet, 8, BitConverter.GetBytes(id));
        packet[10] = 0;
        return packet;
    }

    private static byte[] EnemyDefinition(ushort id)
    {
        byte[] guid = System.Text.Encoding.ASCII.GetBytes(BulletKinGuid);
        byte[] packet = Packet(0x13, 9 + guid.Length);
        Put(packet, 6, BitConverter.GetBytes(id));
        packet[8] = (byte)guid.Length;
        Put(packet, 9, guid);
        return packet;
    }

    private static byte[] WorldEnvelope(byte[] inner, uint epoch, ushort floor)
    {
        byte[] packet = Packet(0x0F, 12 + inner.Length);
        Put(packet, 6, BitConverter.GetBytes(floor));
        Put(packet, 8, BitConverter.GetBytes(epoch));
        Put(packet, 12, inner);
        return packet;
    }
}
