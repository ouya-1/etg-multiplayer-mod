using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // The client capture fixture needs the real assigned-slot input; mirror the product byte.
        private byte mySlot;
    }
}

// #257 lane 257-a1: offline residual-variant contracts for the #220 authored-audio gun/duck
// channel. These tests drive the product capture/transport/playback partials that are compiled
// into this fixture; they never start Unity, Wwise or the game. A missing capture capability is
// a BLOCKED group (never a silent pass), and every positive group asserts through the single
// ResidualViolations checker so the five control- cases cannot go vacuous.
public static partial class AudioCaptureTests
{
    private const string ResidualLower = "play_state_volume_lower_01";
    private const string ResidualStop = "stop_state_volume_lower_01";
    private const string ResidualSwitchGroup = "WPN_Guns";
    private const BindingFlags ResidualStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags ResidualInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private static byte ResidualRevision { get { return EtgMultiplayer.AudioFixtureProtocol.Revision; } }

    // --- preflight / capability receipt -------------------------------------------------------
    private static bool ResidualFlag(string name)
    {
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(name, ResidualStatic);
        return field != null && (bool)field.GetValue(null);
    }
    private static string ResidualCaps()
    {
        return "gun=" + (ResidualFlag("authoredAudioGunEventReady") ? 1 : 0)
            + " switch=" + (ResidualFlag("authoredAudioGunSwitchReady") ? 1 : 0)
            + " duck=" + (ResidualFlag("authoredAudioDuckReady") ? 1 : 0);
    }
    private static void RequireResidualPreflight(bool needSwitch)
    {
        if (!ResidualFlag("authoredAudioGunHooksReady"))
            throw new BlockedException("gun capture hooks not installed");
        if (!ResidualFlag("authoredAudioGunEventReady"))
            throw new BlockedException("gun event capture capability=0");
        if (needSwitch && !ResidualFlag("authoredAudioGunSwitchReady"))
            throw new BlockedException("gun switch capture capability=0");
    }

    // --- single checker used by positives and controls ----------------------------------------
    // Rows are observation tokens: "lower" / "stop" / "end" / "event" / "switch" for m1/m2, and
    // "<slot>:<lease>:<kind>" for m3. The checker is the only judge; deleting or renaming a code
    // breaks compilation, and a checker that always returns empty fails all five control cases.
    internal static List<string> ResidualViolations(string group, string[] rows)
    {
        List<string> violations = new List<string>();
        if (rows == null || rows.Length == 0)
        {
            violations.Add("EMPTY_SEQUENCE");
            return violations;
        }
        if (group == "m1")
        {
            bool lowered = false;
            bool stopped = false;
            for (int i = 0; i < rows.Length; i++)
            {
                string row = rows[i];
                if (row == "lower")
                {
                    if (lowered) violations.Add("M1_DOUBLE_LOWER");
                    lowered = true;
                    stopped = false;
                }
                else if (row == "stop")
                {
                    // A second stop without an intervening lower is one double-stop finding, not
                    // an unbound-stop plus a double-stop.
                    if (stopped) violations.Add("M1_DOUBLE_STOP");
                    else if (!lowered) violations.Add("M1_UNBOUND_STOP");
                    lowered = false;
                    stopped = true;
                }
                else if (row == "end")
                {
                    // End recovers a still-lowered mix exactly once; it must not double the stop.
                    if (lowered) lowered = false;
                    else if (stopped) violations.Add("M1_DOUBLE_STOP");
                }
                else if (row == "close")
                {
                    // The observation window closed while the mix was still lowered: the scope,
                    // not a missing duck stop, is what ended.
                    lowered = false;
                    stopped = false;
                }
                else violations.Add("M1_UNKNOWN_ROW");
            }
            if (lowered) violations.Add("M1_MISSING_STOP");
            return violations;
        }
        if (group == "m2")
        {
            bool ended = false;
            bool sawEvent = false;
            for (int i = 0; i < rows.Length; i++)
            {
                string row = rows[i];
                if (row == "switch" || row == "event")
                {
                    if (ended) violations.Add("M2_LATE_EVENT_AFTER_END");
                    if (row == "event") sawEvent = true;
                }
                else if (row == "end" || row == "clear") ended = true;
                else if (row == "new") { ended = false; sawEvent = false; }
                else violations.Add("M2_UNKNOWN_ROW");
            }
            if (sawEvent && !ended) violations.Add("M2_MISSING_END");
            return violations;
        }
        if (group == "m3")
        {
            Dictionary<string, int> leaseSlot = new Dictionary<string, int>();
            for (int i = 0; i < rows.Length; i++)
            {
                string[] parts = rows[i].Split(':');
                if (parts.Length != 3) { violations.Add("M3_UNKNOWN_ROW"); continue; }
                int slot;
                if (!int.TryParse(parts[0], out slot)) { violations.Add("M3_UNKNOWN_ROW"); continue; }
                int existing;
                if (leaseSlot.TryGetValue(parts[1], out existing))
                {
                    if (existing != slot) violations.Add("M3_PEER_CROSSTALK");
                }
                else leaseSlot.Add(parts[1], slot);
            }
            return violations;
        }
        violations.Add("EMPTY_SEQUENCE");
        return violations;
    }

    // --- wire helpers -------------------------------------------------------------------------
    private static EtgMultiplayer.AuthoredAudioDeliveryWire.Frame ResidualBuildFrame(byte kind, byte site,
        byte slot, ushort ownerId, ulong stream, ulong sequence, ulong captureSequence,
        ulong ownerLease, ulong emitterLease, string guid, string name)
    {
        EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = new EtgMultiplayer.AuthoredAudioDeliveryWire.Frame();
        frame.Kind = kind;
        frame.Site = site;
        frame.OwnerSlot = slot;
        frame.OwnerId = ownerId;
        frame.Stream = stream;
        frame.Sequence = sequence;
        frame.CaptureSequence = captureSequence;
        frame.OwnerLease = ownerLease;
        frame.EmitterLease = emitterLease;
        frame.CreatedMs = 1u;
        frame.X = 0f;
        frame.Y = 0f;
        frame.Z = 0f;
        frame.Guid = guid;
        frame.Name = name;
        return frame;
    }
    private static byte[] ResidualEncode(EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame)
    {
        byte[] packet = EtgMultiplayer.AuthoredAudioDeliveryWire.Encode(frame, ResidualRevision);
        Require(packet != null);
        return packet;
    }
    private static byte[] ResidualOpenPacket(ulong stream)
    {
        EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = new EtgMultiplayer.AuthoredAudioDeliveryWire.Frame();
        frame.Kind = EtgMultiplayer.AuthoredAudioDeliveryWire.Open;
        frame.Stream = stream;
        return ResidualEncode(frame);
    }
    private static byte[] ResidualDuckPacket(byte kind, ulong stream, ulong sequence, ulong captureSequence,
        ulong ownerLease, ulong emitterLease, string guid, string name)
    {
        return ResidualEncode(ResidualBuildFrame(kind, 6, 1, 15, stream, sequence, captureSequence,
            ownerLease, emitterLease, guid, name));
    }
    private static byte[] ResidualGunPacket(byte kind, byte slot, ushort gunId, ulong stream, ulong sequence,
        ulong captureSequence, ulong ownerLease, ulong emitterLease, string guid, string name)
    {
        return ResidualEncode(ResidualBuildFrame(kind, 5, slot, gunId, stream, sequence, captureSequence,
            ownerLease, emitterLease, guid, name));
    }
    private static EtgMultiplayer.AuthoredAudioDeliveryWire.Frame ResidualRead(byte[] packet)
    {
        EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame;
        Require(EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(packet, ResidualRevision, out frame));
        return frame;
    }
    private static List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> ResidualDeliveryFrames(
        EtgMultiplayer.EtgMultiplayerPlugin plugin)
    {
        List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> frames =
            new List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame>();
        foreach (byte[] packet in plugin.fixtureSent)
        {
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame;
            if (!EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(packet, ResidualRevision, out frame)) continue;
            if (EtgMultiplayer.AuthoredAudioDeliveryWire.IsDelivery(frame.Kind)) frames.Add(frame);
        }
        return frames;
    }
    // The delivery sender stays on its Open packet until the receiver acknowledges sequence 0
    // (AuthoredAudioDelivery.cs:198-235). Host-side tests must complete that handshake per peer or
    // every captured frame stays enqueued and never reaches fixtureSent.
    private static byte[] ResidualAckPacket(ulong stream)
    {
        EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = new EtgMultiplayer.AuthoredAudioDeliveryWire.Frame();
        frame.Kind = EtgMultiplayer.AuthoredAudioDeliveryWire.Ack;
        frame.Stream = stream;
        return ResidualEncode(frame);
    }
    private static ulong ResidualPeerStream(EtgMultiplayer.EtgMultiplayerPlugin host, int peer)
    {
        IDictionary map = (IDictionary)Get(host, "authoredAudioPeers");
        object delivery = map[new EtgMultiplayer.PeerHandle { id = peer }];
        return (ulong)Member(Member(delivery, "sender"), "Stream");
    }
    private static void ResidualOpenPeerLinks(EtgMultiplayer.EtgMultiplayerPlugin host, int count)
    {
        Pump(host, 0);
        for (int peer = 1; peer <= count; peer++)
            Ack(host, ResidualAckPacket(ResidualPeerStream(host, peer)), peer);
        host.fixtureSent.Clear();
    }

    // --- local gun tenure fixture -------------------------------------------------------------
    private static T ResidualComponent<T>() where T : UnityEngine.MonoBehaviour, new()
    {
        return new GameObject(typeof(T).Name).AddComponent<T>();
    }
    private sealed class ResidualGunFixture
    {
        internal Gun gun;
        internal PlayerController player;
        internal GameManager manager;
    }
    private static ResidualGunFixture ResidualLocalGun(int gunId)
    {
        ResidualGunFixture fixture = new ResidualGunFixture();
        fixture.player = ResidualComponent<PlayerController>();
        fixture.manager = ResidualComponent<GameManager>();
        GameManager.Instance = fixture.manager;
        fixture.manager.PrimaryPlayer = fixture.player;
        fixture.gun = ResidualComponent<Gun>();
        fixture.gun.PickupObjectId = gunId;
        fixture.gun.CurrentOwner = fixture.player;
        fixture.player.CurrentGun = fixture.gun;
        return fixture;
    }

    // #898: only the engine objects/native services are fakes. Capture is installed Harmony,
    // Open/ACK and delivery use the product APIs, and moving this same gun drives its lifecycle.
    private sealed class ResidualUplinkFixture
    {
        internal EtgMultiplayer.EtgMultiplayerPlugin source, host;
        internal ResidualGunFixture local;
        internal byte slot;
        internal readonly List<string> hostPosts = new List<string>();
        internal readonly List<GameObject> hostTargets = new List<GameObject>();
    }
    private static ResidualUplinkFixture ResidualLocalUplink(byte slot, int gunId)
    {
        RequireResidualPreflight(false);
        if (!ResidualFlag("authoredAudioDuckReady")) throw new BlockedException("duck capture capability=0");
        AkSoundEngine.ResetPlaybackFixture();
        ResidualUplinkFixture fixture = new ResidualUplinkFixture { slot = slot, source = New() };
        Set(fixture.source, "IsClient", true);
        Set(fixture.source, "hosting", false);
        Set(fixture.source, "mySlot", slot);
        fixture.local = ResidualLocalGun(gunId);
        fixture.host = New();
        fixture.host.FixturePeer(slot, false);
        Pump(fixture.source, 0);
        Require(fixture.source.fixtureSent.Count == 1, "898-client-open-count");
        EtgMultiplayer.AuthoredAudioDeliveryWire.Frame open = ResidualRead(fixture.source.fixtureSent[0]);
        Require(open.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Open && open.Stream != 0, "898-client-open");
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = fixture.host;
        Invoke(fixture.host, "HandleAuthoredAudioUplink", fixture.source.fixtureSent[0], fixture.host.FixtureConnection(slot));
        Require(fixture.host.fixtureSent.Count == 1, "898-open-ack-count");
        EtgMultiplayer.AuthoredAudioDeliveryWire.Frame ack = ResidualRead(fixture.host.fixtureSent[0]);
        Require(ack.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Ack && ack.Stream == open.Stream
            && ack.Sequence == 0, "898-open-ack");
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = fixture.source;
        Invoke(fixture.source, "HandleAuthoredAudioUplinkAck", fixture.host.fixtureSent[0]);
        fixture.source.fixtureSent.Clear();
        fixture.host.fixtureSent.Clear();
        Invoke(fixture.source, "CaptureAuthoredAudioOrigin");
        return fixture;
    }
    private static void ResidualUplinkExchange(ResidualUplinkFixture fixture, float now)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = fixture.host;
        foreach (byte[] packet in fixture.source.fixtureSent.ToArray())
            Invoke(fixture.host, "HandleAuthoredAudioUplink", packet, fixture.host.FixtureConnection(fixture.slot));
        fixture.source.fixtureSent.Clear();
        // Source PostEvent calls happen before this host-only observation window.
        AkSoundEngine.during = delegate {
            fixture.hostPosts.Add(AkSoundEngine.lastName);
            fixture.hostTargets.Add(AkSoundEngine.lastEmitter);
        };
        Pump(fixture.host, now);
        AkSoundEngine.during = null;
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = fixture.source;
        foreach (byte[] packet in fixture.host.fixtureSent.ToArray())
        {
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = ResidualRead(packet);
            if (frame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Ack)
                Invoke(fixture.source, "HandleAuthoredAudioUplinkAck", packet);
        }
        fixture.host.fixtureSent.Clear();
    }

    // --- registration -------------------------------------------------------------------------
    private static void RegisterResidualTests()
    {
        Console.WriteLine("CAPS " + ResidualCaps());
        RegisterRelayEndTests();
        RegisterColdCaptureTests();

        // #898 targets: 149 is the real duck-gun ID; 15 deliberately models another gun posting
        // the same manager duck boundary, not a claim that its native gun body emits duck audio.
        foreach (int gunId in new[] { 149, 15 })
        foreach (string lastName in new[] { ResidualLower, ResidualStop })
        {
            int targetGunId = gunId;
            string targetName = lastName;
            string target = gunId == 149 ? "gun149" : "other-gun-fake";
            target += lastName == ResidualLower ? "-lower" : "-stop";
            Test("target898-client-" + target + "-position-does-not-repost", delegate {
                byte slot = (byte)(targetGunId == 149 ? 1 : 3);
                ResidualUplinkFixture fixture = ResidualLocalUplink(slot, targetGunId);
                AkSoundEngine.PostEvent(ResidualLower, fixture.local.manager.gameObject);
                Require((int)Member(Get(fixture.source, "authoredAudioJournal"), "Count") == 1, "898-real-capture-journal");
                Pump(fixture.source, 1);
                Require(fixture.source.fixtureSent.Count == 1, "898-lower-wire-count");
                EtgMultiplayer.AuthoredAudioDeliveryWire.Frame latest = ResidualRead(fixture.source.fixtureSent[0]);
                Require(latest.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event && latest.Site == 6
                    && latest.Name == ResidualLower && latest.OwnerSlot == slot && latest.OwnerId == targetGunId
                    && latest.Guid == "s" + slot + ":g" + targetGunId + ":t1", "898-lower-wire-identity");
                ResidualUplinkExchange(fixture, 1);
                Require(fixture.hostPosts.Count == 1 && fixture.hostPosts[0] == ResidualLower
                    && object.ReferenceEquals(fixture.hostTargets[0], fixture.local.manager.gameObject), "898-lower-host-once");
                if (targetName == ResidualStop)
                {
                    AkSoundEngine.PostEvent(ResidualStop, fixture.local.manager.gameObject);
                    Pump(fixture.source, 1.1f);
                    Require(fixture.source.fixtureSent.Count == 1, "898-stop-wire-count");
                    EtgMultiplayer.AuthoredAudioDeliveryWire.Frame stop = ResidualRead(fixture.source.fixtureSent[0]);
                    Require(stop.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event && stop.Site == 6
                        && stop.Name == ResidualStop && stop.OwnerLease == latest.OwnerLease
                        && stop.EmitterLease == latest.EmitterLease && stop.Guid == latest.Guid, "898-stop-same-tenure");
                    latest = stop;
                    ResidualUplinkExchange(fixture, 1.1f);
                    Require(fixture.hostPosts.Count == 2 && fixture.hostPosts[1] == ResidualStop, "898-stop-host-once");
                }
                int expectedPosts = fixture.hostPosts.Count;
                ulong captureSequence = (ulong)Get(fixture.source, "authoredAudioSequence");
                int observations = Copy(fixture.source).Length;
                Require((int)Member(Get(fixture.source, "authoredAudioJournal"), "Count") == 0, "898-journal-drained");
                fixture.local.gun.transform.position = new Vector3(8f, 13f, 0f);
                Pump(fixture.source, 1.2f);
                Require(fixture.source.fixtureSent.Count == 0, "898-duck-only-does-not-track-position");
                EtgMultiplayer.AuthoredAudioDeliveryWire.Frame legacyPosition = latest;
                legacyPosition.Kind = EtgMultiplayer.AuthoredAudioDeliveryWire.Position;
                legacyPosition.Sequence++;
                legacyPosition.X = 8f; legacyPosition.Y = 13f; legacyPosition.Z = 0f;
                Require((bool)CoreCall(Get(fixture.source, "authoredAudioUplinkSender"), "Enqueue", ResidualEncode(legacyPosition)),
                    "898-legacy-position-enqueued-in-production-sender");
                Pump(fixture.source, 1.2f);
                Require(fixture.source.fixtureSent.Count == 1, "898-legacy-position-count");
                EtgMultiplayer.AuthoredAudioDeliveryWire.Frame position = ResidualRead(fixture.source.fixtureSent[0]);
                Require(position.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Position && position.Site == 6
                    && position.Name == targetName && position.Stream == latest.Stream && position.Sequence > latest.Sequence
                    && position.CaptureSequence == latest.CaptureSequence && position.OwnerSlot == slot
                    && position.OwnerId == targetGunId && position.OwnerLease == latest.OwnerLease
                    && position.EmitterLease == latest.EmitterLease && position.Guid == latest.Guid
                    && position.X == 8f && position.Y == 13f && position.Z == 0f, "898-legacy-position-same-tenure-new-sequence");
                Require((ulong)Get(fixture.source, "authoredAudioSequence") == captureSequence
                    && Copy(fixture.source).Length == observations
                    && (int)Member(Get(fixture.source, "authoredAudioJournal"), "Count") == 0, "898-position-without-new-capture");
                ResidualUplinkExchange(fixture, 1.2f);
                Require(fixture.hostPosts.Count == expectedPosts, "898-position-must-not-repost-duck");
                IDictionary endpoints = (IDictionary)Get(fixture.host, "authoredAudioUplinks");
                object endpoint = endpoints[new EtgMultiplayer.PeerHandle { id = slot }];
                Require((int)Member(Member(endpoint, "inbox"), "Count") == 0, "898-position-consumed");
                IDictionary emitters = (IDictionary)Member(Member(endpoint, "lane"), "emitters");
                Require(emitters.Count == 1 && (bool)Member(emitters[latest.EmitterLease], "duckLowered")
                    == (targetName == ResidualLower), "898-position-keeps-duck-state");
            });
        }
        Test("control898-host-uplink-duck-events-and-duplicates", delegate {
            ResidualUplinkFixture fixture = ResidualLocalUplink(1, 149);
            int expectedPosts = 0;
            foreach (string name in new[] { ResidualLower, ResidualStop })
            {
                AkSoundEngine.PostEvent(name, fixture.local.manager.gameObject);
                float now = 1f + expectedPosts * 0.1f;
                Pump(fixture.source, now);
                Require(fixture.source.fixtureSent.Count == 1, "898-event-control-wire-count");
                byte[] packet = fixture.source.fixtureSent[0];
                EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = ResidualRead(packet);
                Require(frame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event && frame.Site == 6
                    && frame.Name == name, "898-event-control-wire");
                ResidualUplinkExchange(fixture, now);
                expectedPosts++;
                Require(fixture.hostPosts.Count == expectedPosts && fixture.hostPosts[expectedPosts - 1] == name
                    && object.ReferenceEquals(fixture.hostTargets[expectedPosts - 1], fixture.local.manager.gameObject), "898-event-control-host-once");
                EtgMultiplayer.EtgMultiplayerPlugin.Instance = fixture.host;
                Invoke(fixture.host, "HandleAuthoredAudioUplink", packet, fixture.host.FixtureConnection(1));
                ResidualUplinkExchange(fixture, now + 0.01f);
                Require(fixture.hostPosts.Count == expectedPosts, "898-duplicate-event-no-repost");
            }
            Require(ResidualViolations("m1", new[] { "lower", "stop" }).Count == 0);
        });
        Test("control898-host-uplink-lowered-end-recovers-and-cleans-once", delegate {
            ResidualUplinkFixture fixture = ResidualLocalUplink(1, 149);
            AkSoundEngine.PostEvent(ResidualLower, fixture.local.manager.gameObject);
            Pump(fixture.source, 1);
            Require(fixture.source.fixtureSent.Count == 1);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame lower = ResidualRead(fixture.source.fixtureSent[0]);
            ResidualUplinkExchange(fixture, 1);
            Require(fixture.hostPosts.Count == 1 && fixture.hostPosts[0] == ResidualLower);
            fixture.local.gun.CurrentOwner = null; // normal ownership retirement, not a constructed End.
            Pump(fixture.source, 1.1f);
            Require(fixture.source.fixtureSent.Count == 1, "898-end-control-wire-count");
            byte[] endPacket = fixture.source.fixtureSent[0];
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame end = ResidualRead(endPacket);
            Require(end.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End && end.Site == 6
                && end.Name == ResidualLower && end.OwnerLease == lower.OwnerLease
                && end.EmitterLease == lower.EmitterLease && end.Guid == lower.Guid
                && end.Sequence > lower.Sequence, "898-end-control-same-tenure");
            ResidualUplinkExchange(fixture, 1.1f);
            Require(fixture.hostPosts.Count == 2 && fixture.hostPosts[1] == ResidualStop, "898-end-recovers-stop-once");
            IDictionary endpoints = (IDictionary)Get(fixture.host, "authoredAudioUplinks");
            object lane = Member(endpoints[new EtgMultiplayer.PeerHandle { id = 1 }], "lane");
            Require(((IDictionary)Member(lane, "emitters")).Count == 0
                && (int)Member(Member(lane, "cleanup"), "Count") == 0, "898-end-cleanup-drained");
            EtgMultiplayer.EtgMultiplayerPlugin.Instance = fixture.host;
            Invoke(fixture.host, "HandleAuthoredAudioUplink", endPacket, fixture.host.FixtureConnection(1));
            ResidualUplinkExchange(fixture, 1.15f);
            Require(fixture.hostPosts.Count == 2, "898-duplicate-end-no-second-stop");
            Require(ResidualViolations("m1", new[] { "lower", "end" }).Count == 0);
        });
        Test("control898-host-uplink-site5-position-updates-without-post", delegate {
            ResidualUplinkFixture fixture = ResidualLocalUplink(2, 15);
            AkSoundEngine.PostEvent("Play_WPN_ak47_01", fixture.local.gun.gameObject);
            Pump(fixture.source, 1);
            Require(fixture.source.fixtureSent.Count == 1);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame audio = ResidualRead(fixture.source.fixtureSent[0]);
            Require(audio.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event && audio.Site == 5);
            ResidualUplinkExchange(fixture, 1);
            Require(fixture.hostPosts.Count == 1 && fixture.hostPosts[0] == "Play_WPN_ak47_01");
            int positions = AkSoundEngine.positions.Count;
            fixture.local.gun.transform.position = new Vector3(17f, 23f, 0f);
            Pump(fixture.source, 1.1f);
            Require(fixture.source.fixtureSent.Count == 1);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame position = ResidualRead(fixture.source.fixtureSent[0]);
            Require(position.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Position && position.Site == 5
                && position.Name == audio.Name && position.OwnerLease == audio.OwnerLease
                && position.EmitterLease == audio.EmitterLease && position.Guid == audio.Guid
                && position.Sequence > audio.Sequence && position.X == 17f && position.Y == 23f, "898-site5-real-position");
            ResidualUplinkExchange(fixture, 1.1f);
            Require(fixture.hostPosts.Count == 1 && AkSoundEngine.positions.Count == positions + 1, "898-site5-position-not-post");
            float[] nativePosition = AkSoundEngine.positions[AkSoundEngine.positions.Count - 1];
            Require(nativePosition[0] == 17f && nativePosition[1] == 23f
                && fixture.hostTargets[0].transform.position.x == 17f
                && fixture.hostTargets[0].transform.position.y == 23f, "898-site5-position-updated");
        });
        Test("control898-host-uplink-switch-still-applies", delegate {
            RequireResidualPreflight(true);
            ResidualUplinkFixture fixture = ResidualLocalUplink(2, 15);
            AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", fixture.local.gun.gameObject);
            Pump(fixture.source, 1);
            Require(fixture.source.fixtureSent.Count == 1);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = ResidualRead(fixture.source.fixtureSent[0]);
            Require(frame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Switch && frame.Site == 5
                && frame.Name == "fire" && frame.OwnerSlot == 2 && frame.OwnerId == 15, "898-switch-real-capture");
            int switches = AkSoundEngine.switches.Count;
            ResidualUplinkExchange(fixture, 1);
            Require(fixture.hostPosts.Count == 0 && AkSoundEngine.switches.Count == switches + 1
                && AkSoundEngine.lastSwitchGroup == ResidualSwitchGroup && AkSoundEngine.lastSwitchState == "fire"
                && !object.ReferenceEquals(AkSoundEngine.switches[AkSoundEngine.switches.Count - 1], fixture.local.gun.gameObject), "898-switch-host-applied");
        });

        // ---- m1: Site 6 duck playback (lower/stop/end/switch/clear/duplicate) -----------------
        Test("m1-duck-lower-stop-posts-pair-once", delegate {
            AkSoundEngine.ResetPlaybackFixture();
            EtgMultiplayer.EtgMultiplayerPlugin c = Client();
            GameManager manager = ResidualComponent<GameManager>();
            GameManager.Instance = manager;
            List<string> posted = new List<string>();
            List<GameObject> targets = new List<GameObject>();
            AkSoundEngine.during = delegate { posted.Add(AkSoundEngine.lastName); targets.Add(AkSoundEngine.lastEmitter); };
            Feed(c, ResidualOpenPacket(7UL));
            Feed(c, ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 7UL, 1UL, 1UL, 11UL, 13UL, "s1:g15:t1", ResidualLower));
            Pump(c, 2);
            Feed(c, ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 7UL, 2UL, 2UL, 11UL, 13UL, "s1:g15:t1", ResidualStop));
            Pump(c, 3);
            AkSoundEngine.during = null;
            Require(posted.Count == 2, "posted-count-2");
            Require(posted[0] == ResidualLower && posted[1] == ResidualStop);
            Require(object.ReferenceEquals(targets[0], manager.gameObject) && object.ReferenceEquals(targets[1], manager.gameObject));
            Require(AkSoundEngine.registered.Count == 0, "m1-registered");
            Require(ResidualViolations("m1", new[] { "lower", "stop" }).Count == 0);
            Require(ResidualViolations("m1", new string[0]).Contains("EMPTY_SEQUENCE"));
        });
        Test("m1-duck-end-without-stop-recovers-stop-once", delegate {
            AkSoundEngine.ResetPlaybackFixture();
            EtgMultiplayer.EtgMultiplayerPlugin c = Client();
            GameManager manager = ResidualComponent<GameManager>();
            GameManager.Instance = manager;
            List<string> posted = new List<string>();
            AkSoundEngine.during = delegate { posted.Add(AkSoundEngine.lastName); };
            Feed(c, ResidualOpenPacket(7UL));
            Feed(c, ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 7UL, 1UL, 1UL, 11UL, 13UL, "s1:g15:t1", ResidualLower));
            Pump(c, 2);
            Feed(c, ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.End, 7UL, 2UL, 2UL, 11UL, 13UL, "s1:g15:t1", ResidualLower));
            Pump(c, 3);
            AkSoundEngine.during = null;
            Require(posted.Count == 2 && posted[0] == ResidualLower && posted[1] == ResidualStop);
            Require(ResidualViolations("m1", new[] { "lower", "end" }).Count == 0);
        });
        Test("m1-duck-switch-tenure-ends-old-then-lowers-new", delegate {
            AkSoundEngine.ResetPlaybackFixture();
            EtgMultiplayer.EtgMultiplayerPlugin c = Client();
            GameManager manager = ResidualComponent<GameManager>();
            GameManager.Instance = manager;
            List<string> posted = new List<string>();
            AkSoundEngine.during = delegate { posted.Add(AkSoundEngine.lastName); };
            Feed(c, ResidualOpenPacket(7UL));
            Feed(c, ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 7UL, 1UL, 1UL, 11UL, 13UL, "s1:g15:t1", ResidualLower));
            Pump(c, 2);
            Feed(c, ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.End, 7UL, 2UL, 2UL, 11UL, 13UL, "s1:g15:t1", ResidualLower));
            Pump(c, 3);
            Feed(c, ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 7UL, 3UL, 3UL, 21UL, 23UL, "s1:g15:t2", ResidualLower));
            Pump(c, 4);
            AkSoundEngine.during = null;
            Require(posted.Count == 3, "posted-count-3");
            Require(posted[0] == ResidualLower && posted[1] == ResidualStop && posted[2] == ResidualLower);
            Require(ResidualViolations("m1", new[] { "lower", "end", "lower", "close" }).Count == 0);
        });
        Test("m1-duck-scope-clear-recovers-stop-once", delegate {
            AkSoundEngine.ResetPlaybackFixture();
            EtgMultiplayer.EtgMultiplayerPlugin c = Client();
            GameManager manager = ResidualComponent<GameManager>();
            GameManager.Instance = manager;
            List<string> posted = new List<string>();
            AkSoundEngine.during = delegate { posted.Add(AkSoundEngine.lastName); };
            Feed(c, ResidualOpenPacket(7UL));
            Feed(c, ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 7UL, 1UL, 1UL, 11UL, 13UL, "s1:g15:t1", ResidualLower));
            Pump(c, 2);
            Invoke(c, "ClearAuthoredAudioTransport");
            AkSoundEngine.during = null;
            Require(posted.Count == 2 && posted[0] == ResidualLower && posted[1] == ResidualStop);
            Invoke(c, "ClearAuthoredAudioTransport");
            Require(posted.Count == 2, "posted-count-2");
            Require(ResidualViolations("m1", new[] { "lower", "stop" }).Count == 0);
        });
        Test("m1-duck-duplicate-frame-does-not-repost", delegate {
            AkSoundEngine.ResetPlaybackFixture();
            EtgMultiplayer.EtgMultiplayerPlugin c = Client();
            GameManager manager = ResidualComponent<GameManager>();
            GameManager.Instance = manager;
            List<string> posted = new List<string>();
            AkSoundEngine.during = delegate { posted.Add(AkSoundEngine.lastName); };
            byte[] lower = ResidualDuckPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 7UL, 1UL, 1UL, 11UL, 13UL, "s1:g15:t1", ResidualLower);
            Feed(c, ResidualOpenPacket(7UL));
            Feed(c, lower);
            Pump(c, 2);
            Feed(c, lower);
            Pump(c, 3);
            AkSoundEngine.during = null;
            Require(posted.Count == 1 && posted[0] == ResidualLower);
            Require(ResidualViolations("m1", new[] { "lower", "stop" }).Count == 0);
        });

        // ---- m2: Site 5 gun tenure identity/switch/End/floor fence ----------------------------
        Test("m2-gun-event-guid-and-switch-order", delegate {
            RequireResidualPreflight(true);
            EtgMultiplayer.EtgMultiplayerPlugin p = New();
            ResidualGunFixture local = ResidualLocalGun(15);
            p.FixturePeer(1, false);
            ResidualOpenPeerLinks(p, 1);
            AkSoundEngine.SetSwitch(ResidualSwitchGroup, "fire", local.gun.gameObject);
            AkSoundEngine.PostEvent("Play_WPN_ak47_01", local.gun.gameObject);
            Pump(p, 1);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> frames = ResidualDeliveryFrames(p);
            Require(frames.Count == 2, "m2-event-frames");
            Require(frames[0].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Switch
                && frames[1].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event);
            Require(frames[1].Guid == "s0:g15:t1" && frames[1].OwnerSlot == 0 && frames[1].OwnerId == 15);
            Require(frames[0].EmitterLease == frames[1].EmitterLease && frames[0].Guid == frames[1].Guid);
            Require(frames[1].Name == "Play_WPN_ak47_01");
            Require(ResidualViolations("m2", new[] { "switch", "event", "end" }).Count == 0);
        });
        Test("m2-dual-wield-same-tick-keeps-independent-tenures", delegate {
            RequireResidualPreflight(false);
            EtgMultiplayer.EtgMultiplayerPlugin p = New();
            ResidualGunFixture local = ResidualLocalGun(15);
            Gun second = ResidualComponent<Gun>();
            second.PickupObjectId = 38;
            second.CurrentOwner = local.player;
            second.transform.position = new Vector3(2f, 3f, 0f);
            p.FixturePeer(1, false);
            ResidualOpenPeerLinks(p, 1);
            AkSoundEngine.PostEvent("Play_WPN_gun_shot_01", local.gun.gameObject);
            AkSoundEngine.PostEvent("Play_WPN_gun_shot_01", second.gameObject);
            Pump(p, 1);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> events = ResidualDeliveryFrames(p);
            Require(events.Count == 2 && events[0].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event
                && events[1].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event,
                "m2-dual-same-tick-events");
            Require(events[0].Guid == "s0:g15:t1" && events[1].Guid == "s0:g38:t2"
                && events[0].EmitterLease != events[1].EmitterLease
                && events[0].CaptureSequence < events[1].CaptureSequence,
                "m2-dual-separate-identity-and-leases");
            local.gun.CurrentOwner = null;
            Pump(p, 1.1f);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> retired = ResidualDeliveryFrames(p);
            Require(retired.Count == 3 && retired[2].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End
                && retired[2].Guid == events[0].Guid && retired[2].EmitterLease == events[0].EmitterLease,
                "m2-dual-only-retired-gun-ends");
            second.transform.position = new Vector3(7f, 9f, 0f);
            Pump(p, 1.2f);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> moved = ResidualDeliveryFrames(p);
            Require(moved.Count == 4 && moved[3].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Position
                && moved[3].Guid == events[1].Guid && moved[3].EmitterLease == events[1].EmitterLease
                && moved[3].X == 7f && moved[3].Y == 9f,
                "m2-dual-surviving-gun-position-updates");
        });
        Test("m2-gun-switch-retires-tenure-and-emits-end-same-lease", delegate {
            RequireResidualPreflight(true);
            EtgMultiplayer.EtgMultiplayerPlugin p = New();
            ResidualGunFixture local = ResidualLocalGun(15);
            p.FixturePeer(1, false);
            ResidualOpenPeerLinks(p, 1);
            AkSoundEngine.PostEvent("Play_WPN_ak47_01", local.gun.gameObject);
            Pump(p, 1);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> before = ResidualDeliveryFrames(p);
            Require(before.Count == 1, "m2-before");
            ulong lease = before[0].EmitterLease;
            local.gun.CurrentOwner = null;
            Pump(p, 1.1f);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> after = ResidualDeliveryFrames(p);
            Require(after.Count == 2, "m2-after");
            Require(after[1].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End);
            Require(after[1].EmitterLease == lease && after[1].Guid == before[0].Guid);
            AkSoundEngine.PostEvent("Play_WPN_ak47_02", local.gun.gameObject);
            Pump(p, 1.2f);
            Require(ResidualDeliveryFrames(p).Count == 2);
            Require(ResidualViolations("m2", new[] { "event", "end" }).Count == 0);
        });
        Test("m2-gun-death-retires-tenure-and-emits-end", delegate {
            RequireResidualPreflight(true);
            EtgMultiplayer.EtgMultiplayerPlugin p = New();
            ResidualGunFixture local = ResidualLocalGun(36);
            p.FixturePeer(1, false);
            ResidualOpenPeerLinks(p, 1);
            AkSoundEngine.PostEvent("Play_WPN_megabuster_01", local.gun.gameObject);
            Pump(p, 1);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> before = ResidualDeliveryFrames(p);
            Require(before.Count == 1, "m2-before");
            GameManager.Instance = null; // the local primary player is gone: same retirement rule as death
            Pump(p, 1.1f);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> after = ResidualDeliveryFrames(p);
            Require(after.Count == 2 && after[1].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End);
            Require(after[1].EmitterLease == before[0].EmitterLease);
            Require(ResidualViolations("m2", new[] { "event", "end" }).Count == 0);
        });
        Test("m2-gun-new-tenure-gets-distinct-lease", delegate {
            RequireResidualPreflight(true);
            EtgMultiplayer.EtgMultiplayerPlugin p = New();
            ResidualGunFixture local = ResidualLocalGun(15);
            p.FixturePeer(1, false);
            ResidualOpenPeerLinks(p, 1);
            AkSoundEngine.PostEvent("Play_WPN_ak47_01", local.gun.gameObject);
            Pump(p, 1);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> first = ResidualDeliveryFrames(p);
            Require(first.Count == 1);
            local.gun.CurrentOwner = null;
            Pump(p, 1.1f);
            Gun second = ResidualComponent<Gun>();
            second.PickupObjectId = 38;
            second.CurrentOwner = local.player;
            local.player.CurrentGun = second;
            AkSoundEngine.PostEvent("Play_WPN_magnum_01", second.gameObject);
            Pump(p, 1.2f);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> frames = ResidualDeliveryFrames(p);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame last = frames[frames.Count - 1];
            Require(last.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event && last.Guid == "s0:g38:t2");
            Require(last.EmitterLease != first[0].EmitterLease);
            // A new gun owns a new tenure: the retired tenure's End is terminal for that tenure,
            // not for the channel, so "new" re-opens the window before the second event.
            Require(ResidualViolations("m2", new[] { "event", "end", "new", "event", "clear" }).Count == 0);
        });
        Test("m2-gun-floor-change-fences-old-observations", delegate {
            RequireResidualPreflight(true);
            EtgMultiplayer.EtgMultiplayerPlugin p = New();
            ResidualGunFixture local = ResidualLocalGun(15);
            p.FixturePeer(1, false);
            ResidualOpenPeerLinks(p, 1);
            AkSoundEngine.PostEvent("Play_WPN_ak47_01", local.gun.gameObject);
            Set(p, "hostFloorCounter", 3);
            Pump(p, 1);
            // The floor change invalidates the delivery scope: the peer sender is rebuilt and the
            // stale observation is acknowledged as not-current instead of being published.
            Require(ResidualDeliveryFrames(p).Count == 0);
            Require((int)Member(Get(p, "authoredAudioJournal"), "Count") == 0);
            // The rebuilt sender already sent its Open in this tick; ack it before the next capture.
            Ack(p, ResidualAckPacket(ResidualPeerStream(p, 1)), 1);
            p.fixtureSent.Clear();
            AkSoundEngine.PostEvent("Play_WPN_ak47_02", local.gun.gameObject);
            Pump(p, 1.1f);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> frames = ResidualDeliveryFrames(p);
            Require(frames.Count == 1 && frames[0].Name == "Play_WPN_ak47_02", "m2-floor-new-frames");
            Require(ResidualViolations("m2", new[] { "event", "clear" }).Count == 0);
        });

        // ---- m3: four-player (host + 3 peers) fan-out, relay and lane isolation ---------------
        Test("m3-three-peers-each-stream-atomic", delegate {
            RequireResidualPreflight(false);
            EtgMultiplayer.EtgMultiplayerPlugin h = New();
            ResidualGunFixture local = ResidualLocalGun(15);
            h.FixturePeer(1, false); h.FixturePeer(2, false); h.FixturePeer(3, false);
            ResidualOpenPeerLinks(h, 3);
            AkSoundEngine.PostEvent("Play_WPN_ak47_01", local.gun.gameObject);
            Pump(h, 1);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> frames = ResidualDeliveryFrames(h);
            Require(frames.Count == 3, "m3-fanout-frames");
            Require(frames[0].CaptureSequence == frames[1].CaptureSequence
                && frames[1].CaptureSequence == frames[2].CaptureSequence);
            Require(frames[0].Guid == frames[1].Guid && frames[1].Guid == frames[2].Guid);
            Require(frames[0].EmitterLease == frames[1].EmitterLease && frames[1].EmitterLease == frames[2].EmitterLease);
            Require(frames[0].Stream != frames[1].Stream && frames[1].Stream != frames[2].Stream
                && frames[0].Stream != frames[2].Stream);
            // One observation fans out to three peers, but each destination stream keeps its own
            // lease identity; reusing one lease across three slots would be the crosstalk the
            // checker rejects.
            Require(ResidualViolations("m3", new[] { "1:11:event", "2:21:event", "3:31:event" }).Count == 0);
        });
        Test("m3-three-peers-end-per-peer", delegate {
            RequireResidualPreflight(false);
            EtgMultiplayer.EtgMultiplayerPlugin h = New();
            ResidualGunFixture local = ResidualLocalGun(15);
            h.FixturePeer(1, false); h.FixturePeer(2, false); h.FixturePeer(3, false);
            ResidualOpenPeerLinks(h, 3);
            AkSoundEngine.PostEvent("Play_WPN_ak47_01", local.gun.gameObject);
            Pump(h, 1);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> events = ResidualDeliveryFrames(h);
            Require(events.Count == 3);
            ulong lease = events[0].EmitterLease;
            local.gun.CurrentOwner = null;
            Pump(h, 1.1f);
            List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> all = ResidualDeliveryFrames(h);
            Require(all.Count == 6, "m3-end-total");
            int ends = 0;
            for (int i = 3; i < all.Count; i++)
            {
                if (all[i].Kind != EtgMultiplayer.AuthoredAudioDeliveryWire.End) continue;
                ends++;
                Require(all[i].EmitterLease == lease);
            }
            Require(ends == 3);
        });
        Test("m3-uplink-relay-excludes-source", delegate {
            RequireResidualPreflight(false);
            EtgMultiplayer.EtgMultiplayerPlugin h = New();
            h.FixturePeer(1, false); h.FixturePeer(2, false); h.FixturePeer(3, false);
            ResidualOpenPeerLinks(h, 3);
            h.fixtureSent.Clear();
            Invoke(h, "HandleAuthoredAudioUplink", ResidualOpenPacket(77UL), h.FixtureConnection(1));
            Invoke(h, "HandleAuthoredAudioUplink",
                ResidualGunPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 1, 15, 77UL, 1UL, 1UL, 101UL, 102UL, "s1:g15:t1", "Play_WPN_ak47_01"),
                h.FixtureConnection(1));
            Pump(h, 1);
            Pump(h, 1.1f);
            int relays = 0, sourceFrames = 0, acks = 0;
            foreach (byte[] packet in h.fixtureSent)
            {
                EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame;
                if (!EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(packet, ResidualRevision, out frame)) continue;
                if (frame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Ack) { acks++; continue; }
                if (frame.Stream == 77UL) { sourceFrames++; continue; }
                if (frame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event) relays++;
            }
            Require(acks >= 1, "m3-relay-acks");
            Require(sourceFrames == 0, "m3-relay-source");
            Require(relays == 2, "m3-relay-count");
        });
        Test("m3-uplink-lanes-isolate-three-streams", delegate {
            RequireResidualPreflight(false);
            EtgMultiplayer.EtgMultiplayerPlugin h = New();
            h.FixturePeer(1, false); h.FixturePeer(2, false); h.FixturePeer(3, false);
            List<string> posted = new List<string>();
            List<GameObject> targets = new List<GameObject>();
            ResidualOpenPeerLinks(h, 3);
            AkSoundEngine.during = delegate { posted.Add(AkSoundEngine.lastName); targets.Add(AkSoundEngine.lastEmitter); };
            for (int peer = 1; peer <= 3; peer++)
            {
                ulong stream = 70UL + (ulong)peer;
                Invoke(h, "HandleAuthoredAudioUplink", ResidualOpenPacket(stream), h.FixtureConnection(peer));
                Invoke(h, "HandleAuthoredAudioUplink",
                    ResidualGunPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, (byte)peer, (ushort)(10 + peer),
                        stream, 1UL, 1UL, 100UL + (ulong)peer, 200UL + (ulong)peer,
                        "s" + peer + ":g" + (10 + peer) + ":t1", "Play_WPN_peer_" + peer),
                    h.FixtureConnection(peer));
            }
            Pump(h, 1);
            Pump(h, 1.1f);
            AkSoundEngine.during = null;
            Require(posted.Count == 3, "posted-count-3");
            Require(posted.Contains("Play_WPN_peer_1") && posted.Contains("Play_WPN_peer_2") && posted.Contains("Play_WPN_peer_3"));
            Require(!object.ReferenceEquals(targets[0], targets[1]) && !object.ReferenceEquals(targets[1], targets[2]));
            Require(ResidualViolations("m3", new[] { "1:101:event", "2:102:event", "3:103:event" }).Count == 0);
        });

        // ---- control-: the checker itself must stay able to go red -----------------------------
        Test("control-residual-checker-rejects-missing-stop", delegate {
            List<string> found = ResidualViolations("m1", new[] { "lower" });
            Require(found.Count == 1 && found[0] == "M1_MISSING_STOP");
            Require(ResidualViolations("m1", new string[0]).Contains("EMPTY_SEQUENCE"));
        });
        Test("control-residual-checker-rejects-double-stop", delegate {
            List<string> found = ResidualViolations("m1", new[] { "lower", "stop", "stop" });
            Require(found.Count == 1 && found[0] == "M1_DOUBLE_STOP");
            Require(ResidualViolations("m1", new string[0]).Contains("EMPTY_SEQUENCE"));
        });
        Test("control-residual-checker-rejects-missing-end", delegate {
            List<string> found = ResidualViolations("m2", new[] { "event" });
            Require(found.Count == 1 && found[0] == "M2_MISSING_END");
            Require(ResidualViolations("m2", new string[0]).Contains("EMPTY_SEQUENCE"));
        });
        Test("control-residual-checker-rejects-late-event", delegate {
            List<string> found = ResidualViolations("m2", new[] { "event", "end", "event" });
            Require(found.Count == 1 && found[0] == "M2_LATE_EVENT_AFTER_END");
            Require(ResidualViolations("m2", new string[0]).Contains("EMPTY_SEQUENCE"));
        });
        Test("control-residual-checker-rejects-peer-crosstalk", delegate {
            List<string> found = ResidualViolations("m3", new[] { "1:7:event", "2:7:event" });
            Require(found.Count == 1 && found[0] == "M3_PEER_CROSSTALK");
            Require(ResidualViolations("m3", new string[0]).Contains("EMPTY_SEQUENCE"));
        });
    }
}
