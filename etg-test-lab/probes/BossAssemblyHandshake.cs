// Pure, Unity-free judgement of the boss-door assembly handshake.
//
// The multiplayer product replaced the single-player "touch the boss door and get teleported" with a
// gather handshake in src/EtgMultiplayerBossAssembly.cs:
//   * :197-211 keeps the BOSS door's proximity Update held while gate.phase < 2;
//   * :151-160 refuses native boss-room entry unless the product's own boarding token matches;
//   * :225-241 counts a slot as present only when it is inside ExitGateRadius of gate.meeting;
//   * :389-398 / :527 require every connected slot's acknowledgement before the host commits;
//   * :445-465 commits phase 2 and starts the native intro;
//   * :347-368 / :151-160 warp each participant to its own gate.landing.
//
// The native driver (tests/RealPlayFloorProgressionInstance.cs) fills an Observation from the
// product's own ledger and asks this class whether the handshake really happened. Keeping the
// decision here means the offline self-check (tests/BossAssemblyHandshakeTests.cs) exercises the
// exact predicates the native run applies instead of a re-typed copy.
//
// Offline compile + self-check (no game, no Unity):
//   csc -nologo -langversion:5 -out:<tmp>\BossAssemblyHandshakeTests.exe tests\BossAssemblyHandshake.cs tests\BossAssemblyHandshakeTests.cs
//   <tmp>\BossAssemblyHandshakeTests.exe <repository root>
using System;
using System.Collections.Generic;
using System.Globalization;

internal static class BossAssemblyHandshake
{
    // The product's own arrival tolerance: BossArrivalMatches accepts a landing distance of
    // (position - gate.landing).sqrMagnitude <= 0.5625f, i.e. 0.75 world units
    // (src/EtgMultiplayerBossAssembly.cs:340 and :344).
    internal const float ArrivalSquared = 0.5625f;

    internal sealed class Observation
    {
        public bool gateFound;
        public int phase = -1;
        public int present;
        public int required;
        public float radius;
        public bool sawInsideMeetingCircle;
        public float closestMeetingSquared = float.MaxValue;
        public float landingSquared = float.MaxValue;
        public bool roomEntered;
        public bool boarded;
        public bool introObserved;
        public bool bypassed;
        public bool timedOut;
    }

    // Same predicate as the product's presence test (src/EtgMultiplayerBossAssembly.cs:235).
    // A missing or non-positive radius never counts as inside: an unreadable ExitGateRadius must
    // fail the handshake instead of silently accepting every position.
    internal static bool InsideMeetingCircle(float distanceSquared, float radius)
    {
        if (radius <= 0f || float.IsNaN(distanceSquared) || float.IsInfinity(distanceSquared)) return false;
        return distanceSquared <= radius * radius;
    }

    // Same predicate as BossArrivalMatches (src/EtgMultiplayerBossAssembly.cs:340,344).
    internal static bool LandedAtLanding(float distanceSquared)
    {
        if (float.IsNaN(distanceSquared) || float.IsInfinity(distanceSquared)) return false;
        return distanceSquared >= 0f && distanceSquared <= ArrivalSquared;
    }

    // Empty string means the handshake is proven. Otherwise an ordered, ';'-separated list of the
    // conditions that did not hold; the native driver turns this into its failure detail.
    internal static string Failed(Observation observation)
    {
        if (observation == null) return "observation";
        // A bot inside the boss room before the product committed (and without the product's own
        // boarding record) means the fixture walked around the handshake; nothing else can make
        // that a pass.
        if (observation.bypassed) return "bypassed";
        List<string> failed = new List<string>();
        if (!observation.gateFound) failed.Add("gate");
        else
        {
            if (observation.phase != 2) failed.Add("phase");
            // Both ends must have been counted, not merely one: a single present slot is the
            // "only one end arrived" case this criterion exists to catch.
            if (observation.required < 2 || observation.present != observation.required)
                failed.Add("both-ends");
            if (!observation.sawInsideMeetingCircle) failed.Add("meeting");
        }
        if (!observation.roomEntered) failed.Add("room");
        if (!observation.boarded) failed.Add("boarding");
        if (!LandedAtLanding(observation.landingSquared)) failed.Add("landing");
        if (!observation.introObserved) failed.Add("intro");
        if (observation.timedOut) failed.Add("timeout");
        return string.Join(";", failed.ToArray());
    }

    // The receipt/criteria line. Only observed values are published; nothing is reconstructed.
    internal static string Criteria(Observation observation)
    {
        if (observation == null) return "observation=none";
        return "gate=" + observation.gateFound
            + " phase=" + observation.phase.ToString(CultureInfo.InvariantCulture)
            + " present=" + observation.present.ToString(CultureInfo.InvariantCulture)
            + "/" + observation.required.ToString(CultureInfo.InvariantCulture)
            + " radius=" + observation.radius.ToString("0.00", CultureInfo.InvariantCulture)
            + " insideMeeting=" + observation.sawInsideMeetingCircle
            + " closest=" + Distance(observation.closestMeetingSquared)
            + " landingDistance=" + Distance(observation.landingSquared)
            + " room=" + observation.roomEntered
            + " boarding=" + observation.boarded
            + " intro=" + observation.introObserved
            + " bypassed=" + observation.bypassed
            + " timedOut=" + observation.timedOut;
    }

    // Published in world units (the predicates above stay squared, exactly like the product).
    private static string Distance(float squared)
    {
        if (float.IsNaN(squared) || squared < 0f || squared >= float.MaxValue) return "none";
        return Math.Sqrt(squared).ToString("0.00", CultureInfo.InvariantCulture);
    }
}
