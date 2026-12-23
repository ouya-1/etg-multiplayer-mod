namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerGenerationWaitCore
    {
        private int waitStartFloor = -1;
        private float waitStartAt;

        internal bool BeginIfChanged(int floor, float now)
        {
            if (waitStartFloor == floor) return false;
            waitStartFloor = floor;
            waitStartAt = now;
            return true;
        }

        internal float Elapsed(float now)
        {
            return now - waitStartAt;
        }

        internal void Reset()
        {
            waitStartFloor = -1;
            waitStartAt = 0f;
        }
    }
}
