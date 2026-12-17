namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerHostDungeonLayoutStampCore
    {
        private int hostDungeonLayoutFloor = -1;
        private uint hostDungeonLayoutEpoch;
        private int hostDungeonLayoutSeed;

        internal int Floor { get { return hostDungeonLayoutFloor; } }
        internal uint Epoch { get { return hostDungeonLayoutEpoch; } }
        internal int Seed { get { return hostDungeonLayoutSeed; } }

        internal void Capture(int generation, uint epoch, int seed)
        {
            hostDungeonLayoutFloor = generation;
            hostDungeonLayoutEpoch = epoch;
            hostDungeonLayoutSeed = seed;
        }

        internal void Reset()
        {
            hostDungeonLayoutFloor = -1;
            hostDungeonLayoutEpoch = 0u;
            hostDungeonLayoutSeed = 0;
        }
    }
}
