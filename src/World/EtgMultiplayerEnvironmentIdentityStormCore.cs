using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    // Pure, bounded state machine distinguishing transient index-not-ready from
    // confirmed floor-scoped identity mismatch on both Host and Client.
    internal sealed class EnvironmentIdentityStormCore
    {
        internal const float HostTransientMissGraceSeconds = 1.5f;
        internal const int HostConfirmMissMinCount = 2;
        internal const float ClientFirstFailureBackoffSeconds = 4.0f;
        internal const int ClientConfirmUnknownFailures = 2;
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
        private readonly Dictionary<long, int> clientBreakableFailures = new Dictionary<long, int>();
        private readonly HashSet<long> clientConvergedLogged = new HashSet<long>();
        private long lastObservedUnknownAckCount;

        internal int HostTrackedCount { get { return hostMisses.Count; } }
        internal int ClientTrackedCount { get { return clientBreakableFailures.Count; } }

        internal void Reset()
        {
            hostMisses.Clear();
            hostConfirmLogged.Clear();
            clientBreakableFailures.Clear();
            clientConvergedLogged.Clear();
            lastObservedUnknownAckCount = 0;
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

        internal bool ConsumeHostConfirmedUnknownAck(long currentUnknownAckCount)
        {
            if (currentUnknownAckCount > lastObservedUnknownAckCount)
            {
                lastObservedUnknownAckCount = currentUnknownAckCount;
                return true;
            }
            return false;
        }

        internal int RecordClientBreakableFailure(long key, byte kind, byte minorKind, float now,
            bool hostConfirmedUnknown, out float cooldownUntil, out bool shouldTryDecorativeLocalResolve)
        {
            int failures;
            clientBreakableFailures.TryGetValue(key, out failures);
            failures++;
            if (clientBreakableFailures.ContainsKey(key) || clientBreakableFailures.Count < MaxTrackedEntries)
                clientBreakableFailures[key] = failures;
            if (failures < ClientConfirmUnknownFailures)
            {
                cooldownUntil = now + ClientFirstFailureBackoffSeconds;
                shouldTryDecorativeLocalResolve = false;
            }
            else
            {
                cooldownUntil = float.PositiveInfinity;
                shouldTryDecorativeLocalResolve = hostConfirmedUnknown && kind == minorKind;
            }
            return failures;
        }

        internal void ClearClientBreakableFailure(long key)
        {
            clientBreakableFailures.Remove(key);
        }

        internal bool TryConsumeClientConvergedLog(long key)
        {
            if (clientConvergedLogged.Count >= MaxConfirmLogsPerFloor) return false;
            return clientConvergedLogged.Add(key);
        }

        internal static bool ShouldAllowLocalDecorativeBreak(bool isDecorativeOnly, bool isBroken,
            bool onlyBrokenByCode, bool explodesOnBreak, bool goopsOnBreak, bool dropCoins,
            bool canSpawnFairy, bool isKickable)
        {
            return isDecorativeOnly
                && !isBroken
                && !onlyBrokenByCode
                && !explodesOnBreak
                && !goopsOnBreak
                && !dropCoins
                && !canSpawnFairy
                && !isKickable;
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
            missingUntil = float.PositiveInfinity;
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

        partial void ClearClientKnownUnknownBreakableOnAuthoritativeLive(byte kind, int id, long key)
        {
            environmentState.clientKnownUnknownBreakables.Remove(key);
            environmentIdentityStorm.ClearClientBreakableFailure(key);
        }

        partial void RecordClientBreakableFailureEscalation(byte[] packet, int id, byte kind, long key, ref bool handled)
        {
            handled = true;
            bool hostConfirmedUnknown = environmentIdentityStorm.ConsumeHostConfirmedUnknownAck(
                environmentState.environmentRequestUnknown);
            float cooldownUntil;
            bool tryDecorativeLocalResolve;
            int failures = environmentIdentityStorm.RecordClientBreakableFailure(
                key, kind, EnvironmentMinor, Time.unscaledTime, hostConfirmedUnknown,
                out cooldownUntil, out tryDecorativeLocalResolve);
            if (environmentState.clientKnownUnknownBreakables.ContainsKey(key)
                || environmentState.clientKnownUnknownBreakables.Count < EnvironmentIdentityStormCore.MaxTrackedEntries)
            {
                environmentState.clientKnownUnknownBreakables[key] = cooldownUntil;
            }
            if (!float.IsPositiveInfinity(cooldownUntil)) return;
            bool resolvedLocally = false;
            string prefabName = "?";
            string roomName = "?";
            Vector2 pos = packet != null && packet.Length >= 24
                ? new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20))
                : Vector2.zero;
            MinorBreakable exactMinor = tryDecorativeLocalResolve ? FindExactMinorBreakableForLocalConvergence(id) : null;
            if (exactMinor != null)
            {
                prefabName = exactMinor.name ?? "?";
                RoomHandler room = exactMinor.transform != null ? exactMinor.transform.position.GetAbsoluteRoom() : null;
                if (room != null) roomName = RoomName(room);
                if (EnvironmentIdentityStormCore.ShouldAllowLocalDecorativeBreak(
                    exactMinor.IsDecorativeOnly, exactMinor.IsBroken, exactMinor.OnlyBrokenByCode,
                    exactMinor.explodesOnBreak, exactMinor.goopsOnBreak, exactMinor.dropCoins,
                    exactMinor.canSpawnFairy, FindKickable(exactMinor) != null))
                {
                    environmentState.replayQueue.BeginEnvironmentReplay();
                    try
                    {
                        exactMinor.Break();
                        resolvedLocally = exactMinor.IsBroken;
                    }
                    catch (Exception e)
                    {
                        EnvironmentLogThrottled("decorative-local-break",
                            "Local decorative convergence failed id=" + id + ": " + e.Message);
                    }
                    finally
                    {
                        environmentState.replayQueue.EndEnvironmentReplay();
                    }
                }
            }
            if (environmentIdentityStorm.TryConsumeClientConvergedLog(key))
            {
                LogBoth("ENV-MISMATCH-CONVERGED id=" + id + " kind=" + kind
                    + " name=" + prefabName
                    + " pos=(" + pos.x.ToString("0.#") + "," + pos.y.ToString("0.#") + ")"
                    + " room=" + roomName
                    + " failures=" + failures
                    + " reason=" + (hostConfirmedUnknown ? "host-unknown" : "expired")
                    + " localDecorativeBreak=" + (resolvedLocally ? 1 : 0));
            }
        }

        private MinorBreakable FindExactMinorBreakableForLocalConvergence(int id)
        {
            if (id <= 0) return null;
            Component indexed;
            if (environmentState.environmentIndex.TryGetValue(id, out indexed))
            {
                MinorBreakable indexedMinor = indexed as MinorBreakable;
                if (indexedMinor != null && EnvironmentId(EnvironmentMinor, indexedMinor) == id)
                    return indexedMinor;
            }
            for (int i = 0; i < environmentState.minorList.Count; i++)
            {
                MinorBreakable candidate = environmentState.minorList[i];
                if (candidate != null && EnvironmentId(EnvironmentMinor, candidate) == id)
                    return candidate;
            }
            return null;
        }
    }
}
