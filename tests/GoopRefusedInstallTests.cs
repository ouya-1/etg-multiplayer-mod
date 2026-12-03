// #852: the runner extracts actual report/install/request/repair/Begin/cleanup methods.
// Native writes and coverage readings are seeded boundary data, never simulated success.
// Unity, definition fingerprint/catalog, SendWorldPacket/SDK and diagnostics are explicit
// stubs. Full GoopWire, Protocol, ReliableStream and Transport are compiled unchanged.
// Full ClearGoopState/floor-change, host delivery, native frequency and pixels are NOTRUN.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime, realtimeSinceStartup;
        public static int frameCount;
    }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
}
public class GoopDefinition { }
public class DeadlyDeadlyGoopManager { public sealed class GoopPositionData { } }
public struct IntVector2 { public int x, y; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        const ulong FixtureDefinitionFingerprint = 19UL;
        bool sessionStarted = true;
        uint sessionEpoch = 1;
        bool IsClient { get { return true; } }
        int myFloor = 3;
        PeerHandle manualPeer = new PeerHandle { id = 1 };
        object currentFloorDescriptor = new object(), clientLoadingFloor;
        static readonly IEqualityComparer<IntVector2> GoopCellComparer = EqualityComparer<IntVector2>.Default;
        bool pendingStartSeen;
        float followLoadTimer = -1f;
        // Goop definition list and snapshot/deferred flags come from real field slices.
        readonly List<byte[]> sent = new List<byte[]>();
        readonly List<string> logs = new List<string>();
        int GoopInstallQueued { get { return 0; } } // native queue boundary: report stage drained
        ulong GoopDefinitionTableFingerprint() { return FixtureDefinitionFingerprint; }
        void SendWorldPacket(byte[] packet, PeerHandle target) { sent.Add(packet); } // SDK boundary
        SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)
        { sent.Add(packet); return SendResult.Sent; } // current normal-repair SDK boundary
        void LogBoth(string text) { logs.Add(text); }
        int GoopBaselineGcCount() { return 0; }
        void GoopBaselineRecordInstallSample(float ms, int frame, int batches, int cells,
            int extras, int gcDelta) { }
        void GoopBaselineLogInstallSamples() { }
        void TryGoopBaselineWarmUp() { throw new Exception("NOTRUN native warmup"); }
        bool GoopBaselineCommitStep() { throw new Exception("NOTRUN native commit"); }
        void GoopBaselineCompleteCommit() { throw new Exception("NOTRUN native commit completion"); }
        void GoopBaselineManifestSweepStep() { throw new Exception("NOTRUN native manifest sweep"); }
        void GoopBaselineDrainStep() { throw new Exception("NOTRUN native drain"); }
        void GoopBaselineSweepStep() { throw new Exception("NOTRUN native sweep"); }
        void GoopBaselineCoverStep() { throw new Exception("NOTRUN native coverage"); }

        static int checks, failures;
        static void Check(bool value, string name)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        static EtgMultiplayerPlugin Client()
        {
            Time.unscaledTime = Time.realtimeSinceStartup = 10f;
            Time.frameCount = 1;
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.goopDefinitions.Add(new GoopDefinition());
            p.goopRequestedFloor = p.myFloor; // floor already requested; no unrelated first-floor wake-up
            return p;
        }
        static byte[] Begin(uint id)
        {
            return GoopWire.BuildBaselineBegin(id, 10u, 1, FixtureDefinitionFingerprint,
                100, ProtocolRevision, 42UL);
        }
        void AtReport()
        {
            HandleGoopBaselineBegin(Begin(7u));
            // The install driver/adapter is NOTRUN. Seed its measured report input and
            // retained assembly/claim, then execute the real Tick -> Report transition.
            clientGoopBaselineParts[1L] = new GoopBaselineChunk();
            clientGoopBaselineReceivedCells = 100u;
            clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
            clientGoopBaselineInstallId = goopBaselineClaimId = 7u;
            clientGoopBaselineInstallExpected = clientGoopBaselineInstallSeen = 100L;
            clientGoopBaselineInstallWritten = 91L;
            goopBaselineClaimWanted = 100L;
            goopBaselineClaimCovered = 91L;
            goopBaselineClaimAcceptedRemoved = 9L;
            goopBaselineClaim = new Dictionary<DeadlyDeadlyGoopManager, Dictionary<IntVector2, float>>();
            goopBaselineClaim[new DeadlyDeadlyGoopManager()] = new Dictionary<IntVector2, float>();
            clientGoopBaselineHash = 12345u;
            goopBaselineInstalledCells = 123L;
            goopBaselineClaimFirstWriteAt = 9f;
            goopBaselineClaimLastWriteAt = 10f;
            goopBaselineInstallStage = GoopBaselineStageReport;
        }
        bool IsRequest(int index, byte want)
        {
            if (index < 0 || index >= sent.Count) return false;
            ushort floor;
            uint cut;
            byte actualWant;
            GoopWireError error;
            return GoopWire.TryReadRequest(sent[index], ProtocolRevision, out floor, out cut,
                out actualWant, out error) && floor == 3 && cut == 0u && actualWant == want;
        }
        static void Criteria()
        {
            Check(GoopBaselineBudgetMath.RemovedCap(100) == 8
                && GoopBaselineBudgetMath.RemovedCap(450) == 9, "existing-removal-cap-minimum-and-two-percent");
            Check(GoopBaselineBudgetMath.ClaimInstalled(true, 0, 100, 100, 80, 12, 8, 100, false),
                "existing-success-covered-expired-and-at-cap-removal");
            Check(GoopBaselineBudgetMath.ClaimInstalled(true, 0, 101, 100, 100, 0, 0, 100, false),
                "existing-success-seen-at-least-expected");
            Check(!GoopBaselineBudgetMath.ClaimInstalled(false, 0, 100, 100, 100, 0, 0, 100, false),
                "existing-refusal-different-id");
            Check(!GoopBaselineBudgetMath.ClaimInstalled(true, 1, 100, 100, 100, 0, 0, 100, false),
                "existing-refusal-dropped");
            Check(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 99, 100, 100, 0, 0, 100, false),
                "existing-refusal-short-seen");
            Check(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 100, 100, 100, 0, 0, 100, true),
                "existing-refusal-missing-manager");
            Check(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 100, 100, 91, 0, 9, 100, false),
                "existing-refusal-removal-over-cap");
            Check(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 100, 100, 99, 0, 0, 100, false)
                && !GoopBaselineBudgetMath.ClaimInstalled(true, 0, 100, 100, 101, 0, 0, 100, false),
                "existing-refusal-coverage-must-be-exact");
        }
        public static int Main()
        {
            Criteria();
            EtgMultiplayerPlugin p = Client(); p.AtReport();
            p.TickGoopBaselineInstall();
            Check(p.goopBaselineClaimRefused && p.goopBaselineInstallStage == GoopBaselineStageIdle
                && p.goopBaselineClaimWanted == 100 && p.goopBaselineClaimAcceptedRemoved == 9
                && p.goopBaselineClaim != null && p.goopBaselineClaimRemovalCapExceeded,
                "refusal-retains-claim-and-stops-install");
            Check(p.clientGoopBaselineId == 0 && p.clientGoopBaselinePhase == GoopBaselinePhaseIdle
                && p.clientGoopBaselineParts.Count == 0 && p.clientGoopBaselineReceivedCells == 0,
                "refusal-releases-assembly-busy-and-repeat-parts");
            Check(p.sent.Count == 0 && p.goopBaselineApplied == 0 && p.goopBaselineAppliedReports == 0
                && p.goopBaselineInstalledCells == 123 && p.clientGoopBaselineVerifiedIds.Count == 0
                && p.goopCutApplied == 0, "refusal-no-applied-no-installed-credit-no-published-cut");
            Check(p.goopBaselineRequested && p.goopRepairPending && p.goopRepairReason == "baseline-install",
                "refusal-schedules-real-existing-request");
            p.TickGoopBaselineInstall();
            Check(p.goopBaselineInstallTimeouts == 1 && p.goopBaselineInstallTicksTotal == 1,
                "refused-install-tick-stops-without-repeating-report");
            p.TickGoopRepair();
            // The same fixture on fa921829 must compile, then fail this behavioral claim.
            Check(p.sent.Count == 1 && p.IsRequest(0,
                (byte)(GoopWire.RequestWantReplay | GoopWire.RequestWantBaseline)),
                "refused-install-repair-sends-baseline");
            p.TickGoopRequest(); p.TickGoopRepair();
            Check(p.sent.Count == 1, "recovery-no-same-tick-request-storm");
            p.HandleGoopBaselineBegin(Begin(7u));
            Check(p.clientGoopBaselineId == 7 && p.clientGoopBaselinePhase == GoopBaselinePhaseAwaitingParts
                && !p.goopBaselineClaimRefused && p.goopBaselineClaim == null
                && p.goopBaselineClaimWanted == 0 && !p.goopBaselineRequested,
                "same-id-new-begin-releases-refused-claim-and-resumes-assembly");
            p.clientGoopBaselineParts[1L] = new GoopBaselineChunk();
            p.HandleGoopBaselineBegin(Begin(7u));
            Check(p.clientGoopBaselineParts.Count == 1, "existing-duplicate-begin-retains-assembly");
            p.clientGoopBaselinePhase = GoopBaselinePhaseCommitting;
            p.HandleGoopBaselineBegin(Begin(7u));
            Check(p.clientGoopBaselinePhase == GoopBaselinePhaseCommitting,
                "existing-duplicate-begin-does-not-restart-commit");
            p.HandleGoopBaselineBegin(Begin(8u));
            Check(p.clientGoopBaselineId == 8 && p.clientGoopBaselineParts.Count == 0
                && p.clientGoopBaselinePhase == GoopBaselinePhaseAwaitingParts,
                "newer-begin-replaces-old-assembly");

            // Each actual report refusal must remain a refusal, not merely the pure predicate.
            for (int reason = 0; reason < 6; reason++)
            {
                p = Client(); p.AtReport();
                p.goopBaselineClaimCovered = 100; p.goopBaselineClaimAcceptedRemoved = 0;
                if (reason == 0) p.goopBaselineClaimId = 6;
                if (reason == 1) p.clientGoopBaselineInstallDropped = 1;
                if (reason == 2) p.clientGoopBaselineInstallSeen = 99;
                if (reason == 3) p.goopBaselineClaimManagerMissing = true;
                if (reason == 4) p.goopBaselineClaimCovered = 99;
                if (reason == 5) { p.goopBaselineClaimCovered = 91; p.goopBaselineClaimAcceptedRemoved = 9; }
                p.TickGoopBaselineInstall();
                Check(p.goopBaselineClaimRefused && p.sent.Count == 0 && p.goopBaselineApplied == 0
                    && p.goopBaselineAppliedReports == 0 && p.goopBaselineInstalledCells == 123
                    && p.clientGoopBaselineVerifiedIds.Count == 0, "real-report-refusal-no-success-" + reason);
            }

            p = Client(); p.AtReport(); p.goopSnapshotRequired = true;
            p.TickGoopBaselineInstall(); p.TickGoopRepair();
            Check(p.sent.Count == 1 && p.IsRequest(0, GoopWire.RequestWantBaseline),
                "snapshot-required-recovery-baseline-only-not-blocked-by-installing");
            p = Client(); p.AtReport(); p.RequestGoopBaseline("already-requested");
            p.goopBaselineRequestedAt = 9.5f;
            p.TickGoopBaselineInstall(); p.TickGoopRepair();
            Check(p.sent.Count == 1 && p.IsRequest(0, GoopWire.RequestWantReplay)
                && p.goopBaselineRequestedAt == 9.5f && p.goopBaselineRequestsSuppressed == 1,
                "refusal-preserves-already-armed-baseline-throttle");
            Time.unscaledTime = 10.499f; p.RequestGoopReplay("retry"); p.TickGoopRepair();
            Check(p.sent.Count == 1, "existing-repair-half-second-cadence");
            Time.unscaledTime = 11f; p.TickGoopRepair();
            Check(p.sent.Count == 2 && p.IsRequest(1,
                (byte)(GoopWire.RequestWantReplay | GoopWire.RequestWantBaseline))
                && p.goopBaselineRequestedAt == 11f, "existing-baseline-one-and-half-second-throttle");

            p = Client(); p.AtReport(); p.clientGoopBaselinePhase = GoopBaselinePhaseCommitting;
            Check(!p.GoopBaselineWantAllowed(10f), "existing-committing-busy-want-suppression");
            p.clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
            Check(!p.GoopBaselineWantAllowed(10f), "existing-installing-busy-want-suppression");
            p.RequestGoopBaseline("in-flight"); p.TickGoopRepair();
            Check(p.sent.Count == 0 && p.goopRepairPending,
                "existing-nonrefused-install-remains-busy-in-repair");

            p = Client(); p.AtReport();
            p.goopBaselineClaimCovered = 80; p.goopBaselineClaimAcceptedExpired = 12;
            p.goopBaselineClaimAcceptedRemoved = 8;
            p.TickGoopBaselineInstall();
            uint id, hash; ushort floor; int cells; GoopWireError error;
            bool applied = p.sent.Count == 1 && GoopWire.ValidateBaselineApplied(p.sent[0],
                ProtocolRevision, out id, out floor, out cells, out hash, out error);
            Check(applied && GoopWire.ReadUInt32(p.sent[0], 6) == 7u
                && GoopWire.ReadUInt16(p.sent[0], 10) == 3 && GoopWire.ReadInt32(p.sent[0], 12) == 100
                && GoopWire.ReadUInt32(p.sent[0], 16) == 12345u && p.goopBaselineApplied == 1
                && p.goopBaselineAppliedReports == 1 && p.goopCutApplied == 42UL
                && p.clientGoopBaselineId == 0 && p.clientGoopBaselinePhase == GoopBaselinePhaseIdle
                && p.goopBaselineClaim == null && !p.goopBaselineClaimRefused,
                "existing-success-reports-real-applied-and-releases-claim");
            Check(p.goopBaselineAcceptedExpiredTotal == 12 && p.goopBaselineAcceptedRemovedTotal == 8
                && p.clientGoopBaselineVerifiedIds.Contains(7u), "existing-success-accounting-and-verified-history");
            p.HandleGoopBaselineBegin(Begin(7u));
            Check(p.clientGoopBaselineId == 0 && p.goopBaselineRepeatsIgnored == 1,
                "existing-completed-begin-not-installed-twice");

            p = Client(); p.AtReport(); p.TickGoopBaselineInstall();
            p.AbandonGoopBaselineAssembly(); p.GoopBaselineReleaseClaim();
            Check(p.clientGoopBaselineId == 0 && p.clientGoopBaselineHash == 0
                && p.clientGoopBaselineFloor == 0 && p.clientGoopBaselineParts.Count == 0
                && p.clientGoopBaselineInstallId == 0 && p.clientGoopBaselineInstallExpected == 0
                && p.clientGoopBaselinePhase == GoopBaselinePhaseIdle && !p.goopBaselineClaimRefused
                && p.goopBaselineClaim == null && p.goopBaselineInstallStage == GoopBaselineStageIdle,
                "real-assembly-and-claim-reset-members-clear-refused-state");
            p.HandleGoopBaselineBegin(Begin(8u));
            Check(p.clientGoopBaselineId == 8 && p.clientGoopBaselinePhase == GoopBaselinePhaseAwaitingParts,
                "begin-after-real-cleanup-progresses");
            Console.WriteLine("NOTRUN full-ClearGoopState-floor-change host-send-delivery native-write-coverage-frequency Unity-Steam-pixels");
            Console.WriteLine("GOOP_REFUSED_INSTALL checks=" + checks + " failures=" + failures
                + " nativeBoundary=true sdkBoundary=true catalogBoundary=true");
            return failures == 0 ? 0 : 1;
        }
    }
}
