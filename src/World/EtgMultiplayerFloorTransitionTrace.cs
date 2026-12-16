using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum FloorPacketTraceGate { Dispatch, PoseRoute, Epoch, Wire, Floor, Source }
        private bool floorTransitionTraceActive;
        private uint floorTransitionTraceEpoch;
        private int floorTransitionTraceFloor, floorTransitionTraceLines;
        private float floorTransitionTraceStarted, floorTransitionTraceNextLog;
        private float floorTransitionStageStarted, floorTransitionLastPacket = -1f, floorTransitionLastDispatch = -1f;
        private string floorTransitionTraceStage, floorTransitionTraceWire, floorTransitionTraceScene;
        private readonly uint[] floorTransitionDispatch = new uint[256];
        private readonly uint[] floorTransitionGates = new uint[6];

        private void BeginFloorTransitionTrace(FloorDescriptor floor)
        {
            TraceFloorTransition("superseded", true);
            if (!IsClient || !sessionStarted || floor == null) return;
            Array.Clear(floorTransitionDispatch, 0, floorTransitionDispatch.Length);
            Array.Clear(floorTransitionGates, 0, floorTransitionGates.Length);
            floorTransitionTraceEpoch = floor.epoch;
            floorTransitionTraceFloor = floor.generation;
            floorTransitionTraceScene = floor.scene;
            floorTransitionTraceWire = WireSessionKey.ShortId(wireSessionId);
            floorTransitionTraceStarted = Time.realtimeSinceStartup;
            floorTransitionStageStarted = floorTransitionTraceStarted;
            floorTransitionLastPacket = floorTransitionLastDispatch = -1f;
            floorTransitionTraceNextLog = 0f;
            floorTransitionTraceLines = 0;
            floorTransitionTraceStage = null;
            floorTransitionTraceActive = true;
            TraceFloorTransition("descriptor-accepted");
        }

        // Counts admission to a handler, never successful application to a native object.
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate)
        {
            if (!floorTransitionTraceActive) return;
            floorTransitionLastPacket = Time.realtimeSinceStartup;
            if (gate == FloorPacketTraceGate.Dispatch) floorTransitionLastDispatch = floorTransitionLastPacket;
            int index = (int)gate;
            if (floorTransitionGates[index] < uint.MaxValue) floorTransitionGates[index]++;
            if (gate == FloorPacketTraceGate.Dispatch && floorTransitionDispatch[type] < uint.MaxValue)
                floorTransitionDispatch[type]++;
        }

        private string FloorTransitionTrafficSummary()
        {
            StringBuilder text = new StringBuilder("rxCumulative=[dispatch=");
            text.Append(floorTransitionGates[0]).Append(",poseRoute=").Append(floorTransitionGates[1]);
            text.Append(",rejectEpoch=").Append(floorTransitionGates[2]);
            text.Append(",rejectWire=").Append(floorTransitionGates[3]);
            text.Append(",rejectFloor=").Append(floorTransitionGates[4]);
            text.Append(",rejectSource=").Append(floorTransitionGates[5]).Append("] dispatchTypes=[");
            int shown = 0, omitted = 0;
            for (int i = 0; i < floorTransitionDispatch.Length; i++)
            {
                if (floorTransitionDispatch[i] == 0) continue;
                if (shown == 16) { omitted++; continue; }
                if (shown++ != 0) text.Append(',');
                text.Append(i.ToString("X2", CultureInfo.InvariantCulture)).Append(':').Append(floorTransitionDispatch[i]);
            }
            return text.Append("] omittedTypes=").Append(omitted)
                .Append(" packetGateAge=").Append(FloorTransitionAge(floorTransitionLastPacket))
                .Append(" dispatchAge=").Append(FloorTransitionAge(floorTransitionLastDispatch)).ToString();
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
                    + " snapshotReady=" + ClientGenAuthorityReadyForFloor(floorTransitionTraceFloor)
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
            if (!floorTransitionTraceActive) return;
            float now = Time.realtimeSinceStartup;
            bool stageChanged = stage != floorTransitionTraceStage;
            if (stageChanged) floorTransitionStageStarted = now;
            floorTransitionTraceStage = stage;
            // A terminal record has its own slot, even after repeated blocker changes.
            if (!terminal && (floorTransitionTraceLines >= 64
                || (!stageChanged && now < floorTransitionTraceNextLog))) return;
            floorTransitionTraceNextLog = now + 5f;
            floorTransitionTraceLines++;
            if (terminal) floorTransitionTraceActive = false;
            try
            {
                LogBoth("FLOOR-TRANSITION floor=" + floorTransitionTraceFloor
                    + " epoch=" + floorTransitionTraceEpoch + " wire=" + floorTransitionTraceWire
                    + " target=" + floorTransitionTraceScene + " stage=" + stage + " terminal=" + terminal
                    + " frame=" + Time.frameCount
                    + " elapsed=" + (now - floorTransitionTraceStarted).ToString("0.000", CultureInfo.InvariantCulture)
                    + " stageElapsed=" + FloorTransitionAge(floorTransitionStageStarted)
                    + " line=" + floorTransitionTraceLines + " " + FloorTransitionTrafficSummary()
                    + FloorTransitionNativeDetails());
            }
            catch { }
        }
    }
}
