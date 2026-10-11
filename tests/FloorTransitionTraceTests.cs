using System;
using System.Collections.Generic;
using System.Globalization;

namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; public static int frameCount; }
}

namespace EtgMultiplayer
{
    internal static class WireSessionKey
    {
        public static string ShortId(Guid id) { return id.ToString("N").Substring(0, 8); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class FloorDescriptor { public uint epoch; public int generation; public string scene; }
        private bool IsClient = true, sessionStarted = true, pendingStartSeen;
        private Guid wireSessionId = Guid.Parse("12345678-1234-1234-1234-123456789abc");
        private int clientGenAuthFloor = 2, clientGenAuthReceived = 3, lastFollowedFloor = 1;
        private uint clientGenAuthEpoch = 9;
        private bool[] clientGenAuthChunks = new bool[8];
        private bool clientGenAuthComplete, ready, failDetails, failLog;
        private float followLoadTimer = 1.5f;
        private FloorDescriptor clientLoadingFloor, currentFloorDescriptor;
        private readonly List<string> logs = new List<string>();
        private int nativeSummaryReads;
        private string NativeGenerationTraceSummary() { nativeSummaryReads++; return "loader:yielded/pcNow=1/asyncDone=False"; }
        private bool ClientGenAuthorityReadyForFloor(int floor) { return ready && floor == clientGenAuthFloor; }
        private string NativeFloorReadyBreakdown(FloorDescriptor floor)
        {
            if (failDetails) throw new InvalidOperationException("detail failure");
            return "nativeScene=tt_castle loading=False input=False";
        }
        private void LogBoth(string line)
        {
            if (failLog) throw new InvalidOperationException("writer failure");
            logs.Add(line);
        }

        private static int checks;
        private static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("FAIL: " + name);
            checks++;
        }
        private static EtgMultiplayerPlugin Started()
        {
            UnityEngine.Time.realtimeSinceStartup = 10f;
            UnityEngine.Time.frameCount = 123;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.currentFloorDescriptor = new FloorDescriptor { epoch = 9, generation = 2, scene = "tt5" };
            p.BeginFloorTransitionTrace(p.currentFloorDescriptor);
            return p;
        }
        private string Last { get { return logs[logs.Count - 1]; } }
        public static int Main()
        {
            try
            {
                EtgMultiplayerPlugin p = Started();
                Check(p.logs.Count == 1 && p.Last.Contains("stage=descriptor-accepted"), "begin emits once");
                Check(p.Last.Contains("floor=2 epoch=9 wire=12345678 target=tt5"), "transition identity");
                Check(p.Last.Contains("frame=123 elapsed=0.000"), "frame and monotonic elapsed");
                Check(p.Last.Contains("chunks=3/8 snapshotComplete=False snapshotReady=False"), "partial snapshot");
                Check(p.Last.Contains("nativeScene=tt_castle"), "old native scene remains observable");
                Check(p.Last.Contains("stageElapsed=0.000") && p.Last.Contains("packetGateAge=unknown dispatchAge=unknown"),
                    "initial ages distinguish absent packets");
                Check(p.Last.Contains("nativeStages=[loader:yielded/pcNow=1/asyncDone=False]"), "native iterator state included");
                p.TraceFloorTransition("descriptor-accepted");
                Check(p.logs.Count == 1, "same stage throttled");
                Check(p.nativeSummaryReads == 1, "throttled trace does not inspect native state");
                p.TraceFloorTransition("snapshot-wait");
                Check(p.logs.Count == 2, "stage change immediate");
                UnityEngine.Time.realtimeSinceStartup = 14.99f;
                p.TraceFloorTransition("snapshot-wait");
                Check(p.logs.Count == 2, "interval below five seconds silent");
                UnityEngine.Time.realtimeSinceStartup = 15f;
                p.TraceFloorTransition("snapshot-wait");
                Check(p.logs.Count == 3 && p.Last.Contains("elapsed=5.000"), "five second heartbeat");
                Check(p.Last.Contains("stageElapsed=5.000"), "stage age survives heartbeat");

                p.TraceFloorTransitionPacket(0x21, FloorPacketTraceGate.Dispatch);
                p.TraceFloorTransitionPacket(0x21, FloorPacketTraceGate.Dispatch);
                p.TraceFloorTransitionPacket(0x22, FloorPacketTraceGate.Dispatch);
                foreach (FloorPacketTraceGate gate in new[] { FloorPacketTraceGate.PoseRoute, FloorPacketTraceGate.Epoch,
                    FloorPacketTraceGate.Wire, FloorPacketTraceGate.Floor, FloorPacketTraceGate.Source })
                    p.TraceFloorTransitionPacket(0x23, gate);
                p.TraceFloorTransition("native-invoke");
                Check(p.Last.Contains("dispatch=3,poseRoute=1,rejectEpoch=1,rejectWire=1,rejectFloor=1,rejectSource=1"),
                    "distinct packet gate counts");
                Check(p.Last.Contains("dispatchTypes=[21:2,22:1]"), "only dispatch gets type counts");
                Check(p.Last.Contains("stageElapsed=0.000"), "stage age resets on change");
                UnityEngine.Time.realtimeSinceStartup = 17f;
                p.TraceFloorTransitionPacket(0x23, FloorPacketTraceGate.Epoch);
                UnityEngine.Time.realtimeSinceStartup = 18f;
                p.TraceFloorTransition("packet-ages");
                Check(p.Last.Contains("packetGateAge=1.000 dispatchAge=3.000"), "rejected traffic does not refresh dispatch age");
                p.clientGenAuthComplete = true;
                p.TraceFloorTransition("native-wait");
                Check(p.Last.Contains("snapshotComplete=True snapshotReady=False"), "complete is not ready");
                p.ready = true;
                p.TraceFloorTransition("native-ready");
                Check(p.Last.Contains("snapshotReady=True"), "snapshot ready reported");
                p.TraceFloorTransition("ready-send-attempt", true);
                Check(!p.floorTransitionTraceActive && p.Last.Contains("terminal=True"), "terminal closes trace");
                int count = p.logs.Count;
                p.TraceFloorTransition("reset", true);
                p.TraceFloorTransitionPacket(0x21, FloorPacketTraceGate.Dispatch);
                Check(p.logs.Count == count && p.floorTransitionGates[0] == 3, "terminal stops logging and counting");

                p = Started();
                p.TraceFloorTransitionPacket(1, FloorPacketTraceGate.Dispatch);
                p.BeginFloorTransitionTrace(new FloorDescriptor { epoch = 10, generation = 3, scene = "tt_mines" });
                Check(p.logs[1].Contains("floor=2 epoch=9") && p.logs[1].Contains("stage=superseded")
                    && p.logs[1].Contains("dispatch=1"), "superseded transition retains identity and totals");
                Check(p.Last.Contains("floor=3 epoch=10") && p.Last.Contains("dispatch=0")
                    && p.Last.Contains("line=1"), "new transition resets counts and cap");
                Check(p.Last.Contains("packetGateAge=unknown dispatchAge=unknown"), "new transition resets packet ages");
                p.TraceFloorTransition("reset", true);
                Check(!p.floorTransitionTraceActive && p.Last.Contains("stage=reset"), "reset closes trace");

                p = Started();
                for (int i = 0; i < 100; i++) p.TraceFloorTransition("blocker" + i);
                Check(p.logs.Count == 64, "bounded nonterminal lines");
                Check(p.nativeSummaryReads == 64, "capped trace does not inspect native state");
                p.TraceFloorTransitionPacket(0x22, FloorPacketTraceGate.Dispatch);
                p.TraceFloorTransition("ready-send-attempt", true);
                Check(p.logs.Count == 65 && p.Last.Contains("dispatch=1"), "terminal slot survives cap with current totals");
                p = Started();
                for (int i = 0; i < 256; i++) p.TraceFloorTransitionPacket((byte)i, FloorPacketTraceGate.Dispatch);
                p.TraceFloorTransition("all-types");
                Check(p.Last.Contains("omittedTypes=240") && !p.Last.Contains("10:1"), "type output bounded");
                p.floorTransitionGates[0] = uint.MaxValue;
                p.floorTransitionDispatch[1] = uint.MaxValue;
                p.TraceFloorTransitionPacket(1, FloorPacketTraceGate.Dispatch);
                Check(p.floorTransitionGates[0] == uint.MaxValue && p.floorTransitionDispatch[1] == uint.MaxValue,
                    "packet counters saturate");
                p.clientGenAuthChunks = null;
                Check(p.FloorTransitionMissingChunks() == " missingChunks=unknown", "absent snapshot is unknown");
                p.clientGenAuthChunks = new bool[] { true, false, true, false };
                Check(p.FloorTransitionMissingChunks() == " missingChunks=2 missingFirst8=[1,3]", "missing chunk indices are exact");
                p.clientGenAuthChunks = new bool[12];
                Check(p.FloorTransitionMissingChunks() == " missingChunks=12 missingFirst8=[0,1,2,3,4,5,6,7]",
                    "missing chunk output bounded");
                p.clientGenAuthChunks = new bool[] { true, true };
                Check(p.FloorTransitionMissingChunks() == " missingChunks=0 missingFirst8=[]", "complete snapshot has no missing chunks");
                Check(FloorTransitionAge(-1f) == "unknown" && FloorTransitionAge(float.NaN) == "unknown"
                    && FloorTransitionAge(float.PositiveInfinity) == "unknown" && FloorTransitionAge(999f) == "unknown",
                    "invalid ages remain unknown");
                p.failDetails = true;
                p.TraceFloorTransition("detail-failed");
                Check(p.Last.Contains("detailError=InvalidOperationException"), "detail failure still logs stage");
                p.failLog = true;
                p.TraceFloorTransition("writer-failed", true);
                Check(!p.floorTransitionTraceActive, "writer failure cannot escape or retain active trace");

                foreach (int mode in new[] { 0, 1, 2 })
                {
                    p = new EtgMultiplayerPlugin();
                    p.IsClient = mode != 0;
                    p.sessionStarted = mode != 1;
                    p.BeginFloorTransitionTrace(mode == 2 ? null : new FloorDescriptor());
                    p.TraceFloorTransitionPacket(1, FloorPacketTraceGate.Dispatch);
                    Check(p.logs.Count == 0 && p.floorTransitionGates[0] == 0, "inactive trace " + mode);
                }
                CultureInfo previous = CultureInfo.CurrentCulture;
                try
                {
                    System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                    p = Started();
                    Check(p.Last.Contains("followDelay=1.500") && p.Last.Contains("elapsed=0.000"), "invariant numeric fields");
                    UnityEngine.Time.realtimeSinceStartup = 10.25f;
                    Check(FloorTransitionAge(10f) == "0.250", "invariant diagnostic age");
                }
                finally { System.Threading.Thread.CurrentThread.CurrentCulture = previous; }
                Console.WriteLine("FLOOR_TRANSITION_TRACE_PASS checks=" + checks);
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
        }
    }
}
