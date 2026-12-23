namespace EtgMultiplayer
{
    // Display lifetime only. A terminal never restores an enemy to the gameplay registry.
    public sealed class BossPresentationLifetime
    {
        internal enum Phase { Live, RepeatEnd, Released }

        public const float MaximumSeconds = 45f;
        public const float StaleSeconds = 3f;
        public const float EndRepeatSeconds = 2f;
        public readonly bool IsReplica;
        private readonly float startedGameTime;
        private float lastFrameAt, endedAt;
        public bool Ended { get; private set; }

        public BossPresentationLifetime(bool isReplica, float now, float gameTime)
        {
            IsReplica = isReplica;
            startedGameTime = gameTime;
            lastFrameAt = now;
        }

        public void ObserveSource(float now, float gameTime, bool sourceExists)
        {
            if (IsReplica || Ended) return;
            if (!sourceExists || gameTime - startedGameTime >= MaximumSeconds)
            {
                Ended = true;
                endedAt = now;
            }
        }

        public bool AcceptFrame(float now, float gameTime, bool hasParts)
        {
            if (!IsReplica || Finished(now, gameTime)) return false;
            lastFrameAt = now;
            if (!hasParts) Ended = true;
            return true;
        }

        // Both host publication and pruning must advance and classify the same lifetime.
        internal Phase Advance(float now, float gameTime, bool sourceExists)
        {
            ObserveSource(now, gameTime, sourceExists);
            return CurrentPhase(now, gameTime);
        }

        public bool Finished(float now, float gameTime)
        {
            return CurrentPhase(now, gameTime) == Phase.Released;
        }

        private Phase CurrentPhase(float now, float gameTime)
        {
            if (IsReplica)
                return Ended || gameTime - startedGameTime >= MaximumSeconds || now - lastFrameAt >= StaleSeconds
                    ? Phase.Released : Phase.Live;
            if (!Ended) return Phase.Live;
            return now - endedAt >= EndRepeatSeconds ? Phase.Released : Phase.RepeatEnd;
        }
    }
}
