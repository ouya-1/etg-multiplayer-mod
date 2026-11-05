// C# 5 only: runner uses -langversion:5. Do not use string interpolation (C#6), expression-bodied members (C#6), out var (C#7), tuples/nameof (C#7).
// Declare out variables separately before passing them (example: int parsed; int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed);).
// Pitfall: #77 `out string triple` produced 11 errors at once.
// Gate token rules: token names must state the exact asserted scope; every boolean token needs a negative control; quantity tokens need both readings.
// Name examples: STATIC_RETIRE_NO_CATCH (not STATIC_NO_CATCH); STATIC_STAGES=0,1,2,3,4,5,6 (not 1..6).
// Negative sample: acceptIntact only reports, never asserts, so it must not enter PASS conditions.
// Every token must bind to throw/non-zero exit and one-to-one assertion; result JSON: assertions=[{token,kind,expect,source}].
// Legacy token names still exist in gull/highpriest static-gate.ps1 (e.g. wrapper-binds-room-name); do not edit other lanes.
// Optional fixtureHealth: supply all three values via BossFixtureProvideFixtureHealth; MISSING(...) is a valid contract, adoption is fixture-specific.
// Generated Boss-specific native presentation observer. Shared native attack is NOT edited.
using System;
using System.Collections;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation InfinilichObservation = new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-infinilich-room", issue = 99, bossGuid = "7c5d5f09911e49b78ae644d2b50ff3bf",
            targetFloor = 6, expectedRoom = "LichRoom01",
            observationSeconds = 150f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveInfinilichPresentation(room);
        },
        InfinilichObservation);
    }

    private IEnumerator ObserveInfinilichPresentation(RoomHandler room)
    {
        // Read this boss's decompiled implementation before adding native bindings here.
        // N1..N5 must observe actual start, frames/objects/material/audio, stop and retirement.
        // Do not mark PASS from a boss death or a received packet alone.
        BossFixtureLogBoth("boss-presentation-infinilich-room observer INCOMPLETE; native presentation bindings required");
        yield break;
    }

    internal void SampleInfinilichPresentation(RoomHandler room, string phase)
    {
        // Sample this boss's own actual native objects here. Keep bounded and read-only.
        // The shared fixture already owns elevator, gathering, original character combat,
        // native damage, HealthHaver lifecycle and output; do not replace those paths.
    }
}
