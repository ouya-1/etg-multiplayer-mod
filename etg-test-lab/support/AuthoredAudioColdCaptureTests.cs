using System;
using System.Collections;
using UnityEngine;
using AudioPlugin = EtgMultiplayer.EtgMultiplayerPlugin;
using AudioWire = EtgMultiplayer.AuthoredAudioDeliveryWire;

// #906: installed Harmony prefixes and the product journal/uplink/playback run here.
// Unity objects and AkSoundEngine are explicit native-service fakes, not Wwise evidence.
public static partial class AudioCaptureTests
{
    private static void ColdCaptureUninitialized(ResidualUplinkFixture fixture, string tag)
    {
        Require((uint)Get(fixture.source, "authoredAudioCaptureEpoch") == 0
            && (int)Get(fixture.source, "authoredAudioCaptureFloor") == 0
            && (Guid)Get(fixture.source, "authoredAudioCaptureWire") == Guid.Empty
            && (ulong)Get(fixture.source, "authoredAudioSequence") == 0
            && (int)Get(fixture.source, "authoredAudioObservationCount") == 0
            && (int)Member(Get(fixture.source, "authoredAudioJournal"), "Count") == 0
            && ((IDictionary)Get(fixture.source, "authoredAudioGunTenures")).Count == 0, tag);
    }

    private static ResidualUplinkFixture ColdCaptureUplink(byte slot, int gunId)
    {
        RequireResidualPreflight(true);
        if (!ResidualFlag("authoredAudioDuckReady")) throw new BlockedException("duck capture capability=0");
        AkSoundEngine.ResetPlaybackFixture();
        ResidualUplinkFixture fixture = new ResidualUplinkFixture { slot = slot, source = New() };
        Set(fixture.source, "IsClient", true);
        Set(fixture.source, "hosting", false);
        Set(fixture.source, "mySlot", slot);
        Set(fixture.source, "myFloor", 2);
        fixture.local = ResidualLocalGun(gunId);
        fixture.host = New();
        fixture.host.FixturePeer(slot, false);
        Pump(fixture.source, 0);
        Require(fixture.source.fixtureSent.Count == 1, "906-cold-open-count");
        AudioWire.Frame open = ResidualRead(fixture.source.fixtureSent[0]);
        Require(open.Kind == AudioWire.Open && open.Stream != 0, "906-cold-open");
        AudioPlugin.Instance = fixture.host;
        Invoke(fixture.host, "HandleAuthoredAudioUplink", fixture.source.fixtureSent[0],
            fixture.host.FixtureConnection(slot));
        Require(fixture.host.fixtureSent.Count == 1, "906-cold-ack-count");
        AudioWire.Frame ack = ResidualRead(fixture.host.fixtureSent[0]);
        Require(ack.Kind == AudioWire.Ack && ack.Stream == open.Stream && ack.Sequence == 0, "906-cold-ack");
        AudioPlugin.Instance = fixture.source;
        Invoke(fixture.source, "HandleAuthoredAudioUplinkAck", fixture.host.fixtureSent[0]);
        fixture.source.fixtureSent.Clear();
        fixture.host.fixtureSent.Clear();
        Require((uint)Get(fixture.source, "sessionEpoch") != 0
            && (Guid)Get(fixture.source, "wireSessionId") != Guid.Empty
            && (int)Get(fixture.source, "myFloor") == 2
            && (byte)Get(fixture.source, "mySlot") == slot, "906-cold-valid-inputs");
        // Neither Copy nor CaptureAuthoredAudioOrigin is called: even after Open/ACK this is cold.
        ColdCaptureUninitialized(fixture, "906-cold-before-first-native-boundary");
        return fixture;
    }

    private static object ColdCaptureRecord(ResidualUplinkFixture fixture, Gun gun, string name,
        byte site, byte frameKind, ulong sequence, string tag)
    {
        object journal = Get(fixture.source, "authoredAudioJournal");
        Require((int)Member(journal, "Count") == 1, tag);
        object[] peek = { 0UL, null };
        Require((bool)journal.GetType().GetMethod("TryPeek").Invoke(journal, peek)
            && (ulong)peek[0] == sequence, tag + "-sequence");
        object record = peek[1];
        Require((string)Member(record, "eventName") == name && (byte)Member(record, "site") == site
            && (byte)Member(record, "sourceKind") == (site == 6 ? 2 : 1)
            && (byte)Member(record, "frameKind") == frameKind
            && (ulong)Member(record, "sequence") == sequence, tag + "-record");
        Require((uint)Member(record, "epoch") == (uint)Get(fixture.source, "sessionEpoch")
            && (int)Member(record, "floor") == (int)Get(fixture.source,
                (bool)Get(fixture.source, "IsClient") ? "myFloor" : "hostFloorCounter")
            && (Guid)Member(record, "wire") == (Guid)Get(fixture.source, "wireSessionId"), tag + "-origin");
        IDictionary tenures = (IDictionary)Get(fixture.source, "authoredAudioGunTenures");
        Require(tenures.Count == 1 && tenures.Contains(gun), tag + "-current-tenure");
        object tenure = tenures[gun];
        object source = Member(record, "gunSource");
        string guid = "s" + fixture.slot + ":g" + gun.PickupObjectId + ":t" + Member(tenure, "token");
        Require((int)Member(source, "slot") == fixture.slot
            && (ushort)Member(source, "gunId") == gun.PickupObjectId
            && (string)Member(source, "guid") == guid && (string)Member(tenure, "guid") == guid
            && (long)Member(source, "tenureToken") == (long)Member(tenure, "token")
            && object.ReferenceEquals(Member(source, "gun"), gun)
            && object.ReferenceEquals(Member(tenure, "gun"), gun)
            && object.ReferenceEquals(Member(source, "player"), fixture.local.player)
            && object.ReferenceEquals(Member(tenure, "player"), fixture.local.player), tag + "-gun-identity");
        Require(Member(source, "ownerLease") != null && Member(source, "emitterLease") != null
            && object.ReferenceEquals(Member(source, "ownerLease"), Member(tenure, "ownerLeaseKey"))
            && object.ReferenceEquals(Member(source, "emitterLease"), Member(tenure, "emitterLeaseKey"))
            && object.ReferenceEquals(Member(Member(record, "emitterOwner"), "lease"),
                Member(tenure, "emitterLeaseKey")), tag + "-leases");
        Require(object.ReferenceEquals(Member(record, "emitter"),
                site == 6 ? fixture.local.manager.gameObject : gun.gameObject)
            && (bool)Member(record, "positionKnown")
            && (float)Member(record, "x") == gun.transform.position.x
            && (float)Member(record, "y") == gun.transform.position.y
            && (float)Member(record, "z") == gun.transform.position.z, tag + "-emitter-position");
        return tenure;
    }

    // Warm prerequisites for scope-change/unchanged-behaviour controls only. The original can
    // drop this setup event; drain through the actual pump so its later warm prerequisite is
    // tested independently of the four cold-first targets. No record or origin is fabricated.
    private static void ColdCaptureWarmByNativeEvent(ResidualUplinkFixture fixture)
    {
        AkSoundEngine.PostEvent("Play_WPN_906_setup_01", fixture.local.gun.gameObject);
        Pump(fixture.source, .5f);
        ResidualUplinkExchange(fixture, .5f);
    }

    private static void RegisterColdCaptureTests()
    {
        foreach (string kind in new[] { "event", "switch", "lower", "stop" })
        {
            string target = kind;
            Test("target906-cold-first-" + target + "-captured", delegate {
                bool isSwitch = target == "switch";
                byte site = (byte)(target == "event" || isSwitch ? 5 : 6);
                string name = isSwitch ? "fire" : target == "event" ? "Play_WPN_906_first_01"
                    : target == "lower" ? ResidualLower : ResidualStop;
                ResidualUplinkFixture fixture = ColdCaptureUplink(2, site == 6 ? 149 : 15);
                fixture.local.gun.transform.position = new Vector3(3f, 5f, 0f);
                object coldLease = Get(fixture.source, "authoredAudioCaptureLease");
                if (isSwitch) AkSoundEngine.SetSwitch(ResidualSwitchGroup, name, fixture.local.gun.gameObject);
                else AkSoundEngine.PostEvent(name, site == 6 ? fixture.local.manager.gameObject : fixture.local.gun.gameObject);
                // First post-boundary assertion is the actual journal record, before any sender call.
                object tenure = ColdCaptureRecord(fixture, fixture.local.gun, name, site,
                    (byte)(isSwitch ? 5 : 1), 1, "906-first-" + target + "-captured");
                Require((long)Member(tenure, "token") == 1
                    && !object.ReferenceEquals(coldLease, Get(fixture.source, "authoredAudioCaptureLease")),
                    "906-first-scope-before-tenure");
                if (target == "lower") Require(object.ReferenceEquals(tenure,
                    Get(fixture.source, "authoredAudioDuckLowerTenure")), "906-first-lower-saved");
                if (target == "stop") Require(Get(fixture.source, "authoredAudioDuckLowerTenure") == null,
                    "906-first-stop-without-saved-lower");
                Pump(fixture.source, 1);
                Require(fixture.source.fixtureSent.Count == 1, "906-first-wire-count");
                AudioWire.Frame frame = ResidualRead(fixture.source.fixtureSent[0]);
                Require(frame.Kind == (isSwitch ? AudioWire.Switch : AudioWire.Event)
                    && frame.Site == site && frame.Name == name && frame.Sequence == 1 && frame.CaptureSequence == 1
                    && frame.Stream != 0 && frame.OwnerSlot == fixture.slot
                    && frame.OwnerId == fixture.local.gun.PickupObjectId
                    && frame.Guid == "s2:g" + fixture.local.gun.PickupObjectId + ":t1"
                    && frame.OwnerLease != 0 && frame.EmitterLease != 0
                    && frame.X == 3f && frame.Y == 5f && frame.Z == 0f, "906-first-wire-identity");
                Require((int)Member(Get(fixture.source, "authoredAudioJournal"), "Count") == 0,
                    "906-first-journal-drained");
                int switches = AkSoundEngine.switches.Count;
                ResidualUplinkExchange(fixture, 1);
                if (isSwitch)
                    Require(fixture.hostPosts.Count == 0 && AkSoundEngine.switches.Count == switches + 1
                        && AkSoundEngine.lastSwitchGroup == ResidualSwitchGroup && AkSoundEngine.lastSwitchState == name
                        && !object.ReferenceEquals(AkSoundEngine.switches[AkSoundEngine.switches.Count - 1],
                            fixture.local.gun.gameObject), "906-first-host-switch");
                else
                    Require(fixture.hostPosts.Count == 1 && fixture.hostPosts[0] == name
                        && fixture.hostTargets.Count == 1
                        && (site == 6 ? object.ReferenceEquals(fixture.hostTargets[0], fixture.local.manager.gameObject)
                            : !object.ReferenceEquals(fixture.hostTargets[0], fixture.local.gun.gameObject)),
                        "906-first-host-post");
                Require((int)Member(Get(fixture.host, "authoredAudioJournal"), "Count") == 0,
                    "906-first-host-playback-no-echo");
            });
        }

        foreach (string dimension in new[] { "floor", "wire" })
        {
            string scope = dimension;
            Test("target906-same-switch-new-" + scope + "-scope", delegate {
                ResidualUplinkFixture fixture = ColdCaptureUplink(1, 15);
                ColdCaptureWarmByNativeEvent(fixture);
                AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", fixture.local.gun.gameObject);
                ulong sequence = (ulong)Get(fixture.source, "authoredAudioSequence");
                object previous = ColdCaptureRecord(fixture, fixture.local.gun, "fire", 5, 5, sequence,
                    "906-warm-switch-prerequisite");
                object oldJournal = Get(fixture.source, "authoredAudioJournal");
                int oldFloor = (int)Get(fixture.source, "authoredAudioCaptureFloor");
                Guid oldWire = (Guid)Get(fixture.source, "authoredAudioCaptureWire");
                if (scope == "floor") Set(fixture.source, "myFloor", 3);
                else Set(fixture.source, "wireSessionId", Guid.NewGuid());
                Require((int)Get(fixture.source, "authoredAudioCaptureFloor") == oldFloor
                    && (Guid)Get(fixture.source, "authoredAudioCaptureWire") == oldWire
                    && object.ReferenceEquals(previous,
                        ((IDictionary)Get(fixture.source, "authoredAudioGunTenures"))[fixture.local.gun]),
                    "906-switch-scope-not-prewarmed");
                AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", fixture.local.gun.gameObject);
                object current = ColdCaptureRecord(fixture, fixture.local.gun, "fire", 5, 5, sequence + 1,
                    "906-new-scope-first-switch-captured");
                Require(!object.ReferenceEquals(current, previous)
                    && !object.ReferenceEquals(oldJournal, Get(fixture.source, "authoredAudioJournal")),
                    "906-switch-new-scope-rebind");
                AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", fixture.local.gun.gameObject);
                Require((ulong)Get(fixture.source, "authoredAudioSequence") == sequence + 1
                    && object.ReferenceEquals(current, ColdCaptureRecord(fixture, fixture.local.gun, "fire", 5, 5,
                        sequence + 1, "906-new-scope-switch-dedup")), "906-new-scope-switch-only-once");
            });

            Test("target906-saved-stop-new-" + scope + "-scope-uses-fallback", delegate {
                ResidualUplinkFixture fixture = ColdCaptureUplink(3, 149);
                ColdCaptureWarmByNativeEvent(fixture);
                AkSoundEngine.PostEvent(ResidualLower, fixture.local.manager.gameObject);
                ulong sequence = (ulong)Get(fixture.source, "authoredAudioSequence");
                object saved = ColdCaptureRecord(fixture, fixture.local.gun, ResidualLower, 6, 1, sequence,
                    "906-warm-lower-prerequisite");
                Require(object.ReferenceEquals(saved, Get(fixture.source, "authoredAudioDuckLowerTenure")),
                    "906-lower-saved-prerequisite");
                Gun fallback = ResidualComponent<Gun>();
                fallback.PickupObjectId = 15;
                fallback.CurrentOwner = fixture.local.player;
                fixture.local.player.CurrentGun = fallback;
                int oldFloor = (int)Get(fixture.source, "authoredAudioCaptureFloor");
                Guid oldWire = (Guid)Get(fixture.source, "authoredAudioCaptureWire");
                if (scope == "floor") Set(fixture.source, "myFloor", 3);
                else Set(fixture.source, "wireSessionId", Guid.NewGuid());
                Require((int)Get(fixture.source, "authoredAudioCaptureFloor") == oldFloor
                    && (Guid)Get(fixture.source, "authoredAudioCaptureWire") == oldWire
                    && object.ReferenceEquals(saved, Get(fixture.source, "authoredAudioDuckLowerTenure"))
                    && object.ReferenceEquals(saved,
                        ((IDictionary)Get(fixture.source, "authoredAudioGunTenures"))[fixture.local.gun]),
                    "906-stop-saved-current-before-scope-refresh");
                AkSoundEngine.PostEvent(ResidualStop, fixture.local.manager.gameObject);
                object current = ColdCaptureRecord(fixture, fallback, ResidualStop, 6, 1, sequence + 1,
                    "906-new-scope-first-stop-captured");
                Require(!object.ReferenceEquals(current, saved)
                    && Get(fixture.source, "authoredAudioDuckLowerTenure") == null,
                    "906-stop-does-not-resurrect-old-saved-tenure");
            });
        }

        Test("target906-same-gun-new-slot-starts-new-tenure", delegate {
            ResidualUplinkFixture fixture = ColdCaptureUplink(1, 15);
            const string name = "Play_WPN_gun_shot_01";
            AkSoundEngine.PostEvent(name, fixture.local.gun.gameObject);
            object previous = ColdCaptureRecord(fixture, fixture.local.gun, name, 5, 1, 1,
                "906-original-slot-tenure");
            Pump(fixture.source, 1);
            fixture.source.fixtureSent.Clear();
            Set(fixture.source, "mySlot", (byte)2);
            fixture.slot = 2;
            AkSoundEngine.PostEvent(name, fixture.local.gun.gameObject);
            object current = ColdCaptureRecord(fixture, fixture.local.gun, name, 5, 1, 2,
                "906-changed-slot-tenure");
            Require(!object.ReferenceEquals(current, previous)
                && (int)Member(current, "slot") == 2
                && ((IDictionary)Get(fixture.source, "authoredAudioGunTenures")).Count == 1,
                "906-slot-change-rekeys-same-gun");
        });

        Test("control906-warm-same-switch-deduplicates", delegate {
            ResidualUplinkFixture fixture = ColdCaptureUplink(1, 15);
            ColdCaptureWarmByNativeEvent(fixture);
            AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", fixture.local.gun.gameObject);
            ulong sequence = (ulong)Get(fixture.source, "authoredAudioSequence");
            object tenure = ColdCaptureRecord(fixture, fixture.local.gun, "fire", 5, 5, sequence, "906-warm-switch");
            AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", fixture.local.gun.gameObject);
            Require((ulong)Get(fixture.source, "authoredAudioSequence") == sequence
                && object.ReferenceEquals(tenure, ColdCaptureRecord(fixture, fixture.local.gun, "fire", 5, 5,
                    sequence, "906-warm-switch-still-single")), "906-warm-switch-no-duplicate");
        });

        Test("control906-stable-saved-stop-keeps-recorded-gun", delegate {
            ResidualUplinkFixture fixture = ColdCaptureUplink(2, 149);
            ColdCaptureWarmByNativeEvent(fixture);
            AkSoundEngine.PostEvent(ResidualLower, fixture.local.manager.gameObject);
            ulong sequence = (ulong)Get(fixture.source, "authoredAudioSequence");
            object saved = ColdCaptureRecord(fixture, fixture.local.gun, ResidualLower, 6, 1, sequence,
                "906-stable-lower");
            Pump(fixture.source, 1);
            ResidualUplinkExchange(fixture, 1);
            Gun other = ResidualComponent<Gun>();
            other.PickupObjectId = 15;
            other.CurrentOwner = fixture.local.player;
            fixture.local.player.CurrentGun = other;
            // Current(recorded), not a newly imposed CurrentOwner check, is the existing stop rule.
            fixture.local.gun.CurrentOwner = null;
            AkSoundEngine.PostEvent(ResidualStop, fixture.local.manager.gameObject);
            Require(object.ReferenceEquals(saved, ColdCaptureRecord(fixture, fixture.local.gun, ResidualStop,
                6, 1, sequence + 1, "906-stable-stop-recorded-identity"))
                && Get(fixture.source, "authoredAudioDuckLowerTenure") == null, "906-stable-stop-saved-priority");
        });

        Test("control906-ineligible-cold-source-does-not-refresh", delegate {
            foreach (string fault in new[] { "wrong-emitter", "no-owner", "foreign-owner", "slot", "gun-id" })
            {
                ResidualUplinkFixture fixture = ColdCaptureUplink(1, 15);
                object lease = Get(fixture.source, "authoredAudioCaptureLease");
                GameObject emitter = fixture.local.gun.gameObject;
                if (fault == "wrong-emitter") emitter = new GameObject("not-a-gun");
                if (fault == "no-owner") fixture.local.gun.CurrentOwner = null;
                if (fault == "foreign-owner") fixture.local.gun.CurrentOwner = ResidualComponent<PlayerController>();
                if (fault == "slot") Set(fixture.source, "mySlot", (byte)0);
                if (fault == "gun-id") fixture.local.gun.PickupObjectId = -1;
                AkSoundEngine.PostEvent("Play_WPN_906_refused_01", emitter);
                AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", emitter);
                ColdCaptureUninitialized(fixture, "906-ineligible-" + fault + "-still-cold");
                Require(object.ReferenceEquals(lease, Get(fixture.source, "authoredAudioCaptureLease")),
                    "906-ineligible-" + fault + "-namespace-unchanged");
            }
        });

        Test("control906-host-capture-and-existing-echo-fences", delegate {
            RequireResidualPreflight(true);
            AkSoundEngine.ResetPlaybackFixture();
            ResidualUplinkFixture fixture = new ResidualUplinkFixture {
                source = New(), slot = 0, local = ResidualLocalGun(15) };
            fixture.source.FixturePeer(1, false);
            AkSoundEngine.PostEvent("Play_WPN_906_host_setup_01", fixture.local.gun.gameObject);
            Pump(fixture.source, 0);
            ulong sequence = (ulong)Get(fixture.source, "authoredAudioSequence") + 1;
            AkSoundEngine.PostEvent("Play_WPN_906_host_01", fixture.local.gun.gameObject);
            ColdCaptureRecord(fixture, fixture.local.gun, "Play_WPN_906_host_01", 5, 1, sequence,
                "906-host-original-capture");
            Plugin.GetMethod("AuthoredAudioBeginNativePlayback", ResidualStatic).Invoke(null, null);
            try
            {
                AkSoundEngine.PostEvent("Play_WPN_906_replay_01", fixture.local.gun.gameObject);
                AkSoundEngine.SetSwitch(ResidualSwitchGroup, "replay", fixture.local.gun.gameObject);
            }
            finally { Plugin.GetMethod("AuthoredAudioEndNativePlayback", ResidualStatic).Invoke(null, null); }
            Require((ulong)Get(fixture.source, "authoredAudioSequence") == sequence
                && (int)Member(Get(fixture.source, "authoredAudioJournal"), "Count") == 1,
                "906-playback-depth-fence");
            Set(fixture.source, "authoredAudioPostsInFlight", 1);
            try
            {
                AkSoundEngine.PostEvent("Play_WPN_906_nested_01", fixture.local.gun.gameObject);
                AkSoundEngine.SetSwitch(ResidualSwitchGroup, "nested", fixture.local.gun.gameObject);
            }
            finally { Set(fixture.source, "authoredAudioPostsInFlight", 0); }
            ColdCaptureRecord(fixture, fixture.local.gun, "Play_WPN_906_host_01", 5, 1, sequence,
                "906-inflight-fence-keeps-original");
            Require((ulong)Get(fixture.source, "authoredAudioSequence") == sequence
                && AkSoundEngine.calls == 4 && AkSoundEngine.switches.Count == 2,
                "906-fences-preserve-native-boundary-calls");
        });

        Test("control906-invalid-floor-or-wire-does-not-capture", delegate {
            foreach (string fault in new[] { "floor", "wire" })
            {
                ResidualUplinkFixture fixture = ColdCaptureUplink(1, 149);
                if (fault == "floor") Set(fixture.source, "myFloor", 0);
                else Set(fixture.source, "wireSessionId", Guid.Empty);
                object lease = Get(fixture.source, "authoredAudioCaptureLease");
                AkSoundEngine.PostEvent("Play_WPN_906_invalid_01", fixture.local.gun.gameObject);
                AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", fixture.local.gun.gameObject);
                AkSoundEngine.PostEvent(ResidualLower, fixture.local.manager.gameObject);
                AkSoundEngine.PostEvent(ResidualStop, fixture.local.manager.gameObject);
                Require((int)Member(Get(fixture.source, "authoredAudioJournal"), "Count") == 0
                    && (int)Get(fixture.source, "authoredAudioObservationCount") == 0
                    && (ulong)Get(fixture.source, "authoredAudioSequence") == 0
                    && (uint)Get(fixture.source, "authoredAudioCaptureEpoch") == 0
                    && (Guid)Get(fixture.source, "authoredAudioCaptureWire") == Guid.Empty
                    && object.ReferenceEquals(lease, Get(fixture.source, "authoredAudioCaptureLease")),
                    "906-invalid-" + fault + "-no-capture");
            }
        });
    }
}
