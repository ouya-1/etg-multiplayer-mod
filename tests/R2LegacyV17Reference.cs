using System;
using System.Collections.Generic;

// Frozen pre-R2 (protocol 17 / recovery 2) reference semantics.
//
// This file is a verbatim copy of the shipped 0DBECB82... product behaviour
// that the R2 mechanisms replace.  It exists so every R2 counterexample is
// demonstrated against the OLD logic instead of being asserted in prose:
//   * LegacyTransactionLedger  = src/EtgMultiplayerTransactionLedger.cs at the
//     frozen revision (IsNew compares against the highest-ever transaction);
//   * LegacyRemotePoseState    = the old ResetRemotePoseWatermarks, which
//     cleared only hasPoseSeq/poseSeq and left history, velocity, position
//     validity and the arrival clock behind;
//   * LegacyPoseIngest         = the old accept path, which stamped samples
//     with the local arrival frame and the fixed 50ms cadence;
//   * LegacyWorldEnvelope      = the 12-byte protocol 17 envelope, which
//     carries no WireSessionId / OriginBinding and therefore cannot tell two
//     origins apart;
//   * LegacyRecoveryGate       = "no barrier": gameplay is allowed while a
//     baseline is still half installed.
//
// Never compiled into the product.
public static class LegacyV17
{
    public const byte ProtocolRevision = 17;
    public const int EnvelopeSize = 12;
}

// Verbatim copy of the frozen EtgMultiplayer.TransactionLedger.
public sealed class LegacyTransactionLedger
{
    public const int RecentCapacity = 64;
    private const byte StatusNone = 0;
    private const byte StatusAccepted = 1;
    private const byte StatusExecuted = 2;

    private uint highest;
    private bool hasHighest;
    private readonly List<uint> order = new List<uint>();
    private readonly Dictionary<uint, byte> recent = new Dictionary<uint, byte>();

    public int Count { get { return order.Count; } }
    public uint Highest { get { return highest; } }
    public bool HasHighest { get { return hasHighest; } }

    public static byte Accepted { get { return StatusAccepted; } }
    public static byte Executed { get { return StatusExecuted; } }
    public static byte Unknown { get { return StatusNone; } }

    public bool IsNew(uint txn)
    {
        if (!hasHighest) return true;
        return unchecked((int)(txn - highest)) > 0;
    }

    public bool Contains(uint txn)
    {
        return recent.ContainsKey(txn);
    }

    public byte StatusOf(uint txn)
    {
        byte status;
        return recent.TryGetValue(txn, out status) ? status : StatusNone;
    }

    public void Admit(uint txn, byte status)
    {
        if (recent.ContainsKey(txn))
        {
            recent[txn] = status;
            return;
        }
        if (IsNew(txn))
        {
            highest = txn;
            hasHighest = true;
        }
        recent[txn] = status;
        order.Add(txn);
        while (order.Count > RecentCapacity)
        {
            uint oldest = order[0];
            order.RemoveAt(0);
            recent.Remove(oldest);
        }
    }

    public void Update(uint txn, byte status)
    {
        if (recent.ContainsKey(txn)) recent[txn] = status;
    }

    public void Clear()
    {
        highest = 0;
        hasHighest = false;
        order.Clear();
        recent.Clear();
    }
}

// The old per-slot remote pose state.  ResetRemotePoseWatermarks() only touched
// the two sequence fields (src/EtgMultiplayerSession.cs at the frozen revision).
public sealed class LegacyRemotePoseState
{
    public uint poseSeq;
    public bool hasPoseSeq;
    public bool hasPos;
    public readonly List<float> historyTimes = new List<float>();
    public float velocityX, velocityY;
    public float lastPacketTime = -99f;
    public float lastAppliedTime;

    public void ResetRemotePoseWatermarks()
    {
        hasPoseSeq = false;
        poseSeq = 0u;
    }

    // Old accept path: rejects only when the sequence is not newer, computes
    // the velocity from the local arrival clock, and stamps every sample with
    // Time.unscaledTime (the same local frame for a backlog drain).
    public bool Apply(uint sequence, float localNow, bool payloadChanged)
    {
        if (hasPoseSeq && !LegacySeq.IsSeqNewer(sequence, poseSeq)) return false;
        float interval = localNow - lastPacketTime;
        velocityX = interval > 0.005f && interval < 0.5f ? 1f / interval : 0f;
        velocityY = 0f;
        poseSeq = sequence;
        hasPoseSeq = true;
        hasPos = true;
        lastPacketTime = localNow;
        lastAppliedTime = localNow;
        historyTimes.Add(localNow);
        return true;
    }

    // The old history.Add spacing rule: when two samples land in the same local
    // frame, the second one is stamped a fixed 50ms after the first.
    public float AddWithLegacySpacing(float localNow)
    {
        float stamp = localNow;
        if (historyTimes.Count > 0)
        {
            float newest = historyTimes[historyTimes.Count - 1];
            if (stamp <= newest) stamp = newest + 0.05f;
        }
        historyTimes.Add(stamp);
        return stamp;
    }
}

public static class LegacySeq
{
    // Copied from PositionSampleHistory.IsSeqNewer.
    public static bool IsSeqNewer(uint candidate, uint reference)
    {
        unchecked { return candidate != reference && (int)(candidate - reference) > 0; }
    }
}

// The protocol 17 envelope: 12 bytes, floor at [6..7], epoch at [8..11], inner
// payload at [12..].  There is no identity beyond the session epoch.
public static class LegacyWorldEnvelope
{
    public const uint Magic = 0x4D475445;
    public const int Size = LegacyV17.EnvelopeSize;

    public static byte[] Wrap(byte[] inner, ushort floor, uint sessionEpoch)
    {
        byte[] packet = new byte[Size + inner.Length];
        Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
        packet[4] = 0x0F;
        Array.Copy(BitConverter.GetBytes(floor), 0, packet, 6, 2);
        Array.Copy(BitConverter.GetBytes(sessionEpoch), 0, packet, 8, 4);
        Array.Copy(inner, 0, packet, Size, inner.Length);
        return packet;
    }

    public static bool TryRead(byte[] data, out ushort floor, out uint sessionEpoch, out byte innerType)
    {
        floor = 0;
        sessionEpoch = 0;
        innerType = 0;
        if (data == null || data.Length < Size + 5) return false;
        if (BitConverter.ToUInt32(data, 0) != Magic) return false;
        if (data[4] != 0x0F) return false;
        floor = BitConverter.ToUInt16(data, 6);
        sessionEpoch = BitConverter.ToUInt32(data, 8);
        innerType = data[Size + 4];
        return true;
    }

    // The old gate: a payload the caller cannot identify is still accepted as
    // long as the epoch matches - and the epoch is the only identity available.
    public static bool AcceptsForEpoch(byte[] data, uint localEpoch)
    {
        ushort floor;
        uint epoch;
        byte inner;
        if (!TryRead(data, out floor, out epoch, out inner)) return false;
        return epoch == localEpoch;
    }
}

// The old recovery behaviour: there is no barrier, so "am I allowed to apply
// gameplay?" is answered by the player count alone.
public sealed class LegacyRecoveryGate
{
    public int readyPlayers;
    public bool baselineInstalling;

    public bool GameplayAllowed { get { return readyPlayers >= 1; } }
}
