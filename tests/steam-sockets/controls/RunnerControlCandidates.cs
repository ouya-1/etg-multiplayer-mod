using System;
using System.Threading;

namespace EtgMultiplayer.SteamSocketsTests.Controls
{
    // Negative controls for the runner, deliberately NOT product adapters.
    public sealed class FailingCandidate : ICandidateFactory
    {
        public IMigrationDriver Create(FixtureEnvironment environment)
        {
            throw new InvalidOperationException("EXPECTED runner failure control");
        }
    }

    public sealed class BlockedCandidate : ICandidateFactory
    {
        public IMigrationDriver Create(FixtureEnvironment environment)
        {
            throw new NotSupportedException("EXPECTED unsupported integration control");
        }
    }

    public sealed class HangingCandidate : ICandidateFactory
    {
        public IMigrationDriver Create(FixtureEnvironment environment)
        {
            Thread.Sleep(Timeout.Infinite);
            return null;
        }
    }
}
