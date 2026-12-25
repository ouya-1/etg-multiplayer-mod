using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class EnvironmentIdentityStormCore
    {
        internal const float HostTransientMissGraceSeconds = 1.5f;
        internal const int HostConfirmMissMinCount = 2;
        internal const float ClientTimeoutBackoffSeconds = 4.0f;
        internal const float ClientUnknownBackoffSeconds = 15f;
        internal const int MaxTrackedEntries = 4096;
        internal const int MaxConfirmLogsPerFloor = 64;

        internal struct HostMissEntry
        {
            public byte kind;
            public float firstMissAt;
            public long firstRebuildSeq;
            public int misses;
            public bool sawRebuildAfterFirstMiss;
            public bool confirmed;
        }

        private readonly Dictionary<int, HostMissEntry> hostMisses = new Dictionary<int, HostMissEntry>();
        private readonly HashSet<int> hostConfirmLogged = new HashSet<int>();
        private readonly HashSet<long> clientFailureLogged = new HashSet<long>();
        internal readonly Dictionary<int, uint> failedMajorRevisions = new Dictionary<int, uint>();

        internal int HostTrackedCount { get { return hostMisses.Count; } }

        internal void Reset()
        {
            hostMisses.Clear();
            hostConfirmLogged.Clear();
            failedMajorRevisions.Clear();
            clientFailureLogged.Clear();
        }

        internal void ClearHostMiss(int id)
        {
            hostMisses.Remove(id);
        }

        internal void ClearAllHostMisses()
        {
            hostMisses.Clear();
        }

        internal bool RecordHostMiss(int id, byte kind, float now, bool kindWarm,
            bool budgetBlocked, bool didRebuild, long rebuildSeq)
        {
            if (id <= 0 || budgetBlocked || !kindWarm) return false;
            HostMissEntry entry;
            if (!hostMisses.TryGetValue(id, out entry))
            {
                if (hostMisses.Count >= MaxTrackedEntries) hostMisses.Clear();
                hostMisses[id] = new HostMissEntry
                {
                    kind = kind,
                    firstMissAt = now,
                    firstRebuildSeq = rebuildSeq,
                    misses = 1,
                    sawRebuildAfterFirstMiss = false,
                    confirmed = false
                };
                return false;
            }
            if (entry.confirmed) return true;
            entry.misses++;
            if (didRebuild || rebuildSeq > entry.firstRebuildSeq)
                entry.sawRebuildAfterFirstMiss = true;
            if (entry.misses >= HostConfirmMissMinCount
                && (now - entry.firstMissAt) >= HostTransientMissGraceSeconds
                && entry.sawRebuildAfterFirstMiss)
            {
                entry.confirmed = true;
            }
            hostMisses[id] = entry;
            return entry.confirmed;
        }

        internal bool TryConsumeHostConfirmLog(int id)
        {
            if (hostConfirmLogged.Count >= MaxConfirmLogsPerFloor) return false;
            return hostConfirmLogged.Add(id);
        }

        internal bool HostMissConfirmed(int id)
        {
            HostMissEntry entry;
            return hostMisses.TryGetValue(id, out entry) && entry.confirmed;
        }

        internal bool TryConsumeClientFailureLog(long key)
        {
            return clientFailureLogged.Count < MaxConfirmLogsPerFloor && clientFailureLogged.Add(key);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly EnvironmentIdentityStormCore environmentIdentityStorm = new EnvironmentIdentityStormCore();

        partial void ResetEnvironmentIdentityStorm()
        {
            environmentIdentityStorm.Reset();
        }

        partial void SyncHostEnvironmentMissesOnEmptyCache()
        {
            if (environmentIdentityStorm.HostTrackedCount > 0
                && environmentState.environmentIndexMissingUntil.Count == 0)
            {
                environmentIdentityStorm.ClearAllHostMisses();
            }
        }

        partial void NoteHostEnvironmentResolveFound(int id)
        {
            environmentIdentityStorm.ClearHostMiss(id);
        }

        partial void NoteHostEnvironmentResolveMiss(int id, byte kind, Vector2 position, bool didRebuild, ref float missingUntil)
        {
            if (IsClient || kind < EnvironmentMinor || kind > EnvironmentObject) return;
            bool kindWarm = kind < environmentState.environmentKindWarm.Length
                && environmentState.environmentKindWarm[kind];
            if (!environmentIdentityStorm.RecordHostMiss(id, kind, Time.unscaledTime,
                kindWarm, false, didRebuild, environmentState.environmentIndexRebuilds))
                return;
            missingUntil = Time.unscaledTime + UnknownBreakableCooldownSeconds;
            if (environmentIdentityStorm.TryConsumeHostConfirmLog(id))
            {
                float nearest = environmentState.environmentResolveNearestX1000 < 0
                    ? -1f : environmentState.environmentResolveNearestX1000 / 1000f;
                LogBoth("ENV-HOST-MISSING-CONFIRMED id=" + id + " kind=" + kind
                    + " pos=(" + position.x.ToString("0.#") + "," + position.y.ToString("0.#") + ")"
                    + " listLive=" + environmentState.environmentResolveListLive
                    + " nearest=" + (nearest < 0f ? "none" : nearest.ToString("0.###"))
                    + " rebuilds=" + environmentState.environmentIndexRebuilds);
            }
        }
    }
}
