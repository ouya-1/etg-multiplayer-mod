// Generated Boss-specific native presentation observer. Shared native attack is NOT edited.
using System;
using System.Collections;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation DragunObservation = new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-dragun-room", issue = 92, bossGuid = "465da2bb086a4a88a803f79fe3a27677",
            targetFloor = 5, expectedRoom = "DraGunRoom01",
            observationSeconds = 180f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveDragunPresentation(room);
        },
        DragunObservation);
    }

    private IEnumerator ObserveDragunPresentation(RoomHandler room)
    {
        // Read this boss's decompiled implementation before adding native bindings here.
        // N1..N5 must observe actual start, frames/objects/material/audio, stop and retirement.
        // Do not mark PASS from a boss death or a received packet alone.
        BossFixtureLogBoth("boss-presentation-dragun-room observer INCOMPLETE; native presentation bindings required");
        yield break;
    }

    internal void SampleDragunPresentation(RoomHandler room, string phase)
    {
        // Sample this boss's own actual native objects here. Keep bounded and read-only.
        // The shared fixture already owns elevator, gathering, original character combat,
        // native damage, HealthHaver lifecycle and output; do not replace those paths.
    }
}
