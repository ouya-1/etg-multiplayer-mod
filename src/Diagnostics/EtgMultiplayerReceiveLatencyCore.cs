namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ReceiveLatencyCore
        {
            private long perfSlowReceiveFrames;
            private double perfWorstHandlerMs;
            private byte perfWorstHandlerType;

            public long SlowFrames { get { return perfSlowReceiveFrames; } }
            public double WorstMs { get { return perfWorstHandlerMs; } }
            public byte WorstType { get { return perfWorstHandlerType; } }

            internal void Reset()
            {
                perfSlowReceiveFrames = 0;
                perfWorstHandlerMs = 0.0;
                perfWorstHandlerType = 0;
            }

            internal void ObserveHandler(double ms, byte type)
            {
                if (ms > perfWorstHandlerMs)
                {
                    perfWorstHandlerMs = ms;
                    perfWorstHandlerType = type;
                }
            }

            internal void ObserveFrame(double ms)
            {
                if (ms > 2.5) perfSlowReceiveFrames++;
            }
        }
    }
}
