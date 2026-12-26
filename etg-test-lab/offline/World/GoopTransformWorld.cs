using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class IntVector2EqualityComparer : IEqualityComparer<IntVector2>
{
    public bool Equals(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public int GetHashCode(IntVector2 point) { return point.GetHashCode(); }
}

public partial class DeadlyDeadlyGoopManager
{
    private uint floodSequence;

    public void NativeLifetimeStep(IntVector2 key, float elapsed)
    {
        var cell = cells[key];
        if (cell.lifespanOverridden || !cell.eternal) cell.remainingLifespan -= elapsed;
        if (cell.remainingLifespan <= 0f)
        {
            RemoveGoopedPosition(key);
            return;
        }
        if (cell.remainingLifespan < goopDefinition.fadePeriod) cell.IsOnFire = false;
        if (cell.IsFrozen && (cell.remainingFreezeTimer -= elapsed) <= 0f) cell.IsFrozen = false;
        if (cell.IsElectrified && (cell.remainingElectrifiedTime -= elapsed) <= 0f) cell.IsElectrified = false;
    }

    private void NativeFreezeCell(IntVector2 key)
    {
        GoopPositionData cell;
        if (!goopDefinition.CanBeFrozen || !cells.TryGetValue(key, out cell)) return;
        cell.IsFrozen = true;
        cell.remainingFreezeTimer = goopDefinition.freezeLifespan;
        cell.hasBeenFrozen++;
    }

    private void NativeIgniteCell(IntVector2 key)
    {
        GoopPositionData cell;
        if (!goopDefinition.CanBeIgnited || !cells.TryGetValue(key, out cell)) return;
        cell.IsOnFire = true;
        if (goopDefinition.ignitionChangesLifetime)
        {
            cell.lifespanOverridden = true;
            cell.remainingLifespan = Math.Min(cell.remainingLifespan, goopDefinition.ignitedLifetime);
        }
    }

    private void NativeElectrifyCell(IntVector2 key)
    {
        GoopPositionData cell;
        if (!goopDefinition.CanBeElectrified || !cells.TryGetValue(key, out cell)
            || cell.IsFrozen || cell.remainingLifespan < goopDefinition.fadePeriod) return;
        cell.IsElectrified = true;
        cell.remainingElectrifiedTime = goopDefinition.electrifiedTime;
    }

    private IEnumerator NativeHandleRecursiveElectrification(IntVector2 seed)
    {
        uint generation = ++floodSequence;
        var queue = new Queue<GoopPositionData>();
        queue.Enqueue(cells[seed]);
        cells[seed].elecTriggerSemaphore = generation;
        int visits = 0;
        while (queue.Count != 0)
        {
            var cell = queue.Dequeue();
            if (cell.elecTriggerSemaphore != generation) continue;
            ElectrifyCell(cell.goopPosition);
            foreach (var neighbor in cell.neighborGoopData)
            {
                if (neighbor == null || neighbor.elecTriggerSemaphore >= generation) continue;
                neighbor.elecTriggerSemaphore = generation;
                queue.Enqueue(neighbor);
            }
            if (++visits % 201 == 0) yield return null;
        }
    }

    private static IEnumerable<IntVector2> Area(Vector2 center, float radius, bool square)
    {
        for (int column = Mathf.FloorToInt(center.x - radius); column < center.x + radius; column++)
        for (int row = Mathf.FloorToInt(center.y - radius); row < center.y + radius; row++)
        {
            var key = new IntVector2(column, row);
            if (square || (key.ToVector2() - center).sqrMagnitude <= radius * radius) yield return key;
        }
    }

    private void NativeIgniteGoopCircle(Vector2 center, float radius)
    {
        foreach (var key in Area(center, radius, true)) if (cells.ContainsKey(key)) IgniteCell(key);
    }

    private void NativeFreezeGoopCircle(Vector2 center, float radius)
    {
        foreach (var key in Area(center, radius, false)) if (cells.ContainsKey(key)) FreezeCell(key);
    }

    private void NativeElectrifyGoopCircle(Vector2 center, float radius)
    {
        StartFlood(center, radius, floodSequence);
    }

    private void StartFlood(Vector2 center, float radius, uint previous)
    {
        foreach (var key in Area(center, radius, false))
        {
            GoopPositionData cell;
            if (!cells.TryGetValue(key, out cell) || cell.elecTriggerSemaphore > previous) continue;
            GameManager.Instance.Dungeon.StartCoroutine(HandleRecursiveElectrification(key));
            break;
        }
    }

    private static IEnumerable<Vector2> LineCenters(Vector2 start, Vector2 end, float radius)
    {
        var step = (end - start).normalized * radius;
        int count = Mathf.CeilToInt(Vector2.Distance(start, end) / radius);
        for (int index = 0; index <= count; index++) yield return start + step * index;
    }

    private void NativeIgniteGoopLine(Vector2 start, Vector2 end, float radius)
    {
        foreach (var center in LineCenters(start, end, radius)) IgniteGoopCircle(center, radius);
    }

    private void NativeFreezeGoopLine(Vector2 start, Vector2 end, float radius)
    {
        foreach (var center in LineCenters(start, end, radius)) FreezeGoopCircle(center, radius);
    }

    private void NativeElectrifyGoopLine(Vector2 start, Vector2 end, float radius)
    {
        uint previous = floodSequence;
        foreach (var center in LineCenters(start, end, radius)) StartFlood(center, radius, previous);
    }

    private void NativeAddGoopCircle(Vector2 center, float radius, int source, bool quiet, int frame)
    {
        NativeAddGoopRing(center, 0f, radius, source, quiet, frame);
    }

    private void NativeAddGoopRing(Vector2 center, float inner, float outer, int source, bool quiet, int frame)
    {
        foreach (var key in Area(center, outer, false))
        {
            float distance = Vector2.Distance(center, key.ToVector2());
            if (distance >= inner) AddGoopedPosition(key, distance / outer, quiet, source, frame);
        }
    }

    private void NativeAddGoopLine(Vector2 start, Vector2 end, float radius)
    {
        var added = new HashSet<IntVector2>(new IntVector2EqualityComparer());
        foreach (var center in LineCenters(start, end, radius))
        foreach (var key in Area(center, radius, false))
            if (added.Add(key)) AddGoopedPosition(key, Vector2.Distance(center, key.ToVector2()) / radius);
    }

    private void NativeAddGoopRect(Vector2 min, Vector2 max)
    {
        for (int column = Mathf.FloorToInt(min.x); column < max.x; column++)
        for (int row = Mathf.FloorToInt(min.y); row < max.y; row++) AddGoopedPosition(new IntVector2(column, row));
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void ObserveTransformPacket(byte[] packet)
        {
            if (packet[4] == GoopWire.MsgGoopRequest)
            {
                ushort floor;
                uint head;
                byte want;
                GoopWireError error;
                Check(GoopWire.TryReadRequest(packet, ProtocolRevision, out floor, out head, out want, out error)
                    && floor == hostFloorCounter && want == GoopWire.RequestWantReplay
                    && head == (goopJournal.Count == 0 ? 0UL : nextGoopOpId - 1UL), "host-watermark-separate-from-live-ops");
                return;
            }
            Check(packet[4] == GoopWire.MsgGoopOps, "expected-live-ops");
            fixtureBroadcasts++;
            fixtureBroadcast = packet;
        }

        private static void CheckTimerExpiry()
        {
            var sample = new GoopCutSample {
                sampleTick = uint.MaxValue - 9u,
                wire = new GoopCellRecord { remainingLife = 150, fireTimer = 10, stateFlags = GoopCellFlags.OnFire }
            };
            var ordinary = sample.At(15u, 1f);
            Check(ordinary.remainingLife == 125 && ordinary.fireTimer == 0 && ordinary.stateFlags == GoopCellFlags.OnFire,
                "ordinary-burn-wrap-expires-vfx-only");
            sample.wire.remainingLife = 13;
            sample.wire.stateFlags = GoopCellFlags.Frozen | GoopCellFlags.Electrified;
            sample.wire.freezeTimer = sample.wire.electrifiedTime = 50;
            var expired = sample.At(90u, 1f);
            Check(expired.remainingLife == 0 && expired.freezeTimer == 0 && expired.electrifiedTime == 0
                && expired.stateFlags == 0, "held-cell-expires-after-one-shared-hold-and-fade");
        }
    }
}
