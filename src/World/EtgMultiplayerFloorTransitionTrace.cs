using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum FloorPacketTraceGate { Dispatch, PoseRoute, Epoch, Wire, Floor, Source }

        private sealed class FloorTransitionTraceState
        {
            internal bool floorTransitionTraceActive;
            internal uint floorTransitionTraceEpoch;
            internal int floorTransitionTraceFloor, floorTransitionTraceLines;
            internal float floorTransitionTraceStarted, floorTransitionTraceNextLog;
            internal float floorTransitionStageStarted, floorTransitionLastPacket = -1f, floorTransitionLastDispatch = -1f;
            internal string floorTransitionTraceStage, floorTransitionTraceWire, floorTransitionTraceScene;
            internal readonly uint[] floorTransitionDispatch = new uint[256];
            internal readonly uint[] floorTransitionGates = new uint[6];
        }

        private readonly FloorTransitionTraceState floorTraceState = new FloorTransitionTraceState();

        private void BeginFloorTransitionTrace(FloorDescriptor floor)
        {
            TraceFloorTransition("superseded", true);
            if (!IsClient || !sessionStarted || floor == null) return;
            Array.Clear(floorTraceState.floorTransitionDispatch, 0, floorTraceState.floorTransitionDispatch.Length);
            Array.Clear(floorTraceState.floorTransitionGates, 0, floorTraceState.floorTransitionGates.Length);
            floorTraceState.floorTransitionTraceEpoch = floor.epoch;
            floorTraceState.floorTransitionTraceFloor = floor.generation;
            floorTraceState.floorTransitionTraceScene = floor.scene;
            floorTraceState.floorTransitionTraceWire = WireSessionKey.ShortId(wireSessionId);
            floorTraceState.floorTransitionTraceStarted = Time.realtimeSinceStartup;
            floorTraceState.floorTransitionStageStarted = floorTraceState.floorTransitionTraceStarted;
            floorTraceState.floorTransitionLastPacket = floorTraceState.floorTransitionLastDispatch = -1f;
            floorTraceState.floorTransitionTraceNextLog = 0f;
            floorTraceState.floorTransitionTraceLines = 0;
            floorTraceState.floorTransitionTraceStage = null;
            floorTraceState.floorTransitionTraceActive = true;
            TraceFloorTransition("descriptor-accepted");
        }

        // Counts admission to a handler, never successful application to a native object.
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate)
        {
            if (!floorTraceState.floorTransitionTraceActive) return;
            floorTraceState.floorTransitionLastPacket = Time.realtimeSinceStartup;
            if (gate == FloorPacketTraceGate.Dispatch) floorTraceState.floorTransitionLastDispatch = floorTraceState.floorTransitionLastPacket;
            int index = (int)gate;
            if (floorTraceState.floorTransitionGates[index] < uint.MaxValue) floorTraceState.floorTransitionGates[index]++;
            if (gate == FloorPacketTraceGate.Dispatch && floorTraceState.floorTransitionDispatch[type] < uint.MaxValue)
                floorTraceState.floorTransitionDispatch[type]++;
        }

        private string FloorTransitionTrafficSummary()
        {
            StringBuilder text = new StringBuilder("rxCumulative=[dispatch=");
            text.Append(floorTraceState.floorTransitionGates[0]).Append(",poseRoute=").Append(floorTraceState.floorTransitionGates[1]);
            text.Append(",rejectEpoch=").Append(floorTraceState.floorTransitionGates[2]);
            text.Append(",rejectWire=").Append(floorTraceState.floorTransitionGates[3]);
            text.Append(",rejectFloor=").Append(floorTraceState.floorTransitionGates[4]);
            text.Append(",rejectSource=").Append(floorTraceState.floorTransitionGates[5]).Append("] dispatchTypes=[");
            int shown = 0, omitted = 0;
            for (int i = 0; i < floorTraceState.floorTransitionDispatch.Length; i++)
            {
                if (floorTraceState.floorTransitionDispatch[i] == 0) continue;
                if (shown == 16) { omitted++; continue; }
                if (shown++ != 0) text.Append(',');
                text.Append(i.ToString("X2", CultureInfo.InvariantCulture)).Append(':').Append(floorTraceState.floorTransitionDispatch[i]);
            }
            return text.Append("] omittedTypes=").Append(omitted)
                .Append(" packetGateAge=").Append(FloorTransitionAge(floorTraceState.floorTransitionLastPacket))
                .Append(" dispatchAge=").Append(FloorTransitionAge(floorTraceState.floorTransitionLastDispatch)).ToString();
        }

        private static string FloorTransitionAge(float observedAt)
        {
            float age = Time.realtimeSinceStartup - observedAt;
            return observedAt < 0f || age < 0f || float.IsNaN(age) || float.IsInfinity(age)
                ? "unknown" : age.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private string FloorTransitionMissingChunks()
        {
            if (clientGenAuthChunks == null) return " missingChunks=unknown";
            StringBuilder indices = new StringBuilder();
            int missing = 0;
            for (int i = 0; i < clientGenAuthChunks.Length; i++)
            {
                if (clientGenAuthChunks[i]) continue;
                if (missing < 8)
                {
                    if (missing != 0) indices.Append(',');
                    indices.Append(i);
                }
                missing++;
            }
            return " missingChunks=" + missing + " missingFirst8=[" + indices + "]";
        }

        private string FloorTransitionNativeDetails()
        {
            try
            {
                return " snapshotFloor=" + clientGenAuthFloor + " snapshotEpoch=" + clientGenAuthEpoch
                    + " chunks=" + clientGenAuthReceived + "/" + (clientGenAuthChunks == null ? 0 : clientGenAuthChunks.Length)
                    + " snapshotComplete=" + clientGenAuthComplete
                    + " snapshotReady=" + ClientGenAuthorityReadyForFloor(floorTraceState.floorTransitionTraceFloor)
                    + FloorTransitionMissingChunks()
                    + " followDelay=" + followLoadTimer.ToString("0.000", CultureInfo.InvariantCulture)
                    + " nativeLoad=" + (clientLoadingFloor != null)
                    + " lastFollowed=" + lastFollowedFloor + " pendingStart=" + pendingStartSeen
                    + " " + NativeFloorReadyBreakdown(currentFloorDescriptor)
                    + " nativeStages=[" + NativeGenerationTraceSummary() + "]";
            }
            catch (Exception error) { return " detailError=" + error.GetType().Name; }
        }

        private void TraceFloorTransition(string stage, bool terminal = false)
        {
            if (!floorTraceState.floorTransitionTraceActive) return;
            float now = Time.realtimeSinceStartup;
            bool stageChanged = stage != floorTraceState.floorTransitionTraceStage;
            if (stageChanged) floorTraceState.floorTransitionStageStarted = now;
            floorTraceState.floorTransitionTraceStage = stage;
            // A terminal record has its own slot, even after repeated blocker changes.
            if (!terminal && (floorTraceState.floorTransitionTraceLines >= 64
                || (!stageChanged && now < floorTraceState.floorTransitionTraceNextLog))) return;
            floorTraceState.floorTransitionTraceNextLog = now + 5f;
            floorTraceState.floorTransitionTraceLines++;
            if (terminal) floorTraceState.floorTransitionTraceActive = false;
            try
            {
                LogBoth("FLOOR-TRANSITION floor=" + floorTraceState.floorTransitionTraceFloor
                    + " epoch=" + floorTraceState.floorTransitionTraceEpoch + " wire=" + floorTraceState.floorTransitionTraceWire
                    + " target=" + floorTraceState.floorTransitionTraceScene + " stage=" + stage + " terminal=" + terminal
                    + " frame=" + Time.frameCount
                    + " elapsed=" + (now - floorTraceState.floorTransitionTraceStarted).ToString("0.000", CultureInfo.InvariantCulture)
                    + " stageElapsed=" + FloorTransitionAge(floorTraceState.floorTransitionStageStarted)
                    + " line=" + floorTraceState.floorTransitionTraceLines + " " + FloorTransitionTrafficSummary()
                    + FloorTransitionNativeDetails());
            }
            catch { }
        }
    }
}
