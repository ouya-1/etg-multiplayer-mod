// Generated Boss-specific native presentation observer. Shared native attack is NOT edited.
using System;
using System.Collections;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation BulletKingObservation = new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-bulletking-room", issue = 77, bossGuid = "ffca09398635467da3b1f4a54bcfda80",
            targetFloor = 1, expectedRoom = "BulletKingRoom01",
            observationSeconds = 120f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveBulletKingPresentation(room);
        },
        BulletKingObservation);
    }

    private IEnumerator ObserveBulletKingPresentation(RoomHandler room)
    {
        // Read this boss's decompiled implementation before adding native bindings here.
        // N1..N5 must observe actual start, frames/objects/material/audio, stop and retirement.
        // Do not mark PASS from a boss death or a received packet alone.
        BossFixtureLogBoth("boss-presentation-bulletking-room observer INCOMPLETE; native presentation bindings required");
        yield break;
    }

    internal void SampleBulletKingPresentation(RoomHandler room, string phase)
    {
        // Sample this boss's own actual native objects here. Keep bounded and read-only.
        // The shared fixture already owns elevator, gathering, original character combat,
        // native damage, HealthHaver lifecycle and output; do not replace those paths.
    }
}
