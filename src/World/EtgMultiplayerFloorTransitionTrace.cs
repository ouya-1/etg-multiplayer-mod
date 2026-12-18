using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    internal enum FloorPacketTraceGate { Dispatch, PoseRoute, Epoch, Wire, Floor, Source }

    internal static class FloorTransitionTrace
    {
        internal sealed class State
        {
            internal bool Active;
            internal uint Epoch;
            internal int Floor, Lines;
            internal float Started, NextLog, StageStarted, LastPacket = -1f, LastDispatch = -1f;
            internal string Stage, Wire, Scene;
            internal readonly uint[] Dispatch = new uint[256];
            internal readonly uint[] Gates = new uint[6];
        }

        // The plugin samples native details only after a line has been admitted.
        internal interface IOutput
        {
            void WriteFloorTransition(string line, int tracedFloor);
        }

        internal static void Begin(State state, uint epoch, int floor, string scene, Guid wireSessionId)
        {
            Array.Clear(state.Dispatch, 0, state.Dispatch.Length);
            Array.Clear(state.Gates, 0, state.Gates.Length);
            state.Epoch = epoch;
            state.Floor = floor;
            state.Scene = scene;
            state.Wire = WireSessionKey.ShortId(wireSessionId);
            state.Started = Time.realtimeSinceStartup;
            state.StageStarted = state.Started;
            state.LastPacket = state.LastDispatch = -1f;
            state.NextLog = 0f;
            state.Lines = 0;
            state.Stage = null;
            state.Active = true;
        }

        // Counts admission to a handler, never successful application to a native object.
        internal static void Packet(State state, byte type, FloorPacketTraceGate gate)
        {
            if (!state.Active) return;
            state.LastPacket = Time.realtimeSinceStartup;
            if (gate == FloorPacketTraceGate.Dispatch) state.LastDispatch = state.LastPacket;
            int index = (int)gate;
            if (state.Gates[index] < uint.MaxValue) state.Gates[index]++;
            if (gate == FloorPacketTraceGate.Dispatch && state.Dispatch[type] < uint.MaxValue)
                state.Dispatch[type]++;
        }

        private static string TrafficSummary(State state)
        {
            StringBuilder text = new StringBuilder("rxCumulative=[dispatch=");
            text.Append(state.Gates[0]).Append(",poseRoute=").Append(state.Gates[1]);
            text.Append(",rejectEpoch=").Append(state.Gates[2]);
            text.Append(",rejectWire=").Append(state.Gates[3]);
            text.Append(",rejectFloor=").Append(state.Gates[4]);
            text.Append(",rejectSource=").Append(state.Gates[5]).Append("] dispatchTypes=[");
            int shown = 0, omitted = 0;
            for (int i = 0; i < state.Dispatch.Length; i++)
            {
                if (state.Dispatch[i] == 0) continue;
                if (shown == 16) { omitted++; continue; }
                if (shown++ != 0) text.Append(',');
                text.Append(i.ToString("X2", CultureInfo.InvariantCulture)).Append(':').Append(state.Dispatch[i]);
            }
            return text.Append("] omittedTypes=").Append(omitted)
                .Append(" packetGateAge=").Append(Age(state.LastPacket))
                .Append(" dispatchAge=").Append(Age(state.LastDispatch)).ToString();
        }

        private static string Age(float observedAt)
        {
            float age = Time.realtimeSinceStartup - observedAt;
            return observedAt < 0f || age < 0f || float.IsNaN(age) || float.IsInfinity(age)
                ? "unknown" : age.ToString("0.000", CultureInfo.InvariantCulture);
        }

        internal static string MissingChunks(bool[] chunks)
        {
            if (chunks == null) return " missingChunks=unknown";
            StringBuilder indices = new StringBuilder();
            int missing = 0;
            for (int i = 0; i < chunks.Length; i++)
            {
                if (chunks[i]) continue;
                if (missing < 8)
                {
                    if (missing != 0) indices.Append(',');
                    indices.Append(i);
                }
                missing++;
            }
            return " missingChunks=" + missing + " missingFirst8=[" + indices + "]";
        }

        internal static void Record(State state, string stage, bool terminal, IOutput output)
        {
            if (!state.Active) return;
            float now = Time.realtimeSinceStartup;
            bool stageChanged = stage != state.Stage;
            if (stageChanged) state.StageStarted = now;
            state.Stage = stage;
            // A terminal record has its own slot, even after repeated blocker changes.
            if (!terminal && (state.Lines >= 64 || (!stageChanged && now < state.NextLog))) return;
            state.NextLog = now + 5f;
            state.Lines++;
            if (terminal) state.Active = false;
            try
            {
                output.WriteFloorTransition("FLOOR-TRANSITION floor=" + state.Floor
                    + " epoch=" + state.Epoch + " wire=" + state.Wire
                    + " target=" + state.Scene + " stage=" + stage + " terminal=" + terminal
                    + " frame=" + Time.frameCount
                    + " elapsed=" + (now - state.Started).ToString("0.000", CultureInfo.InvariantCulture)
                    + " stageElapsed=" + Age(state.StageStarted)
                    + " line=" + state.Lines + " " + TrafficSummary(state), state.Floor);
            }
            catch { }
        }
    }
}
