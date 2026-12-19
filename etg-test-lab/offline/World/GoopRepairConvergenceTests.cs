// Offline convergence suite (#253): the extracted product members run against fixture boundaries
// only (native / transport / log stand-ins).  No Unity native method body, no EtG process and no
// game assembly executes here; this qualifies the repair *policy*, not the native install path.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public static class Time { public static float unscaledTime; }
}
public class GameManager { public static GameManager Instance = new GameManager(); public bool IsLoadingLevel; }
public class GoopDefinition { }

namespace EtgMultiplayer
{
    public struct PeerHandle { }
    // Bound value: the runner checks the product's own revision is 139 before compiling, so the
    // request builder here is called with exactly the revision the shipping wire uses (#254 raised
    // 138 -> 139; #332 boss music raised 139 -> 140 without changing the Goop wire).
    static class WireProtocol { public const byte Revision = 140; }

    partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        bool hosting, sessionStarted = true;
        bool IsClient { get { return !hosting && sessionStarted; } }
        uint sessionEpoch = 1;
        int myFloor = 3;
        PeerHandle manualPeer;
        readonly List<byte[]> sent = new List<byte[]>();
        void LogBoth(string text) { }
        void SendWorldPacket(byte[] packet, PeerHandle target) { sent.Add(packet); }
        void TickGoopBaselineWatchdog() { }
        GoopDefinition GoopDefinitionByIndex(ushort index) { return null; }

        ulong goopNextExpectedOpId = 1UL, goopCutApplied, appliedGoopOpPrefix;
        readonly HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        readonly Queue<ulong> appliedGoopOpOrder = new Queue<ulong>();
        readonly List<ulong> goopUnresolvedOpIds = new List<ulong>();
        readonly Dictionary<ulong, byte> goopUnresolvedAsks = new Dictionary<ulong, byte>();
        long goopUnresolvedDropped, goopExpiredReplaySettled, goopReplayRequests, goopGapDetected;
        bool goopRepairPending, goopSnapshotRequired, goopDeferredPrompt;
        readonly EtgMultiplayerGoopState goopState = new EtgMultiplayerGoopState();
        float goopRepairNextAt, goopDiagAt;
        string goopRepairReason = "";
        int goopRepairNoProgress, goopRepairSnapshotWait, goopRepairStalls, goopRepairSigCount;
        long goopRepairLastCut, goopRepairStallEvents, goopRepairAskMax, goopRepairAskCapped, goopRepairWaits,
            goopRepairEscalations, goopRepairStallToAskMaxMs, goopRepairBaselineAckWhileBusy,
            goopBaselineRequestsSuppressed, goopBaselineEscalations, goopExpiredDistinctIds,
            goopDefinitionNeedEpisodes, goopDefinitionAsks;
        ulong goopRepairSigLowest, goopRepairSigExpected;
        uint goopRepairSigCut;
        float goopRepairStallAt = -1f;
        // C11: stall/wait diagnostics are edge-triggered now; the fixture carries the guards.
        bool goopRepairStallLogged, goopRepairWaitLogged;
        bool goopDefinitionTableNeed;
        long goopDefinitionShapeSeen;
        float goopDefinitionNeedAt = -1000f;
        bool goopRepairResidualPending;
        int goopRepairResidualFloor, goopRepairResidualEpoch, goopRepairResidualUnresolved;
        uint goopRepairResidualCut, goopRepairResidualWire;
        ulong goopRepairResidualExpected;
        long goopRepairResidualFloorEnds, goopRepairResidualTeardowns;

        static int checks, failures;
        static void Check(bool ok, string name) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
        static bool HasBit(byte[] packet, byte bit)
        {
            // BuildRequest layout: magic(4) type(1) revision(1) floor(2) cut(4) want(1) reserved(1).
            return packet != null && packet.Length == 14 && (packet[12] & bit) != 0;
        }
        static EtgMultiplayerPlugin Client()
        {
            Time.unscaledTime = 1f;
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.hosting = false; p.sessionStarted = true; p.sessionEpoch = 1; p.myFloor = 3;
            return p;
        }
        byte[] LastSent() { return sent.Count == 0 ? null : sent[sent.Count - 1]; }
        void Gap(ulong id) { goopUnresolvedOpIds.Add(id); goopRepairPending = true; }

        public static int Main()
        {
            // 1) progress first: the replay channel asks, nothing escalates, no give-up path exists.
            EtgMultiplayerPlugin p = Client();
            p.Gap(5);
            p.TickGoopRepair();
            Check(p.sent.Count == 1 && HasBit(p.LastSent(), GoopWire.RequestWantReplay)
                && !HasBit(p.LastSent(), GoopWire.RequestWantBaseline), "repair-first-ask-is-replay");
            Check(p.goopRepairAskMax == 1 && p.goopRepairAskCapped == 0 && p.goopRepairEscalations == 0,
                "repair-first-ask-uncapped-and-unscaled");

            // 2) no progress across GoopRepairNoProgressLimit attempts -> baseline-only escalation.
            Time.unscaledTime = 1.5f;
            p.TickGoopRepair();
            Check(p.sent.Count == 2 && HasBit(p.LastSent(), GoopWire.RequestWantReplay)
                && p.goopRepairEscalations == 0, "repair-second-ask-still-replay");
            Check(p.goopRepairAskMax == GoopRepairAskPerIdCap, "repair-per-id-ask-max-at-cap");
            Time.unscaledTime = 2f;
            p.TickGoopRepair();
            Check(p.sent.Count == 3 && HasBit(p.LastSent(), GoopWire.RequestWantBaseline)
                && !HasBit(p.LastSent(), GoopWire.RequestWantReplay), "repair-no-progress-asks-cells-only");
            Check(p.goopRepairEscalations == 1 && p.goopState.goopBaselineRequested, "repair-escalates-instead-of-giving-up");
            Check(p.goopRepairAskMax <= GoopRepairAskPerIdCap, "repair-ask-max-bounded");

            // 3) in-flight snapshot: Installing/Committing suppress, AwaitingParts still may re-ask.
            p = Client();
            p.Gap(7);
            p.goopState.ArmKeepingThrottle();
            p.clientGoopBaselineId = 42;
            p.clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
            p.TickGoopRepair();
            Check(p.sent.Count == 0 && p.goopRepairBaselineAckWhileBusy == 1, "repair-installing-suppresses-ask");
            Time.unscaledTime = 1.5f;
            p.clientGoopBaselinePhase = GoopBaselinePhaseCommitting;
            p.TickGoopRepair();
            Check(p.sent.Count == 0 && p.goopRepairBaselineAckWhileBusy == 2, "repair-committing-suppresses-ask");
            p.clientGoopBaselinePhase = GoopBaselinePhaseAwaitingParts;
            Time.unscaledTime = 3.1f;
            p.TickGoopRepair();
            Check(p.sent.Count == 1 && HasBit(p.LastSent(), GoopWire.RequestWantBaseline)
                && !HasBit(p.LastSent(), GoopWire.RequestWantReplay), "repair-awaiting-parts-may-re-ask");

            // 4) the definitions want bit is evidence-driven and consumed on use.
            p = Client();
            Check(p.GoopDefinitionWant() == 0, "definitions-want-off-without-evidence");
            p.NoteGoopDefinitionNeed();
            p.NoteGoopDefinitionNeed();
            Check(p.goopDefinitionNeedEpisodes == 1, "definitions-need-debounced");
            Time.unscaledTime = 5f;
            p.NoteGoopDefinitionNeed();
            Check(p.goopDefinitionNeedEpisodes == 2, "definitions-need-new-episode-after-debounce");
            Check(p.GoopDefinitionWant() == GoopWire.RequestWantDefinitions && p.goopDefinitionAsks == 1,
                "definitions-want-rides-once");
            Check(p.GoopDefinitionWant() == 0 && p.goopDefinitionAsks == 1, "definitions-want-consumed-on-use");

            // 5) a floor-end residual is reported on the next floor only, and only when holes remain.
            p = Client();
            p.goopRepairResidualPending = true;
            p.goopRepairResidualFloor = 3;
            p.goopRepairResidualUnresolved = 2;
            p.myFloor = 3;
            p.CheckGoopRepairResidual();
            Check(p.goopRepairResidualFloorEnds == 0 && p.goopRepairResidualPending, "residual-not-counted-same-floor");
            p.myFloor = 4;
            p.CheckGoopRepairResidual();
            Check(p.goopRepairResidualFloorEnds == 1 && !p.goopRepairResidualPending, "residual-counted-on-next-floor");
            p = Client();
            p.CheckGoopRepairResidual();
            Check(p.goopRepairResidualFloorEnds == 0 && p.goopRepairResidualTeardowns == 0,
                "no-residual-no-report");

            // 6) the settled path drops the snapshot want when nothing is missing anymore.
            p = Client();
            p.goopState.ArmKeepingThrottle();
            p.goopSnapshotRequired = false;
            p.GoopRepairSettled();
            Check(!p.goopState.goopBaselineRequested && p.goopRepairNoProgress == 0 && p.goopRepairSnapshotWait == 0,
                "settled-clears-baseline-want");

            Console.WriteLine("GOOP_REPAIR_CONVERGENCE checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
