namespace EtgMultiplayer
{
    // Display lifetime only. A terminal never restores an enemy to the gameplay registry.
    public sealed class BossPresentationLifetime
    {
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

        public bool Finished(float now, float gameTime)
        {
            return IsReplica
                ? Ended || gameTime - startedGameTime >= MaximumSeconds || now - lastFrameAt >= StaleSeconds
                : Ended && now - endedAt >= EndRepeatSeconds;
        }
    }
}
