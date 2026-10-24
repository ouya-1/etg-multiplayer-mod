// Generated Boss-specific native presentation observer. Shared native attack is NOT edited.
using System;
using System.Collections;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation GorgunObservation = new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-gorgun-room", issue = 84, bossGuid = "c367f00240a64d5d9f3c26484dc35833",
            targetFloor = 2, expectedRoom = "MeduziRoom01",
            observationSeconds = 120f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveGorgunPresentation(room);
        },
        GorgunObservation);
    }

    private IEnumerator ObserveGorgunPresentation(RoomHandler room)
    {
        // Read this boss's decompiled implementation before adding native bindings here.
        // N1..N5 must observe actual start, frames/objects/material/audio, stop and retirement.
        // Do not mark PASS from a boss death or a received packet alone.
        BossFixtureLogBoth("boss-presentation-gorgun-room observer INCOMPLETE; native presentation bindings required");
        yield break;
    }

    internal void SampleGorgunPresentation(RoomHandler room, string phase)
    {
        // Sample this boss's own actual native objects here. Keep bounded and read-only.
        // The shared fixture already owns elevator, gathering, original character combat,
        // native damage, HealthHaver lifecycle and output; do not replace those paths.
    }
}
