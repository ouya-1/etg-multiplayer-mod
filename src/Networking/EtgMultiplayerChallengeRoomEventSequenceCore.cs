namespace EtgMultiplayer
{
    internal sealed class ChallengeRoomEventSequenceCore
    {
        private uint challengeWorldEventSequence;

        internal uint NextStoneWave() { return ++challengeWorldEventSequence; }

        internal void ResetForRoomClear() { challengeWorldEventSequence = 0; }
    }
}
